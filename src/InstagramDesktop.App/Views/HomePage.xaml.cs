using System.ComponentModel;
using System.Numerics;
using InstagramDesktop.App.Controls;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;

namespace InstagramDesktop.App.Views;

/// <summary>The native home feed.</summary>
public sealed partial class HomePage : Page, INativePage
{
    private const double Edge = 16;
    private const double RailGap = 32;
    private const int MostPosters = 3;

    private ScrollViewer? _scroller;
    private PostView? _active;
    private FeedPost? _activePost;

    public HomePage()
    {
        Posts = Feed.Posts(HomeFeed.Kinds[0].Key);
        InitializeComponent();
        foreach (var (key, title) in HomeFeed.Kinds)
        {
            Kinds.Items.Add(new SelectorBarItem { Text = title, Tag = key, FontSize = 14 });
        }

        Kinds.SelectedItem = Kinds.Items[0];
        Motion.FadeWithVisibility(Rail);
        Motion.FadeWithVisibility(NewPosts);
        Rail.AddHandler(PointerWheelChangedEvent, new PointerEventHandler(OnRailWheel), handledEventsToo: true);
        ShowPosts();
    }

    public HomeFeed Feed { get; } = App.Services.GetRequiredService<HomeFeed>();

    /// <summary>The feed the user has chosen.</summary>
    public PagedList<FeedPost> Posts { get; private set; }

