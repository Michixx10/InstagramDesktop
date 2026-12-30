using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using InstagramDesktop.Core.Models;
using static InstagramDesktop.Core.Integration.InstagramJson;

namespace InstagramDesktop.Core.Integration;

/// <summary>Reads conversations, messages and notes.</summary>
public static partial class ChatParser
{
    private static readonly string[] MediaLists = ["attachments", "videos", "ordered_photo_video_attachments"];

    // How much of a long message stands in front of the words that were searched.
    private const int LongestStart = 40;

    // The website leaves these out: they belong to posts, not to the inbox.
    private static readonly long[] NotesOfPosts = [9, 10, 11, 14];

    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static InboxBatch ParseInbox(string text)
    {
        var threads = new List<ChatThread>();
        var mailbox = "";
        string? next = null;
        ForEachDocument(text, document => Walk(document, element =>
        {
            if (Get(element, "as_ig_direct_thread") is { } thread)
            {
                if (ToThread(thread) is { } known && threads.All(other => other.Id != known.Id))
                {
                    threads.Add(known);
                }

                return true;
            }

            if (mailbox.Length == 0 && Get(element, "threads_by_folder") is not null)
            {
                mailbox = Text(element, "id");
            }

            next ??= PostListParser.NextPage(element);
            return false;
        }));
        return new InboxBatch(threads, next, mailbox);
    }

    /// <summary>Reads one conversation, or older messages of it. The newest message comes last.</summary>
    /// <param name="ownId">The user's number in this conversation, if the data does not say.</param>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static ChatBatch ParseThread(string text, string ownId = "")
    {
        var messages = new List<ChatMessage>();
        ChatThread? thread = null;
        string? next = null;
        ForEachDocument(text, document => Walk(document, element =>
        {
            if (Get(element, "as_ig_direct_thread") is { } details)
            {
                thread ??= ToThread(details);
                ownId = thread?.OwnId is { Length: > 0 } own ? own : ownId;
            }

            // The last two are what surrounds an old message: the older ones, and the newer ones, which go on in the other direction.
            var newer = Get(element, "slide_messages_before");
            if ((newer ?? Get(element, "slide_messages") ?? Get(element, "slide_messages_after")) is not { } list)
            {
                return false;
            }

            next ??= newer is null ? PostListParser.NextPage(list) : IsTrue(list, "page_info", "has_previous_page") ? Text(list, "page_info", "start_cursor") : null;
            messages.AddRange(Items(list, "edges").Select(edge => ToMessage(Get(edge, "node"), ownId)).OfType<ChatMessage>());
            return true;
        }));
        return new ChatBatch([.. messages.DistinctBy(message => message.Id).OrderBy(message => message.SentAt)], thread, next);
    }

    /// <summary>Reads the theme of a conversation, or one that the user looks at. Null for Instagram's own look.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static ChatTheme? ParseTheme(string text)
    {
        ChatTheme? theme = null;
        ForEachDocument(text, document => Walk(document, element =>
        {
            if ((Get(element, "theme_data") ?? Get(element, "direct_theme_preview")) is not { ValueKind: JsonValueKind.Object } data)
            {
                return false;
            }

            var dark = Items(data, "alternative_themes").Where(other => Text(other, "app_color_mode") == "DARK").Cast<JsonElement?>().FirstOrDefault();
            theme ??= new ChatTheme(Text(data, "theme_id"), ToColors(data), ToColors(dark ?? data));
            return true;
        }));
        return theme is { Id: ChatThemeOffer.DefaultId } ? null : theme;
    }

    /// <summary>Reads the themes that the user can choose, with Instagram's own look first.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static IReadOnlyList<ChatThemeOffer> ParseThemes(string text)
    {
        var offers = new List<ChatThemeOffer>();
        ForEachDocument(text, document => Walk(document, element =>
        {
            offers.AddRange(Items(element, "direct_selectable_themes").Where(theme => !IsTrue(theme, "is_deprecated")).Select(theme => new ChatThemeOffer(
                Text(theme, "id"), Text(theme, "name"), Text(theme, "subtitle"), ToGradient(theme), PictureOf(theme),
                PictureOf(Items(theme, "alternative_themes").Cast<JsonElement?>().FirstOrDefault()) ?? PictureOf(theme))));
            return false;
        }));
        return [.. offers.Where(offer => offer.Id.Length > 0).OrderByDescending(offer => offer.Id == ChatThemeOffer.DefaultId)];

        static Uri? PictureOf(JsonElement? theme) => Address(theme, "background_asset", "url_1024") ?? Address(theme, "icon_url");
    }

