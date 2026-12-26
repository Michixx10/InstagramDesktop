using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Follows someone, and shows whether the user does. Unfollowing takes a second press.</summary>
public sealed partial class FollowButton : UserControl
{
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private string _id = "";
    private string _username = "";
    private bool _wasFollowing;
    private bool _wasRequested;
    private DateTimeOffset _readAt;

    public FollowButton()
    {
        InitializeComponent();
        Show.WhileLoaded(this, () => { _actions.Changed += OnChanged; Update(); }, () => _actions.Changed -= OnChanged);
    }

    /// <summary>Hides itself if this data does not say whether the user follows them, or if it is the user.</summary>
    public void Set(string id, string username, bool? isFollowing, bool hasRequested, DateTimeOffset readAt = default)
    {
        (_id, _username, _wasFollowing, _wasRequested, _readAt) = (id, username, isFollowing == true, hasRequested, readAt);
        Visibility = Show.When(id.Length > 0 && isFollowing is not null && username != _actions.OwnUsername);
        Update();
    }

    private void Update()
    {
        var isFollowing = _actions.IsFollowing(_id, _wasFollowing || _wasRequested, _readAt);
        var hasRequested = isFollowing && (_actions.HasRequested(_id) || (_wasRequested && !_wasFollowing));
        Follow.Visibility = Show.Unless(isFollowing);
        Following.Visibility = Show.When(isFollowing);
        Following.Content = hasRequested ? "Requested" : "Following";
        Unfollow.Text = hasRequested ? "Cancel request" : "Unfollow";
        AutomationProperties.SetName(Follow, $"Follow {_username}");
        AutomationProperties.SetName(Following, $"{Following.Content}, {_username}");
    }

    private void OnChanged(string id)
    {
        if (id == _id)
        {
            Update();
        }
    }

    private void OnFollowClick(object sender, RoutedEventArgs e) => _actions.SetFollowing(_id, true);

    private void OnUnfollowClick(object sender, RoutedEventArgs e) => _actions.SetFollowing(_id, false);
}
