using System.ComponentModel;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Streams;
using VirtualKey = Windows.System.VirtualKey;

namespace InstagramDesktop.App.Controls;

/// <summary>One conversation: its messages, and a box to write.</summary>
public sealed partial class ChatView : UserControl
{
    // A few minutes of recording.
    private const long LeastSpace = 20_000_000;

    // No room is louder than this without a voice in it, from 0 to 1.
    private const double QuietRoom = 0.008;
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(4);

    // How much of a pinned message its entry in the menu shows.
    private const int LongestPinned = 60;

    private static readonly string[] VideoTypes = [".mp4", ".mov", ".webm"];
    private static readonly string[] PhotoTypes = [".jpg", ".jpeg", ".png", ".gif", ".webp"];

    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly InboxFeed _inbox = App.Services.GetRequiredService<InboxFeed>();
    private readonly Chats _chats = App.Services.GetRequiredService<Chats>();
    private readonly SettingsStore _settings = App.Services.GetRequiredService<SettingsStore>();
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly List<string> _files = [];
    private readonly Stopwatch _recorded = new();
    private VoiceRecorder? _recorder;

    // When the last sound was loud enough for a voice.
    private TimeSpan _heardAt;
    private ScrollViewer? _scroller;
    private ChatColors? _colors;

    // Whom the user can name right now, and which of them is marked.
    private IReadOnlyList<string> _names = [];
    private int _name;

    public ChatView()
    {
        InitializeComponent();
        Motion.FadeWithVisibility(Context);
        Motion.FadeWithVisibility(Backdrop);
        _clock.Tick += (_, _) => _ = ShowRecordingAsync();
        List.SizeChanged += (_, _) =>
        {
            // It is loaded without its parts while no conversation is open. Once it has a size, they are there.
            if (_scroller is null && Show.Child<ScrollViewer>(List) is { } scroller)
            {
                _scroller = scroller;
                scroller.ViewChanged += (_, _) => ReadMoreIfNear();
                ReadMoreIfNear();
            }
        };
        Unloaded += (_, _) => _ = StopRecordingAsync(send: false);
        Show.WhileLoaded(this, () => _inbox.ActiveChanged += UpdateActive, () => _inbox.ActiveChanged -= UpdateActive);
        ActualThemeChanged += (_, _) => UpdateTheme();
    }

    /// <summary>The user wants to see the list again, where there is only room for one of both.</summary>
    public event Action? Closed;

    public bool HasBackButton
    {
        set => BackToList.Visibility = Show.When(value);
    }

    public ChatFeed? Chat
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field?.PropertyChanged -= OnChatChanged;
            field?.Found -= OnFound;
            field = value;
            _ = StopRecordingAsync(send: false);
            ClearFiles();
            List.DataContext = value;
            List.ItemsSource = value?.Rows;
            if (value is null)
            {
                return;
            }

            value.PropertyChanged += OnChatChanged;
            value.Found += OnFound;
            Box.Text = value.Draft;
            Box.SelectionStart = Box.Text.Length;
            UpdateHeader();
            UpdateState();
            UpdateContext();
            ShowNames();

