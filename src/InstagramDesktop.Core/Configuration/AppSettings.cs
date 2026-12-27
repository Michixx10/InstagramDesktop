using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Core.Configuration;

public enum AppTheme
{
    System,
    Light,
    Dark,
}

/// <param name="ShowsMessages">Whether Windows says when someone has written.</param>
/// <param name="ShowsWords">Whether it also says what they wrote, here and in a comment.</param>
/// <param name="KeepsRunning">Whether closing the window leaves the app running by the clock.</param>
/// <param name="StartsWithWindows">Whether it is there after the user logs in to Windows. Only with <paramref name="KeepsRunning"/>.</param>
public sealed record AppSettings(
    AppTheme Theme = AppTheme.System, bool ShowsMessages = true, bool ShowsWords = true, bool KeepsRunning = true, bool StartsWithWindows = true)
{
    public bool ShowsLikes { get; init; } = true;

    public bool ShowsComments { get; init; } = true;

    public bool ShowsFollowers { get; init; } = true;

    /// <summary>Whether the latest conversations stand beside the feed on Home.</summary>
    public bool ShowsChatsOnHome { get; init; } = true;

    /// <summary>How loud videos are while their sound is on, from 0 to 1.</summary>
    public double Volume { get; init; } = 1;

    /// <summary>Whether Windows says when this happens.</summary>
    public bool Shows(ActivityKind kind) => kind switch
    {
        ActivityKind.Like => ShowsLikes,
        ActivityKind.Comment => ShowsComments,
        ActivityKind.Follower or ActivityKind.FollowRequest => ShowsFollowers,
        _ => false,
    };
}
