using InstagramDesktop.App.Models;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace InstagramDesktop.App.Controls;

/// <summary>Changes a theme of the user's own. The whole app shows each change at once, and it is saved without asking.</summary>
public sealed partial class ThemeBody : UserControl
{
    public const string Problem = "Your theme could not be saved.";

    // From Segoe Fluent Icons, which comes with Windows 11. Any other icon of it can stand in the file.
    private const string Icons =
        "\uE80F\uEA8A\uE721\uE734\uE735\uE774\uE909\uE81D\uE707\uE786\uE714\uE8B2\uE8AA\uE724\uE725\uE715\uE8BD\uE90A\uE8F2\uEB51\uEB52\uE8E1\uE945\uE7C1" +
        "\uE710\uF8AA\uE722\uE960\uE91B\uE8B9\uE77B\uEA8C\uE779\uE716\uE76E\uE99A\uE713\uF8B0\uE790\uE706\uE708\uE753\uECAD\uE8D6\uE7FC\uE7BE\uE82D\uF156";

    private const string Usual = "Usual";

    private readonly ThemeService _themes = App.Services.GetRequiredService<ThemeService>();
    private readonly ThemeFiles _files = App.Services.GetRequiredService<ThemeFiles>();
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly DispatcherTimer _saving = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly OwnTheme _before;
    private readonly List<Action> _rows = [];
    private OwnTheme _theme;
    private bool _isShowing;
    private bool _isWaiting;

