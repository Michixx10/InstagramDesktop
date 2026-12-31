using InstagramDesktop.App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace InstagramDesktop.App.Controls;

/// <summary>A GIF that plays by itself, again and again. Instagram has them as videos without sound.</summary>
public sealed partial class GifView : UserControl
{
    // Players take a lot of memory, so only those near the view exist.
    private const double Near = 80;
    private const double Far = 300;

    private readonly Uri _video;
    private readonly MediaPlayerElement _screen = new() { IsTabStop = false, Opacity = 0, Stretch = Stretch.UniformToFill };
    private MediaPlayer? _player;
    private XamlRoot? _root;
    private bool _isNear;

    public GifView(Uri video)
    {
        _video = video;
        Content = _screen;
        IsHitTestVisible = false;
        IsTabStop = false;
        EffectiveViewportChanged += (_, e) =>
        {
            _isNear = e.BringIntoViewDistanceY < (_player is null ? Near : Far);
            Update();
        };
        Loaded += (_, _) =>
        {
            Unfollow();
            _root = XamlRoot;
            _root.Changed += OnRootChanged;
            Update();
        };
        Unloaded += (_, _) =>
        {
            if (!IsLoaded)
            {
                Unfollow();
                Update();
            }
        };
    }

    private void Unfollow()
    {
        _root?.Changed -= OnRootChanged;
        _root = null;
    }

    private void OnRootChanged(XamlRoot root, XamlRootChangedEventArgs e) => Update();

    /// <summary>Plays while somebody can see it, which is not the case while the app is only next to the clock.</summary>
    private void Update()
    {
        var plays = _isNear && _root is { IsHostVisible: true };
        if (plays && _player is null)
        {
            Play();
        }
        else if (!plays && _player is { } player)
        {
            _player = null;
            _screen.Opacity = 0;
            _screen.SetMediaPlayer(null);
            Players.End(player);
        }
    }

    private void Play()
    {
        var player = _player = new MediaPlayer { AutoPlay = Motion.CanMove, IsLoopingEnabled = true, IsMuted = true, Source = MediaSource.CreateFromUri(_video) };
        player.CommandManager.IsEnabled = false;
        _screen.SetMediaPlayer(player);

        // Before its first picture a video is black.
        player.PlaybackSession.PlaybackStateChanged += (session, _) =>
        {
            if (session.PlaybackState is MediaPlaybackState.Playing or MediaPlaybackState.Paused)
            {
                DispatcherQueue.TryEnqueue(() => _screen.Opacity = _player == player ? 1 : _screen.Opacity);
            }
        };
    }
}
