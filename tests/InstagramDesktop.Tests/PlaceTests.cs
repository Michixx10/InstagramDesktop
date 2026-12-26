using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Tests;

public sealed class PlaceTests
{
    [Fact]
    public void ReadsPlacesAndLeavesOutIncompleteOnes()
    {
        const string Answer = """
            {"data":{"ig_place_search":{"meta_places":[
              {"id":"101","best_page_fbid":"202","name":"Blue Lake","subtitle":"Northern Hills","latitude":46.5,"longitude":12.1},
              {"id":"102","best_page_fbid":"0","name":"Old Mill","subtitle":null,"latitude":1,"longitude":2},
              {"id":"0","name":"Nowhere","latitude":1,"longitude":2},
              {"id":"103","name":"No position","latitude":null,"longitude":null}]}}}
            """;
        var places = PlaceParser.Parse(Answer.ReplaceLineEndings(" "));
        Assert.Equal([new Place("101", "202", "Blue Lake", "Northern Hills", 46.5, 12.1), new Place("102", "", "Old Mill", "", 1, 2)], places);
        Assert.Equal(["Blue Lake • Northern Hills", "Old Mill"], places.Select(place => place.Text));
    }
}
