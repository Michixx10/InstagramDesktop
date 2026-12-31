namespace InstagramDesktop.Core.Models;

/// <summary>A conversation in the inbox.</summary>
/// <param name="Id">What Instagram calls it when messages are read or sent.</param>
/// <param name="ReadId">What Instagram calls it when it is marked as read.</param>
/// <param name="OwnId">The user's own number as the sender of messages.</param>
/// <param name="OwnNumber">The user's own number on Instagram.</param>
/// <param name="ReadUntil">When the others read it last, or null.</param>
/// <param name="Admins">The numbers of the people who may change a group.</param>
public sealed record ChatThread(
    string Id,
    string ReadId,
    string OwnId,
    string OwnNumber,
    string Title,
    IReadOnlyList<Uri> Avatars,
    IReadOnlyList<Person> People,
    bool IsGroup,
    bool IsMuted,
    bool IsUnread,
    string Preview,
    DateTimeOffset LastAt,
    DateTimeOffset? ReadUntil,
    IReadOnlyList<string> Admins)
{
    /// <summary>What Instagram calls it in a call. Empty if only Instagram's own page can call here.</summary>
    public string CallId { get; init; } = "";

    /// <summary>What Instagram calls the others when it says who is active.</summary>
    public IReadOnlyList<string> ContactIds => [.. People.Select(person => person.ContactId).Where(id => id.Length > 0)];

    /// <summary>When each of the others read it last, by their <see cref="Person.ContactId"/>.</summary>
    public IReadOnlyDictionary<string, DateTimeOffset> Reads { get; init; } = new Dictionary<string, DateTimeOffset>();

    /// <summary>Whether the user keeps it above all others.</summary>
    public bool IsPinned { get; init; }

    /// <summary>What everyone in it sees at its top. Only reading the conversation itself brings them, not the inbox.</summary>
    public IReadOnlyList<PinnedMessage> PinnedMessages { get; init; } = [];

    /// <summary>Whether it is a group that the user is no longer in. Instagram refuses to send to it, to leave it and to delete it.</summary>
    public bool HasLeft { get; init; }

    /// <summary>Whether the newest message is from the user.</summary>
    public bool IsOwnLast { get; init; }

    /// <summary>The newest message, if Instagram's counter still has the conversation as unread although nobody else has written since. Otherwise empty.</summary>
    public string MarkUpTo { get; init; } = "";

    public bool IsAdmin => Admins.Contains(OwnId) || Admins.Contains(OwnNumber);
}

/// <param name="Text">Its words, or what it is if it has none.</param>
public sealed record PinnedMessage(string Id, string Text);

/// <summary>How a conversation looks to everyone in it. Each colour is ARGB, and null where the app's own fits.</summary>
/// <param name="Own">The colours of the user's own messages, from the top of the window to its end.</param>
/// <param name="Details">Small words between the messages.</param>
public sealed record ChatColors(IReadOnlyList<uint> Own, uint? OwnText, uint? Other, uint? OtherText, uint? Details, uint? Header, uint? Background, Uri? Picture);

/// <param name="Id">Empty if Instagram does not say it.</param>
public sealed record ChatTheme(string Id, ChatColors Light, ChatColors Dark);

/// <summary>A theme that the user can choose.</summary>
/// <param name="LightPicture">Null for a theme that is only made of colours.</param>
public sealed record ChatThemeOffer(string Id, string Name, string Details, IReadOnlyList<uint> Colors, Uri? LightPicture, Uri? DarkPicture)
{
    /// <summary>What Instagram calls the look of a conversation without a theme.</summary>
    public const string DefaultId = "3259963564026002";
}

/// <summary>What Instagram told the website by itself.</summary>
/// <param name="IsConnected">Whether it goes on telling. Otherwise, whoever needs news has to ask.</param>
/// <param name="ThreadIds">The conversations that have changed, as in <see cref="ChatThread.Id"/>.</param>
/// <param name="Messages">The new messages, each with its conversation. This does not say which are the user's own.</param>
public sealed record LiveNews(
    bool IsConnected, IReadOnlyList<string> ThreadIds, bool HasMessage, IReadOnlyList<TypingSign> Typing, IReadOnlyList<(string ThreadId, ChatMessage Message)> Messages);

/// <summary>Someone has started or stopped typing.</summary>
/// <param name="ReadId">The conversation, as in <see cref="ChatThread.ReadId"/>.</param>
public sealed record TypingSign(string ReadId, string UserId, bool IsTyping);

/// <summary>When someone used Instagram last, for those who show it.</summary>
/// <param name="ContactId">As in <see cref="ChatThread.ContactIds"/>.</param>
public sealed record ActiveSign(string ContactId, bool IsActive, DateTimeOffset? LastAt);