    /// <summary>Whether a conversation has the theme now that the user chose.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static bool HasNewTheme(string answer)
    {
        var isNew = false;
        ForEachDocument(answer, document => isNew |= Get(document, "data", "direct_update_chat_theme") is { ValueKind: JsonValueKind.Object });
        return isNew;
    }

    private static ChatColors ToColors(JsonElement theme) => new(
        ToGradient(theme) is { Count: > 0 } gradient ? gradient : [.. new[] { ToColor(Text(theme, "fallback_color")) }.OfType<uint>()],
        ToColor(Text(theme, "outbound_message_text_color")),
        ToColor(Text(theme, "incoming_message_bubble_color")),
        ToColor(Text(theme, "inbound_message_text_color")),
        ToColor(Text(theme, "secondary_text_color")),
        ToColor(Text(theme, "navigation_bar_color")),
        ToColor(Text(theme, "thread_background_color")),
        Address(theme, "thread_background_asset", "url_1024"));

    private static IReadOnlyList<uint> ToGradient(JsonElement theme) => [.. Items(theme, "gradient_colors").Select(color => ToColor(color.ToString())).OfType<uint>()];

    private static uint? ToColor(string text) => text.Length == 8 && uint.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var color) ? color : null;

    /// <summary>Reads what the app's own script in the website has heard.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static LiveNews ParseLive(string text)
    {
        using var document = JsonDocument.Parse(text);
        var news = Items(document.RootElement, "news").ToArray();
        return new LiveNews(
            IsTrue(document.RootElement, "isConnected"),
            [.. news.Select(item => Text(item, "thread")).Where(id => id.Length > 0).Distinct()],
            news.Any(item => Text(item, "kind").EndsWith("NewMessage", StringComparison.Ordinal)),
            [.. news.Where(item => Text(item, "chat").Length > 0).Select(item => new TypingSign(Text(item, "chat"), Text(item, "person"), IsTrue(item, "isTyping")))],
            [.. news.Select(item => (Text(item, "thread"), Message: ToMessage(Get(item, "message"), ""))).Where(item => item.Message is not null).Select(item => (item.Item1, item.Message!))]);
    }

    /// <summary>Whether the user lets others see when they are active. Only then does Instagram say it about others.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static bool ParseShowsActive(string text)
    {
        var isOn = false;
        ForEachDocument(text, document => Walk(document, element =>
        {
            isOn |= Flag(element, "disabled") == false;
            return false;
        }));
        return isOn;
    }

    /// <summary>Reads who is active from the app's own script in the website.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static IReadOnlyList<ActiveSign> ParseActive(string text)
    {
        using var document = JsonDocument.Parse(text);
        return [.. document.RootElement.EnumerateArray().Select(item => new ActiveSign(
            Text(item, "id"), IsTrue(item, "isActive"), LongNumber(item, "lastAt") is > 0 and var last ? DateTimeOffset.FromUnixTimeSeconds(last) : null))];
    }

    /// <summary>Such as "typing…" or, where several could be meant, "anna is typing…".</summary>
    public static string DescribeTyping(IReadOnlyList<string> names, bool isGroup) => names switch
    {
        [] => "",
        _ when !isGroup => "typing\u2026",
        [var one] => $"{one} is typing\u2026",
        [var one, var other] => $"{one} and {other} are typing\u2026",
        _ => $"{names.Count} people are typing\u2026",
    };

    /// <summary>What stands under the name of a conversation, such as "Active 5m ago". Empty if nobody shows it.</summary>
    public static string DescribeActive(IReadOnlyList<ActiveSign> signs, bool isGroup, DateTimeOffset now)
    {
        // Like on the website, someone who was away for longer is not worth a line.
        bool IsRecent(ActiveSign sign, int days) => sign.LastAt is { } last && now - last < TimeSpan.FromDays(days);
        var active = signs.Count(sign => sign.IsActive);
        if (isGroup)
        {
            var today = signs.Count(sign => sign.IsActive || IsRecent(sign, 1));
            return active > 0 ? $"{active} active now" : today > 0 ? $"{today} active today" : "";
        }

        return active > 0 ? "Active now"
            : signs is [var only] && IsRecent(only, 2) ? $"Active {(now - only.LastAt!.Value < TimeSpan.FromMinutes(1) ? "1m" : FeedText.Age(only.LastAt.Value, now))} ago"
            : "";
    }

    /// <summary>The id of a conversation that was just opened, or empty.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static string ParseThreadId(string text)
    {
        var id = "";
        ForEachDocument(text, document => Walk(document, element =>
        {
            id = id.Length > 0 ? id : LongNumber(element, "thread_v2_id") is > 0 and var number ? $"{number}" : "";
            return id.Length > 0;
        }));
        return id;
    }

    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static IReadOnlyList<ChatNote> ParseNotes(string text)
    {
        var notes = new List<ChatNote>();
        ForEachDocument(text, document => Walk(document, element =>
        {
            if (Get(element, "inbox_tray_item_id") is null)
            {
                return false;
            }

            var note = Get(element, "note_dict");
            var author = Items(Get(element, "pog_info"), "pog_users").Cast<JsonElement?>().FirstOrDefault();
            var music = Get(note, "note_response_info", "music_note_response_info", "music_info");
            var song = Get(music, "music_asset_info");
            var written = Text(note, "text");
            var username = Text(author, "username");
            if (note is not null && !NotesOfPosts.Contains(LongNumber(note, "note_style")) && Username().IsMatch(username) && (written.Length > 0 || song is not null))
            {
                notes.Add(new ChatNote(
                    Text(element, "inbox_tray_item_id"),
                    Id(author),
                    username,
                    Address(author, "profile_pic_url"),
                    written,
                    Text(song, "title"),
                    Address(song, "progressive_download_url"),
                    DateTimeOffset.FromUnixTimeSeconds(Number(note, "created_at") ?? 0))
                {
                    SoundStart = (Number(Get(music, "music_consumption_info"), "audio_asset_start_time_in_ms") ?? 0) / 1000d,
                    Artist = Text(song, "display_artist"),
                    Cover = Address(song, "cover_artwork_uri") ?? Address(song, "cover_artwork_thumbnail_uri"),
                });
            }

            return true;
        }));
        return notes;
    }

    /// <summary>Reads the songs that Instagram lets the user share. The others are left out.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static Batch<Song> ParseSongs(string text)
    {
        var songs = new List<Song>();
        var search = "";
        string? next = null;
        ForEachDocument(text, document => Walk(document, element =>
        {
            search = Text(element, "alacorn_session_id") is { Length: > 0 } id ? id : search;
            if (IsTrue(element, "page_info", "has_next_page") && Text(element, "page_info", "end_cursor") is { Length: > 0 } cursor)
            {
                next = cursor;
            }

            if (Get(element, "track") is not { } track || Text(track, "audio_asset_id").Length == 0)
            {
                return false;
            }

            if (IsTrue(element, "metadata", "allow_media_creation_with_music"))
            {
                var starts = Items(track, "highlight_start_times_in_ms").ToArray();
                songs.Add(new Song(
                    Text(track, "audio_asset_id"),
                    Text(track, "audio_cluster_id"),
                    Text(track, "title"),
                    Text(track, "display_artist"),
                    Address(track, "cover_artwork_uri"),
                    Address(track, "web_30s_preview_download_url"),
                    starts.Length > 0 && starts[0].TryGetInt64(out var start) ? start : 0,
                    search)
                {
                    Reels = Text(element, "metadata", "formatted_clips_media_count"),
                    Seconds = LongNumber(track, "duration_in_ms") / 1000d,
                    IsTrending = IsTrue(element, "metadata", "is_trending_in_clips"),
                    IsSaved = IsTrue(element, "metadata", "is_bookmarked"),
                });
            }

            return true;
        }));
        return new Batch<Song>(songs, next);
    }

    /// <summary>All of a song, from what Instagram says about it. Null if there is only a sample.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static Uri? ParseWholeSong(string text)
    {
        Uri? whole = null;
        ForEachDocument(text, document => whole ??= Address(document, "metadata", "music_info", "music_asset_info", "progressive_download_url"));
        return whole;
    }

    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static IReadOnlyList<StickerSection> ParseStickers(string text)
    {
        var sections = new List<StickerSection>();
        ForEachDocument(text, document => Walk(document, element =>
        {
            if (Get(element, "stickers") is not { } list)
            {
                return false;
            }

            var stickers = new List<Sticker>();
            var isRecent = false;
            foreach (var node in Items(list, "edges").Select(edge => Get(edge, "node")))
            {
                // Recent ones come from everywhere, so they say it themselves. Only the user's own do not.
                var origin = Text(node, "sticker_send_type");
                isRecent |= origin.Length > 0;
                origin = origin.Length > 0 ? origin : Text(element, "type");
                var kind = origin.StartsWith("THIRD_PARTY", StringComparison.Ordinal) ? StickerKind.Giphy
                    : origin.StartsWith("FIRST_PARTY", StringComparison.Ordinal) ? StickerKind.Pack
                    : StickerKind.Cutout;
                var picture = Get(node, "animated_info", "webp") ?? Get(node, "static_info", "png");
                if (Text(node, "id") is { Length: > 0 } id && Address(picture, "url") is { } address)
                {
                    stickers.Add(new Sticker(id, kind, Text(node, "alt_text"), address, Ratio(picture, "width", "height")));
                }
            }

            if (stickers.Count > 0)
            {
                sections.Add(new StickerSection(Text(element, "title").Trim(), Address(element, "icon_v2", "light_selected"), isRecent, stickers));
            }

            return true;
        }));
        return sections;
    }

    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static IReadOnlyList<Gif> ParseGifs(string text)
    {
        var gifs = new List<Gif>();
        ForEachDocument(text, document => Walk(document, element =>
        {
            if (Get(element, "animated_info", "mp4") is not { } video)
            {
                return false;
            }

            if (Address(video, "url") is { } address)
            {
                gifs.Add(new Gif(Text(element, "id"), Text(element, "alt_text"), address, Ratio(video, "width", "height")));
            }

            return true;
        }));
        return gifs;
    }

    /// <summary>Reads whom the user can send something to.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static IReadOnlyList<Recipient> ParseRecipients(string text)
    {
        var recipients = new List<Recipient>();
        ForEachDocument(text, document => Walk(document, element =>
        {
            var threadId = Text(element, "thread_fbid") is { Length: > 0 } number ? number : Text(element, "thread_id");
            if (threadId.Length > 0)
            {
                Person[] people = [.. Items(element, "users").Select(user => PeopleParser.ToPerson(user)).OfType<Person>()];
                var title = Text(element, "thread_title") is { Length: > 0 } name ? name : string.Join(", ", people.Select(person => person.Username));
                recipients.Add(new Recipient(
                    "", threadId, title, people.Length > 1 ? $"{people.Length + 1} people" : "", Address(element, "thread_image_url") ?? people.FirstOrDefault()?.Avatar));
                return true;
            }

            if (PeopleParser.ToPerson(element) is { } user)
            {
                recipients.Add(new Recipient(user.Id, "", user.FullName.Length > 0 ? user.FullName : user.Username, user.Username, user.Avatar));
                return true;
            }

            return false;
        }));
        return [.. recipients.Where(recipient => recipient.Name.Length > 0).DistinctBy(recipient => recipient.Key)];
    }

    /// <summary>Reads in which conversations a search found messages. Requests are left out, because opening one here would answer it.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static Batch<MessageHit> ParseFoundChats(string text)
    {
        var hits = new List<MessageHit>();
        string? next = null;
        ForEachDocument(text, document => Walk(document, element =>
        {
            next ??= NextOffset(element);
            if (Get(element, "matched_message_info") is not { } info)
            {
                return false;
            }

            var thread = Get(element, "thread");
            var readId = Text(thread, "thread_id");
            var isGroup = IsTrue(thread, "is_group");
            var users = Items(thread, "users").ToArray();
            Person[] people = [.. users.Select(user => PeopleParser.ToPerson(user)).OfType<Person>()];
            var title = Text(thread, "thread_title") is { Length: > 0 } name ? name : string.Join(", ", people.Select(person => person.Username));
            if (readId.Length > 0 && !IsTrue(thread, "pending"))
            {
                var threadId = !isGroup && users.Length == 1 && LongNumber(users[0], "interop_messaging_user_fbid") is > 0 and var number ? $"{number}" : "";
                hits.Add(ToHit(Get(info, "item_info"), readId, threadId, title, people.FirstOrDefault()?.Avatar) ?? new MessageHit(readId, threadId, "", title, people.FirstOrDefault()?.Avatar, null, Text(info, "context_line")));
            }

            return true;
        }));
        return new Batch<MessageHit>(hits, next);
    }

    /// <summary>Reads which messages a search found inside one conversation. The newest comes first.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static Batch<MessageHit> ParseFoundMessages(string text, ChatThread thread, Uri? ownPicture = null)
    {
        var hits = new List<MessageHit>();
        string? next = null;
        ForEachDocument(text, document => Walk(document, element =>
        {
            next ??= NextOffset(element);
            if (Text(element, "mid").Length == 0)
            {
                return false;
            }

            var senderId = Text(element, "sender_id") is { Length: > 0 } sender ? sender : $"{LongNumber(element, "sender_id")}";
            var isOwn = senderId == thread.OwnNumber;
            var person = thread.People.FirstOrDefault(person => person.Id == senderId);
            if (ToHit(element, thread.ReadId, thread.Id, isOwn ? "You" : person?.Username ?? "Someone", isOwn ? ownPicture : person?.Avatar) is { } hit)
            {
                hits.Add(hit);
            }

            return true;
        }));
        return new Batch<MessageHit>(hits, next);
    }

    private static string? NextOffset(JsonElement element) =>
        IsTrue(element, "has_more") && LongNumber(element, "next_offset") is > 0 and var offset ? $"{offset}" : null;

    private static MessageHit? ToHit(JsonElement? message, string readId, string threadId, string title, Uri? avatar)
    {
        var id = Text(message, "mid");
        if (id.Length == 0)
        {
            return null;
        }

        var text = Text(message, "message_text");
        var range = Items(message, "matched_message_range_data").Cast<JsonElement?>().FirstOrDefault();
        var start = (int)Math.Clamp(LongNumber(range, "offset"), 0, text.Length);
        var end = (int)Math.Clamp(start + LongNumber(range, "length"), start, text.Length);
        var before = text[..start];
        if (before.Length > LongestStart)
        {
            var from = start - LongestStart;
            before = "…" + text[(char.IsLowSurrogate(text[from]) ? from + 1 : from)..start];
        }

        return new MessageHit(
            readId, threadId, id, title, avatar, DateTimeOffset.FromUnixTimeMilliseconds(LongNumber(message, "timestamp")),
            OneLine(before), OneLine(text[start..end]), OneLine(text[end..]));

        static string OneLine(string part) => part.ReplaceLineEndings(" ");
    }

    private static ChatThread? ToThread(JsonElement? thread)
    {
        var id = Text(thread, "thread_fbid") is { Length: > 0 } number ? number : Text(thread, "thread_key");
        if (id.Length == 0)
        {
            return null;
        }

        var ownId = Text(thread, "viewer", "interop_messaging_user_fbid");
        var ownNumber = Text(thread, "viewer_id") is { Length: > 0 } viewer ? viewer : Text(thread, "viewer", "id");
        Person[] people = [.. Items(thread, "users")
            .Select(user => PeopleParser.ToPerson(user) is { } person ? person with { ContactId = LongNumber(user, "interop_messaging_user_fbid") is > 0 and var number ? $"{number}" : "" } : null)
            .OfType<Person>()
            .Where(person => person.Id != ownNumber)];
        JsonElement?[] messages = [.. Items(Get(thread, "slide_messages"), "edges").Select(edge => Get(edge, "node"))];
        var last = messages.FirstOrDefault();
        var lastAt = Math.Max(LongNumber(thread, "last_activity_timestamp_ms"), LongNumber(last, "timestamp_ms"));
        long ownRead = 0;
        var reads = new Dictionary<string, DateTimeOffset>();
        foreach (var receipt in Items(thread, "slide_read_receipts"))
        {
            var until = LongNumber(receipt, "watermark_timestamp_ms");
            if (Text(receipt, "participant_fbid") == ownId)
            {
                ownRead = until;
            }
            else if (until > 0)
            {
                reads[Text(receipt, "participant_fbid")] = DateTimeOffset.FromUnixTimeMilliseconds(until);
            }
        }

        // In a conversation with oneself, nobody else is there.
        Uri?[] avatars = people.Length > 0 ? [.. people.Select(person => person.Avatar)] : [Address(thread, "viewer", "profile_pic_url")];
        // The user can have shared something without reading what came before.
        var isUnread = IsTrue(thread, "marked_as_unread") || messages.Take(ownRead > 0 ? messages.Length : 1).Any(message => Text(message, "sender_fbid") != ownId && ownRead < LongNumber(message, "timestamp_ms"));
        var preview = Disappears(last) ? "Disappearing message" : Text(last, "igd_snippet") is { Length: > 0 } snippet ? snippet : Text(last, "text_body");
        return new ChatThread(
            id,
            Text(thread, "thread_id"),
            ownId,
            ownNumber,
            Text(thread, "thread_title") is { Length: > 0 } title ? title : string.Join(", ", people.Select(person => person.FullName.Length > 0 ? person.FullName : person.Username)),
            [.. avatars.OfType<Uri>()],
            people,
            IsTrue(thread, "is_group"),
            IsTrue(thread, "is_muted"),
            isUnread,
            preview,
            DateTimeOffset.FromUnixTimeMilliseconds(lastAt),
            reads.Count > 0 ? reads.Values.Max() : null,
            [.. Items(thread, "adminUserIds").Concat(Items(thread, "admin_user_ids")).Select(id => id.ToString())])
        {
            PinnedMessages = [.. Items(thread, "pinned_messages").Select(ToPinned)],
            Reads = reads,
            IsPinned = IsTrue(thread, "is_pin"),

            HasLeft = IsTrue(thread, "is_group") && LongNumber(thread, "input_mode") == 1,
            IsOwnLast = Text(last, "sender_fbid") == ownId,

            // Sharing a post does not move the user's own mark. Only a mark among these messages tells that nothing older is unread.
            MarkUpTo = !isUnread && ownRead < lastAt && messages.Any(message => LongNumber(message, "timestamp_ms") <= ownRead) ? IdOf(last) : "",

            // Calls in encrypted conversations need more than the number.
            CallId = Text(thread, "instamadillo_cutover") is "CUTOVER" or "DEFAULT_E2EE" ? "" : Text(thread, "id"),
        };
    }

    /// <summary>Whether a message goes away some time after it was sent or seen.</summary>
    private static bool Disappears(JsonElement? message) => LongNumber(message, "expiration_timestamp_ms") > 0 || LongNumber(message, "view_expiration_timestamp_ms") > 0;

    // Instagram says less about these than about other messages.
    private static PinnedMessage ToPinned(JsonElement message)
    {
        var type = Text(message, "content", "__typename");
        var words = Text(message, "content", "text_body");
        return new PinnedMessage(IdOf(message), words.Length > 0 ? words.ReplaceLineEndings(" ") : type switch
        {
            "SlideMessageImageContent" => "Photo",
            "SlideMessageVideosContent" => "Video",
            "SlideMessageMultiMediaContent" => "Photos and videos",
            "SlideMessageAnimatedMediaContent" => "GIF",
            "SlideMessageAudiosContent" => "Voice message",
            "SlideMessageXMAContent" => "Attachment",
            _ => type.Contains("Sticker", StringComparison.Ordinal) ? "Sticker" : "Message",
        });
    }

    private static string IdOf(JsonElement? message) => Text(message, "message_id") is { Length: > 0 } number ? number : Text(message, "id");

    private static ChatMessage? ToMessage(JsonElement? node, string ownId)
    {
        var id = IdOf(node);
        if (id.Length == 0)
        {
            return null;
        }

        // Its sender trusts that it is gone after a while. Instagram's website leaves it out for that reason, and this app does not keep it either.
        var isPassing = Disappears(node);
        var content = isPassing ? null : Get(node, "content");
        var isNotice = Text(content, "__typename") == "SlideMessageAdminText";
        var text = isNotice
            ? string.Concat(Items(content, "text_fragments").Select(part => Text(part, "plaintext")))
            : Text(content, "text_body") is { Length: > 0 } body ? body : Text(content, "xma_text_body") is { Length: > 0 } answer ? answer : isPassing ? "" : Text(node, "text_body");
        Attachment[] attachments = [.. ToAttachments(content)];
        if (text.Length == 0 && attachments.Length == 0)
        {
            if (isNotice)
            {
                return null;
            }

            text = isPassing ? "This is a disappearing message. Open it in the Instagram app on your phone." : "This message can only be seen in the Instagram app.";
        }

        var sender = Text(node, "sender_fbid");
        var reactions = Items(node, "reactions").Select(reaction => new Reaction(Text(reaction, "sender_fbid"), Text(reaction, "reaction"))).Where(reaction => reaction.Emoji.Length > 0).ToArray();
        return new ChatMessage(
            id,
            sender,
            Text(node, "sender", "user_dict", "username") is { Length: > 0 } username ? username : Text(node, "sender", "name"),
            Address(node, "sender", "user_dict", "profile_pic_url"),
            ownId.Length > 0 && sender == ownId,
            isNotice,
            text,
            DateTimeOffset.FromUnixTimeMilliseconds(LongNumber(node, "timestamp_ms")),
            attachments,
            ToMessage(Get(node, "replied_to_message"), ownId),
            reactions,
            reactions.FirstOrDefault(reaction => reaction.SenderId == ownId)?.Emoji ?? "",
            Items(node, "slide_edit_history").Any());
    }

    private static IEnumerable<Attachment> ToAttachments(JsonElement? content)
    {
        var type = Text(content, "__typename");
        foreach (var item in MediaLists.SelectMany(name => Items(content, name)))
        {
            yield return ToMedia(item, type.Contains("Video", StringComparison.Ordinal) || Text(item, "attachment_type").Contains("VIDEO", StringComparison.OrdinalIgnoreCase)) with
            {
                Forward = ToForward(ForwardKind.File, Text(item, "attachment_fbid")),
            };
        }

        foreach (var voice in Items(content, "audio_attachments"))
        {
            yield return new Attachment(AttachmentKind.Voice, null, Address(voice, "attachment_cdn_url"), 0, Seconds: LongNumber(voice, "playable_duration_ms") / 1000d)
            {
                Loudness = [.. Items(voice, "waveform_data").Select(level => double.TryParse(level.ToString(), CultureInfo.InvariantCulture, out var value) ? value : 0)],
            };
        }

        // A photo from the camera that its sender let stay in the chat (2) is an ordinary one. Instagram sends the website
        // no picture for those that can be seen once (0) or replayed once (1), and no way to tell the sender it was opened.
        if (LongNumber(content, "view_mode") == 2 && Get(content, "attachment") is { } kept)
        {
            yield return ToMedia(kept, type.Contains("Video", StringComparison.Ordinal));
        }
        else if (type.Contains("Raven", StringComparison.Ordinal))
        {
            yield return new Attachment(
                AttachmentKind.Once,
                null,
                null,
                0,
                type.Contains("Video", StringComparison.Ordinal) ? "Video" : "Photo",
                Number(content, "view_mode") switch { 0 => "View once", 1 => "Replay once", _ => "Only on your phone" });
        }

        foreach (var moving in Items(content, "animated_media"))
        {
            // A GIF moves when it is opened. A sticker moves by itself.
            var isSticker = IsTrue(moving, "is_sticker");
            var video = isSticker ? null : Address(moving, "attachment_mp4_url");
            yield return new Attachment(
                video is null ? AttachmentKind.Sticker : AttachmentKind.Video,
                Address(moving, "attachment_webp_url") ?? Address(moving, "preview_cdn_url"),
                video,
                Ratio(moving, "preview_width", "preview_height"),
                Text(moving, "alt_text"))
            {
                Forward = ToForward(isSticker ? ForwardKind.Sticker : ForwardKind.Gif, GiphyId().Match(Uri.UnescapeDataString(Text(moving, "attachment_webp_url"))).Groups[1].Value),
            };
        }

        if (Get(content, "audio_track") is { } track)
        {
            yield return new Attachment(
                AttachmentKind.Song, Address(content, "preview_url"), Address(track, "web_30s_preview_download_url"), 1, Text(track, "title"), Text(track, "display_artist"))
            {
                Forward = ToForward(ForwardKind.Song, Text(content, "audio_asset_id")),
            };
        }
        else if (type.Contains("Sticker", StringComparison.Ordinal) && Address(content, "preview_url") is { } sticker)
        {
            yield return new Attachment(AttachmentKind.Sticker, sticker, null, Ratio(content, "preview_width", "preview_height"), Text(content, "alt_text"))
            {
                Forward = ToForward(ForwardKind.Cutout, Text(content, "sticker_fbid")),
            };
        }

        foreach (var file in Items(content, "file_attachments"))
        {
            yield return new Attachment(AttachmentKind.Share, null, null, 0, Text(file, "filename"), "File", Link: Address(file, "attachment_cdn_url"));
        }

        if (Get(content, "xma") is { } share)
        {
            var shareType = Text(share, "__typename");
            if (shareType is "SlideMessageNoteXMA" or "SlideMessageExpiredPlaceholderXMA")
            {
                var isMusic = Text(share, "title_icon_type") == "MUSIC";
                var song = string.Join(" • ", new[] { Text(share, "title_text"), Text(share, "subtitle_text") }.Where(part => part.Length > 0));
                string[] lines = [Text(share, "caption_body_text"), isMusic && song.Length > 0 ? $"♫ {song}" : song];
                yield return new Attachment(AttachmentKind.Quote, null, null, 0, Text(share, "eyebrow_text"), string.Join('\n', lines.Where(line => line.Length > 0)));
                yield break;
            }

            var target = Uri.TryCreate(Text(share, "target_url"), UriKind.Absolute, out var address) ? address : null;
            var path = target is null ? null : InstagramSite.PathOf(target);
            var preview = Get(share, "preview_image") ?? Get(share, "xmaPreviewImage");
            yield return new Attachment(
                AttachmentKind.Share,
                Address(preview, "url") ?? Address(preview, "fallback_url"),
                null,
                Ratio(preview, "width", "height"),
                Text(share, "header_title_text"),
                Text(share, "title_text") is { Length: > 0 } title ? title : Text(share, "caption_body_text"),
                path ?? "",
                path is null && target?.Scheme is "https" or "http" ? target : null)
            {
                Forward = path?.Split('/', '?') switch
                {
                    ["", "p", ..] => ToForward(ForwardKind.Post, Text(share, "target_id")),
                    ["", "reel", ..] => ToForward(ForwardKind.Reel, Text(share, "target_id")),
                    ["", "stories", not "highlights", var story, ..] when story.Length > 0 && story.All(char.IsAsciiDigit) && !IsTrue(share, "is_quoted") => new Forward(ForwardKind.Story, story),
                    _ => null,
                },
            };
        }
    }

    // Instagram hands GIFs out itself, but keeps GIPHY's address in its own: …?url=https%3A%2F%2Fmedia1.giphy.com%2Fmedia%2Fv1.…%2F<id>%2F200.webp
    [GeneratedRegex(@"giphy\.com/media/(?:v1\.[^/]+/)?(\w+)/")]
    private static partial Regex GiphyId();

    private static Forward? ToForward(ForwardKind kind, string id) => id.Length > 0 ? new Forward(kind, id) : null;

    private static Attachment ToMedia(JsonElement item, bool isVideo) => new(
        isVideo ? AttachmentKind.Video : AttachmentKind.Photo,
        Address(item, "preview_cdn_url") ?? Address(item, "preview_cdn_fallback_url"),
        Address(item, "attachment_cdn_url") ?? Address(item, "attachment_cdn_fallback_url"),
        Ratio(item, "preview_width", "preview_height"));

    private static double Ratio(JsonElement? item, string width, string height) =>
        LongNumber(item, width) is > 0 and var wide && LongNumber(item, height) is > 0 and var high ? (double)high / wide : 1;
}
