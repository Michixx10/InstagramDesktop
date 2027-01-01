using System.ComponentModel;
using System.Numerics;
using System.Runtime.InteropServices;
using InstagramDesktop.App.Controls;
using InstagramDesktop.App.Models;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.App.Views.Settings;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.System;

namespace InstagramDesktop.App;

public sealed partial class MainWindow : Window
{
    private const float HoverScale = 1.08f;
    private const float PressedScale = 0.9f;

    // Pages opened from another one arrive from the right and leave to the right.
    private static readonly Vector3 Forward = new(24, 0, 0);
    private static readonly Vector3 Backward = new(-24, 0, 0);

    private readonly Profiles _profiles;
    private readonly PostActions _actions;
    private readonly InstagramLists _lists;
    private readonly InboxFeed _inbox;
    private Frame _frame = null!;
    private readonly TaskbarCount _taskbarCount;
    private readonly DispatcherTimer _noticeTimer = new();
    private Action? _undo;
    private readonly List<NavigationViewItem> _items = [];
    private NavigationViewItem? _current;
    private Destination? _shown;
    private (Type Page, object Parameter)? _inFrame;

    // The path of a web page that was opened on top of a native one, or null. Empty for a dialog, which has no path.
    private string? _overlay;
    private bool _isWeb;
    private readonly Visits _visits;
    private bool _isVisible = true;
    private long _hiddenAt = Environment.TickCount64;
    private bool _hasJustSelected;
    private bool _isPageOpen;
    private bool _hadPages;

    // The native pages underneath the one in the frame.
    private readonly Stack<(Type Page, object Parameter)> _back = [];

    private PostGrid? _explore;
    private string? _wallpaper;
    private bool _isUnseen;
    private bool _isQuitting;

    public MainWindow(ThemeService themes, WebSession session, HomeFeed feed, Profiles profiles, PostActions actions, InstagramLists lists, InboxFeed inbox, Background background, Visits visits, Updater updater)
    {
        _visits = visits;
        visits.Open();
        Session = session;
        Feed = feed;
        _profiles = profiles;
        _actions = actions;
        _lists = lists;
        _inbox = inbox;
        InitializeComponent();
        Content = null;
        Content = Lens = new Lens(new Zoomed { Children = { Root } });
        MakeFrame();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(IconFile);
        _taskbarCount = new TaskbarCount(this);
        Look.Follow(BandName, static name => name.FontFamily = Look.LogoFont);

        // Everything inside of these takes the font from them, except for controls that have a style of their own.
        Look.Follow(NoticeText, static text => text.FontFamily = Look.Font);
        foreach (var part in new Control[] { Navigation, Side, Viewer, Incoming })
        {
            Look.Follow(part, static control => control.FontFamily = Look.Font);
        }

        themes.Changed += () =>
        {
            ShowWallpaper(themes);
            BandWords.Visibility = Show.When(themes.HasBand);
            foreach (var item in _items)
            {
                item.Icon = ((Destination)item.Tag).CreateIcon(selected: item == _current);
            }
        };
        themes.Attach(this);

        foreach (var destination in Destination.All)
        {
            Navigation.MenuItems.Add(CreateItem(destination));
        }

        Navigation.FooterMenuItems.Add(CreateUpdateItem(updater));
        Navigation.FooterMenuItems.Add(CreateItem(Destination.Settings));
        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            AddKey(VirtualKey.Number1 + i, VirtualKeyModifiers.Control, () => Navigation.SelectedItem = item);
            AutomationProperties.SetAcceleratorKey(item, $"Ctrl+{i + 1}");
        }

        AddKey(VirtualKey.F5, VirtualKeyModifiers.None, () => (_isWeb ? null : _frame.Content as INativePage)?.GoToTopOrRefresh());
        AddKey(VirtualKey.L, VirtualKeyModifiers.Control, () => _ = OpenLinkAsync());

        // On some keyboards the plus needs Shift. 187 and 189 are the plus and minus above the letters, wherever they are.
        foreach (var (key, step) in new[] { ((VirtualKey)187, 1), (VirtualKey.Add, 1), ((VirtualKey)189, -1), (VirtualKey.Subtract, -1) })
        {
            AddKey(key, VirtualKeyModifiers.Control, () => Zoom(Zoomed.Step + step));
            AddKey(key, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, () => Zoom(Zoomed.Step + step));
        }

