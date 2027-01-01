using System.Diagnostics;
using System.Text.Json;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using VirtualKey = Windows.System.VirtualKey;

namespace InstagramDesktop.App.Controls;

/// <summary>Plays stories or highlights over the whole window, one person after another.</summary>
public sealed partial class StoryViewer : UserControl
{
    private const double PhotoSeconds = 5;
    private static readonly TimeSpan Tap = TimeSpan.FromMilliseconds(250);
    private static readonly string[] QuickEmojis = ["😂", "😮", "😍", "😢", "👏", "🔥", "🎉", "💯"];

    private readonly Stories _stories = App.Services.GetRequiredService<Stories>();
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly OwnContent _own = App.Services.GetRequiredService<OwnContent>();
    private readonly Chats _chats = App.Services.GetRequiredService<Chats>();
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch _photoTime = new();

    private IReadOnlyList<string> _reelIds = [];
    private int _reelIndex;
    private StoryReel? _reel;
    private int _index;
    private MediaPlayer? _player;
    private bool _isReady;
    private bool _isPaused;
    private bool _isHeld;

    // For the user, who has typed words and not sent them yet.
    private bool _isWaiting;
    private long _pressedAt;
    private Control? _opener;
    private string? _firstStoryId;

    public StoryViewer()
    {
        InitializeComponent();
        _clock.Tick += (_, _) => OnClock();
        _actions.Changed += id =>
        {
            if (IsOpen && Current?.Id == id)
            {
                ShowLike();
            }
        };
        Side.OpenChanged += UpdatePlaying;
        foreach (var emoji in QuickEmojis)
        {
            var button = new Button { Content = emoji, FontSize = 26, Style = (Style)Application.Current.Resources["PlainButtonStyle"] };
            AutomationProperties.SetName(button, $"React with {emoji}");
            button.Click += (_, _) => _ = ReplyAsync("", emoji);
            Emojis.Children.Add(button);
        }

        Motion.FadeWithVisibility(Reactions);
    }

    public bool IsOpen { get; private set; }

    public event Action? OpenChanged;

    /// <summary>False while the window is minimized.</summary>
    public bool IsOnScreen
    {
        get;
        set
        {
            field = value;
            UpdatePlaying();
        }
    } = true;

    private Story? Current => _reel is { } reel && _index < reel.Stories.Count ? reel.Stories[_index] : null;

    /// <param name="reelIds">Authors or highlights in the order they play.</param>
    /// <param name="storyId">Which story of the first one comes first, or null for the first that is new.</param>
    public void Open(IReadOnlyList<string> reelIds, int start, string? storyId = null)
    {
        _firstStoryId = storyId;
        _stories.Forget();
        _reelIds = reelIds;
        _opener = FocusManager.GetFocusedElement(XamlRoot) as Control;
        _isPaused = false;
        IsOpen = true;
        Visibility = Visibility.Visible;
        IsHitTestVisible = true;
        Motion.FadeIn(this);
        Motion.ScaleTo(Stage, 1, from: 0.96f);
        Focus(FocusState.Programmatic);
        OpenChanged?.Invoke();
        _ = ShowReelAsync(start);
    }

    /// <summary>Returns false if there was nothing to close.</summary>
    public bool Close()
    {
        if (!IsOpen)
        {
            return false;
        }

        if (Side.Close())
        {
            return true;
        }

        IsOpen = false;
        IsHitTestVisible = false;
        StopMedia();
        _opener?.Focus(FocusState.Programmatic);
        Motion.FadeOut(
            this,
            () =>
            {
                if (!IsOpen)
                {
                    Visibility = Visibility.Collapsed;
                    Still.Source = null;
                }
            },
            milliseconds: 150);
        OpenChanged?.Invoke();
        return true;
    }

