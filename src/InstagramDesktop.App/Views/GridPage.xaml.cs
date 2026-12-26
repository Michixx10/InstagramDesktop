using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace InstagramDesktop.App.Views;

/// <summary>What <see cref="GridPage"/> shows, such as a hashtag.</summary>
public sealed record PostGrid(string Title, PagedList<FeedPost> Posts)
{
    /// <summary>Set if these are the posts of one of the user's collections.</summary>
    public PostCollection? Collection { get; init; }

    /// <summary>How far the user had scrolled, so Back returns to the same place.</summary>
    public double Offset { get; set; }
}

/// <summary>A title and a grid of posts.</summary>
public sealed partial class GridPage : Page, INativePage
{
    private PostGrid _grid = null!;

    public GridPage() => InitializeComponent();

    public bool IsOnScreen { get; set; }

    public void GoToTopOrRefresh() => Show.TopOrRefresh(Scroller, _grid.Posts);

    public bool CloseTop() => false;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        _grid = (PostGrid)e.Parameter;
        Heading.Text = _grid.Title;
        RenameButton.Visibility = Show.WhenSet(_grid.Collection);
        Posts.SetSource(_grid.Posts);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => _grid.Offset = Scroller.VerticalOffset;

    private async void OnRenameClick(object sender, RoutedEventArgs e)
    {
        if (_grid.Collection is { } collection && await Show.AskTextAsync(this, "Rename collection", "Name", Heading.Text, "Rename") is { Length: > 0 } name
            && await App.Services.GetRequiredService<OwnContent>().RenameCollectionAsync(collection, name))
        {
            Heading.Text = name;
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_grid.Offset > 0)
        {
            // The grid has to know its height first.
            UpdateLayout();
            Scroller.ChangeView(null, _grid.Offset, null, disableAnimation: true);
        }
    }
}
