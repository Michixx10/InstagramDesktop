using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace InstagramDesktop.App.Controls;

/// <summary>Stickers, GIFs and music for a message.</summary>
public static class ChatTray
{
    // It opens where the user was last.
    private static int s_tab;

    /// <param name="sent">Runs once something is on its way.</param>
    public static void Open(FrameworkElement anchor, ChatFeed chat, Action sent)
    {
        var tabs = new SelectorBar();
        AutomationProperties.SetName(tabs, "Kinds");
        var body = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, IsTabStop = false };
        var root = new Grid { Width = 344, Height = 460, RowSpacing = 8, RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition() }, Children = { tabs, body } };
        Grid.SetRow(body, 1);
        var flyout = new Flyout
        {
            Content = root,
            FlyoutPresenterStyle = new Style(typeof(FlyoutPresenter))
            {
                BasedOn = (Style)Application.Current.Resources["GlassFlyoutStyle"],
                Setters = { new Setter(Control.PaddingProperty, new Thickness(12)), new Setter(Control.CornerRadiusProperty, new CornerRadius(20)) },
            },
            Placement = FlyoutPlacementMode.TopEdgeAlignedRight,
            ShouldConstrainToRootBounds = false,
        };

        void Send(Func<Task> send)
        {
            flyout.Hide();
            _ = send();
            sent();
        }

        void Add(string title, Func<UIElement> create)
        {
            UIElement? view = null;
            tabs.Items.Add(new SelectorBarItem { Text = title, FontSize = 14, Tag = () => view ??= create() });
        }

        Add("Stickers", () =>
        {
            var picker = new StickerPicker();
            picker.Picked += sticker => Send(() => chat.SendStickerAsync(sticker));
            return picker;
        });
        Add("GIFs", () =>
        {
            var picker = new GifPicker();
            picker.Picked += gif => Send(() => chat.SendGifAsync(gif));
            return picker;
        });

        // Instagram cannot answer a message with a song.
        if (chat.ReplyingTo is null)
        {
            Add("Music", () =>
            {
                var picker = new SongPicker(isForNote: false, "Send");
                picker.Picked += song => Send(() => chat.SendSongAsync(song));
                return picker;
            });
        }

        tabs.SelectionChanged += (_, _) =>
        {
            s_tab = tabs.Items.IndexOf(tabs.SelectedItem);
            body.Content = ((Func<UIElement>)tabs.SelectedItem.Tag)();
            if (flyout.IsOpen)
            {
                Motion.FadeIn(body);
            }
        };
        tabs.SelectedItem = tabs.Items[Math.Min(s_tab, tabs.Items.Count - 1)];
        flyout.Closed += (_, _) => body.Content = null;
        flyout.ShowAt(anchor);
    }
}
