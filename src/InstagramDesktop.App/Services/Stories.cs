using System.Diagnostics;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>Loads stories and highlights, and tells Instagram which ones the user has seen. Use this class on the UI thread only.</summary>
public sealed class Stories(InstagramApi api, FeatureLog features, HomeFeed home)
{
    private const int DaysAtOnce = 12;

    private readonly Dictionary<string, Task<StoryReel?>> _reels = [];

    public static bool IsHighlight(string reelId) => reelId.StartsWith("highlight:", StringComparison.Ordinal);

    /// <summary>Forgets what was loaded, because stories change all the time.</summary>
    public void Forget() => _reels.Clear();

    /// <summary>Returns null if there is nothing to see any more.</summary>
    /// <param name="reelId">The author's number, or <c>highlight:</c> and the number of a highlight.</param>
    /// <exception cref="InstagramException" />
    public Task<StoryReel?> GetAsync(string reelId)
    {
        if (!_reels.TryGetValue(reelId, out var reel) || reel.IsFaulted)
        {
            _reels[reelId] = reel = LoadAsync(reelId);
        }

        return reel;
    }

    /// <summary>The author sees this, like in every Instagram app.</summary>
    public async Task MarkSeenAsync(StoryReel reel, Story story)
    {
        if (story == reel.Stories[^1])
        {
            home.MarkSeen(reel.AuthorId);
        }

        if (IsHighlight(reel.Id) || reel.Username == home.OwnUsername || story.TakenAt.ToUnixTimeSeconds() <= reel.SeenAt)
        {
            return;
        }

        try
        {
            await api.SendAsync("PolarisAPIReelSeenMutation", new
            {
                reelId = reel.Id,
                reelMediaId = story.Id,
                reelMediaOwnerId = reel.AuthorId,
                reelMediaTakenAt = story.TakenAt.ToUnixTimeSeconds(),
                viewSeenAt = DateTimeOffset.Now.ToUnixTimeSeconds(),
            });
        }
        catch (InstagramException)
        {
            Trace.TraceWarning("A story could not be marked as seen.");
        }
    }

    /// <summary>Who has seen one of the user's own stories.</summary>
    public PagedList<Person> ViewersOf(Story story) => new(
        async next => PeopleParser.ParseViewers(await api.GetAsync(
            "/api/v1/media/{media_id}/list_reel_media_viewer/", path: new { media_id = story.Id }, query: new { max_id = next })),
        person => person.Id);

    /// <summary>The user's own old stories, newest first.</summary>
    public PagedList<ArchivedStory> Archive()
    {
        // Instagram names all days at once, but their stories are read a few days at a time.
        var days = new Queue<string>();
        string? nextDays = null;
        return new PagedList<ArchivedStory>(
            async next =>
            {
                if (next is null)
                {
                    days.Clear();
                    nextDays = null;
                }

                if (days.Count == 0)
                {
                    var offset = (int)TimeZoneInfo.Local.GetUtcOffset(DateTimeOffset.Now).TotalSeconds;
                    var found = OwnParser.ParseArchiveDays(await api.GetNewAsync(
                        $"/api/v1/archive/reel/day_shells/?timezone_offset={offset}{(nextDays is null ? "" : $"&max_id={Uri.EscapeDataString(nextDays)}")}"));
                    foreach (var day in found.Items)
                    {
                        days.Enqueue(day);
                    }

                    nextDays = found.Next;
                }

                string[] some = [.. days.Take(DaysAtOnce)];
                var reels = some.Length > 0 ? await LoadAsync(some) : [];
                foreach (var _ in some)
                {
                    days.Dequeue();
                }

                return new Batch<ArchivedStory>(
                    [.. reels.OrderByDescending(reel => reel.Stories[0].TakenAt).SelectMany(reel => reel.Stories.Select(story => new ArchivedStory(reel.Id, reel.AuthorId, story)))],
                    days.TryPeek(out var following) ? following : nextDays);
            },
            story => story.Story.Id);
    }

    private async Task<IReadOnlyList<StoryReel>> LoadAsync(IReadOnlyList<string> reelIds)
    {
        var text = await api.ReadByPostAsync("/api/v1/feed/reels_media/", new { reel_ids = System.Text.Json.JsonSerializer.Serialize(reelIds) });
        return await Task.Run(() => StoryParser.Parse(text));
    }

    private async Task<StoryReel?> LoadAsync(string reelId)
    {
        var reel = (await LoadAsync([reelId])).FirstOrDefault();
        if (reel is not null)
        {
            features.Worked("stories");
        }

        return reel;
    }
}
