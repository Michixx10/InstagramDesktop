using System.Text.Json;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Changes the user's own picture and biography. For the side panel.</summary>
public sealed partial class EditProfileBody : UserControl
{
    private readonly OwnContent _own = App.Services.GetRequiredService<OwnContent>();
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly UserProfile _profile;

    public EditProfileBody(UserProfile profile)
    {
        InitializeComponent();
        _profile = profile;
        Avatar.Source = Show.Picture(profile.Avatar, 72);
        Biography.Text = profile.Biography;
        ShowLeft();
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            Suggested.IsOn = await _own.IsSuggestedToOthersAsync();

            // Without knowing the switch, saving could turn it over.
            Suggested.IsEnabled = SaveButton.IsEnabled = true;
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            _actions.Report("Your settings could not be loaded. Close this and try again.");
        }
    }

    private void OnBiographyChanged(object sender, TextChangedEventArgs e) => ShowLeft();

    private void ShowLeft() => Left.Text = $"{Biography.Text.Length} of {Biography.MaxLength}";

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        SaveButton.IsEnabled = false;
        if (await _own.SaveProfileAsync(_profile, Biography.Text.ReplaceLineEndings("\n").Trim(), Suggested.IsOn))
        {
            Show.Window.CloseSide();
        }

        SaveButton.IsEnabled = true;
    }

    private async void OnPictureClick(object sender, RoutedEventArgs e)
    {
        if ((await FilePicker.PickAsync(allowsMany: false, Pictures.PhotoTypes)).FirstOrDefault() is not { } file)
        {
            return;
        }

        DraftItem picture;
        try
        {
            picture = await Pictures.ReadAsync(file);
        }
        catch (InstagramException ex)
        {
            _actions.Report(ex.Message);
            return;
        }

        var crop = new CropView { Width = 320, Height = 320, Item = picture };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = "Move and zoom your picture",
            Content = crop,
            PrimaryButtonText = "Use this picture",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ChangePictureAsync(() => _own.SetPictureAsync(picture));
        }
    }

    private async void OnRemovePictureClick(object sender, RoutedEventArgs e)
    {
        if (await Show.ConfirmAsync(this, "Remove your profile picture?", "Everyone sees the grey figure until you choose a new one.", "Remove"))
        {
            await ChangePictureAsync(_own.RemovePictureAsync);
        }
    }

    private async Task ChangePictureAsync(Func<Task<bool>> change)
    {
        PictureButton.IsEnabled = false;
        if (await change())
        {
            Show.Window.CloseSide();
        }

        PictureButton.IsEnabled = true;
    }

    private void OnWebsiteClick(object sender, RoutedEventArgs e) => Show.Window.OpenWebPage("/accounts/edit/");
}
