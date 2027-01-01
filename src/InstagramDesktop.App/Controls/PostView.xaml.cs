using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace InstagramDesktop.App.Controls;

/// <summary>One post of the feed. The list reuses it for other posts while scrolling.</summary>
public sealed partial class PostView : UserControl
{
    private const int ShortCaptionLines = 2;

    public static readonly DependencyProperty PostProperty = DependencyProperty.Register(
        nameof(Post), typeof(FeedPost), typeof(PostView), new PropertyMetadata(null, (view, _) => ((PostView)view).OnPostChanged()));

    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();

    public PostView()
    {
        InitializeComponent();
        Look.Follow(this, static view =>
        {
            var isFlat = Look.Shapes.Posts == PostFrame.Flat;
            view.Frame.BorderThickness = isFlat ? new Thickness(0, 1, 0, 1) : new Thickness(1);
            view.Frame.CornerRadius = new CornerRadius(isFlat ? 0 : Look.Shapes.Round(16));
        });
        Show.AgeWhileLoaded(this, ShowAge);
        Loaded += (_, _) => PlaceFriends();
        Bar.MediaIndex = () => Media.Index;
        Bar.Changed += () =>
        {
            var likes = FeedText.Likes(_actions.Likes(Bar.Post!));
            Likes.Content = likes;
            Likes.Visibility = Show.WhenText(likes);
        };
    }

    public FeedPost? Post
    {
        get => (FeedPost?)GetValue(PostProperty);
        set => SetValue(PostProperty, value);
    }

    public MediaView MediaView => Media;

    public FriendBubbles FriendBubbles => Friends;

    private void ShowAge() => Show.Text(Age, Post is { } post ? $"• {FeedText.Age(post.TakenAt, DateTimeOffset.Now)}" : "");

    private void OnPostChanged()
    {
        Friends.Post = Post;
        if (Post is not { } post)
        {
            Media.Show([]);
            Bar.Post = null;
            return;
        }

        Avatar.Source = Show.SmallPicture(post.Avatar, 32);
        Show.Text(Username, post.Username);
        AutomationProperties.SetName(AuthorButton, $"Profile of {post.Username}");
        Verified.Visibility = Show.When(post.IsVerified);
        ShowAge();
        Show.Text(Note, post.Note);
        Sound.Set(post.Sound, post.SongId);

        // Only someone the user does not follow yet, or the feed would be full of these.
        Follow.Set(post.AuthorId, post.Username, post.IsFollowingAuthor == false ? false : null, hasRequested: false, post.ReadAt);
        Bar.Post = post;

        Translate.Set(post.TranslationId);
        ShowCaption(ShortCaptionLines);
        Comments.Content = FeedText.Comments(post.Comments);
        Comments.Visibility = post.Comments > 0 && !post.HasCommentsOff ? Visibility.Visible : Visibility.Collapsed;
        Media.Show(post.Media, post);
        PlaceFriends();
    }

    /// <summary>Above the dots of a post with several photos, and above the play bar.</summary>
    private void PlaceFriends()
    {
        if (Post is { } post)
        {
            Friends.Margin = new Thickness(14, 0, 60, (post.Media.Count > 1 ? 32 : 14) + (post.Media.Any(media => media.Video is not null) ? SeekBar.Space : 0));
        }
    }

    /// <summary>Asks for the song or sound of a video if its list left that out, as Explore does.</summary>
    public async Task FindSoundAsync()
    {
        if (Post is { Sound.Length: 0 } post && post.Media[0].Video is not null && await App.Services.GetRequiredService<InstagramLists>().ReadWholeAsync(post) is { } whole && Post == post)
        {
            Sound.Set(whole.Sound, whole.SongId);
        }
    }

    private void ShowCaption(int maxLines)
    {
        var caption = Translate.Pick(Post!.Caption);
        if (maxLines > 0)
        {
            // Line breaks would leave most of the short version empty.
            caption = string.Join(' ', caption.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }

        Caption.MaxLines = maxLines;
        Show.TextWithLinks(Caption, caption);

        // Windows does not always tell when one caption replaces another.
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, ShowMoreButton);
    }

    private void OnMenuOpening(object? sender, object e) => PostMenu.Fill((MenuFlyout)sender!, Post!, Media.Index);

    private void OnAuthorClick(object sender, RoutedEventArgs e) => Show.Window.Open($"/{Post!.Username}/");

    private void OnLikesClick(object sender, RoutedEventArgs e) => Bar.OpenLikes();

    private void OnCommentsClick(object sender, RoutedEventArgs e) => Show.Window.OpenComments(Post!);

    private void OnMediaDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        Media.UndoTap();
        Motion.Flash(Burst);
        Bar.Like();
    }

    private void OnCaptionTrimmed(TextBlock sender, IsTextTrimmedChangedEventArgs args) => ShowMoreButton();

    private void ShowMoreButton() => MoreButton.Visibility = Show.When(Caption.Visibility == Visibility.Visible && Caption.IsTextTrimmed);

    private void OnMoreClick(object sender, RoutedEventArgs e) => ShowCaption(maxLines: 0);

    private void OnTranslationToggled() => ShowCaption(Caption.MaxLines);
}
