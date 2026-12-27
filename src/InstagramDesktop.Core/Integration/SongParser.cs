using System.Text.Json;
using InstagramDesktop.Core.Models;
using static InstagramDesktop.Core.Integration.InstagramJson;

namespace InstagramDesktop.Core.Integration;

/// <summary>Reads songs and people's own sounds: the page of one, and those that the user has saved.</summary>
public static class SongParser
{
    /// <summary>Reads what the page of a song says about the song. <see cref="PostListParser"/> reads the reels on it.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static SongPage ParsePage(string text)
    {
        var page = new SongPage(null, IsRestricted: false);
        ForEachDocument(text, document =>
        {
            var music = Get(document, "metadata", "music_info");
            var song = ToSong(Get(music, "music_asset_info"), Get(music, "music_consumption_info")) ?? ToSound(Get(document, "metadata", "original_sound_info"));
            if (Text(document, "formatted_media_count") is { Length: > 0 } reels)
            {
                song = song is null ? null : song with { Reels = reels };
            }

            page = new SongPage(song ?? page.Song, page.IsRestricted || IsTrue(document, "is_music_page_restricted"));
        });
        return page;
    }

    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static Batch<Song> ParseSaved(string text)
    {
        var songs = new List<Song>();
        string? next = null;
        ForEachDocument(text, document =>
        {
            songs.AddRange(Items(document, "items")
                .Select(item => ToSong(Get(item, "track"), Get(item, "metadata")) ?? ToSound(Get(item, "original_sound")))
                .OfType<Song>()
                .Select(song => song with { IsSaved = true }));
            next = IsTrue(document, "page_info", "more_available") && Get(document, "page_info", "next_max_id")?.ToString() is { Length: > 0 } cursor ? cursor : null;
        });
        return new Batch<Song>(songs, next);
    }

    /// <summary>Published music, or null if there is none or it has no page.</summary>
    /// <param name="use">What Instagram says about its use.</param>
    private static Song? ToSong(JsonElement? track, JsonElement? use) => LongId(track, "audio_cluster_id") is { Length: > 0 } id
        ? new Song(
            LongId(track, "audio_asset_id"),
            id,
            Text(track, "title"),
            Text(track, "display_artist"),
            Address(track, "cover_artwork_uri") ?? Address(track, "cover_artwork_thumbnail_uri"),
            Address(track, "web_30s_preview_download_url") ?? Address(track, "progressive_download_url"),
            Start: 0,
            Search: "")
        {
            Reels = Text(use, "formatted_clips_media_count"),
            Seconds = LongNumber(track, "duration_in_ms") / 1000d,
            IsSaved = IsTrue(use, "is_bookmarked"),
            Username = ToUsername(track, "ig_username") is { Length: > 0 } username ? username : ToUsername(use, "ig_artist", "username"),
        }
        : null;

    /// <summary>Someone's own sound, or null if there is none.</summary>
    private static Song? ToSound(JsonElement? sound) => LongId(sound, "audio_asset_id") is { Length: > 0 } id
        ? new Song(
            id,
            id,
            Text(sound, "original_audio_title") is { Length: > 0 } title ? title : "Original audio",
            Text(sound, "ig_artist", "username"),
            Address(sound, "ig_artist", "profile_pic_url"),
            IsTrue(sound, "should_mute_audio") ? null : Address(sound, "progressive_download_url"),
            Start: 0,
            Search: "")
        {
            Reels = Text(sound, "formatted_clips_media_count"),
            Seconds = LongNumber(sound, "duration_in_ms") / 1000d,
            IsSaved = IsTrue(sound, "consumption_info", "is_bookmarked"),
            IsOriginal = true,
            Username = ToUsername(sound, "ig_artist", "username"),
        }
        : null;

    private static string ToUsername(JsonElement? element, params ReadOnlySpan<string> path) => Text(element, path) is var name && Username().IsMatch(name) ? name : "";
}
