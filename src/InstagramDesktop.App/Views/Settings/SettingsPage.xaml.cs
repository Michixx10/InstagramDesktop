using InstagramDesktop.App.Controls;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.ViewModels;
using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Infrastructure.Updates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Views.Settings;

public sealed partial class SettingsPage : Page
{
    // Narrower than this, the words of two columns would break into many lines.
    private const double WideFrom = 840;

    private static readonly (AppTheme Theme, string Name)[] Themes =
    [
        (AppTheme.System, "Same as Windows"), (AppTheme.Light, "Light"), (AppTheme.Dark, "Dark"), (AppTheme.Black, "Black"),
        (AppTheme.Instagram2015, "Instagram 2015"), (AppTheme.Instagram2012, "Instagram 2012"),
        (AppTheme.Ocean, "Ocean"), (AppTheme.Forest, "Forest"), (AppTheme.Plum, "Plum"), (AppTheme.Sunset, "Sunset"),
        (AppTheme.Blossom, "Blossom"), (AppTheme.Sand, "Sand"), (AppTheme.Lavender, "Lavender"), (AppTheme.Mint, "Mint"),
    ];

    private static readonly (string What, string[] Keys)[] Shortcuts =
    [
        ("Open a tab", ["Ctrl", "1 – 9"]), ("Go to the top, then refresh", ["F5"]), ("Close or go back", ["Esc", "Alt + ←"]),
        ("Next photo, post or story", ["←", "→"]), ("Next reel", ["↑", "↓"]), ("Pause, sound and like in reels", ["Space", "M", "L"]),
    ];

    private readonly ThemeService _themes = App.Services.GetRequiredService<ThemeService>();

    public SettingsPage()
    {
        InitializeComponent();
        var feed = App.Services.GetRequiredService<HomeFeed>();
        if (feed.OwnUsername.Length > 0)
        {
            Avatar.Source = Show.Picture(feed.OwnPicture, 52);
            Username.Text = feed.OwnUsername;
        }

        foreach (var (theme, name) in Themes)
        {
            Looks.Items.Add(CreateLook(theme, name));
        }

        Looks.SelectedIndex = Array.FindIndex(Themes, look => look.Theme == _themes.Theme);
        foreach (var (what, keys) in Shortcuts)
        {
            Keys.Children.Add(CreateShortcut(what, keys, isFirst: Keys.Children.Count == 0));
        }

        Loaded += async (_, _) => await ViewModel.ReadMicrophonesAsync();
    }

    public SettingsViewModel ViewModel { get; } = App.Services.GetRequiredService<SettingsViewModel>();

    private GridViewItem CreateLook(AppTheme theme, string name)
    {
        var content = new StackPanel { Spacing = 6 };
        content.Children.Add(ThemePicture.Create(_themes, theme));
        content.Children.Add(new TextBlock { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Text = name });
        var item = new GridViewItem { Content = content };
        AutomationProperties.SetName(item, name);
        return item;
    }

    private static SettingRow CreateShortcut(string what, string[] keys, bool isFirst)
    {
        var caps = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        foreach (var key in keys)
        {
            caps.Children.Add(new Border { Child = new TextBlock { FontSize = 12, Text = key }, Style = (Style)Application.Current.Resources["KeyCapStyle"] });
        }

        var row = new SettingRow { Content = caps, MinHeight = 44, Title = what };
        if (isFirst)
        {
            row.BorderThickness = default;
        }

        return row;
    }

    private void OnLookChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Looks.SelectedIndex >= 0 && Themes[Looks.SelectedIndex].Theme is var theme && theme != _themes.Theme)
        {
            _themes.Theme = theme;
        }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var isWide = e.NewSize.Width >= WideFrom;
        Columns.ColumnSpacing = isWide ? 24 : 0;
        SecondColumn.Width = isWide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(Second, isWide ? 1 : 0);
        Grid.SetRow(Second, isWide ? 0 : 1);
    }

    private void OnReactionClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        EmojiPicker.Change(button, (string)button.Content, ViewModel.UpdateReactions);
    }

    private void OnReactionsResetClick(object sender, RoutedEventArgs e) => ViewModel.ResetReactions();

    private string UpdateLabel(AppUpdate? update) => update is null ? "Look for updates" : $"Update to {update.Version}…";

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