        foreach (var key in new[] { VirtualKey.Number0, VirtualKey.NumberPad0 })
        {
            AddKey(key, VirtualKeyModifiers.Control, () =>
            {
                Lens.Reset();
                Zoom(Array.IndexOf(Zoomed.Steps, 1));
            });
        }

        Zoomed.Changed += LimitSize;
        Navigation.SelectedItem = _items[0];
        _hadPages = HasPages;
        Session.PropertyChanged += OnSessionChanged;
        Feed.PropertyChanged += OnFeedChanged;
        actions.Reported += ShowNotice;
        Navigation.OpenChanged += () =>
        {
            // The open sidebar covers the place of this button.
            Motion.FadeTo(BackButton, Navigation.IsOpen ? 0 : 1);
            BackButton.IsHitTestVisible = !Navigation.IsOpen;
        };
        Side.OpenChanged += PlaceSide;
        Post.OpenChanged += () =>
        {
            if (!Post.IsOpen && Side.IsDocked)
            {
                // Next to a post, the comments are part of it.
                Side.Close();
            }

            UpdateLayers();
        };
        void OnCovered()
        {
            // Both are always dark.
            AppWindow.TitleBar.ButtonForegroundColor = Viewer.IsOpen || Photos.IsOpen || themes.HasDarkTop ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black;
            UpdateLayers();
        }

