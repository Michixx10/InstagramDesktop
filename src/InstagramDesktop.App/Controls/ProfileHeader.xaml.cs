using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Who a profile belongs to: picture, numbers, biography and links.</summary>
public sealed partial class ProfileHeader : UserControl
{
    public static readonly DependencyProperty ProfileProperty = DependencyProperty.Register(
        nameof(Profile), typeof(UserProfile), typeof(ProfileHeader), new PropertyMetadata(null, (header, _) => ((ProfileHeader)header).OnProfileChanged()));

    private const string ViewPicture = "View profile picture";

    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly Stories _stories = App.Services.GetRequiredService<Stories>();
    private readonly InstagramLists _lists = App.Services.GetRequiredService<InstagramLists>();

    public ProfileHeader()
    {
        InitializeComponent();
        Look.Follow(this, static header => header.ShowShape());
        SizeChanged += (_, e) => VisualStateManager.GoToState(this, e.NewSize.Width >= 600 ? "Large" : "Small", useTransitions: false);
    }

    public UserProfile? Profile
    {
        get => (UserProfile?)GetValue(ProfileProperty);
        set => SetValue(ProfileProperty, value);
    }

    /// <summary>In the classic look the numbers stand in boxes, with the buttons right below them.</summary>
    private void ShowShape()
    {
        var hasCard = Look.Shapes.Profile != ProfileFrame.Open;
        var isClassic = Look.Shapes.Profile == ProfileFrame.Classic;
        Card.Visibility = Show.When(hasCard);
        Layout.Margin = new Thickness(hasCard ? 20 : 0);

        Counts.Spacing = isClassic ? 0 : 28;
        var padding = isClassic ? new Thickness(16, 8, 16, 8) : default;
        var corner = isClassic ? Look.Shapes.Round(8) : 0;
        PostsBox.Padding = FollowersButton.Padding = FollowingButton.Padding = padding;
        PostsBox.BorderThickness = new Thickness(isClassic ? 1 : 0);
        FollowersButton.BorderThickness = FollowingButton.BorderThickness = isClassic ? new Thickness(0, 1, 1, 1) : default;
        PostsBox.CornerRadius = new CornerRadius(corner, 0, 0, corner);
        FollowersButton.CornerRadius = new CornerRadius(isClassic ? 0 : 4);
        FollowingButton.CornerRadius = isClassic ? new CornerRadius(0, corner, corner, 0) : new CornerRadius(4);

        var (place, other) = isClassic ? (Top, Details) : (Details, Top);
        if (other.Children.Remove(Buttons))
        {
            place.Children.Add(Buttons);
        }

        Buttons.Margin = new Thickness(0, isClassic ? 0 : 12, 0, 0);
    }

    private void OnProfileChanged()
    {
        if (Profile is not { } profile)
        {
            return;
        }

        Avatar.Source = Show.SmallPicture(profile.Avatar, 148);
        AutomationProperties.SetName(AvatarButton, profile.HasStory ? "Open story" : ViewPicture);
        ToolTipService.SetToolTip(AvatarButton, profile.HasStory ? null : ViewPicture);
        NewStory.Visibility = profile.HasUnseenStory ? Visibility.Visible : Visibility.Collapsed;
        SeenStory.Visibility = profile.HasStory && !profile.HasUnseenStory ? Visibility.Visible : Visibility.Collapsed;
        Username.Text = profile.Username;
        Verified.Visibility = Show.When(profile.IsVerified);
        Posts.Text = FeedText.Count(profile.Posts);
        Followers.Text = FeedText.Count(profile.Followers);
        Following.Text = FeedText.Count(profile.Following);
        Show.Text(FullName, profile.FullName);
        Show.Text(About, string.Join(" • ", new[] { profile.Pronouns, profile.Category }.Where(text => text.Length > 0)));
        Show.TextWithLinks(Biography, profile.Biography);
        Links.Children.Clear();
        foreach (var link in profile.Links)
        {
            // The address, not a title, so the user sees where it leads.
            var text = new TextBlock { Text = (link.Host + link.AbsolutePath).TrimEnd('/'), TextTrimming = TextTrimming.CharacterEllipsis };
            var button = new HyperlinkButton { Content = text, Padding = new Thickness(0, 2, 0, 2) };
            if (link.Host is "www.instagram.com" or "instagram.com")
            {
                button.Click += (_, _) => Show.Window.Open(link.AbsolutePath.TrimEnd('/') + "/");
            }
            else
            {
                // Opens in the default browser.
                button.NavigateUri = link;
            }

            ToolTipService.SetToolTip(button, link.AbsoluteUri);
            Links.Children.Add(button);
        }

        Show.Text(RelationText, profile.FollowsYou ? "Follows you" : "");
        Follow.Set(profile.Id, profile.Username, profile.IsOwn ? null : profile.IsFollowing, profile.HasRequested, profile.ReadAt);
        MessageButton.Visibility = Show.Unless(profile.IsOwn);
        EditButton.Visibility = ArchiveButton.Visibility = Show.When(profile.IsOwn);
        FollowersButton.IsHitTestVisible = FollowersButton.IsTabStop = !profile.IsLocked;
        FollowingButton.IsHitTestVisible = FollowingButton.IsTabStop = !profile.IsLocked;
        AutomationProperties.SetName(FollowersButton, $"{Followers.Text} followers");
        AutomationProperties.SetName(FollowingButton, $"{Following.Text} following");
    }

