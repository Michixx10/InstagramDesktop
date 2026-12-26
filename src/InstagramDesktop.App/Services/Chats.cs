using System.Globalization;
using System.Text.Json;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>Reads and sends messages and notes. Use this class on the UI thread only.</summary>
public sealed class Chats(InstagramApi api)
{
    // What makes the website load the parts it only needs inside its inbox.
    private const string Inbox = "PolarisDirectInboxRoot.entrypoint PolarisDirectInbox.react";
    private const string Info = Inbox + " IGDInboxInfoWrapper.react";
    private const string MessageMenu = Inbox + " IGDUserMessageRowMoreActionsMenuOffMsys.react";

    private const string NoteMenu = Inbox + " IGDInboxTray.react PolarisInboxTrayItemPopover.react";
    private const string NoteMusic = Inbox + " PolarisInboxTrayComposer.react PolarisInboxTrayComposerMusicPopover.react";

    private readonly string _browsing = Guid.NewGuid().ToString();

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
        var text = await api.QueryAsync("IGDThreadDetailQuery", new { min_uq_seq_id = (string?)null, thread_fbid = threadId });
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
        var text = await api.QueryAsync("IGDComposerRichContentGifsV2Query", new { search_query = words }, partOf: Inbox + " IGDComposerRichContentTray.react IGDComposerRichContentGifsV2.react");
        return await Task.Run(() => ChatParser.ParseGifs(text));
    }

    /// <exception cref="InstagramException" />
    public Task SendGifAsync(ChatThread thread, Gif gif) => api.SendAsync("IGDirectAnimatedMediaSendMutation", new
    {
        data = new { is_random = false, is_sticker = false, reply_to_message_id = (string?)null, sticker_id = gif.Id },
        send_data = new
        {
            forwarded_from_thread_id = (string?)null,
            is_forwarded_from_own_message = (bool?)null,
            offline_threading_id = InstagramApi.NewMessage,
            recipient_users = (string?)null,
            reply_to_message_id = (string?)null,
            send_attribution = (string?)null,
            thread_id = thread.Id,
        },
    });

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
    public Task SendFileAsync(ChatThread thread, string fileId, string? answeredMessageId = null) => api.SendAsync("IGDirectMediaSendMutation", new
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
        var text = await api.QueryAsync("IGDInboxTrayQuery", new { });
        return await Task.Run(() => ChatParser.ParseNotes(text));
    }

    /// <summary>Finds music for a note, or what is popular now for an empty search.</summary>
    /// <exception cref="InstagramException" />
    public async Task<IReadOnlyList<Song>> FindSongsAsync(string words)
    {
        var text = words.Length > 0
            ? await api.QueryAsync("PolarisNotesMusicSearchQuery", new { @params = new { browse_session_id = _browsing, product = "music_notes", q = words } }, partOf: NoteMusic)
            : await api.QueryAsync("PolarisNotesMusicPlaylistQuery", new { @params = new { browse_session_id = _browsing, playlist_id = "top_trends", product = "IG_MUSIC_NOTES" } }, partOf: NoteMusic);
        return await Task.Run(() => ChatParser.ParseSongs(text));
    }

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
                            duration = 30000,
                            start_time = song.Start,
                        },
                    },
                    note_style = song is null ? 0 : 1,
                    text,
                },
            },
            audience = isForCloseFriends ? "close_friends" : "mutual_followers",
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
    /// <exception cref="InstagramException" />
    public async Task SendPostAsync(FeedPost post, Recipient recipient, string message)
    {
        await (post.IsReel
            ? api.SendAsync("IGDirectReelShareMutation", new
            {
                clip_share_params = new
                {
                    inventory_source = (string?)null,
                    send_attribution = "igd_web_share_sheet:reel",
                    social_context_share_type = (string?)null,
                    text = (string?)null,
                    tracking_token = (string?)null,
                },
                data = To(recipient),
                ig_media_igid = post.Id,
                otid = InstagramApi.NewMessage,
            })
            : api.SendAsync("IGDirectMediaShareMutation", new { data = new { media_id = post.Id }, send_data = To(recipient) }));
        if (!string.IsNullOrWhiteSpace(message))
        {
            await SendTextAsync(recipient, message);
        }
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
    public Task SendTextAsync(Recipient recipient, string text, string? answeredMessageId = null) => api.SendAsync("IGDirectTextSendMutation", new
    {
        ig_thread_igid = recipient.ThreadId.Length > 0 ? recipient.ThreadId : null,
        recipient_igids = recipient.ThreadId.Length > 0 ? null : new[] { recipient.UserId },
        offline_threading_id = InstagramApi.NewMessage,
        text = new { sensitive_string_value = text },
        reply_to_message_id = answeredMessageId,
        replied_to_item_id = (string?)null,
        mentions = (string?)null,
        mentioned_user_ids = (string?)null,
        commands = (string?)null,
        send_attribution = (string?)null,
        forwarded_from_thread_id = (string?)null,
        is_forwarded_from_own_message = (bool?)null,
    });

    private async Task<ChatBatch> ReadAroundAsync(ChatThread thread, string query, object variables)
    {
        var text = await api.QueryAsync(query, variables, partOf: Inbox);
        return await Task.Run(() => ChatParser.ParseThread(text, thread.OwnId));
    }

    private static object To(Recipient recipient) => new
    {
        offline_threading_id = InstagramApi.NewMessage,
        recipient_users = recipient.ThreadId.Length > 0 ? null : $"[\"{recipient.UserId}\"]",
        thread_id = recipient.ThreadId.Length > 0 ? recipient.ThreadId : null,
        forwarded_from_thread_id = (string?)null,
        is_forwarded_from_own_message = (bool?)null,
    };
}
