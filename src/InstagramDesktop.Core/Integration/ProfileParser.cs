using System.Text.Json;
using System.Text.RegularExpressions;
using InstagramDesktop.Core.Models;
using static InstagramDesktop.Core.Integration.InstagramJson;

namespace InstagramDesktop.Core.Integration;

/// <summary>Reads a profile and its highlights.</summary>
public static partial class ProfileParser
{
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static ProfileBatch Parse(string text)
    {
        UserProfile? profile = null;
        List<Highlight>? highlights = null;
        ForEachDocument(text, document =>
        {
            profile ??= ToProfile(Get(document, "data", "user"), Text(document, "data", "viewer", "user", "id"));
            if (Get(document, "data", "highlights") is { } list)
            {
                (highlights ??= []).AddRange(Items(list, "edges").Select(edge => ToHighlight(Get(edge, "node"))).OfType<Highlight>());
            }
        });
        return new ProfileBatch(profile, highlights);
    }

    private static UserProfile? ToProfile(JsonElement? user, string viewerId)
    {
        var username = Text(user, "username");
        if (!Username().IsMatch(username) || Number(user, "follower_count") is not { } followers)
        {
            return null;
        }

        var latestStory = Number(user, "latest_reel_media") ?? 0;
        return new UserProfile(
            username,
            Text(user, "full_name"),
            Address(user, "hd_profile_pic_url_info", "url") ?? Address(user, "profile_pic_url"),
            IsTrue(user, "is_verified"),
            IsTrue(user, "is_private"),
            viewerId.Length > 0 && Text(user, "id") == viewerId,
            string.Join("/", Items(user, "pronouns").Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString())),
            IsTrue(user, "should_show_category") ? Text(user, "category") : "",
            Text(user, "biography"),
            [.. Items(user, "bio_links").Select(link => ToWebsite(Text(link, "url"))).OfType<Uri>()],
            Number(user, "media_count") ?? 0,
            followers,
            Number(user, "following_count") ?? 0,
            IsTrue(user, "friendship_status", "following"),
            IsTrue(user, "friendship_status", "followed_by"),
            IsTrue(user, "friendship_status", "outgoing_request"),
            latestStory > 0,
            latestStory > (Number(user, "reel_media_seen_timestamp") ?? 0)) 
        {
            Id = Id(user),
            IsRestricted = IsTrue(user, "friendship_status", "is_restricted"),
            IsBlocked = IsTrue(user, "friendship_status", "blocking"),
            IsCloseFriend = IsTrue(user, "friendship_status", "is_bestie"),
            IsFavorite = IsTrue(user, "friendship_status", "is_feed_favorite"),
            HasMutedPosts = IsTrue(user, "friendship_status", "muting"),
            HasMutedStories = IsTrue(user, "friendship_status", "is_muting_reel"),
        };
    }

    private static Highlight? ToHighlight(JsonElement? node) =>
        HighlightId().Match(Text(node, "id")) is { Success: true } id
            ? new Highlight(id.Groups[1].Value, Text(node, "title"), Address(node, "cover_media", "cropped_image_version", "url"))
            : null;

    // Whoever owns the profile chooses these addresses, so only ordinary websites are allowed.
    private static Uri? ToWebsite(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? uri : null;

    // The number ends up in an address the app opens.
    [GeneratedRegex(@"^highlight:([0-9]+)\z")]
    private static partial Regex HighlightId();
}
