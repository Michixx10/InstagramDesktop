using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>Lists of posts and people that Instagram offers. Each call makes a new list, which loads when it is shown.</summary>
public sealed class InstagramLists(InstagramApi api, FeatureLog features)
{
    // Any large account. Its page only serves to make the website load the code for profile tabs.
    internal const string AnyProfile = "/instagram/";

    // The profile itself brings the code for its other tabs only after 10 seconds or more, and what continues them not at all.
    internal static string TabOf(string name) => $"{AnyProfile}{name}/";

    // The website loads its search a moment after the page, so a quick user can be there first.
    internal const string SearchPanel = "PolarisSearchSubpanel.react";

    internal const string CollectionPicker = "PolarisSavedCollectionPicker.react";
    internal const string KeywordPage = "/explore/search/keyword/?q=instagram";

    // Most profiles are opened from a post or list that has said the number already.
    private readonly Dictionary<string, string> _ids = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConditionalWeakTable<FeedPost, Task<IReadOnlyList<FriendAction>>> _friendActions = [];
    private readonly ConditionalWeakTable<FeedPost, Task<FeedPost?>> _whole = [];

    public void Remember(string username, string id)
    {
        if (id.Length > 0)
        {
            _ids[username] = id;
        }
    }

    /// <summary>The number of an account the app only knows by name, or empty if Instagram does not show it.</summary>
    /// <exception cref="InstagramException" />
    public async Task<string> FindIdAsync(string username)
    {
        if (!_ids.ContainsKey(username))
        {
            await SearchAsync(username);
        }

        if (!_ids.ContainsKey(username))
        {
            // The search leaves some accounts out, but their posts say who made them.
            var posts = PostsOf(username);
            await posts.LoadMoreAsync();
        }

        return _ids.GetValueOrDefault(username, "");
    }

    /// <exception cref="InstagramException" />
    public async Task<IReadOnlyList<SearchHit>> SearchAsync(string words)
    {
        var text = await api.QueryAsync("PolarisSearchBoxRefetchableQuery", new
        {
            data = new { context = "blended", include_reel = "true", query = words, rank_token = "", search_session_id = "", search_surface = "web_top_search" },
            hasQuery = true,
        }, partOf: SearchPanel);
        features.Worked("search");
        return await ReadHitsAsync(text);
    }

    /// <summary>What the user searched for lately.</summary>
    /// <exception cref="InstagramException" />
    public async Task<IReadOnlyList<SearchHit>> RecentSearchesAsync() => await ReadHitsAsync(await api.QueryAsync("PolarisSearchNullStateQuery", new { }, partOf: SearchPanel));

    public PagedList<FeedPost> PostsOf(string username) => Posts("profiles", next =>
    {
        var data = new { count = 12, include_reel_media_seen_timestamp = true, include_relationship_info = true, latest_besties_reel_media = true, latest_reel_media = true };
        return api.QueryAsync(
            next is null ? "PolarisProfilePostsQuery" : "PolarisProfilePostsTabContentQuery_connection",
            new { data, username, first = 12, after = next, before = (string?)null, last = (int?)null },
            partOf: AnyProfile);
    });

    public PagedList<FeedPost> Explore() => Posts("explore", next => api.GetAsync(
        "/api/v1/discover/topical_explore/",
        query: new { is_nonpersonalized_explore = false, is_prefetch = false, module = "explore_popular", max_id = next }));

    public PagedList<FeedPost> Reels(string? startId = null) => Posts("reels", next =>
    {
        object data = startId is null
            ? new { container_module = "clips_tab_desktop_page" }
            : new { container_module = "clips_tab_desktop_page", chaining_media_id = startId, should_refetch_chaining_media = true };
        return next is null
            ? api.QueryAsync("PolarisClipsTabDesktopContainerQuery", new { data, first = (int?)null, useChannelsPagination = false })
            : api.QueryAsync("PolarisClipsTabRootPaginationQuery", new { data, after = next, before = (string?)null, first = 6, last = (int?)null });
    });

    /// <summary>Posts with a hashtag such as <c>#sunset</c>, or about some words.</summary>
    public PagedList<FeedPost> About(string words) => Posts("search", next => api.QueryAsync(
        "PolarisKeywordSearchExplorePageRelayQuery", new { query = words, after = next, first = 24, search_session_id = "", serp_session_id = "" }, partOf: KeywordPage));

    public PagedList<FeedPost> At(string locationId) => Posts("explore", next => next is null
        ? api.QueryAsync("PolarisLocationPageTabContentQuery", new { location_id = locationId, tab = "ranked", after = next, first = 24, page_size_override = 24 }, partOf: $"/explore/locations/{locationId}/")
        : api.QueryAsync("PolarisLocationPageTabContentQuery_connection", new { location_id = locationId, tab = "ranked", after = next, first = 24, page_size_override = 24 }, partOf: $"/explore/locations/{locationId}/"));

