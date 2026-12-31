using System.Runtime.InteropServices;
using InstagramDesktop.App.Controls;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Integration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI.Core;
using VirtualKey = Windows.System.VirtualKey;

namespace InstagramDesktop.App.Views;

/// <summary>What pages and controls share for showing text and pictures.</summary>
public static class Show
{
    private const int MostSmall = 300;

    private static readonly Dictionary<string, SoftwareBitmapSource> s_small = [];
    private static readonly DispatcherTimer AgeTimer = new() { Interval = TimeSpan.FromSeconds(15) };

    public static Visibility WhenText(string text) => text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility WhenSet(object? value) => value is null ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility WhenAny(int count) => count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public static void Text(TextBlock block, string text)
    {
        block.Text = text;
        block.Visibility = WhenText(text);
    }

    /// <summary>Shows text whose mentions and hashtags can be clicked.</summary>
    public static void TextWithLinks(TextBlock block, string text)
    {
        block.Visibility = WhenText(text);
        block.Inlines.Clear();
        foreach (var (part, path) in FeedText.Split(text))
        {
            var run = new Run { Text = part };
            if (path is null)
            {
                block.Inlines.Add(run);
                continue;
            }

            var link = new Hyperlink { UnderlineStyle = UnderlineStyle.None };
            link.Inlines.Add(run);
            link.Click += (_, _) => Window.Open(path);
            block.Inlines.Add(link);
        }
    }

