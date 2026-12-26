using System.Text.Json;
using InstagramDesktop.Core.Models;
using static InstagramDesktop.Core.Integration.InstagramJson;

namespace InstagramDesktop.Core.Integration;

/// <summary>Reads what only the user can see: collections of saved posts, the archive of old stories and a new repost.</summary>
public static class OwnParser
{
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static Batch<PostCollection> ParseCollections(string text)
    {
        var found = new List<PostCollection>();
        string? next = null;
        ForEachDocument(text, document =>
        {
            var list = Get(document, "data", "viewer", "media_collections");
            foreach (var node in Items(list, "edges").Select(edge => Get(edge, "node")))
            {
                // "All posts" is in the list too, but it has no number that posts can be added to.
                var (id, name) = (Text(node, "collection_id"), Text(node, "collection_name"));
                if (id.Length > 0 && id.All(char.IsAsciiDigit) && name.Length > 0)
                {
                    found.Add(new PostCollection(id, name, ToMedia(Get(node, "cover_media"))?.Image));
                }
            }

            next ??= IsTrue(list, "page_info", "has_next_page") && Text(list, "page_info", "end_cursor") is { Length: > 0 } cursor ? cursor : null;
        });
        return new Batch<PostCollection>(found, next);
    }

    /// <summary>What Instagram calls the repost it has just made, or empty if the answer does not say.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static string ParseRepostId(string text)
    {
        var id = "";
        ForEachDocument(text, document => id = Text(document, "data", "xdt_create_media_note_v2", "id") is { Length: > 0 } found ? found : id);
        return id;
    }

    /// <summary>The names of the days that have stories, newest first.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static Batch<string> ParseArchiveDays(string text)
    {
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        return new Batch<string>(
            [.. Items(root, "items").Select(day => Text(day, "id")).Where(id => id.StartsWith("archiveDay:", StringComparison.Ordinal))],
            IsTrue(root, "more_available") && Text(root, "max_id") is { Length: > 0 } next ? next : null);
    }
}
