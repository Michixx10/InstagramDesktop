using System.Text.Json;
using InstagramDesktop.Core.Models;
using static InstagramDesktop.Core.Integration.InstagramJson;

namespace InstagramDesktop.Core.Integration;

/// <summary>Reads lists of accounts and what the search finds.</summary>
public static class PeopleParser
{
    /// <summary>Reads any list of accounts, such as followers or who liked a post.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static Batch<Person> Parse(string text)
    {
        var people = new List<Person>();
        var known = new HashSet<string>();
        string? next = null;
        ForEachDocument(text, document => Walk(document, element =>
        {
            next ??= PostListParser.NextPage(element);
            if (ToPerson(element) is not { } person)
            {
                // Followers also come with pictures of a few people for a heading.
                return Get(element, "facepile") is not null;
            }

            if (known.Add(person.Id))
            {
                people.Add(person);
            }

            return true;
        }));
        return new Batch<Person>(people, next);
    }

    /// <summary>Reads who has seen a story. Those who liked it come first.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static Batch<Person> ParseViewers(string text)
    {
        using var document = JsonDocument.Parse(text);
        var viewers = Get(document.RootElement, "viewers") is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray().ToArray() : [];
        return new Batch<Person>(
            [.. viewers.Select(viewer => ToPerson(Get(viewer, "user")) is { } person ? person with { HasLiked = IsTrue(viewer, "has_liked") } : null).OfType<Person>().OrderByDescending(person => person.HasLiked)],
            Text(document.RootElement, "next_max_id") is { Length: > 0 } next ? next : null);
    }

    /// <summary>Reads what the search found or remembers, in Instagram's order.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static IReadOnlyList<SearchHit> ParseSearch(string text)
    {
        var hits = new List<SearchHit>();
        ForEachDocument(text, document => Walk(document, element =>
        {
            if (ToPerson(element) is { } person)
            {
                hits.Add(new SearchHit(person, null));
                return true;
            }

            if (ToTerm(element) is { } term)
            {
                hits.Add(new SearchHit(null, term));
                return true;
            }

            return false;
        }));
        return [.. hits.DistinctBy(hit => hit.Key)];
    }

    private static SearchTerm? ToTerm(JsonElement element)
    {
        if (Text(element, "hashtag", "name") is { Length: > 0 } tag)
        {
            return new SearchTerm(
                SearchTermKind.Hashtag, $"{LongNumber(Get(element, "hashtag"), "id")}", $"#{tag}", Text(element, "hashtag", "search_result_subtitle"), $"/explore/tags/{Uri.EscapeDataString(tag)}/");
        }

        if (Text(element, "keyword", "name") is { Length: > 0 } words)
        {
            return new SearchTerm(SearchTermKind.Words, "", words, "", $"/explore/search/keyword/?q={Uri.EscapeDataString(words)}");
        }

        return Get(element, "place", "location") is { } place && PlaceId(place) is { Length: > 0 } id
            ? new SearchTerm(SearchTermKind.Place, id, Text(place, "name"), Text(element, "place", "subtitle"), $"/explore/locations/{id}/")
            : null;
    }

    // Recent searches only have the number that Facebook uses for the place, which leads to the same page.
    private static string PlaceId(JsonElement place) => Id(place) is { Length: > 0 } id ? id
        : LongNumber(place, "facebook_places_id") is > 0 and var number ? $"{number}" : "";

    internal static Person? ToPerson(JsonElement? element)
    {
        var username = Text(element, "username");
        var id = Id(element);
        return id.Length == 0 || !Username().IsMatch(username) || Get(element, "code") is not null
            ? null
            : new Person(
                id,
                username,
                Text(element, "full_name"),
                Address(element, "profile_pic_url"),
                IsTrue(element, "is_verified"),
                Text(element, "search_social_context") is { Length: > 0 } context ? context : Text(element, "social_context"),
                Flag(element, "friendship_status", "following"),
                IsTrue(element, "friendship_status", "outgoing_request"));
    }
}
