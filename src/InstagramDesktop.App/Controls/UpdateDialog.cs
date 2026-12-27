using InstagramDesktop.App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Says what is new in a newer version of the app, and asks whether to install it.</summary>
public static class UpdateDialog
{
    public static async Task OpenAsync(FrameworkElement owner, Updater updater)
    {
        if (updater.IsInstalling || updater.Available is not { } update)
        {
            return;
        }

        var changes = new TextBlock { Text = update.Changes, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        var effect = new TextBlock
        {
            Style = (Style)Application.Current.Resources["SecondaryTextStyle"],
            Text = $"This downloads {update.Size / 1_000_000d:0} MB. Then the app closes and opens again as the new version. Your login and settings stay.",
        };
        var dialog = new ContentDialog
        {
            XamlRoot = owner.XamlRoot,
            RequestedTheme = owner.ActualTheme,
            Title = $"Version {update.Version} is here",
            Content = new StackPanel { Spacing = 16, Children = { new ScrollViewer { MaxHeight = 280, Content = changes, Visibility = Views.Show.WhenText(update.Changes) }, effect } },
            PrimaryButtonText = "Update now",
            CloseButtonText = "Later",
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await updater.InstallAsync();
        }
    }
}
