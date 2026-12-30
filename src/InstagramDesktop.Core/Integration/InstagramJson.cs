using System.Text.Json;
using System.Text.RegularExpressions;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Core.Integration;

/// <summary>
/// What the parsers share for reading the JSON that instagram.com loads for its own pages.
/// The format is unofficial, so anything incomplete or unexpected is skipped instead of failing the whole page.
/// </summary>
internal static partial class InstagramJson
{
    // Posts are at most 600 wide, which is 900 pixels at a display scale of 150 %.
    private const int WantedWidth = 900;

    /// <summary>A streamed response holds one JSON document per line.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static void ForEachDocument(string text, Action<JsonElement> read)
    {
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            using var document = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 512 });
            read(document.RootElement);
        }
    }

    /// <summary>Visits every object. Return true to skip what is inside it.</summary>
    public static void Walk(JsonElement element, Func<JsonElement, bool> visit)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                Walk(item, visit);
            }
        }
        else if (element.ValueKind == JsonValueKind.Object && !visit(element))
        {
            foreach (var property in element.EnumerateObject())
            {
                Walk(property.Value, visit);
            }
        }
    }

    /// <summary>Null if the post is incomplete.</summary>
    /// <param name="fallbackNote">Shown under the author if the post has no note of its own.</param>
    public static FeedPost? ToPost(JsonElement? media, string fallbackNote = "")
    {
        var username = Text(media, "user", "username");
        var code = Text(media, "code");
        var id = Id(media);
        PostMedia[] slides = [.. Items(media, "carousel_media").Select(slide => ToMedia(slide)).OfType<PostMedia>()];
        if (slides.Length == 0 && ToMedia(media) is { } single)
        {
            slides = [single];
        }

        if (id.Length == 0 || !Username().IsMatch(username) || !Code().IsMatch(code) || slides.Length == 0)
        {
            return null;
        }

        var location = Text(media, "location", "name");
        return new FeedPost(
            id,
            code,
            username,
            Address(media, "user", "profile_pic_url"),
            IsTrue(media, "user", "is_verified"),
            IsTrue(media, "is_paid_partnership") ? "Paid partnership" : location.Length > 0 ? location : fallbackNote,
            Text(media, "caption", "text"),
            DateTimeOffset.FromUnixTimeSeconds(Number(media, "taken_at") ?? 0),
            IsTrue(media, "like_and_view_counts_disabled") ? null : Number(media, "like_count"),
            Number(media, "comment_count") ?? 0,
            slides,
            Items(media, "timeline_pinned_user_ids").Any(),
            IsTrue(media, "has_liked"),
            IsTrue(media, "comments_disabled"))
        {
            TranslationId = IsTrue(media, "caption", "has_translation") ? Text(media, "caption", "pk") : "",
            AuthorId = Id(Get(media, "user")),
            IsAuthorPrivate = IsTrue(media, "user", "is_private"),
            IsSaved = IsTrue(media, "has_viewer_saved"),
            IsReel = Text(media, "product_type") == "clips",
            IsFollowingAuthor = Flag(media, "user", "friendship_status", "following"),
            Plays = Number(media, "play_count") ?? Number(media, "view_count"),
            Sound = Sound(Get(media, "clips_metadata")),
            SongId = SongId(Get(media, "clips_metadata")),
            Song = ToSong(Get(media, "music_metadata")),
            CanShare = !IsTrue(media, "ig_media_sharing_disabled"),
            Friends = [.. Items(media, "floating_context_items").Select(ToFriendAction).OfType<FriendAction>()],
        };
    }

    private static FriendAction? ToFriendAction(JsonElement item)
    {
        FriendActionKind? kind = Text(item, "floating_context_item_type") switch
        {
            "REPOSTED_BY" => FriendActionKind.Reposted,
            "COMMENTED_BY" => FriendActionKind.Commented,
            "LIKED_BY" => FriendActionKind.Liked,
            _ => null,
        };
        return kind is { } known && PeopleParser.ToPerson(Get(item, "user")) is { } person
            ? new FriendAction(person, known, Text(item, known == FriendActionKind.Reposted ? "media_note" : "comment", "text"))
            {
                Id = Text(item, "media_note", "id"),
                IsLiked = IsTrue(item, "media_note", "viewer_has_liked"),
                Reactions = [.. Items(Get(item, "media_note"), "reactions").Select(ToReaction).OfType<RepostReaction>()],
            }
            : null;
    }

    private static RepostReaction? ToReaction(JsonElement reaction)
    {
        // Instagram sends a heart as the emoji of a repost too, so the type counts more.
        (string? Emoji, string Text) sign = Text(reaction, "reaction_type") switch
        {
            "NOTE_LIKE" => ("❤️", "Liked your repost"),
            "UNDERLYING_MEDIA_LIKE" => ("❤️", "Also liked this"),
            "NOTE_AND_MEDIA_LIKE" => ("❤️", "Liked this and your repost"),
            "NOTE_ON_NOTE" => ("", "Also reposted this"),
            _ => (Text(reaction, "emoji") is { Length: > 0 } emoji ? emoji : null, "Reacted to your repost"),
        };
        return sign.Emoji is { } shown && PeopleParser.ToPerson(Get(reaction, "user")) is { } person ? new RepostReaction(person, shown, sign.Text) : null;
    }

    /// <summary>The number of a post or person. Some answers only have it in front of the author's number.</summary>
    public static string Id(JsonElement? element)
    {
        var id = Text(element, "pk") is { Length: > 0 } pk ? pk : Text(element, "id").Split('_')[0];
        return id.All(char.IsAsciiDigit) ? id : "";
    }

    private static string Sound(JsonElement? clip)
    {
        var song = Get(clip, "music_info", "music_asset_info");
        var (title, artist) = song is not null
            ? (Text(song, "title"), Text(song, "display_artist"))
            : (Text(clip, "original_sound_info", "original_audio_title"), Text(clip, "original_sound_info", "ig_artist", "username"));
        return string.Join(" • ", new[] { title, artist }.Where(text => text.Length > 0));
    }

    private static PostSong? ToSong(JsonElement? music)
    {
        var part = Get(music, "music_info", "music_consumption_info");
        return Address(music, "music_info", "music_asset_info", "progressive_download_url") is { } sound && !IsTrue(part, "should_mute_audio")
            ? new PostSong(
                Sound(music),
                sound,
                (Number(part, "audio_asset_start_time_in_ms") ?? 0) / 1000d,
                (Number(part, "overlap_duration_in_ms") is > 0 and var length ? length : 30_000) / 1000d) { Id = SongId(music) }
            : null;
    }

    /// <summary>What leads to the page of the song or sound of a post, or empty.</summary>
    private static string SongId(JsonElement? music) => LongId(Get(music, "music_info", "music_asset_info"), "audio_cluster_id") is { Length: > 0 } song
        ? song
        : LongId(Get(music, "original_sound_info"), "audio_asset_id");

    public static PostMedia? ToMedia(JsonElement? media)
    {
        JsonElement[] images = [.. Items(Get(media, "image_versions2"), "candidates")];
        var ratio = images.Select(Ratio).FirstOrDefault();
        if (ratio <= 0)
        {
            return null;
        }

        // The list can end with square crops of the same photo.
        images = [.. images.Where(candidate => Math.Abs(Ratio(candidate) - ratio) < 0.02)];
        JsonElement[] videos = [.. Items(media, "video_versions")];
        return BestSize(images) is { } image
            ? new PostMedia(image, BestSize(videos), ratio, Text(media, "accessibility_caption")) { Largest = LargestSize(videos) ?? LargestSize(images) ?? image, Id = Text(media, "id") }
            : null;
    }

    /// <summary>Only the picture, for places where Instagram leaves out its size.</summary>
    public static Uri? Picture(JsonElement? media) => BestSize(Items(Get(media, "image_versions2"), "candidates"));

    /// <summary>True or false, or null if it is not there.</summary>
    public static bool? Flag(JsonElement? element, params ReadOnlySpan<string> path) => Get(element, path)?.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    /// <summary>The smallest version that is still sharp, otherwise the largest one.</summary>
    private static Uri? BestSize(IEnumerable<JsonElement> versions)
    {
        var usable = versions
            .Select(version => (Address: Address(version, "url"), Width: Number(version, "width") ?? 0))
            .Where(version => version.Address is not null)
            .OrderBy(version => version.Width)
            .ToList();
        var sharp = usable.FindIndex(version => version.Width >= WantedWidth);
        return usable.Count == 0 ? null : usable[sharp < 0 ? ^1 : sharp].Address;
    }

    private static Uri? LargestSize(IEnumerable<JsonElement> versions) =>
        versions.OrderByDescending(version => Number(version, "width") ?? 0).Select(version => Address(version, "url")).FirstOrDefault(address => address is not null);

    private static double Ratio(JsonElement version) =>
        Number(version, "width") is > 0 and var width && Number(version, "height") is > 0 and var height ? (double)height / width : 0;

    public static JsonElement? Get(JsonElement? element, params ReadOnlySpan<string> path)
    {
        foreach (var name in path)
        {
            if (element is not { ValueKind: JsonValueKind.Object } parent || !parent.TryGetProperty(name, out var child))
            {
                return null;
            }

            element = child;
        }

        return element is { ValueKind: JsonValueKind.Null } ? null : element;
    }

    public static IEnumerable<JsonElement> Items(JsonElement? element, string name) =>
        Get(element, name) is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray() : [];

    public static string Text(JsonElement? element, params ReadOnlySpan<string> path) =>
        Get(element, path) is { ValueKind: JsonValueKind.String } text ? text.GetString()! : "";

    public static long? Number(JsonElement? element, string name) =>
        Get(element, name) is { ValueKind: JsonValueKind.Number } number && number.TryGetInt64(out var value) ? value : null;

    public static double? Decimal(JsonElement? element, string name) =>
        Get(element, name) is { ValueKind: JsonValueKind.Number } number ? number.GetDouble() : null;

    /// <summary>A number that may be written as text, or 0.</summary>
    public static long LongNumber(JsonElement? element, string name) =>
        Number(element, name) ?? (long.TryParse(Text(element, name), out var value) ? value : 0);

    /// <summary>The number of something, however Instagram writes it, or empty. It is safe to put into an address.</summary>
    public static string LongId(JsonElement? element, string name) => LongNumber(element, name) is > 0 and var id ? $"{id}" : "";

    public static bool IsTrue(JsonElement? element, params ReadOnlySpan<string> path) =>
        Get(element, path) is { ValueKind: JsonValueKind.True };

    /// <summary>An address on Instagram's own media servers, otherwise null.</summary>
    public static Uri? Address(JsonElement? element, params ReadOnlySpan<string> path) => Address(Text(element, path));

    public static Uri? Address(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var address)
        && address.Scheme == Uri.UriSchemeHttps
        && (address.Host.EndsWith(".cdninstagram.com", StringComparison.OrdinalIgnoreCase)
            || address.Host.EndsWith(".fbcdn.net", StringComparison.OrdinalIgnoreCase)
            || address.Host.EndsWith(".fbsbx.com", StringComparison.OrdinalIgnoreCase)
            || address.Host.EndsWith(".giphy.com", StringComparison.OrdinalIgnoreCase))
            ? address
            : null;

    // Both end up in addresses the app opens.
    [GeneratedRegex(@"^[A-Za-z0-9._]+\z")]
    public static partial Regex Username();

    [GeneratedRegex(@"^[A-Za-z0-9_-]+\z")]
    public static partial Regex Code();
}
