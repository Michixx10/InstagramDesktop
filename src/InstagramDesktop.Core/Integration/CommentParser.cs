using System.Text.Json;
using InstagramDesktop.Core.Models;
using static InstagramDesktop.Core.Integration.InstagramJson;

namespace InstagramDesktop.Core.Integration;

/// <summary>Reads the comments of a post, and the replies to a comment.</summary>
public static class CommentParser
{
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static CommentBatch Parse(string text)
    {
        var comments = new List<Comment>();
        string? next = null;
        var hasList = false;
        ForEachDocument(text, document => Walk(document, element =>
        {
            if (Get(element, "comments_connection") is { ValueKind: JsonValueKind.Object } list)
            {
                hasList = true;
                comments.AddRange(Items(list, "edges").Select(edge => ToComment(Get(edge, "node"))).OfType<Comment>());
                next = PostListParser.NextPage(list);
                return true;
            }

            if (Get(element, "child_comments") is { ValueKind: JsonValueKind.Array })
            {
                hasList = true;
                comments.AddRange(Items(element, "child_comments").Select(comment => ToComment(comment)).OfType<Comment>());
                next = IsTrue(element, "has_more_head_child_comments") ? Text(element, "next_min_child_cursor") : null;
                return true;
            }

            return false;
        }));
        return new CommentBatch(comments, next is { Length: > 0 } ? next : null, hasList);
    }

    /// <summary>Reads the translation of a caption or comment.</summary>
    /// <exception cref="JsonException">The text is not JSON, or holds no translation.</exception>
    public static string ParseTranslation(string text)
    {
        var translation = "";
        ForEachDocument(text, document => translation = Text(document, "data", "xdt_api__v1__comment_translate", "translation") is { Length: > 0 } found ? found : translation);
        return string.IsNullOrWhiteSpace(translation) ? throw new JsonException("No translation.") : translation;
    }

    /// <summary>Whether Instagram accepted an action such as a like. It answers with status 200 even if it did not.</summary>
    public static bool WasAccepted(string answer)
    {
        var (hasData, hasErrors) = (false, false);
        try
        {
            ForEachDocument(answer, document =>
            {
                hasData |= Get(document, "data") is not null;
                hasErrors |= Get(document, "errors") is not null;
            });
        }
        catch (JsonException)
        {
            return false;
        }

        return hasData && !hasErrors;
    }

    private static Comment? ToComment(JsonElement? node)
    {
        var id = Text(node, "pk");
        var username = Text(node, "user", "username");
        var gif = Address(node, "giphy_media_info", "first_party_cdn_proxied_images", "fixed_height", "url") ?? Address(node, "giphy_media_info", "images", "fixed_height", "url");
        var hasPhoto = Get(node, "media_comment_info") is not null;
        var text = Text(node, "text");
        if (text.Length == 0 && gif is null && Get(node, "giphy_media_info") is not null)
        {
            text = "Sent a GIF";
        }

        // Instagram hides covered comments, because they may be offensive.
        return id.Length == 0 || (text.Length == 0 && gif is null && !hasPhoto) || !Username().IsMatch(username) || IsTrue(node, "is_covered")
            ? null
            : new Comment(
                id,
                username,
                Address(node, "user", "profile_pic_url"),
                IsTrue(node, "user", "is_verified"),
                text,
                DateTimeOffset.FromUnixTimeSeconds(Number(node, "created_at") ?? 0),
                Number(node, "comment_like_count") ?? 0,
                Number(node, "child_comment_count") ?? 0,
                IsTrue(node, "has_liked_comment"))
            {
                Gif = gif,
                HasPhoto = hasPhoto,
                HasTranslation = IsTrue(node, "has_translation"),
                IsPinned = IsTrue(node, "is_pinned"),
            };
    }
}
