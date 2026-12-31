using System.Text.RegularExpressions;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace InstagramDesktop.App.Controls;

/// <summary>One message of a conversation.</summary>
public sealed partial class MessageView : UserControl
{
    public const string Heart = "❤";

    public static readonly DependencyProperty RowProperty = DependencyProperty.Register(
        nameof(Row), typeof(ChatRow), typeof(MessageView), new PropertyMetadata(null, (view, _) => ((MessageView)view).Update()));

    private const double MediaWidth = 240;
    private const int MostReaders = 8;

    private static readonly Brush Clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

    private static readonly SettingsStore s_settings = App.Services.GetRequiredService<SettingsStore>();
    private static readonly PostActions s_actions = App.Services.GetRequiredService<PostActions>();

    private LinearGradientBrush? _gradient;
    private Border? _voice;
    private string _media = "";

    // The part of the list that is on screen, seen from here.
    private Rect _viewport;

    // Instagram only lets the user change a message for this long.
    private static readonly TimeSpan EditTime = TimeSpan.FromMinutes(15);

    public MessageView()
    {
        InitializeComponent();
        Look.Follow(this, static view => view.ShowShape());
        SizeChanged += (_, e) => Body.MaxWidth = Quote.MaxWidth = Math.Clamp(e.NewSize.Width * 0.62, MediaWidth, 520);
        EffectiveViewportChanged += (_, e) =>
        {
            _viewport = e.EffectiveViewport;
            PlaceGradient();
        };
        // The user may come back from the settings.
        Loaded += (_, _) => ShowStamp();
        GotFocus += (_, _) => Actions.Opacity = 1;
        LostFocus += (_, _) => Actions.Opacity = 0;
        Root.ContextRequested += (_, e) =>
        {
            if (CanAct)
            {
                e.Handled = true;
                CreateMenu().ShowAt(MoreButton);
            }
        };
    }

    /// <summary>What the page does with the message: answer it, change it or send it on.</summary>
    public event Action<ChatMessage>? ReplyRequested;

    public event Action<ChatMessage>? EditRequested;

    public event Action<ChatMessage>? ForwardRequested;

    public ChatRow? Row
    {
        get => (ChatRow?)GetValue(RowProperty);
        set => SetValue(RowProperty, value);
    }

    /// <summary>The look of the conversation, or null for the app's own.</summary>
    public ChatColors? Colors
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            _gradient = value is { Own.Count: > 1 } ? CreateGradient(value.Own) : null;
            PaintBubble(OwnFill, isOwn: true);
            PaintBubble(OtherFill, isOwn: false);
            Show.Paint(OwnText, TextBlock.ForegroundProperty, value?.OwnText);
            Show.Paint(OtherText, TextBlock.ForegroundProperty, value?.OtherText);
            foreach (var words in new[] { Time, Notice, Sender, QuoteTitle, Stamp, Status })
            {
                Show.Paint(words, TextBlock.ForegroundProperty, value?.Details);
            }

