using System.Text.Json;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Picks people for the side panel, to send them a post or to start a conversation.</summary>
public sealed partial class ShareBody : UserControl
{
    private readonly Chats _chats = App.Services.GetRequiredService<Chats>();
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly FeedPost? _post;
    private readonly Action<IReadOnlyList<Recipient>>? _picked;

    /// <summary>Sends a post to the people the user picks.</summary>
    public ShareBody(FeedPost post)
        : this() => _post = post;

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
        _typing.Tick += (_, _) =>
        {
            _typing.Stop();
            _ = FindAsync();
        };
        Loaded += (_, _) =>
        {
            Search.Focus(FocusState.Programmatic);
            _ = FindAsync();
        };
    }

    private async Task FindAsync()
    {
        var search = Search.Text.Trim();
        Ring.Visibility = Show.When(List.Items.Count == 0);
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

        // Whoever was picked stays in the list, whatever is searched next.
        Recipient[] picked = [.. List.SelectedItems.Cast<Recipient>()];
        Recipient[] all = [.. picked, .. found.Where(recipient => picked.All(other => other.Key != recipient.Key))];
        List.ItemsSource = all;
        foreach (var recipient in picked)
        {
            List.SelectedItems.Add(recipient);
        }

        Ring.IsBusy = false;
        Ring.Visibility = Visibility.Collapsed;
        Problem.Text = problem;
        Problem.Visibility = Show.When(all.Length == 0);
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        _typing.Stop();
        _typing.Start();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        SendButton.IsEnabled = List.SelectedItems.Count > 0;
        Message.Visibility = Show.When(_post is not null && List.SelectedItems.Count > 0);
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        Show.Copy(InstagramSite.Origin + _post!.Path);
        CopyButton.Content = "Copied";
    }

    private async void OnSendClick(object sender, RoutedEventArgs e)
    {
        Recipient[] people = [.. List.SelectedItems.Cast<Recipient>()];
        Show.Window.CloseSide();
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
                await _chats.SendPostAsync(_post!, person, Message.Text.Trim());
            }
            catch (InstagramException)
            {
                missed.Add(person.Name);
            }
        }

        _actions.Report(missed.Count == 0 ? "Sent." : $"This could not be sent to {string.Join(", ", missed)}.");
    }
}
