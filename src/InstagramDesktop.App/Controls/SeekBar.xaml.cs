using System.Numerics;
using InstagramDesktop.App.Views;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.Media.Playback;

namespace InstagramDesktop.App.Controls;

/// <summary>How far a video is, to go to another part of it. It lies on the video and shows while the pointer is there.</summary>
public sealed partial class SeekBar : UserControl
{
    private const double Skip = 5;

    // How far it sinks when it goes.
    private const float Depth = 12;

    // The last picture. Right at the end, a video that waits would show nothing.
    private const double BeforeEnd = 0.1;

    // Windows does not say so if it never gets to a place.
    private const long LongestSeek = 2000;

    // A finger has to leave the video to reach for this.
    private static readonly TimeSpan CloseAfterTouch = TimeSpan.FromSeconds(3);

    // The line moves on for a little longer than until it hears of the player again, so it never stands still in between.
    private static readonly TimeSpan Ahead = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan BehindMouse = TimeSpan.FromMilliseconds(60);

    private static readonly SettingsStore s_settings = App.Services.GetRequiredService<SettingsStore>();

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _closing = new() { Interval = CloseAfterTouch };

    // Where the user wants to go, for as long as the video is not there, and what it was last told.
    private double? _target;
    private double _asked;
    private long _askedAt;
    private bool _isPointerOver;
    private bool _isOverParts;
    private bool _hasKeys;
    private bool _isHeld;
    private bool _goesOn;

    // While the slider follows the video, and not the user.
    private bool _isShowing;

    public SeekBar()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Update();
        _closing.Tick += (_, _) => SetPointerOver(false);
        Room.SizeChanged += (_, _) => Update();