/// <param name="MailboxId">What Instagram needs to continue the list.</param>
public sealed record InboxBatch(IReadOnlyList<ChatThread> Threads, string? Next, string MailboxId);

/// <summary>Music that the user can send, save or put on a note, or someone's own sound that reels use.</summary>
/// <param name="GroupId">Leads to its page. All versions of a song share it.</param>
/// <param name="Artist">Whose it is. For someone's own sound, this is their username.</param>
/// <param name="Cover">For someone's own sound, this is their picture.</param>
/// <param name="Sound">Half a minute of it, or all of someone's own sound.</param>
/// <param name="Start">Where the part for a note starts, in milliseconds. At first, this is the part that Instagram suggests.</param>
/// <param name="Search">What Instagram calls the search that found it.</param>
public sealed record Song(string Id, string GroupId, string Title, string Artist, Uri? Cover, Uri? Sound, long Start, string Search)
{
    /// <summary>How much of a song a note plays.</summary>
    public const int PartSeconds = 30;

    /// <summary>How many reels use it, in Instagram's words, or empty.</summary>
    public string Reels { get; init; } = "";

    public double Seconds { get; init; }

    public bool IsTrending { get; init; }

    public bool IsSaved { get; init; }

    /// <summary>Someone's own sound, not published music.</summary>
    public bool IsOriginal { get; init; }

    /// <summary>The artist's account, or empty if Instagram does not name one.</summary>
    public string Username { get; init; } = "";

    /// <summary>When this was read, to tell whether it knows of a change the user made.</summary>
    public DateTimeOffset ReadAt { get; } = DateTimeOffset.Now;

    /// <summary>What a note plays of it, in milliseconds. A shorter song plays from its beginning to its end.</summary>
    public long PartLength => Seconds > 0 ? (long)Math.Min(PartSeconds * 1000, Seconds * 1000) : PartSeconds * 1000;

    public long PartStart => Seconds > PartSeconds ? Start : 0;

    /// <summary>The part for a note, such as 0:56 – 1:26.</summary>
    public string Part => $"{TimeSpan.FromMilliseconds(Start):m\\:ss} \u2013 {TimeSpan.FromMilliseconds(Start + (PartSeconds * 1000)):m\\:ss}";

    public string Details => (IsTrending ? "\u2197 " : "")
        + string.Join(" \u2022 ", new[] { Artist, Reels, Seconds > 0 ? $"{TimeSpan.FromSeconds(Seconds):m\\:ss}" : "" }.Where(part => part.Length > 0));
}

/// <summary>What Instagram says about a song next to the reels that use it.</summary>
/// <param name="Song">Null if it says nothing.</param>
/// <param name="IsRestricted">Whether Instagram holds something back there.</param>
public sealed record SongPage(Song? Song, bool IsRestricted);

/// <summary>A moving picture that the user can send.</summary>
public sealed record Gif(string Id, string Description, Uri Video, double Ratio);

/// <summary>Where a sticker comes from. Each kind is sent in its own way.</summary>
public enum StickerKind
{
    Giphy,

    /// <summary>From one of Instagram's own packs.</summary>
    Pack,

    /// <summary>Cut out of a photo by the user or a friend.</summary>
    Cutout,
}

public sealed record Sticker(string Id, StickerKind Kind, string Description, Uri Picture, double Ratio);

/// <param name="Icon">Null for the user's own and recent ones.</param>
public sealed record StickerSection(string Title, Uri? Icon, bool IsRecent, IReadOnlyList<Sticker> Stickers);

public enum AttachmentKind
{
    Photo,
    Video,

    /// <summary>A short video without sound that plays by itself.</summary>
    Gif,
    Voice,
    Sticker,

    /// <summary>A song. Its title and artist are the title and the text.</summary>
    Song,

    /// <summary>A post, reel, story or link that was sent.</summary>
    Share,

    /// <summary>A photo or video that can only be seen once or replayed once, on a phone. The title is what it is, the text how often.</summary>
    Once,

    /// <summary>What the message answers, such as a note. Its title is empty if Instagram does not say what it is.</summary>
    Quote,
}

/// <summary>What is sent on. Each kind goes its own way, like on Instagram's website.</summary>
public enum ForwardKind
{
    File,
    Gif,

    /// <summary>A sticker that moves.</summary>
    Sticker,
    Cutout,
    Song,
    Post,
    Reel,
    Story,
}

/// <param name="Id">What Instagram calls the file, sticker, song or post.</param>
public sealed record Forward(ForwardKind Kind, string Id);

