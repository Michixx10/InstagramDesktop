using System.Text.Json;
using InstagramDesktop.Core.Models;
using static InstagramDesktop.Core.Integration.InstagramJson;

namespace InstagramDesktop.Core.Integration;

/// <summary>Reads stories and highlights.</summary>
public static class StoryParser
{
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static IReadOnlyList<StoryReel> Parse(string text)
    {
        var reels = new List<StoryReel>();
        ForEachDocument(text, document => Walk(document, element =>
        {
            if (Get(element, "items") is not { ValueKind: JsonValueKind.Array } || !Username().IsMatch(Text(element, "user", "username")))
            {
                return false;
            }

            var user = Get(element, "user");
            var authorId = Id(user);
            Story[] stories = [.. Items(element, "items").Select(ToStory).OfType<Story>()];
            if (stories.Length > 0)
            {
                reels.Add(new StoryReel(
                    Text(element, "id") is { Length: > 0 } id ? id : authorId,
                    authorId,
                    Text(user, "username"),
                    Address(user, "profile_pic_url"),
                    IsTrue(user, "is_verified"),
                    Text(element, "title"),
                    Number(element, "seen") ?? 0,
                    stories));
            }

            return true;
        }));
        return reels;
    }

    private static Story? ToStory(JsonElement item)
    {
        var id = Id(item);
        if (id.Length == 0 || ToMedia(item) is not { } media)
        {
            return null;
        }

        var song = Items(item, "story_music_stickers").Select(sticker => Get(sticker, "music_asset_info")).FirstOrDefault();
        return new Story(
            id,
            media,
            DateTimeOffset.FromUnixTimeSeconds(Number(item, "taken_at") ?? 0),
            media.Video is null ? null : Decimal(item, "video_duration") ?? 0,
            IsTrue(item, "has_liked"),
            IsTrue(item, "can_reply"),
            string.Join(" • ", new[] { Text(song, "title"), Text(song, "display_artist") }.Where(text => text.Length > 0)),
            [.. Links(item)])
        {
            SongId = LongId(song, "audio_cluster_id"),

            // "besties" are the close friends. What was shared with them stays with them.
            CanReshare = Text(item, "audience") != "besties" && (IsTrue(item, "can_reshare") || IsTrue(item, "can_viewer_reshare")),
        };
    }

    private static IEnumerable<StoryLink> Links(JsonElement item)
    {
        foreach (var sticker in Items(item, "story_bloks_stickers"))
        {
            var username = Text(sticker, "bloks_sticker", "sticker_data", "ig_mention", "username");
            if (Username().IsMatch(username))
            {
                yield return ToLink(sticker, $"@{username}", $"/{username}/");
            }
        }

        foreach (var sticker in Items(item, "story_hashtags"))
        {
            if (Text(sticker, "hashtag", "name") is { Length: > 0 } name)
            {
                yield return ToLink(sticker, $"#{name}", $"/explore/tags/{Uri.EscapeDataString(name)}/");
            }
        }

        foreach (var sticker in Items(item, "story_locations"))
        {
            // Instagram writes this number without quotes, but it is short enough to be exact.
            if (LongNumber(Get(sticker, "location"), "pk") is > 0 and var place)
            {
                yield return ToLink(sticker, Text(sticker, "location", "name"), $"/explore/locations/{place}/");
            }
        }

        foreach (var sticker in Items(item, "story_link_stickers"))
        {
            // The author chooses the address, so only ordinary websites are allowed.
            if (Uri.TryCreate(Text(sticker, "story_link", "url"), UriKind.Absolute, out var address) && address.Scheme is "https" or "http")
            {
                yield return ToLink(sticker, Text(sticker, "story_link", "display_url") is { Length: > 0 } shown ? shown : address.Host, InstagramSite.PathOf(address) ?? address.AbsoluteUri);
            }
        }

        foreach (var post in Items(item, "story_feed_media"))
        {
            var code = Text(post, "media_code");
            if (Code().IsMatch(code))
            {
                yield return ToLink(post, "See post", $"/p/{code}/");
            }
        }
    }

    private static StoryLink ToLink(JsonElement box, string label, string address) => new(
        label, address, Decimal(box, "x") ?? 0.5, Decimal(box, "y") ?? 0.5, Decimal(box, "width") ?? 0.4, Decimal(box, "height") ?? 0.1);
}
