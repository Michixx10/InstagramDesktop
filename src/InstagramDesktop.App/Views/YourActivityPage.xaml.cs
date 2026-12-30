using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace InstagramDesktop.App.Views;

/// <summary>What <see cref="YourActivityPage"/> shows. It keeps the place, so Back returns to it.</summary>
public sealed class OwnActivity(InstagramLists lists)
{
    public PagedList<FeedPost> Likes { get; } = lists.Liked();

    public PagedList<WrittenComment> Comments { get; } = lists.Written();

    public int Tab { get; set; }

    public double Offset { get; set; }
}

/// <summary>What the user has liked and written.</summary>
public sealed partial class YourActivityPage : Page, INativePage
{
    private OwnActivity _activity = null!;

    public YourActivityPage() => InitializeComponent();

    public bool IsOnScreen { get; set; }

    public static ImageSource? PictureOf(WrittenComment comment) => Show.SmallPicture(comment.PostPicture, 56);

    public static string PlaceOf(WrittenComment comment) => string.Join(" • ", new[] { comment.PostAuthor.Length > 0 ? $"On a post by {comment.PostAuthor}" : "", comment.Age }.Where(text => text.Length > 0));

    public static string Describe(WrittenComment comment) => $"{comment.Text}. {PlaceOf(comment)}";

    public void GoToTopOrRefresh() => Show.TopOrRefresh(Scroller, _activity.Tab == 0 ? _activity.Likes : _activity.Comments);

    public bool CloseTop() => false;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        _activity = (OwnActivity)e.Parameter;
        Likes.SetSource(_activity.Likes);
        List.ItemsSource = _activity.Comments.Items;
        Tabs.SelectedItem = Tabs.Items[_activity.Tab];
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => _activity.Offset = Scroller.VerticalOffset;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // The list has to know its height first.
        UpdateLayout();
        Scroller.ChangeView(null, _activity.Offset, null, disableAnimation: true);
    }

    private void OnTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var tab = Math.Max(0, sender.Items.IndexOf(sender.SelectedItem));
        if (tab != _activity.Tab)
        {
            _activity.Tab = tab;
            Scroller.ChangeView(null, 0, null, disableAnimation: true);
        }

        Likes.Visibility = Show.When(tab == 0);
        Comments.Visibility = Show.When(tab == 1);

        // Not before the user wants to see them, because it asks Instagram.
        State.Source = tab == 1 ? _activity.Comments : null;
    }

    private void OnCommentClick(object sender, RoutedEventArgs e) => Show.Window.Open($"/p/{((WrittenComment)((Button)sender).Tag).PostCode}/");
}
