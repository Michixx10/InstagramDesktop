using System.Collections.Specialized;
using System.Diagnostics;
using InstagramDesktop.App.Controls;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using VirtualKey = Windows.System.VirtualKey;

namespace InstagramDesktop.App.Views;

/// <summary>Reels one after another. The wheel, the arrow keys or a swipe move to the next.</summary>
public sealed partial class ReelsPage : Page, INativePage
{
    private const int NotchDelta = 120;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(350);

    private readonly PagedList<FeedPost> _reels;
    private ReelView _current;
    private ReelView _next;
    private int _index = -1;
    private int _wheel;
    private long _movedAt;

    public ReelsPage()
    {
        InitializeComponent();
        _reels = App.Services.GetRequiredService<InstagramLists>().Reels();
        (_current, _next) = (First, Second);
        State.Source = _reels;
        _reels.Items.CollectionChanged += OnReelsChanged;
        Loaded += (_, _) => Focus(FocusState.Programmatic);
        ShowButtons();
    }

    public bool IsOnScreen
    {
        get;
        set
        {
            field = value;
            _current.MediaView.IsActive = value;
            if (value)
            {
                ShowFriends();
                TakeFocus();
            }
        }
    }

    public void GoToTopOrRefresh()
    {
        _index = -1;
        _ = _reels.RefreshAsync();
        TakeFocus();
    }

    public bool CloseTop() => false;

    /// <summary>The keys only arrive here while the focus is in this page. An open side panel, menu or dialog keeps it.</summary>
    private void TakeFocus() => DispatcherQueue.TryEnqueue(() =>
    {
        // Only now, because a panel that closes and a sidebar item that was pressed move the focus after they tell the page.
        if (IsLoaded && IsOnScreen && FocusManager.GetFocusedElement(XamlRoot) is var focused
            && (focused is null || (focused is UIElement element
                && Show.Parent<ReelsPage>(element) is null
                && Show.Parent<NavigationView>(element) is not null
                && Show.Parent<SidePanel>(element) is not { IsOpen: true })))
        {
            Focus(FocusState.Programmatic);
        }
    });

