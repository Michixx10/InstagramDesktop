using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using VirtualKey = Windows.System.VirtualKey;

namespace InstagramDesktop.App.Controls;

/// <summary>What the user can say to a friend who did something with a post: a message that only they get, or a like for their repost.</summary>
public sealed partial class FriendAnswer : UserControl
{
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly InboxFeed _inbox = App.Services.GetRequiredService<InboxFeed>();
    private readonly FeedPost _post;
    private readonly FriendAction _action;

    public FriendAnswer(FeedPost post, FriendAction action)
    {
        _post = post;
        _action = action;
        InitializeComponent();
        AutomationProperties.SetName(Box, $"Message to {action.Person.Username} about this");
        Show.WhileLoaded(this, () => { _actions.Changed += OnChanged; ShowLike(); }, () => _actions.Changed -= OnChanged);
    }

    /// <summary>The message is on its way.</summary>
    public event Action? Sent;

    private bool IsRepost => _action is { Kind: FriendActionKind.Reposted, Id.Length: > 0 };

    private async Task SendAsync()
    {
        if (string.IsNullOrWhiteSpace(Box.Text) || !SendButton.IsEnabled)
        {
            return;
        }

        // The words stay until Instagram has them.
        SendButton.IsEnabled = Box.IsEnabled = false;
        var text = Box.Text.Trim();
        var isSent = await (IsRepost ? _inbox.ReplyToRepostAsync(_action, text) : _inbox.ReplyToFriendAsync(_post, _action.Person, text));
        SendButton.IsEnabled = Box.IsEnabled = true;
        if (isSent)
        {
            Box.Text = "";
            Sent?.Invoke();
        }
    }

    private void OnChanged(string id)
    {
        if (id == _action.Id)
        {
            ShowLike();
        }
    }

    private void ShowLike()
    {
        var isLiked = _actions.IsLiked(_action);
        LikeButton.Visibility = Show.When(IsRepost && string.IsNullOrWhiteSpace(Box.Text));
        LikeIcon.Visibility = Show.Unless(isLiked);
        LikedIcon.Visibility = Show.When(isLiked);
        AutomationProperties.SetName(LikeButton, isLiked ? "Unlike repost" : "Like repost");
    }

    private void OnBoxChanged(object sender, TextChangedEventArgs e)
    {
        var hasText = !string.IsNullOrWhiteSpace(Box.Text);
        SendButton.Visibility = Show.When(hasText);
        LikeButton.Visibility = Show.When(IsRepost && !hasText);
    }

    private void OnBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            _ = SendAsync();
        }
    }

    private void OnSendClick(object sender, RoutedEventArgs e) => _ = SendAsync();

    private void OnLikeClick(object sender, RoutedEventArgs e)
    {
        _actions.ToggleLike(_action);
        Motion.ScaleTo((UIElement)LikeButton.Content, 1, from: 0.7f);
    }
}
