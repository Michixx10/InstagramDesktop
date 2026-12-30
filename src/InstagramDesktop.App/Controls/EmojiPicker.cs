using InstagramDesktop.Core.Integration;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace InstagramDesktop.App.Controls;

/// <summary>A small choice of emojis next to a button. Windows key + full stop has them all.</summary>
public static class EmojiPicker
{
    private const string Emojis =
        "❤😂😮😢😡👍🔥🎉👏🙏💯😍😘🥰😊😁😄😆😅🤣🙂🙃😉😇🤩😋😜🤪😝🤑🤗🤭🤫🤔🤐🤨😐😑😶😏😒🙄😬😌😔😪🤤😴😷🤒🤕🤢🤮🤧🥵🥶😵🤯🤠🥳😎🤓🧐😕😟🙁😯😲😳🥺😨😰😥😭😱😖😣😞😓😩😫🥱😤😠🤬😈💀💩🤡👻👽🤖" +
        "😺😻🙈🙉🙊💋💌💘💝💖💗💓💞💕💔🧡💛💚💙💜🤎🖤🤍💥💫💦💤👋🤚✋🖖👌🤏✌🤞🤟🤘🤙👈👉👆👇☝👎✊👊🤛🤜🙌👐🤲🤝💅🤳💪👀👑🌹🌸🌞🌙⭐🌈☔⚡❄🐶🐱🦊🐻🐼🦁🐸🐵🦋🍕🍔🍟🍿🍩🍪🎂🍰🍫☕🍵🍺🍷🥂🍓🍉🍌⚽🏀🎮🎧🎵🎬📷📱💻🚗✈🏠🎁🎈🏆✅❌❓❗";

    private static readonly string[] All = FeedText.Symbols(Emojis);

    private static readonly SettingsStore s_settings = App.Services.GetRequiredService<SettingsStore>();

    public static void Open(FrameworkElement anchor, Action<string> picked)
    {
        var flyout = new Flyout { ShouldConstrainToRootBounds = false };
        var grid = new GridView
        {
            Width = 340,
            MaxHeight = 260,
            IsItemClickEnabled = true,
            ItemsSource = All.Select(emoji => Sign(emoji, 22)).ToArray(),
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

    /// <summary>The few emojis that the user has chosen for reactions, and a way to all others.</summary>
    /// <param name="own">The user's reaction so far, or empty.</param>
    public static void OpenReactions(FrameworkElement anchor, string own, Action<string> picked)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled };
        var flyout = new Flyout { Content = row, FlyoutPresenterStyle = (Style)Application.Current.Resources["GlassFlyoutStyle"], Placement = FlyoutPlacementMode.Top };
        Fill();
        flyout.ShowAt(anchor);

        void Fill()
        {
            row.Children.Clear();
            foreach (var emoji in FeedText.Symbols(s_settings.Current.Reactions))
            {
                // Instagram may write the same emoji with a sign that asks for its colored version.
                var isOwn = emoji.TrimEnd('\uFE0F') == own.TrimEnd('\uFE0F');
                var button = Add(Sign(emoji, 26), isOwn ? $"{emoji}, your reaction. Press to take it away" : emoji, isOwn);
                AutomationProperties.SetHelpText(button, "Right-click to change it");
                button.Click += (_, _) =>
                {
                    flyout.Hide();
                    picked(isOwn ? own : emoji);
                };
                button.ContextRequested += (_, e) =>
                {
                    e.Handled = true;
                    Change(button, emoji, Fill);
                };
            }

            var more = Add(new FontIcon { FontSize = 16, Glyph = "\uE710" }, "All emojis", isOn: false);
            ToolTipService.SetToolTip(more, "All emojis. Right-click one in this row to change it.");
            more.Click += (_, _) =>
            {
                flyout.Hide();
                Open(anchor, picked);
            };
        }

        Button Add(FrameworkElement sign, string name, bool isOn)
        {
            var content = new Grid { Width = 44, Height = 44 };
            if (isOn)
            {
                content.Children.Add(new Border { CornerRadius = new CornerRadius(22), Style = (Style)Application.Current.Resources["PlaceholderStyle"] });
            }

            sign.HorizontalAlignment = HorizontalAlignment.Center;
            sign.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(sign);
            var button = new Button { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Content = content, Style = (Style)Application.Current.Resources["IconButtonStyle"] };
            AutomationProperties.SetName(button, name);
            button.PointerEntered += (_, _) => Motion.ScaleTo(sign, 1.2f);
            button.PointerExited += (_, _) => Motion.ScaleTo(sign, 1);
            row.Children.Add(button);
            return button;
        }
    }

    /// <summary>Lets the user put another emoji in the place of one that stands ready for reactions.</summary>
    public static void Change(FrameworkElement anchor, string emoji, Action changed) => Open(anchor, other =>
    {
        s_settings.Current = s_settings.Current.WithReaction(Array.IndexOf(FeedText.Symbols(s_settings.Current.Reactions), emoji), other);
        changed();
    });

    private static TextBlock Sign(string emoji, double size) => new() { FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = size, Text = emoji };
}