        Viewer.OpenChanged += OnCovered;
        Photos.OpenChanged += OnCovered;
        _noticeTimer.Tick += (_, _) =>
        {
            _noticeTimer.Stop();
            Motion.FadeOut(Notice, () => Notice.Visibility = _noticeTimer.IsEnabled ? Visibility.Visible : Visibility.Collapsed);
        };
        Root.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnPointerPressed), handledEventsToo: true);
        // The event can come late, after the window was hidden again.
        VisibilityChanged += (_, e) => SetVisible(e.Visible && AppWindow.IsVisible && !_isUnseen);
        Closed += (_, _) =>
        {
            _visits.Save();
            _inbox.SaveUnsent();
            MiniPlayer.CloseAny();
        };
        AppWindow.Closing += (_, e) =>
        {
            if (background.KeepsRunning && !_isQuitting)
            {
                e.Cancel = true;
                AppWindow.Hide();
                SetVisible(false);
            }
        };
    }

    public static string IconFile { get; } = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");

    public WebSession Session { get; }

    public HomeFeed Feed { get; }

    public Lens Lens { get; }

    /// <summary>Opens a path of instagram.com on top of the current page, natively if the app can.</summary>
    public void Open(string path)
    {
        var (kind, value) = InstagramSite.Page(path);
        switch (kind)
        {
            case SitePage.Profile:
                Push(typeof(ProfilePage), _profiles.Open(value));
                break;
            case SitePage.Post:
                _ = Post.OpenAsync(value, InstagramSite.SlideOf(path));
                break;
            case SitePage.Highlight:
                Viewer.Open([$"highlight:{value}"], 0);
                break;
            case SitePage.Story:
                _ = OpenStoryAsync(value);
                break;
            case SitePage.StoryInReel:
                var (reel, story) = (value.Split('/')[0], value.Split('/')[1]);
                Viewer.Open([reel], 0, story);
                break;
            case SitePage.Hashtag:
                Push(typeof(GridPage), new PostGrid($"#{value}", _lists.About($"#{value}")));
                break;
            case SitePage.Keyword:
                Push(typeof(GridPage), new PostGrid(value, _lists.About(value)));
                break;
            case SitePage.Location:
                Push(typeof(GridPage), new PostGrid("Location", _lists.At(value)));
                break;
            case SitePage.Song:
                // A reel that was opened from the page of its song names that song too. Pressing it leads back to that page.
                var song = new SongFeed(_lists, value);
                Push(typeof(GridPage), _inFrame?.Parameter is PostGrid { Song.Id: var shownId } same && shownId == value ? same : new PostGrid("Song", song.Reels) { Song = song });
                break;
            default:
                if (_items.FirstOrDefault(item => (item.Tag as Destination)?.WebTarget == path.Split('?')[0]) is { } section)
                {
                    Navigation.SelectedItem = section;
                }
                else
                {
                    OpenWebPage(path);
                }

                break;
        }
    }

    /// <summary>Asks for a link to something on Instagram, and opens it. One that the user has just copied stands there already.</summary>
    private async Task OpenLinkAsync()
    {
        var copied = await Show.CopiedAsync();
        if (!HasPages || Show.HasCard(Root.XamlRoot))
        {
            return;
        }

        var box = new TextBox { Header = "Link to a post, reel, story or profile", MinWidth = 400, Text = InstagramSite.LinkIn(copied) is { } link ? InstagramSite.Origin + link : "" };
        box.SelectAll();
        var card = new ContentDialog
        {
            Title = "Open an Instagram link",
            Content = box,
            PrimaryButtonText = "Open",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = box.Text.Length > 0,
        };
        box.TextChanged += (_, _) => card.IsPrimaryButtonEnabled = InstagramSite.LinkIn(box.Text) is not null;
        if (await Show.OpenAsync(Root, card) && InstagramSite.LinkIn(box.Text) is { } path)
        {
            // It would open behind these.
            Viewer.Close();
            Photos.Close();
            Open(path);
        }
    }

    /// <summary>Shows one of the app's own pages on top of the current one.</summary>
    public void Push(Type page, object parameter)
    {
        var next = (page, parameter);
        if (_inFrame == next && !_isWeb)
        {
            CloseOverlays();
            (_frame.Content as INativePage)?.CloseTop();
        }
        else if (_inFrame is { } current)
        {
            _back.Push(current);
            ShowNative(next, Forward);
        }
    }

    /// <summary>Whether the comments stand next to the page, so they can follow the post on it.</summary>
    public bool HasCommentsBeside => Side.IsDocked && Side.Current is CommentsBody;

    public void OpenPost(FeedPost post, IReadOnlyList<FeedPost>? around = null) => Post.Open(post, around);

    public void ClosePost() => Post.Close();

    /// <summary>Shows photos and videos over the whole window.</summary>
    /// <param name="files">Each with what the file is called if the user saves it, without an ending.</param>
    public void OpenPhotos(IReadOnlyList<(string Name, PostMedia Media)> files, int first = 0) => Photos.Open(files, first);

    /// <summary>Shows the picture of an account. Lists only know a small one, so this asks for the profile first.</summary>
    /// <param name="opener">Nothing opens if the user has left it in the meantime.</param>
    public async Task OpenFaceAsync(FrameworkElement opener, string username)
    {
        var profile = _profiles.Open(username);
        await profile.EnsureLoadedAsync();
        if (profile.Profile?.Avatar is not { } picture)
        {
            _actions.Report("This picture could not be loaded.");
        }
        else if (opener.IsLoaded)
        {
            OpenPhotos([($"{username} profile picture", new PostMedia(picture, null, 1, $"Profile picture of {username}"))]);
        }
    }

    /// <summary>Another post is about to show on top of the page. Comments go along with it, but likes or the Send panel belong to the one before.</summary>
    public void OnPostChanging()
    {
        if (Side.IsDocked && !HasCommentsBeside)
        {
            Side.Close();
        }
    }

    /// <summary>The post on top of the page is another one now. Its comments only show if the user has comments open.</summary>
    public void OnPostShown(FeedPost post)
    {
        if (HasCommentsBeside)
        {
            OpenComments(post, takeFocus: false);
        }
    }

    /// <summary>Plays someone's stories and then the ones after them in the row.</summary>
    public void OpenStories(IStoryBubble first, IReadOnlyList<IStoryBubble> row)
    {
        if (first.ReelId.Length == 0)
        {
            Open(first.Path);
            return;
        }

        string[] reels = [.. row.Select(bubble => bubble.ReelId).Where(id => id.Length > 0)];
        Viewer.Open(reels, Array.IndexOf(reels, first.ReelId));
    }

    /// <summary>Plays some of the user's old stories.</summary>
    /// <param name="storyId">The one to start with.</param>
    public void OpenReels(IReadOnlyList<string> reelIds, int first, string storyId) => Viewer.Open(reelIds, first, storyId);

    public void OpenSide(string title, FrameworkElement body) => Side.Open(title, body);

    public void CloseSide() => Side.Close();

    /// <summary>Whether the side panel stands next to the page. Otherwise it covers it.</summary>
    public bool HasRoomForSide => Side.IsDocked;

    /// <summary>Shows a page of instagram.com on top of the current page.</summary>
    public void OpenWebPage(string path)
    {
        Session.Navigate(path);
        _overlay = path;
        ShowWeb(Forward);
    }

    public void OpenChatWith(UserProfile profile)
    {
        OpenMessages();
        _ = _inbox.SelectWithAsync([new Recipient(profile.Id, "", profile.Username, "", null)]);
    }

    public void OpenChat(ChatThread thread)
    {
        OpenMessages();
        _inbox.Select(thread);
    }

    public void OpenChat(string threadId)
    {
        OpenMessages();
        _ = _inbox.SelectWithAsync([new Recipient("", threadId, "", "", null)]);
    }

    private void OpenMessages() =>
        Push(typeof(MessagesPage), _items.Select(item => (Destination)item.Tag).Single(destination => destination.WebTarget == "/direct/inbox/"));

    /// <summary>Shows the page for new posts and stories, with whatever the user has there.</summary>
    public void OpenCreate() => Push(typeof(CreatePage), Destination.All.Single(destination => destination.WebTarget == InstagramPage.Create));

    /// <summary>Calls everyone in a conversation, in a window of its own.</summary>
    public void Call(ChatThread thread, bool withVideo)
    {
        if (thread.CallId.Length > 0)
        {
            Session.Call(thread, withVideo);
        }
        else
        {
            // Its own call buttons work there.
            OpenWebPage($"/direct/t/{thread.Id}/");
        }
    }

    public void OpenComments(FeedPost post, bool takeFocus = true)
    {
        if (takeFocus || Side.Current is not CommentsBody { Feed.Post.Id: var id } || id != post.Id)
        {
            Side.Open("Comments", new CommentsBody(_actions.CommentsOf(post), takeFocus), takeFocus);
        }
    }

    public void GoBack()
    {
        if (Viewer.Close() || Photos.Close())
        {
            return;
        }

        if (!_isWeb && Side.IsDocked && Post.Close())
        {
            return;
        }

        if (!_isWeb && (Side.Close() || Post.Close()))
        {
            return;
        }

        if (_overlay is not null && _inFrame is { } underneath)
        {
            ShowNative(underneath, Backward);
        }
        else if (!_isWeb && (_frame.Content as INativePage)?.CloseTop() != true && _back.TryPop(out var previous))
        {
            ShowNative(previous, Backward);
        }
    }

    /// <summary>Ends the app, even if it keeps running when the window is closed.</summary>
    public void Quit()
    {
        _isQuitting = true;
        Close();
    }

    /// <summary>Starts the app without its window. The login only loads in a window that is shown, so Windows shows it unseen until then.</summary>
    public void StartUnseen()
    {
        _isUnseen = true;
        _isVisible = false;
        UpdateLayers();
        SetUnseen(true);
        AppWindow.Show(activateWindow: false);
    }

    private void SetUnseen(bool isUnseen)
    {
        var value = isUnseen ? 1 : 0;
        DwmSetWindowAttribute(WinRT.Interop.WindowNative.GetWindowHandle(this), 13, ref value, sizeof(int));
        AppWindow.IsShownInSwitchers = !isUnseen;
    }

    public void Restore()
    {
        if (_isUnseen)
        {
            _isUnseen = false;
            SetUnseen(false);
        }

        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
        SetVisible(true);
    }

    private void SetVisible(bool isVisible)
    {
        if (isVisible == _isVisible)
        {
            return;
        }

        _isVisible = isVisible;
        UpdateLayers();
        if (isVisible)
        {
            Feed.Return(TimeSpan.FromMilliseconds(Environment.TickCount64 - _hiddenAt));
        }
        else
        {
            _hiddenAt = Environment.TickCount64;
            _ = LeaveAsync();
        }
    }

    private async Task LeaveAsync()
    {
        // Windows can end the app at any time from now on, so this does not wait for Instagram.
        _visits.Save();
        await Feed.LeaveAsync();
        _visits.Save();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    private void MakeFrame() => FrameHost.Child = _frame = new Frame();

    private void CloseOverlays()
    {
        Viewer.Close();
        Photos.Close();
        Side.Close();
        Post.Close();
    }

    private void OnFrameSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Side.IsDocked = e.NewSize.Width >= 980;
        PlaceSide();
    }

    private void PlaceSide()
    {
        var isBeside = Side.IsDocked && Side.IsOpen;
        var wasBeside = SideColumn.Width.Value > 0;
        SideColumn.Width = new GridLength(isBeside ? SidePanel.Wide : 0);
        Grid.SetColumn(Side, Side.IsDocked ? 1 : 0);
        Grid.SetColumnSpan(Side, Side.IsDocked ? 1 : 2);
        if (isBeside != wasBeside)
        {
            // The page glides to its new middle.
            double Middle(bool hasSide)
            {
                var size = new Size(FrameLayer.ActualWidth - (hasSide ? SidePanel.Wide : 0), FrameLayer.ActualHeight);
                return !Post.IsOpen && _frame.Content is INativePage page ? page.MiddleAt(size) : size.Width / 2;
            }

            Motion.SlideTo(Main, 0, from: (float)(Middle(wasBeside) - Middle(isBeside)));
        }

        UpdateLayers();
    }

    private async Task OpenStoryAsync(string username)
    {
        var id = "";
        try
        {
            id = await _lists.FindIdAsync(username);
        }
        catch (Exception ex) when (ex is InstagramException or System.Text.Json.JsonException)
        {
            // The website shows what is wrong.
        }

        if (id.Length > 0)
        {
            Viewer.Open([id], 0);
        }
        else
        {
            OpenWebPage($"/stories/{username}/");
        }
    }

    private NavigationViewItem CreateItem(Destination destination)
    {
        var item = new NavigationViewItem
        {
            Content = destination.Title,
            FontSize = 16,
            Icon = destination.CreateIcon(selected: false),
            Tag = destination,
        };
        item.PointerEntered += (_, _) => Motion.ScaleTo(item.Icon, HoverScale);
        item.PointerExited += (_, _) => Motion.ScaleTo(item.Icon, 1);

        // The item marks these as handled, so a plain event handler would never see them.
        item.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => Motion.ScaleTo(item.Icon, PressedScale)), handledEventsToo: true);
        item.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, _) => Motion.ScaleTo(item.Icon, 1)), handledEventsToo: true);
        Navigation.Watch(item);
        _items.Add(item);
        return item;
    }

    /// <summary>Stands above Settings once there is a newer version.</summary>
    private NavigationViewItem CreateUpdateItem(Updater updater)
    {
        var item = new NavigationViewItem
        {
            FontSize = 16,
            Icon = new FontIcon { Glyph = "\uE896" },
            InfoBadge = NewDot(),
            SelectsOnInvoked = false,
            Tag = updater,
            Visibility = Visibility.Collapsed,
        };
        updater.PropertyChanged += (_, _) =>
        {
            item.Content = updater.IsInstalling ? updater.Status : "Update available";
            if (updater.IsInstalling == item.InfoBadge is not null)
            {
                // The dot would cover the end of the progress.
                item.InfoBadge = updater.IsInstalling ? null : NewDot();
            }

            item.Visibility = Show.When(updater.Available is not null);
        };
        Navigation.Watch(item);
        return item;
    }

    /// <summary>Makes everything in the app larger or smaller, and says how large it is.</summary>
    private void Zoom(int step)
    {
        Zoomed.Step = step;
        ShowNotice($"Zoom {Zoomed.Factor:0%}", undo: null);
    }

    /// <summary>Keeps the window large enough for the smallest layout.</summary>
    private void LimitSize()
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            // Windows wants physical pixels here, and the display scale is only known once the window has loaded.
            var scale = Navigation.XamlRoot.RasterizationScale * Zoomed.Factor;
            var screen = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
            presenter.PreferredMinimumWidth = Math.Min((int)(420 * scale), screen.Width);
            presenter.PreferredMinimumHeight = Math.Min((int)(560 * scale), screen.Height);
        }
    }

    private async void OnNavigationLoaded(object sender, RoutedEventArgs e)
    {
        LimitSize();
        for (var i = 0; i < _items.Count; i++)
        {
            Motion.Enter(_items[i], from: new Vector3(-16, 0, 0), delay: TimeSpan.FromMilliseconds(30 * i));
        }

        Motion.Enter(_frame, from: new Vector3(0, 12, 0));
        await Session.AttachAsync(Web);
        if (_isUnseen)
        {
            _isUnseen = false;
            AppWindow.Hide();
            SetUnseen(false);
        }

    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(WebSession.State):
                var current = (Destination)_current!.Tag;
                var hadPages = _hadPages;
                _hadPages = HasPages;
                if (hadPages && _hadPages && IsNative(current))
                {
                    // The user looks at the last visit already, and only the login behind it is new.
                    break;
                }

                if (Session.State == SessionState.SignedOut && _inFrame is not null)
                {
                    // The pages still hold what the last account has seen.
                    MiniPlayer.CloseAny();
                    CloseOverlays();
                    MakeFrame();
                    _inFrame = null;
                    _explore = null;
                }

                if (Session.State == SessionState.SigningIn && current == Destination.Settings)
                {
                    // Settings can't show the web page, so the login continues on Home.
                    Navigation.SelectedItem = _items[0];
                    break;
                }

                ShowDestination(current, from: new Vector3(0, 12, 0));
                break;
            case nameof(WebSession.CurrentPath):
                FollowPage();
                break;
            case nameof(WebSession.UnreadMessages):
                SetBadge("/direct/inbox/", Session.UnreadMessages > 0 ? new InfoBadge { Value = Session.UnreadMessages } : null);
                _taskbarCount.Show(Session.UnreadMessages);
                break;
            case nameof(WebSession.HasNewNotifications):
                SetBadge("/notifications/", Session.HasNewNotifications ? NewDot() : null);
                break;
            case nameof(WebSession.Caller) when Session.Caller.Length > 0 && !_isWeb:
                // The website's own dialog has the buttons to answer.
                _overlay = "";
                ShowWeb(from: Vector3.Zero);
                break;
            case nameof(WebSession.Caller) when Session.Caller.Length == 0 && _overlay == "":
                GoBack();
                break;
            case nameof(WebSession.IsLoading) or nameof(WebSession.LoadError):
                var isCovered = Session.IsLoading || Session.LoadError.Length > 0;
                WebCover.IsHitTestVisible = isCovered;
                Motion.FadeTo(WebCover, isCovered ? 1 : 0);
                break;
        }
    }

    private void OnFeedChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The own profile can only open once the app knows whose it is.
        if (_current?.Tag as Destination == Destination.Profile && Feed.OwnUsername.Length > 0)
        {
            ShowDestination(Destination.Profile, from: new Vector3(0, 12, 0));
        }
    }

    /// <param name="undo">Takes back what it tells. Without it, clicks go through to what is behind.</param>
    private void ShowNotice(string message, Action? undo)
    {
        _undo = undo;
        NoticeUndo.Visibility = Show.WhenSet(undo);
        Notice.IsHitTestVisible = undo is not null;
        _noticeTimer.Interval = TimeSpan.FromSeconds(undo is null ? 5 : 10);
        NoticeText.Text = message;

        // In the middle of the page, or above the row of buttons below a story.
        Notice.Margin = new Thickness(24 + SidebarWidth, 24, 24, Viewer.IsOpen ? 80 : 24);
        Notice.Visibility = Visibility.Visible;
        Motion.Enter(Notice, from: new Vector3(0, 12, 0));
        _noticeTimer.Start();
    }

    // Stories cover it.
    private double SidebarWidth => Viewer.IsOpen ? 0 : Root.ActualWidth - ((FrameworkElement)Navigation.Content).ActualWidth;

    /// <summary>Says who has written, at the top of whatever the user looks at.</summary>
    public void ShowMessage(ChatThread thread, string words)
    {
        Incoming.Margin = new Thickness(24 + SidebarWidth, 40, 24, 24);
        Incoming.Tell(thread, words);
    }

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        // It can be pressed again while the message fades away.
        NoticeUndo.Visibility = Visibility.Collapsed;
        _undo?.Invoke();
        _undo = null;
    }

    private void SetBadge(string webTarget, InfoBadge? badge) =>
        _items.Single(item => ((Destination)item.Tag).WebTarget == webTarget).InfoBadge = badge;

    // Windows' own is so small that it is easy to miss.
    private static InfoBadge NewDot() => new() { Width = 8, Height = 8 };

    /// <summary>Puts a dot on Home, or takes it away.</summary>
    public void MarkHome(bool hasNew)
    {
        // Home also says this when it goes away because the app closes. Then the sidebar is on its way out too.
        if (!_isQuitting && hasNew != _items[0].InfoBadge is not null)
        {
            _items[0].InfoBadge = hasNew ? NewDot() : null;
        }
    }

    /// <summary>Keeps the sidebar right when the user moves around inside the web page.</summary>
    private void FollowPage()
    {
        if (!_isWeb)
        {
            return;
        }

        // Closing a story or post on the website leads home or to the profile it came from.
        if (_overlay is not null && Session.CurrentPath != _overlay
            && (Session.CurrentPath == "/" || Session.CurrentPath == (_inFrame?.Parameter as ProfileFeed)?.Path))
        {
            GoBack();
            return;
        }

        // Longest first, so /explore/search/ is Search and the rest of /explore/ is Explore.
        var match = _items
            .Where(item => ((Destination)item.Tag).WebTarget is { } target && target.StartsWith('/')
                && (target == "/" ? Session.CurrentPath == "/" : Session.CurrentPath.StartsWith(target.Replace("inbox/", ""), StringComparison.Ordinal)))
            .MaxBy(item => ((Destination)item.Tag).WebTarget!.Length);
        if (match is not null && match != _current)
        {
            SelectWithoutOpening(match);
        }
    }

    /// <summary>Selects the item for a page that the web layer already holds.</summary>
    private void SelectWithoutOpening(NavigationViewItem item)
    {
        _isPageOpen = true;
        Navigation.SelectedItem = item;
        _isPageOpen = false;
    }

    private void OnItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer.Tag is Updater updater)
        {
            _ = UpdateDialog.OpenAsync(Root, updater);
            return;
        }

        var destination = (Destination)args.InvokedItemContainer.Tag;
        if (Session.State != SessionState.SignedIn || destination.WebTarget is null)
        {
            return;
        }

        if (!_hasJustSelected && args.InvokedItemContainer == _current)
        {
            // Pressing the selected item again returns to its first page, or to the top of it.
            // A press that changes the selection is handled by OnSelectionChanged, which can run before or after this.
            if (!IsNative(destination))
            {
                _ = Session.OpenAsync(destination.WebTarget);
            }
            else if (_isWeb || _back.Count > 0)
            {
                ShowDestination(destination, from: Backward);
            }
            else if ((_frame.Content as INativePage)?.CloseTop() == false)
            {
                ((INativePage)_frame.Content).GoToTopOrRefresh();
            }
        }
    }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var next = (NavigationViewItem)args.SelectedItem;
        if (next == _current)
        {
            return;
        }

        if (next.Tag is Updater updater)
        {
            // Screen readers select an item instead of pressing it. This one is not a page, so the page stays.
            Navigation.SelectedItem = _current;
            _ = UpdateDialog.OpenAsync(Root, updater);
            return;
        }

        var destination = (Destination)next.Tag;
        if (_current is not null)
        {
            _current.Icon = ((Destination)_current.Tag).CreateIcon(selected: false);
            _current.FontWeight = FontWeights.Normal;
        }

        var icon = destination.CreateIcon(selected: true);
        icon.Loaded += (_, _) => Motion.ScaleTo(icon, 1, from: 0.8f);
        next.Icon = icon;
        next.FontWeight = FontWeights.Bold;

        // The page arrives from the side the user moved towards in the sidebar.
        var movedDown = _current is null || _items.IndexOf(next) > _items.IndexOf(_current);
        _current = next;

        // ItemInvoked may follow for the same press and must not open the page twice.
        _hasJustSelected = true;
        DispatcherQueue.TryEnqueue(() => _hasJustSelected = false);
        ShowDestination(destination, from: new Vector3(0, movedDown ? 12 : -12, 0), open: !_isPageOpen);
    }

    private void ShowDestination(Destination destination, Vector3 from, bool open = true)
    {
        // Logging in and security checks happen on Instagram's page, whichever destination is selected.
        var webTarget = Session.State == SessionState.SignedIn && !IsNative(destination) ? destination.WebTarget : null;
        var isWeb = webTarget is not null
            || (destination != Destination.Settings && Session.State is SessionState.SigningIn or SessionState.SecurityCheck);
        if (webTarget is not null && open)
        {
            _ = Session.OpenAsync(webTarget);
        }

        _back.Clear();
        _overlay = null;

        if (isWeb)
        {
            if ((open && _shown != destination) || !_isWeb)
            {
                ShowWeb(from);
            }

            _shown = destination;
            UpdateBackButton();
            return;
        }

        _shown = destination;
        ShowNative(NativePage(destination) ?? (destination == Destination.Settings ? typeof(SettingsPage) : typeof(FeaturePage), destination), from);
    }

    // Until the login is checked, the pages show what the last visit left.
    private bool HasPages => Session.State == SessionState.SignedIn || (Session.State == SessionState.Starting && Feed.OwnUsername.Length > 0);

    /// <summary>The app's own page for a sidebar item, or null if the website shows it.</summary>
    private (Type Page, object Parameter)? NativePage(Destination destination) => !HasPages ? null : destination.WebTarget switch
    {
        "/" => (typeof(HomePage), destination),
        "/explore/" => (typeof(GridPage), _explore ??= new PostGrid("Explore", _lists.Explore()) { CanSearch = true }),
        "/reels/" => (typeof(ReelsPage), destination),
        "/explore/search/" => (typeof(SearchPage), destination),
        "/notifications/" => (typeof(ActivityPage), destination),
        "/direct/inbox/" => (typeof(MessagesPage), destination),
        InstagramPage.Create => (typeof(CreatePage), destination),

        // This needs the username, which comes with the home page.
        InstagramPage.Profile when Feed.OwnUsername.Length > 0 => (typeof(ProfilePage), _profiles.Open(Feed.OwnUsername)),
        _ => null,
    };

    private void ShowNative((Type Page, object Parameter) next, Vector3 from)
    {
        CloseOverlays();
        var isNew = _inFrame != next;
        if (isNew)
        {
            _inFrame = next;
            _frame.Navigate(next.Page, next.Parameter, new SuppressNavigationTransitionInfo());

            // The window keeps its own list, because web pages are part of it.
            _frame.BackStack.Clear();
        }

        if (isNew || _isWeb)
        {
            // Not the whole frame, because the page before is still in it and would come back with the new one.
            var page = (UIElement)_frame.Content;
            Motion.FadeWhenReplaced(page);
            Motion.Enter(page, from);
        }

        _isWeb = false;
        _overlay = null;
        UpdateLayers();
        UpdateBackButton();
    }

    private void ShowWeb(Vector3 from)
    {
        CloseOverlays();
        _isWeb = true;
        UpdateLayers();
        UpdateBackButton();
        Motion.Enter(WebLayer, from);
    }

    private void UpdateLayers()
    {
        FrameLayer.Visibility = _isWeb ? Visibility.Collapsed : Visibility.Visible;

        // Behind a native page, the web page stays quiet but still answers the app.
        WebLayer.Visibility = _isWeb ? Visibility.Visible : Visibility.Collapsed;
        Session.IsMuted = !_isWeb || !AppWindow.IsVisible;
        Session.IsOnScreen = _isWeb;
        Viewer.IsOnScreen = _isVisible;
        Photos.IsOnScreen = _isVisible;
        Post.IsOnScreen = !_isWeb && _isVisible && !Viewer.IsOpen;
        if (_frame.Content is INativePage page)
        {
            page.IsOnScreen = !_isWeb && _isVisible && !Viewer.IsOpen && !Post.IsOpen;
        }
    }

    private bool IsNative(Destination destination) => NativePage(destination) is not null;

    private void AddKey(VirtualKey key, VirtualKeyModifiers modifiers, Action pressed)
    {
        var accelerator = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        accelerator.Invoked += (_, e) =>
        {
            pressed();
            e.Handled = true;
        };
        Root.KeyboardAccelerators.Add(accelerator);
    }

    private void OnBackKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        GoBack();
        args.Handled = true;
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (e.GetCurrentPoint(null).Properties.IsXButton1Pressed)
        {
            GoBack();
        }
    }

    private void ShowWallpaper(ThemeService themes)
    {
        if (themes.Wallpaper == _wallpaper)
        {
            // Loading the same picture again would make it flash while the user tries how strong it should be.
            Wallpaper.Background?.Opacity = themes.Own!.WallpaperStrength / 100.0;
            return;
        }

        _wallpaper = themes.Wallpaper;
        var brush = themes.Own is { } own ? themes.WallpaperOf(own, 1920) : null;
        brush?.ImageOpened += (_, _) => Motion.FadeIn(Wallpaper);
        brush?.ImageFailed += (_, _) => _actions.Report("The background picture of your theme can't be shown.");
        Wallpaper.Background = brush;
    }

    private void OnDisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args)
    {
        // The smallest layout hides the sidebar, so it needs a button to open it.
        var isNarrow = args.DisplayMode == NavigationViewDisplayMode.Minimal;
        sender.IsPaneToggleButtonVisible = isNarrow;
        BandMenu.Visibility = Show.When(isNarrow);
        Band.Height = isNarrow ? 40 : 32;
        UpdateBackButton();
    }

    private void UpdateBackButton()
    {
        var canGoBack = _isWeb ? _overlay is not null : _back.Count > 0;
        var left = Navigation.DisplayMode == NavigationViewDisplayMode.Minimal ? 56 : Navigation.CompactPaneLength;
        BackButton.Visibility = canGoBack ? Visibility.Visible : Visibility.Collapsed;
        BackButton.Margin = new Thickness(left + 8, Navigation.DisplayMode == NavigationViewDisplayMode.Minimal ? 8 : 0, 0, 0);

        // The title bar moves aside for the buttons on its left, because it would take their clicks.
        AppTitleBar.Margin = new Thickness(canGoBack ? left + 48 : Navigation.IsPaneToggleButtonVisible ? 64 : 0, 0, 0, 0);
    }
}
