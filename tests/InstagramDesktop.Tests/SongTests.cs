using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Tests;

public sealed class SongTests
{
    private const string Track = """
        {"audio_cluster_id":"700","audio_asset_id":"701","title":"Song","display_artist":"Singer","ig_username":null,"cover_artwork_uri":"https://a.cdninstagram.com/cover",
        "duration_in_ms":185400,"web_30s_preview_download_url":"https://a.fbcdn.net/sample","progressive_download_url":"https://a.fbcdn.net/whole"}
        """;

    private const string Sound = """
        {"audio_asset_id":900,"original_audio_title":"Rain on the roof","duration_in_ms":15000,"progressive_download_url":"https://a.fbcdn.net/rain","should_mute_audio":false,
        "ig_artist":{"pk":"7","username":"some.one","profile_pic_url":"https://a.cdninstagram.com/face"},"consumption_info":{"is_bookmarked":true},"formatted_clips_media_count":"12 reels"}
        """;

    private static string Reel(string id, string extra = "") =>
        $$$"""{"media":{"pk":"{{{id}}}","code":"A{{{id}}}","user":{"username":"some.one"},"image_versions2":{"candidates":[{"url":"https://a.cdninstagram.com/p","width":9,"height":16}]}{{{extra}}}}}""";

    private static string Page(string items, string metadata, string paging, string isRestricted = "false") => $$"""
        {"items":[{{items}}],"metadata":{{metadata}},"formatted_media_count":"3.5K reels","is_music_page_restricted":{{isRestricted}},"paging_info":{{paging}}}
        """.ReplaceLineEndings("");

    [Fact]
    public void ReadsASongAndTheReelsThatUseIt()
    {
        var text = Page(
            Reel("1") + "," + Reel("2"),
            $$$"""{"music_info":{"music_asset_info":{{{Track}}},"music_consumption_info":{"is_bookmarked":true,"ig_artist":{"username":"the.singer"},"formatted_clips_media_count":"3K reels"}},"original_sound_info":null}""",
            """{"max_id":"more","more_available":true}""");

        var page = SongParser.ParsePage(text);
        var song = page.Song!;
        Assert.Equal(("701", "700", "Song", "Singer", "the.singer"), (song.Id, song.GroupId, song.Title, song.Artist, song.Username));
        Assert.Equal(("https://a.cdninstagram.com/cover", "https://a.fbcdn.net/sample"), (song.Cover?.AbsoluteUri, song.Sound?.AbsoluteUri));
        Assert.Equal(("3.5K reels", true, false, false), (song.Reels, song.IsSaved, song.IsOriginal, page.IsRestricted));
        var reels = PostListParser.Parse(text);
        Assert.Equal(["1", "2"], reels.Items.Select(reel => reel.Id));
        Assert.Equal("more", reels.Next);
    }

    [Fact]
    public void ReadsSomeonesOwnSound()
    {
        var song = SongParser.ParsePage(Page("", $$$"""{"music_info":null,"original_sound_info":{{{Sound}}}}""", "{}")).Song!;

        Assert.Equal(("900", "900", "Rain on the roof", "some.one", "some.one"), (song.Id, song.GroupId, song.Title, song.Artist, song.Username));
        Assert.Equal(("https://a.cdninstagram.com/face", "https://a.fbcdn.net/rain"), (song.Cover?.AbsoluteUri, song.Sound?.AbsoluteUri));
        Assert.Equal((true, true), (song.IsSaved, song.IsOriginal));
    }

    [Fact]
    public void EndsWithAnEmptyPage()
    {
        var last = PostListParser.Parse(Page("", "{}", """{"max_id":"more","more_available":false}"""));

        Assert.Empty(last.Items);
        Assert.Null(last.Next);
    }

    [Theory]
    [InlineData("""{"is_music_page_restricted":true,"metadata":null}""", true)]
    [InlineData("""{"metadata":{"music_info":{"music_asset_info":{"title":"No number"}}}}""", false)]
    [InlineData("null", false)]
    public void SaysWhenThereIsNoSong(string text, bool isRestricted) => Assert.Equal(new SongPage(null, isRestricted), SongParser.ParsePage(text));

    [Theory]
    [InlineData("""{"music_info":{"music_asset_info":{"audio_cluster_id":"5"}}}""", "", false)]
    [InlineData("""{"original_sound_info":{"audio_asset_id":5,"ig_artist":null}}""", "Original audio", true)]
    [InlineData("""{"original_sound_info":{"audio_asset_id":5,"ig_artist":{"username":"../evil"},"should_mute_audio":true,"progressive_download_url":"https://a.fbcdn.net/x"}}""", "Original audio", true)]
    public void ReadsASongWithMissingParts(string metadata, string title, bool isOriginal)
    {
        var song = SongParser.ParsePage($$"""{"metadata":{{metadata}}}""").Song!;

        Assert.Equal(("5", title, "", "", isOriginal, false), (song.GroupId, song.Title, song.Username, song.Reels, song.IsOriginal, song.IsSaved));
        Assert.Null(song.Sound);
    }

    [Theory]
    [InlineData("""{"next_max_id":"more","more_available":true}""", "more")]
    [InlineData("""{"next_max_id":30,"more_available":true}""", "30")]
    [InlineData("""{"next_max_id":"more","more_available":false}""", null)]
    [InlineData("null", null)]
    public void ReadsSavedSongsAndSounds(string paging, string? next)
    {
        var saved = SongParser.ParseSaved($$$"""
            {"items":[{"track":{{{Track}}},"metadata":{"is_bookmarked":true,"formatted_clips_media_count":"3K reels"}},{"original_sound":{{{Sound}}}},{"track":null},{"other":{}}],"page_info":{{{paging}}}}
            """.ReplaceLineEndings(""));

        Assert.Equal(
            [("700", "Singer \u2022 3K reels \u2022 3:05", true, false), ("900", "some.one \u2022 12 reels \u2022 0:15", true, true)],
            saved.Items.Select(song => (song.GroupId, song.Details, song.IsSaved, song.IsOriginal)));
        Assert.Equal(next, saved.Next);
    }

    [Theory]
    [InlineData("""{"music_info":{"music_asset_info":{"audio_cluster_id":"700","title":"Song"}}}""", "700")]
    [InlineData("""{"music_info":null,"original_sound_info":{"audio_asset_id":900,"original_audio_title":"Original audio"}}""", "900")]
    [InlineData("""{"music_info":{"music_asset_info":{"audio_cluster_id":"../x","title":"Song"}}}""", "")]
    [InlineData("null", "")]
    public void KnowsTheSongOfAReel(string clip, string id) =>
        Assert.Equal(id, Assert.Single(PostListParser.Parse(Reel("1", $",\"clips_metadata\":{clip}")).Items).SongId);
}
