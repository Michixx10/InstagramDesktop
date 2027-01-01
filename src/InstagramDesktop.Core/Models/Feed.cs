namespace InstagramDesktop.Core.Models;

/// <summary>One photo or video of a post.</summary>
/// <param name="Image">The photo, or the still picture of a video.</param>
/// <param name="Ratio">Height divided by width.</param>
/// <param name="Description">Instagram's text for screen readers, or empty.</param>
public sealed record PostMedia(Uri Image, Uri? Video, double Ratio, string Description)
{
    /// <summary>The photo or video in the largest size there is. The app itself shows a smaller one that is still sharp.</summary>
    public Uri Largest { get; init; } = Video ?? Image;

    /// <summary>What Instagram calls this one of the photos and videos of a post, or empty.</summary>
    public string Id { get; init; } = "";
}

/// <param name="Note">A short line under the author, such as the location, or empty.</param>
/// <param name="Likes">Null if the author hides the number.</param>
/// <param name="IsPinned">Kept at the top of the author's profile.</param>
/// <param name="IsLiked">By the user, when the post was read.</param>
public sealed record FeedPost(
    string Id,
    string Code,
    string Username,
    Uri? Avatar,
    bool IsVerified,
    string Note,
    string Caption,
    DateTimeOffset TakenAt,
    long? Likes,
    long Comments,
    IReadOnlyList<PostMedia> Media,
    bool IsPinned = false,
    bool IsLiked = false,
    bool HasCommentsOff = false)
{
    public string Path => $"/p/{Code}/";

    /// <summary>False if its list leaves out too much to show it, such as the author of a liked post, or the date and the video of one on a profile.</summary>
    public bool IsWhole => Username.Length > 0 && TakenAt > DateTimeOffset.UnixEpoch;

    /// <summary>What to ask for a translation of the caption with. Empty if Instagram has none, such as in the user's own language.</summary>
    public string TranslationId { get; init; } = "";

    /// <summary>The author's number on Instagram, or empty.</summary>
    public string AuthorId { get; init; } = "";

    /// <summary>Whether only followers can see the author's posts. False also if this data does not say.</summary>
    public bool IsAuthorPrivate { get; init; }

    public bool IsSaved { get; init; }

    public bool IsReel { get; init; }

    /// <summary>Whether the user follows the author, or null if this data does not say.</summary>
    public bool? IsFollowingAuthor { get; init; }

    /// <summary>How often a video was played, or null.</summary>
    public long? Plays { get; init; }

    /// <summary>The song or sound of a video, or empty.</summary>
    public string Sound { get; init; } = "";

    /// <summary>Leads to the page of that song or sound, or empty.</summary>
    public string SongId { get; init; } = "";

    /// <summary>What plays while the user looks at its photos, or null. Only some lists of posts say it.</summary>
    public PostSong? Song { get; init; }

    /// <summary>False if the author does not let others send it to friends.</summary>
    public bool CanShare { get; init; } = true;

    /// <summary>What people the user follows did with it. The post's own page says this, but lists of posts rarely do. It leaves out most likes.</summary>
    public IReadOnlyList<FriendAction> Friends { get; init; } = [];

    /// <summary>When this was read, to tell which of two copies knows more.</summary>
    public DateTimeOffset ReadAt { get; } = DateTimeOffset.Now;
}

/// <param name="Name">The title and artist.</param>
/// <param name="Sound">All of the song.</param>
/// <param name="Start">Where the part that the author chose starts, in seconds.</param>
/// <param name="Seconds">How long that part is.</param>
public sealed record PostSong(string Name, Uri Sound, double Start, double Seconds)
{
    /// <summary>Leads to the page of the song, or empty.</summary>
    public string Id { get; init; } = "";
}

/// <summary>A round picture that opens stories.</summary>
public interface IStoryBubble
{
    Uri? Picture { get; }

    string Label { get; }

    /// <summary>What screen readers say.</summary>
    string Description { get; }

    bool HasUnseen { get; }

    /// <summary>A live video that is on now, instead of stories.</summary>
    bool IsLive => false;

    /// <summary>What Instagram calls this group of stories, or empty.</summary>
    string ReelId { get; }

    /// <summary>Where it opens on instagram.com.</summary>
    string Path { get; }
}

public sealed record StoryAuthor(string Username, Uri? Picture, bool HasUnseen, bool IsOwn = false) : IStoryBubble
{
    /// <summary>The author's number on Instagram, or empty.</summary>
    public string Id { get; init; } = "";

    public bool IsLive { get; init; }

    public string ReelId => IsLive ? "" : Id;

    public string Label => IsOwn ? "Your story" : Username;

    public string Description => IsLive ? $"{Label} is live" : HasUnseen ? $"{Label}, new story" : $"{Label}, story";

    public string Path => IsLive ? $"/{Username}/live/" : $"/stories/{Username}/";
}

/// <param name="Next">Where the next posts start, or null.</param>
/// <param name="OwnUsername">The account that is logged in, or empty if this data does not say.</param>
public sealed record FeedBatch(IReadOnlyList<FeedPost> Posts, IReadOnlyList<StoryAuthor> Stories, string? Next, string OwnUsername)
{
    public Uri? OwnPicture { get; init; }
}