    private void OnReelsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_reels.Count == 0)
        {
            return;
        }

        // Only the first page has something to say. Later ones load as the user moves on.
        State.Source = null;
        State.Visibility = Visibility.Collapsed;
        if (_index < 0)
        {
            _index = 0;
            _current.Post = _reels.Items[0];
            _current.MediaView.IsActive = IsOnScreen;
            Motion.FadeIn(_current);
            ShowFriends();
        }

        PrepareNext();
    }

    private void Move(int step)
    {
        var index = _index + step;
        if (index < 0 || Stopwatch.GetElapsedTime(_movedAt) < Pause)
        {
            return;
        }

        _movedAt = Stopwatch.GetTimestamp();
        if (index >= _reels.Count)
        {
            // The last try may have failed or brought nothing new, and nothing else asks again.
            _ = _reels.LoadMoreAsync();
            return;
        }

        _index = index;
        (_current, _next) = (_next, _current);
        _current.Post = _reels.Items[index];
        var height = (float)Root.ActualHeight + 16;
        Canvas.SetZIndex(_current, 1);
        Canvas.SetZIndex(_next, 0);
        _next.MediaView.IsActive = false;
        if (FocusManager.GetFocusedElement(XamlRoot) is UIElement focused && Show.Parent<ReelView>(focused) == _next)
        {
            // Otherwise it goes to whatever comes after the disabled view.
            Focus(FocusState.Programmatic);
        }

        _current.IsEnabled = _current.IsHitTestVisible = true;
        _next.IsEnabled = _next.IsHitTestVisible = false;
        _current.MediaView.IsActive = IsOnScreen;
        Motion.SlideVertically(_current, 0, from: step * height);
        Motion.SlideVertically(_next, -step * height);
        ShowButtons();
        ShowFriends();
        if (Show.Window.HasCommentsBeside)
        {
            Show.Window.OpenComments(_current.Post!, takeFocus: false);
        }

        // Once it is out of sight, it gets the reel after this one.
        DispatcherQueue.TryEnqueue(async () =>
        {
            await Task.Delay(Pause);
            PrepareNext();
        });
        if (_reels.Count - index < 4)
        {
            _ = _reels.LoadMoreAsync();
        }
    }

    private void ShowFriends()
    {
        var (view, reel) = (_current, _current.Post);
        if (reel is not null)
        {
            _ = view.FriendBubbles.ShowAsync(() => IsOnScreen && view == _current && view.Post == reel);
        }
    }

    private void PrepareNext()
    {
        ShowButtons();
        if (Stopwatch.GetElapsedTime(_movedAt) < Pause)
        {
            return;
        }

        // Out of sight below. It must stay visible, or its picture would not load.
        Motion.SlideVertically(_next, (float)Root.ActualHeight + 16, animate: false);
        _next.IsEnabled = _next.IsHitTestVisible = false;
        if (_index + 1 < _reels.Count)
        {
            _next.Post = _reels.Items[_index + 1];
            _next.MediaView.Prepare();
        }
    }

    private void ShowButtons()
    {
        var (hasPrevious, hasNext) = (_index > 0, _index + 1 < _reels.Count);
        if ((!hasPrevious && PreviousButton.FocusState != FocusState.Unfocused) || (!hasNext && NextButton.FocusState != FocusState.Unfocused))
        {
            // Otherwise it goes to the sidebar, and the arrow keys with it.
            Focus(FocusState.Programmatic);
        }

        PreviousButton.Visibility = Show.When(hasPrevious);
        NextButton.Visibility = Show.When(hasNext);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Root.Clip = new RectangleGeometry { Rect = new(0, 0, e.NewSize.Width, e.NewSize.Height) };
        Motion.SlideVertically(_next, (float)e.NewSize.Height + 16, animate: false);
    }

    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        var wheel = e.GetCurrentPoint(this).Properties;
        if (wheel.IsHorizontalMouseWheel || Show.Window.Lens.Takes(e))
        {
            return;
        }

        // A touchpad sends many small steps, and keeps rolling after the fingers left.
        var delta = wheel.MouseWheelDelta;
        _wheel = Math.Sign(delta) == Math.Sign(_wheel) ? _wheel + delta : delta;
        if (Math.Abs(_wheel) >= NotchDelta)
        {
            Move(_wheel < 0 ? 1 : -1);
            _wheel = 0;
        }

        e.Handled = true;
    }

    private void OnSwiped(object sender, ManipulationCompletedRoutedEventArgs e)
    {
        if (Math.Abs(e.Cumulative.Translation.Y) > 60)
        {
            Move(e.Cumulative.Translation.Y < 0 ? 1 : -1);
        }
    }

    // Buttons keep their own presses. Any other one brings the keys back from the comments or the sidebar.
    private void OnPointerPressed(object sender, PointerRoutedEventArgs e) => Focus(FocusState.Programmatic);

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (Show.IsControlDown)
        {
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Down or VirtualKey.PageDown:
                Move(1);
                break;
            case VirtualKey.Up or VirtualKey.PageUp:
                Move(-1);
                break;
            case VirtualKey.Space when e.OriginalSource is not (Button or MediaView):
                _current.MediaView.TogglePlaying();
                break;
            case VirtualKey.Left or VirtualKey.Right:
                _current.MediaView.Jump(forward: e.Key == VirtualKey.Right);
                break;
            case VirtualKey.M:
                SoundControl.Toggle();
                break;
            case VirtualKey.L when _current.Post is not null:
                _current.ToggleLike();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnPreviousClick(object sender, RoutedEventArgs e) => Move(-1);

    private void OnNextClick(object sender, RoutedEventArgs e) => Move(1);
}
