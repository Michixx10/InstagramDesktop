using System.Diagnostics;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Creation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace InstagramDesktop.App.Controls;

/// <summary>Plays a voice message or the music of a note. Only one plays at a time.</summary>
public sealed partial class VoiceView : UserControl
{
    public static readonly DependencyProperty AddressProperty = DependencyProperty.Register(
        nameof(Address), typeof(string), typeof(VoiceView), new PropertyMetadata("", (view, e) => ((VoiceView)view).Set(Uri.TryCreate((string)e.NewValue, UriKind.Absolute, out var address) ? address : null, 0)));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(VoiceView), new PropertyMetadata(null));

    // As on Instagram's website.
    private const int BarCount = 28;
    private const double BarStep = 6;
    private const double TallestBar = 50;

    private static VoiceView? s_playing;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private Uri? _address;
    private double _seconds;
    private double? _start;
    private MediaPlayer? _player;

    // Where the user wants to go on, as a part of the whole, until the player is there.
    private double? _target;
    private bool _isHeld;
    private bool _isShowing;

    public VoiceView()
    {
        InitializeComponent();

        // The slider keeps these to itself.
        Place.AddHandler(PointerPressedEvent, new PointerEventHandler(OnPlacePressed), handledEventsToo: true);
        Place.AddHandler(PointerReleasedEvent, new PointerEventHandler(OnPlaceReleased), handledEventsToo: true);
        Place.AddHandler(PointerCaptureLostEvent, new PointerEventHandler(OnPlaceReleased), handledEventsToo: true);
        _timer.Tick += (_, _) => ShowPosition();
        Unloaded += (_, _) => Stop();
    }

    /// <summary>The address of what it plays.</summary>
    public string Address
    {
        get => (string)GetValue(AddressProperty);
        set => SetValue(AddressProperty, value);
    }

    /// <summary>What is behind it. With waves, the button and the time are cut out of their shapes in this colour.</summary>
    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    /// <summary>For bindings, which cannot read an address themselves.</summary>
    public static string ToText(Uri? address) => address?.AbsoluteUri ?? "";

    /// <summary>Only shows the play button.</summary>
    public bool IsSmall
    {
        get;
        set
        {
            field = value;
            Width = value ? 36 : 220;
            Progress.Visibility = Time.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>Shows a voice message the way Instagram does, with bars that are as high as it is loud.</summary>
    public void ShowWave(IReadOnlyList<double> loudness)
    {
        Progress.Visibility = Visibility.Collapsed;
        Disc.Visibility = Wave.Visibility = Place.Visibility = Visibility.Visible;
        Width = double.NaN;
        (Wave.Width, Wave.Height) = ((BarCount * BarStep) - 3, TallestBar);
        (Pill.Width, Pill.Height) = (44, 24);
        (PlayButton.Width, PlayButton.Height, PlayIcon.FontSize) = (32, 32, 12);
        Time.FontSize = 13;
        Follow(PlayIcon, IconElement.ForegroundProperty, nameof(Fill));
        Follow(Time, TextBlock.ForegroundProperty, nameof(Fill));
        Follow(Pill, Border.BackgroundProperty, nameof(Foreground));
        Wave.Children.Clear();
        foreach (var (place, level) in VoiceSound.Bars(loudness, BarCount).Index())
        {
            var bar = new Rectangle { Width = 3, Height = Math.Max(4, level * TallestBar), RadiusX = 1.5, RadiusY = 1.5, OpacityTransition = new ScalarTransition() };
            Canvas.SetLeft(bar, place * BarStep);
            Canvas.SetTop(bar, (TallestBar - bar.Height) / 2);
            Follow(bar, Shape.FillProperty, nameof(Foreground));
            Wave.Children.Add(bar);
        }

        void Follow(FrameworkElement part, DependencyProperty property, string mine) => part.SetBinding(property, new Binding { Path = new PropertyPath(mine), Source = this });
    }

    /// <summary>Stops the recording that plays right now, wherever it is.</summary>
    public static void StopAny() => s_playing?.Stop();

    /// <param name="seconds">How long it is, or 0 if that is not known yet.</param>
    /// <param name="start">Where to start, in seconds, if only a part of the recording is to be played.</param>
    public void Set(Uri? address, double seconds, double? start = null)
    {
        Stop();
        _address = address;
        _seconds = seconds;
        _start = start;
        PlayButton.IsEnabled = Place.IsEnabled = address is not null;
        ShowPosition();
    }

    private void Stop()
    {
        _timer.Stop();
        if (_player is not null)
        {
            Players.End(_player);
            _player = null;
        }

        _target = null;
        ShowPosition();
        SetIcon(isPlaying: false);
        if (s_playing == this)
        {
            s_playing = null;
        }
    }

    private void ShowPosition()
    {
        var session = _player?.PlaybackSession;
        var length = session?.NaturalDuration.TotalSeconds is > 0 and var known ? known : _seconds;
        var position = _target * length ?? session?.Position.TotalSeconds ?? 0;
        var part = Progress.Value = length > 0 ? Math.Min(1, position / length) : 0;
        foreach (var (place, bar) in Wave.Children.Index())
        {
            bar.Opacity = (_player is null && _target is null) || place < part * BarCount ? 1 : 0.4;
        }

        _isShowing = true;
        Place.Value = part;
        _isShowing = false;

        Time.Text = length > 0 ? $"{TimeSpan.FromSeconds(position > 0 ? length - position : length):m\\:ss}" : "";
    }

    private void SetIcon(bool isPlaying)
    {
        PlayIcon.Glyph = isPlaying ? "\uF8AE" : "\uF5B0";
        AutomationProperties.SetName(PlayButton, isPlaying ? "Pause" : "Play");
    }

    private void OnPlayClick(object sender, RoutedEventArgs e) => Toggle();

    private void OnPlacePressed(object sender, PointerRoutedEventArgs e)
    {
        // The right button opens the menu of the message.
        if (e.GetCurrentPoint(Place).Properties.IsLeftButtonPressed)
        {
            Hold();
        }
    }

    private void Hold()
    {
        // It waits in silence, and goes on from where the user lets go.
        _isHeld = true;
        _player?.Pause();
        _target = Place.Value;
        ShowPosition();
    }

    private void OnPlaceReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_isHeld)
        {
            _isHeld = false;
            Play();
        }
    }

    private void OnPlaceChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isShowing)
        {
            return;
        }

        _target = e.NewValue;
        ShowPosition();

        // The slider moves before it tells about the press. Only without one, this comes from the keyboard.
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_isHeld && _target is not null)
            {
                Play();
            }
        });
    }

    /// <summary>Plays it, or pauses it if it plays already.</summary>
    public void Toggle()
    {
        if (_address is null)
        {
            return;
        }

        if (_player?.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
        {
            _player.Pause();
            SetIcon(isPlaying: false);
            return;
        }

        Play();
    }

    private void Play()
    {
        if (_address is null)
        {
            return;
        }

        if (_player is null)
        {
            s_playing?.Stop();
            s_playing = this;
            var source = MediaSource.CreateFromUri(_address);
            var player = _player = new MediaPlayer { Source = _start is { } start ? new MediaPlaybackItem(source, TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(_seconds)) : source };
            player.CommandManager.IsEnabled = false;
            player.MediaOpened += (_, _) => DispatcherQueue.TryEnqueue(() => GoOn(player));
            player.PlaybackSession.SeekCompleted += (_, _) => DispatcherQueue.TryEnqueue(() => Arrive(player));
            player.MediaEnded += (_, _) => DispatcherQueue.TryEnqueue(() => StopIf(player));
            player.MediaFailed += (_, args) => DispatcherQueue.TryEnqueue(() =>
            {
                Trace.TraceWarning($"A recording could not be played: {args.Error}");
                StopIf(player);
            });
        }

        MiniPlayer.Pause();
        GoOn(_player);
        _timer.Start();
        SetIcon(isPlaying: true);
    }

    private void GoOn(MediaPlayer player)
    {
        var session = player.PlaybackSession;
        if (_player != player || _isHeld)
        {
            return;
        }

        if (_target is { } part)
        {
            if (session.NaturalDuration == TimeSpan.Zero)
            {
                // Before it is open, there is nothing to move in. It comes back here then.
                return;
            }

            session.Position = part * session.NaturalDuration;
        }

        player.Play();
    }

    private void Arrive(MediaPlayer player)
    {
        if (_player == player && !_isHeld)
        {
            _target = null;
        }
    }

    private void StopIf(MediaPlayer player)
    {
        if (_player == player)
        {
            Stop();
        }
    }
}
