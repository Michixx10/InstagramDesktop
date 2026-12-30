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
    public const double Width = 124;

    private const double Height = 80;

    public static FrameworkElement Create(ThemeService themes, AppTheme theme)
    {
        if (theme != AppTheme.System)
        {
            return Draw(themes.ColorsOf(theme), ThemeShapes.Of(theme));
        }

        // Half light and half dark.
        var dark = Draw(themes.ColorsOf(AppTheme.Dark), ThemeShapes.Of(theme));
        dark.Clip = new RectangleGeometry { Rect = new Rect(Width / 2, 0, Width / 2, Height) };
        return new Grid { Children = { Draw(themes.ColorsOf(AppTheme.Light), ThemeShapes.Of(theme)), dark } };
    }

    public static FrameworkElement Create(ThemeService themes, OwnTheme theme) => Draw(themes.ColorsOf(theme), theme, themes.WallpaperOf(theme, (int)Width * 2));

    private static Grid Draw(IReadOnlyDictionary<string, Color> colors, ThemeShapes shapes, Brush? wallpaper = null)
    {
        var picture = new Grid { Width = Width, Height = Height, Background = Brush("IgBackgroundBrush"), CornerRadius = new CornerRadius(8) };
        if (wallpaper is not null)
        {
            picture.Children.Add(new Border { Background = wallpaper });
        }

        // The post, with a name, a photo and a button.
        var isFlat = shapes.Posts == PostFrame.Flat;
        var corner = isFlat ? 0 : shapes.Round(6);
        picture.Children.Add(Part("IgBorderBrush", 32, 14, 80, 74, corner));
        picture.Children.Add(Part("IgBackgroundBrush", isFlat ? 32 : 33, 15, isFlat ? 80 : 78, 72, Math.Max(corner - 1, 0)));
        picture.Children.Add(Part("IgCardBrush", isFlat ? 32 : 33, 15, isFlat ? 80 : 78, 72, Math.Max(corner - 1, 0)));
        picture.Children.Add(Part("IgPressedBrush", 39, 20, 8, 8, shapes.RoundPicture(8)));
        picture.Children.Add(Part("IgNameBrush", 51, 22, 26, 4, 2));
        picture.Children.Add(Part("IgPressedBrush", isFlat ? 32 : 33, 32, isFlat ? 80 : 78, 28, 0));
        picture.Children.Add(Part("AccentButtonBackground", 39, 66, 22, 7, Math.Min(shapes.Round(3.5), 3.5)));
        picture.Children.Add(Part("IgSecondaryTextBrush", 65, 68, 34, 3, 1.5));

        // The tabs, with the second one chosen.
        picture.Children.Add(Part("IgSidebarBrush", 0, 0, 20, Height, 0));
        picture.Children.Add(Part("IgSidebarEdgeBrush", 20, 0, 1, Height, 0));
        picture.Children.Add(Part("IgSidebarChosenBrush", 3, 28, 14, 14, shapes.Round(4)));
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
