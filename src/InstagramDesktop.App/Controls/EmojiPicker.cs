using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>A small choice of emojis next to a button. Windows key + full stop has them all.</summary>
public static class EmojiPicker
{
    private const string Emojis =
        "❤😂😮😢😡👍🔥🎉👏🙏💯😍😘🥰😊😁😄😆😅🤣🙂🙃😉😇🤩😋😜🤪😝🤑🤗🤭🤫🤔🤐🤨😐😑😶😏😒🙄😬😌😔😪🤤😴😷🤒🤕🤢🤮🤧🥵🥶😵🤯🤠🥳😎🤓🧐😕😟🙁😯😲😳🥺😨😰😥😭😱😖😣😞😓😩😫🥱😤😠🤬😈💀💩🤡👻👽🤖" +
        "😺😻🙈🙉🙊💋💌💘💝💖💗💓💞💕💔🧡💛💚💙💜🤎🖤🤍💥💫💦💤👋🤚✋🖖👌🤏✌🤞🤟🤘🤙👈👉👆👇☝👎✊👊🤛🤜🙌👐🤲🤝💅🤳💪👀👑🌹🌸🌞🌙⭐🌈☔⚡❄🐶🐱🦊🐻🐼🦁🐸🐵🦋🍕🍔🍟🍿🍩🍪🎂🍰🍫☕🍵🍺🍷🥂🍓🍉🍌⚽🏀🎮🎧🎵🎬📷📱💻🚗✈🏠🎁🎈🏆✅❌❓❗";

    private static readonly string[] All = Split();

    /// <param name="only">How many to offer, from the most common one.</param>
    public static void Open(FrameworkElement anchor, Action<string> picked, int only = int.MaxValue)
    {
        var flyout = new Flyout { ShouldConstrainToRootBounds = false };
        var grid = new GridView
        {
            Width = only < All.Length ? double.NaN : 340,
            MaxHeight = 260,
            IsItemClickEnabled = true,
            ItemsSource = All.Take(only).Select(emoji => new TextBlock { Text = emoji, FontSize = 22, FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe UI Emoji") }).ToArray(),
            SelectionMode = ListViewSelectionMode.None,
        };
        AutomationProperties.SetName(grid, "Emojis");
        grid.ItemClick += (_, e) =>
        {
            flyout.Hide();
            picked(((TextBlock)e.ClickedItem).Text);
        };
        flyout.Content = grid;
        flyout.ShowAt(anchor);
    }

    private static string[] Split()
    {
        List<string> emojis = [];
        for (var parts = StringInfo.GetTextElementEnumerator(Emojis); parts.MoveNext();)
        {
            emojis.Add(parts.GetTextElement());
        }

        return [.. emojis];
    }
}
