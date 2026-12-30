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
    [InlineData("""{ "name": "a", "background": "#101820", "text": "#F2F2F2", "accent": "#FEE715", "tabIcons": { "home": "https://example.com/a.png" } }""")]
    [InlineData("""{ "name": "a", "background": "#101820", "text": "#F2F2F2", "accent": "#FEE715", "tabIcons": { "home": "..\\a.png" } }""")]
    [InlineData("""{ "name": "a", "background": "#101820", "text": "#F2F2F2", "accent": "#FEE715", "wallpaper": "\\\\server\\share\\a.png" }""")]
    [InlineData("""{ "name": "a", "background": "#101820", "text": "#F2F2F2", "accent": "#FEE715", "wallpaper": "a.exe" }""")]
    [InlineData("""{ "name": "a", "background": "#101820", "text": "#F2F2F2", "accent": "#FEE715", "font": "\\\\server\\a.ttf#A" }""")]
    [InlineData("""{ "name": "a", "background": "#101820", "text": "#F2F2F2", "accent": "#FEE715", "bubbles": "round" }""")]
    public void Anything_else_is_refused(string text) => Assert.Throws<JsonException>(() => OwnTheme.Parse(text));

    [Fact]
    public void Numbers_stay_in_their_range()
    {
        var theme = OwnTheme.Parse(Small.Replace("}", """, "corners": 900, "columns": 1, "gap": -5, "tabIcons": { "HOME": "e734" }, }"""));
        Assert.Equal((24, 2, 0), (theme.Corners, theme.Columns, theme.Gap));
        Assert.Equal("E734", theme.TabIcons["Home"]);

        theme = OwnTheme.Parse(Small.Replace("}", """, "bubbleCorners": 99, "wallpaperStrength": 101, "font": "  " }"""));
        Assert.Equal((24, 100, null), (theme.RoundBubble(), theme.WallpaperStrength, theme.Font));
    }

    [Fact]
    public void Messages_have_colours_and_shapes_of_their_own()
    {
        var usual = OwnTheme.Parse(Small);
        Assert.Null(usual.Colors.OwnBubble);
        Assert.Equal((18.0, (18.0, 4.0)), (usual.RoundBubble(), usual.RoundBubbleSide(isFirst: true, isLast: false)));

        var theme = OwnTheme.Parse(Small.Replace("}", """, "ownBubbles": "#FFFFFF", "otherBubbles": "#F0F0F0", "bubbles": "pointed", "bubbleCorners": 10 }"""));
        Assert.Equal((Rgb.White, Rgb.Black), theme.Colors.OwnBubble);
        Assert.Equal((0xF0F0F0u, Rgb.Black), theme.Colors.OtherBubble);
        Assert.Equal((10.0, 10.0), theme.RoundBubbleSide(isFirst: true, isLast: false));
        Assert.Equal((10.0, 0.0), theme.RoundBubbleSide(isFirst: false, isLast: true));
        Assert.Equal((10.0, 10.0), (theme with { Bubbles = BubbleShape.Separate }).RoundBubbleSide(isFirst: false, isLast: true));
        Assert.Equal(0, OwnTheme.Parse(Small.Replace("}", """, "corners": 0 }""")).RoundBubble());
    }

    [Fact]
    public void A_strong_picture_can_make_words_hard_to_read()
    {
        var theme = OwnTheme.Parse(Small.Replace("}", """, "wallpaper": "hut.jpg" }"""));
        Assert.True(theme.HasReadableWallpaper);
        Assert.False((theme with { WallpaperStrength = 100 }).HasReadableWallpaper);
        Assert.True((theme with { WallpaperStrength = 100, Wallpaper = null }).HasReadableWallpaper);
    }

    [Fact]
    public void Pictures_stay_beside_the_themes_that_use_them()
    {
        var theme = Files.Save(OwnTheme.Parse(Small));
        var (first, second) = (Path.Combine(_directory.FullName, "a.png"), Path.Combine(_directory.FullName, "b.jpg"));
        File.WriteAllText(first, "first");
        File.WriteAllText(second, "second");
        var (icon, photo) = (Files.AddPicture(theme, first), Files.AddPicture(theme, second));
        Assert.StartsWith("night-picture-", icon, StringComparison.Ordinal);
        Assert.Equal((".png", ".jpg"), (Path.GetExtension(icon), Path.GetExtension(photo)));
        Assert.Equal(icon, Files.AddPicture(theme, first));

        // One that the user put there is never touched.
        string[] own = [.. new[] { "of-mine", "holidays", "of-the-hut" }.Select(name => Path.Combine(Files.Folder, $"night-picture-{name}.png"))];
        foreach (var path in own)
        {
            File.WriteAllText(path, "own");
        }

        theme = Files.Save(theme with { TabIcons = new Dictionary<string, string> { ["Home"] = icon, ["Search"] = "E734" } });
        Assert.Empty(Files.ReadAll().Problems);
        Files.DeleteUnusedPictures(theme);
        Assert.NotNull(Files.PathOf(icon));
        Assert.Null(Files.PathOf(photo));
        Assert.All(own, path => Assert.True(File.Exists(path)));

        // A copy of the theme uses the same picture.
        var copy = Files.Save(theme with { File = "", Name = "Copy" });
        Files.Delete(theme);
        Files.DeleteUnusedPictures(theme);
        Assert.NotNull(Files.PathOf(icon));

        // As long as a file cannot be read, nobody knows what it needs.
        File.WriteAllText(Path.Combine(Files.Folder, copy.File), "{");
        Files.DeleteUnusedPictures(theme);
        Assert.NotNull(Files.PathOf(icon));
        Files.Delete(copy);
        Files.DeleteUnusedPictures(theme);
        Assert.Null(Files.PathOf(icon));
        Assert.Null(Files.PathOf(null));
    }

    [Fact]
    public void A_picture_that_is_missing_is_named()
    {
        Files.Save(OwnTheme.Parse(Small.Replace("}", """, "wallpaper": "hut.jpg", "tabIcons": { "Home": "house.png" } }""")));
        var (themes, problems) = Files.ReadAll();
        Assert.Single(themes);
        Assert.Equal(["Night needs the picture house.png, which is not in the themes folder.", "Night needs the picture hut.jpg, which is not in the themes folder."], problems);
    }

    [Fact]
    public void A_copy_keeps_fonts_and_bubbles()
    {
        var theme = OwnTheme.Parse(Small.Replace("}", """, "font": "Georgia", "logoFont": "Impact", "bubbles": "separate", "bubbleCorners": 3 }"""));
        var copy = OwnTheme.From("Copy", theme.Colors, theme);
        Assert.Equal(("Georgia", "Impact", BubbleShape.Separate, 3), (copy.Font, copy.LogoFont, copy.Bubbles, copy.BubbleCorners));
    }

    [Fact]
    public void An_icon_in_one_colour_is_told_from_a_picture()
    {
        byte[] hole = [0, 0, 0, 0], edge = [90, 90, 90, 120], black = [0, 0, 0, 255], grey = [9, 9, 9, 255], red = [0, 0, 255, 255];
        Assert.True(Rgb.IsShape([.. hole, .. edge, .. black, .. grey]));
        Assert.False(Rgb.IsShape([.. hole, .. black, .. red]));
        Assert.False(Rgb.IsShape([.. black, .. black]));
        Assert.False(Rgb.IsShape([.. hole, .. edge]));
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
