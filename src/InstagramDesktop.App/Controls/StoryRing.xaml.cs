using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Instagram's gradient ring. It spins while <see cref="IsBusy"/> is true.</summary>
public sealed partial class StoryRing : UserControl
{
    public static readonly DependencyProperty IsBusyProperty = DependencyProperty.Register(
        nameof(IsBusy), typeof(bool), typeof(StoryRing), new PropertyMetadata(false, (ring, _) => ((StoryRing)ring).OnBusyChanged()));

    public StoryRing()
    {
        InitializeComponent();
        Look.Follow(this, static ring => ring.ShowShape());
    }

    public bool IsBusy
    {
        get => (bool)GetValue(IsBusyProperty);
        set => SetValue(IsBusyProperty, value);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (IsBusy)
        {
            Motion.Spin(Ring);
        }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Ring.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
        ShowShape();
    }

    /// <summary>It follows the picture inside it, but only something round can spin.</summary>
    private void ShowShape() => Ring.RadiusX = Ring.RadiusY = IsBusy ? ActualWidth / 2 : Look.Shapes.RoundPicture(ActualWidth);

    private void OnBusyChanged()
    {
        ShowShape();
        if (!IsLoaded)
        {
            return;
        }

        if (IsBusy)
        {
            Motion.Spin(Ring);
        }
        else
        {
            Motion.StopSpin(Ring);
        }
    }
}
