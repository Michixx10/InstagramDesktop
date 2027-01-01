using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Tests;

public sealed class SeenPostsTests
{
    private readonly SeenPosts _seen = new();

    [Fact]
    public void Writes_what_the_website_writes()
    {
        _seen.Add(Post("12", "9"), 1500);
        Assert.Equal("""[{"media_id":"12_9","media_pct":1,"time_info":{"10":1500,"25":1500,"50":1500,"75":1500},"version":24}]""", SeenPosts.Write(_seen.Times));
    }

    [Fact]
    public void Leaves_out_what_only_flew_past_or_has_no_known_author()
    {
        _seen.Add(Post("12", "9"), 249);
        _seen.Add(Post("13", ""), 1500);
        Assert.Equal(0, _seen.Count);
    }

    [Fact]
    public void Keeps_what_was_seen_while_instagram_was_told()
    {
        _seen.Add(Post("12", "9"), 1000);
        _seen.Add(Post("13", "9"), 1000);
        var told = _seen.Times;
        _seen.Add(Post("13", "9"), 500);
        _seen.Add(Post("14", "9"), 300);
        _seen.Remove(told);
        Assert.Equal(new Dictionary<string, long> { ["13_9"] = 1500, ["14_9"] = 300 }, _seen.Times);
    }

    [Fact]
    public void Puts_what_was_seen_last_and_keeps_the_order_otherwise()
    {
        _seen.Add(Post("12", "9"), 1000);
        _seen.Remove(_seen.Times);
        _seen.Remember(["14_9"]);
        Assert.Equal(["13", "15", "12", "14"], _seen.NewFirst([Post("12", "9"), Post("13", "9"), Post("14", "9"), Post("15", "9")]).Select(post => post.Id));
    }

    [Fact]
    public void Remembers_only_the_latest_ones_and_each_once()
    {
        _seen.Remember([.. Enumerable.Range(0, 350).Select(i => $"{i}_9")]);
        _seen.Remember(["349_9", "1000_9"]);
        Assert.Equal((300, "51_9", "1000_9"), (_seen.Known.Count, _seen.Known[0], _seen.Known[^1]));
    }

    private static FeedPost Post(string id, string author) => new(id, "abc", "friend", null, false, "", "", DateTimeOffset.UnixEpoch, 0, 0, []) { AuthorId = author };
}
