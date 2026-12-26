using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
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

    public ThreadView() => InitializeComponent();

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
        Age.Text = thread.LastAt > DateTimeOffset.UnixEpoch ? $"· {FeedText.Age(thread.LastAt, DateTimeOffset.Now)}" : "";
        Muted.Visibility = Show.When(thread.IsMuted);
        Dot.Visibility = Show.When(thread.IsUnread);

        // The list reads this for the whole row.
        AutomationProperties.SetName(this, Describe(thread));
    }

    public static string Describe(ChatThread thread) =>
        $"{thread.Title}{(thread.IsUnread ? ", unread" : "")}{(thread.IsMuted ? ", muted" : "")}, {thread.Preview}, {FeedText.Age(thread.LastAt, DateTimeOffset.Now)}";
}
