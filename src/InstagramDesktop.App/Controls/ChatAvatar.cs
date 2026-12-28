using InstagramDesktop.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace InstagramDesktop.App.Controls;

/// <summary>The picture of a conversation. A group shows two of its people. Give it a width and height.</summary>
public sealed partial class ChatAvatar : UserControl
{
    public static readonly DependencyProperty PicturesProperty = DependencyProperty.Register(
        nameof(Pictures), typeof(object), typeof(ChatAvatar), new PropertyMetadata(null, (view, _) => ((ChatAvatar)view).Update()));

    public ChatAvatar()
    {
        IsTabStop = false;
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
    }

    /// <summary>A list of picture addresses.</summary>
    public object? Pictures
    {
        get => GetValue(PicturesProperty);
        set => SetValue(PicturesProperty, value);
    }

    private void Update()
    {
        var pictures = (Pictures as IEnumerable<Uri>)?.Take(2).ToArray() ?? [];
        var isPair = pictures.Length == 2;
        var size = isPair ? Width * 0.72 : Width;
        var root = new Grid();
        root.Children.Add(Circle(pictures.FirstOrDefault(), size, HorizontalAlignment.Left, VerticalAlignment.Top));
        if (isPair)
        {
            root.Children.Add(Circle(pictures[1], size, HorizontalAlignment.Right, VerticalAlignment.Bottom));
        }

        Content = root;
    }

    private static Grid Circle(Uri? picture, double size, HorizontalAlignment horizontal, VerticalAlignment vertical)
    {
        var circle = new Grid { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), HorizontalAlignment = horizontal, VerticalAlignment = vertical };
        circle.Children.Add(new Rectangle { Fill = new SolidColorBrush(Microsoft.UI.Colors.Gray), Opacity = 0.3 });
        circle.Children.Add(new Image { Source = Show.SmallPicture(picture, (int)size), Stretch = Stretch.UniformToFill });
        return circle;
    }
}
