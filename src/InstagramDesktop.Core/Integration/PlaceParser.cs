using System.Text.Json;
using InstagramDesktop.Core.Models;
using static InstagramDesktop.Core.Integration.InstagramJson;

namespace InstagramDesktop.Core.Integration;

/// <summary>Reads the places that a new post can name.</summary>
public static class PlaceParser
{
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static IReadOnlyList<Place> Parse(string text)
    {
        var places = new List<Place>();
        ForEachDocument(text, document => Walk(document, element =>
        {
            foreach (var place in Items(element, "meta_places"))
            {
                if (Text(place, "id") is { Length: > 1 } id && Text(place, "name") is { Length: > 0 } name
                    && Decimal(place, "latitude") is { } latitude && Decimal(place, "longitude") is { } longitude)
                {
                    places.Add(new Place(id, Text(place, "best_page_fbid") is { Length: > 1 } page ? page : "", name, Text(place, "subtitle"), latitude, longitude));
                }
            }

            return Get(element, "meta_places") is not null;
        }));
        return places;
    }
}
