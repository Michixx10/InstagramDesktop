using System.Diagnostics;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure.Media;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.System;

namespace InstagramDesktop.App.Controls;

/// <summary>The photos and videos of a post. Several of them slide sideways.</summary>
public sealed partial class MediaView : UserControl
{
    // Taller media is cropped, like on instagram.com, so a post fits on the screen.
    private const double TallestRatio = 1.25;
    private const int MostDots = 10;

    // Only one video or song plays at a time.
    private static MediaView? s_playing;

    // How fast videos play is one choice for the whole feed. It is 1 again after the app starts.
    private static readonly double[] Speeds = [0.5, 0.75, 1, 1.25, 1.5, 2];
    private static double s_speed = 1;
    private const double HeldSpeed = 2;
    private static readonly TimeSpan HoldAfter = TimeSpan.FromMilliseconds(350);

    // A post that is only passed by is not worth a question to Instagram.
    private static readonly TimeSpan SongStay = TimeSpan.FromMilliseconds(300);

    private static readonly VideoLoader s_loader = App.Services.GetRequiredService<VideoLoader>();
    private static readonly InstagramLists s_lists = App.Services.GetRequiredService<InstagramLists>();

    private readonly DispatcherTimer _holdTimer = new() { Interval = HoldAfter };
    private readonly PointerEventHandler _onLetGo;
    private UIElement? _holdRoot;
    private Pointer? _holding;
    private bool _isHeld;
    private long _heldUntil;

    private IReadOnlyList<PostMedia> _media = [];
    private FeedPost? _post;
    private int _index;

    // While a button or a key moves the slides, and not the user's fingers.
    private bool _isSliding;
    private bool _isActive;
    private bool _isPointerOver;
    private MediaPlayer? _player;
    private MediaPlayerElement? _screen;

    // Goes on while the user looks at the other photos of the post.
    private MediaPlayer? _song;

    // While enough of a video loads to start it.
    private LoadingVideo? _loading;
    private Task _creation = Task.CompletedTask;
    private bool _playsWhenLoaded;

    public MediaView()
    {
        InitializeComponent();
        Seek.Line = Line;
        Seek.Shade = Shade;
        Sound.OpenChanged += isOpen => Seek.IsCovered = isOpen;
        _onLetGo = (_, _) => EndHold();
        _holdTimer.Tick += (_, _) => Hold();
        Loaded += (_, _) => PlaceWords();
        Unloaded += (_, _) => Stop();
    }

    /// <summary>A video has taken the place of its still picture, or is gone again.</summary>
    public event Action<bool>? VideoShown;

