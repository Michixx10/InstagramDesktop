namespace InstagramDesktop.Core.Models;

public enum ActivityKind
{
    Other,
    Like,

    /// <summary>Also a mention or a tag.</summary>
    Comment,
    Follower,

    /// <summary>Someone asks to follow the user's private account.</summary>
    FollowRequest,
}

/// <summary>One notification, such as a like or a new follower.</summary>
/// <param name="Heading">What stands above it if it starts a section, such as "This week", otherwise empty.</param>
/// <param name="Bold">The usernames inside the text.</param>
/// <param name="Path">Where it leads on instagram.com, or empty.</param>
/// <param name="Follower">Someone the user could follow back, or null.</param>
public sealed record ActivityItem(
    string Id,
    string Heading,
    string Text,
    IReadOnlyList<string> Bold,
    DateTimeOffset At,
    Uri? Avatar,
    Uri? Picture,
    string Path,
    Person? Follower)
{
    public ActivityKind Kind { get; init; }
}

public sealed record ActivityBatch(IReadOnlyList<ActivityItem> Items, IReadOnlyList<Person> Requests);
