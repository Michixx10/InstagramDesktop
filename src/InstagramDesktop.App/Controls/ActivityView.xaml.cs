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

    public ActivityView()
    {
        InitializeComponent();
        Row.PointerEntered += (_, _) => VisualStateManager.GoToState(this, Item?.Path.Length > 0 ? "PointerOver" : "Normal", false);
        Row.PointerExited += (_, _) => VisualStateManager.GoToState(this, "Normal", false);
        Row.PointerCaptureLost += (_, _) => VisualStateManager.GoToState(this, "Normal", false);
    }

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

        VisualStateManager.GoToState(this, item.Kind.ToString(), false);
        Avatar.Pictures = new[] { item.Avatar, item.SecondAvatar }.OfType<Uri>().ToArray();
        Bell.Visibility = Show.When(item.Avatar is null);
        PictureFrame.Visibility = Show.WhenSet(item.Picture);
        Picture.Source = Show.Picture(item.Picture, 52);
        Follow.Set(item.Follower?.Id ?? "", item.Follower?.Username ?? "", item.Follower?.IsFollowing, item.Follower?.HasRequested == true);

        Show.Text(Quote, item.Quote);
        Age.Text = FeedText.Age(item.At, DateTimeOffset.Now);
        NewDot.Visibility = Show.When(item.IsNew);
        Body.Inlines.Clear();
        foreach (var (text, isBold) in Parts(item))
        {
            Body.Inlines.Add(new Run { Text = text, FontWeight = isBold ? FontWeights.SemiBold : FontWeights.Normal });
        }

        AutomationProperties.SetName(Open, $"{(item.IsNew ? "New: " : "")}{item.Text}, {Age.Text}");
        Open.IsHitTestVisible = Open.IsTabStop = item.Path.Length > 0;
    }

    /// <summary>Cuts the text at the names inside it.</summary>
    private static IEnumerable<(string Text, bool IsBold)> Parts(ActivityItem item)
    {
        var from = 0;
        foreach (var (name, at) in item.Bold.Select(name => (name, item.Summary.IndexOf(name, StringComparison.Ordinal))).Where(part => part.Item2 >= 0).OrderBy(part => part.Item2))
        {
            if (at < from)
            {
                continue;
            }

            yield return (item.Summary[from..at], false);
            yield return (name, true);
            from = at + name.Length;
        }

        yield return (item.Summary[from..], false);
    }

    private void OnClick(object sender, RoutedEventArgs e) => Show.Window.Open(Item!.Path);
}
