using System.Text.Json;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Core.Integration;

/// <summary>
/// The posts that the user has looked at. The website tells Instagram of them whenever it asks for more posts. Without that, the same ones come again.
/// </summary>
public sealed class SeenPosts
{
    // Both as on the website. What only flies past does not count.
    private const long Shortest = 250;
    private const int Version = 24;

    private const int MostKnown = 300;

    private readonly Dictionary<string, long> _times = [];
    private readonly List<string> _known = [];

    /// <summary>How many of them Instagram does not know about yet.</summary>
    public int Count => _times.Count;

    /// <summary>The latest ones, whether Instagram knows about them or not.</summary>
    public IReadOnlyList<string> Known => [.. _known];

    /// <summary>How many milliseconds the user looked at each that Instagram does not know about yet, by what Instagram calls it here.</summary>
    public IReadOnlyDictionary<string, long> Times => new Dictionary<string, long>(_times);

    public void Add(FeedPost post, long milliseconds)
    {
        if (milliseconds >= Shortest && post.AuthorId.Length > 0)
        {
            Add(new Dictionary<string, long> { [Name(post)] = milliseconds });
            Remember([Name(post)]);
        }
    }

    public void Add(IReadOnlyDictionary<string, long> times)
    {
        foreach (var (id, time) in times)
        {
            _times[id] = _times.GetValueOrDefault(id) + time;
        }
    }

    public void Remember(IReadOnlyList<string> known)
    {
        _known.AddRange(known.Except(_known).ToArray());
        _known.RemoveRange(0, Math.Max(0, _known.Count - MostKnown));
    }

    /// <summary>Some come back a few minutes after Instagram was told. This puts them last, so the feed starts with something new.</summary>
    public IReadOnlyList<FeedPost> NewFirst(IReadOnlyList<FeedPost> posts) => [.. posts.OrderBy(post => _known.Contains(Name(post)))];

    /// <summary>Once Instagram knows about them. What came after that stays.</summary>
    public void Remove(IReadOnlyDictionary<string, long> told)
    {
        foreach (var (id, time) in told)
        {
            if (_times.TryGetValue(id, out var now) && now <= time)
            {
                _times.Remove(id);
            }
        }
    }

    public void Clear()
    {
        _times.Clear();
        _known.Clear();
    }

    /// <summary>What Instagram calls "feed_view_info". The numbers are how much of the picture was on screen, in percent.</summary>
    public static string Write(IReadOnlyDictionary<string, long> times) => JsonSerializer.Serialize(times.Select(seen => new
    {
        media_id = seen.Key,
        media_pct = 1,
        time_info = new Dictionary<string, long> { ["10"] = seen.Value, ["25"] = seen.Value, ["50"] = seen.Value, ["75"] = seen.Value },
        version = Version,
    }));

    private static string Name(FeedPost post) => $"{post.Id}_{post.AuthorId}";
}
