using System.Text.Json;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Tests;

public sealed class FeedTests
{
    private const string Cdn = "https://scontent.cdninstagram.com/";

    private static string Image(int width, int height, string name) =>
        $$"""{"url":"{{Cdn}}{{name}}","width":{{width}},"height":{{height}}}""";

    private static string Media(string id, string extra = "", string username = "some.one", string code = "Ab_-1") => $$"""
        {"pk":"{{id}}","code":"{{code}}","taken_at":1700000000,"like_count":1234,"comment_count":5,"caption":{"text":"Hello"},
         "user":{"username":"{{username}}","profile_pic_url":"{{Cdn}}me.jpg","is_verified":true},
         "image_versions2":{"candidates":[{{Image(1080, 1350, "big")}},{{Image(940, 1175, "medium")}},{{Image(320, 400, "small")}},{{Image(900, 900, "square")}}]}
         {{extra}}}
        """;

    private static string Timeline(params string[] nodes) =>
        "{\"data\":{\"xdt_api__v1__feed__timeline__connection\":{\"edges\":["
        + string.Join(",", nodes.Select(node => $"{{\"node\":{node}}}"))
        + "],\"page_info\":{\"end_cursor\":\"C1\",\"has_next_page\":true}}}}";

    // The parser treats every line as its own document, as Instagram sends them.
    private static string OneLine(string json) => json.Replace("\r", "").Replace("\n", "");

    [Theory]
    [InlineData("""{"text":"Hola","pk":"55","has_translation":true}""", "55")]
    [InlineData("""{"text":"Hello","pk":"55","has_translation":null}""", "")]
    [InlineData("null", "")]
    public void KnowsWhichCaptionsHaveATranslation(string caption, string id)
    {
        var media = Media("1").Replace("""{"text":"Hello"}""", caption);

        Assert.Equal(id, FeedParser.Parse(OneLine(Timeline($"{{\"media\":{media}}}"))).Posts[0].TranslationId);
    }

    [Theory]
    [InlineData(",\"is_private\":true", true)]
    [InlineData(",\"is_private\":false", false)]
    [InlineData("", false)]
    public void KnowsWhichAuthorsArePrivate(string extra, bool isPrivate)
    {
        var media = Media("1").Replace("\"is_verified\":true", "\"is_verified\":true" + extra);

        Assert.Equal(isPrivate, FeedParser.Parse(OneLine(Timeline($"{{\"media\":{media}}}"))).Posts[0].IsAuthorPrivate);
    }

    [Fact]
    public void KnowsWhatFriendsDidWithAPost()
    {
        static string Item(string kind, string id, string more = "") =>
            $$"""{"floating_context_item_type":"{{kind}}","user":{"id":"{{id}}","username":"friend{{id}}","full_name":""}{{more}}}""";
        var items = string.Join(",",
            Item("LIKED_BY", "1"), Item("REPOSTED_BY", "2", ",\"media_note\":{\"text\":\"\"}"), Item("SOMETHING_NEW", "3"),
            Item("REPOSTED_BY", "1", ",\"media_note\":{\"id\":\"77\",\"text\":\"so true\"}"), Item("REPOSTED_BY", "4", ",\"media_note\":null"));
        var post = FeedParser.Parse(OneLine(Timeline($"{{\"media\":{Media("1", $",\"floating_context_items\":[{items}]")}}}"))).Posts[0];

        var people = FriendAction.ByPerson(post.Friends);

