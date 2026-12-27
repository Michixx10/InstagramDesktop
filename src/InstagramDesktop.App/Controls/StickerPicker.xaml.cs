using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;

namespace InstagramDesktop.App.Controls;

/// <summary>A section of stickers. The user's own and recent ones first show two rows, so the others are not far away.</summary>
public sealed partial class StickerGroup : ObservableCollection<Sticker>
{
    private const int Few = 8;

    private readonly StickerSection _section;

    public StickerGroup(StickerSection section)
        : base(section.Stickers.Take(section.Icon is null ? Few : int.MaxValue)) => _section = section;

    public string Title => _section.Title;

    public Uri? Icon => _section.Icon;

    /// <summary>A clock or scissors, for what Instagram has no picture for.</summary>
    public string Glyph => Icon is not null ? "" : _section.IsRecent ? "\uE81C" : "\uE8C6";

    public bool HasMore => Count < _section.Stickers.Count;

    public void ShowAll()
    {
        foreach (var sticker in _section.Stickers.Skip(Count).ToArray())
        {
            Add(sticker);
        }

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(HasMore)));
    }
}

/// <summary>The user's recent and own stickers, GIPHY's popular ones and Instagram's packs. One press sends one.</summary>
public sealed partial class StickerPicker : UserControl
{
    private const double TitleHeight = 36;

    private readonly Chats _chats = App.Services.GetRequiredService<Chats>();
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(300) };

    public StickerPicker()
    {
        InitializeComponent();
        _typing.Tick += (_, _) =>
        {
            _typing.Stop();
            _ = FindAsync();
        };
        Unloaded += (_, _) => _typing.Stop();
        _ = FindAsync();
    }

    public event Action<Sticker>? Picked;

    private async Task FindAsync()
    {
        var words = Search.Text.Trim();
        IReadOnlyList<StickerSection> found = [];
        var problem = "No stickers found.";
        if (List.Items.Count == 0)
        {
            Status.Text = "Loading…";
        }

        try
        {
            found = await _chats.FindStickersAsync(words);
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            problem = ex is InstagramException ? ex.Message : "Instagram sent something the app could not read.";
        }

        if (words == Search.Text.Trim())
        {
            StickerGroup[] groups = [.. found.Select(section => new StickerGroup(section))];
            Status.Text = groups.Length == 0 ? problem : "";
            Sections.ItemsSource = groups;
            Sections.Visibility = Show.When(words.Length == 0 && groups.Length > 0);
            List.ItemsSource = new CollectionViewSource { IsSourceGrouped = true, Source = groups }.View;
        }
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        _typing.Stop();
        _typing.Start();
    }

    private void OnSectionClick(object sender, ItemClickEventArgs e) => GoTo((StickerGroup)e.ClickedItem);

    private void GoTo(StickerGroup group)
    {
        List.ScrollIntoView(group[0], ScrollIntoViewAlignment.Leading);

        // The title above the first sticker shall be seen as well.
        List.UpdateLayout();
        var scroller = Show.Child<ScrollViewer>(List);
        scroller?.ChangeView(null, scroller.VerticalOffset - TitleHeight, null, disableAnimation: true);
    }

    private void OnMoreClick(object sender, RoutedEventArgs e) => ((StickerGroup)((Button)sender).Tag).ShowAll();

    private void OnStickerClick(object sender, ItemClickEventArgs e) => Picked?.Invoke((Sticker)e.ClickedItem);
}
