using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace InstagramDesktop.App.Controls;

/// <summary>Shows one photo or video over the whole window, to look at it closely or to save it. Escape or a click beside it closes it.</summary>
public static class MediaFlyout
{
    /// <param name="name">What the file is called if the user saves it, without an ending.</param>
    public static void Open(FrameworkElement anchor, PostMedia media, string name)
    {
        var size = anchor.XamlRoot.Size;
        var (width, height) = (size.Width * 0.8, size.Height * 0.8);
        var video = media.Video is null ? null : new MediaView { IsWhole = true, Width = width, Height = height };
        var save = CreateButton("Save to PC", "\uE896");
        save.Click += (_, _) => _ = App.Services.GetRequiredService<MediaSaver>().SaveAsync([(name, media)]);

        // What is still being sent comes from this PC.
        save.Visibility = Show.When(media.Largest.Scheme == Uri.UriSchemeHttps);
        var close = CreateButton("Close", "\uE711");
        var buttons = new StackPanel
        {
            // Below the window's own buttons, which are in front of this and take the clicks.
            Margin = new Thickness(8, 40, 8, 8),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Children = { save, close },
            Orientation = Orientation.Horizontal,
            Spacing = 8,
        };
        var body = new Grid { Children = { video ?? (UIElement)new ZoomView(media, width, height), buttons } };
        var presenter = new Style(typeof(FlyoutPresenter));
        presenter.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, double.PositiveInfinity));
        presenter.Setters.Add(new Setter(FrameworkElement.MaxHeightProperty, double.PositiveInfinity));
        presenter.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        presenter.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(Look.Shapes.Round(12))));
        var flyout = new Flyout { Content = body, FlyoutPresenterStyle = presenter, LightDismissOverlayMode = LightDismissOverlayMode.On, Placement = FlyoutPlacementMode.Full };
        close.Click += (_, _) => flyout.Hide();
        flyout.Opened += (_, _) =>
        {
            video?.Show([media]);
            video?.IsActive = true;
        };
        flyout.ShowAt((FrameworkElement)anchor.XamlRoot.Content);
    }

    /// <summary>Shows the picture of an account. Lists only know a small one, so this asks for the profile first.</summary>
    public static async Task OpenFaceAsync(FrameworkElement anchor, string username)
    {
        var profile = App.Services.GetRequiredService<Profiles>().Open(username);
        await profile.EnsureLoadedAsync();
        if (profile.Profile?.Avatar is not { } picture)
        {
            App.Services.GetRequiredService<PostActions>().Report("This picture could not be loaded.");
        }
        else if (anchor.XamlRoot is not null)
        {
            Open(anchor, new PostMedia(picture, null, 1, $"Profile picture of {username}"), $"{username} profile picture");
        }
    }

    private static Button CreateButton(string name, string glyph)
    {
        var button = new Button { Content = new FontIcon { FontSize = 12, Glyph = glyph }, Style = (Style)Application.Current.Resources["OverlayButtonStyle"] };
        AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, name);
        return button;
    }
}
