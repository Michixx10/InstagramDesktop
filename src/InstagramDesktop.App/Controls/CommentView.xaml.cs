using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace InstagramDesktop.App.Controls;

/// <summary>One comment. The list reuses it for other comments while scrolling.</summary>
public sealed partial class CommentView : UserControl
{
    public static readonly DependencyProperty CommentProperty = DependencyProperty.Register(
        nameof(Comment), typeof(Comment), typeof(CommentView), new PropertyMetadata(null, (view, _) => ((CommentView)view).OnCommentChanged()));

    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();

    public CommentView()
    {
        InitializeComponent();
        Show.WhileLoaded(this, () => { _actions.Changed += OnChanged; ShowLike(); ShowPin(); }, () => _actions.Changed -= OnChanged);
        Show.AgeWhileLoaded(this, ShowAge);
    }

    public Comment? Comment
    {
        get => (Comment?)GetValue(CommentProperty);
        set => SetValue(CommentProperty, value);
    }

    private CommentsBody? List => Show.Parent<CommentsBody>(this);

    private void ShowAge() => Show.Text(Age, Comment is { } comment ? $"• {FeedText.Age(comment.WrittenAt, DateTimeOffset.Now)}" : "");

    private void OnCommentChanged()
    {
        if (Comment is not { } comment)
        {
            return;
        }

        Layout.Padding = new Thickness(comment.ParentId.Length > 0 ? 44 : 0, 10, 0, 10);
        Avatar.Source = Show.SmallPicture(comment.Avatar, 32);
        AuthorButton.Content = comment.Username;
        AutomationProperties.SetName(AuthorButton, $"Profile of {comment.Username}");
        Verified.Visibility = Show.When(comment.IsVerified);
        ShowAge();
        Translate.Set(comment.HasTranslation ? comment.Id : "");
        Show.TextWithLinks(Body, Translate.Pick(comment.Text));
        Body.Visibility = Show.When(comment.Text.Length > 0);
        Gif.Source = comment.Gif is null ? null : new BitmapImage { AutoPlay = Motion.CanMove, UriSource = comment.Gif };
        GifBox.Visibility = Show.When(comment.Gif is not null);
        Photo.Visibility = Show.When(comment.HasPhoto);
        AutomationProperties.SetName(ReplyButton, $"Reply to {comment.Username}");
        DeleteButton.Visibility = Show.When(comment.Username == _actions.OwnUsername);
        Replies.Content = comment.IsOpen ? "Hide replies" : FeedText.Replies(comment.Replies);
        Replies.Visibility = Show.When(comment.Replies > 0);
        ShowLike();
        ShowPin();
    }

    private void ShowPin()
    {
        if (Comment is { } comment)
        {
            Pinned.Visibility = Show.When(comment.IsPinned);
            PinButton.Content = comment.IsPinned ? "Unpin" : "Pin";
            PinButton.Visibility = Show.When(comment.ParentId.Length == 0 && List?.Feed.Post.Username == _actions.OwnUsername);
        }
    }

    private void ShowLike()
    {
        if (Comment is not { } comment)
        {
            return;
        }

        var isLiked = _actions.IsLiked(comment);
        LikeIcon.Visibility = Show.Unless(isLiked);
        LikedIcon.Visibility = Show.When(isLiked);
        AutomationProperties.SetName(LikeButton, isLiked ? "Unlike comment" : "Like comment");
        Show.Text(Likes, FeedText.Likes(_actions.Likes(comment)));
    }

    private void OnChanged(string id)
    {
        if (Comment?.Id == id)
        {
            ShowLike();
        }
    }

    private void OnAuthorClick(object sender, RoutedEventArgs e) => Show.Window.Open($"/{Comment!.Username}/");

    private void OnLikeClick(object sender, RoutedEventArgs e)
    {
        _actions.ToggleLike(Comment!, List!.Feed.Post);
        Motion.ScaleTo(_actions.IsLiked(Comment!) ? LikedIcon : LikeIcon, 1, from: 0.7f);
    }

    private void OnTranslationToggled() => Show.TextWithLinks(Body, Translate.Pick(Comment!.Text));

    private void OnReplyClick(object sender, RoutedEventArgs e) => List!.Reply(Comment!);

    private void OnRepliesClick(object sender, RoutedEventArgs e) => _ = List!.Feed.ToggleRepliesAsync(Comment!);

    private void OnPinClick(object sender, RoutedEventArgs e) => _ = List!.Feed.SetPinnedAsync(Comment!, !Comment!.IsPinned);

    private async void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        var (list, comment) = (List!, Comment!);
        if (await Show.ConfirmAsync(this, "Delete this comment?", "It disappears from Instagram, together with the replies to it.", "Delete"))
        {
            await list.Feed.DeleteAsync(comment);
        }
    }
}