        Assert.Equal(["friend1", "friend2", "friend4"], people.Select(did => did[0].Person.Username));
        Assert.Equal([FriendActionKind.Reposted, FriendActionKind.Liked], people[0].Select(action => action.Kind));
        Assert.Equal(("so true", "77"), (people[0][0].Words, people[0][0].Id));
    }

    [Fact]
    public void KnowsWhoReactedToARepost()
    {
        static string Reaction(string type, string id, string emoji) =>
            $$"""{"reaction_type":"{{type}}","emoji":"{{emoji}}","user":{"id":"{{id}}","username":"friend{{id}}","full_name":""} }""";
        var reactions = string.Join(",", Reaction("NOTE_LIKE", "1", "❤️"), Reaction("NOTE_ON_NOTE", "2", "❤️"), Reaction("SOMETHING_NEW", "3", "😂"), Reaction("SOMETHING_NEW", "4", ""));
        var item = $$"""{"floating_context_item_type":"REPOSTED_BY","user":{"id":"9","username":"me","full_name":""},"media_note":{"id":"77","text":"","viewer_has_liked":true,"reactions":[{{reactions}}]} }""";
        var post = FeedParser.Parse(OneLine(Timeline($"{{\"media\":{Media("1", $",\"floating_context_items\":[{item}]")}}}"))).Posts[0];

        Assert.True(post.Friends[0].IsLiked);
        Assert.Equal(
            [("friend1", "❤️", "Liked your repost"), ("friend2", "", "Also reposted this"), ("friend3", "😂", "Reacted to your repost")],
            post.Friends[0].Reactions.Select(reaction => (reaction.Person.Username, reaction.Emoji, reaction.Text)));
    }

    [Theory]
    [InlineData("""{"data":{"xdt_create_media_note_v2":{"id":"77","media_id":"1","text":""}}}""", "77")]
    [InlineData("""{"data":{"xdt_create_media_note_v2":null}}""", "")]
    public void KnowsWhatANewRepostIsCalled(string answer, string id) => Assert.Equal(id, OwnParser.ParseRepostId(answer));

    [Fact]
    public void ReadsAPhoto()
    {
        var batch = FeedParser.Parse(OneLine(Timeline($"{{\"media\":{Media("1")}}}")));

        var post = Assert.Single(batch.Posts);
        Assert.Equal(("1", "Ab_-1", "some.one", true, "", "Hello"), (post.Id, post.Code, post.Username, post.IsVerified, post.Note, post.Caption));
        Assert.Equal((1234L, 5L), (post.Likes, post.Comments));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000), post.TakenAt);
        var media = Assert.Single(post.Media);
        Assert.Equal(Cdn + "medium", media.Image.ToString());
        Assert.Equal(Cdn + "big", media.Largest.ToString());
        Assert.Null(media.Video);
        Assert.Equal(1.25, media.Ratio, 2);
        Assert.Equal("C1", batch.Next);
    }

    [Theory]
    [InlineData(",\"has_liked\":true", true)]
    [InlineData(",\"has_liked\":false", false)]
    [InlineData("", false)]
    public void KnowsWhatTheUserLiked(string extra, bool expected) =>
        Assert.Equal(expected, FeedParser.Parse(OneLine(Timeline($"{{\"media\":{Media("1", extra)}}}"))).Posts[0].IsLiked);

    [Fact]
    public void ReadsVideosCarouselsAndSuggestions()
    {
        var video = $",\"video_versions\":[{Image(480, 853, "v480")},{Image(720, 1280, "v720")}]";
        var slides = ",\"carousel_media\":[{\"image_versions2\":{\"candidates\":[" + Image(1080, 1080, "one") + "]}},"
            + "{\"id\":\"17_5\",\"image_versions2\":{\"candidates\":[" + Image(1080, 1080, "two") + "]}" + video + "}]";
        var batch = FeedParser.Parse(OneLine(Timeline(
            $"{{\"media\":{Media("1", video)}}}",
            $"{{\"media\":null,\"explore_story\":{{\"media\":{Media("2", slides)}}}}}")));

        Assert.Equal(Cdn + "v720", batch.Posts[0].Media[0].Video!.ToString());
        Assert.Equal("Suggested for you", batch.Posts[1].Note);
        Assert.Equal([null, Cdn + "v720"], batch.Posts[1].Media.Select(media => media.Video?.ToString()));
        Assert.Equal([Cdn + "one", Cdn + "v720"], batch.Posts[1].Media.Select(media => media.Largest.ToString()));
        Assert.Equal(["", "17_5"], batch.Posts[1].Media.Select(media => media.Id));
    }

    [Fact]
    public void SkipsWhatItCannotShow()
    {
        var batch = FeedParser.Parse(OneLine(Timeline(
            $"{{\"ad\":{{\"items\":[{Media("5")}]}}}}",
            "{\"suggested_users\":{}}",
            "null",
            $"{{\"media\":{Media("2", username: "../evil")}}}",
            $"{{\"media\":{Media("3", code: "a/b")}}}",
            $"{{\"media\":{Media("4").Replace(Cdn, "https://cdninstagram.com.evil.example/")}}}",
            $"{{\"media\":{Media("99")}}}")));

        Assert.Equal(["99"], batch.Posts.Select(post => post.Id));
    }

    [Fact]
    public void HidesLikesWhenTheAuthorDoes()
    {
        var batch = FeedParser.Parse(OneLine(Timeline($"{{\"media\":{Media("1", ",\"like_and_view_counts_disabled\":true")}}}")));

        Assert.Null(batch.Posts[0].Likes);
    }

    [Fact]
    public void ShowsLiveVideosFirst()
    {
        var stories = FeedParser.Parse("""{"data":{"xdt_api__v1__feed__reels_tray":{"tray":[{"user":{"id":"2","username":"friend"}}],"broadcasts":[{"broadcast_owner":{"pk":"3","username":"singer"}}]}}}""").Stories;

        Assert.Equal([("singer is live", "/singer/live/", ""), ("friend, story", "/stories/friend/", "2")], stories.Select(story => (story.Description, story.Path, story.ReelId)));
    }

    [Fact]
    public void FindsDataAnywhereInAnyLine()
    {
        const string stories = """{"require":[["x",[{"deep":{"xdt_api__v1__feed__reels_tray":{"tray":[{"seen":5,"latest_reel_media":9,"user":{"username":"new"}},{"seen":9,"latest_reel_media":9,"user":{"username":"old"}}]},"xdt_viewer":{"user":{"username":"old"}}}}]]]}""";
        var batch = FeedParser.Parse(stories + "\n" + OneLine(Timeline($"{{\"media\":{Media("1")}}}")) + "\n");

        Assert.Equal([("new", true), ("Your story", false)], batch.Stories.Select(story => (story.Label, story.HasUnseen)));
        Assert.Single(batch.Posts);
    }

    [Fact]
    public void KnowsTheAccountEvenWithoutAnOwnStory()
    {
        var batch = FeedParser.Parse("""{"data":{"xdt_api__v1__feed__reels_tray":{"tray":[{"user":{"id":"2","username":"friend"}}]},"xdt_viewer":{"user":{"username":"me","profile_pic_url":"https://a.cdninstagram.com/me.jpg"}}}}""");

        Assert.Equal(("me", "https://a.cdninstagram.com/me.jpg"), (batch.OwnUsername, batch.OwnPicture?.AbsoluteUri));
        Assert.DoesNotContain(batch.Stories, story => story.IsOwn);
    }

    [Fact]
    public void ReportsTextThatIsNotJson() => Assert.ThrowsAny<JsonException>(() => FeedParser.Parse("<html>"));

    [Theory]
    [InlineData(20, "now")]
    [InlineData(5 * 60, "5m")]
    [InlineData(8 * 3600, "8h")]
    [InlineData(3 * 86400, "3d")]
    [InlineData(15 * 86400, "2w")]
    [InlineData(-60, "now")]
    public void ShowsAge(int seconds, string expected)
    {
        var now = DateTimeOffset.UnixEpoch.AddYears(50);
        Assert.Equal(expected, FeedText.Age(now.AddSeconds(-seconds), now));
    }

    [Fact]
    public void ShowsCounts()
    {
        Assert.Equal(["", "", "1 like", "10,418 likes"], new long?[] { null, 0, 1, 10418 }.Select(FeedText.Likes));
        Assert.Equal(["", "View 1 comment", "View all 1,292 comments"], new long[] { 0, 1, 1292 }.Select(FeedText.Comments));
    }

    [Fact]
    public void FindsLinksInCaptions()
    {
        Assert.Equal(
            [("By ", null), ("@some.one", "/some.one/"), (". Mail a@b.com ", null), ("#東京", "/explore/tags/%E6%9D%B1%E4%BA%AC/"), ("!", null)],
            FeedText.Split("By @some.one. Mail a@b.com #東京!"));
        Assert.Empty(FeedText.Split(""));
    }
}
