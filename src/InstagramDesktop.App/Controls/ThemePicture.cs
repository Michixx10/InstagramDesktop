using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Configuration;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace InstagramDesktop.App.Controls;

/// <summary>A tiny picture of the app in a theme.</summary>
public static class ThemePicture
{
    private const double Width = 124;
    private const double Height = 80;

    public static FrameworkElement Create(ThemeService themes, AppTheme theme)
    {
        if (theme != AppTheme.System)
        {
            return Draw(themes.ColorsOf(theme));
        }

        // Half light and half dark.
        var dark = Draw(themes.ColorsOf(AppTheme.Dark));
        dark.Clip = new RectangleGeometry { Rect = new Rect(Width / 2, 0, Width / 2, Height) };
        return new Grid { Children = { Draw(themes.ColorsOf(AppTheme.Light)), dark } };
    }

    private static Grid Draw(IReadOnlyDictionary<string, Color> colors)
    {
        var picture = new Grid { Width = Width, Height = Height, Background = Brush("IgBackgroundBrush"), CornerRadius = new CornerRadius(8) };

        // The post, with a name, a photo and a button.
        picture.Children.Add(Part("IgBorderBrush", 32, 14, 80, 74, 6));
        picture.Children.Add(Part("IgBackgroundBrush", 33, 15, 78, 72, 5));
        picture.Children.Add(Part("IgCardBrush", 33, 15, 78, 72, 5));
        picture.Children.Add(Part("IgPressedBrush", 39, 20, 8, 8, 4));
        picture.Children.Add(Part("IgNameBrush", 51, 22, 26, 4, 2));
        picture.Children.Add(Part("IgPressedBrush", 33, 32, 78, 28, 0));
        picture.Children.Add(Part("AccentButtonBackground", 39, 66, 22, 7, 3.5));
        picture.Children.Add(Part("IgSecondaryTextBrush", 65, 68, 34, 3, 1.5));

        // The tabs, with the second one chosen.
        picture.Children.Add(Part("IgSidebarBrush", 0, 0, 20, Height, 0));
        picture.Children.Add(Part("IgSidebarEdgeBrush", 20, 0, 1, Height, 0));
        picture.Children.Add(Part("IgSidebarChosenBrush", 3, 28, 14, 14, 4));
        for (var i = 0; i < 4; i++)
        {
            picture.Children.Add(Part(i == 1 ? "IgSidebarChosenTextBrush" : "IgSidebarTextBrush", 7, 18 + (14 * i), 6, 6, 3));
        }

        picture.Children.Add(Part("IgBandBrush", 0, 0, Width, 9, 0));
        picture.Children.Add(new Border { BorderBrush = Brush("IgBorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8) });
        return picture;

        SolidColorBrush Brush(string key) => new(colors[key]);

        Border Part(string key, double x, double y, double width, double height, double corner) => new()
        {
            Width = width,
            Height = height,
            Margin = new Thickness(x, y, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Background = Brush(key),
            CornerRadius = new CornerRadius(corner),
        };
    }
}
