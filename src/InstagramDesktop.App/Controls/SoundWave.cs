using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace InstagramDesktop.App.Controls;

/// <summary>Shows how loud something is while it is heard. The newest sound is at the right, and the older one moves away to the left.</summary>
public sealed partial class SoundWave : UserControl
{
    private const double Tallest = 28;
    private const double Step = 5;

    // An ear hears loudness in decibels. A quiet room only makes dots, and a voice close by fills the height.
    private const double Quietest = -48;
    private const double Loudest = -8;

    private readonly Canvas _strip = new();
    private int _count;

    public SoundWave()
    {
        Content = _strip;
        Height = Tallest;
        IsTabStop = false;
        SizeChanged += (_, e) => Clip = new RectangleGeometry { Rect = new Rect(default, e.NewSize) };
    }

    public void Clear()
    {
        _strip.Children.Clear();
        _count = 0;
    }

    /// <param name="level">From 0 to 1.</param>
    /// <param name="time">How long it takes until the next one comes.</param>
    public void Add(double level, TimeSpan time)
    {
        var part = ((20 * Math.Log10(Math.Max(level, 0.00001))) - Quietest) / (Loudest - Quietest);
        var height = Math.Clamp(part * Tallest, 3, Tallest);
        var bar = new Rectangle { Height = height, Style = (Style)Application.Current.Resources["SoundBarStyle"] };
        Canvas.SetLeft(bar, _count * Step);
        Canvas.SetTop(bar, (Tallest - height) / 2);
        _strip.Children.Add(bar);
        if (_strip.Children.Count * Step > ActualWidth + (2 * Step))
        {
            _strip.Children.RemoveAt(0);
        }

        Motion.FlowTo(_strip, (float)(ActualWidth - (_count * Step)), (float)(ActualWidth - (++_count * Step)), time);
    }
}
