using InstagramDesktop.Core.Integration;

namespace InstagramDesktop.Tests;

public sealed class StoryTests
{
    private const string Picture = """ "image_versions2":{"candidates":[{"url":"https://scontent.cdninstagram.com/a.jpg","width":1080,"height":1920}]} """;

    private static string Reel(string item, string id = "\"highlight:5\"") => """
        {"reels":{"any":{"id":REEL,"title":"Trip","seen":0,"user":{"id":"7","pk":7,"username":"some.one"},"items":[ITEM]}}}
        """.Replace("REEL", id).Replace("ITEM", item).Replace("PICTURE", Picture).ReplaceLineEndings("");

    // In a web page, numbers this long are rounded. Deleting the rounded one would hit another story, or none.
    [Fact]
    public void TakesTheExactNumberOfAStory()
    {
        var reel = StoryParser.Parse(Reel("""{"pk":3000000000000000000,"id":"3000000000000000015_7","taken_at":1700000000,PICTURE}""")).Single();

        Assert.Equal(("highlight:5", "7", "Trip"), (reel.Id, reel.AuthorId, reel.Title));
        Assert.Equal("3000000000000000015", reel.Stories.Single().Id);
        Assert.Null(reel.Stories.Single().Seconds);
    }

    [Fact]
    public void NamesAReelAfterItsAuthorIfTheNumberIsNotText() =>
        Assert.Equal("7", StoryParser.Parse(Reel("""{"id":"1_7",PICTURE}""", id: "7")).Single().Id);

    [Fact]
    public void ReadsWhereStickersLead()
    {
        var story = StoryParser.Parse(Reel("""
            {"id":"1_7",PICTURE,
            "story_bloks_stickers":[{"x":0.1,"y":0.2,"width":0.3,"height":0.4,"bloks_sticker":{"sticker_data":{"ig_mention":{"username":"friend"}}}}],
            "story_hashtags":[{"hashtag":{"name":"a b"}}],
            "story_locations":[{"location":{"pk":42,"name":"Old Mill"}},{"location":{"name":"No number"}}],
            "story_link_stickers":[{"story_link":{"url":"https://l.instagram.com/?u=x","display_url":"example.com"}},{"story_link":{"url":"https://www.instagram.com/reels/"}},{"story_link":{"url":"file:///c:/x"}},{"story_link":{"url":"ms-settings:"}}],
            "story_feed_media":[{"media_code":"Abc"},{"media_code":"../x"}]}
            """)).Single().Stories.Single();

        Assert.Equal(
            [("@friend", "/friend/"), ("#a b", "/explore/tags/a%20b/"), ("Old Mill", "/explore/locations/42/"), ("example.com", "https://l.instagram.com/?u=x"), ("www.instagram.com", "/reels/"), ("See post", "/p/Abc/")],
            story.Links.Select(link => (link.Label, link.Address)));
        Assert.Equal((0.1, 0.2, 0.3, 0.4), (story.Links[0].X, story.Links[0].Y, story.Links[0].Width, story.Links[0].Height));
    }

    [Fact]
    public void ReadsTheSongOfAStory()
    {
        var story = StoryParser.Parse(Reel("""{"id":"1_7",PICTURE,"story_music_stickers":[{"music_asset_info":{"audio_cluster_id":"700","title":"Song","display_artist":"Singer"}}]}""")).Single().Stories.Single();

        Assert.Equal(("Song \u2022 Singer", "700"), (story.Sound, story.SongId));
    }

    [Theory]
    [InlineData(""" "can_reshare":true """, true)]
    [InlineData(""" "can_reshare":false,"can_viewer_reshare":true,"audience":null """, true)]
    [InlineData(""" "can_reshare":true,"can_viewer_reshare":true,"audience":"besties" """, false)]
    [InlineData(""" "can_reshare":null """, false)]
    public void KnowsWhichStoriesCanBeSentOn(string fields, bool canReshare) =>
        Assert.Equal(canReshare, StoryParser.Parse(Reel($$"""{"id":"1_7",PICTURE,{{fields}}}""")).Single().Stories.Single().CanReshare);

    [Fact]
    public void LeavesOutReelsWithoutStories() => Assert.Empty(StoryParser.Parse(Reel("")));

    [Fact]
    public void ReadsTheDaysOfTheArchive()
    {
        var days = OwnParser.ParseArchiveDays("""{"items":[{"id":"archiveDay:3"},{"id":"other"},{"id":"archiveDay:2"}],"more_available":true,"max_id":"m"}""");

        Assert.Equal(["archiveDay:3", "archiveDay:2"], days.Items);
        Assert.Equal("m", days.Next);
        Assert.Null(OwnParser.ParseArchiveDays("""{"items":[],"more_available":false,"max_id":"m"}""").Next);
    }

    [Fact]
    public void ReadsCollections()
    {
        var found = OwnParser.ParseCollections("""
            {"data":{"viewer":{"media_collections":{"edges":[
            {"node":{"collection_id":"ALL_MEDIA_AUTO_COLLECTION","collection_name":"All posts"}},
            {"node":{"collection_id":"12","collection_name":"Trips","cover_media":{"id":"1",PICTURE}}},
            {"node":{"collection_id":"13","collection_name":"Empty","cover_media":null}},
            {"node":{"collection_id":"14","collection_name":"No size","cover_media":{"id":"2","image_versions2":{"candidates":[{"url":"https://a.fbcdn.net/cover"}]}}}}],
            "page_info":{"has_next_page":true,"end_cursor":"c"}}}}}
            """.Replace("PICTURE", Picture).ReplaceLineEndings(""));

        Assert.Equal([("12", "Trips", true), ("13", "Empty", false), ("14", "No size", true)], found.Items.Select(collection => (collection.Id, collection.Name, collection.Cover is not null)));
        Assert.Equal("c", found.Next);
    }
}