    public PagedList<FeedPost> Saved() => Posts("interactions", next => api.GetAsync("/api/v1/feed/saved/posts/", query: new { max_id = next }));

    /// <summary>The posts that the user liked, newest first. Whoever opens one has to read the rest of it.</summary>
    public PagedList<FeedPost> Liked() => new(next => ReadActivityAsync("liked_media_screen", next, ScreenParser.ParseLikes), post => post.Id);

    /// <summary>The comments that the user wrote, newest first.</summary>
    public PagedList<WrittenComment> Written() => new(next => ReadActivityAsync("comments_screen", next, ScreenParser.ParseComments), comment => comment.Id);

    /// <summary>The accounts that the user has blocked.</summary>
    public PagedList<Person> Blocked() => new(
        async next => await ReadPartAsync(
            // The screen itself comes empty, and gives this the places to put the names in.
            next is null
                ? new ScreenCall("com.instagram.portable_settings.blocked_accounts.blocked_accounts_reloader", new Dictionary<string, object?> { ["container_id_of_list"] = 0, ["container_id_of_rows"] = 0 })
                : JsonSerializer.Deserialize<ScreenCall>(next)!,
            ScreenParser.ParsePeople),
        person => person.Id);

    private async Task<Batch<T>> ReadActivityAsync<T>(string screen, string? next, Func<string, Batch<T>> parse)
    {
        if (next is not null)
        {
            return await ReadPartAsync(JsonSerializer.Deserialize<ScreenCall>(next)!, parse);
        }

        var text = await api.ReadScreenAsync($"com.instagram.privacy.activity_center.{screen}", new { });
        return await Task.Run(() => parse(text));
    }

    private async Task<Batch<T>> ReadPartAsync<T>(ScreenCall part, Func<string, Batch<T>> parse)
    {
        var text = await api.ReadScreenAsync(part.Name, part.With, isPart: true);
        return await Task.Run(() => parse(text));
    }

    /// <summary>The user's collections of saved posts.</summary>
    public PagedList<PostCollection> Collections() => new(
        async next => OwnParser.ParseCollections(await api.QueryAsync(
            next is null ? "PolarisSavedCollectionPickerQuery" : "PolarisSavedCollectionPickerPaginationQuery", new { first = 12, after = next }, partOf: CollectionPicker)),
        collection => collection.Id);

    public PagedList<FeedPost> InCollection(PostCollection collection) => Posts("interactions", next => api.GetAsync(
        "/api/v1/feed/collection/{collection_id}/posts/", path: new { collection_id = collection.Id }, query: new { max_id = next }));

    /// <summary>The reels that use a song or someone's own sound.</summary>
    /// <param name="tell">Hears what Instagram says about the song, just before its first reels show.</param>
    public PagedList<FeedPost> With(string songId, Action<SongPage> tell) => Posts("reels", async next =>
    {
        // Instagram finds out by itself which of the two kinds the number is.
        var text = await api.GetNewAsync("/api/v1/clips/music/", new { audio_cluster_id = songId, max_id = next, original_sound_audio_asset_id = songId });
        if (next is null)
        {
            tell(await Task.Run(() => SongParser.ParsePage(text)));
        }

        return text;
    });

    /// <summary>The songs and sounds that the user has saved.</summary>
    public PagedList<Song> SavedSongs() => new(
        async next =>
        {
            var text = await api.GetNewAsync("/api/v1/music/playlist/bookmarked/", next is null ? null : new { cursor = next }, isPost: false);
            return await Task.Run(() => SongParser.ParseSaved(text));
        },
        song => song.GroupId);

    public PagedList<FeedPost> ReelsOf(string userId) => Posts("profiles", next => api.QueryAsync(
        "PolarisProfileReelsTabContentQuery",
        new { data = new { include_feed_video = true, page_size = 12, target_user_id = userId }, user_id = userId, after = next, first = 12 },
        partOf: TabOf("reels")));

    public PagedList<FeedPost> TaggedWith(string userId) => Posts("profiles", next => next is null
        ? api.QueryAsync("PolarisProfileTaggedTabContentQuery", new { count = 12, user_id = userId }, partOf: TabOf("tagged"))
        : api.QueryAsync("PolarisProfileTaggedTabContentQuery_connection", new { count = 12, first = 12, after = next, user_id = userId, before = (string?)null, last = (int?)null }, partOf: TabOf("tagged")));

    public PagedList<FeedPost> RepostsOf(string userId) => Posts("profiles", next => next is null
        ? api.QueryAsync("PolarisProfileRepostsTabContentQuery", new { user_id = userId }, partOf: TabOf("reposts"))
        : api.QueryAsync("PolarisProfileRepostsTabContentRefetchQuery", new { id = userId, max_id = next }, partOf: TabOf("reposts")));

