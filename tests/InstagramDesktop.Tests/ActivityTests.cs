using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Tests;

public sealed class ActivityTests
{
    [Fact]
    public void ReadsNotificationsInTheirSections()
    {
        var batch = ActivityParser.Parse("""
            {"data":{"xdt_activity_inbox":{"partition":{"time_bucket":{"headers":["Today","Earlier"],"indices":[0,2]}},
            "new_stories":[{"pk":"1","args":{"rich_text":"{friend|000000|1|user?id=2} liked your photo.","timestamp":5.5,"media":{"shortcode":"Abc"}}}],
            "old_stories":[
            {"pk":"2","args":{"rich_text":"{friend|000000|1|user?id=2} followed you.","profile_name":"friend","inline_follow":{"user_info":{"id":"2","username":"friend"}}}},
            {"pk":"3","args":{"text":""}},
            {"pk":"4","args":{"text":"Something old"}}]}}}
            """.ReplaceLineEndings(""));

        Assert.Equal([("1", "Today", "/p/Abc/"), ("2", "Today", "/friend/"), ("4", "Earlier", "")], batch.Items.Select(item => (item.Id, item.Section, item.Path)));
        Assert.Equal([true, false, false], batch.Items.Select(item => item.IsNew));
        Assert.Equal("friend liked your photo.", batch.Items[0].Text);
        Assert.Equal(["friend"], batch.Items[0].Bold);
        Assert.Equal((null, "friend"), (batch.Items[0].Follower?.Username, batch.Items[1].Follower?.Username));
    }

    [Theory]
    [InlineData("comments_on_post", "friend commented: See: a lake", "friend commented", "See: a lake")]
    [InlineData("story_like", "friend liked your story.", "friend liked your story.", "")]
    [InlineData("instagram_news", "New: a feature", "New: a feature", "")]
    public void TellsWhatSomeoneWroteFromTheRest(string name, string text, string summary, string quote)
    {
        var item = ActivityParser.Parse($$$"""{"data":{"xdt_activity_inbox":{"old_stories":[{"pk":"1","notif_name":"{{{name}}}","args":{"text":"{{{text}}}"}}]} } }""").Items.Single();
        Assert.Equal((summary, quote), (item.Summary, item.Quote));
    }

    [Theory]
    [InlineData("story_like", ActivityKind.Like)]
    [InlineData("comment_like", ActivityKind.Like)]
    [InlineData("mentioned_comment", ActivityKind.Comment)]
    [InlineData("usertag", ActivityKind.Comment)]
    [InlineData("user_followed", ActivityKind.Follower)]
    [InlineData("private_user_follow_request", ActivityKind.FollowRequest)]
    [InlineData("follow_suggestion", ActivityKind.Other)]
    [InlineData("instagram_news", ActivityKind.Other)]
    [InlineData("", ActivityKind.Other)]
    public void KnowsWhatKindItIs(string name, ActivityKind kind)
    {
        var item = ActivityParser.Parse($$$"""{"data":{"xdt_activity_inbox":{"old_stories":[{"pk":"1","notif_name":"{{{name}}}","args":{"text":"Something"}}]} } }""").Items.Single();
        Assert.Equal(kind, item.Kind);
        Assert.Equal(kind != ActivityKind.Other, new AppSettings().Shows(item.Kind));
        Assert.Equal(kind is ActivityKind.Comment, new AppSettings { ShowsLikes = false, ShowsFollowers = false }.Shows(item.Kind));
    }

    [Theory]
    [InlineData("story_fullscreen?reel_id=archiveDay%3A17&feeditem_id=123_9&more=True", "/stories/in/archiveDay:17/123/")]
    [InlineData("story_fullscreen?feeditem_id=123_9&reel_id=9", "/stories/in/9/123/")]
    [InlineData("story_fullscreen?reel_id=../x&feeditem_id=123", "/p/Abc/")]
    [InlineData("comments_v2?media_id=5", "/p/Abc/")]
    public void KnowsWhereItLeads(string destination, string path) => Assert.Equal(
        path,
        ActivityParser.Parse($$$"""{"data":{"xdt_activity_inbox":{"old_stories":[{"pk":"1","args":{"text":"x","destination":"{{{destination}}}","media":{"shortcode":"Abc"} } }]} } }""").Items.Single().Path);

    [Fact]
    public void ReadsFollowRequests() => Assert.Equal(
        ["friend"], ActivityParser.Parse("""{"data":{"xdt_api__v1__friendships__pending":{"users":[{"id":"2","username":"friend"},{"id":"3","username":"../x"}]}}}""").Requests.Select(person => person.Username));

