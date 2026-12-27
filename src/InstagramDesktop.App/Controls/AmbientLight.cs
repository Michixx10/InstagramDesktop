using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace InstagramDesktop.App.Controls;

/// <summary>Soft light behind a page, in the colours of a picture. One picture melts into the next.</summary>
public sealed partial class AmbientLight : UserControl
{
    private readonly Grid _lights = new();
    private Uri? _picture;

    public AmbientLight()
    {
        Content = _lights;
        IsHitTestVisible = false;
        IsTabStop = false;
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
    }

    /// <summary>The light fills the room there is and never asks for any.</summary>
    protected override Size MeasureOverride(Size availableSize) => base.MeasureOverride(default);

    public async Task ShineAsync(Uri picture)
    {
        if (picture == _picture)
        {
            return;
        }

        _picture = picture;
        byte[] small;
        try
        {
            using var stream = await RandomAccessStreamReference.CreateFromUri(picture).OpenReadAsync();
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var shrink = new BitmapTransform { ScaledWidth = SoftLight.From, ScaledHeight = SoftLight.From, InterpolationMode = BitmapInterpolationMode.Fant };
            small = (await decoder.GetPixelDataAsync(
                BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, shrink, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage)).DetachPixelData();
        }
        catch (Exception ex)
        {
            // Any picture or network problem only costs the decoration. The light before it stays.
            Trace.TraceWarning($"The light behind a page could not change: {ex.GetType().Name}");
            return;
        }

        if (picture != _picture)
        {
            return;
        }

        var bitmap = new WriteableBitmap(SoftLight.To, SoftLight.To);
        SoftLight.Spread(small).CopyTo(bitmap.PixelBuffer);
        var light = new Image { Stretch = Stretch.Fill, Source = bitmap };

        var older = _lights.Children.ToArray();
        _lights.Children.Add(light);
        Motion.Melt(older, light, () =>
        {
            // This also comes early, when an even newer light takes over. Then the older ones are still fading.
            while (_lights.Children.Count > 1 && _lights.Children[^1] == light)
            {
                _lights.Children.RemoveAt(0);
            }
        });
    }
}
