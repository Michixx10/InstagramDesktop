using System.Collections.ObjectModel;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace InstagramDesktop.App.Controls;

/// <summary>A grid of posts. Pressing one opens it on top of the page.</summary>
public sealed partial class MediaGrid : UserControl
{
    private ObservableCollection<FeedPost> _posts = [];

    private int _columns = 3;

    public MediaGrid()
    {
        InitializeComponent();
        Look.Follow(this, static grid => grid.ShowShape());
    }

    /// <summary>Three, unless a page wants more. A theme can say something else.</summary>
    public int Columns
    {
        set
        {
            _columns = value;
            ShowShape();
        }
    }

    public string EmptyTitle
    {
        set => State.Title = value;
    }

    public string EmptyText
    {
        set => State.Text = value;
    }

    public void SetSource(PagedList<FeedPost> posts) => SetSource(posts.Items, posts);

    /// <summary>Shows posts that another list loads.</summary>
    public void SetSource(ObservableCollection<FeedPost> posts, IPagedList state)
    {
        _posts = posts;
        Tiles.ItemsSource = posts;
        State.Source = state;
    }

    public static string TileName(FeedPost post)
    {
        if (post.Username.Length == 0)
        {
            return post.Media[0].Description;
        }

        var kind = post.Media.Count > 1 ? $"Post with {post.Media.Count} photos or videos" : post.Media[0].Video is null && !post.IsReel ? "Photo" : "Video";
        return $"{(post.IsPinned ? "Pinned. " : "")}{kind} by {post.Username}{(post.IsWhole ? $", {FeedText.Age(post.TakenAt, DateTimeOffset.Now)}" : "")}. {post.Media[0].Description}";
    }

    public static ImageSource? TilePicture(FeedPost post) => Show.Picture(post.Media[0].Image, Look.Shapes.Columns == ThemeShapes.FewestColumns ? 465 : 310);

    /// <summary>The icon in the corner of a tile, or empty for a single photo.</summary>
    public static string TileMark(FeedPost post) =>
        post.IsPinned ? "\uE840" : post.Media.Count > 1 ? "\uE8B9" : post.Media[0].Video is null && !post.IsReel ? "" : "\uF5B0";

    public static Visibility WhenMarked(FeedPost post) => Show.WhenText(TileMark(post));

    public static string TileNumbers(FeedPost post) => string.Join(
        "     ",
        new[]
        {
            post.Plays is > 0 and var plays ? $"{FeedText.Count(plays)} plays" : "",
            post.Likes is > 0 and var likes ? $"{FeedText.Count(likes)} likes" : "",
            post.Comments > 0 ? $"{FeedText.Count(post.Comments)} comments" : "",
        }.Where(text => text.Length > 0).Take(2));

    private void ShowShape()
    {
        var (shapes, layout) = (Look.Shapes, (UniformGridLayout)Tiles.Layout);
        layout.MaximumRowsOrColumns = shapes.Columns > 0 ? shapes.Columns : _columns;
        layout.MinColumnSpacing = layout.MinRowSpacing = shapes.Gap;

        // Only the ratio counts, because the tiles share all the space there is.
        layout.MinItemHeight = layout.MinItemWidth * (shapes.Tiles == TileShape.Square ? 1 : 4 / 3d);
    }

    private void OnTileClick(object sender, RoutedEventArgs e) => Show.Window.OpenPost((FeedPost)((Button)sender).Tag, _posts);

    private void OnTileOpened(object sender, RoutedEventArgs e) => Motion.FadeIn((UIElement)sender);

    private void OnTileEntered(object sender, PointerRoutedEventArgs e) => ShowNumbers(sender, true);

    private void OnTileExited(object sender, PointerRoutedEventArgs e) => ShowNumbers(sender, false);

    private static void ShowNumbers(object tile, bool isOver) => Motion.FadeTo(((Grid)((Button)tile).Content).Children[2], isOver ? 1 : 0);
}
