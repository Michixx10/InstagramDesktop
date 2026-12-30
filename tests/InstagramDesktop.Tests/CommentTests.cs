using System.Text.Json;
using InstagramDesktop.Core.Integration;

namespace InstagramDesktop.Tests;

public sealed class CommentTests
{
    private static string Node(string id, string extra = "", string text = "Nice @friend", string username = "some.one") =>
        """{"node":{"pk":"ID","text":"TEXT","created_at":1700000000,"comment_like_count":4,"child_comment_count":2,"user":{"username":"NAME","is_verified":true,"profile_pic_url":"https://scontent.cdninstagram.com/me"}EXTRA}}"""
            .Replace("ID", id).Replace("TEXT", text).Replace("NAME", username).Replace("EXTRA", extra);

    private static string Page(bool hasMore, params string[] nodes) =>
        "{\"data\":{\"comments_media\":{\"comments_connection\":{\"edges\":[" + string.Join(",", nodes)
        + "],\"page_info\":{\"end_cursor\":\"C1\",\"has_next_page\":" + (hasMore ? "true" : "false") + "}}}}}";

    [Fact]
    public void ReadsComments()
    {
        var batch = CommentParser.Parse(Page(true, Node("1")));

        var comment = Assert.Single(batch.Comments);
        Assert.Equal(("1", "some.one", true, "Nice @friend", 4L, 2L), (comment.Id, comment.Username, comment.IsVerified, comment.Text, comment.Likes, comment.Replies));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000), comment.WrittenAt);
        Assert.Equal("https://scontent.cdninstagram.com/me", comment.Avatar!.ToString());
        Assert.Equal("C1", batch.Next);
    }

    [Fact]
    public void KnowsPinnedComments() => Assert.Equal(
        [true, false], CommentParser.Parse(Page(false, Node("1", ",\"is_pinned\":true"), Node("2", ",\"is_pinned\":false"))).Comments.Select(comment => comment.IsPinned));

    [Fact]
    public void FindsCommentsDeepInsideThePageItself()
    {
        var batch = CommentParser.Parse($"{{\"require\":[[\"x\",null,[{{\"result\":{Page(false, Node("1"))}}}]]]}}");

        Assert.Equal((1, null), (batch.Comments.Count, batch.Next));
    }

    [Fact]
    public void SkipsHiddenAndIncompleteComments()
    {
        var batch = CommentParser.Parse(Page(
            false,
            Node("1", ",\"is_covered\":true"),
            Node("2", text: ""),
            Node("3", username: "../evil"),
            Node(""),
            Node("5", ",\"giphy_media_info\":{}", text: "")));

        Assert.Equal(["Sent a GIF"], batch.Comments.Select(comment => comment.Text));
    }

    [Fact]
    public void ReadsGifsAndKnowsAboutPhotos()
    {
        var comments = CommentParser.Parse(Page(
            false,
            Node("1", ",\"giphy_media_info\":{\"first_party_cdn_proxied_images\":{\"fixed_height\":{\"url\":\"https://external.fbsbx.com/a.gif\"}}}", text: ""),
            Node("2", ",\"giphy_media_info\":{\"images\":{\"fixed_height\":{\"url\":\"https://evil.example/a.gif\"}}}", text: ""),
            Node("3", ",\"giphy_media_info\":null,\"media_comment_info\":{}", text: ""),
            Node("4", ",\"media_comment_info\":null"))).Comments;

        Assert.Equal(["", "Sent a GIF", "", "Nice @friend"], comments.Select(comment => comment.Text));
        Assert.Equal(["https://external.fbsbx.com/a.gif", null, null, null], comments.Select(comment => comment.Gif?.ToString()));
        Assert.Equal([false, false, true, false], comments.Select(comment => comment.HasPhoto));
    }

    [Fact]
    public void KnowsWhichCommentsHaveATranslation()
    {
        var comments = CommentParser.Parse(Page(false, Node("1", ",\"has_translation\":true"), Node("2", ",\"has_translation\":null"), Node("3"))).Comments;

        Assert.Equal([true, false, false], comments.Select(comment => comment.HasTranslation));
    }

    [Fact]
    public void ReadsATranslation()
    {
        Assert.Equal("Hello\n@friend", CommentParser.ParseTranslation("""{"data":{"xdt_api__v1__comment_translate":{"translation":"Hello\n@friend"}}}"""));
        Assert.Throws<JsonException>(() => CommentParser.ParseTranslation("""{"data":{"xdt_api__v1__comment_translate":{"translation":" "}}}"""));
        Assert.Throws<JsonException>(() => CommentParser.ParseTranslation("""{"data":{"xdt_api__v1__comment_translate":null}}"""));
    }

    [Fact]
    public void TellsNoCommentsFromNoAnswer()
    {
        Assert.True(CommentParser.Parse(Page(false)).HasList);
        Assert.False(CommentParser.Parse("""{"data":{"comments_media":null}}""").HasList);
    }

    [Theory]
    [InlineData("""{"data":{"ok":1}}""", true)]
    [InlineData("""{"data":null,"errors":[{"message":"no"}]}""", false)]
    [InlineData("""{"data":{"ok":1},"errors":[{"message":"no"}]}""", false)]
    [InlineData("<html>", false)]
    [InlineData("", false)]
    public void KnowsWhetherAnActionWasAccepted(string answer, bool expected) => Assert.Equal(expected, CommentParser.WasAccepted(answer));

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "View 1 reply")]
    [InlineData(1200, "View 1,200 replies")]
    public void CountsReplies(long replies, string expected) => Assert.Equal(expected, FeedText.Replies(replies));
}