    public PagedList<Person> FollowersOf(string userId, string search = "") => Friends(userId, "followers", search);

    public PagedList<Person> FollowedBy(string userId, string search = "") => Friends(userId, "following", search);

    /// <summary>
    /// Who liked a post. Instagram gives about 100 names at most, so with more likes someone the user follows could be missing.
    /// </summary>
    public PagedList<Person> LikersOf(string mediaId) => People("interactions", _ =>
        api.QueryAsync("PolarisPostLikedByListDialogQuery", new { media_id = mediaId, show_story_rings = false }));

    /// <summary>What people the user follows did with a post. Asks Instagram once for each copy of it, so a refreshed post is asked again.</summary>
    public Task<IReadOnlyList<FriendAction>> FriendActionsAsync(FeedPost post) => _friendActions.GetValue(post, FindFriendActionsAsync);

    private async Task<IReadOnlyList<FriendAction>> FindFriendActionsAsync(FeedPost post)
    {
        // Reposts are only on the post's own page, and likes only in the list of likes.
        var likers = LikersOf(post.Id);
        var page = PostAsync(post.Code);
        await likers.EnsureLoadedAsync();
        IReadOnlyList<FriendAction> found = [];
        try
        {
            found = (await page)?.Friends ?? [];
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            Trace.TraceWarning($"Who reposted a post could not be read: {ex.GetType().Name}");
        }

        return [.. found, .. likers.Items.Where(person => person.IsFollowing == true).Select(person => new FriendAction(person, FriendActionKind.Liked))];
    }

    /// <summary>The song of a post with photos, or null. Home and profiles leave it out, so this asks Instagram once for each copy of such a post.</summary>
    public async Task<PostSong?> SongAsync(FeedPost post) => post.Song ?? (await ReadWholeAsync(post))?.Song;

    /// <summary>The post with everything that Instagram says about it, or null. Most lists leave something out, such as the sound of a video. This asks once for each copy of a post.</summary>
    public Task<FeedPost?> ReadWholeAsync(FeedPost post) => _whole.GetValue(post, FindWholeAsync);

    private async Task<FeedPost?> FindWholeAsync(FeedPost post)
    {
        try
        {
            var text = await api.GetAsync("/api/v1/media/{media_id}/info/", path: new { media_id = post.Id });
            return (await Task.Run(() => PostListParser.Parse(text))).Items.FirstOrDefault();
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            Trace.TraceWarning($"The rest of a post could not be read: {ex.GetType().Name}");
            return null;
        }
    }

    public PagedList<Person> Suggested() => People("search", _ =>
        api.QueryAsync("PolarisSuggestedUserListQuery", new { data = new { max_number_to_display = 30, module = "discover_people" } }));

    /// <summary>One post by the code in its address, or null if it is gone or private.</summary>
    /// <exception cref="InstagramException" />
    public async Task<FeedPost?> PostAsync(string code)
    {
        var text = await api.QueryAsync("PolarisPostRootQuery", new { shortcode = code, include_longform_landscape_cover = false });
        return (await Task.Run(() => PostListParser.Parse(text))).Items.FirstOrDefault(post => post.Code == code);
    }

    private async Task<IReadOnlyList<SearchHit>> ReadHitsAsync(string text)
    {
        var hits = await Task.Run(() => PeopleParser.ParseSearch(text));
        foreach (var person in hits.Select(hit => hit.Person).OfType<Person>())
        {
            Remember(person.Username, person.Id);
        }

        return hits;
    }

    private PagedList<Person> Friends(string userId, string kind, string search) => People("profiles", next => api.GetAsync(
        $"/api/v1/friendships/{{user_id}}/{kind}/",
        path: new { user_id = userId },
        query: new { count = 12, search_surface = "follow_list_page", max_id = next, query = search.Length > 0 ? search : null }));

    private PagedList<FeedPost> Posts(string feature, Func<string?, Task<string>> ask) => new(
        async next =>
        {
            var text = await ask(next);
            var page = await Task.Run(() => PostListParser.Parse(text));
            features.Worked(feature);
            foreach (var post in page.Items)
            {
                Remember(post.Username, post.AuthorId);
            }

            // Only the author's own profile keeps a post at the top.
            return feature == "profiles" ? page : page with { Items = [.. page.Items.Select(post => post with { IsPinned = false })] };
        },
        post => post.Id);

    private PagedList<Person> People(string feature, Func<string?, Task<string>> ask) => new(
        async next =>
        {
            var text = await ask(next);
            var page = await Task.Run(() => PeopleParser.Parse(text));
            features.Worked(feature);
            foreach (var person in page.Items)
            {
                Remember(person.Username, person.Id);
            }

            return page;
        },
        person => person.Id);
}
