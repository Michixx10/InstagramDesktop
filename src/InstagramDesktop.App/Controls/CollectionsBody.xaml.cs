using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>The user's collections, to look into one or to put a post into one. For the side panel, or for a small card.</summary>
public sealed partial class CollectionsBody : UserControl
{
    private readonly OwnContent _own = App.Services.GetRequiredService<OwnContent>();
    private readonly InstagramLists _lists = App.Services.GetRequiredService<InstagramLists>();
    private readonly PagedList<PostCollection> _collections;
    private readonly FeedPost? _post;
    private readonly Flyout? _card;

    /// <param name="post">The post to put into a collection, or null to look around.</param>
    /// <param name="card">The card this stands in, or null in the side panel.</param>
    public CollectionsBody(FeedPost? post, Flyout? card = null)
    {
        InitializeComponent();
        _post = post;
        _card = card;
        if (card is null)
        {
            _collections = _lists.Collections();
        }
        else
        {
            // It opens so often that it does not ask Instagram every time.
            _collections = App.Services.GetRequiredService<PostActions>().Collections();
            (Width, Height) = (260, 280);
            CardHead.Visibility = Visibility.Visible;
            NewButton.Visibility = Visibility.Collapsed;
            Rows.Padding = new Thickness(16, 0, 16, 0);
            State.IsSmall = true;
        }

        List.ItemsSource = _collections.Items;
        State.Source = _collections;
    }

    private void OnCoverLoading(FrameworkElement sender, object args) => sender.Width = sender.Height = _card is null ? 56 : 40;

    private async void OnCollectionClick(object sender, RoutedEventArgs e)
    {
        var collection = (PostCollection)((Button)sender).Tag;
        _card?.Hide();
        if (_post is null)
        {
            Show.Window.Push(typeof(GridPage), new PostGrid(collection.Name, _lists.InCollection(collection)) { Collection = collection });
        }
        else if (await _own.SetInCollectionAsync(collection, _post, isIn: true) && _card is null)
        {
            Show.Window.CloseSide();
        }
    }

    private async void OnNewClick(object sender, RoutedEventArgs e)
    {
        // Once the card is closed, this is no longer in the window.
        var owner = _card?.Target ?? this;
        _card?.Hide();
        if (await Show.AskTextAsync(owner, "New collection", "Name", "", "Create") is { Length: > 0 } name && await _own.CreateCollectionAsync(name, _post))
        {
            if (_post is null)
            {
                await _collections.RefreshAsync();
            }
            else if (_card is null)
            {
                Show.Window.CloseSide();
            }
        }
    }
}
