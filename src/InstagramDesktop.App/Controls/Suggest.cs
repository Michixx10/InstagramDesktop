using InstagramDesktop.App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Lets the user search and pick something in a box. The box empties for the next one.</summary>
internal static class Suggest
{
    /// <param name="property">The text of a found thing.</param>
    public static void Attach<T>(AutoSuggestBox box, string property, Func<string, Task<IReadOnlyList<T>>> find, Action<T> picked)
        where T : class
    {
        var typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        box.DisplayMemberPath = property;
        box.TextMemberPath = property;
        box.TextChanged += (_, e) =>
        {
            typing.Stop();
            if (e.Reason == AutoSuggestionBoxTextChangeReason.UserInput && box.Text.Trim().Length > 0)
            {
                typing.Start();
            }
        };
        typing.Tick += async (_, _) =>
        {
            typing.Stop();
            var words = box.Text.Trim();
            IReadOnlyList<T> found;
            try
            {
                found = await find(words);
            }
            catch (InstagramException)
            {
                // Typing on asks again.
                return;
            }

            if (box.Text.Trim() == words)
            {
                box.ItemsSource = found;
                box.IsSuggestionListOpen = found.Count > 0;
            }
        };
        box.QuerySubmitted += (_, e) =>
        {
            // Enter takes the first one.
            if ((e.ChosenSuggestion ?? (box.ItemsSource as IReadOnlyList<T>)?.FirstOrDefault()) is T chosen)
            {
                box.Text = "";
                box.ItemsSource = null;
                picked(chosen);
            }
        };
    }
}
