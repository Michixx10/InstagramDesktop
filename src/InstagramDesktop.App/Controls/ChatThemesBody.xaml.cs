using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace InstagramDesktop.App.Controls;

/// <summary>The themes for a conversation, for the side panel. Choosing one only shows it to the user, until they use it.</summary>
public sealed partial class ChatThemesBody : UserControl
{
    private readonly Chats _chats = App.Services.GetRequiredService<Chats>();
    private readonly ChatFeed _chat;
    private string _used = "";

    public ChatThemesBody(ChatFeed chat)
    {
        _chat = chat;
        InitializeComponent();
        Loaded += (_, _) => _ = LoadAsync();
        Unloaded += (_, _) => _chat.TryTheme(null, isOn: false);
        List.ContainerContentChanging += (_, e) => AutomationProperties.SetName(e.ItemContainer, (e.Item as ChatThemeOffer)?.Name ?? "");
    }

    public static Brush? Fill(ChatThemeOffer offer)
    {
        if ((Show.IsDark ? offer.DarkPicture : offer.LightPicture) is { } picture)
        {
            return new ImageBrush { ImageSource = Show.Picture(picture, 112), Stretch = Stretch.UniformToFill };
        }

        var brush = new LinearGradientBrush { EndPoint = new Point(1, 1) };
        for (var i = 0; i < offer.Colors.Count; i++)
        {
            brush.GradientStops.Add(new GradientStop { Color = Show.Color(offer.Colors[i]), Offset = (double)i / Math.Max(offer.Colors.Count - 1, 1) });
        }

        return brush;
    }

    private async Task LoadAsync()
    {
        if (List.ItemsSource is not null)
        {
            return;
        }

        var offers = await _chat.ReadThemesAsync();
        Ring.IsBusy = false;
        Ring.Visibility = Visibility.Collapsed;
        Show.Text(Problem, offers.Count == 0 ? "The themes could not be loaded." : "");
        _used = _chat.Theme?.Id ?? ChatThemeOffer.DefaultId;
        List.ItemsSource = offers;
        List.SelectedItem = offers.FirstOrDefault(offer => offer.Id == _used);
        List.ScrollIntoView(List.SelectedItem);
    }

    private async void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UseButton.IsEnabled = false;
        if (List.SelectedItem is not ChatThemeOffer offer)
        {
            return;
        }

        if (offer.Id == _used)
        {
            _chat.TryTheme(null, isOn: false);
            return;
        }

        try
        {
            var theme = offer.Id == ChatThemeOffer.DefaultId ? null : await _chats.ReadThemeAsync(offer);
            if (IsLoaded && List.SelectedItem == (object)offer)
            {
                _chat.TryTheme(theme, isOn: true);
                UseButton.IsEnabled = true;
            }
        }
        catch (InstagramException)
        {
            App.Services.GetRequiredService<PostActions>().Report("This theme could not be loaded.");
        }
    }

    private async void OnUseClick(object sender, RoutedEventArgs e)
    {
        var offer = (ChatThemeOffer)List.SelectedItem;
        UseButton.IsEnabled = false;
        if (await _chat.SetThemeAsync(offer))
        {
            _used = offer.Id;
        }
        else
        {
            List.SelectedItem = List.Items.FirstOrDefault(other => ((ChatThemeOffer)other).Id == _used);
        }
    }
}
