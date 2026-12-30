using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Tests;

public sealed class MentionTests
{
    private static readonly Person[] People =
    [
        new("2", "anna.berg", "Anna Berg", null, false) { ContactId = "200" },
        new("3", "ben_h", "Élodie Holt", null, false) { ContactId = "300" },
        new("4", "annex", "", null, false),
    ];

    [Theory]
    [InlineData("Hi @an", 6, 3, "an")]
    [InlineData("@", 1, 0, "")]
    [InlineData("(@ben_h", 7, 1, "ben_h")]
    [InlineData("Hi @an you", 5, 3, "a")]
    [InlineData("Hi @an you", 10, -1, "")]
    [InlineData("me@home", 7, -1, "")]
    [InlineData("Hi", 0, -1, "")]
    public void FindsTheNameThatIsBeingTyped(string text, int caret, int start, string word) =>
        Assert.Equal(start < 0 ? null : (start, word), Mentions.Find(text, caret));

    [Theory]
    [InlineData("an", "anna.berg")]
    [InlineData("elo", "ben_h")]
    [InlineData("holt", "ben_h")]
    [InlineData("e", "ben_h everyone")]
    [InlineData("", "anna.berg ben_h everyone")]
    [InlineData("x", "")]
    public void SuggestsPeopleOfTheGroup(string word, string names) => Assert.Equal(names, string.Join(' ', Mentions.Suggest(word, People)));

    [Fact]
    public void SaysWhereAMessageNamesWhom() => Assert.Equal(
        [new Mention("200", 3, 10), new Mention("", 18, 9)],
        Mentions.In("Hi @Anna.berg and @everyone, not @nobody", People));
}
