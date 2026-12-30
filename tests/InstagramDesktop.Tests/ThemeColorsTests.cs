using InstagramDesktop.Core.Configuration;

namespace InstagramDesktop.Tests;

public sealed class ThemeColorsTests
{
    public static TheoryData<AppTheme> Themes => [.. Enum.GetValues<AppTheme>().Where(theme => theme is not (AppTheme.System or AppTheme.Light or AppTheme.Dark))];

    [Theory]
    [MemberData(nameof(Themes))]
    public void Everything_can_be_read(AppTheme theme)
    {
        var colors = ThemeColors.Of(theme);
        Assert.NotNull(colors);
        Assert.Equal(colors.IsDark, Light(colors.Background) < Light(colors.Text));
        foreach (var behind in new[] { colors.Background, colors.Card })
        {
            Assert.True(Contrast(colors.Text, behind) >= 7);
            Assert.True(Contrast(colors.SecondaryText, behind) >= 4.5);
            Assert.True(Contrast(colors.Accent, behind) >= 3);
        }

        Assert.True(Contrast(colors.Text, colors.Pressed) >= 7);
        Assert.True(Contrast(colors.SecondaryText, colors.Hover) >= 4.5);
        Assert.True(Contrast(colors.AccentText, colors.Accent) >= 4.3);
        if (colors.Retro is { } old)
        {
            Assert.True(Contrast(old.Name, colors.Card) >= 4.5);
            Assert.True(Contrast(old.SideText, old.Side) >= 4.5);
            Assert.True(Contrast(0xFFFFFF, old.Band) >= 4);
        }
    }

    // The way WCAG measures it.
    private static double Contrast(uint a, uint b) => (Math.Max(Light(a), Light(b)) + 0.05) / (Math.Min(Light(a), Light(b)) + 0.05);

    private static double Light(uint color) => (0.2126 * Part(color >> 16)) + (0.7152 * Part(color >> 8)) + (0.0722 * Part(color));

    private static double Part(uint value)
    {
        var part = (value & 0xFF) / 255.0;
        return part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
    }
}
