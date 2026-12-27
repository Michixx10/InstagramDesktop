using InstagramDesktop.App.Controls;
using InstagramDesktop.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Views.Settings;

public sealed partial class SettingsPage : Page
{
    public SettingsPage() => InitializeComponent();

    public SettingsViewModel ViewModel { get; } = App.Services.GetRequiredService<SettingsViewModel>();

    private void OnReactionClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        EmojiPicker.Change(button, (string)button.Content, ViewModel.UpdateReactions);
    }

    private void OnReactionsResetClick(object sender, RoutedEventArgs e) => ViewModel.ResetReactions();

    private async void OnLogOutClick(object sender, RoutedEventArgs e)
    {
        if (await Show.ConfirmAsync(this, "Log out of Instagram?", "This removes your session and everything Instagram stored on this PC.", "Log out"))
        {
            await ViewModel.Integration.SignOutAsync();
        }
    }
}
