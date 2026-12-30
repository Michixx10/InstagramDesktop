using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace InstagramDesktop.App.Controls;

/// <summary>A list of people for the side panel.</summary>
public sealed partial class PeopleBody : UserControl
{
    private readonly bool _canRemove;
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(350) };

    /// <param name="canRemove">These are the user's own followers, who can be taken out.</param>
    public PeopleBody(PagedList<Person> people, Func<string, PagedList<Person>>? search = null, bool canRemove = false)
    {
        InitializeComponent();
        _canRemove = canRemove;
        Hint.Visibility = Views.Show.When(canRemove);
        SetSource(people);
        Box.Visibility = Views.Show.When(search is not null);
        _typing.Tick += (_, _) =>
        {
            _typing.Stop();
            SetSource(string.IsNullOrWhiteSpace(Box.Text) ? people : search!(Box.Text.Trim()));
        };
    }

    public string EmptyTitle
    {
        set => State.Title = value;
    }

    private void SetSource(PagedList<Person> people)
    {
        List.ItemsSource = people.Items;
        State.Source = people;
    }

    private void OnContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        if (!_canRemove || ((PersonView)sender).Person is not { } person)
        {
            return;
        }

        var menu = new MenuFlyout();
        PostMenu.Add(menu, "Remove this follower…", "\uE8F8", async () =>
        {
            if (await Views.Show.ConfirmAsync(this, $"Remove {person.Username}?", "They stop following you. Instagram doesn't tell them.", "Remove")
                && await App.Services.GetRequiredService<OwnContent>().RemoveFollowerAsync(person))
            {
                ((PagedList<Person>)State.Source!).Items.Remove(person);
            }
        });
        menu.ShowAt((FrameworkElement)sender);
        e.Handled = true;
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        _typing.Stop();
        _typing.Start();
    }
}
