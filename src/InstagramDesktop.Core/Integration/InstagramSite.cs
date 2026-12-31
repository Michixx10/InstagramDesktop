using System.Text.RegularExpressions;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Core.Integration;

public enum LinkTarget
{
    InApp,
    DefaultBrowser,
    Blocked,
}

public enum SitePage
{
    /// <summary>A page the app has no view of its own for.</summary>
    Other,
    Profile,
    Post,
    Story,

    /// <summary>One story of a group, such as a day of the archive: the number of the group, a slash and the number of the story.</summary>
    StoryInReel,
    Highlight,
    Hashtag,
    Keyword,
    Location,

    /// <summary>A song or someone's own sound, with the reels that use it.</summary>
    Song,
    Conversation,
}

/// <summary>What the app knows about instagram.com: which links stay inside, and what an address says about the session.</summary>
public static partial class InstagramSite
{
    public const string Origin = "https://www.instagram.com";
    public const string LoginPath = "/accounts/login/";

    /// <summary>The page that calls everyone in a conversation.</summary>
    public static string CallPath(string callId, bool withVideo) => $"/call/?has_video={(withVideo ? "true" : "false")}&ig_thread_id={Uri.EscapeDataString(callId)}";

    /// <summary>The app only ever checks that this cookie exists. Its value is the login itself and must not be read, copied or logged.</summary>
    public const string SessionCookieName = "sessionid";

    // Facebook is here because Instagram offers "Log in with Facebook".
    private static readonly string[] TrustedDomains = ["instagram.com", "facebook.com"];

    // These only forward to other websites.
    private static readonly string[] ForwardingHosts = ["l.instagram.com", "l.facebook.com", "lm.facebook.com"];

    // These follow a link in a sentence and are not part of it.
    private static readonly char[] LinkEnds = [.. ".,;:!?)]}>'\"\u201d\u2019\u00bb"];

    private static readonly string[] SecurityCheckPaths = ["/challenge", "/auth_platform", "/accounts/suspended", "/accounts/disabled"];

    // These look like usernames in an address.
    private static readonly string[] NotUsernames = ["about", "accounts", "archive", "direct", "explore", "legal", "live", "notifications", "p", "reel", "reels", "stories", "tv"];

    /// <summary>What a path of instagram.com shows, and whose or which one: a username, a number, a code or words.</summary>
    public static (SitePage Kind, string Value) Page(string path)
    {
        if (ProfilePath().Match(path) is { Success: true } profile && !NotUsernames.Contains(profile.Groups[1].Value, StringComparer.OrdinalIgnoreCase))
        {
            return (SitePage.Profile, profile.Groups[1].Value);
        }

        foreach (var (kind, pattern) in new[]
        {
            (SitePage.Post, PostPath()),
            (SitePage.Highlight, HighlightPath()),
            (SitePage.Story, StoryPath()),
            (SitePage.StoryInReel, StoryInReelPath()),
            (SitePage.Hashtag, HashtagPath()),
            (SitePage.Keyword, KeywordPath()),
            (SitePage.Location, LocationPath()),
            (SitePage.Song, SongPath()),
            (SitePage.Conversation, ConversationPath()),
        })
        {
            if (pattern.Match(path) is { Success: true } match)
            {
                return (kind, Uri.UnescapeDataString(match.Groups[1].Value.Replace('+', ' ')));
            }
        }

        return (SitePage.Other, "");
    }

    /// <summary>Which photo or video of a post its sender was looking at, as in <see cref="Models.PostMedia.Id"/>. Empty if the path does not say.</summary>
    public static string SlideOf(string path) => SlidePart().Match(path).Groups[1].Value;

    /// <summary>The app's own path to a story of a group. The website has none for the user's old stories.</summary>
    public static string StoryPath(string reelId, string storyId) => $"/stories/in/{reelId}/{storyId}/";

    public static string SongPath(string songId) => $"/reels/audio/{songId}/";