    private async Task ShowReelAsync(int reelIndex, bool fromEnd = false)
    {
        if (reelIndex < 0 || reelIndex >= _reelIds.Count)
        {
            if (reelIndex > 0)
            {
                Close();
            }

            return;
        }

        StopMedia();
        _reelIndex = reelIndex;
        _reel = null;
        Still.Source = null;
        Stickers.Children.Clear();
        Header.Visibility = Answer.Visibility = ViewersButton.Visibility = Problem.Visibility = Visibility.Collapsed;
        Ring.Visibility = Visibility.Visible;
        Ring.IsBusy = true;
        StoryReel? reel = null;
        try
        {
            reel = await _stories.GetAsync(_reelIds[reelIndex]);
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            if (IsOpen && _reelIndex == reelIndex)
            {
                ShowProblem("This story could not be loaded.");
            }

            return;
        }

        if (!IsOpen || _reelIndex != reelIndex)
        {
            return;
        }

        if (reel is null)
        {
            // It ended while the user was watching the one before.
            if (_reelIds.Count == 1)
            {
                ShowProblem("This story is no longer available.");
            }
            else
            {
                _ = ShowReelAsync(reelIndex + (fromEnd ? -1 : 1), fromEnd);
            }

            return;
        }

        _reel = reel;
        Header.Visibility = Visibility.Visible;
        ShowAuthor(reel);
        var unseen = reel.Stories.ToList().FindIndex(story => story.TakenAt.ToUnixTimeSeconds() > reel.SeenAt);
        var wanted = _firstStoryId is { } id ? reel.Stories.ToList().FindIndex(story => story.Id == id) : -1;
        _firstStoryId = null;
        ShowStory(wanted >= 0 ? wanted : fromEnd ? reel.Stories.Count - 1 : Stories.IsHighlight(reel.Id) ? 0 : Math.Max(unseen, 0));

        // The next one is ready when this one ends.
        if (reelIndex + 1 < _reelIds.Count)
        {
            _ = _stories.GetAsync(_reelIds[reelIndex + 1]).ContinueWith(task => task.Exception, TaskScheduler.Default);
        }
    }

    private void ShowProblem(string text)
    {
        Ring.IsBusy = false;
        Ring.Visibility = Visibility.Collapsed;
        ProblemText.Text = text;
        Problem.Visibility = Visibility.Visible;
    }

