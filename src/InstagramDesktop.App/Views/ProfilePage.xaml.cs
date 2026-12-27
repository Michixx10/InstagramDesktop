using System.ComponentModel;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace InstagramDesktop.App.Views;

/// <summary>A profile: header, highlights and a grid for each tab.</summary>
public sealed partial class ProfilePage : Page, INativePage
{
    public ProfilePage() => InitializeComponent();

    public ProfileFeed Feed { get; private set; } = null!;

    public bool IsOnScreen { get; set; }

    public void GoToTopOrRefresh()
    {
        if (Scroller.VerticalOffset == 0)
        {
            _ = Feed.RefreshAsync();
        }

        if (Feed.Profile is { IsLocked: false })
        {
            Show.TopOrRefresh(Scroller, Feed.Posts(Feed.Tab));
        }
    }

    public bool CloseTop() => false;

    public static Visibility WhenFirstLoad(bool isLoading, UserProfile? profile) => Show.When(isLoading && profile is null);

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        Feed = (ProfileFeed)e.Parameter;
        Feed.PropertyChanged += OnFeedChanged;
        ShowTabs();
        _ = Feed.EnsureLoadedAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        Feed.PropertyChanged -= OnFeedChanged;
        Feed.Offset = Scroller.VerticalOffset;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Feed.Offset > 0)
        {
            // The grid has to know its height first.
            UpdateLayout();
            Scroller.ChangeView(null, Feed.Offset, null, disableAnimation: true);
        }
    }

    private void OnFeedChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProfileFeed.Profile))
        {
            ShowTabs();
        }
    }

    private void ShowTabs()
    {
        if (Feed.Profile is not { } profile)
        {
            return;
        }

        Locked.Visibility = Show.When(profile.IsLocked);
        Tabs.Visibility = Posts.Visibility = Show.Unless(profile.IsLocked);
        if (profile.IsLocked || Tabs.Items.Count > 0)
        {
            return;
        }

        Add(ProfileTab.Posts, "Posts");
        Add(ProfileTab.Reels, "Reels");
        Add(ProfileTab.Reposts, "Reposts");
        Add(ProfileTab.Tagged, "Tagged");
        if (profile.IsOwn)
        {
            Add(ProfileTab.Saved, "Saved");
        }

        Tabs.SelectedItem = Tabs.Items.First(item => (ProfileTab)item.Tag == Feed.Tab);

        void Add(ProfileTab tab, string name) => Tabs.Items.Add(new SelectorBarItem { Text = name, Tag = tab, FontSize = 14 });
    }

    private void OnTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (sender.SelectedItem is { } item)
        {
            Feed.Tab = (ProfileTab)item.Tag;
            Posts.EmptyTitle = Feed.Tab switch
            {
                ProfileTab.Reels => "No reels yet",
                ProfileTab.Reposts => "No reposts yet",
                ProfileTab.Tagged => "No tagged posts",
                ProfileTab.Saved => "Nothing saved yet",
                _ => "No posts yet",
            };
            Posts.EmptyText = Feed.Tab == ProfileTab.Saved ? "Only you can see what you save." : "";
            SavedParts.Visibility = Show.When(Feed.Tab == ProfileTab.Saved);
            Posts.SetSource(Feed.Posts(Feed.Tab));
        }
    }

    private void OnCollectionsClick(object sender, RoutedEventArgs e) => Show.Window.OpenSide("Collections", new Controls.CollectionsBody(post: null));

    private void OnMusicClick(object sender, RoutedEventArgs e) => Show.Window.OpenSide("Saved music", new Controls.SavedSongsBody());

    private void OnRetryClick(object sender, RoutedEventArgs e) => _ = Feed.RefreshAsync();

    private void OnWebsiteClick(object sender, RoutedEventArgs e) => Show.Window.OpenWebPage(Feed.Path);
}
