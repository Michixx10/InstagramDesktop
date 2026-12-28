namespace InstagramDesktop.Core.Models;

/// <summary>Something on a story that can be pressed. The numbers are parts of the picture's width and height, measured to the middle.</summary>
/// <param name="Address">Where it leads: a path of instagram.com, or a whole address.</param>
public sealed record StoryLink(string Label, string Address, double X, double Y, double Width, double Height);

/// <summary>One photo or video of a story.</summary>
/// <param name="Seconds">How long a video is, or null for a photo.</param>
public sealed record Story(
    string Id,
    PostMedia Media,
    DateTimeOffset TakenAt,
    double? Seconds,
    bool IsLiked,
    bool CanReply,
    string Sound,
    IReadOnlyList<StoryLink> Links)
{
    /// <summary>Leads to the page of its song, or empty.</summary>
    public string SongId { get; init; } = "";

    /// <summary>Whether it can be sent to others in a message. This does not know which stories are the user's own, where that is not offered.</summary>
    public bool CanReshare { get; init; }
}

/// <summary>The stories of one person, or one highlight.</summary>
/// <param name="Id">The author's number, or <c>highlight:</c> or <c>archiveDay:</c> and a number.</param>
/// <param name="Title">The name of the highlight, or empty.</param>
/// <param name="SeenAt">When the newest story that the user has seen was taken. 0 if there is none.</param>
public sealed record StoryReel(
    string Id,
    string AuthorId,
    string Username,
    Uri? Avatar,
    bool IsVerified,
    string Title,
    long SeenAt,
    IReadOnlyList<Story> Stories);
