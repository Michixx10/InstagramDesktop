using System.Text.Json;
using InstagramDesktop.Core.Models;
using static InstagramDesktop.Core.Integration.InstagramJson;

namespace InstagramDesktop.Core.Integration;

/// <summary>Reads posts and stories from the JSON that instagram.com loads for its own home page.</summary>
public static class FeedParser
{
    private const string Timeline = "xdt_api__v1__feed__timeline__connection";
    private const string StoryTray = "xdt_api__v1__feed__reels_tray";
    private const string Viewer = "xdt_viewer";

    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static FeedBatch Parse(string text)
    {
        var posts = new List<FeedPost>();
        var stories = new List<StoryAuthor>();
        string? next = null;
        var ownName = "";
        Uri? ownPicture = null;

        ForEachDocument(text, Visit);
        return new FeedBatch(posts, [.. stories.Select(story => story with { IsOwn = story.Username == ownName })], next, ownName) { OwnPicture = ownPicture };

        // Where the data sits differs between the page and its later requests, but its name does not.
        void Visit(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray())
                {
                    Visit(item);
                }
            }
            else if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in element.EnumerateObject())
                {
                    switch (property.Name)
                    {
                        case Timeline:
                            posts.AddRange(Items(property.Value, "edges").Select(edge => ToFeedPost(Get(edge, "node"))).OfType<FeedPost>());
                            next = PostListParser.NextPage(property.Value) ?? next;
                            break;
                        case StoryTray:
                            stories.AddRange(Items(property.Value, "broadcasts").Select(ToLive).OfType<StoryAuthor>());
                            stories.AddRange(Items(property.Value, "tray").Select(ToStory).OfType<StoryAuthor>());
                            break;
                        case Viewer:
                            if (Text(property.Value, "user", "username") is var name && Username().IsMatch(name))
                            {
                                ownName = name;
                                ownPicture = Address(property.Value, "user", "profile_pic_url");
                            }

                            break;
                        default:
                            Visit(property.Value);
                            break;
                    }
                }
            }
        }
    }

    // Sponsored posts come as "ad" and are left out, because the app does not handle their links yet.
    private static FeedPost? ToFeedPost(JsonElement? node) =>
        Get(node, "media") is { } media ? ToPost(media) : ToPost(Get(node, "explore_story", "media"), "Suggested for you");

    private static StoryAuthor? ToLive(JsonElement item)
    {
        var owner = Get(item, "broadcast_owner");
        return Username().IsMatch(Text(owner, "username"))
            ? new StoryAuthor(Text(owner, "username"), Address(owner, "profile_pic_url"), HasUnseen: true) { Id = Id(owner), IsLive = true }
            : null;
    }

    private static StoryAuthor? ToStory(JsonElement item)
    {
        var username = Text(item, "user", "username");
        return Username().IsMatch(username)
            ? new StoryAuthor(username, Address(item, "user", "profile_pic_url"), Number(item, "latest_reel_media") > (Number(item, "seen") ?? 0)) { Id = Id(Get(item, "user")) }
            : null;
    }
}
