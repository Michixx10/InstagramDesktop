using System.Diagnostics;
using System.Text.Json;
using InstagramDesktop.App.Controls;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.ViewModels;
using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Infrastructure.Settings;
using InstagramDesktop.Infrastructure.Updates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Windows.System;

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
        ("Back or forward 5 seconds in reels", ["←", "→"]), ("Open a link you copied", ["Ctrl", "L"]), ("Zoom, or back to the usual size", ["Ctrl", "+", "−", "0"]),
    ];

    private readonly ThemeService _themes = App.Services.GetRequiredService<ThemeService>();
    private readonly ThemeFiles _files = App.Services.GetRequiredService<ThemeFiles>();
    private readonly InstagramLists _lists = App.Services.GetRequiredService<InstagramLists>();
    private readonly OwnContent _own = App.Services.GetRequiredService<OwnContent>();

    // What Instagram said last. The switches only stay where they agree with it.
    private bool _isPrivate;
    private bool _showsActivity;

    public SettingsPage()
    {
        InitializeComponent();
        var feed = App.Services.GetRequiredService<HomeFeed>();
        if (feed.OwnUsername.Length > 0)
        {
            Avatar.Source = Show.SmallPicture(feed.OwnPicture, 52);
            Username.Text = feed.OwnUsername;
        }

        foreach (var (theme, name) in Themes)
        {
            Looks.Items.Add(CreateLook(ThemePicture.Create(_themes, theme), name, theme));
        }

        ZoomBox.ItemsSource = Zoomed.Steps.Select(step => $"{step:0%}").ToArray();
        void ShowZoom() => ZoomBox.SelectedIndex = Zoomed.Step;
        Show.WhileLoaded(
            this,
            () =>
            {
                Zoomed.Changed += ShowZoom;
                ShowZoom();
            },
            () => Zoomed.Changed -= ShowZoom);

        ShowOwnThemes();
        foreach (var (what, keys) in Shortcuts)
        {
            Keys.Children.Add(CreateShortcut(what, keys, isFirst: Keys.Children.Count == 0));
        }

        Loaded += async (_, _) =>
        {
            // The user may have put a file there, or changed one.
            if (_themes.Own is { } own && _files.Read(own.File) is { } theme)
            {
                _themes.Update(theme);
            }

            ShowOwnThemes();
            _ = ReadAccountAsync();
            await ViewModel.ReadMicrophonesAsync();
        };
    }

    public SettingsViewModel ViewModel { get; } = App.Services.GetRequiredService<SettingsViewModel>();

    /// <param name="theme">An <see cref="AppTheme"/> or an <see cref="OwnTheme"/>.</param>
    private static GridViewItem CreateLook(FrameworkElement picture, string name, object theme)
    {
        var content = new StackPanel { Spacing = 6 };
        content.Children.Add(picture);
        content.Children.Add(new TextBlock { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = ThemePicture.Width, Text = name, TextTrimming = TextTrimming.CharacterEllipsis });
        var item = new GridViewItem { Content = content, Tag = theme };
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

    private void OnZoomChosen(object sender, SelectionChangedEventArgs e) => Zoomed.Step = ZoomBox.SelectedIndex;

    private void OnLookChanged(object sender, SelectionChangedEventArgs e)
    {
        switch ((Looks.SelectedItem as GridViewItem)?.Tag)
        {
            case AppTheme theme when _themes.Own is not null || theme != _themes.Theme:
                _themes.Choose(theme);
                break;
            case OwnTheme own when own.File != _themes.Own?.File:
                _themes.Choose(own);
                break;
        }

        EditButton.Visibility = Show.WhenSet(_themes.Own);
    }

    /// <summary>Puts the user's own themes behind those of the app.</summary>
    private void ShowOwnThemes()
    {
        var (own, problems) = _files.ReadAll();
        while (Looks.Items.Count > Themes.Length)
        {
            Looks.Items.RemoveAt(Themes.Length);
        }

        foreach (var theme in own)
        {
            Looks.Items.Add(CreateLook(ThemePicture.Create(_themes, theme), theme.Name, theme));
        }

        Looks.SelectedItem = Looks.Items.Cast<GridViewItem>().FirstOrDefault(item => _themes.Own is { } used ? (item.Tag as OwnTheme)?.File == used.File : Equals(item.Tag, _themes.Theme));
        EditButton.Visibility = Show.WhenSet(_themes.Own);
        Show.Text(ThemeProblems, string.Join("\n", problems));
    }

    private void OnMakeClick(object sender, RoutedEventArgs e)
    {
        var names = _files.ReadAll().Themes.Select(theme => theme.Name).ToHashSet();
        var name = Enumerable.Range(1, int.MaxValue).Select(number => number == 1 ? "My theme" : $"My theme {number}").First(name => !names.Contains(name));
        try
        {
            _themes.Choose(_files.Save(_themes.Copy(name)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            App.Services.GetRequiredService<PostActions>().Report(ThemeBody.Problem);
            return;
        }

        ShowOwnThemes();
        Edit();
    }

    private void OnEditClick(object sender, RoutedEventArgs e) => Edit();

    private void Edit()
    {
        var body = new ThemeBody(_themes.Own!);
        body.Saved += ShowOwnThemes;
        Show.Window.OpenSide("Your theme", body);
    }

    private async void OnFolderClick(Hyperlink sender, HyperlinkClickEventArgs args)
    {
        Directory.CreateDirectory(_files.Folder);
        await Launcher.LaunchFolderPathAsync(_files.Folder);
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

    /// <summary>A switch that Instagram has said nothing about stays off limits.</summary>
    private async Task ReadAccountAsync()
    {
        if (App.Services.GetRequiredService<HomeFeed>().OwnUsername is not { Length: > 0 } username)
        {
            return;
        }

        var feed = App.Services.GetRequiredService<Profiles>().Open(username);
        await feed.RefreshAsync();
        if (feed.Profile is { } profile)
        {
            PrivateSwitch.IsOn = _isPrivate = profile.IsPrivate;
            PrivateSwitch.IsEnabled = true;
        }

        try
        {
            ActiveSwitch.IsOn = _showsActivity = await _own.ShowsActivityAsync();
            ActiveSwitch.IsEnabled = true;
        }
        catch (Exception ex) when (ex is InstagramException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Trace.TraceWarning($"Whether others see when the user is active could not be read: {ex.GetType().Name}");
        }
    }

    private async void OnPrivateToggled(object sender, RoutedEventArgs e)
    {
        var isOn = PrivateSwitch.IsOn;
        if (isOn == _isPrivate)
        {
            return;
        }

        var isSure = isOn
            ? await Show.ConfirmAsync(this, "Make your account private?", "Only people you approve can follow you and see your posts and stories. Those who follow you already still can.", "Make it private")
            : await Show.ConfirmAsync(this, "Make your account public?", "Anyone can see your posts and stories. Everyone who has asked to follow you follows you right away.", "Make it public");
        if (isSure && await _own.SetPrivateAsync(isOn))
        {
            _isPrivate = isOn;
        }

        PrivateSwitch.IsOn = _isPrivate;
    }

    private async void OnActiveToggled(object sender, RoutedEventArgs e)
    {
        var isOn = ActiveSwitch.IsOn;
        if (isOn != _showsActivity)
        {
            ActiveSwitch.IsEnabled = false;
            _showsActivity = await _own.SetShowsActivityAsync(isOn) ? isOn : !isOn;
            ActiveSwitch.IsOn = _showsActivity;
            ActiveSwitch.IsEnabled = true;
        }
    }

    private void OnBlockedClick(object sender, RoutedEventArgs e) => Show.Window.OpenSide("Blocked people", new PeopleBody(_lists.Blocked()) { EmptyTitle = "You haven't blocked anyone" });

    private void OnCheckClick(object sender, RoutedEventArgs e) => Show.Window.OpenSide("Check the app", new CheckBody());

    private void OnActivityClick(object sender, RoutedEventArgs e) => Show.Window.Push(typeof(YourActivityPage), new OwnActivity(_lists));

    private async void OnLogOutClick(object sender, RoutedEventArgs e)
    {
        if (await Show.ConfirmAsync(this, "Log out of Instagram?", "This removes your session, your saved drafts and everything Instagram stored on this PC.", "Log out"))
        {
            await ViewModel.Integration.SignOutAsync();
        }
    }
}