    public ThemeBody(OwnTheme theme)
    {
        _before = _theme = theme;
        InitializeComponent();
        NameBox.MaxLength = OwnTheme.LongestName;
        NameBox.Text = theme.Name;
        _saving.Tick += (_, _) => Save();
        Unloaded += (_, _) =>
        {
            if (_saving.IsEnabled)
            {
                Save();
            }

            _files.DeleteUnusedPictures(_theme);
        };

        AddColor(ColorRows, "Background", theme => theme.Colors.Background, (theme, color) => theme with { Background = color ?? theme.Background });
        AddColor(ColorRows, "Cards and posts", theme => theme.Colors.Card, (theme, color) => theme with { Card = color }, theme => theme.Card is not null);
        AddColor(ColorRows, "Text", theme => theme.Colors.Text, (theme, color) => theme with { Text = color ?? theme.Text });
        AddColor(ColorRows, "Quiet text", theme => theme.Colors.SecondaryText, (theme, color) => theme with { QuietText = color }, theme => theme.QuietText is not null);
        AddColor(ColorRows, "Names", theme => theme.Colors.Bars!.Name, (theme, color) => theme with { Names = color }, theme => theme.Names is not null);
        AddColor(ColorRows, "Lines", theme => theme.Colors.Border, (theme, color) => theme with { Lines = color }, theme => theme.Lines is not null);
        AddColor(ColorRows, "Buttons and links", theme => theme.Colors.Accent, (theme, color) => theme with { Accent = color ?? theme.Accent, AccentText = null });
        AddSwitch("Band at the top", theme => theme.Band is not null, (theme, isOn) => theme with { Band = isOn ? theme.Accent : null, BandEnd = null });
        AddColor(ColorRows, "Band", theme => theme.Band ?? 0, (theme, color) => theme with { Band = color ?? theme.Band }, isShown: theme => theme.Band is not null);
        AddColor(ColorRows, "Band, lower edge", theme => theme.Colors.Bars!.BandEnd, (theme, color) => theme with { BandEnd = color }, theme => theme.BandEnd is not null, theme => theme.Band is not null);
        AddSwitch(
            "Tabs in another colour",
            theme => theme.Tabs is not null,
            (theme, isOn) => theme with { Tabs = isOn ? Rgb.Mix(theme.Background, theme.Accent, 0.25) : null, TabsEnd = null, TabsText = null });
        AddColor(ColorRows, "Tabs", theme => theme.Tabs ?? 0, (theme, color) => theme with { Tabs = color ?? theme.Tabs }, isShown: theme => theme.Tabs is not null);
        AddColor(ColorRows, "Tabs, lower edge", theme => theme.Colors.Bars!.SideEnd, (theme, color) => theme with { TabsEnd = color }, theme => theme.TabsEnd is not null, theme => theme.Tabs is not null);
        AddColor(ColorRows, "Icons and words there", theme => theme.Colors.Bars!.SideText, (theme, color) => theme with { TabsText = color }, theme => theme.TabsText is not null, theme => theme.Tabs is not null);

        AddNumber(ShapeRows, "Round corners", OwnTheme.MostCorners, theme => theme.Corners, (theme, value) => theme with { Corners = value });
        AddChoice(ShapeRows, "Pictures of people", ["Round", "Rounded", "Square"], theme => (int)theme.Pictures, (theme, pick) => theme with { Pictures = (PictureShape)pick });
        AddChoice(ShapeRows, "Posts", ["In a frame", "Edge to edge"], theme => (int)theme.Posts, (theme, pick) => theme with { Posts = (PostFrame)pick });
        AddChoice(ShapeRows, "Below a post", ["Icons", "Buttons with words"], theme => (int)theme.Buttons, (theme, pick) => theme with { Buttons = (PostButtons)pick });
        AddChoice(ShapeRows, "Top of a profile", ["Open", "On a card", "Like in 2012"], theme => (int)theme.Profile, (theme, pick) => theme with { Profile = (ProfileFrame)pick });

        var fonts = Fonts.ReadNames();
        AddFont("All words", fonts, theme => theme.Font, (theme, font) => theme with { Font = font });
        AddFont("The word Instagram", fonts, theme => theme.LogoFont, (theme, font) => theme with { LogoFont = font });

        ShowTalk();
        AddColor(ChatRows, "Your messages", theme => theme.Colors.OwnBubble?.Fill ?? theme.Accent, (theme, color) => theme with { OwnBubbles = color }, theme => theme.OwnBubbles is not null);
        AddColor(
            ChatRows, "Messages of others", theme => theme.Colors.OtherBubble?.Fill ?? theme.Colors.Pressed, (theme, color) => theme with { OtherBubbles = color }, theme => theme.OtherBubbles is not null);
        AddChoice(ChatRows, "Shape", ["Joined", "Separate", "With a point"], theme => (int)theme.Bubbles, (theme, pick) => theme with { Bubbles = (BubbleShape)pick });
        AddNumber(ChatRows, "Round corners", OwnTheme.MostCorners, theme => (int)Math.Round(theme.RoundBubble()), (theme, value) => theme with { BubbleCorners = value });

        AddPicture();
        AddNumber(
            PictureRows, "How strong it is", OwnTheme.StrongestWallpaper, theme => theme.WallpaperStrength, (theme, value) => theme with { WallpaperStrength = value }, theme => theme.Wallpaper is not null);

        string[] columns = ["Usual", .. Enumerable.Range(OwnTheme.FewestColumns, OwnTheme.MostColumns - OwnTheme.FewestColumns + 1).Select(count => $"{count}")];
        AddChoice(GridRows, "Photos side by side", columns, theme => Math.Max(theme.Columns - 1, 0), (theme, pick) => theme with { Columns = pick == 0 ? 0 : pick + 1 });
        AddNumber(GridRows, "Space between them", OwnTheme.WidestGap, theme => theme.Gap, (theme, value) => theme with { Gap = value });
        AddChoice(GridRows, "Shape", ["Tall", "Square"], theme => (int)theme.Tiles, (theme, pick) => theme with { Tiles = (TileShape)pick });

        AddChoice(IconRows, "Set", ["Outlined", "Filled", "Like in 2012"], theme => (int)theme.Icons, (theme, pick) => theme with { Icons = (IconSet)pick });
        IconRows.Children.Move((uint)(IconRows.Children.Count - 1), 0);
        ShowValues();
    }

    /// <summary>The file is new, or gone.</summary>
    public event Action? Saved;

