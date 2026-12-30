using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>One conversation in the inbox.</summary>
public sealed partial class ThreadView : UserControl
{
    public static readonly DependencyProperty ThreadProperty = DependencyProperty.Register(
        nameof(Thread), typeof(ChatThread), typeof(ThreadView), new PropertyMetadata(null, (view, _) => ((ThreadView)view).Update()));

    private readonly InboxFeed _inbox = App.Services.GetRequiredService<InboxFeed>();

    public ThreadView()
    {
        InitializeComponent();
        Show.WhileLoaded(this, () => _inbox.ActiveChanged += UpdateActive, () => _inbox.ActiveChanged -= UpdateActive);
        Show.AgeWhileLoaded(this, ShowAge);
    }

    public ChatThread? Thread
    {
        get => (ChatThread?)GetValue(ThreadProperty);
        set => SetValue(ThreadProperty, value);
    }

    private void Update()
    {
        if (Thread is not { } thread)
        {
            return;
        }

        Avatar.Pictures = thread.Avatars;
        Title.Text = thread.Title;
        Preview.Text = thread.Preview;
        Preview.Opacity = thread.IsUnread ? 1 : 0.65;
        Title.FontWeight = Preview.FontWeight = thread.IsUnread ? FontWeights.SemiBold : FontWeights.Normal;
        ShowAge();
        Pinned.Visibility = Show.When(thread.IsPinned);
        Muted.Visibility = Show.When(thread.IsMuted);
        Dot.Visibility = Show.When(thread.IsUnread);
        UpdateActive();

        // The list reads this for the whole row.
        AutomationProperties.SetName(Show.Parent<ListViewItem>(this) ?? (DependencyObject)this, Describe(thread));
    }

    private void ShowAge() => Age.Text = Thread is { } thread && thread.LastAt > DateTimeOffset.UnixEpoch ? $"· {FeedText.Age(thread.LastAt, DateTimeOffset.Now)}" : "";

    private void UpdateActive() => ActiveDot.Visibility = Show.When(Thread is { } thread && _inbox.IsActive(thread));

    public static string Describe(ChatThread thread) =>
        $"{thread.Title}{(App.Services.GetRequiredService<InboxFeed>().IsActive(thread) ? ", active now" : "")}{(thread.IsUnread ? ", unread" : "")}{(thread.IsPinned ? ", pinned" : "")}{(thread.IsMuted ? ", muted" : "")}, {thread.Preview}, {FeedText.Age(thread.LastAt, DateTimeOffset.Now)}";
}
