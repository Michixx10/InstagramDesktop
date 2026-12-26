using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>A person, hashtag, place or some words that a search found.</summary>
public sealed partial class SearchHitView : UserControl
{
    public static readonly DependencyProperty HitProperty = DependencyProperty.Register(
        nameof(Hit), typeof(SearchHit), typeof(SearchHitView), new PropertyMetadata(null, (view, _) => ((SearchHitView)view).OnHitChanged()));

    public SearchHitView() => InitializeComponent();

    public event Action<SearchHit>? Picked;

    public event Action<SearchHit>? Removed;

    public SearchHit? Hit
    {
        get => (SearchHit?)GetValue(HitProperty);
        set => SetValue(HitProperty, value);
    }

    public bool CanRemove
    {
        get => RemoveButton.Visibility == Visibility.Visible;
        set => RemoveButton.Visibility = Show.When(value);
    }

    private void OnHitChanged()
    {
        if (Hit is not { } hit)
        {
            return;
        }

        PersonRow.Visibility = Show.WhenSet(hit.Person);
        PersonRow.Person = hit.Person;
        TermRow.Visibility = Show.WhenSet(hit.Term);
        if (hit.Term is { } term)
        {
            TermIcon.Glyph = term.Kind switch
            {
                SearchTermKind.Hashtag => "\uE8EC",
                SearchTermKind.Place => "\uE707",
                _ => "\uE721",
            };
            TermText.Text = term.Text;
            Show.Text(TermDetails, term.Details);
            AutomationProperties.SetName(TermRow, $"{term.Text}, {term.Details}".TrimEnd(',', ' '));
        }

        AutomationProperties.SetName(RemoveButton, $"Remove {hit.Person?.Username ?? hit.Term?.Text} from recent searches");
    }

    private void OnPersonPicked(Person person) => Picked?.Invoke(Hit!);

    private void OnTermClick(object sender, RoutedEventArgs e) => Picked?.Invoke(Hit!);

    private void OnRemoveClick(object sender, RoutedEventArgs e) => Removed?.Invoke(Hit!);
}
