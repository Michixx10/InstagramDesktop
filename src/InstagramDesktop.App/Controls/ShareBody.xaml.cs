using System.Collections.ObjectModel;
using System.Text.Json;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Picks people for the side panel, to send them a post or a story, or to start a conversation.</summary>
public sealed partial class ShareBody : UserControl
{
    private readonly Chats _chats = App.Services.GetRequiredService<Chats>();
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly Pins _pins = App.Services.GetRequiredService<Pins>();
    private readonly ObservableCollection<Recipient> _people = [];
    private IReadOnlyList<Recipient> _found = [];
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly FeedPost? _post;
    private readonly int _index;
    private readonly string _path = "";
    private readonly Func<Recipient, string, Task>? _send;
    private readonly Action<IReadOnlyList<Recipient>>? _picked;

    /// <summary>Sends a post to the people the user picks.</summary>
    /// <param name="index">Which photo or video of the post is on screen.</param>
    public ShareBody(FeedPost post, int index)
        : this()
    {
        _post = post;
        _index = index;
        _path = post.Path;
        _send = (person, message) => _chats.SendPostAsync(post, index, person, message);
        StoryButton.Visibility = Show.When(PostMenu.CanAddToStory(post));
    }

    /// <summary>Sends a story to the people the user picks.</summary>
    public ShareBody(StoryReel reel, Story story)
        : this()
    {
        _path = Stories.IsHighlight(reel.Id) ? $"/stories/highlights/{reel.Id["highlight:".Length..]}/" : $"/stories/{reel.Username}/{story.Id}/";
        _send = (person, message) => _chats.SendStoryAsync(reel, story, person, message);
    }

    /// <summary>Only picks people.</summary>
    public ShareBody(string button, Action<IReadOnlyList<Recipient>> picked)
        : this()
    {
        _picked = picked;
        SendButton.Content = button;
        CopyButton.Visibility = Visibility.Collapsed;
    }

    private ShareBody()
    {
        InitializeComponent();
        List.ItemsSource = _people;
        Show.WhileLoaded(this, () => _pins.Changed += OnPinsChanged, () => _pins.Changed -= OnPinsChanged);
        _typing.Tick += (_, _) =>
        {
            _typing.Stop();
            _ = FindAsync();
        };
        Loaded += (_, _) =>
        {
            Search.Focus(FocusState.Programmatic);
            ShowPeople();
            _ = FindAsync();
        };
    }

    private async Task FindAsync()
    {
        var search = Search.Text.Trim();
        Ring.Visibility = Show.When(_people.Count == 0);
        Ring.IsBusy = true;
        Problem.Visibility = Visibility.Collapsed;
        IReadOnlyList<Recipient> found = [];
        var problem = "Nobody found.";
        try
        {
            found = await _chats.FindRecipientsAsync(search);
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            problem = "People could not be loaded.";
        }

        // The user may have typed on.
        if (search != Search.Text.Trim())
        {
            return;
        }

        _found = found;
        _pins.Learn(found);
        ShowPeople();
        if (_people.Count > 0)
        {
            List.ScrollIntoView(_people[0]);
        }

        Ring.IsBusy = false;
        Ring.Visibility = Visibility.Collapsed;
        Problem.Text = problem;
        Problem.Visibility = Show.When(_people.Count == 0);
        if (search.Length == 0 && found.Count > 0)
        {
            await RefreshPinsAsync();
        }
    }

    /// <summary>Asks for new pictures of the pinned people who are not among the closest ones.</summary>
    private async Task RefreshPinsAsync()
    {
        foreach (var pin in _pins.TakeOld())
        {
            try
            {
                _pins.Learn(await _chats.FindRecipientsAsync(pin.UserId.Length > 0 ? pin.Details : pin.Name));
            }
            catch (Exception ex) when (ex is InstagramException or JsonException)
            {
                // They can still be picked, only without a new picture.
                return;
            }
        }

        ShowPeople();
    }

    /// <summary>The pinned ones come first, unless the user searches. Whoever was picked stays in the list, whatever is searched next.</summary>
    private void ShowPeople()
    {
        HashSet<string> picked = [.. List.SelectedItems.Cast<Recipient>().Select(recipient => recipient.Key)];
        IReadOnlyList<Recipient> pinned = Search.Text.Trim().Length == 0 ? _pins.All : [];
        Recipient[] people = [.. pinned, .. _people.Where(recipient => picked.Contains(recipient.Key) && _found.All(other => other.Key != recipient.Key)), .. _found];
        people.DistinctBy(recipient => recipient.Key).ToArray().MergeInto(_people, recipient => recipient.Key, recipient => $"{recipient.Name}|{recipient.Details}|{recipient.Avatar?.AbsolutePath}");

        // An item that moves or changes is no longer picked.
        foreach (var recipient in _people.Where(recipient => picked.Contains(recipient.Key) && !List.SelectedItems.Contains(recipient)))
        {
            List.SelectedItems.Add(recipient);
        }
    }

    private void OnPinsChanged()
    {
        // The list would scroll along with whoever is at its top, and hide the one who was just pinned.
        var scroller = Show.Child<ScrollViewer>(List)!;
        var top = scroller.VerticalOffset;
        ShowPeople();
        List.UpdateLayout();
        scroller.ChangeView(null, top, null, disableAnimation: true);
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        _typing.Stop();
        _typing.Start();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        SendButton.IsEnabled = List.SelectedItems.Count > 0;
        Message.Visibility = Show.When(_send is not null && List.SelectedItems.Count > 0);
    }

    private void OnStoryClick(object sender, RoutedEventArgs e) => _ = PostMenu.AddToStoryAsync(_post!, _index);

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        Show.Copy(InstagramSite.Origin + _path);
        CopyButton.Content = "Copied";
    }

    private async void OnSendClick(object sender, RoutedEventArgs e)
    {
        Recipient[] people = [.. List.SelectedItems.Cast<Recipient>()];

        // The story viewer has a side panel of its own.
        Show.Parent<SidePanel>(this)!.Close();
        if (_picked is not null)
        {
            _picked(people);
            return;
        }

        List<string> missed = [];
        foreach (var person in people)
        {
            try
            {
                await _send!(person, Message.Text.Trim());
            }
            catch (InstagramException)
            {
                missed.Add(person.Name);
            }
        }

        _actions.Report(missed.Count == 0 ? "Sent." : $"This could not be sent to {string.Join(", ", missed)}.");
    }
}