    private void OnAvatarClick(object sender, RoutedEventArgs e)
    {
        if (!Profile!.HasStory)
        {
            OpenPicture();
            return;
        }

        var author = new StoryAuthor(Profile.Username, Profile.Avatar, Profile.HasUnseenStory) { Id = Profile.Id };
        Show.Window.OpenStories(author, [author]);
    }

    private void OpenPicture() => _ = Show.Window.OpenFaceAsync(this, Profile!.Username);

    private void OnFollowersClick(object sender, RoutedEventArgs e) => OpenPeople("Followers", _lists.FollowersOf, canRemove: Profile!.IsOwn);

    private void OnFollowingClick(object sender, RoutedEventArgs e) => OpenPeople("Following", _lists.FollowedBy);

    private void OpenPeople(string title, Func<string, string, PagedList<Person>> people, bool canRemove = false)
    {
        var id = Profile!.Id;
        Show.Window.OpenSide(title, new PeopleBody(people(id, ""), search => people(id, search), canRemove));
    }

    private void OnMessageClick(object sender, RoutedEventArgs e) => Show.Window.OpenChatWith(Profile!);

    private void OnEditClick(object sender, RoutedEventArgs e) => Show.Window.OpenSide("Edit profile", new EditProfileBody(Profile!));

    private void OnArchiveClick(object sender, RoutedEventArgs e) => Show.Window.Push(typeof(ArchivePage), _stories.Archive());

    private void OnMenuOpening(object? sender, object e)
    {
        var (menu, profile) = ((MenuFlyout)sender!, Profile!);
        menu.Items.Clear();
        if (profile.HasStory)
        {
            // Without a story, a press on the picture does this.
            Add(ViewPicture, "\uE8B9", OpenPicture);
        }

        if (profile.IsOwn)
        {
            Add("Your activity", "\uE81C", () => Show.Window.Push(typeof(YourActivityPage), new OwnActivity(_lists)));
        }

        Add("Copy link", "\uE71B", () => Show.Copy($"{InstagramSite.Origin}/{profile.Username}/"));
        if (!profile.IsOwn)
        {
            if (_actions.IsFollowing(profile.Id, profile.IsFollowing, profile.ReadAt))
            {
                AddSwitch("Add close friend", "Remove close friend", "\uE716", Relation.CloseFriend, profile.IsCloseFriend);
                AddSwitch("Add favorite", "Remove favorite", profile.IsFavorite ? "\uE735" : "\uE734", Relation.Favorite, profile.IsFavorite);
                AddSwitch("Mute posts", "Unmute posts", profile.HasMutedPosts ? "\uE767" : "\uE74F", Relation.MutedPosts, profile.HasMutedPosts);
                AddSwitch("Mute stories", "Unmute stories", profile.HasMutedStories ? "\uE767" : "\uE74F", Relation.MutedStories, profile.HasMutedStories);
                menu.Items.Add(new MenuFlyoutSeparator());
            }

            AddSwitch("Restrict", "Unrestrict", profile.IsRestricted ? "\uE785" : "\uE72E", Relation.Restricted, profile.IsRestricted);
            AddSwitch("Block", "Unblock", "\uE8F8", Relation.Blocked, profile.IsBlocked);
            menu.Items.Add(new MenuFlyoutSeparator());
        }

        Add(profile.IsOwn ? "Open on website" : "Report on website", "\uE774", () => Show.Window.OpenWebPage($"/{profile.Username}/"));

        void Add(string text, string glyph, Action action) => PostMenu.Add(menu, text, glyph, action);

        // Items with a check mark would leave an empty column at the left of the whole menu.
        void AddSwitch(string turnOn, string turnOff, string glyph, Relation relation, bool isOn) =>
            Add(isOn ? turnOff : turnOn, glyph, () => _ = SetAsync(profile, relation, !isOn));
    }

    private async Task SetAsync(UserProfile profile, Relation relation, bool isOn)
    {
        if (relation == Relation.Blocked && isOn
            && !await Show.ConfirmAsync(this, $"Block {profile.Username}?", "They can't find your profile or posts any more, and you stop following each other. Instagram doesn't tell them.", "Block"))
        {
            return;
        }

        if (await _actions.SetAsync(profile, relation, isOn))
        {
            await App.Services.GetRequiredService<Profiles>().Open(profile.Username).RefreshAsync();
        }
    }
}
