namespace InstagramDesktop.Core.Models;

/// <param name="Text">What was written. Empty if there is only a GIF or a photo.</param>
/// <param name="Replies">How many answers it has. They are not part of the list.</param>
public sealed record Comment(
    string Id,
    string Username,
    Uri? Avatar,
    bool IsVerified,
    string Text,
    DateTimeOffset WrittenAt,
    long Likes,
    long Replies,
    bool IsLiked = false)
{
    public Uri? Gif { get; init; }

    /// <summary>Whether a photo belongs to it. Instagram tells websites that there is one, but not where.</summary>
    public bool HasPhoto { get; init; }

    /// <summary>Whether Instagram can translate it. It says no if the comment is in the user's own language.</summary>
    public bool HasTranslation { get; init; }

    /// <summary>The comment this one answers, or empty.</summary>
    public string ParentId { get; init; } = "";

    /// <summary>Whether the author of the post keeps it above all others.</summary>
    public bool IsPinned { get; init; }

    /// <summary>Whether its replies are shown below it.</summary>
    public bool IsOpen { get; init; }

    /// <summary>When this was read, to tell which of two copies knows more.</summary>
    public DateTimeOffset ReadAt { get; } = DateTimeOffset.Now;
}

/// <param name="Next">Where the next comments start, or null if these were the last.</param>
/// <param name="HasList">False if the data holds no list of comments at all, which is different from a post without comments.</param>
public sealed record CommentBatch(IReadOnlyList<Comment> Comments, string? Next, bool HasList);

/// <summary>A comment that the user wrote, as their activity lists it.</summary>
/// <param name="Age">In Instagram's own words, such as <c>3w</c>.</param>
/// <param name="PostAuthor">Whose post it is on.</param>
public sealed record WrittenComment(string Id, string Text, string Age, string PostAuthor, Uri? PostPicture, string PostCode);