            _media = "";
            Update();
            PlaceGradient();
        }
    }

    /// <summary>Shows that this is the message the user was looking for.</summary>
    public void PointOut() => Motion.PointOut(Marked);

    /// <summary>The conversation it belongs to.</summary>
    private ChatFeed? Chat => (Show.Parent<ListView>(this)?.DataContext) as ChatFeed;

    private ChatMessage Message => Row!.Message;

    private bool CanAct => Row is { IsWaiting: false, Message.IsNotice: false };

    private static LinearGradientBrush CreateGradient(IReadOnlyList<uint> colors)
    {
        var brush = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute };
        for (var i = 0; i < colors.Count; i++)
        {
            brush.GradientStops.Add(new GradientStop { Color = Show.Color(colors[i]), Offset = (double)i / (colors.Count - 1) });
        }

        return brush;
    }

    /// <summary>The colours run through the whole list, and each message shows the part that is behind it.</summary>
    private void PlaceGradient()
    {
        if (_gradient is not null && _viewport.Height > 0)
        {
            var top = _viewport.Top - Body.TransformToVisual(this).TransformPoint(default).Y;
            _gradient.StartPoint = new Point(0, top);
            _gradient.EndPoint = new Point(0, top + _viewport.Height);
        }
    }

    private void PaintBubble(Border bubble, bool isOwn)
    {
        if (isOwn && _gradient is not null)
        {
            bubble.Background = _gradient;
        }
        else
        {
            Show.Paint(bubble, Border.BackgroundProperty, isOwn ? Colors?.Own.Cast<uint?>().FirstOrDefault() : Colors?.Other);
        }
    }

    private void Update()
    {
        if (Row is not { } row)
        {
            return;
        }

        var message = row.Message;
        var isOwn = message.IsOwn;
        Show.Text(Time, row.Time);
        Show.Text(Notice, message.IsNotice ? message.Text : "");
        Line.Visibility = Show.Unless(message.IsNotice);
        if (message.IsNotice)
        {
            return;
        }

        var side = isOwn ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        Line.Margin = new Thickness(0, row.IsFirst ? 8 : 2, 0, 0);
        Avatar.Visibility = Show.Unless(isOwn);
        Avatar.Opacity = row.IsLast ? 1 : 0;
        Avatar.IsHitTestVisible = Avatar.IsTabStop = row.IsLast;
        AvatarPicture.Source = row.IsLast && !isOwn ? Show.SmallPicture(message.SenderAvatar, 28) : null;
        AutomationProperties.SetName(Avatar, message.SenderName);
        Show.Text(Sender, row.ShowsName ? message.SenderName : "");
        ShowQuote(message, side);

        // The buttons stand on the inner side of the message.
        Beside.HorizontalAlignment = side;
        UIElement[] parts = isOwn ? [Actions, Stamp, Body] : [Body, Stamp, Actions];
        if (!Beside.Children.SequenceEqual(parts))
        {
            // Only then, because a GIF starts again when it is taken out.
            Beside.Children.Clear();
            foreach (var part in parts)
            {
                Beside.Children.Add(part);
            }
        }

        Actions.Visibility = Show.When(CanAct);
        ShowStamp();
        ShowMedia(message, side);
        ShowText(message);
        Bubble.HorizontalAlignment = side;
        ShowShape();

        Reactions.Visibility = Show.WhenAny(message.Reactions.Count);
        Reactions.HorizontalAlignment = side;
        var emojis = message.Reactions.Select(reaction => reaction.Emoji).Distinct().ToArray();
        ReactionText.Text = string.Concat(emojis) + (message.Reactions.Count > emojis.Length ? $" {message.Reactions.Count}" : "");
        AutomationProperties.SetName(Reactions, $"Reactions: {ReactionText.Text}. Press to see who");
        ShowReaders(row.Readers);

        Body.Opacity = row.IsSending ? 0.6 : 1;
        Failed.Visibility = Show.When(row.HasFailed);
        Failed.HorizontalAlignment = Status.HorizontalAlignment = side;
        Show.Text(Status, row.HasFailed ? "" : row.Status);
        AutomationProperties.SetName(this, $"{(isOwn ? "You" : message.SenderName)}: {message.Summary}, {message.SentAt.ToLocalTime():t}");
    }

    private void ShowReaders(IReadOnlyList<Person> readers)
    {
        Readers.Visibility = Show.WhenAny(readers.Count);
        ReaderFaces.Children.Clear();
        foreach (var reader in readers.Take(MostReaders))
        {
            ReaderFaces.Children.Add(FriendBubbles.Picture(reader, 16));
        }

        if (readers.Count > MostReaders)
        {
            ReaderFaces.Children.Add(new TextBlock { FontSize = 12, Style = (Style)Application.Current.Resources["SecondaryTextStyle"], Text = $"+{readers.Count - MostReaders}" });
        }

        AutomationProperties.SetName(Readers, $"Seen by {string.Join(", ", readers.Select(reader => reader.Username))}");
    }

    private void ShowStamp() => Show.Text(Stamp, s_settings.Current.ShowsTimes && Row is { } row ? $"{row.Message.SentAt.ToLocalTime():t}" : "");

    /// <summary>What the message answers: a note, or another message with its picture.</summary>
    private void ShowQuote(ChatMessage message, HorizontalAlignment side)
    {
        const double Width = 132;
        var (isOwn, answered) = (message.IsOwn, message.Answered);
        var note = message.Attachments.FirstOrDefault(attachment => attachment.Kind == AttachmentKind.Quote);
        var picture = note is null ? answered?.Attachments.FirstOrDefault(attachment => attachment.Preview is not null) : null;
        Quote.Visibility = Show.WhenText(note?.Text ?? answered?.Summary ?? "");
        Quote.HorizontalAlignment = QuoteTitle.HorizontalAlignment = QuoteBody.HorizontalAlignment = QuotePicture.HorizontalAlignment = QuoteWords.HorizontalAlignment = side;
        QuoteBody.FlowDirection = isOwn ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        QuoteTitle.Text = note is null
            ? (isOwn ? "You replied" : answered?.IsOwn == true ? "Replied to you" : answered?.SenderId == message.SenderId ? "Replied" : $"Replied to {answered?.SenderName}")
            : note.Title.Length > 0 ? note.Title
            : isOwn ? "You replied to their note" : "Replied to your note";
        QuotePicture.Visibility = Show.WhenSet(picture);
        QuotePicture.Width = Width;
        QuotePicture.Height = Width * Math.Clamp(picture?.Ratio ?? 1, 0.5, 1.78);
        QuoteImage.Source = Show.SmallPicture(picture?.Preview, (int)Math.Min(Width, QuotePicture.Height));
        QuotePlay.Visibility = Show.When(picture?.IsVideo == true);
        QuoteText.Text = note?.Text ?? answered?.Summary ?? "";

        // A picture says enough by itself, except for the cover of a song.
        QuoteWords.Visibility = Show.When(picture is null or { Kind: AttachmentKind.Song } || answered!.Text.Length > 0);
        QuoteButton.IsHitTestVisible = QuoteButton.IsTabStop = note is null;
        AutomationProperties.SetName(QuoteButton, $"{QuoteTitle.Text}: {QuoteText.Text}. Press to go there");
    }

    private void ShowText(ChatMessage message)
    {
        Bubble.Visibility = Show.WhenText(message.Text);
        var isBig = FeedText.IsFewEmojis(message.Text);
        Bubble.Padding = isBig ? new Thickness(0) : new Thickness(12, 8, 12, 8);
        OwnFill.Visibility = Show.When(message.IsOwn && !isBig);
        OtherFill.Visibility = Show.When(!message.IsOwn && !isBig);
        var (used, unused) = message.IsOwn ? (OwnText, OtherText) : (OtherText, OwnText);
        unused.Visibility = Visibility.Collapsed;
        used.Visibility = Visibility.Visible;
        used.FontSize = isBig ? 40 : 14;
        used.Inlines.Clear();
        var at = 0;
        foreach (Match match in WebAddress().Matches(message.Text))
        {
            WriteWords(message.Text[at..match.Index]);
            at = match.Index + match.Length;
            Write(match.Value, Uri.TryCreate(match.Value, UriKind.Absolute, out var address) ? () => Show.Open(address) : null);
        }

        WriteWords(message.Text[at..]);

        void WriteWords(string words)
        {
            foreach (var (part, path) in FeedText.Split(words))
            {
                // In a chat, "#1" is seldom a hashtag.
                Write(part, path is not null && part[0] == '@' ? () => Show.Window.Open(path) : null);
            }
        }

        void Write(string part, Action? open)
        {
            var run = new Run { Text = part };
            if (open is null)
            {
                used.Inlines.Add(run);
                return;
            }

            var link = new Hyperlink { Foreground = used.Foreground };
            link.Inlines.Add(run);
            link.Click += (_, _) => open();
            used.Inlines.Add(link);
        }
    }

    private void ShowMedia(ChatMessage message, HorizontalAlignment side)
    {
        // The row changes with the messages around it. A recording must not stop for that, and a photo not come again.
        // A GIF or sticker does not even stop when the real message takes the place of the one that waited for it.
        var media = $"{message.IsOwn}" + string.Concat(message.Attachments.Select(attachment => attachment.Kind is AttachmentKind.Gif or AttachmentKind.Sticker
            ? $"|{attachment.Kind}|{(attachment.Forward is { Kind: ForwardKind.Gif or ForwardKind.Sticker } giphy ? giphy.Id : attachment.Preview?.AbsolutePath)}"
            : $"|{message.Id}|{attachment.Kind}|{attachment.Title}|{attachment.Text}|{attachment.Preview?.AbsolutePath}"));
        if (media == _media)
        {
            return;
        }

        _media = media;
        _voice = null;
        Media.Children.Clear();
        foreach (var (place, attachment) in message.Attachments.Index().Where(item => item.Item.Kind != AttachmentKind.Quote))
        {
            FrameworkElement view = attachment.Kind switch
            {
                AttachmentKind.Voice => CreateVoice(attachment, message.IsOwn),
                AttachmentKind.Share => CreateShare(attachment),
                AttachmentKind.Sticker => CreateSticker(attachment),
                AttachmentKind.Song => CreateSong(attachment),
                AttachmentKind.Once => CreateOnce(attachment, message.IsOwn),
                _ => CreatePicture(attachment, place),
            };
            view.HorizontalAlignment = side;
            Media.Children.Add(view);
        }
    }

    private Border CreateVoice(Attachment attachment, bool isOwn)
    {
        var voice = new VoiceView { Style = (Style)Application.Current.Resources[isOwn ? "OwnVoiceStyle" : "OtherVoiceStyle"] };
        Show.Paint(voice, ForegroundProperty, isOwn ? Colors?.OwnText : Colors?.OtherText);
        Show.Paint(voice, VoiceView.FillProperty, isOwn ? Colors?.Own.Cast<uint?>().FirstOrDefault() : Colors?.Other);
        voice.ShowWave(attachment.Loudness);
        voice.Set(attachment.Address, attachment.Seconds);
        var border = _voice = new Border { Padding = new Thickness(10, 8, 12, 8), Child = voice };
        border.Style = (Style)Application.Current.Resources[isOwn ? "OwnBubbleStyle" : "OtherBubbleStyle"];
        PaintBubble(border, isOwn);
        return border;
    }

    private static StickerView CreateSticker(Attachment sticker)
    {
        const double Width = 160;
        var view = new StickerView { Width = Width, Height = Math.Min(Width * Math.Max(sticker.Ratio, 0.4), 240), Address = sticker.Preview };
        AutomationProperties.SetName(view, $"Sticker {sticker.Title}");
        return view;
    }

    /// <summary>Words on something that looks like a message of someone else.</summary>
    private TextBlock CreateWords(string text, bool isTitle, double size = 14, int lines = 1)
    {
        var words = new TextBlock
        {
            FontSize = size,
            FontWeight = isTitle ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            MaxLines = lines,
            Opacity = isTitle ? 1 : 0.7,
            Style = (Style)Application.Current.Resources["OtherBubbleTextStyle"],
            Text = text,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = lines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap,
        };
        Show.Paint(words, TextBlock.ForegroundProperty, Colors?.OtherText);
        return words;
    }

    private Border CreateSong(Attachment song)
    {
        var cover = new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(8), Background = new ImageBrush { ImageSource = Show.Picture(song.Preview, 48), Stretch = Stretch.UniformToFill } };
        var words = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                CreateWords(song.Title, isTitle: true),
                CreateWords(song.Text, isTitle: false, size: 12),
            },
        };
        var sound = new VoiceView { IsSmall = true, Style = (Style)Application.Current.Resources["OtherVoiceStyle"], VerticalAlignment = VerticalAlignment.Center };
        Show.Paint(sound, ForegroundProperty, Colors?.OtherText);
        sound.Set(song.Address, 0);
        var row = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } }, Children = { cover, words, sound } };
        Grid.SetColumn(words, 1);
        Grid.SetColumn(sound, 2);
        var border = new Border { Width = MediaWidth, Padding = new Thickness(8), Child = row, Style = (Style)Application.Current.Resources["OtherBubbleStyle"] };
        Look.FollowBubble(border);
        PaintBubble(border, isOwn: false);
        return border;
    }

    /// <summary>A photo or video that can only be seen once, which Instagram gives to phones alone. Its colours tell it from words.</summary>
    private static Border CreateOnce(Attachment once, bool isOwn)
    {
        static TextBlock Words(string text, double size) => new() { FontSize = size, Style = (Style)Application.Current.Resources["OwnBubbleTextStyle"], Text = text };
        var one = Words("1", 13);
        one.HorizontalAlignment = HorizontalAlignment.Center;
        one.VerticalAlignment = VerticalAlignment.Center;
        var title = Words(once.Title, 14);
        title.FontWeight = one.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        var mark = new Grid
        {
            Width = 28,
            Height = 28,
            Children = { new Ellipse { Stroke = one.Foreground, StrokeDashArray = [2.4, 1.8], StrokeDashCap = PenLineCap.Round, StrokeThickness = 1.75 }, one },
        };
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children = { mark, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, Words(once.Text, 12) } } },
        };
        var bubble = new Border { Padding = new Thickness(10, 8, 16, 8), Child = row, Style = (Style)Application.Current.Resources["OnceBubbleStyle"] };
        Look.FollowBubble(bubble);
        ToolTipService.SetToolTip(bubble, isOwn ? "Instagram shows it only on phones" : "Open it in the Instagram app on your phone");
        return bubble;
    }

    private static PostMedia? ToMedia(Attachment attachment) => (attachment.Preview ?? attachment.Address) is not { } still ? null
        : attachment.Kind is AttachmentKind.Video or AttachmentKind.Gif ? new PostMedia(still, attachment.Address, attachment.Ratio, "")
        : new PostMedia(still, null, attachment.Ratio, "") { Largest = attachment.Address ?? still };

    /// <summary>The photos and videos of a message, with their names on this PC.</summary>
    public static (string Name, PostMedia Media)[] Files(ChatMessage message) => [.. message.Attachments
        .Index()
        .Where(item => item.Item.Kind is AttachmentKind.Photo or AttachmentKind.Video or AttachmentKind.Gif)
        .Select(item => (Name: FileName(message, item.Index), Media: ToMedia(item.Item)!))
        .Where(file => file.Media is not null)];

    /// <summary>What a photo or video is called on this PC. Several can arrive in one second.</summary>
    private static string FileName(ChatMessage message, int place)
    {
        var number = message.Attachments.Count > 1 ? $" {place + 1}" : "";
        return $"{message.SenderName} {message.SentAt.ToLocalTime():yyyy-MM-dd HH.mm.ss.fff}{number}";
    }

    /// <summary>Messages of one person that follow each other are joined at their side.</summary>
    private void ShowShape()
    {
        if (Row is not { } row)
        {
            return;
        }

        var isAlone = Quote.Visibility == Visibility.Collapsed;
        Bubble.CornerRadius = Shape(row.IsFirst && isAlone && Media.Children.Count == 0, row.IsLast);
        _voice?.CornerRadius = Shape(row.IsFirst && isAlone, row.IsLast && Bubble.Visibility == Visibility.Collapsed);

        CornerRadius Shape(bool isFirst, bool isLast)
        {
            var round = Look.Shapes.RoundBubble();
            var (top, bottom) = Look.Shapes.RoundBubbleSide(isFirst, isLast);
            return row.Message.IsOwn ? new CornerRadius(round, top, bottom, round) : new CornerRadius(top, round, round, bottom);
        }
    }

    private Button CreatePicture(Attachment attachment, int place)
    {
        var isGif = attachment.Kind == AttachmentKind.Gif;
        var isVideo = isGif || attachment.Kind == AttachmentKind.Video;
        var picture = new Grid
        {
            Width = MediaWidth,
            Height = Math.Min(MediaWidth * Math.Max(attachment.Ratio, 0.4), 360),
            Background = Clear,
        };
        Look.FollowBubble(picture);
        if ((attachment.Preview ?? (isVideo ? null : attachment.Address)) is { } still)
        {
            var image = new Image { Source = Show.Picture(still, (int)MediaWidth), Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            image.ImageOpened += (_, _) => Motion.FadeIn(image);
            picture.Children.Add(image);
        }
        else
        {
            picture.Children.Add(new Border { Style = (Style)Application.Current.Resources["OtherBubbleStyle"] });
        }

        if (isGif && Motion.CanMove)
        {
            picture.Children.Add(new GifView(attachment.Address!));
        }
        else if (isVideo)
        {
            picture.Children.Add(new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(22),
                Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0xB3, 12, 16, 20)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new FontIcon { FontSize = 18, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White), Glyph = "\uF5B0" },
            });
        }

        var button = new Button { Content = picture, Style = (Style)Application.Current.Resources["PlainButtonStyle"] };
        AutomationProperties.SetName(button, isGif ? $"GIF {attachment.Title}" : isVideo ? "Video" : "Photo");
        button.Click += (_, _) =>
        {
            // With all others of the conversation, to go on to them.
            if (Show.Parent<ChatView>(button)?.Chat is { } chat)
            {
                var files = chat.Rows.SelectMany(row => Files(row.Item.Message)).ToArray();
                var name = FileName(Message, place);
                if (Array.FindIndex(files, file => file.Name == name) is >= 0 and var first)
                {
                    Show.Window.OpenPhotos(files, first);
                }
            }
        };
        return button;
    }

    private Button CreateShare(Attachment attachment)
    {
        // Without a picture it is only as wide as its words.
        var card = new StackPanel { MaxWidth = MediaWidth };
        if (attachment.Preview is { } preview)
        {
            card.Children.Add(new Image { Source = Show.Picture(preview, (int)MediaWidth), Width = MediaWidth, Height = Math.Min(MediaWidth * Math.Max(attachment.Ratio, 0.4), 320), Stretch = Stretch.UniformToFill });
        }

        var words = new StackPanel { Padding = new Thickness(12, 8, 12, 10), Spacing = 2 };
        if (attachment.Title.Length > 0)
        {
            words.Children.Add(CreateWords(attachment.Title, isTitle: true));
        }

        if (attachment.Text.Length > 0)
        {
            words.Children.Add(CreateWords(attachment.Text, isTitle: false, lines: 3));
        }

        if (words.Children.Count == 0 && card.Children.Count == 0)
        {
            words.Children.Add(CreateWords("This can only be seen in the Instagram app.", isTitle: false, lines: 3));
        }

        if (words.Children.Count > 0)
        {
            card.Children.Add(words);
        }

        var canOpen = attachment.Path.Length > 0 || attachment.Link is not null;
        var body = new Border { Child = card, Style = (Style)Application.Current.Resources["OtherBubbleStyle"] };
        Look.FollowBubble(body);
        PaintBubble(body, isOwn: false);
        var button = new Button
        {
            Content = body,
            IsHitTestVisible = canOpen,
            IsTabStop = canOpen,
            Style = (Style)Application.Current.Resources["PlainButtonStyle"],
        };
        AutomationProperties.SetName(button, $"Shared: {attachment.Title} {attachment.Text}");
        button.Click += (_, _) =>
        {
            if (attachment.Path.Length > 0)
            {
                Show.Window.Open(attachment.Path);
            }
            else
            {
                Show.Open(attachment.Link!);
            }
        };
        return button;
    }

    private MenuFlyout CreateMenu()
    {
        var message = Message;
        var menu = new MenuFlyout();
        void Add(string text, string glyph, Action action)
        {
            var item = new MenuFlyoutItem { Icon = new FontIcon { Glyph = glyph }, Text = text };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }

        Add("Reply", "\uE97A", () => ReplyRequested?.Invoke(message));
        Add("React", "\uE76E", () => React(MoreButton));
        if (message.Text.Length > 0)
        {
            Add("Copy", "\uE8C8", () => Show.Copy(message.Text));
        }

        if (message.Text.Length > 0 || message.Forward is not null)
        {
            Add("Forward", "\uE72D", () => ForwardRequested?.Invoke(message));
        }

        if (Chat is { IsRequest: false, Thread: { HasLeft: false } thread } && message.Attachments.All(attachment => attachment.Kind != AttachmentKind.Once))
        {
            var isPinned = thread.PinnedMessages.Any(pinned => pinned.Id == message.Id);
            Add(isPinned ? "Unpin" : "Pin", isPinned ? "\uE77A" : "\uE718", () => _ = PinAsync(message, !isPinned));
        }

        var files = Files(message);
        if (files.Length > 0)
        {
            Add(files.Length > 1 ? $"Save all {files.Length} to PC" : "Save to PC", "\uE896", () => _ = App.Services.GetRequiredService<MediaSaver>().SaveAsync(files));
        }

        if (message.IsOwn && message.Text.Length > 0 && message.Attachments.Count == 0 && DateTimeOffset.Now - message.SentAt < EditTime)
        {
            Add("Edit", "\uE70F", () => EditRequested?.Invoke(message));
        }

        if (message.IsOwn)
        {
            menu.Items.Add(new MenuFlyoutSeparator());
            Add("Unsend", "\uE74D", () => _ = UnsendAsync(message));
        }

        return menu;
    }

    private async Task PinAsync(ChatMessage message, bool isOn)
    {
        // The row may show another message once the question is answered.
        var chat = Chat;
        if (!isOn || chat?.Thread.PinnedMessages.Count < ChatFeed.MostPinned || await Show.ConfirmAsync(
            this, "Replace the oldest pinned message?", $"Only {ChatFeed.MostPinned} messages can be pinned in a conversation. Everyone in it sees them.", "Replace"))
        {
            await (chat?.PinAsync(message, isOn) ?? Task.CompletedTask);
        }
    }

    private async Task UnsendAsync(ChatMessage message)
    {
        // The row may show another message once the question is answered.
        var chat = Chat;
        if (await Show.ConfirmAsync(this, "Unsend this message?", "It goes away for everyone in the conversation. They may have seen it already.", "Unsend"))
        {
            await (chat?.UnsendAsync(message) ?? Task.CompletedTask);
        }
    }

    private void React(FrameworkElement anchor)
    {
        var (chat, message) = (Chat, Message);
        EmojiPicker.OpenReactions(anchor, message.OwnReaction, emoji => _ = chat?.ReactAsync(message, emoji));
    }

    private void OnReactClick(object sender, RoutedEventArgs e) => React(ReactButton);

    private void OnQuoteClick(object sender, RoutedEventArgs e) => _ = Chat?.GoToAsync(Message.Answered!.Id);

    private void OnReplyClick(object sender, RoutedEventArgs e) => ReplyRequested?.Invoke(Message);

    private void OnMoreClick(object sender, RoutedEventArgs e) => CreateMenu().ShowAt(MoreButton);

    private void OnReactionsClick(object sender, RoutedEventArgs e)
    {
        var (chat, message) = (Chat, Message);
        List<Button> rows = [];
        foreach (var (senderId, emoji) in message.Reactions)
        {
            var isOwn = senderId == chat?.Thread.OwnId;
            var person = isOwn
                ? new Person("", s_actions.OwnUsername, "", s_actions.OwnPicture, IsVerified: false)
                : chat?.Thread.People.FirstOrDefault(person => person.ContactId == senderId) ?? new Person("", "", "", null, IsVerified: false);
            var row = FriendBubbles.PersonRow(
                FriendBubbles.Badged(person, 40, FriendBubbles.Emoji(emoji, 11)), isOwn ? "You" : person.Username.Length > 0 ? person.Username : "Someone who left", isOwn ? "Press to take it away" : person.FullName);
            row.Click += (_, _) =>
            {
                if (isOwn)
                {
                    _ = chat!.ReactAsync(message, emoji);
                }
                else if (person.Username.Length > 0)
                {
                    Show.Window.Open(person.Path);
                }
            };
            rows.Add(row);
        }

        ShowPeople(Reactions, "Reactions", rows);
    }

    private void OnReadersClick(object sender, RoutedEventArgs e) => ShowPeople(Readers, "Seen by", Row!.Readers.Select(person =>
    {
        var row = FriendBubbles.PersonRow(FriendBubbles.Picture(person, 40), person.Username, person.FullName);
        row.Click += (_, _) => Show.Window.Open(person.Path);
        return row;
    }));

    private static void ShowPeople(FrameworkElement anchor, string title, IEnumerable<Button> rows)
    {
        var list = new StackPanel { MinWidth = 180, Spacing = 8, Children = { new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Text = title } } };
        var flyout = new Flyout { Content = new ScrollViewer { Content = list, MaxHeight = 320 }, Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Top };
        foreach (var row in rows)
        {
            row.Click += (_, _) => flyout.Hide();
            list.Children.Add(row);
        }

        flyout.ShowAt(anchor);
    }

    private void OnRetryClick(object sender, RoutedEventArgs e) => _ = Chat?.RetryAsync(Message);

    private void OnForgetClick(object sender, RoutedEventArgs e) => Chat?.Forget(Message);

    private void OnAvatarClick(object sender, RoutedEventArgs e)
    {
        if (Message.SenderName.Length > 0)
        {
            Show.Window.Open($"/{Message.SenderName}/");
        }
    }

    private void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (CanAct)
        {
            _ = Chat?.ReactAsync(Message, Heart);
        }
    }

    private void OnPointerEntered(object sender, PointerRoutedEventArgs e) => Actions.Opacity = 1;

    private void OnPointerExited(object sender, PointerRoutedEventArgs e) => Actions.Opacity = 0;

    [GeneratedRegex(@"https?://[^\s<>""]+[^\s<>"".,;:!?)\]]")]
    private static partial Regex WebAddress();
}
