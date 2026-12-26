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
            }
        }
    }

    public void GoToTopOrRefresh()
    {
        _index = -1;
        _ = _reels.RefreshAsync();
    }

    public bool CloseTop() => false;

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
        if (index < 0 || index >= _reels.Count || Stopwatch.GetElapsedTime(_movedAt) < Pause)
        {
            return;
        }

        _movedAt = Stopwatch.GetTimestamp();
        _index = index;
        (_current, _next) = (_next, _current);
        _current.Post = _reels.Items[index];
        var height = (float)Root.ActualHeight + 16;
        Canvas.SetZIndex(_current, 1);
        Canvas.SetZIndex(_next, 0);
        _next.MediaView.IsActive = false;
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
        PreviousButton.Visibility = Show.When(_index > 0);
        NextButton.Visibility = Show.When(_index + 1 < _reels.Count);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Root.Clip = new RectangleGeometry { Rect = new(0, 0, e.NewSize.Width, e.NewSize.Height) };
        Motion.SlideVertically(_next, (float)e.NewSize.Height + 16, animate: false);
    }

    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        // A touchpad sends many small steps, and keeps rolling after the fingers left.
        var delta = e.GetCurrentPoint(this).Properties.MouseWheelDelta;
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

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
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
            case VirtualKey.M:
                _current.MediaView.ToggleSound();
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
