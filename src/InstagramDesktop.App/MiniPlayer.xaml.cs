using System.Runtime.InteropServices;
using InstagramDesktop.App.Controls;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;
using Windows.Media.Playback;

namespace InstagramDesktop.App;

/// <summary>A small window with one video. It stays on top of everything while the user does something else.</summary>
public sealed partial class MiniPlayer : Window
{
    private const double LongSide = 440;
    private const double Gap = 16;

    // A hand is never quite still while it clicks.
    private const int SmallestMove = 5;

    private static MiniPlayer? s_open;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private FeedPost _post = null!;
    private MediaPlayer? _player;
    private (PointInt32 Pointer, PointInt32 Window)? _pressedAt;
    private bool _isMoving;

    private MiniPlayer()
    {
        InitializeComponent();
        AppWindow.SetIcon(MainWindow.IconFile);
        AppWindow.IsShownInSwitchers = false;
        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.IsAlwaysOnTop = true;
        presenter.IsMaximizable = presenter.IsMinimizable = false;
        presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
        _timer.Tick += (_, _) => Update();
        _timer.Start();
        Closed += (_, _) =>
        {
            s_open = null;
            _timer.Stop();
            Release();
        };
    }

    public static bool IsOpen => s_open is not null;

    /// <summary>Goes on with a video that already plays somewhere else.</summary>
    /// <param name="player">Belongs to this window from now on.</param>
    public static void Open(FeedPost post, PostMedia media, MediaPlayer player)
    {
        var isNew = s_open is null;
        var window = s_open ??= new MiniPlayer();
        window.Release();
        window._post = post;
        window._player = player;
        window.Screen.SetMediaPlayer(player);
        window.Place(media.Ratio, isNew);
        AutomationProperties.SetName(window.Screen, $"Video by {post.Username}");
        window.Activate();
        player.Play();
        window.Update();
    }

    /// <summary>Only one video plays at a time.</summary>
    public static void Pause() => s_open?._player?.Pause();

    public static void CloseAny() => s_open?.Close();

    private void Place(double ratio, bool isNew)
    {
        var owner = Show.Window;
        var scale = owner.Content.XamlRoot.RasterizationScale;
        var (width, height) = ratio > 1 ? (LongSide / ratio, LongSide) : (LongSide, LongSide * ratio);
        var size = new SizeInt32((int)(width * scale), (int)(height * scale));
        if (isNew)
        {
            var screen = DisplayArea.GetFromWindowId(owner.AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
            AppWindow.Move(new PointInt32(screen.X + screen.Width - size.Width - (int)(Gap * scale), screen.Y + screen.Height - size.Height - (int)(Gap * scale)));
        }

        AppWindow.Resize(size);
    }

    private void Release()
    {
        if (_player is null)
        {
            return;
        }

        Screen.SetMediaPlayer(null);
        var source = _player.Source as IDisposable;
        _player.Dispose();
        source?.Dispose();
        _player = null;
    }

    private bool IsPlaying => _player?.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;

    private void Toggle()
    {
        if (IsPlaying)
        {
            _player!.Pause();
        }
        else
        {
            MediaView.StopAny();
            _player?.Play();
        }

        Update();
    }

    private void Update()
    {
        if (_player?.PlaybackSession is not { } session)
        {
            return;
        }

        Progress.Value = session.NaturalDuration > TimeSpan.Zero ? session.Position / session.NaturalDuration : 0;
        PlayIcon.Glyph = IsPlaying ? "\uF8AE" : "\uF5B0";
        AutomationProperties.SetName(PlayButton, IsPlaying ? "Pause" : "Play");

        // The sound is one choice for the whole app.
        _player.IsMuted = MediaView.IsSoundOff;
        SoundIcon.Glyph = MediaView.IsSoundOff ? "\uE74F" : "\uE767";
        AutomationProperties.SetName(SoundButton, MediaView.IsSoundOff ? "Turn sound on" : "Turn sound off");
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        // The window has no title bar, so it moves wherever it is held.
        GetCursorPos(out var pointer);
        _pressedAt = (pointer, AppWindow.Position);
        _isMoving = false;
        Root.CapturePointer(e.Pointer);
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_pressedAt is not { } start)
        {
            return;
        }

        GetCursorPos(out var pointer);
        var (x, y) = (pointer.X - start.Pointer.X, pointer.Y - start.Pointer.Y);
        _isMoving |= Math.Abs(x) >= SmallestMove || Math.Abs(y) >= SmallestMove;
        if (_isMoving)
        {
            AppWindow.Move(new PointInt32(start.Window.X + x, start.Window.Y + y));
        }
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_pressedAt is null)
        {
            return;
        }

        _pressedAt = null;
        Root.ReleasePointerCaptures();
        if (!_isMoving)
        {
            Toggle();
        }
    }

    private void OnPointerEntered(object sender, PointerRoutedEventArgs e) => Motion.FadeTo(Controls, 1);

    private void OnPointerExited(object sender, PointerRoutedEventArgs e) => Motion.FadeTo(Controls, 0);

    private void OnGotFocus(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is Control { FocusState: FocusState.Keyboard })
        {
            Motion.FadeTo(Controls, 1);
        }
    }

    private void OnPlayClick(object sender, RoutedEventArgs e) => Toggle();

    private void OnSoundClick(object sender, RoutedEventArgs e)
    {
        MediaView.IsSoundOff = !MediaView.IsSoundOff;
        Update();
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        var post = _post;
        Close();
        Show.Window.Restore();
        Show.Window.OpenPost(post);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnCloseKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => Close();

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out PointInt32 point);
}