            // With an answer already begun, its glass has no size before the page shows this view.
            DispatcherQueue.TryEnqueue(MakeRoom);
            UpdateTyping();
            UpdateTheme();
        }
    }

    public void FocusBox() => Box.Focus(FocusState.Programmatic);

    /// <summary>Adds photos or videos that go along with the next message.</summary>
    public void AddFiles(IEnumerable<string> files)
    {
        foreach (var file in files)
        {
            if (Path.GetExtension(file).ToLowerInvariant() is var type && !PhotoTypes.Contains(type) && !VideoTypes.Contains(type))
            {
                _actions.Report("Only photos and videos can be sent.");
                continue;
            }

            _files.Add(file);
            Files.Children.Add(CreateThumbnail(file));
        }

        UpdateSending();
    }

    private Grid CreateThumbnail(string file)
    {
        var tile = new Grid { Width = 72, Height = 72, CornerRadius = new CornerRadius(8), Background = (Brush)Application.Current.Resources["AccentButtonBackground"] };
        tile.Children.Add(IsVideo(file)
            ? new FontIcon { Foreground = new SolidColorBrush(Microsoft.UI.Colors.White), Glyph = "\uE714" }
            : new Image { Source = new BitmapImage(new Uri(file)) { DecodePixelHeight = 144 }, Stretch = Stretch.UniformToFill });
        var remove = new Button
        {
            Width = 24,
            Height = 24,
            Margin = new Thickness(4),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Content = new FontIcon { FontSize = 10, Glyph = "\uE711" },
            Style = (Style)Application.Current.Resources["OverlayButtonStyle"],
        };
        AutomationProperties.SetName(remove, $"Remove {Path.GetFileName(file)}");
        remove.Click += (_, _) =>
        {
            _files.Remove(file);
            Files.Children.Remove(tile);
            UpdateSending();
        };
        tile.Children.Add(remove);
        return tile;
    }

    private static bool IsVideo(string file) => VideoTypes.Contains(Path.GetExtension(file).ToLowerInvariant());

    private void ClearFiles()
    {
        _files.Clear();
        Files.Children.Clear();
        UpdateSending();
    }

    private void UpdateSending()
    {
        FileScroller.Visibility = Show.WhenAny(_files.Count);
        var canSend = _files.Count > 0 || !string.IsNullOrWhiteSpace(Box.Text);
        if (canSend && SendButton.Visibility == Visibility.Collapsed)
        {
            Motion.ScaleTo(SendButton, 1, from: 0.7f);
        }

        SendButton.Visibility = Show.When(canSend);
        Extras.Visibility = Show.When(!canSend);
    }

    private void OnChatChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ChatFeed.Thread):
                UpdateHeader();
                break;
            case nameof(ChatFeed.ReplyingTo) or nameof(ChatFeed.Editing):
                UpdateContext();
                break;
            case nameof(ChatFeed.Typing):
                UpdateTyping();
                break;
            case nameof(ChatFeed.Theme):
                UpdateTheme();
                break;
            case nameof(ChatFeed.Draft):
                break;
            default:
                UpdateState();
                break;
        }
    }

    // The message itself says more, if it is there.
    private string WordsOf(PinnedMessage pinned) =>
        Chat!.Rows.FirstOrDefault(row => row.Item.Message.Id == pinned.Id)?.Item.Message.Summary.ReplaceLineEndings(" ") ?? pinned.Text;

    private void OnPinnedClick(object sender, RoutedEventArgs e)
    {
        var chat = Chat!;
        if (chat.Thread.PinnedMessages is [var only])
        {
            _ = chat.GoToAsync(only.Id);
            return;
        }

        var menu = new MenuFlyout();
        foreach (var pinned in chat.Thread.PinnedMessages)
        {
            var words = FeedText.Symbols(WordsOf(pinned));
            PostMenu.Add(menu, string.Concat(words.Take(LongestPinned)) + (words.Length > LongestPinned ? "\u2026" : ""), "\uE840", () => _ = chat.GoToAsync(pinned.Id));
        }

        menu.ShowAt(PinnedButton);
    }

    private void UpdateHeader()
    {
        var thread = Chat!.Thread;
        var partner = thread.IsGroup ? null : thread.People.FirstOrDefault();
        Avatar.Pictures = thread.Avatars;
        Title.Text = thread.Title;
        UpdateActive();
        AutomationProperties.SetName(TitleButton, partner is null ? $"{thread.Title}, details" : $"{thread.Title}, open profile");
        var pinned = thread.PinnedMessages;
        PinnedButton.Visibility = Show.WhenAny(pinned.Count);
        PinnedText.Text = pinned.Count > 0 ? WordsOf(pinned[0]) : "";
        PinnedCount.Text = pinned.Count > 1 ? $"{pinned.Count} pinned" : "";
        AutomationProperties.SetName(PinnedButton, pinned.Count > 1 ? $"{pinned.Count} pinned messages" : $"Pinned message: {PinnedText.Text}. Press to go there");
        CallButton.Visibility = VideoButton.Visibility = Composer.Visibility = Show.Unless(Chat.IsRequest || thread.HasLeft);
        LeftText.Visibility = Show.When(thread.HasLeft && !Chat.IsRequest);
        RequestBar.Visibility = Show.When(Chat.IsRequest);
    }

    private void UpdateActive()
    {
        if (Chat?.Thread is { } thread)
        {
            var active = _inbox.DescribeActive(thread);
            ActiveDot.Visibility = Show.When(_inbox.IsActive(thread));
            Show.Text(Details, active.Length > 0 || thread.HasLeft ? active : thread.IsGroup ? $"{thread.People.Count + 1} people" : thread.People.FirstOrDefault()?.Username ?? "");
        }
    }

    private void UpdateTyping()
    {
        var typing = Chat!.Typing;
        if (typing.Length > 0 && TypingLine.Visibility == Visibility.Collapsed)
        {
            Motion.Enter(TypingLine, new Vector3(0, 8, 0));
            Motion.Pulse(FirstDot, SecondDot, ThirdDot);
        }

        Show.Text(TypingText, typing);
        TypingLine.Visibility = Show.WhenText(typing);
    }

    private void UpdateTheme()
    {
        // Someone who needs strong contrast gets it here too.
        var colors = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast ? null : Show.IsDark ? Chat?.Theme?.Dark : Chat?.Theme?.Light;
        if (colors == _colors)
        {
            return;
        }

        _colors = colors;
        Backdrop.Visibility = Show.WhenSet(colors);
        Show.Paint(Header, Panel.BackgroundProperty, colors?.Header);
        Show.Paint(TypingText, TextBlock.ForegroundProperty, colors?.Details);
        if (colors is not null)
        {
            // Without a theme, the last one stays while it fades away.
            Show.Paint(Backdrop, Border.BackgroundProperty, colors.Background);
            BackdropPicture.Background = null;
            if (Show.Picture(colors.Picture, 1024) is { } picture)
            {
                picture.ImageOpened += (_, _) => Motion.FadeIn(BackdropPicture);
                BackdropPicture.Background = new ImageBrush { ImageSource = picture, Stretch = Stretch.UniformToFill };
            }
        }

        foreach (var row in List.ItemsPanelRoot?.Children.OfType<ListViewItem>() ?? [])
        {
            (row.ContentTemplateRoot as MessageView)?.Colors = colors;
        }
    }

    private void OnRowChanging(ListViewBase sender, ContainerContentChangingEventArgs e) => (e.ItemContainer.ContentTemplateRoot as MessageView)?.Colors = _colors;

    private void UpdateState()
    {
        var isFirst = Chat!.IsLoading && Chat.Rows.Count == 0;
        Ring.Visibility = Show.When(isFirst);
        Ring.IsBusy = isFirst;
        OlderRing.Visibility = Show.When(Chat.IsLoading && !isFirst);
        OlderRing.IsBusy = Chat.IsLoading && !isFirst;
        Show.Text(Problem, Chat.Error);
        NewestButton.Visibility = Show.When(Chat.IsPast);

        // A short first page may leave room for older messages. The list first has to make room for those that just came.
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, ReadMoreIfNear);
    }

    private void UpdateContext()
    {
        var message = Chat!.Editing ?? Chat.ReplyingTo;
        var wasOpen = Context.Visibility == Visibility.Visible;
        Context.Visibility = Show.WhenSet(message);
        if (message is null)
        {
            // Its words stay while it fades away.
            MakeRoom();
            return;
        }

        ContextTitle.Text = Chat.Editing is not null ? "Editing message" : $"Replying to {(message.IsOwn ? "yourself" : message.SenderName)}";
        ContextText.Text = message.Summary.ReplaceLineEndings(" ");
        var picture = message.Attachments.Select(attachment => attachment.Preview).FirstOrDefault(preview => preview is not null);
        ContextThumb.Visibility = Show.WhenSet(picture);
        ContextPicture.Source = Show.SmallPicture(picture, 36);
        MakeRoom();
        if (!wasOpen)
        {
            Motion.SlideVertically(Context, 0, from: 16);
        }
    }

    /// <summary>Lets the last message come out from under the glass that lies over the end of the list.</summary>
    private void MakeRoom()
    {
        Context.UpdateLayout();
        var height = Context.Visibility == Visibility.Visible && Context.ActualHeight > 0 ? Context.ActualHeight + 8 : 0;

        // A conversation opens at its last message, with this room and the list's padding still below.
        var isAtEnd = _scroller is { } list && list.ScrollableHeight - list.VerticalOffset < Room.ActualHeight + 10;

        // The list ends behind the glass. Otherwise, messages would look out from under its round corners.
        var hidden = Math.Min(10, height);
        List.Margin = new Thickness(0, 0, 0, hidden);
        Room.Height = height - hidden;
        NewestButton.Margin = new Thickness(0, 0, 0, 12 + height);
        if (isAtEnd)
        {
            List.UpdateLayout();
            _scroller!.ChangeView(null, _scroller.ScrollableHeight, null, disableAnimation: !Motion.CanMove);
        }
    }

    private void ReadMoreIfNear()
    {
        if (_scroller is not { } scroller || Chat is not { IsLoading: false, Rows.Count: > 0 } chat)
        {
            return;
        }

        var isNearTop = chat.HasOlder && scroller.VerticalOffset < 400;
        var isNearEnd = !isNearTop && chat.IsPast && scroller.ScrollableHeight - scroller.VerticalOffset < 400;

        // A new message at the end moves the list along, but a page of newer ones below old ones must not.
        (List.ItemsPanelRoot as ItemsStackPanel)?.ItemsUpdatingScrollMode = isNearEnd ? ItemsUpdatingScrollMode.KeepItemsInView : ItemsUpdatingScrollMode.KeepLastItemInView;
        _ = isNearTop ? chat.ReadOlderAsync() : isNearEnd ? chat.ReadNewerAsync() : null;
    }

    /// <summary>Brings a message to the middle, with what was said around it.</summary>
    private void OnFound(RowPlace row)
    {
        List.ScrollIntoView(row, ScrollIntoViewAlignment.Leading);
        List.UpdateLayout();
        if (_scroller is { } scroller && List.ContainerFromItem(row) is ListViewItem item)
        {
            var top = item.TransformToVisual(scroller).TransformPoint(default).Y;
            scroller.ChangeView(null, scroller.VerticalOffset + top - (scroller.ViewportHeight - item.ActualHeight) / 2, null, disableAnimation: true);
            (item.ContentTemplateRoot as MessageView)?.PointOut();
        }
    }

    private void OnNewestClick(object sender, RoutedEventArgs e)
    {
        Chat!.ShowNewest();
        ScrollToEnd();
        FocusBox();
    }

    private void OnSearchClick(object sender, RoutedEventArgs e)
    {
        // Ctrl+F also works while no conversation is open.
        if (Chat is { } chat)
        {
            Show.Window.OpenSide("Search in conversation", new ChatSearchBody(chat.Thread));
        }
    }

    private void Send()
    {
        if (Chat is not { } chat)
        {
            return;
        }

        // The text box marks a new line differently than the website.
        var text = Box.Text.Trim().ReplaceLineEndings("\n");
        foreach (var file in _files)
        {
            _ = chat.SendFileAsync(file, IsVideo(file));
        }

        ClearFiles();
        if (text.Length > 0)
        {
            _ = chat.SendAsync(text);
        }

        Box.Text = chat.Draft = "";
        ScrollToEnd();
    }

    private void ScrollToEnd()
    {
        if (Chat is { Rows.Count: > 0 } chat)
        {
            List.ScrollIntoView(chat.Rows[^1]);
        }
    }

    private void OnReplyRequested(ChatMessage message)
    {
        Chat!.Editing = null;
        Chat.ReplyingTo = message;
        FocusBox();
    }

    private void OnEditRequested(ChatMessage message)
    {
        Chat!.ReplyingTo = null;
        Chat.Editing = message;
        Box.Text = message.Text;
        Box.SelectionStart = Box.Text.Length;
        FocusBox();
    }

    private void OnForwardRequested(ChatMessage message)
    {
        // Another conversation may be open once the people are chosen.
        var thread = Chat!.Thread;
        Show.Window.OpenSide("Forward", new ShareBody("Send", people => _ = ForwardAsync(thread, message, people)));
    }

    private async Task ForwardAsync(ChatThread thread, ChatMessage message, IReadOnlyList<Recipient> people)
    {
        List<string> missed = [];
        foreach (var person in people)
        {
            try
            {
                await _chats.ForwardAsync(thread, message, person);
            }
            catch (InstagramException)
            {
                missed.Add(person.Name);
            }
        }

        _actions.Report(missed.Count == 0 ? "Sent." : $"This could not be sent to {string.Join(", ", missed)}.");
        _ = _inbox.RefreshAsync();
    }

    private void OnContextCloseClick(object sender, RoutedEventArgs e)
    {
        if (Chat!.Editing is not null)
        {
            Box.Text = "";
        }

        Chat.Editing = Chat.ReplyingTo = null;
        FocusBox();
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        // Showing another conversation changes the words too, but nobody has typed them.
        if (Chat is { Editing: null } chat && chat.Draft != Box.Text)
        {
            chat.Draft = Box.Text;
            chat.TellTyping(Box.Text.Length > 0);
        }

        UpdateSending();
    }

    private void OnSelectionChanged(object sender, RoutedEventArgs e) => ShowNames();

    private void OnBoxLostFocus(object sender, RoutedEventArgs e) => HideNames();

    private void HideNames()
    {
        NameCard.Visibility = Visibility.Collapsed;
        _names = [];
    }

    /// <summary>Offers the people of a group while a name is typed.</summary>
    private void ShowNames()
    {
        var people = Chat?.Thread is { IsGroup: true } thread ? thread.People : [];
        var names = people.Count > 0 && Box.SelectionLength == 0 && Mentions.Find(Box.Text, Box.SelectionStart) is { } typed ? Mentions.Suggest(typed.Word, people) : [];
        if (names.SequenceEqual(_names))
        {
            return;
        }

        var wasOpen = _names.Count > 0;
        _names = names;
        NameCard.Visibility = Show.WhenAny(names.Count);
        Names.Children.Clear();
        foreach (var name in names)
        {
            var person = people.FirstOrDefault(person => person.Username == name);
            var row = FriendBubbles.PersonRow(
                person is null ? new Border { Width = 32, Height = 32, Child = new FontIcon { FontSize = 16, Glyph = "\uE716" } } : FriendBubbles.Picture(person, 32),
                name,
                person is null ? "Tell all people in this group" : person.FullName);

            // The words go on where the user has stopped typing.
            row.AllowFocusOnInteraction = row.IsTabStop = false;
            row.CornerRadius = new CornerRadius(12);
            row.Padding = new Thickness(8, 6, 8, 6);
            row.Click += (_, _) => PickName(name);
            var place = Names.Children.Count;
            row.PointerEntered += (_, _) => PointAt(place);
            Names.Children.Add(row);
        }

        if (names.Count > 0)
        {
            PointAt(0);
            if (!wasOpen)
            {
                Motion.Enter(NameCard, new Vector3(0, 8, 0));
            }
        }
    }

    /// <summary>Marks the name that Enter takes over.</summary>
    private void PointAt(int place)
    {
        _name = place;
        foreach (var (at, row) in Names.Children.Cast<Button>().Index())
        {
            // Transparent and not null, so the whole line can be pressed.
            row.Background = at == place ? (Brush)Application.Current.Resources["IgHoverBrush"] : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        }

        FrameworkElementAutomationPeer.FromElement(Box)?.RaiseNotificationEvent(
            AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, _names[place], "names");
    }

    private void PickName(string name)
    {
        if (Mentions.Find(Box.Text, Box.SelectionStart) is { } typed)
        {
            Box.Text = Box.Text.Remove(typed.Start, typed.Word.Length + 1).Insert(typed.Start, $"@{name} ");
            Box.SelectionStart = typed.Start + name.Length + 2;
        }

        HideNames();
    }

    private void OnBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (_names.Count > 0 && e.Key is VirtualKey.Up or VirtualKey.Down or VirtualKey.Enter or VirtualKey.Tab or VirtualKey.Escape)
        {
            e.Handled = true;
            switch (e.Key)
            {
                case VirtualKey.Up or VirtualKey.Down:
                    PointAt((_name + (e.Key == VirtualKey.Up ? _names.Count - 1 : 1)) % _names.Count);
                    break;
                case VirtualKey.Escape:
                    HideNames();
                    break;
                default:
                    PickName(_names[_name]);
                    break;
            }
        }
        else if (e.Key == VirtualKey.Enter && !Show.IsShiftDown)
        {
            e.Handled = true;
            Send();
        }
        else if (e.Key == VirtualKey.Escape && Context.Visibility == Visibility.Visible)
        {
            e.Handled = true;
            OnContextCloseClick(this, e);
        }
    }

    private void OnSendClick(object sender, RoutedEventArgs e)
    {
        Send();
        FocusBox();
    }

    private void OnHeartClick(object sender, RoutedEventArgs e)
    {
        _ = Chat?.SendAsync(MessageView.Heart);
        ScrollToEnd();
    }

    private void OnEmojiClick(object sender, RoutedEventArgs e) => EmojiPicker.Open(EmojiButton, emoji =>
    {
        var at = Box.SelectionStart;
        Box.Text = Box.Text.Remove(at, Box.SelectionLength).Insert(at, emoji);
        Box.SelectionStart = at + emoji.Length;
        FocusBox();
    });

    private void OnTrayClick(object sender, RoutedEventArgs e) => ChatTray.Open(TrayButton, Chat!, ScrollToEnd);

    private async void OnFilesClick(object sender, RoutedEventArgs e)
    {
        AddFiles(await FilePicker.PickAsync(allowsMany: true, [.. PhotoTypes, .. VideoTypes]));
        FocusBox();
    }

    private async void OnPaste(object sender, TextControlPasteEventArgs e)
    {
        var content = Clipboard.GetContent();
        if (content.Contains(StandardDataFormats.StorageItems))
        {
            e.Handled = true;
            AddFiles((await content.GetStorageItemsAsync()).Select(item => item.Path));
        }
        else if (content.Contains(StandardDataFormats.Bitmap) && !content.Contains(StandardDataFormats.Text))
        {
            e.Handled = true;
            var file = FilePicker.NewFile(".png");
            using var picture = await (await content.GetBitmapAsync()).OpenReadAsync();
            await FilePicker.SaveAsPngAsync(picture, file);
            AddFiles([file]);
        }
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (Chat is { IsRequest: false, Thread.HasLeft: false } && e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "Add to message";
        }
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (Chat is { IsRequest: false, Thread.HasLeft: false } && e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            AddFiles((await e.DataView.GetStorageItemsAsync()).OfType<StorageFile>().Select(file => file.Path));
            FocusBox();
        }
    }

    private async void OnVoiceClick(object sender, RoutedEventArgs e)
    {
        var recorder = _recorder = new VoiceRecorder();
        try
        {
            await recorder.StartAsync(_settings.Current.Microphone);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or COMException or IOException)
        {
            Trace.TraceWarning($"Recording could not start: {ex.GetType().Name}");
            recorder.Dispose();
            _recorder = null;
            _actions.Report(ex is UnauthorizedAccessException
                ? "The microphone can't be used. Check it in Windows Settings, under Privacy & security, Microphone."
                : "This microphone can't be used. Choose another one in Settings, under Home and chats.");
            return;
        }

        _recorded.Restart();
        _heardAt = TimeSpan.Zero;
        _clock.Start();
        Wave.Clear();
        Motion.Pulse(RecordingDot);
        RecordingTime.Text = "0:00";
        Unheard.Visibility = Visibility.Collapsed;
        Recording.Visibility = Visibility.Visible;
        Writing.Visibility = Visibility.Collapsed;
    }

    /// <summary>Shows what the microphone hears, so the user can see that it works.</summary>
    private async Task ShowRecordingAsync()
    {
        RecordingTime.Text = $"{_recorded.Elapsed:m\\:ss}";
        if (_recorder is not { } recorder)
        {
            return;
        }

        var level = await recorder.ListenAsync();
        if (level is { } heard && recorder == _recorder)
        {
            Wave.Add(heard, _clock.Interval);
            _heardAt = heard > QuietRoom ? _recorded.Elapsed : _heardAt;
        }

        Show.Text(Unheard, _recorded.Elapsed - _heardAt > LongestPause
            ? $"I can't hear you. This records from {recorder.Microphone}. You can choose another microphone in Settings, under Home and chats."
            : "");
    }

    private async Task StopRecordingAsync(bool send)
    {
        if (_recorder is not { } recorder)
        {
            return;
        }

        _recorder = null;
        var chat = Chat;
        _recorded.Stop();
        _clock.Stop();
        Recording.Visibility = Visibility.Collapsed;
        Writing.Visibility = Visibility.Visible;
        try
        {
            if (send)
            {
                var (file, seconds, loudness) = await recorder.StopAsync();
                _ = chat?.SendVoiceAsync(file, seconds, loudness);
                ScrollToEnd();
            }
            else
            {
                await recorder.CancelAsync();
            }
        }
        catch (Exception ex) when (ex is COMException or IOException or InvalidOperationException)
        {
            Trace.TraceWarning($"Recording could not end: {ex.GetType().Name}");
            _actions.Report(new DriveInfo(Path.GetTempPath()).AvailableFreeSpace < LeastSpace
                ? "Nothing was recorded, because this PC has no space left."
                : "Nothing was recorded. If it happens again, choose another microphone in Settings, under Home and chats.");
        }
        finally
        {
            recorder.Dispose();
        }
    }

    private void OnVoiceSendClick(object sender, RoutedEventArgs e) => _ = StopRecordingAsync(send: true);

    private void OnVoiceCancelClick(object sender, RoutedEventArgs e) => _ = StopRecordingAsync(send: false);

    private void OnBackClick(object sender, RoutedEventArgs e) => Closed?.Invoke();

    private void OnTitleClick(object sender, RoutedEventArgs e)
    {
        if (Chat!.Thread is { IsGroup: false, People: [var partner, ..] })
        {
            Show.Window.Open(partner.Path);
        }
        else
        {
            OnInfoClick(sender, e);
        }
    }

    private void OnInfoClick(object sender, RoutedEventArgs e) => Show.Window.OpenSide("Details", new ChatInfoBody(Chat!));

    private void OnCallClick(object sender, RoutedEventArgs e) => Show.Window.Call(Chat!.Thread, withVideo: false);

    private void OnVideoCallClick(object sender, RoutedEventArgs e) => Show.Window.Call(Chat!.Thread, withVideo: true);

    private async void OnAcceptClick(object sender, RoutedEventArgs e) => await _inbox.AcceptAsync(Chat!);

    private async void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (await Show.ConfirmAsync(this, "Delete this request?", "The conversation goes away from your inbox. They won't be told.", "Delete"))
        {
            await _inbox.DeleteAsync(Chat!.Thread);
        }
    }
}