        // The slider keeps these for itself.
        Place.AddHandler(PointerPressedEvent, new PointerEventHandler(OnPlacePressed), handledEventsToo: true);
        Place.AddHandler(PointerCaptureLostEvent, new PointerEventHandler(OnPlaceReleased), handledEventsToo: true);
    }

    /// <summary>How much higher than without it something has to stand that would be in its way. The user can do without it.</summary>
    public static double Space => s_settings.Current.ShowsPlayBar ? 36 : 0;

    /// <summary>What plays the video. Take it away before it is disposed.</summary>
    public MediaPlayer? Player
    {
        get;
        set
        {
            field?.PlaybackSession.SeekCompleted -= OnArrived;
            field = value;
            _target = null;
            _isHeld = false;
            Place.IsTabStop = s_settings.Current.ShowsPlayBar;
            if (value is null)
            {
                _timer.Stop();
            }
            else
            {
                value.PlaybackSession.SeekCompleted += OnArrived;
                _timer.Start();
            }

            Update();
        }
    }

    /// <summary>A thin line somewhere else that shows how far the video is while this does not.</summary>
    public ProgressBar? Line { get; set; }

    /// <summary>While something else is in the same place, this stays away.</summary>
    public bool IsCovered
    {
        get;
        set
        {
            field = value;
            ShowOrHide();
        }
    }

    /// <summary>What makes the video darker behind this, for as long as it shows.</summary>
    public UIElement? Shade { get; set; }

    private double Length => Player?.PlaybackSession.NaturalDuration.TotalSeconds ?? 0;

    /// <summary>Goes back or forward by five seconds.</summary>
    public void Jump(bool forward)
    {
        GoTo((_target ?? Player?.PlaybackSession.Position.TotalSeconds ?? 0) + (forward ? Skip : -Skip));
        Motion.SlideTo(forward ? ForwardText : BackText, 0, from: forward ? 6 : -6);
    }

    /// <summary>Shows this while the pointer is over the video. Call it when it comes and when it leaves.</summary>
    public void Follow(PointerDeviceType device, bool isOver)
    {
        _closing.Stop();
        if (!isOver && device == PointerDeviceType.Touch)
        {
            _closing.Start();
        }
        else
        {
            SetPointerOver(isOver);
        }
    }

    private void SetPointerOver(bool isOver)
    {
        _closing.Stop();
        _isPointerOver = isOver;
        ShowOrHide();
    }

    private void ShowOrHide()
    {
        var isShown = s_settings.Current.ShowsPlayBar && !IsCovered && (_isPointerOver || _hasKeys || _isHeld);
        Parts.IsHitTestVisible = isShown;
        Motion.FadeTo(Parts, isShown ? 1 : 0);
        Motion.SlideVertically(Parts, isShown ? 0 : Depth);
        foreach (var (other, opacity) in new (UIElement?, float)[] { (Line, isShown ? 0 : 1), (Shade, isShown ? 1 : 0) })
        {
            if (other is not null)
            {
                Motion.FadeTo(other, opacity);
            }
        }

        var isInUse = _isOverParts || _hasKeys || _isHeld;
        Motion.ScaleTo(Track, new Vector3(1, isInUse ? 1.5f : 1, 1));
        Motion.ScaleTo(Knob, _isHeld ? 1.25f : isInUse ? 1 : 0.7f);
    }

    /// <summary>One step after the other. While the video is on its way to a place, only the newest wish is kept.</summary>
    private void GoTo(double seconds)
    {
        if (Length == 0)
        {
            return;
        }

        var isOnTheWay = _target is not null && Environment.TickCount64 - _askedAt < LongestSeek;
        _target = Math.Clamp(seconds, 0, Math.Max(0, Length - BeforeEnd));
        if (!isOnTheWay)
        {
            Ask();
        }

        Update();
    }

    private void Ask()
    {
        _asked = _target!.Value;
        _askedAt = Environment.TickCount64;
        Player!.PlaybackSession.Position = TimeSpan.FromSeconds(_asked);
    }

    private void OnArrived(MediaPlaybackSession session, object args) => DispatcherQueue.TryEnqueue(() =>
    {
        if (_target is null || Player?.PlaybackSession != session)
        {
            return;
        }

        if (_target != _asked)
        {
            Ask();
        }
        else
        {
            _target = null;
            Update();
        }
    });

    private void Update()
    {
        var length = Length;
        var position = Math.Min(length, _target ?? Player?.PlaybackSession.Position.TotalSeconds ?? 0);
        Line?.Value = length > 0 ? position / length : 0;
        _isShowing = true;
        Place.Maximum = Math.Max(length, 1);
        Place.Value = position;
        _isShowing = false;
        Time.Text = $"{TimeSpan.FromSeconds(position):m\\:ss} / {TimeSpan.FromSeconds(length):m\\:ss}";
        MoveLine(position / Place.Maximum);
    }

    /// <summary>The player is only asked a few times a second. In between, the line goes on by itself, as fast as the video.</summary>
    private void MoveLine(double part)
    {
        var width = Room.ActualWidth;
        var isPlaying = _target is null && Player?.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;
        if (isPlaying && Motion.CanMove)
        {
            part += Ahead.TotalSeconds * Player!.PlaybackSession.PlaybackRate / Place.Maximum;
        }

        var x = width * Math.Min(part, 1);
        foreach (var (shape, place) in new (UIElement, float)[] { (Fill, (float)(x - width)), (Knob, (float)x) })
        {
            if (isPlaying || _isHeld)
            {
                Motion.FlowTo(shape, from: null, place, _isHeld ? BehindMouse : Ahead);
            }
            else
            {
                Motion.SlideTo(shape, place);
            }
        }
    }

    private void OnPlaceChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_isShowing)
        {
            GoTo(e.NewValue);
        }
    }

    private void OnPlacePressed(object sender, PointerRoutedEventArgs e)
    {
        // The sound would come in pieces while the user looks for a place.
        _isHeld = true;
        _goesOn = Player?.PlaybackSession.PlaybackState is not (null or MediaPlaybackState.Paused);
        Player?.Pause();
        ShowOrHide();
    }

    private void OnPlaceReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_isHeld)
        {
            _isHeld = false;
            ShowOrHide();
            if (_goesOn)
            {
                Player?.Play();
            }
        }
    }

    private void OnGotFocus(object sender, RoutedEventArgs e)
    {
        _hasKeys = e.OriginalSource is Control { FocusState: FocusState.Keyboard };
        ShowOrHide();
    }

    private void OnLostFocus(object sender, RoutedEventArgs e)
    {
        _hasKeys = false;
        ShowOrHide();
    }

    private void OnPartsEntered(object sender, PointerRoutedEventArgs e)
    {
        _isOverParts = true;
        ShowOrHide();
    }

    private void OnPartsExited(object sender, PointerRoutedEventArgs e)
    {
        _isOverParts = false;
        ShowOrHide();
    }

    private void OnBackClick(object sender, RoutedEventArgs e) => Jump(forward: false);

    private void OnForwardClick(object sender, RoutedEventArgs e) => Jump(forward: true);

    // On a narrow video, the slider needs the space.
    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Time.Visibility = Show.When(e.NewSize.Width >= 220);

    // What is behind this would pause the video, like it or move the window.
    private void OnPointerPressed(object sender, PointerRoutedEventArgs e) => e.Handled = true;

    private void OnTapped(object sender, TappedRoutedEventArgs e) => e.Handled = true;

    private void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e) => e.Handled = true;
}
