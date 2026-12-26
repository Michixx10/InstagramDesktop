using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>The user's highlights, to put own stories into one of them or into a new one.</summary>
internal static class HighlightMenu
{
    /// <param name="stories">What to add. It is asked for when the user has chosen.</param>
    public static void Fill(IList<MenuFlyoutItemBase> items, FrameworkElement owner, string authorId, Func<IReadOnlyList<Story>> stories)
    {
        var own = App.Services.GetRequiredService<OwnContent>();
        var profile = App.Services.GetRequiredService<Profiles>().Open(App.Services.GetRequiredService<PostActions>().OwnUsername);
        items.Clear();
        Add("New highlight…", "\uE710", async () =>
        {
            var chosen = stories();
            if (await Show.AskTextAsync(owner, "New highlight", "Name", "", "Create") is { Length: > 0 } title)
            {
                await own.CreateHighlightAsync(title, authorId, chosen);
            }
        });
        foreach (var highlight in profile.Highlights)
        {
            Add(highlight.Label, "\uE734", () => own.ChangeHighlightAsync(highlight.Id, highlight.Label, authorId, $"Added to “{highlight.Label}”.", added: stories()));
        }

        void Add(string text, string glyph, Func<Task> action)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            item.Click += (_, _) => _ = action();
            items.Add(item);
        }
    }
}