    public static Visibility When(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The closest element of a kind that this one is inside of.</summary>
    public static T? Parent<T>(DependencyObject element)
        where T : DependencyObject
    {
        var parent = VisualTreeHelper.GetParent(element);
        while (parent is not (null or T))
        {
            parent = VisualTreeHelper.GetParent(parent);
        }

        return parent as T;
    }

    /// <summary>The first element of a kind inside this one.</summary>
    /// <param name="name">Only one with this name.</param>
    public static T? Child<T>(DependencyObject element, string? name = null)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
        {
            var child = VisualTreeHelper.GetChild(element, i);
            if (((name is null || (child as FrameworkElement)?.Name == name ? child as T : null) ?? Child<T>(child, name)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Runs one thing while a control is on a page and another when it leaves. A list can load a view again before it unloads it.</summary>
    public static void WhileLoaded(FrameworkElement element, Action start, Action stop)
    {
        element.Loaded += (_, _) =>
        {
            stop();
            start();
        };
        element.Unloaded += (_, _) =>
        {
            if (!element.IsLoaded)
            {
                stop();
            }
        };
    }

    /// <summary>Says how long ago something was, and goes on doing so for as long as the control is on a page.</summary>
    public static void AgeWhileLoaded(FrameworkElement element, Action showAge)
    {
        void OnTick(object? sender, object e) => showAge();
        WhileLoaded(
            element,
            () =>
            {
                showAge();
                AgeTimer.Tick += OnTick;
                AgeTimer.Start();
            },
            () => AgeTimer.Tick -= OnTick);
    }

    /// <summary>What pressing a page's own sidebar item does.</summary>
    public static void TopOrRefresh(ScrollViewer scroller, IPagedList list)
    {
        if (scroller.VerticalOffset > 0)
        {
            scroller.ChangeView(null, 0, null);
        }
        else
        {
            _ = list.RefreshAsync();
        }
    }

    public static bool IsShiftDown => IsDown(VirtualKey.Shift);

    /// <summary>Whether a letter is part of a shortcut of the whole app, and not one of the page.</summary>
    public static bool IsControlDown => IsDown(VirtualKey.Control);

    private static bool IsDown(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    /// <summary>Asks before something that cannot be undone. "Cancel" is the default.</summary>
    public static async Task<bool> ConfirmAsync(FrameworkElement owner, string title, string text, string yes)
    {
        return await OpenAsync(owner, new ContentDialog
        {
            Title = title,
            Content = text,
            PrimaryButtonText = yes,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        });
    }

    /// <summary>Whether a card asks something right now. Windows allows only one.</summary>
    public static bool HasCard(XamlRoot root) => VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Any(popup => popup.Child is ContentDialog);

    /// <summary>Shows a card over the window until the user answers.</summary>
    /// <returns>Whether it was the first button.</returns>
    public static async Task<bool> OpenAsync(FrameworkElement owner, ContentDialog card)
    {
        card.XamlRoot = owner.XamlRoot;
        card.RequestedTheme = owner.ActualTheme;
        Motion.Soften(card);
        return await card.ShowAsync() == ContentDialogResult.Primary;
    }

    /// <summary>Asks for a short text.</summary>
    /// <returns>The text, or null if the user cancelled.</returns>
    public static async Task<string?> AskTextAsync(FrameworkElement owner, string title, string label, string text, string yes)
    {
        var box = new TextBox { Header = label, MaxLength = 100, Text = text };
        box.SelectAll();
        var card = new ContentDialog
        {
            Title = title,
            Content = box,
            PrimaryButtonText = yes,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        return await OpenAsync(owner, card) ? box.Text.Trim() : null;
    }

    public static void Copy(string text)
    {
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
    }

    /// <summary>The words that were copied last, in this app or another, or nothing.</summary>
    public static async Task<string> CopiedAsync()
    {
        try
        {
            var copied = Clipboard.GetContent();
            return copied.Contains(StandardDataFormats.Text) ? await copied.GetTextAsync() : "";
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            // Another app holds it.
            return "";
        }
    }

    /// <summary>Instagram's own pages open in the app, all others in the browser.</summary>
    public static void Open(Uri address)
    {
        if (InstagramSite.PathOf(address) is { } path)
        {
            Window.Open(path);
        }
        else if (address.Scheme is "https" or "http")
        {
            _ = Windows.System.Launcher.LaunchUriAsync(address);
        }
    }

    public static MainWindow Window => App.Services.GetRequiredService<MainWindow>();

    public static Visibility Unless(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static bool IsDark => ((FrameworkElement)Window.Content).ActualTheme == ElementTheme.Dark;

    /// <param name="color">ARGB.</param>
    public static Windows.UI.Color Color(uint color) => Windows.UI.Color.FromArgb((byte)(color >> 24), (byte)(color >> 16), (byte)(color >> 8), (byte)color);

    /// <summary>Gives a part of the page its own brush, or the one from its style for null.</summary>
    public static void Paint(DependencyObject element, DependencyProperty property, Brush? brush)
    {
        if (brush is null)
        {
            element.ClearValue(property);
        }
        else
        {
            element.SetValue(property, brush);
        }
    }

    public static void Paint(DependencyObject element, DependencyProperty property, uint? color) => Paint(element, property, color is { } value ? new SolidColorBrush(Color(value)) : null);

    /// <summary>A picture that is decoded no larger than it is shown.</summary>
    public static BitmapImage? Picture(Uri? address, int width)
    {
        if (address is null)
        {
            return null;
        }

        var picture = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = (int)(width * Math.Max(1, Zoomed.Factor)), UriSource = address };
        var pause = TimeSpan.FromSeconds(3);
        picture.ImageFailed += async (sender, _) =>
        {
            // By itself it would stay empty for good after a moment without a connection. An address that no longer works is given up.
            if (pause < TimeSpan.FromMinutes(1))
            {
                await App.Services.GetRequiredService<WebSession>().WaitForPageAsync();
                await Task.Delay(pause);
                pause *= 2;
                var failed = (BitmapImage)sender;
                failed.UriSource = null;
                failed.UriSource = address;
            }
        };
        return picture;
    }

    /// <summary>
    /// A picture that is much smaller than its file, such as someone's face. Windows would only come close to its size and leave the rest to the
    /// graphics card, which skips pixels, so edges get jagged. These also come again and again, each time with a new address, so they are kept.
    /// </summary>
    /// <param name="side">The shorter side of the place that it fills.</param>
    public static ImageSource? SmallPicture(Uri? address, int side)
    {
        if (address is null)
        {
            return null;
        }

        // Twice as large as shown: of that, the graphics card uses every pixel. It also stays sharp when the user zooms in.
        var pixels = 2 * (int)Math.Ceiling(side * Zoomed.Factor * (Window.Content.XamlRoot?.RasterizationScale ?? 1));

        // Without the name of a file, only the whole address tells two pictures apart.
        var key = $"{(Path.HasExtension(address.AbsolutePath) ? address.AbsolutePath : address.AbsoluteUri)} {pixels}";
        if (!s_small.TryGetValue(key, out var picture))
        {
            // shortcut: forgets all of them at once, forget the oldest if they are ever seen to load again.
            if (s_small.Count >= MostSmall)
            {
                s_small.Clear();
            }

            s_small[key] = picture = new SoftwareBitmapSource();
            _ = FillAsync(picture, address, pixels, key);
        }

        return picture;
    }

    private static async Task FillAsync(SoftwareBitmapSource picture, Uri address, int side, string key)
    {
        // As in Picture: without a connection it tries again, and an address that no longer works is given up.
        for (var pause = TimeSpan.FromSeconds(3); ; pause *= 2)
        {
            try
            {
                // Not to be disposed: Windows reads it again whenever a page comes back, and the app would crash.
                await picture.SetBitmapAsync(await Task.Run(() => Pictures.ReadSmallAsync(address, side)));
                return;
            }
            catch (Exception ex) when (ex is COMException or IOException or ArgumentException or OperationCanceledException)
            {
                s_small.Remove(key);
                if (pause >= TimeSpan.FromMinutes(1))
                {
                    return;
                }

                await App.Services.GetRequiredService<WebSession>().WaitForPageAsync();
                await Task.Delay(pause);
            }
        }
    }
}
