using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Tests;

public sealed class ChatTests
{
    // The user is 100 in conversations and 1 elsewhere, their friend is 200 and 2.
    private static string Thread(string extra = "", string messages = "") => """
        {"data":{"thread":{"as_ig_direct_thread":{"thread_fbid":"555","thread_id":"340","id":"call5","viewer_id":"1","viewer":{"interop_messaging_user_fbid":"100"},
        "users":[{"id":"1","username":"me"},{"id":"2","username":"friend","full_name":"A Friend"}]EXTRA,
        "slide_messages":{"edges":[MESSAGES],"page_info":{"has_next_page":true,"end_cursor":"older"}}}}}}
        """.Replace("EXTRA", extra).Replace("MESSAGES", messages).ReplaceLineEndings("");

    private static string Message(string id, string sender, string content, long at = 1000, string extra = "") =>
        $$$"""{"node":{"message_id":"{{{id}}}","sender_fbid":"{{{sender}}}","timestamp_ms":"{{{at}}}","content":{{{content}}}{{{extra}}}}}""";

    private static string Words(string text) => $$"""{"__typename":"SlideMessageText","text_body":"{{text}}"}""";

    private static ChatThread Only(string text) => ChatParser.ParseInbox(text).Threads.Single();

    [Fact]
    public void NamesAConversationAfterTheOthers()
    {
        var thread = Only(Thread(messages: Message("m1", "200", Words("Hi"))));

        Assert.Equal(("555", "340", "100", "A Friend", "call5"), (thread.Id, thread.ReadId, thread.OwnId, thread.Title, thread.CallId));
        Assert.Equal(["friend"], thread.People.Select(person => person.Username));
    }

    [Fact]
    public void ShowsTheUsersOwnPictureInAConversationWithOneself()
    {
        var thread = Only("""
            {"data":{"thread":{"as_ig_direct_thread":{"thread_fbid":"555","viewer_id":"1","thread_title":"Me","users":[],
            "viewer":{"interop_messaging_user_fbid":"100","profile_pic_url":"https://x.cdninstagram.com/me.jpg"}}}}}
            """.ReplaceLineEndings(""));

        Assert.Equal("https://x.cdninstagram.com/me.jpg", Assert.Single(thread.Avatars).AbsoluteUri);
        Assert.Empty(thread.People);
    }

    [Theory]
    [InlineData("""{"__typename":"SlideMessageNoteXMA","title_icon_type":"MUSIC","title_text":"Song","subtitle_text":"Singer","caption_body_text":""}""", "", "♫ Song • Singer")]
    [InlineData("""{"__typename":"SlideMessageNoteXMA","title_icon_type":"MUSIC","title_text":"Song","subtitle_text":"Singer","caption_body_text":"Words"}""", "", "Words\n♫ Song • Singer")]
    [InlineData("""{"__typename":"SlideMessageNoteXMA","caption_body_text":"Words"}""", "", "Words")]
    [InlineData("""{"__typename":"SlideMessageExpiredPlaceholderXMA","caption_body_text":"Gone","eyebrow_text":"Replied to a note"}""", "Replied to a note", "Gone")]
    public void QuotesTheNoteThatAMessageAnswers(string note, string title, string quote)
    {
        var content = $$"""{"__typename":"SlideMessageXMAContent","xma_text_body":"Nice","xma":{{note}}}""";

        var message = Assert.Single(ChatParser.ParseThread(Thread(messages: Message("m1", "200", content))).Messages);

        var quoted = Assert.Single(message.Attachments);
        Assert.Equal(("Nice", AttachmentKind.Quote, title, quote), (message.Text, quoted.Kind, quoted.Title, quoted.Text));
    }

    [Fact]
    public void ShowsThePictureOfACardWithoutWords()
    {
        var content = """{"__typename":"SlideMessageXMAContent","xma":{"__typename":"SlideMessageStandardXMA","xmaPreviewImage":{"url":"https://x.cdninstagram.com/card.jpg"}}}""";

        var message = Assert.Single(ChatParser.ParseThread(Thread(messages: Message("m1", "200", content))).Messages);

        Assert.Equal("https://x.cdninstagram.com/card.jpg", Assert.Single(message.Attachments).Preview?.AbsoluteUri);
    }

