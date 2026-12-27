using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>What the user can do with a post: like, comment, repost, send and save.</summary>
public sealed partial class PostBar : UserControl
{
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly InstagramLists _lists = App.Services.GetRequiredService<InstagramLists>();
    private bool _isVertical;

    public PostBar()
    {
        InitializeComponent();
        Show.WhileLoaded(this, () => { _actions.Changed += OnChanged; Update(); }, () => _actions.Changed -= OnChanged);
    }

    /// <summary>The user liked, saved or reposted this post, here or somewhere else.</summary>
    public event Action? Changed;

    public FeedPost? Post
    {
        get;
        set
        {
            field = value;
            Update();
        }
    }

    /// <summary>Tells which photo or video of the post is on screen.</summary>
    public Func<int> MediaIndex { get; set; } = () => 0;

    /// <summary>Stands next to a reel, with the numbers below the buttons.</summary>
    public bool IsVertical
    {
        get => _isVertical;
        set
        {
            _isVertical = value;
            var root = (Grid)Content;
            root.Children.Remove(SaveButton);
            Row.Children.Remove(SaveButton);
            (value ? Row.Children : root.Children).Add(SaveButton);
            Row.Orientation = value ? Orientation.Vertical : Orientation.Horizontal;
            Row.Spacing = value ? 12 : 8;
            foreach (var button in Row.Children.OfType<Button>())
            {
                button.HorizontalAlignment = HorizontalAlignment.Center;
            }

            Update();
        }
    }

    public void ToggleLike()
    {
        _actions.ToggleLike(Post!);
        Motion.ScaleTo(LikeIcons, 1, from: 0.7f);
    }

    /// <summary>Likes the post, and never takes a like back.</summary>
    public void Like()
    {
        if (!_actions.IsLiked(Post!))
        {
            ToggleLike();
        }
    }

    public void OpenLikes() => Show.Window.OpenSide("Likes", new PeopleBody(_lists.LikersOf(Post!.Id)));

    private void Update()
    {
        if (Post is not { } post)
        {
            return;
        }

        var isLiked = _actions.IsLiked(post);
        LikeIcon.Visibility = Show.Unless(isLiked);
        LikedIcon.Visibility = Show.When(isLiked);
        Rename(LikeButton, isLiked ? "Unlike" : "Like");
        var likes = _isVertical ? _actions.Likes(post) ?? 0 : 0;
        LikesButton.Content = FeedText.Count(likes);
        LikesButton.Visibility = Show.When(likes > 0);
        AutomationProperties.SetName(LikesButton, FeedText.Likes(likes));
        CommentButton.Visibility = Show.Unless(post.HasCommentsOff);
        Comments.Text = FeedText.Count(post.Comments);
        Comments.Visibility = Show.When(_isVertical && post.Comments > 0 && !post.HasCommentsOff);
        ShareButton.Visibility = RepostButton.Visibility = Show.When(post.CanShare);
        var isReposted = _actions.IsReposted(post);
        RepostedIcon.Visibility = Show.When(isReposted);
        Rename(RepostButton, isReposted ? "Remove repost" : "Repost");
        var isSaved = _actions.IsSaved(post);
        SavedIcon.Visibility = Show.When(isSaved);
        Rename(SaveButton, isSaved ? "Remove from saved" : "Save");
        Changed?.Invoke();
    }

    private static void Rename(Button button, string name)
    {
        AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, name);
    }

    private void OnChanged(string id)
    {
        if (Post?.Id == id)
        {
            Update();
        }
    }

    private void OnLikeClick(object sender, RoutedEventArgs e) => ToggleLike();

    private void OnLikesClick(object sender, RoutedEventArgs e) => OpenLikes();

    private void OnCommentClick(object sender, RoutedEventArgs e) => Show.Window.OpenComments(Post!);

    private void OnShareClick(object sender, RoutedEventArgs e) => Show.Window.OpenSide("Send", new ShareBody(Post!, MediaIndex()));

    private void OnRepostClick(object sender, RoutedEventArgs e)
    {
        _actions.ToggleRepost(Post!);
        Motion.ScaleTo((UIElement)RepostButton.Content, 1, from: 0.7f);
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        _actions.ToggleSave(Post!);
        Motion.ScaleTo((UIElement)SaveButton.Content, 1, from: 0.7f);
    }
}
