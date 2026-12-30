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
/// <param name="Section">What stands above it and those from about the same time, such as "This week", or empty.</param>
/// <param name="Bold">The usernames inside the text.</param>
/// <param name="Path">Where it leads on instagram.com, or empty.</param>
/// <param name="Follower">Someone the user could follow back, or null.</param>
public sealed record ActivityItem(
    string Id,
    string Section,
    string Text,
    IReadOnlyList<string> Bold,
    DateTimeOffset At,
    Uri? Avatar,
    Uri? Picture,
    string Path,
    Person? Follower)
{
    public ActivityKind Kind { get; init; }

    /// <summary>Whether the user has not seen it before.</summary>
    public bool IsNew { get; init; }

    /// <summary>Whoever else did it, or null.</summary>
    public Uri? SecondAvatar { get; init; }

    /// <summary>What the text says before the <see cref="Quote"/>.</summary>
    public string Summary => Text[..^(Quote.Length > 0 ? Quote.Length + 2 : 0)];

    /// <summary>What someone wrote, such as the words of a comment, or empty.</summary>
    public string Quote => Kind is ActivityKind.Comment or ActivityKind.Like && Text.IndexOf(": ", StringComparison.Ordinal) is > 0 and var at ? Text[(at + 2)..] : "";
}

/// <summary>The notifications that stand together under a title.</summary>
public sealed record ActivityGroup(string Title, IReadOnlyList<ActivityItem> Items);

public sealed record ActivityBatch(IReadOnlyList<ActivityItem> Items, IReadOnlyList<Person> Requests);
