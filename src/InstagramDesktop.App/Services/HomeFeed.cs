using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>The three feeds that Instagram makes for the user, and the stories above them. Use this class on the UI thread only.</summary>
public sealed partial class HomeFeed : ObservableObject
{
    public const string Favorites = "favorites";

    // What Instagram calls them, and what the app calls them.
    public static readonly IReadOnlyList<(string Key, string Title)> Kinds = [("home", "For you"), ("following", "Following"), (Favorites, "Favorites")];

    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(15);

    // Nobody goes on reading where they were after being away for this long.
    private static readonly TimeSpan Old = TimeSpan.FromHours(1);

    private readonly InstagramApi _api;
    private readonly WebSession _session;
    private readonly FeatureLog _features;
    private readonly InstagramLists _lists;
    private readonly Dictionary<string, PagedList<FeedPost>> _feeds = [];
    private readonly SeenPosts _seen = new();
    private (FeedPost Post, long Since)? _watched;
    private Task? _loadingStories;

    public HomeFeed(WebSession session, InstagramApi api, FeatureLog features, InstagramLists lists)
    {
        _session = session;
        _api = api;
        _features = features;
        _lists = lists;
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WebSession.State) && session.State == SessionState.SignedOut)
            {
                _feeds.Clear();
                Stories.Clear();
                _loadingStories = null;
                OwnPicture = null;
                OwnUsername = "";
                LastSeen = null;
                _seen.Clear();
                _watched = null;
            }
        };
    }

    public ObservableCollection<StoryAuthor> Stories { get; } = [];

    /// <summary>The account that is logged in, or empty until Instagram has said so.</summary>
    [ObservableProperty]
    public partial string OwnUsername { get; private set; } = "";

    public Uri? OwnPicture { get; private set; }

    /// <summary>The post of the first feed that the user looked at last, or null.</summary>
    public FeedPost? LastSeen { get; set; }

    /// <summary>The user has just come and wants to see what is new, not what was there before. Scrolling ends this.</summary>
    public bool WantsNew { get; set; }

    /// <summary>The user looks at this post from now on, or at none.</summary>
    public void Watch(FeedPost? post)
    {
        if (_watched is { } before)
        {
            _seen.Add(before.Post, Environment.TickCount64 - before.Since);
        }

        _watched = post is null ? null : (post, Environment.TickCount64);
    }

    /// <summary>The posts that the user has looked at, in this visit or the one before.</summary>
    public IReadOnlyList<string> Known => _seen.Known;

    /// <summary>What Instagram still has to be told.</summary>
    public IReadOnlyDictionary<string, long> TakeSeen()
    {
        Watch(_watched?.Post);
        return _seen.Times;
    }

    /// <summary>One of <see cref="Kinds"/>.</summary>
    public PagedList<FeedPost> Posts(string kind)
    {
        if (!_feeds.TryGetValue(kind, out var feed))
        {
            _feeds[kind] = feed = new PagedList<FeedPost>(next => LoadAsync(kind, next), post => post.Id);
        }

        return feed;
    }

    /// <summary>The first feed again, apart from the one on screen.</summary>
    public PagedList<FeedPost> Again() => new(next => LoadAsync(Kinds[0].Key, next), post => post.Id);

    /// <summary>Shows what the last visit left until Instagram has answered.</summary>
    public void Preload(LastVisit visit)
    {
        OwnPicture = visit.Picture;
        OwnUsername = visit.Username;
        visit.Stories.MergeInto(Stories, story => story.Id, Look);
        Posts(Kinds[0].Key).Preload(visit.Posts);
        _seen.Add(visit.Seen);
        _seen.Remember(visit.Known);
        WantsNew = true;
    }

    /// <summary>The user is back. Asks for new posts and stories if the ones on screen are old.</summary>
    /// <param name="away">For how long nobody saw the app.</param>
    public void Return(TimeSpan away)
    {
        WantsNew |= away > Fresh;
        var old = _feeds.Values.Where(feed => DateTimeOffset.Now - feed.ReadAt > Fresh).ToArray();
        foreach (var feed in old)
        {
            _ = away > Old ? feed.RefreshAsync() : feed.LookForNewAsync();
        }

        if (old.Length > 0)
        {
            _ = RefreshStoriesAsync();
        }
    }

    /// <summary>The user is gone. Tells Instagram what they have seen, because the app may end without another question for posts.</summary>
    public Task LeaveAsync()
    {
        WantsNew = false;
        Watch(null);
        return _seen.Count > 0 ? Again().LoadMoreAsync() : Task.CompletedTask;
    }

    public Task EnsureStoriesAsync() =>
        _loadingStories is { IsCompleted: false } || (_loadingStories is not null && Stories.Count > 0) ? Task.CompletedTask : RefreshStoriesAsync();

    public Task RefreshStoriesAsync() => _loadingStories = LoadStoriesAsync();

    /// <summary>Takes a post out that no longer exists.</summary>
    public void Forget(string postId)
    {
        foreach (var feed in _feeds.Values)
        {
            if (feed.Items.FirstOrDefault(post => post.Id == postId) is { } post)
            {
                feed.Items.Remove(post);
            }
        }
    }

    /// <summary>Turns the coloured ring of someone's story off.</summary>
    public void MarkSeen(string authorId)
    {
        for (var i = 0; i < Stories.Count; i++)
        {
            if (Stories[i].Id == authorId && Stories[i] is { HasUnseen: true, IsLive: false })
            {
                Stories[i] = Stories[i] with { HasUnseen = false };
            }
        }
    }

    private async Task<Batch<FeedPost>> LoadAsync(string kind, string? next)
    {
        // Instagram delivers its home page with the first posts already in it. It made them without knowing what the last visit has seen since.
        if (kind == Kinds[0].Key && next is null && await _session.TakeFirstPageAsync() is { } page
            && await ReadAsync(page) is { Posts.Count: > 0, Next: not null } first && _seen.Count == 0)
        {
            return new Batch<FeedPost>(_seen.NewFirst(first.Posts), first.Next);
        }

        var data = new Dictionary<string, string>
        {
            ["device_id"] = InstagramApi.Device,
            ["is_async_ads_double_request"] = "0",
            ["is_async_ads_in_headload_enabled"] = "0",
            ["is_async_ads_rti"] = "0",
            ["rti_delivery_backend"] = "0",
        };
        if (kind != Kinds[0].Key)
        {
            // The variant alone changes nothing: Instagram then answers with the posts of the first feed.
            data["pagination_source"] = kind;
        }

        var seen = TakeSeen();
        if (seen.Count > 0)
        {
            data["feed_view_info"] = SeenPosts.Write(seen);
        }

        var text = await _api.QueryAsync("PolarisFeedRootPaginationCachedQuery_subscribe", new
        {
            data,
            variant = kind,
            after = next,
            before = (string?)null,
            first = 8,
            last = (int?)null,
        });
        _seen.Remove(seen);
        var batch = await ReadAsync(text);

        // The other feeds are in the order of time.
        return new Batch<FeedPost>(kind == Kinds[0].Key ? _seen.NewFirst(batch.Posts) : batch.Posts, batch.Next);
    }

    private async Task LoadStoriesAsync()
    {
        try
        {
            var batch = await ReadAsync(await _api.QueryAsync("PolarisStoriesV3TrayContainerQuery", new { data = new { is_following_feed = false } }));
            batch.Stories.MergeInto(Stories, story => story.Id, Look);
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            // The posts below them still work, and the next refresh tries again.
            Trace.TraceWarning($"The row of stories could not be loaded: {ex.GetType().Name}");
        }
    }

    private static string Look(StoryAuthor story) => $"{story.Username}|{story.HasUnseen}|{story.IsLive}|{story.IsOwn}|{story.Picture?.AbsolutePath}";

    private async Task<FeedBatch> ReadAsync(string text)
    {
        var batch = await Task.Run(() => FeedParser.Parse(text));
        if (batch.OwnUsername.Length > 0)
        {
            OwnPicture = batch.OwnPicture ?? OwnPicture;
            OwnUsername = batch.OwnUsername;
        }

        if (batch.Posts.Count > 0)
        {
            _features.Worked("home_feed");
        }

        foreach (var post in batch.Posts)
        {
            _lists.Remember(post.Username, post.AuthorId);
        }

        foreach (var story in batch.Stories)
        {
            _lists.Remember(story.Username, story.Id);
        }

        return batch;
    }
}