    /// <summary>Whether this post is the one the user looks at. Its video plays, others do not.</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            _isActive = value;
            PlayIfWanted();
        }
    }

    /// <summary>Which photo or video of the post is on screen.</summary>
    public int Index => _index;

    /// <summary>Takes all the space there is and shows the whole picture, instead of taking the shape of the first one.</summary>
    public bool IsWhole { get; set; }

    /// <summary>White words on the lower part. They are under the buttons, so the volume slider can come out over them.</summary>
    public UIElement? Overlay
    {
        get => Words.Child;
        set
        {
            // The words need the shade all the time, and a higher one.
            Words.Child = value;
            Seek.Shade = null;
            Shade.Height = 260;
            Shade.Opacity = 1;
        }
    }

    private ScrollMode SlideMode => _media.Count > 1 ? ScrollMode.Enabled : ScrollMode.Disabled;

    private Stretch Fit => IsWhole ? Stretch.Uniform : Stretch.UniformToFill;

    /// <summary>Loads the video, so it can start at once when the user gets there.</summary>
    public void Prepare()
    {
        if (_player is null && _media.Count > 0 && _media[_index].Video is { } video)
        {
            CreateWhenLoaded(s_loader.Prepare(video));
        }
    }

    public void TogglePlaying()
    {
        if (_player is null || !_isActive)
        {
            Play();
        }
        else if (_player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
        {
            _player.Pause();
            Motion.FadeTo(PausedMark, 1);
        }
        else
        {
            _player.Play();
            Motion.FadeTo(PausedMark, 0);
        }
    }

    /// <summary>Goes back or forward by five seconds.</summary>
    public void Jump(bool forward) => Seek.Jump(forward);

    /// <summary>Stops the video or song that plays right now, wherever it is.</summary>
    public static void StopAny() => s_playing?.Stop();

    /// <param name="post">Where the media is from. Only then can a video move to the mini player, which leads back to it, and a photo open large.</param>
    public void Show(IReadOnlyList<PostMedia> media, FeedPost? post = null)
    {
        Stop();
        _isActive = false;
        _media = media;
        _post = post;
        _index = 0;
        Slides.HorizontalScrollMode = SlideMode;
        Track.Children.Clear();
        Dots.Children.Clear();
        foreach (var _ in media)
        {
            Track.Children.Add(new Grid { Width = Root.ActualWidth, Height = Root.ActualHeight });
        }

        if (media.Count is > 1 and <= MostDots)
        {
            foreach (var _ in media)
            {
                Dots.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = new SolidColorBrush(Microsoft.UI.Colors.White) });
            }
        }

        // Above the dots, and left of the buttons.
        Seek.Margin = new Thickness(12, 0, 56, Dots.Children.Count > 0 ? 28 : 12);
        InvalidateMeasure();
        GoTo(0, animate: false);
        Motion.FadeTo(Counter, 0);
    }

    /// <summary>Goes straight to one photo or video of the post, or stays if the post does not have it.</summary>
    public void StartAt(string id) => GoTo(_media.ToList().FindIndex(media => media.Id == id), animate: false);

    /// <summary>The first half of a double click has paused or started the video. This reverses it.</summary>
    public void UndoTap()
    {
        if (_media[_index].Video is not null)
        {
            TogglePlaying();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (IsWhole)
        {
            return base.MeasureOverride(availableSize);
        }

        // While a list jumps, it can ask without giving a width. An endless size as the answer would crash the app.
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : ActualWidth;
        var size = new Size(width, _media.Count == 0 ? 0 : width * Math.Min(_media[0].Ratio, TallestRatio));
        base.MeasureOverride(size);
        return size;
    }

    private void GoTo(int index, bool animate = true)
    {
        if (index < 0 || index >= _media.Count)
        {
            return;
        }

        Turn(index);
        Slide(animate);
    }

    /// <summary>Makes another photo or video the current one, without moving the slides.</summary>
    private void Turn(int index)
    {
        StopVideo();
        _index = index;

        // The neighbours load early, so the next slide is there when it moves in.
        for (var i = Math.Max(0, index - 1); i <= Math.Min(_media.Count - 1, index + 1); i++)
        {
            LoadPicture(i);
        }

        for (var i = 0; i < Dots.Children.Count; i++)
        {
            Dots.Children[i].Opacity = i == index ? 1 : 0.45;
        }

        PreviousButton.Visibility = index > 0 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.Visibility = index < _media.Count - 1 ? Visibility.Visible : Visibility.Collapsed;
        CounterText.Text = $"{index + 1}/{_media.Count}";

        var isVideo = _media[index].Video is not null;
        if (isVideo)
        {
            StopSong();
        }

        IsTabStop = isVideo;
        Sound.Visibility = isVideo ? Visibility.Visible : Visibility.Collapsed;
        MiniButton.Visibility = isVideo && _post is not null ? Visibility.Visible : Visibility.Collapsed;
        ZoomButton.Visibility = !isVideo && _post is not null ? Visibility.Visible : Visibility.Collapsed;
        SpeedButton.Visibility = Seek.Visibility = Line.Visibility = Sound.Visibility;
        Shade.Visibility = Views.Show.When(isVideo || Overlay is not null);
        PlaceWords();
        ShowSpeed();
        var position = _media.Count > 1 ? $"{index + 1} of {_media.Count}. " : "";
        AutomationProperties.SetName(this, position + (isVideo ? "Video. " : "Photo. ") + _media[index].Description);
        PlayIfWanted();
    }

    private void PlaceWords() => Words.Margin = new Thickness(0, 0, 0, _media.Count > 0 && _media[_index].Video is not null ? SeekBar.Space : 0);

    private void LoadPicture(int index)
    {
        var slide = (Grid)Track.Children[index];
        if (slide.Children.Count > 0)
        {
            return;
        }

        var picture = new Image { Stretch = Fit, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        picture.ImageOpened += (_, _) => Motion.FadeIn(picture);
        picture.Source = Views.Show.Picture(_media[index].Image, 600);
        slide.Children.Add(picture);
    }

    private void PlayIfWanted()
    {
        // With animation effects off in Windows, or another video in the mini player, videos wait for a click.
        if (_isActive && Motion.CanMove && !MiniPlayer.IsOpen)
        {
            Play();
        }
        else if (!_isActive)
        {
            Stop();
        }

        if (_isActive && _media.Count > 0 && _media[_index].Video is null)
        {
            _ = PlaySongAsync();
        }
    }

    private async Task PlaySongAsync()
    {
        if (_song is null)
        {
            var post = _post;
            if (post is { Song: null })
            {
                await Task.Delay(SongStay);
            }

            if (post is null || !IsStillThere() || await s_lists.SongAsync(post) is not { } song || !IsStillThere() || _song is not null)
            {
                return;
            }

            CreateSong(song);

            bool IsStillThere() => _isActive && _post == post && _media[_index].Video is null && !MiniPlayer.IsOpen;
        }

        if (s_playing != this)
        {
            s_playing?.Stop();
            s_playing = this;
        }

        Sound.Player = _song;
        Sound.Visibility = Visibility.Visible;
    }

    private void CreateSong(PostSong song)
    {
        var player = _song = new MediaPlayer { IsLoopingEnabled = true };
        player.CommandManager.IsEnabled = false;
        player.IsMutedChanged += (_, _) => DispatcherQueue.TryEnqueue(Follow);
        player.MediaFailed += (_, e) => Trace.TraceWarning($"A song could not be played: {e.Error}");
        DispatcherQueue.TryEnqueue(Follow);
        SongName.Set(song.Name, song.Id);
        SongMark.Visibility = Visibility.Visible;
        Motion.FadeIn(SongMark);

        // Without sound there is nothing to play, so the song only loads once the user turns that on.
        void Follow()
        {
            if (_song != player)
            {
                return;
            }

            if (player.IsMuted)
            {
                player.Pause();
                return;
            }

            player.Source ??= new MediaPlaybackItem(MediaSource.CreateFromUri(song.Sound), TimeSpan.FromSeconds(song.Start), TimeSpan.FromSeconds(song.Seconds));
            player.Play();
        }
    }

    private void StopSong()
    {
        if (_song is not { } player)
        {
            return;
        }

        _song = null;
        SongMark.Visibility = Visibility.Collapsed;
        Sound.Visibility = Visibility.Collapsed;
        Sound.Player = null;
        Players.End(player);
        if (s_playing == this)
        {
            s_playing = null;
        }
    }

    private void Play()
    {
        if (_media.Count == 0 || _media[_index].Video is not { } video)
        {
            return;
        }

        if (s_playing != this)
        {
            s_playing?.Stop();
            s_playing = this;
        }

        MiniPlayer.Pause();
        Motion.FadeTo(PausedMark, 0);
        var loading = s_loader.Show(video);
        if (_player is null || _loading is not null)
        {
            _playsWhenLoaded = true;
            CreateWhenLoaded(loading);
        }
        else
        {
            StartPlayer();
        }
    }

    private void StartPlayer()
    {
        // It may have been prepared before the user chose another speed.
        ShowSpeed();
        _player!.Play();
    }

    private void CreateWhenLoaded(LoadingVideo video)
    {
        if (_loading != video)
        {
            _loading = video;
            _creation = CreateAsync();
        }

        async Task CreateAsync()
        {
            // It opens with the first bytes, but playing them would only sound for a moment and freeze.
            var isHere = await video.WaitForAsync(1);
            if (_loading != video)
            {
                return;
            }

            if (_player is null)
            {
                CreatePlayer(isHere ? MediaSource.CreateFromStream(video.Open().AsRandomAccessStream(), "video/mp4") : MediaSource.CreateFromUri(video.Address));
            }

            await video.WaitForAsync(VideoLoader.EnoughToStart);
            if (_loading != video)
            {
                return;
            }

            _loading = null;
            if (_playsWhenLoaded)
            {
                StartPlayer();
            }
        }
    }

    private void CreatePlayer(MediaSource source)
    {
        var player = new MediaPlayer { IsLoopingEnabled = true, Source = source };

        // Otherwise the feed would take over the media keys from a music player.
        player.CommandManager.IsEnabled = false;
        var screen = new MediaPlayerElement { Stretch = Fit, IsHitTestVisible = false, IsTabStop = false };

        // A video always opens at the normal speed.
        player.MediaOpened += (_, _) => DispatcherQueue.TryEnqueue(ShowSpeed);
        player.MediaFailed += (_, e) =>
        {
            // The still picture stays.
            Trace.TraceWarning($"A video could not be played: {e.Error}");
        };
        var slide = (Grid)Track.Children[_index];
        slide.Children.Add(screen);
        _player = Sound.Player = Seek.Player = player;
        _screen = screen;
        _ = ShowVideoAsync();

        async Task ShowVideoAsync()
        {
            await Motion.MeltIntoVideoAsync((Image)slide.Children[0], screen, player);
            if (_screen == screen)
            {
                VideoShown?.Invoke(true);
            }
        }
    }

    private void Stop()
    {
        StopSong();
        StopVideo();
    }

    private void StopVideo()
    {
        Motion.FadeTo(PausedMark, 0);
        if (LetGo() is { } player)
        {
            Players.End(player);
        }
    }

    /// <summary>Gives up the player without ending it.</summary>
    private MediaPlayer? LetGo()
    {
        EndHold();
        _loading = null;
        _playsWhenLoaded = false;
        var player = _player;
        (_screen?.Parent as Grid)?.Children.Remove(_screen);
        _screen?.SetMediaPlayer(null);
        _player = Sound.Player = Seek.Player = null;
        _screen = null;
        VideoShown?.Invoke(false);
        if (s_playing == this)
        {
            s_playing = null;
        }

        return player;
    }

    private void ShowSpeed()
    {
        // Even the same speed again would interrupt the sound for a moment.
        var speed = _isHeld ? HeldSpeed : s_speed;
        if (_player is not null && _player.PlaybackSession.PlaybackRate != speed)
        {
            _player.PlaybackSession.PlaybackRate = speed;
        }

        SpeedText.Text = SpeedName(s_speed);
        AutomationProperties.SetName(SpeedButton, $"Playback speed, {SpeedName(s_speed)}");
        ShowSpeedButton();
    }

    private static string SpeedName(double speed) => FormattableString.Invariant($"{speed}\u00D7");

    // At the normal speed there is nothing to tell, so it only shows when the pointer or the keyboard is there.
    private void ShowSpeedButton() => Motion.FadeTo(SpeedButton, _isPointerOver || s_speed != 1 || SpeedButton.FocusState == FocusState.Keyboard ? 1 : 0);

    private void OnSpeedClick(object sender, RoutedEventArgs e)
    {
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.TopEdgeAlignedRight };
        foreach (var speed in Speeds)
        {
            var item = new RadioMenuFlyoutItem { GroupName = "Speed", IsChecked = speed == s_speed, Text = speed == 1 ? "Normal" : SpeedName(speed) };
            item.Click += (_, _) =>
            {
                s_speed = speed;
                ShowSpeed();
            };
            menu.Items.Add(item);
        }

        menu.ShowAt(SpeedCorner);
    }

    private void OnSpeedFocusChanged(object sender, RoutedEventArgs e) => ShowSpeedButton();

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        foreach (var slide in Track.Children.Cast<Grid>())
        {
            slide.Width = e.NewSize.Width;
            slide.Height = e.NewSize.Height;
        }

        Root.Clip = new RectangleGeometry { Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
    }

    // Only now is there room to scroll to the current slide.
    private void OnTrackSizeChanged(object sender, SizeChangedEventArgs e) => Slide(animate: false);

    private void Slide(bool animate)
    {
        if (!animate)
        {
            // Otherwise Windows goes no further than to the next slide.
            Slides.HorizontalSnapPointsType = SnapPointsType.None;
        }

        _isSliding = Slides.ChangeView(_index * Root.ActualWidth, null, null, disableAnimation: !animate || !Motion.CanMove);
        Slides.HorizontalSnapPointsType = SnapPointsType.MandatorySingle;
    }

    /// <summary>Follows the slides when it was the user who moved them.</summary>
    private void OnSlid(object sender, ScrollViewerViewChangedEventArgs e)
    {
        if (_isSliding && e.IsIntermediate)
        {
            return;
        }

        _isSliding = false;
        var index = (int)Math.Round(Slides.HorizontalOffset / Root.ActualWidth);
        if (index != _index && index >= 0 && index < _media.Count)
        {
            Turn(index);
        }
    }

    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        // The slides would turn a normal wheel sideways and stop the page. Switched off for a moment, they let it through.
        if (!e.GetCurrentPoint(null).Properties.IsHorizontalMouseWheel)
        {
            Slides.HorizontalScrollMode = ScrollMode.Disabled;
            DispatcherQueue.TryEnqueue(() => Slides.HorizontalScrollMode = SlideMode);
        }
    }

    /// <summary>Holding the left or right third of a video plays it faster until it is let go.</summary>
    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(Root);
        var third = Root.ActualWidth / 3;
        if (_player?.PlaybackSession.PlaybackState != MediaPlaybackState.Playing || !point.Properties.IsLeftButtonPressed || IsOnButton(e.OriginalSource)
            || (point.Position.X > third && point.Position.X < 2 * third))
        {
            return;
        }

        // The row of a list can take the pointer for itself, so its release is only sure to arrive at the root of the window or flyout.
        EndHold();
        _holding = e.Pointer;
        _holdRoot = Root;
        while (VisualTreeHelper.GetParent(_holdRoot) is UIElement parent)
        {
            _holdRoot = parent;
        }

        _holdRoot.AddHandler(PointerReleasedEvent, _onLetGo, handledEventsToo: true);
        _holdRoot.AddHandler(PointerCanceledEvent, _onLetGo, handledEventsToo: true);
        _holdTimer.Start();
    }

    private void Hold()
    {
        _holdTimer.Stop();
        if (_player?.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
        {
            // So letting go outside the window counts too.
            Root.CapturePointer(_holding);
            _isHeld = true;
            ShowSpeed();
            Motion.FadeTo(HoldMark, 1);
        }
    }

    private void EndHold()
    {
        _holdTimer.Stop();
        _holdRoot?.RemoveHandler(PointerReleasedEvent, _onLetGo);
        _holdRoot?.RemoveHandler(PointerCanceledEvent, _onLetGo);
        _holdRoot = null;
        if (_isHeld)
        {
            _isHeld = false;
            _heldUntil = Environment.TickCount64;
            ShowSpeed();
            Motion.FadeTo(HoldMark, 0);
        }
    }

    // Windows also calls the end of a hold a tap, and a click soon after it a double one.
    private bool HasJustHeld(int milliseconds) => _isHeld || Environment.TickCount64 - _heldUntil < milliseconds;

    private void OnTapped(object sender, TappedRoutedEventArgs e)
    {
        if (!IsOnButton(e.OriginalSource) && !HasJustHeld(100))
        {
            TogglePlaying();
        }
    }

    // Pressing a button twice is not a like, so whoever shows this does not hear of it.
    private void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        e.Handled = IsOnButton(e.OriginalSource);
        if (!e.Handled && HasJustHeld(1000))
        {
            e.Handled = true;
            TogglePlaying();
        }
    }

    /// <summary>A button handles its click, but the tap still goes on to what is behind it.</summary>
    private static bool IsOnButton(object source) =>
        source is Button || (source is DependencyObject element && Views.Show.Parent<Button>(element) is not null);

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Space or VirtualKey.Enter when ReferenceEquals(e.OriginalSource, this):
                TogglePlaying();
                e.Handled = true;
                break;
            case VirtualKey.Left or VirtualKey.Right when _media.Count > 1:
                GoTo(_index + (e.Key == VirtualKey.Right ? 1 : -1));
                e.Handled = true;
                break;
        }
    }

    private void OnPreviousClick(object sender, RoutedEventArgs e) => GoTo(_index - 1);

    private void OnNextClick(object sender, RoutedEventArgs e) => GoTo(_index + 1);

    private async void OnMiniClick(object sender, RoutedEventArgs e)
    {
        Play();
        await _creation;
        if (_player is null)
        {
            return;
        }

        s_loader.Show(_media[_index].Video!).IsNeeded = true;
        MiniPlayer.Open(_post!, _media[_index], LetGo()!);
        Motion.FadeTo(PausedMark, 1);
    }

    private void OnZoomClick(object sender, RoutedEventArgs e) => Views.Show.Window.OpenPhotos([(PostMenu.FileName(_post!, _index), _media[_index])]);

    private void OnZoomFocusChanged(object sender, RoutedEventArgs e) => Motion.FadeTo(ZoomButton, ZoomButton.FocusState == FocusState.Keyboard ? 1 : 0);

    private void OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        Motion.FadeTo(ZoomButton, 1);
        _isPointerOver = true;
        Seek.Follow(e.Pointer.PointerDeviceType, isOver: true);
        ShowSpeedButton();
        if (_media.Count > 1)
        {
            Motion.FadeTo(Counter, 1);
        }
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        Motion.FadeTo(ZoomButton, 0);
        _isPointerOver = false;
        Seek.Follow(e.Pointer.PointerDeviceType, isOver: false);
        ShowSpeedButton();
        Motion.FadeTo(Counter, 0);
    }
}
