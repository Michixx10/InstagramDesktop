using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Tests;

public class InstagramSiteTests
{
    [Theory]
    [InlineData("https://www.instagram.com/explore/", LinkTarget.InApp)]
    [InlineData("https://accountscenter.instagram.com/", LinkTarget.InApp)]
    [InlineData("https://www.facebook.com/login.php", LinkTarget.InApp)]
    [InlineData("about:blank", LinkTarget.InApp)]
    [InlineData("https://l.instagram.com/?u=https%3A%2F%2Fexample.com", LinkTarget.DefaultBrowser)]
    [InlineData("https://example.com/", LinkTarget.DefaultBrowser)]
    [InlineData("https://instagram.com.example.com/", LinkTarget.DefaultBrowser)]
    [InlineData("https://notinstagram.com/", LinkTarget.DefaultBrowser)]
    [InlineData("https://www.instagram.com@example.com/", LinkTarget.DefaultBrowser)]
    [InlineData("http://www.instagram.com/", LinkTarget.DefaultBrowser)]
    [InlineData("file:///C:/Windows/System32/calc.exe", LinkTarget.Blocked)]
    [InlineData("ms-settings:privacy", LinkTarget.Blocked)]
    [InlineData("javascript:alert(1)", LinkTarget.Blocked)]
    [InlineData("not an address", LinkTarget.Blocked)]
    public void Only_trusted_https_pages_stay_in_the_app(string address, LinkTarget expected) =>
        Assert.Equal(expected, InstagramSite.Classify(address));

    [Theory]
    [InlineData(SessionState.Starting, "/", true, SessionState.SignedIn)]
    [InlineData(SessionState.Starting, "/", false, SessionState.SignedOut)]
    [InlineData(SessionState.SigningIn, "/accounts/login/", false, SessionState.SigningIn)]
    [InlineData(SessionState.SigningIn, "/accounts/login/two_factor", true, SessionState.SigningIn)]
    [InlineData(SessionState.SigningIn, "/accounts/onetap/", true, SessionState.SignedIn)]
    [InlineData(SessionState.SigningIn, "/challenge/action/", true, SessionState.SecurityCheck)]
    [InlineData(SessionState.SignedIn, "/auth_platform/codeentry/", true, SessionState.SecurityCheck)]
    [InlineData(SessionState.SecurityCheck, "/", true, SessionState.SignedIn)]
    [InlineData(SessionState.SecurityCheck, "/accounts/login/", false, SessionState.SigningIn)]
    [InlineData(SessionState.SignedIn, "/accounts/login/", true, SessionState.SignedOut)]
    [InlineData(SessionState.SignedIn, "/", false, SessionState.SignedOut)]
    public void Session_state_follows_the_page_and_the_cookie(SessionState current, string path, bool hasCookie, SessionState expected) =>
        Assert.Equal(expected, InstagramSite.NextState(current, InstagramSite.Origin + path, hasCookie));

    [Theory]
    [InlineData("/some.one/", SitePage.Profile, "some.one")]
    [InlineData("/some.one", SitePage.Profile, "some.one")]
    [InlineData("/", SitePage.Other, "")]
    [InlineData("//", SitePage.Other, "")]
    [InlineData("/explore/", SitePage.Other, "")]
    [InlineData("/reels/", SitePage.Other, "")]
    [InlineData("/p/Ab-1_x/", SitePage.Post, "Ab-1_x")]
    [InlineData("/some.one/reel/Ab-1_x/?igsh=1", SitePage.Post, "Ab-1_x")]
    [InlineData("/reels/Ab-1_x/", SitePage.Post, "Ab-1_x")]
    [InlineData("/stories/some.one/123/", SitePage.Story, "some.one")]
    [InlineData("/stories/in/123/", SitePage.Story, "in")]
    [InlineData("/stories/in/archiveDay:17/123/", SitePage.StoryInReel, "archiveDay:17/123")]
    [InlineData("/stories/highlights/123/", SitePage.Highlight, "123")]
    [InlineData("/explore/tags/%E6%9D%B1%E4%BA%AC/", SitePage.Hashtag, "東京")]
    [InlineData("/explore/search/keyword/?q=blue+car", SitePage.Keyword, "blue car")]
    [InlineData("/explore/locations/42/old-mill/", SitePage.Location, "42")]
    [InlineData("/reels/audio/700/", SitePage.Song, "700")]
    [InlineData("/reels/audio/700/?igsh=1", SitePage.Song, "700")]
    [InlineData("/direct/t/17/", SitePage.Conversation, "17")]
    [InlineData("/direct/inbox/", SitePage.Other, "")]
    public void Paths_open_the_right_page(string path, SitePage kind, string value) => Assert.Equal((kind, value), InstagramSite.Page(path));

    [Theory]
    [InlineData("/p/Ab-1_x/?igsh=1&carousel_share_child_media_id=17_5&x=2", "17_5")]
    [InlineData("/p/Ab-1_x/", "")]
    public void KnowsWhichPictureOfAPostWasSent(string path, string id) => Assert.Equal(id, InstagramSite.SlideOf(path));

    [Fact]
    public void Combining_adapters_keeps_the_best_status()
    {
        FeatureCapability[] all =
        [
            new("home_feed", CapabilityStatus.Unsupported),
            new("reels", CapabilityStatus.Native),
            new("home_feed", CapabilityStatus.WebView),
            new("reels", CapabilityStatus.WebView),
        ];

        Assert.Equal(
            [new("home_feed", CapabilityStatus.WebView), new("reels", CapabilityStatus.Native)],
            Capabilities.Combine(all));
    }
}
