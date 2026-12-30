using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>One account in a list.</summary>
public sealed partial class PersonView : UserControl
{
    public static readonly DependencyProperty PersonProperty = DependencyProperty.Register(
        nameof(Person), typeof(Person), typeof(PersonView), new PropertyMetadata(null, (view, _) => ((PersonView)view).OnPersonChanged()));

    public PersonView() => InitializeComponent();

    /// <summary>The user pressed this account. Without a handler, its profile opens.</summary>
    public event Action<Person>? Picked;

    public Person? Person
    {
        get => (Person?)GetValue(PersonProperty);
        set => SetValue(PersonProperty, value);
    }

    private void OnPersonChanged()
    {
        if (Person is not { } person)
        {
            return;
        }

        Avatar.Source = Show.SmallPicture(person.Avatar, 44);
        Username.Text = person.Username;
        Verified.Visibility = Show.When(person.IsVerified);
        Show.Text(Details, person.Details);
        Liked.Visibility = Show.When(person.HasLiked);
        AutomationProperties.SetName(Open, $"{person.Username}, {person.Details}{(person.HasLiked ? ", liked it" : "")}");
        Follow.Set(person.Id, person.Username, person.IsFollowing, person.HasRequested);
    }

    private void OnClick(object sender, RoutedEventArgs e)
    {
        if (Picked is { } picked)
        {
            picked(Person!);
        }
        else
        {
            Show.Window.Open(Person!.Path);
        }
    }
}
