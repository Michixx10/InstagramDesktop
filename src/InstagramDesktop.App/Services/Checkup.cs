using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>
/// Finds out whether everything that the app needs is there, up to date and working. It really reads what can be read.
/// Whatever would change or send something is only looked for, and never used. Use this class on the UI thread only.
/// </summary>
/// <remarks>
/// A test compares the names in this file with those in the rest of the folder. Where the website loads a part from is
/// written here again, so whoever changes that in one place has to change it in the other.
/// </remarks>
public sealed partial class Checkup(
    InstagramApi api, WebSession session, Updater updater, FeatureLog features, HomeFeed home, InstagramLists lists,
    PostActions actions, Stories stories, Chats chats, ActivityFeed activity, Publisher publisher, OwnContent own) : ObservableObject
{
    // Stands for the page of a post that the check has found.
    private const string APost = "$post";

    // An account and a place that everyone can see, and that have some of everything.
    private const string Account = "instagram";
    private const string London = "213385402";

    // Windows renews the part that shows websites every few weeks.
    private static readonly TimeSpan OldBrowser = TimeSpan.FromDays(90);

    // Instagram does not like many questions at once.
    private static readonly TimeSpan BetweenQuestions = TimeSpan.FromMilliseconds(300);

    // The rows before those of the website.
    private const int OwnRows = 3;

    private const string OnlyByDoing = "Only doing it would show whether it works.";
    private const string NothingThere = "There is nothing to try it with, or it came back empty.";

    private FeedPost? _post;
    private ProfileFeed? _profile;
    private CommentFeed? _comments;
    private Story? _ownStory;
    private ChatThread? _thread;
    private string? _word;
    private Song? _song;

    public ObservableCollection<CheckResult> Results { get; } = [];

    [ObservableProperty]
    public partial bool IsRunning { get; private set; }

    /// <summary>What all results come down to.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = "";

    /// <summary>What the user can do about it, or empty.</summary>
    [ObservableProperty]
    public partial string Advice { get; private set; } = "";

    /// <summary>The result as a text for whoever repairs the app.</summary>
    public string Report => CheckReport.Write(Updater.Current.ToString(3), DateTimeOffset.Now, Results);

    public async Task RunAsync()
    {
        if (IsRunning)
        {
            return;
        }

        IsRunning = true;
        (Summary, Advice) = ("Checking…", "This takes about a minute. You can go on using the app.");
        (_post, _profile, _comments, _ownStory, _thread, _word, _song) = (null, null, null, null, null, null, null);
        var areas = Areas();
        Results.Clear();
        foreach (var name in (string[])["Instagram Desktop", "Microsoft WebView2", "Your login", .. areas.Select(area => area.Name)])
        {
            Results.Add(new CheckResult(name, CheckState.Waiting));
        }

        try
        {
            var interruption = await RunAsync(areas);
            Conclude(interruption);
        }
        finally
        {
            IsRunning = false;
        }
    }

    /// <returns>Why it had to stop, or empty.</returns>
    private async Task<string> RunAsync(IReadOnlyList<Area> areas)
    {
        Show(0, CheckState.Checking);
        var couldAsk = await updater.CheckAsync();
        Show(0, updater.Available is not null ? CheckState.Old : couldAsk ? CheckState.Works : CheckState.Unknown, $"Version {Updater.Current.ToString(3)}. {updater.Status}");
        var browser = session.Browser;
        Show(
            1,
            browser is null ? CheckState.Unknown : DateTime.Now - browser.Value.BuiltAt > OldBrowser ? CheckState.Old : CheckState.Works,
            browser is { } found
                ? string.Create(CultureInfo.InvariantCulture, $"Version {found.Version} from {found.BuiltAt:MMMM yyyy}. Windows shows websites with it, and Microsoft normally renews it by itself.")
                : "Its version can't be read.");
        Show(2, session.State == SessionState.SignedIn ? CheckState.Works : CheckState.Broken, session.State == SessionState.SignedIn ? "" : "You are not logged in.");
        if (session.State != SessionState.SignedIn)
        {
            return "Log in first. The rest can only be checked then.";
        }

        for (var i = 0; i < areas.Count; i++)
        {
            Show(i + OwnRows, CheckState.Checking);
            List<CheckFinding> broken = [];
            List<CheckFinding> untried = [];
            foreach (var step in areas[i].Steps)
            {
                var (works, why) = await TryAsync(step);
                if (CheckReport.IsInterruption(why) || session.IsOffline)
                {
                    Show(i + OwnRows, CheckState.Waiting);
                    return why.Contains("429", StringComparison.Ordinal)
                        ? "Instagram wants a pause, so the rest was not checked. Try again in a few minutes."
                        : "The connection was lost, so the rest was not checked. Try again when it is back.";
                }

                if (works != true)
                {
                    (works == false ? broken : untried).Add(new CheckFinding(step.What, why));
                }
            }

            Results[i + OwnRows] = CheckReport.Judge(areas[i].Name, areas[i].Steps.Length, broken, untried);
        }

        return "";
    }

    private void Conclude(string interruption)
    {
        var website = Results.Sum(result => result.Broken.Count);
        var broken = website + Results.Take(OwnRows).Count(result => result.State == CheckState.Broken);
        Summary = (broken, interruption.Length > 0) switch
        {
            (0, true) => "The check could not finish",
            (0, false) => "Everything that could be checked works",
            (1, _) => "1 thing doesn't work",
            _ => $"{broken} things don't work",
        };
        Advice = interruption.Length > 0 ? interruption
            : website == 0 ? (updater.Available is null ? "" : "There is a newer version of the app, though.")
            : updater.Available is not null ? "Update the app first. The new version may already repair it."
            : "Instagram has probably changed something, and the app has to follow. The report says what exactly, for whoever repairs it.";
        Trace.TraceInformation($"The check is done. Broken: {broken}.");
    }

    private void Show(int place, CheckState state, string note = "") => Results[place] = Results[place] with { State = state, Note = note };

    /// <returns>Whether it works, or null if that can't be told, and why it does not.</returns>
    private async Task<(bool? Works, string Why)> TryAsync(Step step)
    {
        if (step.Source.Contains(APost) && _post is null)
        {
            return (null, NothingThere);
        }

        string[] parts = [.. step.Names.Where(name => !name.StartsWith('/'))];
        try
        {
            if (parts.Length > 0 && await api.FindMissingAsync(parts, step.Source.Replace(APost, _post?.Path)) is { Count: > 0 } missing)
            {
                // While the user looks at the website itself, nothing can be loaded into it.
                return (session.IsOnScreen ? null : false, $"The website has no {string.Join(", ", missing)}.");
            }

            if (step.Read is null)
            {
                return parts.Length == step.Names.Length ? (true, "") : (null, OnlyByDoing);
            }
        }
        catch (InstagramException ex)
        {
            return (null, ex.Message);
        }

        // Something can always go wrong once.
        var (works, why) = await ReadAsync(step);
        return works == false && !CheckReport.IsInterruption(why) ? await ReadAsync(step) : (works, why);
    }

    private static async Task<(bool? Works, string Why)> ReadAsync(Step step)
    {
        await Task.Delay(BetweenQuestions);
        var refusals = InstagramApi.Refusals.Value = [];
        var why = "";
        bool? works = false;
        try
        {
            works = await step.Read!();
            why = works is null ? NothingThere : $"{string.Join(", ", step.Names)}: the answer is empty, or looks different now.";
        }
        catch (Exception ex)
        {
            // Whatever it is, the check goes on, and says so.
            why = $"{string.Join(", ", step.Names)}: {(ex is InstagramException ? ex.Message : ex.GetType().Name)}";
        }

        // Many callers go on without what was refused.
        return refusals.Count > 0 ? (false, string.Join(" ", refusals.Distinct())) : (works, works == true ? "" : why);
    }

    /// <summary>For what is never empty.</summary>
    private static async Task<bool?> Some(IPagedList list)
    {
        await list.LoadMoreAsync();
        return list.Error.Length > 0 ? throw new InstagramException(list.Error) : list.Count > 0;
    }

    /// <summary>For what the user may have none of.</summary>
    private static async Task<bool?> Maybe(IPagedList list) => await Some(list) == true ? true : null;

    private List<Area> Areas() =>
    [
        new("Asking Instagram",
            new Step("ask for anything", "", ["CometRelay", "PolarisRelayEnvironment", "PolarisInstapi", "PolarisConfig", "PolarisViewer", "cometAsyncFetch", "JSResourceForInteraction"])),
        new("Home",
            new("show posts", "", ["PolarisFeedRootPaginationCachedQuery_subscribe"], async () =>
            {
                var feed = home.Again();
                var works = await Some(feed);
                _post = feed.Items.FirstOrDefault(post => post.Comments > 0 && !post.HasCommentsOff) ?? feed.Items.FirstOrDefault();
                return works;
            }),
            new("show the row of stories", "", ["PolarisStoriesV3TrayContainerQuery"], async () =>
            {
                await home.RefreshStoriesAsync();
                return home.Stories.Count > 0;
            })),
        new("Explore and reels",
            new("show posts in Explore", "", ["/api/v1/discover/topical_explore/"], async () =>
            {
                var posts = lists.Explore();
                var works = await Some(posts);
                _post ??= posts.Items.FirstOrDefault(post => post.Comments > 0);
                return works;
            }),
            new("show posts about something", InstagramLists.KeywordPage, ["PolarisKeywordSearchExplorePageRelayQuery"], () => Some(lists.About("#sunset"))),
            new("show posts of a place", $"/explore/locations/{London}/", ["PolarisLocationPageTabContentQuery", "PolarisLocationPageTabContentQuery_connection"], () => Some(lists.At(London))),
            new("show reels", "", ["PolarisClipsTabDesktopContainerQuery", "PolarisClipsTabRootPaginationQuery"], () => Some(lists.Reels()))),
        new("Posts",
            new("open a post", "", ["PolarisPostRootQuery"], async () => _post is null ? null : await lists.PostAsync(_post.Code) is not null),
            new("show the song of a post", "", ["/api/v1/media/{media_id}/info/"], async () => _post is null ? null : await lists.ReadWholeAsync(_post) is not null),
            new("show who liked a post", "", ["PolarisPostLikedByListDialogQuery"], async () => _post is null ? null : await Maybe(lists.LikersOf(_post.Id))),
            new("like a post", "", ["usePolarisLikeMediaXIGLikeMutation", "usePolarisLikeMediaXIGUnlikeMutation"]),
            new("save a post", "", ["usePolarisSaveMediaSaveMutation", "usePolarisSaveMediaUnsaveMutation"]),
            new("repost a post", APost, ["usePolarisCreateMediaRepostMutation", "usePolarisDeleteMediaRepostByMediaIDMutation"]),
            new("comment on your repost", PostActions.OwnRepost, ["usePolarisUpdateMediaRepostMutation"]),
            new("like and answer a repost", PostActions.Answer, ["PolarisRepostLikeButtonLikeMutation", "PolarisRepostLikeButtonUnlikeMutation", "IGDirectMediaNoteShareMutation"]),
            new("say that you're not interested", "", ["usePolarisHidePostHideMutation", "usePolarisHidePostUnhideMutation"]),
            new("translate a caption or comment", "", ["PolarisPostCommentTranslationPromptQuery"]),
            new("delete your own post", OwnContent.DeleteDialog, ["PolarisAPIDeletePost.deletePost"]),
            new("change a caption", "", ["/api/v1/media/{media_id}/edit_media/"])),
        new("Comments",
            new("show comments", APost, ["PolarisPostCommentsContainerQuery", "PolarisPostCommentsPaginationQuery"], async () =>
            {
                // Nothing is written here, so it never needs to make a comment of the user.
                _comments = new CommentFeed(api, _post!, (_, _, _) => throw new InvalidOperationException());
                return _post!.Comments == 0 ? null : await Some(_comments);
            }),
            new("show answers", "", ["/api/v1/media/{media_id}/comments/{parent_comment_id}/child_comments/"], async () =>
            {
                // All answers to a comment are read together, so it takes the one with the fewest.
                if (_comments?.Comments.Where(comment => comment.Replies > 0).MinBy(comment => comment.Replies) is not { } comment)
                {
                    return null;
                }

                var before = _comments.Count;
                await _comments.ToggleRepliesAsync(comment);
                return _comments.Count > before;
            }),
            new("write a comment", "", ["usePolarisCommentCreateMutation"]),
            new("like a comment", APost, ["usePolarisCommentLikeMutation", "usePolarisCommentUnlikeMutation"]),
            new("pin a comment", APost, ["usePolarisCommentPinActionsPinMutation", "usePolarisCommentPinActionsUnpinMutation"]),
            new("delete a comment", APost, ["usePolarisPostDeleteCommentMutation"])),
        new("Search",
            new("find people", InstagramLists.SearchPanel, ["PolarisSearchBoxRefetchableQuery"], async () => (await lists.SearchAsync(Account)).Count > 0),
            new("show what you searched for", InstagramLists.SearchPanel, ["PolarisSearchNullStateQuery"], async () => (await lists.RecentSearchesAsync()).Count > 0 ? true : null),
            new("remember and forget searches", InstagramLists.SearchPanel,
                ["usePolarisRegisterInRecentSearchesMutation", "PolarisSearchNullStateSectionDismissItemMutation", "PolarisClearSearchHistoryButtonMutation"]),
            new("suggest people", "", ["PolarisSuggestedUserListQuery"], () => Maybe(lists.Suggested()))),
        new("Profiles",
            new("show a profile", "", ["PolarisProfilePageContentQuery"], async () =>
            {
                _profile = new ProfileFeed(api, lists, features, Account);
                await _profile.EnsureLoadedAsync();
                return _profile.Profile is not null;
            }),
            new("show highlights", "", ["PolarisProfileStoryHighlightsTrayContentQuery"], () => Task.FromResult<bool?>(_profile?.Profile is null ? null : _profile.Highlights.Count > 0)),
            new("show posts", InstagramLists.AnyProfile, ["PolarisProfilePostsQuery", "PolarisProfilePostsTabContentQuery_connection"], () => Some(lists.PostsOf(Account))),
            new("show reels", InstagramLists.TabOf("reels"), ["PolarisProfileReelsTabContentQuery"], () => InProfile(id => Some(lists.ReelsOf(id)))),
            new("show tagged posts", InstagramLists.TabOf("tagged"), ["PolarisProfileTaggedTabContentQuery", "PolarisProfileTaggedTabContentQuery_connection"], () => InProfile(id => Some(lists.TaggedWith(id)))),
            new("show reposts", InstagramLists.TabOf("reposts"), ["PolarisProfileRepostsTabContentQuery", "PolarisProfileRepostsTabContentRefetchQuery"], () => InProfile(id => Maybe(lists.RepostsOf(id)))),
            new("show followers", "", ["/api/v1/friendships/{user_id}/followers/"], () => InProfile(id => Some(lists.FollowersOf(id)))),
            new("follow someone", "", ["usePolarisToggleFollowUserFollowMutation", "usePolarisToggleFollowUserUnfollowMutation"]),
            new("set close friends and favorites", PostActions.Following, ["usePolarisSetBestiesMutation", "usePolarisUpdateFeedFavoritesMutation"]),
            new("mute someone", PostActions.Following, ["usePolarisMutePostsMutation", "usePolarisUnmutePostsMutation", "usePolarisMuteStoryMutation", "usePolarisUnmuteStoryMutation"]),
            new("unblock someone", PostActions.OtherOptions, ["usePolarisUnblockMutation"]),
            new("block someone", "", ["/api/v1/web/friendships/{user_id}/block/"]),
            new("restrict someone", "", ["/api/v1/web/restrict_action/restrict/"]),
            new("remove a follower", "", ["/api/v1/friendships/remove_follower/{target_user_id}/"])),
        new("Stories",
            new("show stories", "", ["/api/v1/feed/reels_media/"], async () =>
            {
                // A highlight, because nobody is told who looks at it.
                stories.Forget();
                return _profile?.Highlights.FirstOrDefault() is { } highlight ? await stories.GetAsync(highlight.ReelId) is { Stories.Count: > 0 } : null;
            }),
            new("show your old stories", "", ["/api/v1/archive/reel/day_shells/"], async () =>
            {
                var archive = stories.Archive();
                var works = await Maybe(archive);
                _ownStory = archive.Items.FirstOrDefault()?.Story;
                return works;
            }),
            new("show who saw your story", "", ["/api/v1/media/{media_id}/list_reel_media_viewer/"], async () => _ownStory is null ? null : await Maybe(stories.ViewersOf(_ownStory))),
            new("mark a story as seen", "", ["PolarisAPIReelSeenMutation"]),
            new("like a story", actions.StoryPage, ["usePolarisStoriesV4LikeMutationLikeMutation", "usePolarisStoriesV4LikeMutationUnlikeMutation"]),
            new("answer a story", "", ["IGDirectStoryShareReplyMutation"]),
            new("make and change highlights", "", ["/api/v1/highlights/create_reel/", "/api/v1/highlights/{highlight_reel_id_str}/edit_reel/"])),
        new("Chats",
            new("show your chats", Chats.Inbox, ["PolarisDirectInboxQuery", "IGDThreadListOffMsysPaginationQuery"], async () =>
            {
                _thread = (await chats.ReadInboxAsync()).Threads.FirstOrDefault();
                return _thread is null ? null : true;
            }),
            new("show messages", Chats.Inbox,
                ["IGDThreadDetailQuery", "IGDMessageListOffMsysQuery", "IGDMessageListAnchorMessageRangeBeforeOffMsysQuery", "IGDMessageListAnchorMessageRangeAfterOffMsysQuery"],
                async () =>
                {
                    var messages = _thread is null ? [] : (await chats.ReadThreadAsync(_thread.Id)).Messages;
                    _word = messages.SelectMany(message => message.Text.Split()).FirstOrDefault(word => word.Length > 2 && word.All(char.IsLetter));
                    return messages.Count > 0 ? true : null;
                }),
            new("get messages at once", Chats.Inbox, ["IGDSlideDeltaProcessor", "WmiIgdAppPlatform"]),
            new("show who is typing", Chats.Inbox, ["IGDTypingIndicatorClientSubscription", "IGDTypingIndicatorTransformer.transformIGDTypingPayload", "IGDMAPISendTypingIndicator"]),
            new("show who is active", Chats.Inbox, ["IGPresenceUnifiedSetupQuery", "IGDDesktopPresenceUnifiedClientSingleton", "PresenceCommonPresenceCommonTypes"], async () => await chats.ReadActiveAsync([]) is null ? null : true),
            new("show message requests", Chats.Inbox + " IGDMessageRequestLeftRailStandalone.react", ["IGDMessageRequestLeftRailStandaloneQuery"], async () => (await chats.ReadRequestsAsync()).Count > 0 ? true : null),
            new("accept a request", Chats.Inbox + " IGDMessageRequestComposerBannerOffMsys.react", ["useIGDirectAcceptMessageRequestMutation"]),
            new("search in all chats", "", ["/api/v1/direct_v2/search_secondary/"], async () => _word is null ? null : await Maybe(chats.FindMessages(_word))),
            new("search in one chat", "", ["/api/v1/direct_v2/in_thread_message_search/"], async () => _word is null ? null : await Maybe(chats.FindMessages(_thread!, _word, null))),
            new("mark as read and unread", Chats.ThreadMenu, ["useIGDMarkThreadAsReadMutation", "IGDThreadListActionsMarkUnreadOptionOffMsysMutation"]),
            new("keep a chat at the top", Chats.ThreadMenu, ["useIGDPinThreadMutation", "useIGDUnpinThreadMutation"]),
            new("mute a chat", Chats.Info, ["IGDInboxInfoMuteToggleOffMsysMutation"]),
            new("change the theme", Chats.Themes, ["IGDInboxInfoThemesDialogQuery", "IGDThemePreviewWithDataQuery", "useIGDUpdateChatThemeOffMsysMutation"], async () =>
                _thread is null ? null : (await chats.ReadThemesAsync(_thread)).Offers.Count > 0),
            new("delete a chat", Chats.Info + " IGDInboxInfoDeleteThreadDialogOffMsys.react", ["IGDInboxInfoDeleteThreadDialogOffMsysMutation"]),
            new("give nicknames", Chats.Info + " IGDInboxInfoNicknamesDialog.react", ["useIGDEditNicknameMutation"]),
            new("rename a group", Chats.Info + " IGDEditThreadNameDialogOffMsysRoot.react", ["IGDEditThreadNameDialogOffMsysMutation"]),
            new("add people to a group", Chats.Info + " IGDAddParticipantDialogRoot.react", ["IGDAddParticipantSubmitBarMutation"]),
            new("remove people from a group", Chats.Info + " IGDGroupMembershipActionDialogOffMsys.react", ["IGDRemoveFromGroupDialogItemOffMsysMutation"]),
            new("leave a group", Chats.Info + " IGDInboxInfoLeaveGroupDialogOffMsys.react", ["useIGDLeaveChatMutation"]),
            new("start a chat", "", ["/api/v1/direct_v2/create_group_thread/"])),
        new("Messages",
            new("send text", Chats.Inbox, ["IGDirectTextSendMutation", "IGDOfflineThreadingID.generateOfflineThreadingID", "IGDMqttWebDeviceID"]),
            new("send photos, videos and voice messages", Chats.Inbox, ["FileMercuryUploadService.uploadByMercuryUploadService", "IGDirectMediaSendMutation"]),
            new("send GIFs", Chats.Tray + " IGDComposerRichContentGifsV2.react", ["IGDComposerRichContentGifsV2Query", "IGDirectAnimatedMediaSendMutation"], async () => (await chats.FindGifsAsync("hello")).Count > 0),
            new("send stickers", Chats.TrayStickers,
                ["IGDComposerRichContentStickersV2Query", "IGDComposerRichContentStickersV2_recentStickersQuery", "IGDComposerRichContentStickersV2_cutoutStickersQuery", "IGDirectStoreStickerSendMutation", "IGDirectCutoutStickerShareMutation"],
                async () => (await chats.FindStickersAsync("")).Count > 0),
            new("send songs", Chats.TrayMusic, ["IGDirectMusicStickerShareMutation"]),
            new("choose whom to send to", "PolarisShareSheetV3ContactSearch.entrypoint", ["PolarisShareSheetV3NullStateQuery", "PolarisShareSheetV3SearchResultsListQuery"], async () => (await chats.FindRecipientsAsync(Account)).Count > 0),
            new("send posts, reels and stories", "", ["IGDirectMediaShareMutation", "IGDirectReelShareMutation", "IGDirectStoryShareMutation"]),
            new("forward photos and videos", Chats.Inbox, ["IGDMediaForwardPublisherMutation"]),
            new("react to a message", "", ["IGDirectReactionSendMutation"]),
            new("edit a message", "", ["IGDirectEditMessageMutation"]),
            new("take a message back", Chats.MessageMenu + " IGDMessageUnsendDialogOffMsys.react", ["IGDMessageUnsendDialogOffMsysMutation"]),
            new("pin a message", Chats.MessageMenu, ["useIGDPinMessageOffMsysMutation", "useIGDUnpinMessageOffMsysMutation"])),
        new("Notes and music",
            new("show notes", Chats.Inbox, ["IGDInboxTrayQuery"], async () => (await chats.ReadNotesAsync()).Count > 0 ? true : null),
            new("write a note", Chats.Inbox + " PolarisInboxTrayComposer.react", ["usePolarisCreateInboxTrayItemSubmitMutation"]),
            new("delete and answer a note", Chats.NoteMenu, ["usePolarisDeleteInboxTrayItemSubmitMutation", "usePolarisInboxTrayItemReplySubmitMutation"]),
            new("find songs", Chats.NoteMusic, ["PolarisNotesMusicSearchQuery"], async () =>
            {
                _song = (await chats.FindSongsAsync("love", isForNote: true, null)).Items.FirstOrDefault();
                return _song is not null;
            }),
            new("suggest songs", Chats.NoteMusic, ["PolarisNotesMusicPlaylistQuery", "PolarisNotesMusicPlaylistPaginationQuery"], async () => (await chats.ReadSongsAsync(Chats.SongLists[0].Key, isForNote: true, null)).Items.Count > 0),
            new("show the reels with a song", "", ["/api/v1/clips/music/"], async () => _song is null ? null : await Maybe(lists.With(_song.GroupId, _ => { }))),
            new("show saved songs", "", ["/api/v1/music/playlist/bookmarked/"], () => Maybe(lists.SavedSongs())),
            new("save a song in a chat or note", Chats.NoteMusic, ["PolarisNotesMusicPickerItemBookmarkMutation", "PolarisNotesMusicPickerItemUnbookmarkMutation"]),
            new("save the song of a post", "", ["/api/v1/music/bookmark_music/"])),
        new("Notifications",
            new("count new notifications", "", ["usePolarisNotificationsNavItemQuery"], async () =>
            {
                await api.CountNotificationsAsync();
                return true;
            }),
            new("show notifications", "", ["PolarisActivityFeedStoriesViewQuery"], async () =>
            {
                await activity.Items.RefreshAsync();
                return activity.Items.Error.Length > 0 ? false : activity.Items.Count > 0 ? true : null;
            }),
            new("answer follow requests", "/notifications/", ["PolarisFollowRequestButtonsApproveMutation", "PolarisFollowRequestButtonsIgnoreMutation"]),
            new("mark notifications as seen", "", ["/api/v1/news/inbox_seen/"])),
        new("Posting",
            new("find a place", Publisher.Creation, ["PolarisAPILocationSearchQuery"], async () => (await publisher.FindPlacesAsync("London")).Count > 0),
            new("share photos", Publisher.Creation,
                ["PolarisUploadHelpers.createUploadId", "PolarisAPIRuploadPhoto.uploadPhoto", "PolarisAPIRuploadPhoto.ruploadPhoto", "PolarisCreationAPI.configure", "PolarisCreationAPI.configureSidecar"]),
            new("share videos", Publisher.Creation, ["PolarisAPIRuploadVideo.ruploadVideo"]),
            new("share a story", Publisher.Creation, ["PolarisAPICreationFinalizeStory.creationFinalizeStory"])),
        new("Saved posts and collections",
            new("show saved posts", "", ["/api/v1/feed/saved/posts/"], () => Maybe(lists.Saved())),
            new("show collections", InstagramLists.CollectionPicker, ["PolarisSavedCollectionPickerQuery", "PolarisSavedCollectionPickerPaginationQuery"], () => Maybe(lists.Collections())),
            new("open a collection", "", ["/api/v1/feed/collection/{collection_id}/posts/"], async () =>
            {
                var collections = actions.Collections();
                await collections.EnsureLoadedAsync();
                return collections.Items.FirstOrDefault() is { } collection ? await Maybe(lists.InCollection(collection)) : null;
            }),
            new("make a collection", "PolarisCreateCollectionWithPostModal.react", ["PolarisAPICreateCollectionMutation"]),
            new("change a collection", InstagramLists.CollectionPicker, ["PolarisAPIEditCollectionMutation", "PolarisAPIEditCollectionAddMediaMutation", "PolarisAPIEditCollectionRemoveMediaMutation"])),
        new("Your account",
            new("change your profile", OwnContent.EditPage, ["/api/v1/accounts/edit/web_form_data/", "PolarisAPISaveProfile.saveProfile"], async () =>
            {
                await own.IsSuggestedToOthersAsync();
                return true;
            }),
            new("change your profile picture", OwnContent.EditPage, ["PolarisAPIFbUploaderPhoto.fbUploaderPhoto", "PolarisUserActionSetProfilePicMutation", "PolarisUserActionRemoveProfilePicMutation"]),
            new("make your account private", "/accounts/account_privacy/", ["usePolarisSetPrivateAccountMutation"]),
            new("choose whether others see when you're active", OwnContent.StatusPage, ["PolarisSettingsActivityStatusRootQuery", "PolarisActivityStatusSectionPresenceDisabledMutation"], async () =>
            {
                await own.ShowsActivityAsync();
                return true;
            }),
            new("show what you liked", InstagramApi.Screens, ["IGWebBloksAppLoader", "igWebVersioningId"], () => Maybe(lists.Liked())),
            new("show the comments you wrote", InstagramApi.Screens, ["IGWebBloksAppLoader"], () => Maybe(lists.Written())),
            new("show whom you blocked", InstagramApi.Screens, ["IGWebBloksAppLoader"], () => Maybe(lists.Blocked()))),
    ];

    private async Task<bool?> InProfile(Func<string, Task<bool?>> read) => _profile?.Profile is { } profile ? await read(profile.Id) : null;

    private sealed record Area(string Name, params Step[] Steps);

    /// <param name="What">In the user's words, such as <c>pin a comment</c>.</param>
    /// <param name="Source">What makes the website load the parts, or empty. See <see cref="InstagramPage.LoadPart"/>.</param>
    /// <param name="Names">What the app needs for it. An address starts with a slash, and can only be tried by asking it. The others are parts of the website's code.</param>
    /// <param name="Read">Asks Instagram without changing anything, if that is possible. Says whether something came back, or null if there may be nothing.</param>
    private sealed record Step(string What, string Source, string[] Names, Func<Task<bool?>>? Read = null);
}
