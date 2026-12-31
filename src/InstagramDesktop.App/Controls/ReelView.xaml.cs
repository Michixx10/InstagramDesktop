using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace InstagramDesktop.App.Controls;

/// <summary>One reel, as tall as its space, with its buttons on the right.</summary>
public sealed partial class ReelView : UserControl
{
    public ReelView()
    {
        InitializeComponent();
        Bar.MediaIndex = () => Media.Index;
    }

    public FeedPost? Post
    {
        get;
        set
        {
            if (field?.Id == value?.Id)
            {
                return;
            }

            field = value;
            Visibility = Show.WhenSet(value);
            Media.Show(value?.Media ?? [], value);
            Friends.Post = value;
            if (value is null)
            {
                return;
            }

            Avatar.Source = Show.SmallPicture(value.Avatar, 32);
            Username.Text = value.Username;
            AutomationProperties.SetName(AuthorButton, $"Profile of {value.Username}");
            Verified.Visibility = Show.When(value.IsVerified);
            Follow.Set(value.AuthorId, value.Username, value.IsFollowingAuthor == false ? false : null, hasRequested: false, value.ReadAt);
            Sound.Set(value.Sound, value.SongId);
            Bar.Post = value;
            Translate.Set(value.TranslationId);
            ShowCaption(isWhole: false);
        }
    }

    public MediaView MediaView => Media;

    public FriendBubbles FriendBubbles => Friends;

    public void ToggleLike() => Bar.ToggleLike();

    private void ShowCaption(bool isWhole)
    {
        var caption = Translate.Pick(Post!.Caption);
        Caption.MaxLines = isWhole ? 14 : 1;
        Caption.Text = isWhole ? caption : string.Join(' ', caption.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        CaptionButton.Visibility = Show.WhenText(caption);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        // In a narrow window the video moves left, so its buttons still fit.
        var isNarrow = e.NewSize.Width < 480;
        Balance.Width = new GridLength(isNarrow ? 0 : 48);
        Stage.Width = Math.Max(120, Math.Min(e.NewSize.Width - (isNarrow ? 80 : 144), e.NewSize.Height * 9 / 16));
        Stage.Height = Math.Min(e.NewSize.Height, Stage.Width * 16 / 9);
    }

    private void OnMediaDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        Media.UndoTap();
        Motion.Flash(Burst);
        Bar.Like();
    }

    private void OnVideoShown(bool isShown) => Follow.IsOverVideo = isShown;

    private void OnMoreClick(object sender, RoutedEventArgs e) => FlyoutBase.ShowAttachedFlyout(MenuCorner);

    private void OnMenuOpening(object? sender, object e) => PostMenu.Fill((MenuFlyout)sender!, Post!, Media.Index);

    private void OnAuthorClick(object sender, RoutedEventArgs e) => Show.Window.Open($"/{Post!.Username}/");

    private void OnCaptionClick(object sender, RoutedEventArgs e) => ShowCaption(Caption.MaxLines == 1);

    private void OnTranslationToggled() => ShowCaption(Caption.MaxLines > 1);
}
