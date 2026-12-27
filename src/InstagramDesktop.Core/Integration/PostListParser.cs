using System.Text.Json;
using InstagramDesktop.Core.Models;
using static InstagramDesktop.Core.Integration.InstagramJson;

namespace InstagramDesktop.Core.Integration;

/// <summary>Reads any list of posts: explore, reels, saved, tagged, hashtags. They differ in how deep the posts sit, but not in the posts.</summary>
public static class PostListParser
{
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static Batch<FeedPost> Parse(string text)
    {
        var posts = new List<FeedPost>();
        var known = new HashSet<string>();
        string? next = null;
        ForEachDocument(text, document => Walk(document, element =>
        {
            next ??= NextPage(element);
            if (ToPost(element) is not { } post)
            {
                return false;
            }

            if (known.Add(post.Id))
            {
                posts.Add(post);
            }

            return true;
        }));
        return new Batch<FeedPost>(posts, next);
    }

    /// <summary>Where the next page starts, or null if this object does not say or there is none.</summary>
    internal static string? NextPage(JsonElement element)
    {
        var next = IsTrue(element, "page_info", "has_next_page") ? Text(element, "page_info", "end_cursor")
            : IsTrue(element, "more_available") || IsTrue(element, "has_more") ? Text(element, "next_max_id") is { Length: > 0 } id ? id : Text(element, "max_id")
            : IsTrue(element, "repost_more_available") ? Text(element, "repost_next_max_id")
            : "";
        return next.Length > 0 ? next : null;
    }
}
