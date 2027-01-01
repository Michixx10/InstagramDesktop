using InstagramDesktop.Core.Integration;

namespace InstagramDesktop.Tests;

public sealed class ProfileTests
{
    private const string Cdn = "https://scontent.cdninstagram.com/";

    private static string Profile(string extra = "", string id = "7") => """
        {"data":{"user":{"id":"ID","username":"some.one","full_name":"Some One","follower_count":12345,"following_count":67,"media_count":890,
        "is_verified":true,"is_private":true,"biography":"Hi\n@friend","pronouns":["she","her"],"category":"Artist","should_show_category":true,
        "profile_pic_url":"CDN/small.jpg","hd_profile_pic_url_info":{"url":"CDN/big.jpg"},
        "bio_links":[{"url":"https://example.com/shop"},{"url":"javascript:alert(1)"},{"url":"file:///c:/x"}],
        "latest_reel_media":9,"reel_media_seen_timestamp":5EXTRA},"viewer":{"user":{"id":"1"}}}}
        """.ReplaceLineEndings("").Replace("CDN/", Cdn).Replace("ID", id).Replace("EXTRA", extra);

    private static string Friendship(bool following, bool followedBy, bool requested = false) =>
        $",\"friendship_status\":{{\"following\":{following},\"followed_by\":{followedBy},\"outgoing_request\":{requested}}}".Replace("True", "true").Replace("False", "false");

    [Fact]
    public void ReadsAProfile()
    {
        var batch = ProfileParser.Parse(Profile());

        var profile = batch.Profile!;
        Assert.Equal(("some.one", "Some One", "she/her", "Artist", "Hi\n@friend"), (profile.Username, profile.FullName, profile.Pronouns, profile.Category, profile.Biography));
        Assert.Equal((890L, 12345L, 67L), (profile.Posts, profile.Followers, profile.Following));
        Assert.Equal(Cdn + "big.jpg", profile.Avatar!.ToString());
        Assert.Equal((true, true, true), (profile.IsVerified, profile.HasStory, profile.HasUnseenStory));
        Assert.Null(batch.Highlights);
    }

    [Fact]
    public void KeepsOnlyOrdinaryWebsites() =>
        Assert.Equal(["https://example.com/shop"], ProfileParser.Parse(Profile()).Profile!.Links.Select(link => link.ToString()));

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    public void LocksPrivateProfilesTheUserDoesNotFollow(bool following, bool requested, bool isLocked)
    {
        var profile = ProfileParser.Parse(Profile(Friendship(following, followedBy: true, requested))).Profile!;

        Assert.Equal((following, requested, true, isLocked), (profile.IsFollowing, profile.HasRequested, profile.FollowsYou, profile.IsLocked));
    }

    [Fact]
    public void ShowsTheUsersOwnPrivateProfile()
    {
        var profile = ProfileParser.Parse(Profile(id: "1")).Profile!;

        Assert.Equal((true, false), (profile.IsOwn, profile.IsLocked));
    }

    [Theory]
    [InlineData("\"user\":{\"username\":\"some.one\"},\"taken_at\":1700000000", true)]
    [InlineData("\"user\":{\"username\":\"some.one\"}", false)]
    public void KnowsWhichPostsHaveToBeReadInFull(string facts, bool isWhole)
    {
        var post = Assert.Single(PostListParser.Parse(
            """{"media":{"pk":"1","code":"A1",FACTS,"product_type":"clips","image_versions2":{"candidates":[{"url":"CDN/p","width":9,"height":16}]}}}""".Replace("FACTS", facts).Replace("CDN/", Cdn)).Items);

        Assert.Equal(isWhole, post.IsWhole);
        Assert.False((post with { Username = "" }).IsWhole);
    }

    [Fact]
    public void ReadsHighlights()
    {
        var batch = ProfileParser.Parse("""{"data":{"highlights":{"edges":[{"node":{"id":"highlight:123","title":"Trip","cover_media":{"cropped_image_version":{"url":"CDN/cover"}}}},{"node":{"id":"highlight:1/../2","title":"Bad"}}]}}}""".Replace("CDN/", Cdn));

        var highlight = Assert.Single(batch.Highlights!);
        Assert.Equal(("123", "Trip", Cdn + "cover"), (highlight.Id, highlight.Label, highlight.Picture!.ToString()));
    }

    [Fact]
    public void ReadsPostsAndTheEndOfTheList()
    {
        const string node = """{"pk":"5","code":"Ab","taken_at":1700000000,"like_count":3,"timeline_pinned_user_ids":[7],"user":{"username":"some.one"},"image_versions2":{"candidates":[{"url":"CDN/photo","width":1080,"height":1440}]}}""";
        var batch = PostListParser.Parse("""{"data":{"xdt_api__v1__feed__user_timeline_graphql_connection":{"edges":[{"node":NODE},{"node":{"pk":"6"}}],"page_info":{"has_next_page":false}}}}""".Replace("NODE", node).Replace("CDN/", Cdn));

        var post = Assert.Single(batch.Items);
        Assert.Equal(("5", "Ab", "", true), (post.Id, post.Code, post.Note, post.IsPinned));
        Assert.Null(batch.Next);
    }

    [Theory]
    [InlineData("""{"audio_asset_start_time_in_ms":203000,"overlap_duration_in_ms":90000}""", 203d, 90d)]
    [InlineData("{}", 0d, 30d)]
    [InlineData("""{"should_mute_audio":true}""", null, null)]
    public void ReadsTheSongOfAPhoto(string part, double? start, double? seconds)
    {
        var post = Assert.Single(PostListParser.Parse(
            """{"items":[{"pk":"5","code":"Ab","user":{"username":"some.one"},"image_versions2":{"candidates":[{"url":"https://a.cdninstagram.com/p","width":3,"height":4}]},"music_metadata":{"music_info":{"music_asset_info":{"audio_cluster_id":"700","title":"Song","display_artist":"Singer","progressive_download_url":"https://a.fbcdn.net/whole"},"music_consumption_info":PART}}}]}""".Replace("PART", part)).Items);

        Assert.Equal((start, seconds), (post.Song?.Start, post.Song?.Seconds));
        Assert.Equal(start is null ? (null, null) : ("Song \u2022 Singer", "700"), (post.Song?.Name, post.Song?.Id));
    }

    [Theory]
    [InlineData("true", "more")]
    [InlineData("false", null)]
    public void ReadsWhetherThereAreMoreReposts(string hasMore, string? next) => Assert.Equal(next, PostListParser.Parse(
        """{"data":{"fetch__XDTUserDict":{"user_reposts_timeline":{"repost_grid_items":[],"repost_more_available":MORE,"repost_next_max_id":"more"}}}}""".Replace("MORE", hasMore)).Next);

    [Theory]
    [InlineData("""{"data":{"user":null}}""")]
    [InlineData("""{"data":{"user":{"username":"../evil","follower_count":1}}}""")]
    [InlineData("""{"errors":[{"message":"no"}],"data":null}""")]
    [InlineData("[1]")]
    public void IgnoresWhatIsNotAProfile(string text) => Assert.Null(ProfileParser.Parse(text).Profile);

    [Theory]
    [InlineData(0, "0")]
    [InlineData(9999, "9,999")]
    [InlineData(10_000, "10K")]
    [InlineData(12_345, "12.3K")]
    [InlineData(999_999, "999.9K")]
    [InlineData(1_000_000, "1M")]
    [InlineData(675_400_000, "675.4M")]
    [InlineData(1_290_000_000, "1.2B")]
    public void ShortensLargeNumbers(long number, string expected) => Assert.Equal(expected, FeedText.Count(number));
}
