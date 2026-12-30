using System.Text.Json;
using InstagramDesktop.Core.Integration;

namespace InstagramDesktop.Tests;

public sealed class ScreenTests
{
    private const string Picture = @"https:\/\/x.cdninstagram.com\/1.jpg";

    private static string Screen(params string[] programs) => JsonSerializer.Serialize(programs);

    private static string Liked(string id, string code = "Abc", string kind = "clips", string picture = Picture) =>
        $"""(f4i, (dkc, "media_id", "media_code", "media_product_type", "media_type", "media_image_url", "accessibility_label"), (dkc, "{id}_7", "{code}", "{kind}", (ety, 2), "{picture}", "A \"nice\" (big) dog"))""";

    [Fact]
    public void ReadsLikedPostsWhateverTheFunctionsAreCalled()
    {
        var next = """(dmi, "com.instagram.privacy.activity_center.liked_next", (f4i, (dkc, "page_size", "cursor", "container_id"), (dkc, "9", "C1", (eud, 12345678901))), (e24, (ety, 1)))""";
        var batch = ScreenParser.ParseLikes(Screen($"(a, (b, {Liked("1")}, {Liked("2", kind: "feed")}))", $"(e2b, {next})", "(cut, \"off"));

        Assert.Equal([("1", "Abc", true, true), ("2", "Abc", false, true)], batch.Items.Select(post => (post.Id, post.Code, post.IsReel, post.IsLiked)));
        Assert.Equal(("https://x.cdninstagram.com/1.jpg", "A \"nice\" (big) dog"), (batch.Items[0].Media[0].Image.AbsoluteUri, batch.Items[0].Media[0].Description));

        var call = JsonSerializer.Deserialize<ScreenCall>(batch.Next!)!;
        Assert.Equal("com.instagram.privacy.activity_center.liked_next", call.Name);
        Assert.Equal("""{"page_size":"9","cursor":"C1","container_id":12345678901}""", JsonSerializer.Serialize(call.With));
    }

    [Fact]
    public void SkipsLikedPostsThatCouldLeadElsewhere() => Assert.Empty(ScreenParser.ParseLikes(Screen(
        Liked("x"), Liked("1", code: "../evil"), Liked("2", picture: "https://evil.example/1.jpg"))).Items);

    [Fact]
    public void EndsWithAPageThatHasNothing() =>
        Assert.Null(ScreenParser.ParseLikes(Screen("""(a, "com.instagram.next", (f, (d, "cursor"), (d, "C1")))""")).Next);

    [Fact]
    public void ReadsWrittenCommentsWithThePictureOfTheirPost()
    {
        static string Comment(string id, string text, string isOwn) =>
            $"""(m, (l, "comment_id", "comment_text", "comment_time", "post_author_username", "post_media_code", "user_created_this_comment"), (l, "{id}", "{text}", "3w", "some.one", "Abc", (t, {isOwn})))""";

        var post = $"""(m, (l, "post_author_username", "post_image_url", "post_media_code"), (l, "some.one", "{Picture}", "Abc"))""";
        var comments = ScreenParser.ParseComments(Screen($"(l, {post}, {Comment("1", "Two\\nlines", "true")}, {Comment("2", "Theirs", "false")}, {Comment("", "", "false")})")).Items;

        Assert.Equal(new("1", "Two\nlines", "3w", "some.one", new Uri("https://x.cdninstagram.com/1.jpg"), "Abc"), Assert.Single(comments));
    }

    [Fact]
    public void ReadsBlockedPeople()
    {
        static string Row(string id, string name) => $"""(m, (l, "username", "user_id", "is_verified", "secondary_text", "profile_pic_url"), (l, "{name}", "{id}", (t, true), "Some One", null))""";

        var person = Assert.Single(ScreenParser.ParsePeople(Screen($"(l, {Row("200", "some.one")}, {Row("300", "../evil")})", "(l)")).Items);

        Assert.Equal(("200", "some.one", "Some One", true), (person.Id, person.Username, person.FullName, person.IsVerified));
    }
}