    [Fact]
    public void ReadsAListOfPeople()
    {
        var batch = PeopleParser.Parse("""
            {"heading":{"facepile":{"users":[{"id":"9","username":"only.a.picture"}]}},"users":[{"pk":"2","username":"friend","full_name":"A Friend","social_context":"Followed by x"},{"pk":"2","username":"friend"}],"next_max_id":"n","has_more":true}
            """);

        Assert.Equal([("2", "A Friend • Followed by x")], batch.Items.Select(person => (person.Id, person.Details)));
        Assert.Equal("n", batch.Next);
    }

    [Fact]
    public void ReadsWhoLikedAStoryAndWhoOnlySawIt()
    {
        var batch = PeopleParser.ParseViewers("""
            {"users":[{"pk":"2","username":"first"},{"pk":"3","username":"fan"}],
            "viewers":[{"has_liked":false,"user":{"pk":"2","username":"first"}},{"has_liked":true,"user":{"pk":"3","username":"fan"}}],
            "next_max_id":"n","updated_media":{"user":{"pk":"1","username":"me"}}}
            """);

        Assert.Equal([("fan", true), ("first", false)], batch.Items.Select(person => (person.Username, person.HasLiked)));
        Assert.Equal("n", batch.Next);
    }

    [Fact]
    public void ReadsWhatTheSearchFinds()
    {
        var hits = PeopleParser.ParseSearch("""
            {"list":[{"user":{"pk":"2","username":"friend"}},{"hashtag":{"name":"sun set","id":5}},{"keyword":{"name":"cats & dogs"}},{"place":{"location":{"facebook_places_id":77,"name":"Old Mill"}}},{"user":{"pk":"2","username":"friend"}}]}
            """);

        Assert.Equal(["/friend/", "/explore/tags/sun%20set/", "/explore/search/keyword/?q=cats%20%26%20dogs", "/explore/locations/77/"], hits.Select(hit => hit.Key));
    }

    [Theory]
    [InlineData("😂", true)]
    [InlineData("👍🏽❤️", true)]
    [InlineData("ok 👍", false)]
    [InlineData("7", false)]
    [InlineData("", false)]
    public void KnowsMessagesThatAreOnlyEmojis(string text, bool isFew) => Assert.Equal(isFew, FeedText.IsFewEmojis(text));

    [Theory]
    [InlineData("https://www.instagram.com/p/Abc/?x=1", "/p/Abc/?x=1")]
    [InlineData("https://instagram.com/", "/")]
    [InlineData("http://www.instagram.com/", null)]
    [InlineData("https://www.facebook.com/friend/", null)]
    [InlineData("https://l.instagram.com/?u=x", null)]
    [InlineData("https://instagram.com.example.com/", null)]
    public void KnowsInstagramsOwnPages(string address, string? path) => Assert.Equal(path, InstagramSite.PathOf(new Uri(address)));

    [Theory]
    [InlineData("https://www.instagram.com/reel/Ab-1_x/?igsh=MzRl==", "/reel/Ab-1_x/?igsh=MzRl==")]
    [InlineData("  instagram.com/some.one ", "/some.one")]
    [InlineData("HTTP://M.Instagram.com/p/Abc/", "/p/Abc/")]
    [InlineData("Look at this (https://instagram.com/p/Abc/), it is great", "/p/Abc/")]
    [InlineData("It is on https://www.instagram.com/some.one.", "/some.one")]
    [InlineData("https://www.instagram.com", "/")]
    [InlineData("https://www.instagram.com/p/Abc/#top", "/p/Abc/")]
    [InlineData("https://example.com/https://www.instagram.com/p/Abc/", null)]
    [InlineData("https://instagram.com.example.com/p/Abc/", null)]
    [InlineData("https://www.instagram.com@example.com/p/Abc/", null)]
    [InlineData("https://notinstagram.com/p/Abc/", null)]
    [InlineData("https://l.instagram.com/?u=https%3A%2F%2Fexample.com", null)]
    [InlineData("someone@instagram.com", null)]
    [InlineData("cats", null)]
    [InlineData("", null)]
    public void FindsALinkInWords(string words, string? path) => Assert.Equal(path, InstagramSite.LinkIn(words));

    [Fact]
    public void EscapesTheNumberOfACall() => Assert.Equal("/call/?has_video=true&ig_thread_id=a%26b", InstagramSite.CallPath("a&b", withVideo: true));
}
