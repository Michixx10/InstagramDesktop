using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>A message, or a conversation with several, that a search found.</summary>
public sealed partial class MessageHitView : UserControl
{
    public static readonly DependencyProperty HitProperty = DependencyProperty.Register(
        nameof(Hit), typeof(MessageHit), typeof(MessageHitView), new PropertyMetadata(null, (view, _) => ((MessageHitView)view).Update()));

    public MessageHitView() => InitializeComponent();

    public event Action<MessageHit>? Picked;

    public MessageHit? Hit
    {
        get => (MessageHit?)GetValue(HitProperty);
        set => SetValue(HitProperty, value);
    }

    private void Update()
    {
        if (Hit is not { } hit)
        {
            return;
        }

        Avatar.Source = Show.SmallPicture(hit.Avatar, 40);
        Title.Text = hit.Title;
        var at = hit.SentAt?.ToLocalTime();
        Show.Text(Time, at is null ? "" : at.Value.Date == DateTime.Today ? $"{at:t}" : $"{at:d MMM yyyy}");
        (Before.Text, Match.Text, After.Text) = (hit.Before, hit.Match, hit.After);
        AutomationProperties.SetName(Root, $"{hit.Title}: {hit.Before}{hit.Match}{hit.After} {Time.Text}".TrimEnd());
    }

    private void OnClick(object sender, RoutedEventArgs e) => Picked?.Invoke(Hit!);
}
