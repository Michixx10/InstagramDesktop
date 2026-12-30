using System.Diagnostics;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Interfaces;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure.Media;

namespace InstagramDesktop.App.Services;

/// <summary>
/// What the user does with posts, comments and people: like, save, repost, follow. Everything shows at once and is sent in the background,
/// one request per change the user makes. Use this class on the UI thread only.
/// </summary>
public sealed partial class PostActions : ObservableObject, IInstagramAdapter
{
    // What makes the website load the parts that it only needs in its own dialogs.
    internal const string Following = "/instagram/ PolarisFollowingActionsModal.next.react";
    internal const string Answer = "PolarisMediaNoteReplyPopover.react";
    internal const string OwnRepost = "PolarisMediaNoteSelfRepostDialog.react";
    internal const string OtherOptions = "PolarisProfileOtherOptionsDialog.react";

    /// <summary>Instagram does not take more with a repost.</summary>
    public const int MostRepostLetters = 80;

    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);

    private readonly InstagramApi _api;
    private readonly HomeFeed _home;
    private readonly InstagramLists _lists;

    // What the user pressed. It counts for copies that were read before.
    private readonly Dictionary<string, (bool IsOn, DateTimeOffset At)> _own = [];
    private readonly HashSet<string> _sending = [];
    private readonly HashSet<string> _requested = [];
    private readonly Dictionary<string, FriendAction> _reposts = [];
    private readonly Dictionary<string, CommentFeed> _comments = [];
    private PagedList<PostCollection>? _collections;

    // By the number of the caption or comment. Only those in the set stand in place of the original right now.
    private readonly Dictionary<string, string> _translations = [];
    private readonly HashSet<string> _translated = [];

    public PostActions(WebSession session, InstagramApi api, HomeFeed home, InstagramLists lists, VideoLoader videos)
    {
        _api = api;
        _home = home;
        _lists = lists;
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WebSession.State))
            {
                IsReady = session.State == SessionState.SignedIn;
                if (session.State == SessionState.SignedOut)
                {
                    _own.Clear();
                    _requested.Clear();
                    _reposts.Clear();
                    _comments.Clear();
                    _collections = null;
                    _translations.Clear();
                    _translated.Clear();
                    videos.Clear();
                }
            }
        };
    }

    /// <summary>Something the user pressed changed. Has the id of the post, comment or person.</summary>
    public event Action<string>? Changed;

    /// <summary>Something finished or failed in the background. Has a message for the user.</summary>
    public event Action<string, Action?>? Reported;

    [ObservableProperty]
    public partial bool IsReady { get; private set; }

    public string OwnUsername => _home.OwnUsername;

    public Uri? OwnPicture => _home.OwnPicture;

    /// <param name="undo">Takes back what the message tells, or null if that is not possible.</param>
    public void Report(string message, Action? undo = null) => Reported?.Invoke(message, undo);

    // The website only knows how to like a story once it has been to one. The user's own is the one that nobody else notices.
    internal string StoryPage => OwnUsername.Length > 0 ? $"/stories/{OwnUsername}/ PolarisStoriesV3Root.entrypoint" : "PolarisStoriesV3Root.entrypoint";

    public bool IsLiked(FeedPost post) => IsOn("like", post.Id, post.IsLiked, post.ReadAt);

    /// <summary>The number with the user's own like, or null if the author hides it.</summary>
    public long? Likes(FeedPost post) => post.Likes + (IsLiked(post) ? 1 : 0) - (post.IsLiked ? 1 : 0);

    public void ToggleLike(FeedPost post) => Set("like", post.Id, !IsLiked(post), isOn => isOn
        ? _api.SendAsync("usePolarisLikeMediaXIGLikeMutation", new { include_hidden_likes_string_variant = false, input = new { container_module = "feed_timeline", media_id = post.Id } })
        : _api.SendAsync("usePolarisLikeMediaXIGUnlikeMutation", new { include_hidden_likes_string_variant = false, input = new { media_id = post.Id } }),
        "Your like could not be saved.", "Your like could not be removed.");

    /// <summary>The translation if the user wants to see it, otherwise null.</summary>
    public string? TranslationOf(string id) => _translated.Contains(id) ? _translations.GetValueOrDefault(id) : null;

    /// <summary>Swaps a caption or comment with its translation by Instagram, or back.</summary>
    public async Task ToggleTranslationAsync(string id, bool isCaption)
    {
        if (_translated.Remove(id))
        {
            return;
        }

        if (!_translations.ContainsKey(id))
        {
            try
            {
                _translations[id] = CommentParser.ParseTranslation(
                    await _api.QueryAsync("PolarisPostCommentTranslationPromptQuery", new { comment_id = id, is_caption = isCaption }));
            }
            catch (Exception ex) when (ex is InstagramException or JsonException)
            {
                Report("Instagram could not translate this.");
                return;
            }
        }

        _translated.Add(id);
    }

    public bool IsSaved(FeedPost post) => IsOn("save", post.Id, post.IsSaved, post.ReadAt);

    public void ToggleSave(FeedPost post) => Set("save", post.Id, !IsSaved(post), isOn => isOn
        ? _api.SendAsync("usePolarisSaveMediaSaveMutation", new { input = new { container_module = "feed_timeline", media_id = post.Id } })
        : _api.SendAsync("usePolarisSaveMediaUnsaveMutation", new { input = new { media_id = post.Id } }),
        "This post could not be saved.", "This post is still saved. Try again.");

    /// <summary>Shows a post as saved without asking Instagram, because what the user did has saved it there already.</summary>
    internal void MarkSaved(FeedPost post)
    {
        _own[$"save {post.Id}"] = (true, DateTimeOffset.Now);
        Changed?.Invoke(post.Id);
    }

    /// <summary>Returns the user's collections as they were a few minutes ago, or ones that still have to load.</summary>
    public PagedList<PostCollection> Collections()
    {
        if (_collections is not { Error.Length: 0 } known || DateTimeOffset.Now - known.ReadAt > Fresh)
        {
            _collections = _lists.Collections();
        }

        return _collections;
    }

    /// <summary>The user changed a collection, so <see cref="Collections"/> has to ask again.</summary>
    internal void ForgetCollections() => _collections = null;

    /// <summary>Whether a song or someone's own sound is in the user's saved music.</summary>
    public bool IsSaved(Song song) => IsOn("song", song.GroupId, song.IsSaved, song.ReadAt);

    public void ToggleSave(Song song) => Set("song", song.GroupId, !IsSaved(song), async isOn =>
    {
        const string Place = "audio_page";
        var data = new
        {
            audio_asset_id = song.Id,
            surface_requested_from = Place,
            audio_cluster_id = song.IsOriginal ? null : song.GroupId,
            original_audio_id = song.IsOriginal ? song.GroupId : null,
        };
        var answer = await _api.RunAsync(
            "cometAsyncFetch", "call", [null, $"/api/v1/music/{(isOn ? "bookmark" : "unbookmark")}_music/?surface_requested_from={Place}", new { data, method = "POST" }]);
        if (answer.Contains("\"success\":false", StringComparison.Ordinal))
        {
            throw new InstagramException("Instagram did not accept it.");
        }
    },
        "This song could not be saved.", "This song is still saved. Try again.");

    // shortcut: a repost from before this session shows only after the app has asked who did something with the post, because Instagram's lists do not say it.
    public bool IsReposted(FeedPost post) => IsOn("repost", post.Id, _reposts.ContainsKey(post.Id), DateTimeOffset.MinValue);

    /// <summary>The user's own repost and what it says, or null until Instagram has said what it calls it.</summary>
    public FriendAction? RepostOf(FeedPost post) => IsReposted(post) ? _reposts.GetValueOrDefault(post.Id) : null;

    public void ToggleRepost(FeedPost post) => Set("repost", post.Id, !IsReposted(post), async isOn =>
    {
        if (!isOn)
        {
            await _api.SendAsync("usePolarisDeleteMediaRepostByMediaIDMutation", new { input = new { media_id = post.Id } }, partOf: post.Path);
            _reposts.Remove(post.Id);
            return;
        }

        var answer = await _api.SendAsync("usePolarisCreateMediaRepostMutation", new { input = new { audience = 7, media_id = post.Id, note_style = 13, text = "" } });
        if (OwnParser.ParseRepostId(answer) is { Length: > 0 } id)
        {
            _reposts[post.Id] = new FriendAction(new Person("", OwnUsername, "", _home.OwnPicture, IsVerified: false), FriendActionKind.Reposted) { Id = id };
            Changed?.Invoke(post.Id);
        }
    },
        "This post could not be reposted.", "This repost could not be removed.");

    /// <summary>Keeps a repost as Instagram gave it. What the user did with it in this session counts more, but others can have reacted since.</summary>
    public void Remember(FeedPost post, FriendAction repost)
    {
        if (_own.ContainsKey($"repost {post.Id}"))
        {
            if (RepostOf(post) is not { } known || known.Id != repost.Id)
            {
                return;
            }

            repost = known with { Reactions = repost.Reactions };
        }

        _reposts[post.Id] = repost;
        Changed?.Invoke(post.Id);
    }

    /// <summary>Changes what the user's own repost says. An empty text takes the words away.</summary>
    public async Task<bool> SayWithRepostAsync(FeedPost post, string words)
    {
        if (RepostOf(post) is not { } repost || !await TryAsync(
            () => _api.SendAsync("usePolarisUpdateMediaRepostMutation", new { input = new { media_note_id = repost.Id, text = words } }, partOf: OwnRepost),
            words.Length > 0 ? "Your comment is on your repost." : "Your repost has no comment now."))
        {
            return false;
        }

        // It may have been removed in the meantime.
        if (RepostOf(post) == repost)
        {
            _own[$"repost {post.Id}"] = (true, DateTimeOffset.Now);
            _reposts[post.Id] = repost with { Words = words };
            Changed?.Invoke(post.Id);
        }

        return true;
    }

    /// <summary>Whether the user likes someone else's repost.</summary>
    public bool IsLiked(FriendAction repost) => IsOn("repost like", repost.Id, repost.IsLiked, DateTimeOffset.MinValue);

    public void ToggleLike(FriendAction repost) => ToggleLikeOfNote(repost.Id, IsLiked(repost));

    /// <summary>Whether the user likes someone's note. The website does not say it, so the app only knows what was pressed here since it started.</summary>
    public bool IsLiked(ChatNote note) => IsOn("repost like", note.Id, false, DateTimeOffset.MinValue);

    /// <summary>The website has no button for this. To Instagram a repost with words is a note too, and one like serves both.</summary>
    public void ToggleLike(ChatNote note) => ToggleLikeOfNote(note.Id, IsLiked(note));

    private void ToggleLikeOfNote(string id, bool isLiked) => Set("repost like", id, !isLiked, async isOn =>
    {
        var answer = isOn
            ? await _api.SendAsync("PolarisRepostLikeButtonLikeMutation", new { input = new { emoji = "❤️", note_id = id } }, partOf: Answer)
            : await _api.SendAsync("PolarisRepostLikeButtonUnlikeMutation", new { input = new { note_id = id } }, partOf: Answer);
        if (answer.Contains("\"success\":false", StringComparison.Ordinal))
        {
            throw new InstagramException("Instagram did not accept it.");
        }
    },
        "Your like could not be sent.", "Your like could not be removed.");

    /// <summary>Whether the user has said that they are not interested in a post or reel.</summary>
    public bool IsHidden(FeedPost post) => IsOn("hidden", post.Id, false, DateTimeOffset.MinValue);

    /// <summary>Tells Instagram to show fewer posts like this one, or takes that back.</summary>
    public async Task SetHiddenAsync(FeedPost post, bool isOn)
    {
        if (await TryAsync(
            () => _api.SendAsync(
                isOn ? "usePolarisHidePostHideMutation" : "usePolarisHidePostUnhideMutation",
                new { inputData = new { container_module = "feed_timeline", m_pk = post.Id, sfplt_source = "sfplt_in_menu" } }),
            isOn ? "Instagram will show you fewer posts like this." : "Undone. Posts like this can show up again.",
            isOn ? () => _ = SetHiddenAsync(post, false) : null))
        {
            _own[$"hidden {post.Id}"] = (isOn, DateTimeOffset.Now);
        }
    }

    public bool IsLiked(Comment comment) => IsOn("comment", comment.Id, comment.IsLiked, comment.ReadAt);

    public long Likes(Comment comment) => comment.Likes + (IsLiked(comment) ? 1 : 0) - (comment.IsLiked ? 1 : 0);

    public void ToggleLike(Comment comment, FeedPost post) => Set("comment", comment.Id, !IsLiked(comment), isOn =>
        _api.SendAsync(isOn ? "usePolarisCommentLikeMutation" : "usePolarisCommentUnlikeMutation", new { input = new { comment_id = comment.Id } }, partOf: post.Path),
        "Your like could not be saved.", "Your like could not be removed.");

    public bool IsLiked(Story story) => IsOn("story", story.Id, story.IsLiked, DateTimeOffset.MinValue);

    public void ToggleLike(Story story) => Set("story", story.Id, !IsLiked(story), async isOn =>
    {
        var answer = await _api.SendAsync(
            isOn ? "usePolarisStoriesV4LikeMutationLikeMutation" : "usePolarisStoriesV4LikeMutationUnlikeMutation",
            new { input = new { media_id = story.Id } },
            partOf: StoryPage);
        if (!answer.Contains("\"status\":true", StringComparison.Ordinal))
        {
            throw new InstagramException("Instagram did not accept it.");
        }
    },
        "Your like could not be sent.", "Your like could not be removed.");

    /// <summary>Whether the user follows someone. <paramref name="wasFollowing"/> is what Instagram said last.</summary>
    public bool IsFollowing(string personId, bool wasFollowing, DateTimeOffset readAt = default) => IsOn("follow", personId, wasFollowing, readAt);

    /// <summary>Whether a private account still has to answer.</summary>
    public bool HasRequested(string personId) => _requested.Contains(personId);

    public void SetFollowing(string personId, bool isWanted) => Set("follow", personId, isWanted, async isOn =>
    {
        _requested.Remove(personId);
        if (!isOn)
        {
            await _api.SendAsync("usePolarisToggleFollowUserUnfollowMutation", new { container_module = "profile", target_user_id = personId });
            return;
        }

        var answer = await _api.SendAsync(
            "usePolarisToggleFollowUserFollowMutation", new { container_module = "profile", include_follow_friction_check = false, target_user_id = personId });
        if (answer.Contains("\"outgoing_request\":true", StringComparison.Ordinal))
        {
            _requested.Add(personId);
            Changed?.Invoke(personId);
        }
    },
        "This account could not be followed.", "This account could not be unfollowed.");

    /// <summary>Changes how the user stands to someone. They are not told.</summary>
    public Task<bool> SetAsync(UserProfile profile, Relation relation, bool isOn)
    {
        var (id, name) = (profile.Id, profile.Username);
        var (add, remove) = isOn ? (new[] { id }, Array.Empty<string>()) : ([], [id]);
        return relation switch
        {
            Relation.Restricted => TryAsync(
                () => _api.PostAsync($"/api/v1/web/restrict_action/{(isOn ? "restrict" : "unrestrict")}/", body: new { target_user_id = id }),
                isOn ? $"{name} is restricted." : $"{name} is no longer restricted."),
            Relation.Blocked => TryAsync(
                () => isOn
                    ? _api.PostAsync("/api/v1/web/friendships/{user_id}/block/", path: new { user_id = id })
                    : _api.SendAsync("usePolarisUnblockMutation", new { target_user_id = id }, partOf: OtherOptions),
                isOn ? $"{name} is blocked." : $"{name} is no longer blocked."),
            Relation.CloseFriend => TryAsync(
                () => _api.SendAsync("usePolarisSetBestiesMutation", new { add, remove, source = "profile" }, partOf: Following),
                isOn ? $"{name} is a close friend now." : $"{name} is no longer a close friend."),
            Relation.Favorite => TryAsync(
                async () =>
                {
                    await _api.SendAsync("usePolarisUpdateFeedFavoritesMutation", new { input = new { add, remove, source = "profile" } }, partOf: Following);
                    _home.Posts(HomeFeed.Favorites).Clear();
                },
                isOn ? $"{name}'s posts come first now." : $"{name} is no longer a favorite."),
            Relation.MutedPosts => TryAsync(
                () => _api.SendAsync(isOn ? "usePolarisMutePostsMutation" : "usePolarisUnmutePostsMutation", new { target_posts_author_id = id }, partOf: Following),
                isOn ? $"You won't see {name}'s posts in your feed." : $"{name}'s posts are back in your feed."),
            _ => TryAsync(
                () => _api.SendAsync(isOn ? "usePolarisMuteStoryMutation" : "usePolarisUnmuteStoryMutation", new { target_reel_author_id = id }, partOf: Following),
                isOn ? $"You won't see {name}'s stories." : $"{name}'s stories are back."),
        };
    }

    /// <summary>Returns the comments as they were a few minutes ago, or ones that still have to load.</summary>
    public CommentFeed CommentsOf(FeedPost post)
    {
        if (!_comments.TryGetValue(post.Id, out var feed) || (feed.ReadAt is { } readAt && DateTimeOffset.Now - readAt > Fresh))
        {
            _comments[post.Id] = feed = new CommentFeed(_api, post, AsOwn);
        }

        return feed;
    }

    public Task<IReadOnlyList<FeatureCapability>> GetCapabilitiesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FeatureCapability>>(IsReady ? [new FeatureCapability("interactions", CapabilityStatus.Native)] : []);

    /// <summary>Does something and says how it went.</summary>
    internal async Task<bool> TryAsync(Func<Task> action, string done, Action? undo = null)
    {
        try
        {
            await action();
            Report(done, undo);
            return true;
        }
        catch (InstagramException)
        {
            Report("Instagram did not accept this. Try again in a moment.");
            return false;
        }
    }

    private Comment AsOwn(string id, string text, string parentId) => new(
        id, _home.OwnUsername, _home.OwnPicture, IsVerified: false, text, DateTimeOffset.Now, Likes: 0, Replies: 0) { ParentId = parentId };

    private bool IsOn(string kind, string id, bool was, DateTimeOffset readAt) =>
        _own.TryGetValue($"{kind} {id}", out var own) && own.At > readAt ? own.IsOn : was;

    /// <summary>Shows a change at once and sends it. If the user changes their mind meanwhile, only the last wish is sent.</summary>
    // shortcut: a change that is not sent yet is lost if the app closes, keep a queue on disk if that happens in practice.
    private async void Set(string kind, string id, bool isOn, Func<bool, Task> send, string failedOn, string failedOff)
    {
        var key = $"{kind} {id}";
        _own[key] = (isOn, DateTimeOffset.Now);
        Changed?.Invoke(id);
        if (!_sending.Add(key))
        {
            return;
        }

        var saved = !isOn;
        try
        {
            while (_own.TryGetValue(key, out var wanted) && wanted.IsOn != saved)
            {
                await send(wanted.IsOn);
                saved = wanted.IsOn;
            }
        }
        catch (InstagramException)
        {
            Trace.TraceWarning($"A change could not be saved: {kind}");
            _own[key] = (saved, DateTimeOffset.Now);
            Changed?.Invoke(id);
            Report(saved ? failedOff : failedOn);
        }
        finally
        {
            _sending.Remove(key);
        }
    }
}

/// <summary>How the user can stand to someone, besides following them.</summary>
public enum Relation
{
    Restricted,
    Blocked,
    CloseFriend,
    Favorite,
    MutedPosts,
    MutedStories,
}
