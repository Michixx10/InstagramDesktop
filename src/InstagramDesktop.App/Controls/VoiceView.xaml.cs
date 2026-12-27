using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace InstagramDesktop.App.Controls;

/// <summary>Plays a voice message or the music of a note. Only one plays at a time.</summary>
public sealed partial class VoiceView : UserControl
{
    public static readonly DependencyProperty AddressProperty = DependencyProperty.Register(
        nameof(Address), typeof(string), typeof(VoiceView), new PropertyMetadata("", (view, e) => ((VoiceView)view).Set(Uri.TryCreate((string)e.NewValue, UriKind.Absolute, out var address) ? address : null, 0)));

    private static VoiceView? s_playing;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private Uri? _address;
    private double _seconds;
    private double? _start;
    private MediaPlayer? _player;

    public VoiceView()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => ShowPosition();
        Unloaded += (_, _) => Stop();
    }

    /// <summary>The address of what it plays.</summary>
    public string Address
    {
        get => (string)GetValue(AddressProperty);
        set => SetValue(AddressProperty, value);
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
        PlayButton.IsEnabled = address is not null;
        ShowPosition();
    }

    private void Stop()
    {
        _timer.Stop();
        _player?.Dispose();
        _player = null;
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
        var position = session?.Position.TotalSeconds ?? 0;
        Progress.Value = length > 0 ? Math.Min(1, position / length) : 0;
        Time.Text = length > 0 ? $"{TimeSpan.FromSeconds(position > 0 ? length - position : length):m\\:ss}" : "";
    }

    private void SetIcon(bool isPlaying)
    {
        PlayIcon.Glyph = isPlaying ? "\uF8AE" : "\uF5B0";
        AutomationProperties.SetName(PlayButton, isPlaying ? "Pause" : "Play");
    }

    private void OnPlayClick(object sender, RoutedEventArgs e) => Toggle();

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

        if (_player is null)
        {
            s_playing?.Stop();
            s_playing = this;
            var source = MediaSource.CreateFromUri(_address);
            var player = _player = new MediaPlayer { Source = _start is { } start ? new MediaPlaybackItem(source, TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(_seconds)) : source };
            player.CommandManager.IsEnabled = false;
            player.MediaEnded += (_, _) => DispatcherQueue.TryEnqueue(() => StopIf(player));
            player.MediaFailed += (_, args) => DispatcherQueue.TryEnqueue(() =>
            {
                Trace.TraceWarning($"A recording could not be played: {args.Error}");
                StopIf(player);
            });
        }

        MiniPlayer.Pause();
        _player.Play();
        _timer.Start();
        SetIcon(isPlaying: true);
    }

    private void StopIf(MediaPlayer player)
    {
        if (_player == player)
        {
            Stop();
        }
    }
}