    private void Change(OwnTheme theme)
    {
        if (_isShowing || theme == _theme)
        {
            return;
        }

        _theme = theme;
        _saving.Stop();
        _saving.Start();
        if (_isWaiting)
        {
            return;
        }

        // A colour that is dragged changes more often than the app can be painted.
        _isWaiting = true;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            _isWaiting = false;

            // The user may have deleted it, or chosen another theme, in the meantime.
            if (_themes.Own?.File == _theme.File)
            {
                _themes.Update(_theme);
                ShowValues();
            }
        });
    }

    private void Save()
    {
        _saving.Stop();
        try
        {
            _files.Save(_theme);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _actions.Report(Problem);
            return;
        }

        Saved?.Invoke();
    }

    private void ShowValues()
    {
        _isShowing = true;
        foreach (var show in _rows)
        {
            show();
        }

        Preview.Child = ThemePicture.Create(_themes, _theme);
        Show.Text(PictureWarning, _theme.HasReadableWallpaper ? "" : "Some words can be hard to read on a picture this strong.");
        UndoButton.IsEnabled = _theme != _before;
        var colors = _theme.Colors;
        var isHard = Math.Min(Rgb.Contrast(_theme.Text, colors.Background), Math.Min(Rgb.Contrast(_theme.Text, _theme.Card ?? colors.Card), Rgb.Contrast(colors.SecondaryText, colors.Background))) < 4.5;
        Show.Text(Warning, isHard ? "Some words are hard to read in these colours. A darker or lighter text helps." : "");

        TabIcons.Items.Clear();
        foreach (var tab in Destination.All.Append(Destination.Settings))
        {
            TabIcons.Items.Add(CreateTab(tab));
        }

        _isShowing = false;
    }

    /// <summary>For showing the name of a font in that font.</summary>
    public static FontFamily FontOf(string name) => name == Usual ? FontFamily.XamlAutoFontFamily : new FontFamily(name);

    /// <summary>A few messages, because a chat cannot be seen from the settings.</summary>
    private void ShowTalk()
    {
        (bool IsOwn, string Text)[] talk = [(false, "Is that a new theme?"), (false, "It looks great"), (true, "Thanks, I made it myself"), (true, "It took two minutes")];
        foreach (var (place, (isOwn, text)) in talk.Index())
        {
            var message = new ChatMessage($"{place}", "", "", null, isOwn, false, text, DateTimeOffset.Now, [], null, [], "");
            Talk.Children.Add(new MessageView { IsEnabled = false, Row = new ChatRow(message, "", IsFirst: place % 2 == 0, IsLast: place % 2 == 1, false, "", [], IsWaiting: true) });
        }
    }

    private void Add(Panel card, SettingRow row, Action show)
    {
        row.BorderThickness = card.Children.OfType<SettingRow>().Any() ? row.BorderThickness : default;
        card.Children.Add(row);
        _rows.Add(show);
    }

    /// <param name="isOwn">For a colour that the app can choose. Says whether the user has chosen it.</param>
    /// <param name="isShown">For a colour that not every theme has.</param>
    private void AddColor(
        Panel card, string title, Func<OwnTheme, uint> read, Func<OwnTheme, uint?, OwnTheme> change, Func<OwnTheme, bool>? isOwn = null, Func<OwnTheme, bool>? isShown = null)
    {
        var fill = new SolidColorBrush();
        var picker = new ColorPicker { ColorSpectrumShape = ColorSpectrumShape.Box, IsAlphaEnabled = false, IsColorChannelTextInputVisible = false, IsColorPreviewVisible = false };
        var automatic = new Button { Content = "Let the app choose", HorizontalAlignment = HorizontalAlignment.Stretch, Style = (Style)Application.Current.Resources["SecondaryButtonStyle"] };
        var flyout = new Flyout { Content = new StackPanel { Spacing = 12, Children = { picker, automatic } }, Placement = FlyoutPlacementMode.Left };
        var button = new Button
        {
            Content = new Border { Width = 48, Height = 28, Background = fill, CornerRadius = new CornerRadius(6) },
            Flyout = flyout,
            Style = (Style)Application.Current.Resources["ColorButtonStyle"],
        };
        picker.ColorChanged += (_, e) => Change(change(_theme, (uint)((e.NewColor.R << 16) | (e.NewColor.G << 8) | e.NewColor.B)));
        automatic.Click += (_, _) =>
        {
            flyout.Hide();
            Change(change(_theme, null));
        };

        var row = new SettingRow { Content = button, MinHeight = 48, Title = title };
        Add(card, row, () =>
        {
            var color = read(_theme);
            fill.Color = Show.Color(0xFF000000 | color);
            picker.Color = fill.Color;
            automatic.Visibility = Show.When(isOwn?.Invoke(_theme) == true);
            row.Visibility = Show.When(isShown?.Invoke(_theme) != false);
            AutomationProperties.SetName(button, $"{title}: #{color:X6}");
        });
    }

    private void AddSwitch(string title, Func<OwnTheme, bool> read, Func<OwnTheme, bool, OwnTheme> change)
    {
        var toggle = new ToggleSwitch { MinWidth = 0, Margin = new Thickness(0, -6, -12, -6), OffContent = "", OnContent = "" };
        toggle.Toggled += (_, _) => Change(change(_theme, toggle.IsOn));
        Add(ColorRows, new SettingRow { Content = toggle, MinHeight = 48, Title = title }, () => toggle.IsOn = read(_theme));
    }

    private void AddChoice(Panel card, string title, IReadOnlyList<string> names, Func<OwnTheme, int> read, Func<OwnTheme, int, OwnTheme> change)
    {
        var box = new ComboBox { Width = 176, ItemsSource = names };
        box.SelectionChanged += (_, _) => Change(change(_theme, box.SelectedIndex));
        Add(card, new SettingRow { Content = box, Title = title }, () => box.SelectedIndex = read(_theme));
    }

    private void AddFont(string title, IReadOnlyList<string> fonts, Func<OwnTheme, string?> read, Func<OwnTheme, string?, OwnTheme> change)
    {
        string[] names = [Usual, .. fonts];
        var box = new ComboBox { Width = 200, ItemsSource = names, ItemTemplate = (DataTemplate)Resources["FontTemplate"] };
        box.SelectionChanged += (_, _) => Change(change(_theme, box.SelectedIndex <= 0 ? null : names[box.SelectedIndex]));
        Add(FontRows, new SettingRow { Content = box, Title = title }, () =>
        {
            var font = read(_theme) ?? Usual;
            box.SelectedIndex = Array.FindIndex(names, name => name.Equals(font, StringComparison.OrdinalIgnoreCase));
            box.PlaceholderText = $"{font} is missing";
        });
    }

    private void AddPicture()
    {
        var choose = new Button { Content = "Choose", Style = (Style)Application.Current.Resources["SecondaryButtonStyle"] };
        var remove = new Button { Content = "Remove", Style = (Style)Application.Current.Resources["SecondaryButtonStyle"] };
        choose.Click += async (_, _) => await TakeAsync(async () =>
        {
            if (await ChooseFileAsync(Pictures.PhotoTypes) is { } file)
            {
                // Without the place where it was taken, which a photo can say, and not larger than a screen.
                var picture = await Pictures.SaveAsync((await Pictures.ReadAsync(file, side: 2560)).Small!);
                Change(_theme with { Wallpaper = _files.AddPicture(_theme, picture) });
            }
        });
        remove.Click += (_, _) => Change(_theme with { Wallpaper = null });
        var row = new SettingRow { Content = new StackPanel { Children = { remove, choose }, Orientation = Orientation.Horizontal, Spacing = 8 }, Note = "Behind all pages", Title = "Picture" };
        Add(PictureRows, row, () => remove.Visibility = Show.WhenSet(_theme.Wallpaper));
    }

    private static async Task<string?> ChooseFileAsync(IReadOnlyList<string> types) => (await FilePicker.PickAsync(allowsMany: false, types)).FirstOrDefault();

    /// <summary>Puts a picture beside the theme, or says why that is not possible.</summary>
    private async Task TakeAsync(Func<Task> take)
    {
        try
        {
            await take();
        }
        catch (InstagramException ex)
        {
            _actions.Report(ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _actions.Report("This picture could not be put beside your theme.");
        }
    }

    /// <param name="isShown">For a number that not every theme needs.</param>
    private void AddNumber(Panel card, string title, int most, Func<OwnTheme, int> read, Func<OwnTheme, int, OwnTheme> change, Func<OwnTheme, bool>? isShown = null)
    {
        var slider = new Slider { Width = 176, Maximum = most };
        AutomationProperties.SetName(slider, title);
        slider.ValueChanged += (_, _) => Change(change(_theme, (int)slider.Value));
        var row = new SettingRow { Content = slider, Title = title };
        Add(card, row, () =>
        {
            slider.Value = read(_theme);
            row.Visibility = Show.When(isShown?.Invoke(_theme) != false);
        });
    }

    private Button CreateTab(Destination tab)
    {
        var button = new Button { Content = tab.CreateIcon(selected: true), Style = (Style)Application.Current.Resources["IconButtonStyle"] };
        AutomationProperties.SetName(button, $"Icon of {tab.Title}");
        ToolTipService.SetToolTip(button, tab.Title);
        button.Click += (_, _) => OpenIcons(button, tab);
        return button;
    }

    private void OpenIcons(Button button, Destination tab)
    {
        var grid = new VariableSizedWrapGrid { MaximumRowsOrColumns = 8, Orientation = Orientation.Horizontal };
        var usual = new Button { Content = "Use the one of the set", HorizontalAlignment = HorizontalAlignment.Stretch, Style = (Style)Application.Current.Resources["SecondaryButtonStyle"] };
        var link = new TextBox { Header = "Or a picture of your own", PlaceholderText = "https://…" };
        var add = new Button { Content = "Use this link", IsEnabled = false, Style = (Style)Application.Current.Resources["SecondaryButtonStyle"] };
        var choose = new Button { Content = "Choose a file", Style = (Style)Application.Current.Resources["SecondaryButtonStyle"] };
        var own = new StackPanel { Children = { add, choose }, Orientation = Orientation.Horizontal, Spacing = 8 };
        var flyout = new Flyout { Content = new StackPanel { Spacing = 12, Children = { grid, usual, link, own } } };
        usual.Click += (_, _) => Pick(null);
        link.TextChanged += (_, _) => add.IsEnabled = link.Text.Trim().Length > 0;
        add.Click += async (_, _) =>
        {
            add.IsEnabled = false;
            await TakeAsync(async () => await TakeIconAsync(await PictureIcons.DownloadAsync(link.Text)));
            add.IsEnabled = true;
        };
        choose.Click += async (_, _) => await TakeAsync(async () =>
        {
            if (await ChooseFileAsync([".png", ".svg", ".jpg", ".jpeg", ".webp", ".ico"]) is { } file)
            {
                await TakeIconAsync(await File.ReadAllBytesAsync(file));
            }
        });
        foreach (var icon in Icons)
        {
            var choice = new Button { Content = new FontIcon { FontSize = 20, Glyph = icon.ToString() }, Style = (Style)Application.Current.Resources["IconButtonStyle"] };
            AutomationProperties.SetName(choice, $"Icon {(int)icon:X4}");
            choice.Click += (_, _) => Pick($"{(int)icon:X4}");
            grid.Children.Add(choice);
        }

        flyout.ShowAt(button);

        async Task TakeIconAsync(byte[] file) => Pick(_files.AddPicture(_theme, await PictureIcons.SaveAsync(file, Stage)));

        void Pick(string? icon)
        {
            flyout.Hide();
            var icons = new Dictionary<string, string>(_theme.TabIcons, StringComparer.OrdinalIgnoreCase);
            icons.Remove(tab.Title);
            if (icon is not null)
            {
                icons[tab.Title] = icon;
            }

            Change(_theme with { TabIcons = icons });
        }
    }

    private void OnNameChanged(object sender, TextChangedEventArgs e)
    {
        // A file without a name could not be read again.
        if (NameBox.Text.Trim() is { Length: > 0 } name)
        {
            Change(_theme with { Name = name });
        }
    }

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        NameBox.Text = _before.Name;
        Change(_before);
    }

    private async void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (!await Show.ConfirmAsync(this, $"Delete \"{_theme.Name}\"?", "Its file and its pictures in the themes folder go away from this PC. The app goes back to the theme you had before.", "Delete"))
        {
            return;
        }

        _saving.Stop();
        try
        {
            _files.Delete(_theme);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _actions.Report("Your theme could not be deleted.");
            return;
        }

        if (_themes.Own?.File == _theme.File)
        {
            _themes.Choose(_themes.Theme);
        }

        _files.DeleteUnusedPictures(_theme);
        Show.Parent<SidePanel>(this)?.Close();
        Saved?.Invoke();
    }
}
