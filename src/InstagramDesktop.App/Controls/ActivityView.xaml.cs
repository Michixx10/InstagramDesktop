using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;

namespace InstagramDesktop.App.Controls;

/// <summary>One notification.</summary>
public sealed partial class ActivityView : UserControl
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
        nameof(Item), typeof(ActivityItem), typeof(ActivityView), new PropertyMetadata(null, (view, _) => ((ActivityView)view).OnItemChanged()));

    public ActivityView() => InitializeComponent();

    public ActivityItem? Item
    {
        get => (ActivityItem?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    private void OnItemChanged()
    {
        if (Item is not { } item)
        {
            return;
        }

        Show.Text(Heading, item.Heading);
        Avatar.Source = Show.Picture(item.Avatar, 44);
        PictureFrame.Visibility = Show.WhenSet(item.Picture);
        Picture.Source = Show.Picture(item.Picture, 44);
        Follow.Set(item.Follower?.Id ?? "", item.Follower?.Username ?? "", item.Follower?.IsFollowing, item.Follower?.HasRequested == true);

        var age = FeedText.Age(item.At, DateTimeOffset.Now);
        Body.Inlines.Clear();
        foreach (var (text, isBold) in Parts(item))
        {
            Body.Inlines.Add(new Run { Text = text, FontWeight = isBold ? FontWeights.SemiBold : FontWeights.Normal });
        }

        Body.Inlines.Add(new Run { Text = $" {age}", Foreground = Heading.Foreground });
        AutomationProperties.SetName(Open, $"{item.Text}, {age}");
        Open.IsHitTestVisible = Open.IsTabStop = item.Path.Length > 0;
    }

    /// <summary>Cuts the text at the names inside it.</summary>
    private static IEnumerable<(string Text, bool IsBold)> Parts(ActivityItem item)
    {
        var from = 0;
        foreach (var (name, at) in item.Bold.Select(name => (name, item.Text.IndexOf(name, StringComparison.Ordinal))).Where(part => part.Item2 >= 0).OrderBy(part => part.Item2))
        {
            if (at < from)
            {
                continue;
            }

            yield return (item.Text[from..at], false);
            yield return (name, true);
            from = at + name.Length;
        }

        yield return (item.Text[from..], false);
    }

    private void OnClick(object sender, RoutedEventArgs e) => Show.Window.Open(Item!.Path);
}