    private void ShowAuthor(StoryReel reel)
    {
        Avatar.Source = Show.SmallPicture(reel.Avatar, 32);
        Author.Text = reel.Title.Length > 0 ? reel.Title : reel.Username;
        AutomationProperties.SetName(AuthorButton, $"Profile of {reel.Username}");
        Verified.Visibility = Show.When(reel.IsVerified && reel.Title.Length == 0);
        Box.PlaceholderText = $"Reply to {reel.Username}…";
        Segments.Children.Clear();
        Segments.ColumnDefinitions.Clear();
        for (var i = 0; i < reel.Stories.Count; i++)
        {
            Segments.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var fill = new Border { Background = new SolidColorBrush(Microsoft.UI.Colors.White), RenderTransform = new ScaleTransform { ScaleX = 0 } };
            var track = new Border { Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF)), CornerRadius = new CornerRadius(1.5), Child = fill };
            Grid.SetColumn(track, i);
            Segments.Children.Add(track);
        }
    }

    private void ShowStory(int index)
    {
        StopMedia();
        _index = index;
        var (reel, story) = (_reel!, Current!);

        // Words that were not sent belong to the story before.
        Box.Text = "";
        _isWaiting = false;
        for (var i = 0; i < Segments.Children.Count; i++)
        {
            SetProgress(i, i < index ? 1 : 0);
        }

        Show.Text(Age, $"• {FeedText.Age(story.TakenAt, DateTimeOffset.Now)}");
        Sound.Set(story.Sound, story.SongId);
        SoundRoom.Visibility = Sound.Visibility;
        AutomationProperties.SetName(this, $"Story {index + 1} of {reel.Stories.Count} by {reel.Username}. {story.Media.Description}");
        PreviousButton.Visibility = Show.When(index > 0 || _reelIndex > 0);
        var isOwn = reel.Username == _actions.OwnUsername;
        ViewersButton.Visibility = Show.When(isOwn);
        Answer.Visibility = Show.Unless(isOwn);
        Box.Visibility = Show.When(story.CanReply);
        ShowLike();
        ShowShare();
        ShowStickers(story);

        _isReady = false;
        Ring.Visibility = Visibility.Visible;
        Ring.IsBusy = true;
        var picture = Show.Picture(story.Media.Image, 540)!;
        picture.ImageOpened += (_, _) =>
        {
            if (Current == story && story.Media.Video is null)
            {
                Begin();
            }
        };
        picture.ImageFailed += (_, _) =>
        {
            if (Current == story && story.Media.Video is null)
            {
                ShowProblem("This photo could not be loaded.");
            }
        };
        Still.Source = picture;
        if (story.Media.Video is { } video)
        {
            StartVideo(story, video);
        }

        SoundBar.Visibility = Show.WhenSet(story.Media.Video);
        _ = _stories.MarkSeenAsync(reel, story);
    }

    private void StartVideo(Story story, Uri address)
    {
        MiniPlayer.Pause();
        var player = _player = SoundBar.Player = new MediaPlayer { Source = MediaSource.CreateFromUri(address) };

        // Otherwise a story would take over the media keys from a music player.
        player.CommandManager.IsEnabled = false;
        player.MediaOpened += (_, _) => DispatcherQueue.TryEnqueue(() =>
        {
            if (_player == player)
            {
                Begin();
            }
        });
        player.MediaEnded += (_, _) => DispatcherQueue.TryEnqueue(() =>
        {
            if (_player == player)
            {
                Move(1);
            }
        });
        player.MediaFailed += (_, e) => DispatcherQueue.TryEnqueue(() =>
        {
            Trace.TraceWarning($"A story video could not be played: {e.Error}");
            if (_player == player && Current == story)
            {
                ShowProblem("This video could not be played.");
            }
        });
        _ = Motion.MeltIntoVideoAsync(Still, Screen, player);
    }

    private void Begin()
    {
        Ring.IsBusy = false;
        Ring.Visibility = Visibility.Collapsed;
        _isReady = true;
        _photoTime.Reset();
        _clock.Start();
        UpdatePlaying();
    }

    private void StopMedia()
    {
        _clock.Stop();
        _photoTime.Reset();
        _isReady = false;
        Screen.Visibility = Visibility.Collapsed;
        if (_player is null)
        {
            return;
        }

        Screen.SetMediaPlayer(null);
        SoundBar.Player = null;
        Players.End(_player);
        _player = null;
    }

    private void UpdatePlaying()
    {
        var plays = _isReady && IsOpen && IsOnScreen && !_isPaused && !_isWaiting && !_isHeld && !Side.IsOpen && Reactions.Visibility == Visibility.Collapsed;
        PauseIcon.Glyph = _isPaused || _isWaiting ? "\uE768" : "\uE769";
        AutomationProperties.SetName(PauseButton, _isPaused || _isWaiting ? "Play" : "Pause");
        if (plays)
        {
            _photoTime.Start();
            _player?.Play();
        }
        else
        {
            _photoTime.Stop();
            _player?.Pause();
        }
    }

    private void OnClock()
    {
        if (Current is null)
        {
            return;
        }

        if (_player is { } player)
        {
            var length = player.PlaybackSession.NaturalDuration.TotalSeconds;
            SetProgress(_index, length > 0 ? player.PlaybackSession.Position.TotalSeconds / length : 0);
            return;
        }

        SetProgress(_index, _photoTime.Elapsed.TotalSeconds / PhotoSeconds);
        if (_photoTime.Elapsed.TotalSeconds >= PhotoSeconds)
        {
            Move(1);
        }
    }

    private void SetProgress(int segment, double part) =>
        ((ScaleTransform)((Border)Segments.Children[segment]).Child.RenderTransform).ScaleX = Math.Clamp(part, 0, 1);

    private void Move(int step)
    {
        if (_reel is not { } reel)
        {
            _ = ShowReelAsync(_reelIndex + step);
        }
        else if (_index + step >= 0 && _index + step < reel.Stories.Count)
        {
            ShowStory(_index + step);
        }
        else if (step < 0 && _reelIndex == 0)
        {
            ShowStory(0);
        }
        else
        {
            _ = ShowReelAsync(_reelIndex + step, fromEnd: step < 0);
        }
    }

    private void ShowStickers(Story story)
    {
        Stickers.Children.Clear();
        if (Picture.ActualWidth == 0)
        {
            return;
        }

        // The stage has the shape of a phone. Media of another shape has bars at the top and bottom or at the sides.
        var width = Math.Min(Picture.ActualWidth, Picture.ActualHeight / story.Media.Ratio);
        var height = width * story.Media.Ratio;
        var (left, top) = ((Picture.ActualWidth - width) / 2, (Picture.ActualHeight - height) / 2);
        foreach (var link in story.Links)
        {
            var button = new Button
            {
                Width = Math.Max(24, link.Width * width),
                Height = Math.Max(24, link.Height * height),
                Style = (Style)Application.Current.Resources["PlainButtonStyle"],
            };
            AutomationProperties.SetName(button, link.Label);
            ToolTipService.SetToolTip(button, link.Label);
            button.Click += (_, _) => Follow(link);
            Canvas.SetLeft(button, left + ((link.X - (link.Width / 2)) * width));
            Canvas.SetTop(button, top + ((link.Y - (link.Height / 2)) * height));
            Stickers.Children.Add(button);
        }
    }

    private void Follow(StoryLink link)
    {
        if (link.Address.StartsWith('/'))
        {
            Leave(link.Address);
            return;
        }

        // The browser comes up in front, so the story waits.
        _isPaused = true;
        UpdatePlaying();
        Show.Open(new Uri(link.Address));
    }

    private void OnMenuOpening(object? sender, object e)
    {
        // Whatever the menu does, it means the story that was on screen.
        var (menu, reel, story) = ((MenuFlyout)sender!, _reel!, Current!);
        _isPaused = true;
        UpdatePlaying();
        menu.Items.Clear();
        PostMenu.Add(menu, "Save to PC", "\uE896", () => _ = App.Services.GetRequiredService<MediaSaver>().SaveAsync([($"{reel.Username} story {story.Id}", story.Media)]));
        if (reel.Username != _actions.OwnUsername)
        {
            return;
        }

        var add = new MenuFlyoutSubItem { Text = "Add to highlight", Icon = new FontIcon { Glyph = "\uE734" } };
        HighlightMenu.Fill(add.Items, this, reel.AuthorId, () => [story]);
        menu.Items.Add(add);
        if (Stories.IsHighlight(reel.Id))
        {
            var id = reel.Id["highlight:".Length..];
            PostMenu.Add(menu, "Rename this highlight…", "\uE8AC", async () =>
            {
                if (await Show.AskTextAsync(this, "Rename highlight", "Name", reel.Title, "Rename") is { Length: > 0 } title)
                {
                    await LeaveAfterAsync(_own.ChangeHighlightAsync(id, title, reel.AuthorId, $"It is called “{title}” now."));
                }

                Resume();
            });
            PostMenu.Add(menu, "Take out of this highlight", "\uE738", () => _ = LeaveAfterAsync(_own.ChangeHighlightAsync(id, reel.Title, reel.AuthorId, "It is no longer in the highlight.", removed: [story])));
        }

        PostMenu.Add(menu, "Delete…", "\uE74D", async () =>
        {
            if (await Show.ConfirmAsync(this, "Delete this story?", "It disappears for everyone, also from your archive and your highlights.", "Delete"))
            {
                await LeaveAfterAsync(_own.DeleteAsync([story]));
            }

            Resume();
        });
    }

    /// <summary>What was on screen is no longer true if this works.</summary>
    private async Task LeaveAfterAsync(Task<bool> change)
    {
        if (await change)
        {
            Close();
        }
    }

    // Behind a question, the story waits for the answer.
    private void OnMenuClosed(object? sender, object e) => DispatcherQueue.TryEnqueue(() =>
    {
        if (!Show.HasCard(XamlRoot))
        {
            Resume();
        }
    });

    private void Resume()
    {
        _isPaused = false;
        UpdatePlaying();
    }

    private void ShowLike()
    {
        var isLiked = _actions.IsLiked(Current!);
        LikeIcon.Visibility = Show.Unless(isLiked);
        LikedIcon.Visibility = Show.When(isLiked);
        AutomationProperties.SetName(LikeButton, isLiked ? "Unlike story" : "Like story");
    }

    private void ShowShare() => ShareButton.Visibility = Show.When(Current is { CanReshare: true } && string.IsNullOrWhiteSpace(Box.Text));

    private void Leave(string path)
    {
        Close();
        Show.Window.Open(path);
    }

    private async Task ReplyAsync(string text, string emoji)
    {
        var (reel, story) = (_reel!, Current!);
        Box.Text = "";
        Focus(FocusState.Programmatic);
        try
        {
            await _chats.SendStoryReplyAsync(reel, story, text, emoji);
            _actions.Report("Sent.");
        }
        catch (InstagramException)
        {
            _actions.Report("Your reply could not be sent.");
            if (Current == story && text.Length > 0 && Box.Text.Length == 0)
            {
                Box.Text = text;
            }
        }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        // As tall as the window allows, in the shape of a phone.
        Stage.Width = Math.Max(120, Math.Min(e.NewSize.Width, (e.NewSize.Height - 116) * 9 / 16));
        if (Current is { } story)
        {
            DispatcherQueue.TryEnqueue(() => ShowStickers(story));
        }
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        // Ends the reply and nothing else. On the next story, the words would answer the wrong one.
        var isReplying = Reactions.Visibility == Visibility.Visible;
        Focus(FocusState.Programmatic);
        if (isReplying)
        {
            return;
        }

        Picture.CapturePointer(e.Pointer);
        _isHeld = true;
        _pressedAt = Stopwatch.GetTimestamp();
        UpdatePlaying();
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isHeld)
        {
            return;
        }

        _isHeld = false;
        Picture.ReleasePointerCapture(e.Pointer);
        if (Stopwatch.GetElapsedTime(_pressedAt) < Tap)
        {
            Move(e.GetCurrentPoint(Picture).Position.X < Picture.ActualWidth / 3 ? -1 : 1);
        }
        else
        {
            UpdatePlaying();
        }
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.OriginalSource is TextBox || Side.IsOpen || Show.IsControlDown)
        {
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Left or VirtualKey.Right:
                Move(e.Key == VirtualKey.Right ? 1 : -1);
                break;
            case VirtualKey.Space when e.OriginalSource is not Button:
                TogglePaused();
                break;
            case VirtualKey.M:
                SoundControl.Toggle();
                break;
            case VirtualKey.L when Answer.Visibility == Visibility.Visible:
                _actions.ToggleLike(Current!);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnBoxFocus(object sender, RoutedEventArgs e)
    {
        Reactions.Visibility = Visibility.Visible;
        UpdatePlaying();
    }

    private void OnReplyBlur(object sender, RoutedEventArgs e)
    {
        // Pressing an emoji takes the focus too, and it must still be there for the click.
        if (FocusManager.GetFocusedElement(XamlRoot) is not Control focused || (focused != Box && !Emojis.Children.Contains(focused)))
        {
            Reactions.Visibility = Visibility.Collapsed;
            UpdatePlaying();
        }
    }

    // A click that misses an emoji would go to the next story.
    private void OnReactionsPressed(object sender, PointerRoutedEventArgs e) => e.Handled = true;

    private void OnBoxChanged(object sender, TextChangedEventArgs e)
    {
        var hasText = !string.IsNullOrWhiteSpace(Box.Text);
        SendButton.Visibility = Show.When(hasText);
        LikeButton.Visibility = Show.Unless(hasText);
        ShowShare();
        _isWaiting = hasText;
        UpdatePlaying();
    }

    private void OnBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && !string.IsNullOrWhiteSpace(Box.Text))
        {
            e.Handled = true;
            _ = ReplyAsync(Box.Text.Trim(), "");
        }
    }

    private void OnSendClick(object sender, RoutedEventArgs e) => _ = ReplyAsync(Box.Text.Trim(), "");

    private void OnLikeClick(object sender, RoutedEventArgs e)
    {
        _actions.ToggleLike(Current!);
        Motion.ScaleTo((UIElement)LikeButton.Content, 1, from: 0.7f);
    }

    private void OnShareClick(object sender, RoutedEventArgs e) => Side.Open("Send", new ShareBody(_reel!, Current!));

    private void OnViewersClick(object sender, RoutedEventArgs e) => Side.Open("Seen by", new PeopleBody(_stories.ViewersOf(Current!)));

    private void OnAuthorClick(object sender, RoutedEventArgs e) => Leave($"/{_reel!.Username}/");

    private void OnPauseClick(object sender, RoutedEventArgs e) => TogglePaused();

    private void TogglePaused()
    {
        _isPaused = !_isPaused && !_isWaiting;
        _isWaiting = false;
        UpdatePlaying();
    }

    private void OnRetryClick(object sender, RoutedEventArgs e) => _ = ShowReelAsync(_reelIndex);

    private void OnPreviousClick(object sender, RoutedEventArgs e) => Move(-1);

    private void OnNextClick(object sender, RoutedEventArgs e) => Move(1);

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