    [Theory]
    [InlineData("200", 500, true)]
    [InlineData("200", 1000, false)]
    [InlineData("100", 0, false)]
    public void KnowsWhatIsUnread(string sender, long readUntil, bool isUnread)
    {
        var receipts = $$$""","slide_read_receipts":[{"participant_fbid":"100","watermark_timestamp_ms":"{{{readUntil}}}"}]""";

        Assert.Equal(isUnread, Only(Thread(receipts, Message("m1", sender, Words("Hi")))).IsUnread);
    }

    [Theory]
    [InlineData(1000, "", "m2")]
    [InlineData(500, "", "")]
    [InlineData(1500, "", "m2")]
    [InlineData(2000, "", "")]
    [InlineData(1000, ""","marked_as_unread":true""", "")]
    public void KnowsWhenOnlyTheUsersOwnShareCountsAsUnread(long readUntil, string extra, string markUpTo)
    {
        var receipts = $$$""","slide_read_receipts":[{"participant_fbid":"100","watermark_timestamp_ms":"{{{readUntil}}}"}]{{{extra}}}""";

        var thread = Only(Thread(receipts, Message("m2", "100", Words("Look"), at: 2000) + "," + Message("m1", "200", Words("Hi"), at: 1000)));

        Assert.Equal((markUpTo, readUntil == 500 || extra.Length > 0), (thread.MarkUpTo, thread.IsUnread));
        Assert.True(thread.IsOwnLast);

        // Something older could still be unread.
        Assert.Empty(Only(Thread(receipts, Message("m2", "100", Words("Look"), at: 2000))).MarkUpTo);
    }

    [Theory]
    [InlineData(""","is_group":true,"input_mode":1""", true)]
    [InlineData(""","is_group":true,"input_mode":0""", false)]
    [InlineData(""","is_group":false,"input_mode":1""", false)]
    [InlineData("", false)]
    public void KnowsGroupsThatTheUserIsNoLongerIn(string extra, bool hasLeft) => Assert.Equal(hasLeft, Only(Thread(extra)).HasLeft);

    [Fact]
    public void DoesNotOfferCallsInEncryptedConversations() => Assert.Empty(Only(Thread(""","instamadillo_cutover":"CUTOVER" """)).CallId);

    [Fact]
    public void SaysWhatThePinnedMessagesAre()
    {
        static string Pinned(string id, string content) => $$"""{"message_id":"{{id}}","content":{{content}}}""";
        var pinned = string.Join(',', Pinned("m9", Words("Two\\nlines")), Pinned("m8", """{"__typename":"SlideMessageImageContent"}"""), Pinned("m7", """{"__typename":"SlideMessageCutoutStickerXMAContent"}"""), Pinned("m6", "null"));

        var thread = ChatParser.ParseThread(Thread($""","pinned_messages":[{pinned}]""")).Thread!;

        Assert.Equal([new("m9", "Two lines"), new("m8", "Photo"), new("m7", "Sticker"), new("m6", "Message")], thread.PinnedMessages);
        Assert.Empty(Only(Thread()).PinnedMessages);
    }

