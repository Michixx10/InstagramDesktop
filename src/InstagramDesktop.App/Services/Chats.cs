using System.Globalization;
using System.Text.Json;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>Reads and sends messages and notes. Use this class on the UI thread only.</summary>
public sealed class Chats(InstagramApi api)
{
    // What makes the website load the parts it only needs inside its inbox.
    internal const string Inbox = "PolarisDirectInboxRoot.entrypoint PolarisDirectInbox.react";
    internal const string Info = Inbox + " IGDInboxInfoWrapper.react";
    internal const string Themes = Info + " IGDInboxInfoThemesDialog.react";
    internal const string ThreadMenu = Inbox + " IGDThreadListActionsButtonOffMsys.react IGDThreadListActionsPopoverOffMsys.react";
    internal const string MessageMenu = Inbox + " IGDUserMessageRowMoreActionsMenuOffMsys.react";

    internal const string NoteMenu = Inbox + " IGDInboxTray.react PolarisInboxTrayItemPopover.react";
    internal const string NoteMusic = Inbox + " PolarisInboxTrayComposer.react PolarisInboxTrayComposerMusicPopover.react";
    internal const string Tray = Inbox + " IGDComposerRichContentTray.react";
    internal const string TrayStickers = Tray + " IGDComposerRichContentStickersV2.react";
    internal const string TrayMusic = Tray + " IGDComposerRichContentMusic.react";

    /// <summary>The lists of music that Instagram's website has, as it calls them.</summary>
    public static readonly IReadOnlyList<(string Key, string Title)> SongLists = [("2282005535164995", "For you"), ("top_trends", "Trending"), ("bookmarked", "Saved")];

    private const string MessageMusic = "IG_DIRECT_MUSIC_STICKER";

    private readonly string _browsing = Guid.NewGuid().ToString();

    /// <summary>See <see cref="InstagramApi.IsSlowedDown"/>.</summary>
    public bool IsSlowedDown => api.IsSlowedDown;

    /// <summary>The newest conversations.</summary>
    /// <exception cref="InstagramException" />
    public async Task<InboxBatch> ReadInboxAsync()
    {
        var text = await api.QueryAsync("PolarisDirectInboxQuery", new { device_id_for_iris_subscription = InstagramApi.Device }, partOf: Inbox);
        return await Task.Run(() => ChatParser.ParseInbox(text));
    }

    /// <exception cref="InstagramException" />
    public async Task<InboxBatch> ReadOlderThreadsAsync(string mailboxId, string next)
    {
        var text = await api.QueryAsync(
            "IGDThreadListOffMsysPaginationQuery", new { count = 15, cursor = next, folder = "INBOX", newer_than_timestamp_ms = (string?)null, id = mailboxId }, partOf: Inbox);
        return await Task.Run(() => ChatParser.ParseInbox(text));
    }

    /// <summary>Conversations from people the user has not answered yet.</summary>
    /// <exception cref="InstagramException" />
    public async Task<IReadOnlyList<ChatThread>> ReadRequestsAsync()
    {
        var text = await api.QueryAsync(
            "IGDMessageRequestLeftRailStandaloneQuery", new { device_id_for_iris_subscription = InstagramApi.Device }, partOf: Inbox + " IGDMessageRequestLeftRailStandalone.react");
        return (await Task.Run(() => ChatParser.ParseInbox(text))).Threads;
    }

    /// <summary>The newest messages of a conversation. This does not tell anyone that they were read.</summary>
    /// <exception cref="InstagramException" />
    public async Task<ChatBatch> ReadThreadAsync(string threadId)
    {
        var text = await api.QueryAsync("IGDThreadDetailQuery", new { min_uq_seq_id = (string?)null, thread_fbid = threadId }, partOf: Inbox);
        return await Task.Run(() => ChatParser.ParseThread(text));
    }

    /// <exception cref="InstagramException" />
    public async Task<ChatBatch> ReadOlderMessagesAsync(ChatThread thread, string next)
    {
        var text = await api.QueryAsync("IGDMessageListOffMsysQuery", new
        {
            id = thread.Id,
            after = next,
            first = 20,
            before = (string?)null,
            last = (int?)null,
            newer_than_message_id = (string?)null,
            older_than_message_id = (string?)null,
        }, partOf: Inbox);
        return await Task.Run(() => ChatParser.ParseThread(text, thread.OwnId));
    }

