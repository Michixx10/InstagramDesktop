using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.UI.Core;
using VirtualKey = Windows.System.VirtualKey;

namespace InstagramDesktop.App.Controls;

/// <summary>What the user can do with a post: like, comment, repost, send and save.</summary>
public sealed partial class PostBar : UserControl
{
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly InstagramLists _lists = App.Services.GetRequiredService<InstagramLists>();
    private readonly DispatcherTimer _opening = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer _closing = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool _isVertical;

    // The user's collections, while the mouse rests on the save button or on them.
    private Flyout? _card;

    public PostBar()
    {
        InitializeComponent();
        Look.Follow(this, static bar => bar.ShowShape());
        _opening.Tick += (_, _) => OpenCollections();
        _closing.Tick += (_, _) => CloseIfUnused();

        // A reel that slides away keeps its post.
        IsEnabledChanged += (_, _) => CloseCollections();
        Show.WhileLoaded(
            this,
            () =>
            {
                _actions.Changed += OnChanged;
                Update();
            },
            () =>
            {
                _actions.Changed -= OnChanged;
                CloseCollections();
            });
    }

    /// <summary>The user liked, saved or reposted this post, here or somewhere else.</summary>
    public event Action? Changed;

    public FeedPost? Post
    {
        get;
        set
        {
            if (field?.Id != value?.Id)
            {
                CloseCollections();
            }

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

            ShowShape();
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

    /// <summary>Icons, or small buttons with words as in 2012. There is no room for words beside a reel.</summary>
    private void ShowShape()
    {
        var hasWords = !_isVertical && Look.Shapes.Buttons == PostButtons.Words;
        LikeWord.Visibility = CommentWord.Visibility = Show.When(hasWords);
        foreach (var button in new[] { LikeButton, CommentButton, RepostButton, ShareButton, SaveButton })
        {
            button.Style = (Style)Application.Current.Resources[hasWords ? "PostButtonStyle" : "PlainButtonStyle"];
            button.Padding = hasWords ? new Thickness(10, 4, 10, 4) : new Thickness(4);
        }

        var size = hasWords ? 16 : 24;
        LikeIcon.FontSize = LikedIcon.FontSize = CommentIcon.FontSize = RepostIcon.FontSize = RepostedIcon.FontSize = SaveIcon.Width = SaveIcon.Height = size;
        ShareIcon.FontSize = hasWords ? 15 : 22;
    }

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
        CloseCollections();
        _actions.ToggleSave(Post!);
        Motion.ScaleTo((UIElement)SaveButton.Content, 1, from: 0.7f);
    }

    private void OnSavePointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _closing.Stop();
        if (_card is null && e.Pointer.PointerDeviceType == PointerDeviceType.Mouse)
        {
            _opening.Start();
        }
    }

    private void OnSavePointerExited(object sender, PointerRoutedEventArgs e)
    {
        _opening.Stop();
        CloseSoon(e);
    }

    private void CloseSoon(PointerRoutedEventArgs e)
    {
        // A finger that scrolls the list leaves the card each time it is lifted.
        if (_card is not null && e.Pointer.PointerDeviceType == PointerDeviceType.Mouse)
        {
            _closing.Start();
        }
    }

    private void OpenCollections()
    {
        _opening.Stop();
        if (Post is null || SaveButton.IsPressed)
        {
            return;
        }

        var card = new Flyout
        {
            FlyoutPresenterStyle = new Style(typeof(FlyoutPresenter))
            {
                BasedOn = (Style)Application.Current.Resources["GlassFlyoutStyle"],
                Setters = { new Setter(PaddingProperty, new Thickness(0)), new Setter(CornerRadiusProperty, new CornerRadius(12)) },
            },
        };
        var body = new CollectionsBody(Post, card);
        body.PointerEntered += (_, _) => _closing.Stop();
        body.PointerExited += (_, e) => CloseSoon(e);
        card.Content = body;
        var root = XamlRoot.Content;
        root.PreviewKeyDown += OnKeyWhileOpen;
        card.Closed += (_, _) =>
        {
            root.PreviewKeyDown -= OnKeyWhileOpen;
            Rename(SaveButton, AutomationProperties.GetName(SaveButton));
            if (_card == card)
            {
                _card = null;
            }
        };
        _card = card;

        // Otherwise it would appear on top of the card a moment later.
        ToolTipService.SetToolTip(SaveButton, null);

        // This way the focus stays where the user types, and the page behind still scrolls and takes clicks.
        card.ShowAt(SaveButton, new FlyoutShowOptions
        {
            Placement = _isVertical ? FlyoutPlacementMode.LeftEdgeAlignedBottom : FlyoutPlacementMode.TopEdgeAlignedRight,
            ShowMode = FlyoutShowMode.Transient,
        });
    }

    private void CloseCollections()
    {
        _opening.Stop();
        _closing.Stop();
        _card?.Hide();
        _card = null;
    }

    private void CloseIfUnused()
    {
        // The mouse can leave the card while it drags the scroll bar.
        if (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.LeftButton).HasFlag(CoreVirtualKeyStates.Down))
        {
            return;
        }

        _closing.Stop();
        if (!IsKeyboardInCard())
        {
            CloseCollections();
        }
    }

    private bool IsKeyboardInCard() =>
        FocusManager.GetFocusedElement(XamlRoot) is Control { FocusState: FocusState.Keyboard } focused && Show.Parent<CollectionsBody>(focused) is { } body && body == _card?.Content;

    /// <summary>The card does not take the focus, so its keys are read on the page.</summary>
    private void OnKeyWhileOpen(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            CloseCollections();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Tab && !IsKeyboardInCard() && _card is { } card && FocusManager.FindFirstFocusableElement(card.Content) is Control first)
        {
            e.Handled = first.Focus(FocusState.Keyboard);
        }
    }
}
