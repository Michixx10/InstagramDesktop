using System.Numerics;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using VirtualKey = Windows.System.VirtualKey;

namespace InstagramDesktop.App.Controls;

/// <summary>One post on top of a page. Opened from a grid, it can move to the posts next to it.</summary>
public sealed partial class PostPanel : UserControl
{
    private readonly InstagramLists _lists = App.Services.GetRequiredService<InstagramLists>();
    private IReadOnlyList<FeedPost> _around = [];
    private Control? _opener;
    private string _code = "";
    private string _id = "";

    public PostPanel() => InitializeComponent();

    public bool IsOpen { get; private set; }

    public event Action? OpenChanged;

    /// <summary>False while something covers it, so no video plays unseen.</summary>
    public bool IsOnScreen
    {
        get;
        set
        {
            field = value;
            View.MediaView.IsActive = value && IsOpen;
        }
    }

    public void Open(FeedPost post, IReadOnlyList<FeedPost>? around = null)
    {
        Appear(post.Code);
        _around = around ?? [];
        ShowPost(post, from: new Vector3(0, 24, 0));
    }

    /// <summary>Opens a post that the app only knows by the code in its address.</summary>
    /// <param name="slideId">The photo or video to start at, as in <see cref="PostMedia.Id"/>, or empty for the first one.</param>
    public Task OpenAsync(string code, string slideId = "")
    {
        Appear(code);
        _around = [];
        ShowPost(null, default);
        return LoadAsync(code, slideId, from: new Vector3(0, 24, 0));
    }

    private async Task LoadAsync(string code, string slideId, Vector3 from)
    {
        Ring.Visibility = Visibility.Visible;
        Ring.IsBusy = true;
        FeedPost? post = null;
        var problem = "This post can't be shown. It may be deleted, or not visible to you.";
        try
        {
            post = await _lists.PostAsync(code);
        }
        catch (Exception ex) when (ex is InstagramException or System.Text.Json.JsonException)
        {
            problem = "This post could not be loaded.";
        }

        if (!IsOpen || _code != code)
        {
            return;
        }

        Ring.IsBusy = false;
        Ring.Visibility = Visibility.Collapsed;
        if (post is not null)
        {
            ShowPost(post, from, isLoaded: true);
            if (slideId.Length > 0)
            {
                View.MediaView.StartAt(slideId);
            }
        }
        else
        {
            ProblemText.Text = problem;
            Problem.Visibility = Visibility.Visible;
        }
    }

    /// <summary>Returns false if it was closed already.</summary>
    public bool Close()
    {
        if (!IsOpen)
        {
            return false;
        }

        IsOpen = false;
        IsHitTestVisible = false;
        View.MediaView.IsActive = false;
        Motion.FadeOut(
            this,
            () =>
            {
                // Another post may have opened in the meantime.
                if (!IsOpen)
                {
                    Visibility = Visibility.Collapsed;
                    View.Post = null;
                }
            },
            milliseconds: 150);
        OpenChanged?.Invoke();

        // Last, because the comments close too and give the focus back to this post.
        _opener?.Focus(FocusState.Programmatic);
        return true;
    }

    private void Appear(string code)
    {
        // First, because a side panel that closes gives the focus back.
        Show.Window.OnPostChanging();
        _code = code;
        if (IsOpen)
        {
            return;
        }

        _opener = FocusManager.GetFocusedElement(XamlRoot) as Control;
        IsOpen = true;
        Visibility = Visibility.Visible;
        IsHitTestVisible = true;
        Motion.FadeIn(this);
        CloseButton.Focus(FocusState.Programmatic);
        OpenChanged?.Invoke();
    }

    /// <param name="isLoaded">Nothing knows more about the post, so it is shown as it is.</param>
    private void ShowPost(FeedPost? post, Vector3 from, bool isLoaded = false)
    {
        Problem.Visibility = Visibility.Collapsed;
        Ring.Visibility = Visibility.Collapsed;

        var isWhole = post is not null && (isLoaded || post.IsWhole);
        Card.Visibility = Show.When(isWhole);
        View.Post = isWhole ? post : null;
        _id = post?.Id ?? "";
        var place = Place();
        PreviousButton.Visibility = Show.When(place > 0);
        NextButton.Visibility = Show.When(place >= 0 && place < _around.Count - 1);
        if (post is null)
        {
            return;
        }

        _code = post.Code;
        if (!isWhole)
        {
            _ = LoadAsync(_code, "", from);
            return;
        }

        Scroller.ChangeView(null, 0, null, disableAnimation: true);
        Motion.Enter(Card, from);
        View.MediaView.IsActive = IsOnScreen;
        _ = View.FriendBubbles.ShowAsync(() => IsOpen && View.Post == post);
        _ = View.FindSoundAsync();
        Show.Window.OnPostShown(post);
    }

    private int Place()
    {
        for (var i = 0; i < _around.Count; i++)
        {
            if (_around[i].Id == _id)
            {
                return i;
            }
        }

        return -1;
    }

    private void Move(int step)
    {
        if (Place() is >= 0 and var place && place + step >= 0 && place + step < _around.Count)
        {
            Show.Window.OnPostChanging();
            ShowPost(_around[place + step], from: new Vector3(24 * step, 0, 0));
        }
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        // The photos of a post use these keys first.
        if (e.Key is VirtualKey.Left or VirtualKey.Right && e.OriginalSource is not TextBox)
        {
            Move(e.Key == VirtualKey.Right ? 1 : -1);
            e.Handled = true;
        }
    }

    private void OnPreviousClick(object sender, RoutedEventArgs e) => Move(-1);

    private void OnNextClick(object sender, RoutedEventArgs e) => Move(1);

    private void OnCardTapped(object sender, TappedRoutedEventArgs e) => e.Handled = true;

    private void OnOutsideTapped(object sender, TappedRoutedEventArgs e) => Close();

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnWebsiteClick(object sender, RoutedEventArgs e) => Show.Window.OpenWebPage($"/p/{_code}/");
}
