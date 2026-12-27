using System.Numerics;
using InstagramDesktop.App.Controls;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using VirtualKey = Windows.System.VirtualKey;

namespace InstagramDesktop.App.Views;

/// <summary>What <see cref="GridPage"/> shows, such as a hashtag.</summary>
public sealed record PostGrid(string Title, PagedList<FeedPost> Posts)
{
    /// <summary>Set if these are the posts of one of the user's collections.</summary>
    public PostCollection? Collection { get; init; }

    /// <summary>Set if these are the reels that use a song. It then stands above them.</summary>
    public SongFeed? Song { get; init; }

    /// <summary>Whether the page has a box to search for posts.</summary>
    public bool CanSearch { get; init; }

    /// <summary>What the user searched for on the page. It takes the place of the posts until the box is empty.</summary>
    public PostGrid? Found { get; set; }

    /// <summary>How far the user had scrolled, so Back returns to the same place.</summary>
    public double Offset { get; set; }
}

/// <summary>A title and a grid of posts.</summary>
public sealed partial class GridPage : Page, INativePage
{
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private PostGrid _grid = null!;

    public GridPage()
    {
        InitializeComponent();
        _typing.Tick += (_, _) => Search();
        Unloaded += (_, _) => _typing.Stop();
    }

    private PostGrid Shown => _grid.Found ?? _grid;

    public bool IsOnScreen
    {
        get;
        set
        {
            field = value;
            if (!value)
            {
                // The sample of a song must not play on under a reel or story that covers this page.
                VoiceView.StopAny();
            }
        }
    }

    public void GoToTopOrRefresh() => Show.TopOrRefresh(Scroller, Shown.Posts);

    public bool CloseTop()
    {
        if (Box.Text.Length == 0)
        {
            return false;
        }

        Box.Text = "";
        Search();
        return true;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        _grid = (PostGrid)e.Parameter;
        Heading.Text = _grid.Title;
        Song.Feed = _grid.Song;
        RenameButton.Visibility = Show.WhenSet(_grid.Collection);
        SearchColumn.Width = new GridLength(_grid.CanSearch ? 1.5 : 0, GridUnitType.Star);
        Box.Visibility = BoxIcon.Visibility = Show.When(_grid.CanSearch);
        Box.Text = _grid.Found?.Title ?? "";
        ShowPosts();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => Shown.Offset = Scroller.VerticalOffset;

    private async void OnRenameClick(object sender, RoutedEventArgs e)
    {
        if (_grid.Collection is { } collection && await Show.AskTextAsync(this, "Rename collection", "Name", Heading.Text, "Rename") is { Length: > 0 } name
            && await App.Services.GetRequiredService<OwnContent>().RenameCollectionAsync(collection, name))
        {
            Heading.Text = name;
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Shown.Offset > 0)
        {
            ReturnToPlace();
        }
    }

    private void ReturnToPlace()
    {
        // The grid has to know its height first.
        UpdateLayout();
        Scroller.ChangeView(null, Shown.Offset, null, disableAnimation: true);
    }

    private void ShowPosts()
    {
        Posts.EmptyTitle = _grid.Found is { } found ? $"Nothing found for “{found.Title}”" : _grid.Song is null ? "No posts yet" : "No reels to show";
        Posts.SetSource(Shown.Posts);
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        // A pause in typing is enough. Every search asks Instagram, so half a word should not.
        _typing.Stop();
        _typing.Start();
    }

    private void OnBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            Search();
        }
    }

    private void Search()
    {
        _typing.Stop();
        var words = Box.Text.Trim();
        if (words == (_grid.Found?.Title ?? ""))
        {
            return;
        }

        Shown.Offset = Scroller.VerticalOffset;
        _grid.Found = words.Length == 0 ? null : new PostGrid(words, App.Services.GetRequiredService<InstagramLists>().About(words));
        ShowPosts();
        ReturnToPlace();
        Motion.Enter(Posts, from: new Vector3(0, 12, 0));
    }
}