    [Fact]
    public void KnowsWhoHasReadHowFar()
    {
        var thread = Only(Thread(""","slide_read_receipts":[{"participant_fbid":"100","watermark_timestamp_ms":"900"},{"participant_fbid":"200","watermark_timestamp_ms":"500"},{"participant_fbid":"300","watermark_timestamp_ms":"700"}]"""));

        Assert.Equal([new("200", DateTimeOffset.FromUnixTimeMilliseconds(500)), new("300", DateTimeOffset.FromUnixTimeMilliseconds(700))], thread.Reads);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(700), thread.ReadUntil);
    }

    [Theory]
    [InlineData("""{"__typename":"SlideMessageImageContent","attachments":[{"attachment_fbid":"9","attachment_cdn_url":"https://x.cdninstagram.com/1.jpg"}]}""", ForwardKind.File, "9")]
    [InlineData("""{"__typename":"SlideMessageXMAContent","xma":{"target_id":"8","target_url":"https://www.instagram.com/p/Abc/"}}""", ForwardKind.Post, "8")]
    [InlineData("""{"__typename":"SlideMessageXMAContent","xma":{"target_id":"8","target_url":"https://www.instagram.com/reel/Abc/"}}""", ForwardKind.Reel, "8")]
    [InlineData("""{"__typename":"SlideMessageXMAContent","xma":{"target_url":"https://www.instagram.com/stories/some.one/7?reel_id=5"}}""", ForwardKind.Story, "7")]
    [InlineData("""{"__typename":"SlideMessageXMAContent","xma":{"is_quoted":true,"target_url":"https://www.instagram.com/stories/some.one/7?reel_id=5"}}""", null, "")]
    [InlineData("""{"__typename":"SlideMessageXMAContent","xma":{"target_id":"8","target_url":"https://example.com/"}}""", null, "")]
    [InlineData("""{"__typename":"SlideMessageImageContent","attachments":[{"attachment_fbid":"9","attachment_cdn_url":"https://x.cdninstagram.com/1.jpg"},{"attachment_fbid":"10","attachment_cdn_url":"https://x.cdninstagram.com/2.jpg"}]}""", null, "")]
    [InlineData("""{"__typename":"SlideMessageAnimatedMediaContent","animated_media":[{"attachment_webp_url":"https://external.fbcdn.net/emg1/1?a=b&url=https%3A%2F%2Fmedia1.giphy.com%2Fmedia%2Fv1.Y2lk_a%2FxT9IgG%2F200.webp&c=d","is_sticker":false}]}""", ForwardKind.Gif, "xT9IgG")]
    [InlineData("""{"__typename":"SlideMessageAnimatedMediaContent","animated_media":[{"attachment_webp_url":"https://media0.giphy.com/media/xT9IgG/giphy.webp","is_sticker":true}]}""", ForwardKind.Sticker, "xT9IgG")]
    public void KnowsWhatCanBeForwarded(string content, ForwardKind? kind, string id)
    {
        var message = Assert.Single(ChatParser.ParseThread(Thread(messages: Message("m1", "200", content))).Messages);

        Assert.NotEmpty(message.Attachments);
        Assert.Equal(kind is { } known ? new Forward(known, id) : null, message.Forward);
    }

    [Fact]
    public void ReadsMessagesWithTheNewestLast()
    {
        var batch = ChatParser.ParseThread(Thread(messages: string.Join(
            ',',
            Message("m3", "200", """{"__typename":"SlideMessageRavenImage"}""", 3000),
            Message("m2", "200", """{"__typename":"SlideMessageAdminText","text_fragments":[{"plaintext":"A "},{"plaintext":"notice"}]}""", 2000),
            Message("m1", "100", Words("Hi"), 1000, ""","reactions":[{"sender_fbid":"200","reaction":"❤"},{"sender_fbid":"100","reaction":"❤"}],"replied_to_message":{"message_id":"m0","sender_fbid":"200","text_body":"Before"}"""))));

        Assert.Equal(["m1", "m2", "m3"], batch.Messages.Select(message => message.Id));
        Assert.Equal("older", batch.Next);
        var first = batch.Messages[0];
        Assert.Equal((true, "Hi", "m0", "Before", "❤"), (first.IsOwn, first.Text, first.Answered?.Id, first.Answered?.Summary, first.OwnReaction));
        Assert.Equal([new("200", "❤"), new("100", "❤")], first.Reactions);
        Assert.Equal((true, "A notice"), (batch.Messages[1].IsNotice, batch.Messages[1].Text));
        Assert.Equal(("", "Photo • Only on your phone"), (batch.Messages[2].Text, batch.Messages[2].Summary));
    }

    [Theory]
    [InlineData("https://www.instagram.com/p/Abc/", "/p/Abc/", null)]
    [InlineData("https://www.facebook.com/p/Abc/", "", "https://www.facebook.com/p/Abc/")]
    [InlineData("https://example.com/x", "", "https://example.com/x")]
    [InlineData("file:///c:/x", "", null)]
    public void OpensSharedLinksInTheRightPlace(string address, string path, string? link)
    {
        var content = $$$"""{"__typename":"SlideMessageXMAContent","xma":{"target_url":"{{{address}}}","title_text":"T"}}""";
        var share = ChatParser.ParseThread(Thread(messages: Message("m1", "200", content))).Messages.Single().Attachments.Single();

        Assert.Equal((AttachmentKind.Share, path, link), (share.Kind, share.Path, share.Link?.AbsoluteUri));
    }

    [Fact]
    public void ReadsTheNumberOfANewConversation()
    {
        Assert.Equal("9007199254740993", ChatParser.ParseThreadId("""{"thread_v2_id":"9007199254740993"}"""));
        Assert.Empty(ChatParser.ParseThreadId("""{"status":"fail"}"""));
    }

    [Fact]
    public void LeavesOutNotesThatBelongToPosts()
    {
        static string Note(string id, string note) => $$$"""{"inbox_tray_item_id":"{{{id}}}","note_dict":{{{note}}},"pog_info":{"pog_users":[{"id":"2","username":"friend"}]}}""";
        var notes = ChatParser.ParseNotes($$"""{"data":[{{Note("a", """{"text":"Hello","note_style":0,"created_at":5}""")}},{{Note("b", """{"text":"On a post","note_style":9}""")}},{{Note("c", "null")}},{{Note("d", """{"text":"","note_style":0}""")}}]}""");

        Assert.Equal([("a", "friend", "Hello")], notes.Select(note => (note.Id, note.Username, note.Text)));
    }

    [Fact]
    public void ReadsWhichPartOfASongANotePlays()
    {
        var note = Assert.Single(ChatParser.ParseNotes("""
            {"inbox_tray_item_id":"a","note_dict":{"text":"","note_style":1,"note_response_info":{"music_note_response_info":{"music_info":{
            "music_asset_info":{"title":"Song","display_artist":"Singer","progressive_download_url":"https://a.fbcdn.net/whole","cover_artwork_uri":"https://a.cdninstagram.com/cover"},
            "music_consumption_info":{"audio_asset_start_time_in_ms":56500}}}}},"pog_info":{"pog_users":[{"id":"2","username":"friend"}]}}
            """.ReplaceLineEndings("")));

        Assert.Equal(("Song", "Singer", "https://a.fbcdn.net/whole", 56.5), (note.Song, note.Artist, note.Sound?.AbsoluteUri, note.SoundStart));
        Assert.Equal("https://a.cdninstagram.com/cover", note.Cover?.AbsoluteUri);
    }

    [Theory]
    [InlineData("""{"metadata":{"music_info":{"music_asset_info":{"progressive_download_url":"https://a.fbcdn.net/whole"}}}}""", "https://a.fbcdn.net/whole")]
    [InlineData("""{"metadata":{"music_info":null}}""", null)]
    public void FindsAllOfASong(string text, string? address) => Assert.Equal(address, ChatParser.ParseWholeSong(text)?.AbsoluteUri);

    [Fact]
    public void SaysWhichPartOfASongIsChosen() =>
        Assert.Equal("0:56 \u2013 1:26", new Song("1", "1", "Song", "Singer", null, null, 56500, "").Part);

    [Theory]
    [InlineData("slide_messages_after", "end")]
    [InlineData("slide_messages_before", "start")]
    public void ReadsWhatSurroundsAnOldMessage(string list, string next)
    {
        var text = Thread(messages: Message("m1", "100", Words("Hi")))
            .Replace("slide_messages", list, StringComparison.Ordinal)
            .Replace(""""has_next_page":true,"end_cursor":"older"""", $$""""has_next_page":{{(next == "end" ? "true" : "false")}},"has_previous_page":true,"start_cursor":"start","end_cursor":"end"""", StringComparison.Ordinal);
        var batch = ChatParser.ParseThread(text, "100");

        Assert.Equal((next, "m1", true), (batch.Next, batch.Messages.Single().Id, batch.Messages[0].IsOwn));
        Assert.Null(ChatParser.ParseThread(text.Replace("_page\":true", "_page\":false", StringComparison.Ordinal), "100").Next);
    }

    [Theory]
    [InlineData(200, 56500, 30000)]
    [InlineData(12.5, 0, 12500)]
    [InlineData(0, 0, 30000)]
    public void ANotePlaysNoMoreThanThereIsOfASong(double seconds, long start, long length)
    {
        var song = new Song("1", "1", "Song", "Singer", null, null, 56500, "") { Seconds = seconds };
        Assert.Equal((start, length), (song.PartStart, song.PartLength));
    }

    [Fact]
    public void ReadsWhereASearchFoundMessages()
    {
        static string Chat(string info, string thread, string users = """{"id":"2","username":"friend","interop_messaging_user_fbid":"17000000000000001"}""") =>
            $$$"""{"matched_message_info":{{{info}}},"thread":{"users":[{{{users}}}],{{{thread}}} }}""";
        const string One = """{"context_line":"See you","item_info":{"mid":"m1","sender_id":"2","message_text":"See you","timestamp":"1000","matched_message_range_data":[{"offset":4,"length":3}]}}""";
        const string Several = """{"context_line":"16 matched messages"}""";
        var batch = ChatParser.ParseFoundChats($$"""
            {"message_search_results":{"message_search_result_items":[
            {{Chat(One, """ "thread_id":"340","thread_title":"A Friend","is_group":false """)}},
            {{Chat(Several, """ "thread_id":"341","thread_title":"","is_group":true """)}},
            {{Chat(Several, """ "thread_id":"342","thread_title":"A stranger","pending":true """)}}],"has_more":true,"next_offset":5} }
            """.ReplaceLineEndings(""));

        Assert.Equal("5", batch.Next);
        Assert.Equal([("340", "17000000000000001", "m1", "A Friend"), ("341", "", "", "friend")], batch.Items.Select(hit => (hit.ReadId, hit.ThreadId, hit.MessageId, hit.Title)));
        Assert.Equal(("See ", "you", ""), (batch.Items[0].Before, batch.Items[0].Match, batch.Items[0].After));
        Assert.Equal(("16 matched messages", ""), (batch.Items[1].Before, batch.Items[1].Match));
    }

    [Fact]
    public void ReadsTheMessagesASearchFound()
    {
        static string Found(string id, string sender, string text, int offset, int length) =>
            $$$"""{"mid":"{{{id}}}","sender_id":"{{{sender}}}","message_text":"{{{text}}}","timestamp":1000,"matched_message_range_data":[{"offset":{{{offset}}},"length":{{{length}}}}]}""";
        var longStart = new string('a', 60);
        var batch = ChatParser.ParseFoundMessages(
            $$"""{"in_thread_content_results":[{{Found("m1", "1", $"{longStart}word\\nend", 60, 4)}},{{Found("m2", "2", "word", 0, 99)}},{{Found("m3", "3", "word", 9, 9)}}],"has_more":false,"next_offset":10}""", Only(Thread()));

        Assert.Null(batch.Next);
        Assert.Equal(["You", "friend", "Someone"], batch.Items.Select(hit => hit.Title));
        Assert.Equal(($"…{longStart[..40]}", "word", " end"), (batch.Items[0].Before, batch.Items[0].Match, batch.Items[0].After));
        Assert.Equal(("", "word", ""), (batch.Items[1].Before, batch.Items[1].Match, batch.Items[1].After));
        Assert.Equal(("word", ""), (batch.Items[2].Before, batch.Items[2].Match));
    }

    [Theory]
    [InlineData("false", AttachmentKind.Video, "https://a.fbcdn.net/b.mp4")]
    [InlineData("true", AttachmentKind.Sticker, null)]
    public void ReadsMovingPictures(string isSticker, AttachmentKind kind, string? video)
    {
        var content = $$"""{"__typename":"SlideMessageAnimatedMediaContent","animated_media":[{"is_sticker":{{isSticker}},"attachment_webp_url":"https://a.fbcdn.net/b","attachment_mp4_url":"https://a.fbcdn.net/b.mp4","preview_width":200,"preview_height":100}]}""";
        var moving = ChatParser.ParseThread(Thread(messages: Message("m1", "200", content))).Messages.Single().Attachments.Single();

        Assert.Equal((kind, "https://a.fbcdn.net/b", video, 0.5), (moving.Kind, moving.Preview?.AbsoluteUri, moving.Address?.AbsoluteUri, moving.Ratio));
    }

    [Theory]
    [InlineData("Image", 0, true, "Photo • View once")]
    [InlineData("Video", 1, false, "Video • Replay once")]
    [InlineData("Image", 2, true, "Photo")]
    public void ShowsOnlyCameraPhotosThatStayInTheChat(string type, int mode, bool hasPicture, string summary)
    {
        var picture = hasPicture ? """{"preview_cdn_url":"https://scontent.cdninstagram.com/a.jpg","attachment_cdn_url":"https://scontent.cdninstagram.com/b.jpg","preview_width":100,"preview_height":200}""" : "null";
        var batch = ChatParser.ParseThread(Thread(messages: Message("m1", "200", $$"""{"__typename":"SlideMessageRaven{{type}}Content","view_mode":{{mode}},"attachment":{{picture}}}""", 1000)));

        var message = Assert.Single(batch.Messages);
        Assert.Equal(("", summary), (message.Text, message.Summary));
        Assert.Equal(mode == 2, Assert.Single(message.Attachments).Address is not null);
    }

    [Theory]
    [InlineData("reel/abc", "Reel", true)]
    [InlineData("p/abc", "Post", false)]
    [InlineData("stories/someone/1", "Story", false)]
    public void KnowsWhatAMessageAnswers(string path, string summary, bool isVideo)
    {
        var shared = $$$$"""{"__typename":"SlideMessageXMAContent","xma":{"__typename":"SlideMessagePortraitXMA","target_url":"https://www.instagram.com/{{{{path}}}}/","preview_image":{"url":"https://a.cdninstagram.com/a.jpg","width":9,"height":16}}}""";
        var answered = $$$$""","replied_to_message":{"message_id":"m0","sender_fbid":"100","text_body":"","content":{{{{shared}}}}}""";
        var message = Assert.Single(ChatParser.ParseThread(Thread(messages: Message("m1", "200", Words("Hi"), extra: answered))).Messages);

        Assert.Equal((true, summary), (message.Answered?.IsOwn, message.Answered?.Summary));
        var picture = Assert.Single(message.Answered!.Attachments);
        Assert.Equal((isVideo, "https://a.cdninstagram.com/a.jpg"), (picture.IsVideo, picture.Preview?.AbsoluteUri));
    }

    [Fact]
    public void ReadsASongInAMessage()
    {
        var content = """{"__typename":"SlideMessageMusicStickerXMAContent","preview_url":"https://a.fbcdn.net/cover","audio_track":{"title":"Song","display_artist":"Singer","web_30s_preview_download_url":"https://a.fbcdn.net/sound"}}""";
        var song = ChatParser.ParseThread(Thread(messages: Message("m1", "200", content))).Messages.Single().Attachments.Single();

        Assert.Equal(
            (AttachmentKind.Song, "Song", "Singer", "https://a.fbcdn.net/cover", "https://a.fbcdn.net/sound"),
            (song.Kind, song.Title, song.Text, song.Preview?.AbsoluteUri, song.Address?.AbsoluteUri));
    }

    [Fact]
    public void ReadsStickersAndHowEachIsSent()
    {
        const string None = "null";
        static string Moving(string host) => """{"webp":{"width":200,"height":100,"url":"https://HOST/a.webp"}}""".Replace("HOST", host);
        static string Node(string id, string origin, string animated) =>
            """{"node":{"id":"ID","alt_text":"Cat","sticker_send_type":"ORIGIN","animated_info":MOVING,"static_info":{"png":{"width":100,"height":100,"url":"STILL"}}}}"""
                .Replace("ID", id).Replace("ORIGIN", origin).Replace("MOVING", animated).Replace("STILL", origin == "THIRD_PARTY" ? "" : "https://a.fbcdn.net/a.png");
        static string Section(string title, string more, params string[] stickers) =>
            """{"node":{"title":"TITLE",MORE"stickers":{"edges":[LIST]}}}""".Replace("TITLE", title).Replace("MORE", more).Replace("LIST", string.Join(',', stickers));
        const string Pack = """
            "type":"FIRST_PARTY_STICKER","icon_v2":{"light_selected":"https://a.fbcdn.net/icon"},
            """;
        var sections = ChatParser.ParseStickers("""{"sections":{"edges":[LIST]}}""".Replace("LIST", string.Join(
            ',',
            Section("Recents", "", Node("1", "THIRD_PARTY", Moving("media1.giphy.com")), Node("2", "CUTOUT", None), Node("3", "FIRST_PARTY", Moving("a.fbcdn.net")), Node("4", "THIRD_PARTY", Moving("giphy.com.example.com"))),
            Section("Your Stickers", "", Node("5", "", None)),
            Section("GIPHY", "\"type\":\"THIRD_PARTY_STICKER\",", Node("", "", Moving("a.fbsbx.com")), Node("7", "", Moving("a.fbsbx.com"))),
            Section("Hearts ", Pack, Node("8", "", Moving("a.fbcdn.net"))),
            Section("Empty", Pack))));

        Assert.Equal(["Recents", "Your Stickers", "GIPHY", "Hearts"], sections.Select(section => section.Title));
        Assert.Equal(["1 Giphy", "2 Cutout", "3 Pack", "5 Cutout", "7 Giphy", "8 Pack"], sections.SelectMany(section => section.Stickers).Select(sticker => $"{sticker.Id} {sticker.Kind}"));
        Assert.Equal((0.5, "Cat"), (sections[0].Stickers[0].Ratio, sections[0].Stickers[0].Description));
        Assert.Equal([null, null, null, "https://a.fbcdn.net/icon"], sections.Select(section => section.Icon?.AbsoluteUri));
        Assert.Equal([true, false, false, false], sections.Select(section => section.IsRecent));
    }

    [Theory]
    [InlineData("true", "more")]
    [InlineData("false", null)]
    public void ReadsSongs(string hasMore, string? next)
    {
        static string Track(string id, string canShare) => """
            {"node":{"track":{"audio_asset_id":"ID","audio_cluster_id":"cID","title":"Song","display_artist":"Singer","duration_in_ms":185400,"highlight_start_times_in_ms":[4000,9000]},
            "metadata":{"allow_media_creation_with_music":SHARE,"formatted_clips_media_count":"1.3K reels","is_trending_in_clips":true,"is_bookmarked":true}}}
            """.Replace("ID", id).Replace("SHARE", canShare).ReplaceLineEndings("");
        var songs = ChatParser.ParseSongs("""{"alacorn_session_id":"s1","items":{"edges":[LIST],"page_info":{"has_next_page":MORE,"end_cursor":"more"}}}"""
            .Replace("LIST", string.Join(',', Track("1", "true"), """{"node":{"track":null,"metadata":null}}""", Track("2", "false"))).Replace("MORE", hasMore));

        var song = Assert.Single(songs.Items);
        Assert.Equal(("1", "c1", 4000, "s1", true, "\u2197 Singer \u2022 1.3K reels \u2022 3:05"), (song.Id, song.GroupId, song.Start, song.Search, song.IsSaved, song.Details));
        Assert.Equal(next, songs.Next);
    }

    [Fact]
    public void ReadsWhatInstagramTells()
    {
        var news = ChatParser.ParseLive("""
            {"isConnected":true,"news":[{"kind":"SlideUQPPNewMessage","thread":"555","message":{"message_id":"m1","sender_fbid":"2","timestamp_ms":"1000","text_body":"Hi","content":{"__typename":"SlideMessageText","text_body":"Hi"}}},{"kind":"SlideUQPPReadReceipt","thread":"555"},{"chat":"340","person":"2","isTyping":true}]}
            """);

        Assert.True(news is { IsConnected: true, HasMessage: true });
        Assert.Equal(["555"], news.ThreadIds);
        Assert.Equal([new TypingSign("340", "2", true)], news.Typing);
        var (thread, message) = Assert.Single(news.Messages);
        Assert.Equal(("555", "m1", "2", "Hi"), (thread, message.Id, message.SenderId, message.Text));
        Assert.False(ChatParser.ParseLive("""{"isConnected":false,"news":[]}""") is { IsConnected: true } or { HasMessage: true });
    }

    [Fact]
    public void DescribesWhoIsTyping()
    {
        Assert.Equal("", ChatParser.DescribeTyping([], false));
        Assert.Equal("typing\u2026", ChatParser.DescribeTyping(["anna"], false));
        Assert.Equal("anna is typing\u2026", ChatParser.DescribeTyping(["anna"], true));
        Assert.Equal("3 people are typing\u2026", ChatParser.DescribeTyping(["anna", "ben", "cleo"], true));
    }

    [Fact]
    public void DescribesWhoIsActive()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_000_000);
        var signs = ChatParser.ParseActive("""[{"id":"7","isActive":true,"lastAt":1000000},{"id":"8","isActive":false,"lastAt":999700},{"id":"9","isActive":false,"lastAt":0}]""");

        Assert.Equal("Active now", ChatParser.DescribeActive([signs[0]], false, now));
        Assert.Equal("Active 5m ago", ChatParser.DescribeActive([signs[1]], false, now));
        Assert.Equal("", ChatParser.DescribeActive([signs[1]], false, now.AddDays(3)));
        Assert.Equal("", ChatParser.DescribeActive([signs[2]], false, now));
        Assert.Equal("1 active now", ChatParser.DescribeActive(signs, true, now));
    }

    [Theory]
    [InlineData("""{"data":{"presence":{"disabled":false}}}""", true)]
    [InlineData("""{"data":{"presence":{"disabled":true}}}""", false)]
    [InlineData("""{"data":{}}""", false)]
    public void KnowsWhetherTheUserShowsWhenTheyAreActive(string answer, bool expected) =>
        Assert.Equal(expected, ChatParser.ParseShowsActive(answer));

    [Fact]
    public void KnowsPinnedConversationsAndTheNumbersOfTheOthers()
    {
        var thread = Only(Thread(""","is_pin":true""").Replace("""{"id":"2",""", """{"id":"2","interop_messaging_user_fbid":"200",""").Replace("""{"id":"1",""", """{"id":"1","interop_messaging_user_fbid":"100","""));

        Assert.True(thread.IsPinned);
        Assert.Equal(["200"], thread.ContactIds);
        Assert.Equal("200", thread.People.Single().ContactId);
        Assert.False(Only(Thread()).IsPinned);
    }

    [Fact]
    public void DoesNotKeepWhatADisappearingMessageSays()
    {
        const string Passing = """
            ,"expiration_timestamp_ms":"5000","igd_snippet":"A secret","text_body":"A secret"
            """;
        var text = Thread(messages: Message("m1", "200", Words("A secret"), 1000, Passing));

        var message = Assert.Single(ChatParser.ParseThread(text).Messages);
        Assert.StartsWith("This is a disappearing message", message.Text, StringComparison.Ordinal);
        Assert.Empty(message.Attachments);
        Assert.Equal("Disappearing message", Only(text).Preview);
    }

    [Fact]
    public void ReadsTheThemeOfAConversation()
    {
        var theme = ChatParser.ParseTheme("""
            {"data":{"thread":{"theme_data":{"theme_id":"7","app_color_mode":"NORMAL","gradient_colors":["FF005FFF","FFFF2E19"],"outbound_message_text_color":null,"incoming_message_bubble_color":"FFFFF3DD",
            "thread_background_asset":{"url_1024":"https://x.fbcdn.net/light.jpg"},"alternative_themes":[{"app_color_mode":"DARK","gradient_colors":[],"fallback_color":"FF0DFF8A","thread_background_color":"FF002E47"}]}}}}
            """.ReplaceLineEndings(""))!;

        Assert.Equal("7", theme.Id);
        Assert.Equal([0xFF005FFFu, 0xFFFF2E19u], theme.Light.Own);
        Assert.Equal((null, 0xFFFFF3DDu, "/light.jpg"), (theme.Light.OwnText, theme.Light.Other, theme.Light.Picture?.AbsolutePath));
        Assert.Equal([0xFF0DFF8Au], theme.Dark.Own);
        Assert.Equal((0xFF002E47u, null), (theme.Dark.Background, theme.Dark.Picture));
        Assert.Null(ChatParser.ParseTheme("""{"data":{"thread":{"theme_data":null}}}"""));
    }

    [Fact]
    public void ReadsTheThemesToChooseFrom()
    {
        var offers = ChatParser.ParseThemes($$$"""
            {"data":{"direct_selectable_themes":[
            {"id":"7","name":"Meadow","gradient_colors":["FF005FFF"],"background_asset":{"url_1024":"https://x.fbcdn.net/light.jpg"},"alternative_themes":[{"background_asset":{"url_1024":"https://x.fbcdn.net/dark.jpg"}}]},
            {"id":"8","name":"Old","is_deprecated":true},
            {"id":"{{{ChatThemeOffer.DefaultId}}}","name":"Default","gradient_colors":["FF005FFF"]}]}}
            """.ReplaceLineEndings(""));

        Assert.Equal(["Default", "Meadow"], offers.Select(offer => offer.Name));
        Assert.Equal(("/light.jpg", "/dark.jpg"), (offers[1].LightPicture?.AbsolutePath, offers[1].DarkPicture?.AbsolutePath));
        Assert.Null(offers[0].LightPicture);
    }

    [Theory]
    [InlineData("""{"data":{"direct_update_chat_theme":{"id":"7"}}}""", true)]
    [InlineData("""{"data":{"direct_update_chat_theme":null}}""", false)]
    public void KnowsWhetherAThemeWasTaken(string answer, bool expected) => Assert.Equal(expected, ChatParser.HasNewTheme(answer));

    [Fact]
    public void ReadsAVoiceMessageWithItsWaves()
    {
        var content = """{"__typename":"SlideMessageAudiosContent","audio_attachments":[{"attachment_fbid":"5","waveform_data":[0,0.5,"0.25"],"playable_duration_ms":7240,"attachment_cdn_url":"https://a.fbcdn.net/v"}]}""";
        var voice = ChatParser.ParseThread(Thread(messages: Message("m1", "200", content))).Messages.Single().Attachments.Single();

        Assert.Equal((AttachmentKind.Voice, 7.24, "https://a.fbcdn.net/v"), (voice.Kind, voice.Seconds, voice.Address?.AbsoluteUri));
        Assert.Equal([0, 0.5, 0.25], voice.Loudness);
    }
}
