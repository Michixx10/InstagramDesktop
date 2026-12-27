using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Creation;
using InstagramDesktop.Core.Integration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace InstagramDesktop.App.Controls;

/// <summary>A saved draft in the list.</summary>
public sealed partial class DraftTile(SavedDraft draft) : ObservableObject
{
    public SavedDraft Draft => draft;

    public bool IsVideo => draft.Items is [{ IsVideo: true }, ..];

    public string Label => $"{Kind} • {FeedText.Age(draft.At, DateTimeOffset.Now)}";

    public string Name => $"Open draft: {Label}. {draft.Caption}";

    public string DeleteName => $"Delete draft: {Label}";

    /// <summary>Null until it is read, or if that is not possible any more.</summary>
    [ObservableProperty]
    public partial ImageSource? Picture { get; set; }

    private string Kind => draft.IsStory
        ? draft.Items.Count > 1 ? $"{draft.Items.Count} stories" : "Story"
        : draft.Items.Count > 1 ? $"Post of {draft.Items.Count}" : IsVideo ? "Reel" : "Post";
}

/// <summary>The posts and stories that were put aside, to go on with or to delete.</summary>
public sealed partial class DraftList : UserControl
{
    private readonly Publisher _publisher = App.Services.GetRequiredService<Publisher>();
    private readonly ObservableCollection<DraftTile> _tiles = [];

    public DraftList()
    {
        InitializeComponent();
        Tiles.ItemsSource = _tiles;
        Show.WhileLoaded(this, () =>
        {
            _publisher.PropertyChanged += OnPublisherChanged;
            _ = ShowDraftsAsync();
        }, () => _publisher.PropertyChanged -= OnPublisherChanged);
    }

    private void OnPublisherChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Publisher.Saved))
        {
            _ = ShowDraftsAsync();
        }
    }

    private async Task ShowDraftsAsync()
    {
        _publisher.Saved.Select(draft => new DraftTile(draft)).ToArray().MergeInto(_tiles, tile => tile.Draft.Id, tile => $"{tile.Draft.At:O}|{tile.Label}");
        foreach (var tile in _tiles.Where(tile => tile.Picture is null).ToArray())
        {
            tile.Picture = await _publisher.PreviewAsync(tile.Draft);
        }
    }

    private void OnOpenClick(object sender, RoutedEventArgs e) => _ = _publisher.OpenDraftAsync(((DraftTile)((Button)sender).Tag).Draft);

    private async void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        var draft = ((DraftTile)((Button)sender).Tag).Draft;
        if (await Show.ConfirmAsync(this, "Delete this draft?", "It is only on this PC, so it can't be brought back. Your own files stay.", "Delete"))
        {
            _publisher.DeleteDraft(draft);
        }
    }
}
