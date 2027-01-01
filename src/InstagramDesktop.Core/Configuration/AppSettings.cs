using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Core.Configuration;

public enum AppTheme
{
    System,
    Light,
    Dark,
    Black,
    Instagram2015,
    Instagram2012,
    Ocean,
    Forest,
    Plum,
    Sunset,
    Blossom,
    Sand,
    Lavender,
    Mint,
}

/// <param name="ShowsMessages">Whether Windows says when someone has written.</param>
/// <param name="ShowsWords">Whether it also says what they wrote, here and in a comment.</param>
/// <param name="KeepsRunning">Whether closing the window leaves the app running by the clock.</param>
/// <param name="StartsWithWindows">Whether it is there after the user logs in to Windows. Only with <paramref name="KeepsRunning"/>.</param>
public sealed record AppSettings(
    AppTheme Theme = AppTheme.System, bool ShowsMessages = true, bool ShowsWords = true, bool KeepsRunning = true, bool StartsWithWindows = true)
{
    /// <summary>The file of the theme that the user made and uses instead of <paramref name="Theme"/>, or empty.</summary>
    public string ThemeFile { get; init; } = "";

    public bool ShowsLikes { get; init; } = true;

    public bool ShowsComments { get; init; } = true;

    public bool ShowsFollowers { get; init; } = true;

    /// <summary>Whether the latest conversations stand beside the feed on Home.</summary>
    public bool ShowsChatsOnHome { get; init; } = true;

    /// <summary>Whether every message in a chat says when it was sent.</summary>
    public bool ShowsTimes { get; init; }

    /// <summary>Whether a bar to go to another part of it comes out on a video under the mouse.</summary>
    public bool ShowsPlayBar { get; init; } = true;

    /// <summary>What Windows calls the microphone for voice messages. Empty to use the one that Windows uses.</summary>
    public string Microphone { get; init; } = "";

    /// <summary>How loud videos are while their sound is on, from 0 to 1.</summary>
    public double Volume { get; init; } = 1;

    /// <summary>How large everything in the app is. 1 is the usual size.</summary>
    public double Zoom { get; init; } = 1;

    public const string UsualReactions = "❤😂😮😢😡👍";

    /// <summary>The emojis that stand ready to react to a message.</summary>
    public string Reactions { get; init; } = UsualReactions;

    /// <summary>Puts another emoji in a place. If it stands there already, both change places.</summary>
    public AppSettings WithReaction(int place, string emoji)
    {
        var emojis = FeedText.Symbols(Reactions);
        if (Array.IndexOf(emojis, emoji) is >= 0 and var old)
        {
            emojis[old] = emojis[place];
        }

        emojis[place] = emoji;
        return this with { Reactions = string.Concat(emojis) };
    }

    /// <summary>Whether Windows says when this happens.</summary>
    public bool Shows(ActivityKind kind) => kind switch
    {
        ActivityKind.Like => ShowsLikes,
        ActivityKind.Comment => ShowsComments,
        ActivityKind.Follower or ActivityKind.FollowRequest => ShowsFollowers,
        _ => false,
    };
}
