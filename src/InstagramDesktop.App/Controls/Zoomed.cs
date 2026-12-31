using InstagramDesktop.App.Views;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace InstagramDesktop.App.Controls;

/// <summary>
/// Shows what is in it larger or smaller, as much as the user has chosen for the whole app. That gets less or more space for it,
/// so it lays itself out anew, like in a smaller or larger window. Menus and flyouts lie outside of the window, so each has one of its own.
/// </summary>
public sealed partial class Zoomed : Panel
{
    /// <summary>All there are. The usual size is 1.</summary>
    public static readonly double[] Steps = [0.75, 0.8, 0.9, 1, 1.1, 1.25, 1.5, 1.75, 2];

    private static readonly SettingsStore s_settings = App.Services.GetRequiredService<SettingsStore>();

    private readonly ScaleTransform _scale = new();

    public Zoomed() => Show.WhileLoaded(
        this,
        () =>
        {
            Changed += InvalidateMeasure;
            InvalidateMeasure();
        },
        () => Changed -= InvalidateMeasure);

    public static event Action? Changed;

    /// <summary>The place of the chosen one in <see cref="Steps"/>. The settings file can say anything, so it is the closest one.</summary>
    public static int Step
    {
        get => Array.IndexOf(Steps, Steps.MinBy(step => Math.Abs(step - s_settings.Current.Zoom)));
        set
        {
            if (value != Step && value >= 0 && value < Steps.Length)
            {
                s_settings.Current = s_settings.Current with { Zoom = Steps[value] };
                Changed?.Invoke();
            }
        }
    }

    public static double Factor => Steps[Step];

    /// <summary>For something inside of another one that stays as it is, such as a web page. That has a zoom of its own.</summary>
    public bool IsUndone { get; set; }

    private double Own => IsUndone ? 1 / Factor : Factor;

    protected override Size MeasureOverride(Size availableSize)
    {
        var scale = Own;
        var (width, height) = (0d, 0d);
        foreach (var child in Children)
        {
            child.Measure(new Size(availableSize.Width / scale, availableSize.Height / scale));
            (width, height) = (Math.Max(width, child.DesiredSize.Width), Math.Max(height, child.DesiredSize.Height));
        }

        return new Size(width * scale, height * scale);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _scale.ScaleX = _scale.ScaleY = Own;
        foreach (var child in Children)
        {
            child.RenderTransform = _scale;
            child.Arrange(new Rect(0, 0, finalSize.Width / _scale.ScaleX, finalSize.Height / _scale.ScaleY));
        }

        return finalSize;
    }
}
