namespace InstagramDesktop.Core.Models;

/// <summary>What the app showed when it was closed, so the next start has something at once.</summary>
/// <param name="Username">Whose account it was.</param>
public sealed record LastVisit(
    DateTimeOffset At,
    string Username,
    Uri? Picture,
    IReadOnlyList<FeedPost> Posts,
    IReadOnlyList<StoryAuthor> Stories,
    IReadOnlyList<ChatThread> Threads)
{
    /// <summary>See <see cref="Integration.SeenPosts.Times"/>.</summary>
    public IReadOnlyDictionary<string, long> Seen { get; init; } = new Dictionary<string, long>();

    /// <summary>See <see cref="Integration.SeenPosts.Known"/>.</summary>
    public IReadOnlyList<string> Known { get; init; } = [];
}
