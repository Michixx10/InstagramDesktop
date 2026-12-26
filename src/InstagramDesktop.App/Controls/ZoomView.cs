using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.System;

namespace InstagramDesktop.App.Controls;

/// <summary>A photo in its full size to look at closely. The wheel, a pinch, a double click or the + and - keys zoom, and dragging moves it.</summary>
public sealed partial class ZoomView : UserControl
{
    private const float Closest = 8;
    private const double KeyStep = 80;

    // The keys next to the backspace key.
    private const VirtualKey Plus = (VirtualKey)187;
    private const VirtualKey Minus = (VirtualKey)189;

    private readonly ScrollViewer _scroller;

    // Where the zoom is going. The real one is still on its way while it moves.
    private double _zoom = 1;
    private (Point Pointer, double X, double Y)? _grip;

    public ZoomView(PostMedia media, double width, double height)
    {
        // The small version is there at once, because the page behind shows it too.
        var full = new Image { Source = new BitmapImage(media.Largest) };
        full.ImageOpened += (_, _) => Motion.FadeIn(full);
        var picture = new Grid
        {
            Width = width,
            Height = height,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            Children = { new Image { Source = Show.Picture(media.Image, 600) }, full },
        };
        _scroller = new ScrollViewer
        {
            Width = width,
            Height = height,
            Content = picture,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollMode = ScrollMode.Enabled,
            IsTabStop = false,
            MaxZoomFactor = Closest,
            MinZoomFactor = 1,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            ZoomMode = ZoomMode.Enabled,
        };
        _scroller.ViewChanged += (_, e) => _zoom = e.IsIntermediate ? _zoom : _scroller.ZoomFactor;
        picture.PointerWheelChanged += (_, e) =>
        {
            var wheel = e.GetCurrentPoint(_scroller);
            Zoom(_zoom * Math.Pow(1.25, wheel.Properties.MouseWheelDelta / 120d), wheel.Position);
            e.Handled = true;
        };
        picture.DoubleTapped += (_, e) => Zoom(_zoom > 1 ? 1 : 3, e.GetPosition(_scroller));
        picture.PointerPressed += (_, e) =>
        {
            // A finger moves it without help.
            if (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse && picture.CapturePointer(e.Pointer))
            {
                _grip = (e.GetCurrentPoint(_scroller).Position, _scroller.HorizontalOffset, _scroller.VerticalOffset);
            }
        };
        picture.PointerMoved += (_, e) =>
        {
            if (_grip is { } grip)
            {
                var at = e.GetCurrentPoint(_scroller).Position;
                _scroller.ChangeView(grip.X + grip.Pointer.X - at.X, grip.Y + grip.Pointer.Y - at.Y, null, disableAnimation: true);
            }
        };
        picture.PointerReleased += (_, e) => picture.ReleasePointerCapture(e.Pointer);
        picture.PointerCaptureLost += (_, _) => _grip = null;
        KeyDown += OnKeyDown;
        Content = _scroller;
        IsTabStop = true;
        UseSystemFocusVisuals = true;
        AutomationProperties.SetName(this, $"Photo. {media.Description}".TrimEnd());
    }

    /// <param name="at">The place that stays where it is.</param>
    private void Zoom(double zoom, Point at)
    {
        _zoom = Math.Clamp(zoom, 1, Closest);
        var change = _zoom / _scroller.ZoomFactor;
        _scroller.ChangeView(
            (_scroller.HorizontalOffset + at.X) * change - at.X, (_scroller.VerticalOffset + at.Y) * change - at.Y, (float)_zoom, disableAnimation: !Motion.CanMove);
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var middle = new Point(_scroller.ViewportWidth / 2, _scroller.ViewportHeight / 2);
        switch (e.Key)
        {
            case VirtualKey.Add or Plus:
                Zoom(_zoom * 1.5, middle);
                break;
            case VirtualKey.Subtract or Minus:
                Zoom(_zoom / 1.5, middle);
                break;
            case VirtualKey.Left or VirtualKey.Right:
                _scroller.ChangeView(_scroller.HorizontalOffset + (e.Key == VirtualKey.Right ? KeyStep : -KeyStep), null, null);
                break;
            case VirtualKey.Up or VirtualKey.Down:
                _scroller.ChangeView(null, _scroller.VerticalOffset + (e.Key == VirtualKey.Down ? KeyStep : -KeyStep), null);
                break;
            default:
                return;
        }

        e.Handled = true;
    }
}
