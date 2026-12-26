using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>The user's collections, to look into one or to put a post into one. For the side panel.</summary>
public sealed partial class CollectionsBody : UserControl
{
    private readonly OwnContent _own = App.Services.GetRequiredService<OwnContent>();
    private readonly InstagramLists _lists = App.Services.GetRequiredService<InstagramLists>();
    private readonly PagedList<PostCollection> _collections;
    private readonly FeedPost? _post;

    /// <param name="post">The post to put into a collection, or null to look around.</param>
    public CollectionsBody(FeedPost? post)
    {
        InitializeComponent();
        _post = post;
        _collections = _lists.Collections();
        List.ItemsSource = _collections.Items;
        State.Source = _collections;
    }

    private async void OnCollectionClick(object sender, RoutedEventArgs e)
    {
        var collection = (PostCollection)((Button)sender).Tag;
        if (_post is null)
        {
            Show.Window.Push(typeof(GridPage), new PostGrid(collection.Name, _lists.InCollection(collection)) { Collection = collection });
        }
        else if (await _own.SetInCollectionAsync(collection, _post, isIn: true))
        {
            Show.Window.CloseSide();
        }
    }

    private async void OnNewClick(object sender, RoutedEventArgs e)
    {
        if (await Show.AskTextAsync(this, "New collection", "Name", "", "Create") is { Length: > 0 } name && await _own.CreateCollectionAsync(name, _post))
        {
            if (_post is null)
            {
                await _collections.RefreshAsync();
            }
            else
            {
                Show.Window.CloseSide();
            }
        }
    }
}
