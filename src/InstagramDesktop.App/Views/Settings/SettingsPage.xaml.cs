using InstagramDesktop.App.Controls;
using InstagramDesktop.App.ViewModels;
using InstagramDesktop.Infrastructure.Updates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Views.Settings;

public sealed partial class SettingsPage : Page
{
    public SettingsPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.ReadMicrophonesAsync();
    }

    public SettingsViewModel ViewModel { get; } = App.Services.GetRequiredService<SettingsViewModel>();

    private void OnReactionClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        EmojiPicker.Change(button, (string)button.Content, ViewModel.UpdateReactions);
    }

    private void OnReactionsResetClick(object sender, RoutedEventArgs e) => ViewModel.ResetReactions();

    private string UpdateLabel(AppUpdate? update) => update is null ? "Look for a new version" : $"Update to {update.Version}…";

    private bool CanUpdate(bool isInstalling) => !isInstalling;

    private async void OnUpdateClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Updater.Available is null)
        {
            await ViewModel.Updater.CheckAsync();
        }
        else
        {
            await UpdateDialog.OpenAsync(this, ViewModel.Updater);
        }
    }

    private async void OnLogOutClick(object sender, RoutedEventArgs e)
    {
        if (await Show.ConfirmAsync(this, "Log out of Instagram?", "This removes your session, your saved drafts and everything Instagram stored on this PC.", "Log out"))
        {
            await ViewModel.Integration.SignOutAsync();
        }
    }
}
