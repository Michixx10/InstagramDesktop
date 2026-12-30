using System.Text.Json;
using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Infrastructure.Settings;

namespace InstagramDesktop.Tests;

public sealed class OwnThemeTests : IDisposable
{
    private const string Small = """{ "name": "Night", "background": "#101820", "text": "#F2F2F2", "accent": "#FEE715" }""";

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("instagram-desktop-");

    private ThemeFiles Files => new(Path.Combine(_directory.FullName, "themes"));

    [Fact]
    public void Three_colours_are_enough()
    {
        var theme = OwnTheme.Parse(Small);
        var colors = theme.Colors;
        Assert.True(colors.IsDark);
        Assert.Equal(Rgb.Black, colors.AccentText);
        Assert.Null(colors.Bars!.Band);
        Assert.True(Rgb.Contrast(colors.Text, colors.Card) >= 7);
        Assert.True(Rgb.Contrast(colors.SecondaryText, colors.Card) >= 4.5);
        Assert.Equal((16, 4, 0), (theme.Corners, theme.Gap, theme.Columns));
    }

    [Theory]
    [InlineData("#FFFFFF", "#FFFFFF", "#FFFFFF")]
    [InlineData("#000000", "#101010", "#000000")]
    [InlineData("#808080", "#7F7F7F", "#FFFFFF")]
    public void Words_can_always_be_seen(string background, string text, string card)
    {
        var colors = OwnTheme.Parse($$"""{ "name": "a", "background": "{{background}}", "text": "{{text}}", "accent": "{{background}}", "card": "{{card}}", "tabs": "{{card}}", "tabsText": "{{card}}", "names": "{{card}}" }""").Colors;
        Assert.True(Rgb.Contrast(colors.Text, colors.Background) >= 2);
        Assert.True(Rgb.Contrast(colors.Text, colors.Card) >= 2);
        Assert.True(Rgb.Contrast(colors.AccentText, colors.Accent) >= 2);
        Assert.True(Rgb.Contrast(colors.Bars!.SideText, colors.Bars.Side) >= 2);
        Assert.True(Rgb.Contrast(colors.Bars.Name, colors.Card) >= 2);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{ not json")]
    [InlineData("""{ "name": "a", "background": "#101820", "text": "#F2F2F2" }""")]
    [InlineData("""{ "name": " ", "background": "#101820", "text": "#F2F2F2", "accent": "#FEE715" }""")]
    [InlineData("""{ "name": "a", "background": "blue", "text": "#F2F2F2", "accent": "#FEE715" }""")]
    [InlineData("""{ "name": "a", "background": "#101820", "text": "#F2F2F2", "accent": "#FEE715", "pictures": "star" }""")]
    [InlineData("""{ "name": "a", "background": "#101820", "text": "#F2F2F2", "accent": "#FEE715", "tabIcons": { "home": "A" } }""")]
    public void Anything_else_is_refused(string text) => Assert.Throws<JsonException>(() => OwnTheme.Parse(text));

    [Fact]
    public void Numbers_stay_in_their_range()
    {
        var theme = OwnTheme.Parse(Small.Replace("}", """, "corners": 900, "columns": 1, "gap": -5, "tabIcons": { "HOME": "e734" }, }"""));
        Assert.Equal((24, 2, 0), (theme.Corners, theme.Columns, theme.Gap));
        Assert.Equal("E734", theme.TabIcons["Home"]);
    }

    [Theory]
    [InlineData(AppTheme.Instagram2012)]
    [InlineData(AppTheme.Ocean)]
    public void A_copy_of_a_theme_looks_the_same_after_it_is_saved(AppTheme theme)
    {
        var copy = Files.Save(OwnTheme.From("My 2012 / é", ThemeColors.Of(theme)!, ThemeShapes.Of(theme)));
        Assert.Equal("my-2012-é.json", copy.File);
        var read = Files.Read(copy.File)!;
        Assert.Equal(copy with { TabIcons = read.TabIcons }, read);
        var (was, now) = (ThemeColors.Of(theme)!, read.Colors);
        Assert.Equal((was.IsDark, was.Background, was.Card, was.Text, was.SecondaryText, was.Border, was.Accent), (now.IsDark, now.Background, now.Card, now.Text, now.SecondaryText, now.Border, now.Accent));
        Assert.Equal((was.Bars?.Band, was.Bars?.Side ?? was.Background), (now.Bars!.Band, now.Bars.Side));

        // The same name again does not replace the first one.
        Assert.Equal("my-2012-é-2.json", Files.Save(copy with { File = "" }).File);
        Files.Delete(copy);
        Assert.Null(Files.Read(copy.File));
        Assert.Single(Files.ReadAll().Themes);
    }

    [Fact]
    public void A_broken_file_does_not_hide_the_others()
    {
        Assert.Empty(Files.ReadAll().Themes);
        Files.Save(OwnTheme.Parse(Small));
        File.WriteAllText(Path.Combine(Files.Folder, "broken.json"), "{");
        var (themes, problems) = Files.ReadAll();
        Assert.Equal("Night", Assert.Single(themes).Name);
        Assert.StartsWith("broken.json", Assert.Single(problems), StringComparison.Ordinal);
        Assert.Null(Files.Read(@"..\night.json"));
    }

    [Fact]
    public void The_examples_in_the_documentation_work()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "docs", "themes.md")))
        {
            folder = folder.Parent!;
        }

        var examples = File.ReadAllText(Path.Combine(folder.FullName, "docs", "themes.md")).Split("```json").Skip(1).Select(part => OwnTheme.Parse(part.Split("```")[0])).ToArray();
        Assert.Equal(["Night", "My 2012"], examples.Select(theme => theme.Name));
        var (old, shapes) = (ThemeColors.Of(AppTheme.Instagram2012)!, ThemeShapes.Of(AppTheme.Instagram2012));
        Assert.Equal((old.Background, old.Accent, old.Bars!.Band), (examples[1].Background, examples[1].Accent, examples[1].Band));
        Assert.Equal((shapes.Corners, shapes.Profile, shapes.Buttons, shapes.Icons), (examples[1].Corners, examples[1].Profile, examples[1].Buttons, examples[1].Icons));
    }

    public void Dispose() => _directory.Delete(recursive: true);
}