    public bool IsOnScreen
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                UpdateLater();
            }
        }
    }

    public void GoToTopOrRefresh()
    {
        if (Posts.HasNew)
        {
            ShowNew();
        }
        else if (_scroller is { VerticalOffset: > 0 })
        {
            _scroller.ChangeView(null, 0, null);
        }
        else
        {
            _ = Posts.RefreshAsync();
            _ = Feed.RefreshStoriesAsync();
        }
    }

    public bool CloseTop() => false;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_scroller is null)
        {
            _scroller = Show.Child<ScrollViewer>(List)!;
            _scroller.ViewChanged += (_, args) => Update(hasSettled: !args.IsIntermediate);
        }

        _ = Feed.EnsureStoriesAsync();

        // Posts from the last visit can fill the page, so the end of the list would not ask for more.
        _ = Posts.EnsureLoadedAsync();

        UpdateLater();
    }

    /// <summary>
    /// Sets the margins before the posts are measured. With the margins of the old size they would be a few pixels wide for a moment,
    /// such as when the comments open, and the list would lose its place.
    /// </summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        PlaceColumns(availableSize);
        return base.MeasureOverride(availableSize);
    }

    public double MiddleAt(Size size)
    {
        var (left, width, _) = Columns(size);
        return left + (width / 2);
    }

    private static (double Left, double Width, bool HasRail) Columns(Size size)
    {
        // A post is as wide as it can be while its photo and buttons still fit the window's height.
        const double narrowest = 470;
        var beside = RailGap + HomeRail.Wide;
        var hasRail = size.Width >= narrowest + beside + (3 * Edge);
        var room = size.Width - (hasRail ? beside + (3 * Edge) : 2 * Edge);
        var width = Math.Min(Math.Clamp((size.Height - 180) * 0.8, narrowest, 600), room);
        var left = (size.Width - width - (hasRail ? beside : 0)) / 2;
        return (left, width, hasRail);
    }

    private void PlaceColumns(Size size)
    {
        var (left, width, hasRail) = Columns(size);
        List.Padding = Above.Margin = new Thickness(left, 0, size.Width - left - width, 0);
        Rail.Margin = new Thickness(left + width + RailGap, 0, 0, 0);
        Rail.Visibility = Show.When(hasRail);

        // In a narrow window, the names of the feeds make room for the faces next to them.
        Kinds.HorizontalAlignment = width < 430 ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        NewWord.Visibility = Show.When(width >= 430);
    }

    /// <summary>The wheel scrolls the feed while the pointer is on the column next to it.</summary>
    private void OnRailWheel(object sender, PointerRoutedEventArgs e)
    {
        if (Rail.FitsHeight && _scroller is not null && !Show.Window.Lens.Takes(e))
        {
            _scroller.ChangeView(null, _scroller.VerticalOffset - e.GetCurrentPoint(null).Properties.MouseWheelDelta, null);
            e.Handled = true;
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Activate(null, null);
        MarkHome();
    }

    private void ShowPosts()
    {
        Activate(null, null);
        List.ItemsSource = Posts.Items;
        var isFavorites = Posts == Feed.Posts(HomeFeed.Favorites);
        State.Title = isFavorites ? "No posts from favorites" : "You're all caught up";
        State.Text = isFavorites ? "To add someone you follow, open their profile and choose Add favorite in the … menu. Instagram doesn't tell them." : "";
        State.Source = Posts;
        Posts.PropertyChanged += OnPostsChanged;
        Bindings.Update();
        ShowPosters();
        UpdateLater();
    }

    private void OnKindChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (sender.SelectedItem?.Tag is string kind && Feed.Posts(kind) is var posts && posts != Posts)
        {
            Posts.PropertyChanged -= OnPostsChanged;
            Posts = posts;
            ShowPosts();
        }
    }

    private void OnNewPostsClick(object sender, RoutedEventArgs e) => ShowNew();

    private void ShowNew()
    {
        Posts.ShowNew();
        _scroller?.ChangeView(null, 0, null, disableAnimation: true);
        List.UpdateLayout();
        EnterOneByOne(List, count: 2, from: new Vector3(0, 32, 0));
        UpdateLater();
    }

    private void ShowPosters()
    {
        Posters.ItemsSource = Posts.New.DistinctBy(post => post.Username).Take(MostPosters).ToArray();
        NewPosts.Visibility = Show.When(Posts.HasNew);
        Posters.UpdateLayout();
        EnterOneByOne(Posters, MostPosters, from: new Vector3(12, 0, 0));
    }

    private static void EnterOneByOne(ItemsControl list, int count, Vector3 from)
    {
        for (var i = 0; i < count; i++)
        {
            if (list.ContainerFromIndex(i) is UIElement item)
            {
                Motion.Enter(item, from, TimeSpan.FromMilliseconds(60 * i));
            }
        }
    }

    /// <summary>A dot on Home tells of new posts while the faces are out of sight.</summary>
    private void MarkHome() => Show.Window.MarkHome(
        Posts.HasNew && (!IsLoaded || (_scroller is not null && Kinds.TransformToVisual(_scroller).TransformPoint(new Point(0, Kinds.ActualHeight)).Y < 0)));

    private void OnPostsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PagedList<>.New))
        {
            ShowPosters();
        }

        if (e.PropertyName is nameof(PagedList<>.IsLoading) or nameof(PagedList<>.New))
        {
            UpdateLater();
        }
    }

    /// <summary>Updates once new posts have their place in the list.</summary>
    private void UpdateLater() => DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => Update(hasSettled: true));

    private void Update(bool hasSettled)
    {
        MarkHome();
        if (_scroller is null || !IsLoaded || !IsOnScreen)
        {
            Activate(null, null);
            return;
        }

        if (_scroller.VerticalOffset > Edge)
        {
            Feed.WantsNew = false;
        }
        else if (Feed.WantsNew && Posts.HasNew)
        {
            Feed.WantsNew = false;
            ShowNew();
            return;
        }

        // The end of the list also loads more, but it only comes to life once it is almost in sight. That is too late for a feed without pauses.
        if (Posts is { IsLoading: false, HasMore: true, Error.Length: 0 } && _scroller.ScrollableHeight - _scroller.VerticalOffset < 4 * _scroller.ViewportHeight)
        {
            _ = Posts.LoadMoreAsync();
        }

        var best = MostCentred();
        if (hasSettled)
        {
            Activate(best, best?.Post);
        }
        else if (best != _active || best?.Post != _activePost)
        {
            // Videos that only fly past do not start.
            Activate(null, null);
        }
    }

    /// <summary>The post whose media is closest to the middle of the window and at least half visible.</summary>
    private PostView? MostCentred()
    {
        PostView? best = null;
        var smallest = double.MaxValue;
        if (List.ItemsPanelRoot is not ItemsStackPanel { FirstVisibleIndex: >= 0 } panel)
        {
            return null;
        }

        for (var i = panel.FirstVisibleIndex; i <= panel.LastVisibleIndex; i++)
        {
            if ((List.ContainerFromIndex(i) as ListViewItem)?.ContentTemplateRoot is not PostView { MediaView: { ActualHeight: > 0 } media } post)
            {
                continue;
            }

            var top = media.TransformToVisual(_scroller).TransformPoint(new Point()).Y;
            var visible = Math.Min(top + media.ActualHeight, _scroller!.ViewportHeight) - Math.Max(top, 0);
            var distance = Math.Abs(top + ((media.ActualHeight - _scroller.ViewportHeight) / 2));
            if (visible >= media.ActualHeight / 2 && distance < smallest)
            {
                (best, smallest) = (post, distance);
            }
        }

        return best;
    }

    private void Activate(PostView? view, FeedPost? post)
    {
        if (view == _active && post == _activePost)
        {
            return;
        }

        _active?.MediaView.IsActive = false;
        (_active, _activePost) = (view, post);
        Feed.Watch(post);
        _active?.MediaView.IsActive = true;
        if (view is not null && post is not null)
        {
            if (Posts == Feed.Posts(HomeFeed.Kinds[0].Key))
            {
                Feed.LastSeen = post;
            }

            _ = view.FriendBubbles.ShowAsync(() => view == _active && post == _activePost);
        }

        if (post is { Media: [var first, ..] })
        {
            _ = Light.ShineAsync(first.Image);
        }
    }

    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (!args.InRecycleQueue && args.Item is FeedPost post)
        {
            AutomationProperties.SetName(args.ItemContainer, $"Post by {post.Username}, {FeedText.Age(post.TakenAt, DateTimeOffset.Now)}");
        }
    }
}
