namespace InstagramDesktop.Core.Models;

/// <param name="HasRequested">The user asked to follow this private account and has no answer yet.</param>
public sealed record UserProfile(
    string Username,
    string FullName,
    Uri? Avatar,
    bool IsVerified,
    bool IsPrivate,
    bool IsOwn,
    string Pronouns,
    string Category,
    string Biography,
    IReadOnlyList<Uri> Links,
    long Posts,
    long Followers,
    long Following,
    bool IsFollowing,
    bool FollowsYou,
    bool HasRequested,
    bool HasStory,
    bool HasUnseenStory)
{
    /// <summary>The account's number on Instagram.</summary>
    public string Id { get; init; } = "";

    /// <summary>The user keeps this account from commenting in public or seeing when they are online.</summary>
    public bool IsRestricted { get; init; }

    /// <summary>They can't find the user, and the user does not see them.</summary>
    public bool IsBlocked { get; init; }

    public bool IsCloseFriend { get; init; }

    /// <summary>Their posts come first in the feed.</summary>
    public bool IsFavorite { get; init; }

    public bool HasMutedPosts { get; init; }

    public bool HasMutedStories { get; init; }

    /// <summary>When this was read, to tell which of two copies knows more.</summary>
    public DateTimeOffset ReadAt { get; } = DateTimeOffset.Now;

    /// <summary>Instagram does not show the user these posts.</summary>
    public bool IsLocked => IsPrivate && !IsFollowing && !IsOwn;
}

/// <summary>A group of old stories that the owner keeps on the profile.</summary>
public sealed record Highlight(string Id, string Label, Uri? Picture) : IStoryBubble
{
    public string Description => $"{Label}, highlight";

    public string ReelId => $"highlight:{Id}";

    public bool HasUnseen => false;

    public string Path => $"/stories/highlights/{Id}/";
}

/// <summary>One answer about a profile. Each holds only one of these, the other is null.</summary>
public sealed record ProfileBatch(UserProfile? Profile, IReadOnlyList<Highlight>? Highlights);
