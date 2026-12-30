using InstagramDesktop.Core.Configuration;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace InstagramDesktop.App.Controls;

/// <summary>Gives everything on screen the shapes of the theme, and changes them along with it.</summary>
public static class Look
{
    /// <summary>How round a card, button or box is in the app's own look. A theme makes all of them rounder or squarer.</summary>
    public static readonly DependencyProperty CornerProperty = DependencyProperty.RegisterAttached(
        "Corner", typeof(double), typeof(Look), new PropertyMetadata(double.NaN, OnCornerChanged));

    /// <summary>For the picture of a person, and a ring around it.</summary>
    public static readonly DependencyProperty IsPictureProperty = DependencyProperty.RegisterAttached(
        "IsPicture", typeof(bool), typeof(Look), new PropertyMetadata(false, OnIsPictureChanged));

    private static readonly List<(WeakReference<FrameworkElement> Element, Action<FrameworkElement> Shape)> Followers = [];
    private static int _mostFollowers = 2000;

    public static ThemeShapes Shapes { get; private set; } = new();

    public static FontFamily Font => Shapes.Font is { } name ? new FontFamily(name) : FontFamily.XamlAutoFontFamily;

    /// <summary>For the word Instagram.</summary>
    public static FontFamily LogoFont => new(Shapes.LogoFont ?? ThemeShapes.UsualLogoFont);

    public static double GetCorner(DependencyObject element) => (double)element.GetValue(CornerProperty);

    public static void SetCorner(DependencyObject element, double value) => element.SetValue(CornerProperty, value);

    public static bool GetIsPicture(DependencyObject element) => (bool)element.GetValue(IsPictureProperty);

    public static void SetIsPicture(DependencyObject element, bool value) => element.SetValue(IsPictureProperty, value);

    /// <summary>Shapes an element now, and again with every other theme.</summary>
    /// <param name="shape">Must be static, or the element would stay in memory for good.</param>
    public static void Follow<T>(T element, Action<T> shape)
        where T : FrameworkElement
    {
        if (Followers.Count >= _mostFollowers)
        {
            Followers.RemoveAll(follower => !follower.Element.TryGetTarget(out _));
            _mostFollowers = Math.Max(2000, Followers.Count * 2);
        }

        Followers.Add((new WeakReference<FrameworkElement>(element), other => shape((T)other)));
        shape(element);
    }

    /// <summary>Gives something in a chat the corners of a message.</summary>
    public static void FollowBubble(FrameworkElement element) => Follow(element, static other => SetRadius(other, Shapes.RoundBubble()));

    public static void Change(ThemeShapes shapes)
    {
        Shapes = shapes;

        // Shaping one may bring new ones.
        foreach (var (element, shape) in Followers.ToArray())
        {
            if (element.TryGetTarget(out var target))
            {
                shape(target);
            }
        }
    }

    private static void OnCornerChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (double.IsNaN((double)e.OldValue))
        {
            Follow((FrameworkElement)element, ShapeCorner);
        }
        else
        {
            ShapeCorner((FrameworkElement)element);
        }
    }

    private static void OnIsPictureChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        var picture = (FrameworkElement)element;
        picture.SizeChanged += (sender, _) => ShapePicture((FrameworkElement)sender);
        Follow(picture, ShapePicture);
    }

    private static void ShapeCorner(FrameworkElement element)
    {
        if (GetCorner(element) is not double.NaN and var usual)
        {
            SetRadius(element, Shapes.Round(usual));
        }
        else
        {
            // It got a style without this, and that style knows better.
            element.ClearValue(Control.CornerRadiusProperty);
        }
    }

    private static void ShapePicture(FrameworkElement picture) =>
        SetRadius(picture, Shapes.RoundPicture(double.IsNaN(picture.Width) ? picture.ActualWidth : picture.Width));

    private static void SetRadius(FrameworkElement element, double radius)
    {
        switch (element)
        {
            case Control control:
                control.CornerRadius = new CornerRadius(radius);
                break;
            case Grid grid:
                grid.CornerRadius = new CornerRadius(radius);
                break;
            case Border border:
                border.CornerRadius = new CornerRadius(radius);
                break;
            case StackPanel panel:
                panel.CornerRadius = new CornerRadius(radius);
                break;
            case Rectangle rectangle:
                rectangle.RadiusX = rectangle.RadiusY = radius;
                break;
        }
    }
}
