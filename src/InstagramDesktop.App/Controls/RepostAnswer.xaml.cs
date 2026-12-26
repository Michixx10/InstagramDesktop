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

/// <summary>What the user can say to someone's repost: a like, or a message that only they get.</summary>
public sealed partial class RepostAnswer : UserControl
{
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly InboxFeed _inbox = App.Services.GetRequiredService<InboxFeed>();
    private readonly FriendAction _repost;

    public RepostAnswer(FriendAction repost)
    {
        _repost = repost;
        InitializeComponent();
        AutomationProperties.SetName(Box, $"Message to {repost.Person.Username} about this repost");
        Show.WhileLoaded(this, () => { _actions.Changed += OnChanged; ShowLike(); }, () => _actions.Changed -= OnChanged);
    }

    /// <summary>The message is on its way.</summary>
    public event Action? Sent;

    private async Task SendAsync()
    {
        if (string.IsNullOrWhiteSpace(Box.Text) || !SendButton.IsEnabled)
        {
            return;
        }

        // The words stay until Instagram has them.
        SendButton.IsEnabled = Box.IsEnabled = false;
        var isSent = await _inbox.ReplyToRepostAsync(_repost, Box.Text.Trim());
        SendButton.IsEnabled = Box.IsEnabled = true;
        if (isSent)
        {
            Box.Text = "";
            Sent?.Invoke();
        }
    }

    private void OnChanged(string id)
    {
        if (id == _repost.Id)
        {
            ShowLike();
        }
    }

    private void ShowLike()
    {
        var isLiked = _actions.IsLiked(_repost);
        LikeIcon.Visibility = Show.Unless(isLiked);
        LikedIcon.Visibility = Show.When(isLiked);
        AutomationProperties.SetName(LikeButton, isLiked ? "Unlike repost" : "Like repost");
    }

    private void OnBoxChanged(object sender, TextChangedEventArgs e)
    {
        var hasText = !string.IsNullOrWhiteSpace(Box.Text);
        SendButton.Visibility = Show.When(hasText);
        LikeButton.Visibility = Show.Unless(hasText);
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
        _actions.ToggleLike(_repost);
        Motion.ScaleTo((UIElement)LikeButton.Content, 1, from: 0.7f);
    }
}