    /// <summary>The path if this is a page of Instagram's website that the app can open, or null.</summary>
    public static string? PathOf(Uri address) =>
        address is { Scheme: "https", Host: "instagram.com" or "www.instagram.com" } ? address.PathAndQuery : null;

    /// <summary>The path of the first link to Instagram's website in some words, such as a message that someone copied, or null.</summary>
    public static string? LinkIn(string words) =>
        LinkPart().Match(words) is { Success: true } link && Uri.TryCreate(Origin + link.Groups[1].Value.TrimEnd(LinkEnds), UriKind.Absolute, out var address) ? PathOf(address) : null;

    public static LinkTarget Classify(string address)
    {
        if (address == "about:blank")
        {
            return LinkTarget.InApp;
        }

        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return LinkTarget.Blocked;
        }

        var isTrusted = uri.Scheme == Uri.UriSchemeHttps
            && !ForwardingHosts.Contains(uri.Host)
            && TrustedDomains.Any(domain => uri.Host == domain || uri.Host.EndsWith("." + domain, StringComparison.Ordinal));
        return isTrusted ? LinkTarget.InApp : LinkTarget.DefaultBrowser;
    }

    public static SessionState NextState(SessionState current, string address, bool hasSessionCookie)
    {
        var path = Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri.AbsolutePath : "/";
        if (SecurityCheckPaths.Any(check => path.StartsWith(check, StringComparison.Ordinal)))
        {
            return SessionState.SecurityCheck;
        }

        // An expired session can leave its cookie behind, but Instagram then sends the user to the login page.
        if (hasSessionCookie && !path.StartsWith(LoginPath.TrimEnd('/'), StringComparison.Ordinal))
        {
            return SessionState.SignedIn;
        }

        return current is SessionState.SigningIn or SessionState.SecurityCheck ? SessionState.SigningIn : SessionState.SignedOut;
    }

    [GeneratedRegex(@"(?<![\w.@/-])(?:https?://)?(?:www\.|m\.)?instagram\.com(?![\w.@:-])([/?][^\s]*)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LinkPart();

    [GeneratedRegex(@"^/([A-Za-z0-9._]+)/?(?:\?.*)?\z")]
    private static partial Regex ProfilePath();

    [GeneratedRegex(@"^(?:/[A-Za-z0-9._]+)?/(?:p|reel|reels|tv)/([A-Za-z0-9_-]{5,})/?(?:\?.*)?\z")]
    private static partial Regex PostPath();

    [GeneratedRegex("[?&]carousel_share_child_media_id=([0-9_]+)")]
    private static partial Regex SlidePart();

    [GeneratedRegex(@"^/stories/highlights/([0-9]+)/?(?:\?.*)?\z")]
    private static partial Regex HighlightPath();

    [GeneratedRegex(@"^/stories/(?!highlights/)([A-Za-z0-9._]+)/(?:[0-9]+/?)?(?:\?.*)?\z")]
    private static partial Regex StoryPath();

    [GeneratedRegex(@"^/stories/in/((?:archiveDay:)?[0-9]+/[0-9]+)/\z")]
    private static partial Regex StoryInReelPath();

    [GeneratedRegex(@"^/explore/tags/([^/?]+)/?(?:\?.*)?\z")]
    private static partial Regex HashtagPath();

    [GeneratedRegex(@"^/explore/search/keyword/?\?(?:.*&)?q=([^&]+)")]
    private static partial Regex KeywordPath();

    [GeneratedRegex(@"^/explore/locations/([0-9]+)(?:/.*)?\z")]
    private static partial Regex LocationPath();

    [GeneratedRegex(@"^/reels/audio/([0-9]+)/?(?:\?.*)?\z")]
    private static partial Regex SongPath();

    [GeneratedRegex(@"^/direct/t/([0-9]+)/?(?:\?.*)?\z")]
    private static partial Regex ConversationPath();
}