    /// <summary>An old message and those after it. A page further towards today starts at the newest message that is known.</summary>
    /// <exception cref="InstagramException" />
    public Task<ChatBatch> ReadFromAsync(ChatThread thread, string messageId) => ReadAroundAsync(thread, "IGDMessageListAnchorMessageRangeBeforeOffMsysQuery", new
    {
        id = thread.Id,
        after = (string?)null,
        first = (int?)null,
        before = (string?)null,
        last = 20,
        newer_than_message_id = messageId,
        older_than_message_id = (string?)null,
        include_edge_message = true,
        is_anchor_message = true,
    });

    /// <summary>The messages in front of an old one.</summary>
    /// <exception cref="InstagramException" />
    public Task<ChatBatch> ReadBeforeAsync(ChatThread thread, string messageId) => ReadAroundAsync(thread, "IGDMessageListAnchorMessageRangeAfterOffMsysQuery", new
    {
        id = thread.Id,
        after = (string?)null,
        first = 20,
        before = (string?)null,
        last = (int?)null,
        newer_than_message_id = (string?)null,
        older_than_message_id = messageId,
        include_edge_message = false,
        is_anchor_message = true,
    });

    /// <summary>Searches the words of all conversations. A conversation with several matches comes once.</summary>
    public PagedList<MessageHit> FindMessages(string words) => new(async next =>
    {
        var offsets = JsonSerializer.Serialize(new { message_content = int.Parse(next ?? "0", CultureInfo.InvariantCulture) });
        var text = await api.GetNewAsync(
            $"/api/v1/direct_v2/search_secondary/?offsets={Uri.EscapeDataString(offsets)}&query={Uri.EscapeDataString(words)}&result_types={Uri.EscapeDataString("""["message_content"]""")}");
        return await Task.Run(() => ChatParser.ParseFoundChats(text));
    }, hit => hit.ReadId);

    /// <summary>Searches the words of one conversation.</summary>
    public PagedList<MessageHit> FindMessages(ChatThread thread, string words, Uri? ownPicture) => new(async next =>
    {
        var text = await api.GetAsync("/api/v1/direct_v2/in_thread_message_search/", query: new { id = thread.ReadId, offset = next ?? "0", query = words });
        return await Task.Run(() => ChatParser.ParseFoundMessages(text, thread, ownPicture));
    }, hit => hit.MessageId);

    /// <summary>Waits until something happens in a conversation, or half a minute.</summary>
    /// <exception cref="InstagramException" />
    public async Task<LiveNews> ListenAsync() => ChatParser.ParseLive(await api.ListenAsync(Inbox));

    /// <summary>Tells the other person that the user is typing, or has stopped. It ends by itself after a few seconds.</summary>
    /// <exception cref="InstagramException" />
    public Task TellTypingAsync(ChatThread thread, bool isTyping) => api.RunAsync("IGDMAPISendTypingIndicator", "call", [null, thread.ReadId, isTyping], partOf: Inbox);

    /// <summary>Who of these people is active. Null if the user does not show it either, because then Instagram tells nobody.</summary>
    /// <exception cref="InstagramException" />
    public async Task<IReadOnlyList<ActiveSign>?> ReadActiveAsync(IEnumerable<string> contactIds) =>
        ChatParser.ParseShowsActive(await api.QueryAsync("IGPresenceUnifiedSetupQuery", new { }, partOf: Inbox))
            ? ChatParser.ParseActive(await api.ReadActiveAsync(contactIds, Inbox))
            : null;

    /// <exception cref="InstagramException" />
    public Task MarkReadAsync(ChatThread thread, string lastMessageId) => api.SendAsync(
        "useIGDMarkThreadAsReadMutation", new { data = new { item_id = "", message_id = lastMessageId }, metadata = new { ig_thread_igid = thread.ReadId } }, partOf: Inbox);

    /// <exception cref="InstagramException" />
    public Task ReactAsync(ChatThread thread, string messageId, string emoji, bool isOn) => api.SendAsync("IGDirectReactionSendMutation", new
    {
        input = new { emoji, item_id = "", message_id = messageId, reaction_status = isOn ? "created" : "deleted", thread_id = thread.Id },
    });

    /// <exception cref="InstagramException" />
    public Task EditAsync(ChatThread thread, string messageId, string text) => api.SendAsync("IGDirectEditMessageMutation", new
    {
        body = text,
        offline_threading_id = InstagramApi.NewMessage,
        target_item_id = "",
        target_message_id = messageId,
        thread_id = thread.Id,
    });

    /// <summary>Takes a message back for everyone.</summary>
    /// <exception cref="InstagramException" />
    public Task UnsendAsync(ChatThread thread, string messageId) => api.SendAsync(
        "IGDMessageUnsendDialogOffMsysMutation", new { message_id = messageId, send_data = new { thread_id = thread.ReadId } }, partOf: MessageMenu + " IGDMessageUnsendDialogOffMsys.react");

    /// <summary>Keeps a message at the top of the conversation for everyone in it, or lets it go.</summary>
    /// <param name="replacesOldest">Whether the oldest pinned message makes room for it.</param>
    /// <exception cref="InstagramException" />
    public Task PinMessageAsync(ChatThread thread, string messageId, bool isOn, bool replacesOldest) => isOn
        ? api.SendAsync("useIGDPinMessageOffMsysMutation", new { message_id = messageId, should_replace_oldest_pin = replacesOldest, thread_fbid = thread.Id }, partOf: MessageMenu)
        : api.SendAsync("useIGDUnpinMessageOffMsysMutation", new { message_id = messageId, thread_fbid = thread.Id }, partOf: MessageMenu);

    /// <summary>What a conversation looks like, and what it could look like.</summary>
    /// <exception cref="InstagramException" />
    public async Task<(ChatTheme? Theme, IReadOnlyList<ChatThemeOffer> Offers)> ReadThemesAsync(ChatThread thread)
    {
        var text = await api.QueryAsync("IGDInboxInfoThemesDialogQuery", new { threadId = thread.Id }, partOf: Themes);
        return await Task.Run(() => (ChatParser.ParseTheme(text), ChatParser.ParseThemes(text)));
    }

    /// <summary>What a theme looks like, before anyone else sees it.</summary>
    /// <exception cref="InstagramException" />
    public async Task<ChatTheme?> ReadThemeAsync(ChatThemeOffer offer) =>
        ChatParser.ParseTheme(await api.QueryAsync("IGDThemePreviewWithDataQuery", new { themeId = offer.Id }, partOf: Themes)) is { } theme ? theme with { Id = offer.Id } : null;

    /// <summary>Changes the look of a conversation for everyone in it.</summary>
    /// <exception cref="InstagramException" />
    public async Task SetThemeAsync(ChatThread thread, ChatThemeOffer offer)
    {
        if (!ChatParser.HasNewTheme(await api.SendAsync("useIGDUpdateChatThemeOffMsysMutation", new { ig_thread_igid = thread.ReadId, theme_id = offer.Id }, partOf: Themes)))
        {
            throw new InstagramException("The theme could not be changed.");
        }
    }

    /// <summary>Keeps a conversation above all others, or lets it go.</summary>
    /// <exception cref="InstagramException" />
    public Task SetPinnedAsync(ChatThread thread, bool isOn) => api.SendAsync(
        isOn ? "useIGDPinThreadMutation" : "useIGDUnpinThreadMutation", new { pin = isOn, thread_fbid = thread.Id }, partOf: ThreadMenu);

    /// <summary>Nobody else is told.</summary>
    /// <exception cref="InstagramException" />
    public Task MarkUnreadAsync(ChatThread thread) => api.SendAsync(
        "IGDThreadListActionsMarkUnreadOptionOffMsysMutation", new { marked = true, thread_fbid = thread.Id }, partOf: ThreadMenu);

    /// <summary>Stops or restarts Windows and phone notifications for a conversation.</summary>
    /// <exception cref="InstagramException" />
    public Task SetMutedAsync(ChatThread thread, bool isOn) => api.SendAsync(
        "IGDInboxInfoMuteToggleOffMsysMutation", new { mute_seconds = isOn ? -1 : 0, offline_threading_id = InstagramApi.NewMessage, thread_fbid = thread.Id }, partOf: Info);

    /// <summary>Removes a conversation from the user's own inbox.</summary>
    /// <exception cref="InstagramException" />
    public Task DeleteAsync(ChatThread thread) => api.SendAsync(
        "IGDInboxInfoDeleteThreadDialogOffMsysMutation",
        new { should_move_future_requests_to_spam = false, thread_fbid = thread.Id },
        partOf: Info + " IGDInboxInfoDeleteThreadDialogOffMsys.react");

    /// <summary>Moves a request to the inbox, so the user can answer it.</summary>
    /// <exception cref="InstagramException" />
    public Task AcceptAsync(ChatThread thread) => api.SendAsync(
        "useIGDirectAcceptMessageRequestMutation",
        new { ig_inbox_folder = (string?)null, offline_threading_id = InstagramApi.NewMessage, thread_fbid = thread.Id },
        partOf: Inbox + " IGDMessageRequestComposerBannerOffMsys.react");

    /// <exception cref="InstagramException" />
    public Task RenameAsync(ChatThread thread, string title) => api.SendAsync(
        "IGDEditThreadNameDialogOffMsysMutation", new { new_title = title, thread_fbid = thread.Id }, partOf: Info + " IGDEditThreadNameDialogOffMsysRoot.react");

    /// <exception cref="InstagramException" />
    public Task AddPeopleAsync(ChatThread thread, IEnumerable<string> userIds) => api.SendAsync(
        "IGDAddParticipantSubmitBarMutation", new { thread_fbid = thread.Id, user_igids = userIds }, partOf: Info + " IGDAddParticipantDialogRoot.react");

    /// <exception cref="InstagramException" />
    public Task RemovePersonAsync(ChatThread thread, string userId) => api.SendAsync(
        "IGDRemoveFromGroupDialogItemOffMsysMutation", new { thread_fbid = thread.Id, user_igid = userId }, partOf: Info + " IGDGroupMembershipActionDialogOffMsys.react");

    /// <exception cref="InstagramException" />
    public Task LeaveAsync(ChatThread thread) => api.SendAsync(
        "useIGDLeaveChatMutation", new { thread_fbid = thread.Id }, partOf: Info + " IGDInboxInfoLeaveGroupDialogOffMsys.react");

    /// <summary>Gives someone, or the user, another name inside one conversation. An empty one takes it away.</summary>
    /// <exception cref="InstagramException" />
    public Task SetNicknameAsync(ChatThread thread, string userId, string nickname) => api.SendAsync(
        "useIGDEditNicknameMutation",
        new { data = new { nickname, user_igid = userId }, metadata = new { ig_thread_igid = thread.ReadId } },
        partOf: Info + " IGDInboxInfoNicknamesDialog.react");

    /// <summary>Starts a conversation, or finds the one that these people already have.</summary>
    /// <returns>The conversation's id.</returns>
    /// <exception cref="InstagramException" />
    public async Task<string> OpenThreadAsync(IEnumerable<string> userIds)
    {
        var text = await api.PostAsync("/api/v1/direct_v2/create_group_thread/", body: new { recipient_users = JsonSerializer.Serialize(userIds) });
        return ChatParser.ParseThreadId(text) is { Length: > 0 } id ? id : throw new InstagramException("This conversation could not be opened.");
    }

    /// <exception cref="InstagramException" />
    public async Task<IReadOnlyList<Gif>> FindGifsAsync(string words)
    {
        var text = await api.QueryAsync("IGDComposerRichContentGifsV2Query", new { search_query = words }, partOf: Tray + " IGDComposerRichContentGifsV2.react");
        return await Task.Run(() => ChatParser.ParseGifs(text));
    }

    /// <exception cref="InstagramException" />
    public Task SendGifAsync(ChatThread thread, Gif gif, string? answeredMessageId) => SendGiphyAsync(In(thread), gif.Id, isSticker: false, answeredMessageId);

    /// <summary>The user's recent stickers, their own ones, GIPHY's popular ones and Instagram's packs, or what a search finds.</summary>
    /// <exception cref="InstagramException" />
    public async Task<IReadOnlyList<StickerSection>> FindStickersAsync(string words)
    {
        var all = api.QueryAsync("IGDComposerRichContentStickersV2Query", new { search_query = words }, partOf: TrayStickers);
        if (words.Length > 0)
        {
            var found = await all;
            return await Task.Run(() => ChatParser.ParseStickers(found));
        }

        // shortcut: only the first 20 of the user's own stickers, load further ones with IGDCutoutStickersV2RefetchQuery once someone has more.
        var texts = await Task.WhenAll(
            api.QueryAsync("IGDComposerRichContentStickersV2_recentStickersQuery", new { }, partOf: TrayStickers),
            api.QueryAsync("IGDComposerRichContentStickersV2_cutoutStickersQuery", new { }, partOf: TrayStickers),
            all);
        return await Task.Run(() => texts.SelectMany(ChatParser.ParseStickers).ToArray());
    }

    /// <exception cref="InstagramException" />
    public Task SendStickerAsync(ChatThread thread, Sticker sticker, string? answeredMessageId) => sticker.Kind switch
    {
        StickerKind.Giphy => SendGiphyAsync(In(thread), sticker.Id, isSticker: true, answeredMessageId),
        StickerKind.Pack => api.SendAsync("IGDirectStoreStickerSendMutation", new
        {
            data = new { ig_thread_igid = thread.Id, offline_threading_id = InstagramApi.NewMessage, sticker_id = sticker.Id },
            send_data = new { offline_threading_id = InstagramApi.NewMessage, reply_to_message_id = answeredMessageId, thread_id = thread.Id },
        }, partOf: TrayStickers),
        _ => SendCutoutAsync(In(thread), sticker.Id, answeredMessageId),
    };

    private Task SendCutoutAsync(Recipient recipient, string id, string? answeredMessageId, Origin? origin = null) => api.SendAsync(
        "IGDirectCutoutStickerShareMutation", new { data = new { sticker_id = id }, send_data = AnswerTo(recipient, answeredMessageId, origin) }, partOf: TrayStickers);

    /// <exception cref="InstagramException" />
    public Task SendSongAsync(ChatThread thread, Song song) => SendSongAsync(In(thread), song.GroupId);

    private Task SendSongAsync(Recipient recipient, string id, Origin? origin = null) => api.SendAsync(
        "IGDirectMusicStickerShareMutation", new { data = new { audio_asset_id = id }, send_data = AnswerTo(recipient, null, origin) }, partOf: TrayMusic);

    private static object AnswerTo(Recipient recipient, string? answeredMessageId, Origin? origin) => new
    {
        forwarded_from_thread_id = origin?.ThreadId,
        is_forwarded_from_own_message = origin?.IsOwn,
        offline_threading_id = InstagramApi.NewMessage,
        recipient_users = UserOf(recipient),
        reply_to_message_id = answeredMessageId,
        thread_id = ThreadOf(recipient),
    };

    private Task SendGiphyAsync(Recipient recipient, string id, bool isSticker, string? answeredMessageId, Origin? origin = null) => api.SendAsync("IGDirectAnimatedMediaSendMutation", new
    {
        data = new { is_random = false, is_sticker = isSticker, reply_to_message_id = answeredMessageId, sticker_id = id },
        send_data = new
        {
            forwarded_from_thread_id = origin?.ThreadId,
            is_forwarded_from_own_message = origin?.IsOwn,
            offline_threading_id = InstagramApi.NewMessage,
            recipient_users = UserOf(recipient),
            reply_to_message_id = answeredMessageId,
            send_attribution = "thread_view",
            thread_id = ThreadOf(recipient),
        },
    }, partOf: Tray);

    /// <summary>Uploads a photo or video for a message. Nobody sees it before <see cref="SendFileAsync"/>.</summary>
    /// <returns>What Instagram calls the file.</returns>
    /// <exception cref="InstagramException" />
    public Task<string> UploadAsync(string file) => api.UploadAsync(InstagramPage.UploadForMessage(waveform: null), file);

    /// <summary>Uploads a recording of the user's voice.</summary>
    /// <param name="loudness">How loud it is over time, from 0 to 1.</param>
    /// <exception cref="InstagramException" />
    public Task<string> UploadVoiceAsync(string file, IReadOnlyList<double> loudness) =>
        api.UploadAsync(InstagramPage.UploadForMessage(JsonSerializer.Serialize(new { amplitudes = loudness, sampling_freq = 10 })), file);

    /// <exception cref="InstagramException" />
    public Task SendFileAsync(ChatThread thread, string fileId, string? answeredMessageId) => api.SendAsync("IGDirectMediaSendMutation", new
    {
        attachment_fbid = fileId,
        forwarded_from_thread_id = (string?)null,
        is_forwarded_from_own_message = (bool?)null,
        offline_threading_id = InstagramApi.NewMessage,
        reply_to_message_id = answeredMessageId,
        thread_id = thread.Id,
    });

    /// <summary>The notes of people the user knows, with the user's own one if there is one.</summary>
    /// <exception cref="InstagramException" />
    public async Task<IReadOnlyList<ChatNote>> ReadNotesAsync()
    {
        var text = await api.QueryAsync("IGDInboxTrayQuery", new { }, partOf: Inbox);
        return await Task.Run(() => ChatParser.ParseNotes(text));
    }

    /// <summary>Finds music for a message or a note.</summary>
    /// <exception cref="InstagramException" />
    public async Task<Batch<Song>> FindSongsAsync(string words, bool isForNote, string? next)
    {
        var product = isForNote ? "music_notes" : MessageMusic;
        var text = await api.QueryAsync("PolarisNotesMusicSearchQuery", new { @params = new { browse_session_id = _browsing, cursor = next, product, q = words } }, partOf: NoteMusic);
        var found = await Task.Run(() => ChatParser.ParseSongs(text));

        // The website shows only the first 10. Instagram has about 200, but does not say so: the cursor is how many to skip.
        var skipped = next is null ? 0 : int.Parse(next, CultureInfo.InvariantCulture);
        return found with { Next = found.Items.Count > 0 ? (skipped + 10).ToString(CultureInfo.InvariantCulture) : null };
    }

    /// <summary>One of Instagram's lists of music, page by page.</summary>
    /// <param name="list">One of the keys of <see cref="SongLists"/>.</param>
    /// <exception cref="InstagramException" />
    public async Task<Batch<Song>> ReadSongsAsync(string list, bool isForNote, string? next)
    {
        var @params = new { browse_session_id = _browsing, playlist_id = list, product = isForNote ? "IG_MUSIC_NOTES" : MessageMusic };
        var text = next is null
            ? await api.QueryAsync("PolarisNotesMusicPlaylistQuery", new { @params }, partOf: NoteMusic)
            : await api.QueryAsync("PolarisNotesMusicPlaylistPaginationQuery", new { count = 20, cursor = next, @params }, partOf: NoteMusic);
        return await Task.Run(() => ChatParser.ParseSongs(text));
    }

    /// <summary>All of a song, to choose a part of it. Null if Instagram only has the sample.</summary>
    /// <exception cref="InstagramException" />
    public async Task<Uri?> FindWholeSongAsync(Song song)
    {
        var text = await api.GetNewAsync("/api/v1/clips/music/", new { audio_cluster_id = song.GroupId, max_id = (string?)null, original_sound_audio_asset_id = song.GroupId });
        return await Task.Run(() => ChatParser.ParseWholeSong(text));
    }

    /// <summary>Keeps a song in the user's saved music, or takes it out.</summary>
    /// <exception cref="InstagramException" />
    public Task SaveSongAsync(Song song, bool isOn) => api.SendAsync(
        isOn ? "PolarisNotesMusicPickerItemBookmarkMutation" : "PolarisNotesMusicPickerItemUnbookmarkMutation",
        new { input = new { audio_cluster_id = long.Parse(song.GroupId, CultureInfo.InvariantCulture), surface_requested_from = "igd_web" } },
        partOf: NoteMusic);

    /// <summary>Shows a note to others for a day.</summary>
    /// <param name="isForCloseFriends">Otherwise everyone whom the user follows back sees it.</param>
    /// <exception cref="InstagramException" />
    public Task ShareNoteAsync(string text, bool isForCloseFriends, Song? song) => api.SendAsync("usePolarisCreateInboxTrayItemSubmitMutation", new
    {
        input = new
        {
            additional_params = new
            {
                note_create_params = new
                {
                    note_create_info = song is null ? null : new
                    {
                        music_note_create_info = new
                        {
                            alacorn_session_id = song.Search,
                            audio_asset_id = song.Id,
                            audio_cluster_id = song.GroupId,
                            browse_session_id = _browsing,
                            duration = song.PartLength,
                            start_time = song.PartStart,
                        },
                    },
                    note_style = song is null ? 0 : 1,
                    text,
                },
            },

            // The website's numbers for BESTIES and MUTUAL_FOLLOWS.
            audience = isForCloseFriends ? 1 : 0,
            inbox_tray_item_type = "note",
        },
    }, partOf: Inbox + " PolarisInboxTrayComposer.react");

    /// <exception cref="InstagramException" />
    public Task DeleteNoteAsync(ChatNote note) => api.SendAsync(
        "usePolarisDeleteInboxTrayItemSubmitMutation", new { inbox_tray_item_id = note.Id }, partOf: NoteMenu);

    /// <exception cref="InstagramException" />
    public Task ReplyToNoteAsync(ChatNote note, string text) => api.SendAsync(
        "usePolarisInboxTrayItemReplySubmitMutation", new { input = new { note_id = note.Id, other_user_igid = note.AuthorId, text } }, partOf: NoteMenu);

    /// <summary>Answers someone's repost with a message that only they get.</summary>
    /// <exception cref="InstagramException" />
    public Task ReplyToRepostAsync(FriendAction repost, string text) => api.SendAsync("IGDirectMediaNoteShareMutation", new
    {
        data = new { media_note_id = repost.Id, text = new { sensitive_string_value = text } },
        send_data = To(new Recipient(repost.Person.Id, "", "", "", null)),
    }, partOf: "PolarisMediaNoteReplyPopover.react");

    /// <summary>Whom the user can write to: the closest people, or whoever a search finds.</summary>
    /// <exception cref="InstagramException" />
    public async Task<IReadOnlyList<Recipient>> FindRecipientsAsync(string search)
    {
        var text = search.Length == 0
            ? await api.QueryAsync("PolarisShareSheetV3NullStateQuery", new { input = new { count_per_page = 20, is_private_share = false, views = new[] { "RESHARE_SHARE_SHEET" } } })
            : await api.QueryAsync("PolarisShareSheetV3SearchResultsListQuery", new { search_text = search }, partOf: "PolarisShareSheetV3ContactSearch.entrypoint");
        return await Task.Run(() => ChatParser.ParseRecipients(text));
    }

    /// <summary>Sends a post, and then a message if there is one.</summary>
    /// <param name="index">Which photo or video of the post the others see first.</param>
    /// <exception cref="InstagramException" />
    public async Task SendPostAsync(FeedPost post, int index, Recipient recipient, string message)
    {
        await (post.IsReel
            ? SendReelAsync(recipient, post.Id)
            : api.SendAsync("IGDirectMediaShareMutation", new { data = PostAt(post, index), send_data = To(recipient) }));
        if (!string.IsNullOrWhiteSpace(message))
        {
            await SendTextAsync(recipient, message);
        }
    }

    private Task SendReelAsync(Recipient recipient, string id, Origin? origin = null) => api.SendAsync("IGDirectReelShareMutation", new
    {
        clip_share_params = new
        {
            inventory_source = (string?)null,
            send_attribution = origin is null ? "igd_web_share_sheet:reel" : null,
            social_context_share_type = (string?)null,
            text = (string?)null,
            tracking_token = (string?)null,
        },
        data = To(recipient, origin),
        ig_media_igid = id,
        otid = InstagramApi.NewMessage,
    });

    // Like the phone app. The website always sends the first photo, but Instagram takes this from it too.
    private static object PostAt(FeedPost post, int index) => index > 0 && post.Media[index].Id is { Length: > 0 } slide
        ? new { media_id = post.Id, carousel_share_child_media_id = slide }
        : new { media_id = post.Id };

    /// <summary>Sends someone's story to others, and then a message if there is one.</summary>
    /// <exception cref="InstagramException" />
    public async Task SendStoryAsync(StoryReel reel, Story story, Recipient recipient, string message)
    {
        await SendStoryAsync(recipient, story.Id, reel.Id);
        if (!string.IsNullOrWhiteSpace(message))
        {
            await SendTextAsync(recipient, message);
        }
    }

    private Task SendStoryAsync(Recipient recipient, string id, string? reelId, Origin? origin = null) => api.SendAsync("IGDirectStoryShareMutation", new
    {
        data = new
        {
            is_shh_mode = false,
            mutation_token = InstagramApi.NewMessage,
            nullable_text = (string?)null,
            reel_id = reelId,
            sampled = false,
            share_client_context = InstagramApi.NewMessage,
            story_media_id = id,
            story_share_type = (string?)null,
        },
        send_data = To(recipient, origin),
    });

    /// <summary>Sends a message on to someone else: its words, or what it holds if it has none.</summary>
    /// <exception cref="InstagramException" />
    public Task ForwardAsync(ChatThread from, ChatMessage message, Recipient recipient)
    {
        var origin = new Origin(from.ReadId, message.IsOwn);
        return message switch
        {
            { Text.Length: > 0 } => SendTextAsync(recipient, message.Text, origin: origin),
            { Forward: var (kind, id) } => kind switch
            {
                ForwardKind.File => api.SendAsync("IGDMediaForwardPublisherMutation", new
                {
                    attachment_fbid = id,
                    forwarded_from_thread_id = from.ReadId,
                    forwarded_from_thread_item_id = message.Id,
                    is_forwarded_from_own_message = message.IsOwn,
                    offline_threading_id = InstagramApi.NewMessage,
                    recipient_users = UserOf(recipient),
                    thread_id = ThreadOf(recipient),
                }, partOf: Inbox),
                ForwardKind.Gif or ForwardKind.Sticker => SendGiphyAsync(recipient, id, kind == ForwardKind.Sticker, null, origin),
                ForwardKind.Cutout => SendCutoutAsync(recipient, id, null, origin),
                ForwardKind.Song => SendSongAsync(recipient, id, origin),
                ForwardKind.Reel => SendReelAsync(recipient, id, origin),
                ForwardKind.Story => SendStoryAsync(recipient, id, null, origin),
                _ => api.SendAsync("IGDirectMediaShareMutation", new { data = new { media_id = id }, send_data = To(recipient, origin) }),
            },
            _ => throw new InstagramException("This message can't be sent on."),
        };
    }

    /// <summary>Answers a story with words or with one emoji.</summary>
    /// <exception cref="InstagramException" />
    public Task SendStoryReplyAsync(StoryReel reel, Story story, string text, string emoji) => api.SendAsync("IGDirectStoryShareReplyMutation", new
    {
        data = new
        {
            is_shh_mode = false,
            media_id = story.Id,
            reaction_emoji = emoji.Length > 0 ? emoji : null,
            reel_id = reel.Id,
            sampled = false,
            share_client_context = InstagramApi.NewMessage,
            text = text.Length > 0 ? new { sensitive_string_value = text } : null,
        },
        send_data = To(new Recipient(reel.AuthorId, "", "", "", null)),
    });

    /// <exception cref="InstagramException" />
    public Task SendTextAsync(Recipient recipient, string text, string? answeredMessageId = null, Origin? origin = null, IReadOnlyList<Mention>? mentions = null) => api.SendAsync("IGDirectTextSendMutation", new
    {
        ig_thread_igid = ThreadOf(recipient),
        recipient_igids = recipient.ThreadId.Length > 0 ? null : new[] { recipient.UserId },
        offline_threading_id = InstagramApi.NewMessage,
        text = new { sensitive_string_value = text },
        reply_to_message_id = answeredMessageId,
        replied_to_item_id = (string?)null,
        mentions = mentions is null ? null : from mention in mentions where mention.ContactId.Length > 0 select new { fbid = mention.ContactId, length = mention.Length, offset = mention.Offset },
        mentioned_user_ids = mentions?.Select(mention => mention.ContactId).Where(id => id.Length > 0),
        commands = mentions?.Any(mention => mention.ContactId.Length == 0) != true ? null
            : from mention in mentions where mention.ContactId.Length == 0 select new { length = mention.Length, offset = mention.Offset, type = "EVERYONE", user_or_thread_fbid = recipient.ThreadId },
        send_attribution = (string?)null,
        forwarded_from_thread_id = origin?.ThreadId,
        is_forwarded_from_own_message = origin?.IsOwn,
    });

    private async Task<ChatBatch> ReadAroundAsync(ChatThread thread, string query, object variables)
    {
        var text = await api.QueryAsync(query, variables, partOf: Inbox);
        return await Task.Run(() => ChatParser.ParseThread(text, thread.OwnId));
    }

    private static object To(Recipient recipient, Origin? origin = null) => new
    {
        offline_threading_id = InstagramApi.NewMessage,
        recipient_users = UserOf(recipient),
        thread_id = ThreadOf(recipient),
        forwarded_from_thread_id = origin?.ThreadId,
        is_forwarded_from_own_message = origin?.IsOwn,
    };

    private static string? ThreadOf(Recipient recipient) => recipient.ThreadId.Length > 0 ? recipient.ThreadId : null;

    private static string? UserOf(Recipient recipient) => recipient.ThreadId.Length > 0 ? null : $"[\"{recipient.UserId}\"]";

    private static Recipient In(ChatThread thread) => new("", thread.Id, "", "", null);

    /// <summary>Where a message that is sent on comes from.</summary>
    /// <param name="ThreadId">As in <see cref="ChatThread.ReadId"/>.</param>
    /// <param name="IsOwn">Whether the user wrote it.</param>
    public sealed record Origin(string ThreadId, bool IsOwn);
}