/// <param name="Address">The full version: what plays or opens. Null if there is only a preview.</param>
/// <param name="Path">Where a shared post leads on instagram.com, or empty.</param>
/// <param name="Link">Where a link to another website leads, or null.</param>
public sealed record Attachment(
    AttachmentKind Kind, Uri? Preview, Uri? Address, double Ratio, string Title = "", string Text = "", string Path = "", Uri? Link = null, double Seconds = 0)
{
    public bool IsVideo => Kind == AttachmentKind.Video || Path.StartsWith("/reel", StringComparison.Ordinal);

    /// <summary>How it can be sent on, or null if Instagram's website can't do that, such as for a voice message.</summary>
    public Forward? Forward { get; init; }

    /// <summary>How loud a voice message is over time. Only the differences matter.</summary>
    public IReadOnlyList<double> Loudness { get; init; } = [];
}

/// <param name="SenderId">As in <see cref="Person.ContactId"/>.</param>
public sealed record Reaction(string SenderId, string Emoji);

/// <param name="IsNotice">Written by Instagram, such as "liked a message".</param>
/// <param name="Answered">The message this one answers, or null.</param>
/// <param name="OwnReaction">The emoji the user left, or empty.</param>
public sealed record ChatMessage(
    string Id,
    string SenderId,
    string SenderName,
    Uri? SenderAvatar,
    bool IsOwn,
    bool IsNotice,
    string Text,
    DateTimeOffset SentAt,
    IReadOnlyList<Attachment> Attachments,
    ChatMessage? Answered,
    IReadOnlyList<Reaction> Reactions,
    string OwnReaction,
    bool IsEdited = false)
{
    /// <summary>What is sent on besides words, or null. Several photos in one message can't be.</summary>
    public Forward? Forward => Attachments is [{ Forward: { } forward }] ? forward : null;

    /// <summary>Its words, or what it is if it has none.</summary>
    public string Summary => Text.Length > 0 ? Text : Attachments.FirstOrDefault() switch
    {
        { Kind: AttachmentKind.Photo } => "Photo",
        { Kind: AttachmentKind.Video } => "Video",
        { Kind: AttachmentKind.Gif } => "GIF",
        { Kind: AttachmentKind.Voice } => "Voice message",
        { Kind: AttachmentKind.Sticker } => "Sticker",
        { Kind: AttachmentKind.Song } song => $"♫ {song.Title}",
        { Kind: AttachmentKind.Once } once => $"{once.Title} • {once.Text}",
        { IsVideo: true } => "Reel",
        { Path: var path } when path.StartsWith("/stories/", StringComparison.Ordinal) => "Story",
        { Path: var path } when path.StartsWith("/p/", StringComparison.Ordinal) => "Post",
        { Kind: AttachmentKind.Share, Text.Length: > 0 } share => share.Text,
        _ => "Attachment",
    };
}

/// <summary>A short note that someone shows for a day.</summary>
/// <param name="Song">The title of its music, or empty.</param>
/// <param name="Sound">All of that music, or null.</param>
public sealed record ChatNote(string Id, string AuthorId, string Username, Uri? Avatar, string Text, string Song, Uri? Sound, DateTimeOffset At)
{
    /// <summary>Where the part that the author chose starts, in seconds.</summary>
    public double SoundStart { get; init; }

    public string Artist { get; init; } = "";

    /// <summary>The cover of the song, or null.</summary>
    public Uri? Cover { get; init; }
}

/// <param name="Next">Where the list goes on, or null at its end. For messages newer than a known one, that is towards today.</param>
public sealed record ChatBatch(IReadOnlyList<ChatMessage> Messages, ChatThread? Thread, string? Next);

/// <summary>Someone who can get a message: one person, or a conversation that exists already.</summary>
/// <param name="UserId">Set for a person, otherwise empty.</param>
/// <param name="ThreadId">Set for a conversation, otherwise empty.</param>
public sealed record Recipient(string UserId, string ThreadId, string Name, string Details, Uri? Avatar)
{
    public string Key => UserId + "/" + ThreadId;
}

/// <summary>What a search in messages found: one message, or a conversation with several of them.</summary>
/// <param name="ReadId">The conversation, as in <see cref="ChatThread.ReadId"/>.</param>
/// <param name="ThreadId">What opens the conversation if the inbox does not have it yet. Empty for a group.</param>
/// <param name="MessageId">Empty if there are several.</param>
/// <param name="Title">The conversation, or who wrote the message.</param>
/// <param name="Before">The words in front of the match. Without a match, all there is to say.</param>
public sealed record MessageHit(
    string ReadId, string ThreadId, string MessageId, string Title, Uri? Avatar, DateTimeOffset? SentAt, string Before, string Match = "", string After = "");
