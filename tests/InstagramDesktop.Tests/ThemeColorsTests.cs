using InstagramDesktop.Core.Configuration;

using static InstagramDesktop.Core.Configuration.Rgb;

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
        Assert.Equal(colors.IsDark, Rgb.On(colors.Background) == Rgb.White);
        foreach (var behind in new[] { colors.Background, colors.Card })
        {
            Assert.True(Contrast(colors.Text, behind) >= 7);
            Assert.True(Contrast(colors.SecondaryText, behind) >= 4.5);
            Assert.True(Contrast(colors.Accent, behind) >= 3);
        }

        Assert.True(Contrast(colors.Text, colors.Pressed) >= 7);
        Assert.True(Contrast(colors.SecondaryText, colors.Hover) >= 4.5);
        Assert.True(Contrast(colors.AccentText, colors.Accent) >= 4.3);
        if (colors.Bars is { } old)
        {
            Assert.True(Contrast(old.Name, colors.Card) >= 4.5);
            Assert.True(Contrast(old.SideText, old.Side) >= 4.5);
            Assert.True(Contrast(old.BandText, old.Band!.Value) >= 4);
        }
    }
}
