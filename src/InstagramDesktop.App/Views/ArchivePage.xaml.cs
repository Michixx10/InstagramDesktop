using InstagramDesktop.App.Controls;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace InstagramDesktop.App.Views;

/// <summary>The user's old stories, to look at, to delete, or to put into a highlight.</summary>
public sealed partial class ArchivePage : Page, INativePage
{
    private readonly OwnContent _own = App.Services.GetRequiredService<OwnContent>();
    private PagedList<ArchivedStory> _stories = null!;

    public ArchivePage() => InitializeComponent();

    public bool IsOnScreen { get; set; }

    private IReadOnlyList<ArchivedStory> Chosen => [.. List.SelectedItems.Cast<ArchivedStory>()];

    public void GoToTopOrRefresh()
    {
        if (Show.Child<ScrollViewer>(List) is { } scroller)
        {
            Show.TopOrRefresh(scroller, _stories);
        }
    }

    public bool CloseTop()
    {
        var wasSelecting = List.SelectionMode == ListViewSelectionMode.Multiple;
        SetSelecting(false);
        return wasSelecting;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        _stories = (PagedList<ArchivedStory>)e.Parameter;
        List.ItemsSource = _stories.Items;
        State.Source = _stories;
        SetSelecting(false);
    }

    private void SetSelecting(bool isOn)
    {
        List.SelectionMode = isOn ? ListViewSelectionMode.Multiple : ListViewSelectionMode.None;
        List.IsItemClickEnabled = !isOn;
        SelectButton.Content = isOn ? "Cancel" : "Select";
        ShowChosen();
    }

    private void ShowChosen()
    {
        var count = List.SelectionMode == ListViewSelectionMode.Multiple ? List.SelectedItems.Count : 0;
        HighlightButton.Visibility = DeleteButton.Visibility = Show.When(count > 0);
        Hint.Text = List.SelectionMode == ListViewSelectionMode.Multiple
            ? count == 0 ? "Choose stories for a highlight, or to delete." : $"{count} chosen"
            : "Only you can see this.";
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => ShowChosen();

    private void OnSelectClick(object sender, RoutedEventArgs e) => SetSelecting(List.SelectionMode != ListViewSelectionMode.Multiple);

    private void OnStoryClick(object sender, ItemClickEventArgs e)
    {
        var story = (ArchivedStory)e.ClickedItem;
        string[] days = [.. _stories.Items.Select(item => item.ReelId).Distinct()];
        Show.Window.OpenReels(days, Array.IndexOf(days, story.ReelId), story.Story.Id);
    }

    private void OnHighlightsOpening(object? sender, object e) => HighlightMenu.Fill(((MenuFlyout)sender!).Items, this, _stories.Items[0].AuthorId, () =>
    {
        // Oldest first, as a highlight plays them.
        Story[] chosen = [.. Chosen.Select(item => item.Story).OrderBy(story => story.TakenAt)];
        SetSelecting(false);
        return chosen;
    });

    private async void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        var chosen = Chosen;
        if (!await Show.ConfirmAsync(this, chosen.Count == 1 ? "Delete this story?" : $"Delete {chosen.Count} stories?", "They disappear from your archive and your highlights, for good.", "Delete"))
        {
            return;
        }

        SetSelecting(false);
        if (await _own.DeleteAsync([.. chosen.Select(item => item.Story)]))
        {
            foreach (var item in chosen)
            {
                _stories.Items.Remove(item);
            }
        }
        else
        {
            // Some may be gone already.
            await _stories.RefreshAsync();
        }
    }
}
