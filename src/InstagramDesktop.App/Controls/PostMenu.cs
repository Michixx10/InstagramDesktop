using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>What stands behind the three dots of a post.</summary>
internal static class PostMenu
{
    /// <param name="index">Which photo or video of the post is on screen.</param>
    public static void Fill(MenuFlyout menu, FeedPost post, int index)
    {
        var actions = App.Services.GetRequiredService<PostActions>();
        var isOwn = post.Username == actions.OwnUsername;
        menu.Items.Clear();
        Add(menu, $"Go to {post.Username}", "\uE77B", () => Show.Window.Open($"/{post.Username}/"));
        Add(menu, "Copy link", "\uE71B", () => Show.Copy(InstagramSite.Origin + post.Path));
        if (!isOwn)
        {
            Add(menu, "Not interested", "\uED1A", () => _ = actions.HideAsync(post));
        }

        Add(menu, "Save to collection…", "\uE8B7", () => Show.Window.OpenSide("Save to collection", new CollectionsBody(post)));
        var saver = App.Services.GetRequiredService<MediaSaver>();
        var files = post.Media.Select((media, i) => (FileName(post, i), media)).ToArray();
        Add(menu, files.Length > 1 ? "Save this one to PC" : "Save to PC", "\uE896", () => _ = saver.SaveAsync([files[index]]));
        if (files.Length > 1)
        {
            Add(menu, $"Save all {files.Length} to PC", "\uE896", () => _ = saver.SaveAsync(files));
        }

        if (isOwn)
        {
            var own = App.Services.GetRequiredService<OwnContent>();
            var owner = (FrameworkElement)menu.Target;
            Add(menu, "Edit caption…", "\uE70F", async () =>
            {
                if (await AskCaptionAsync(owner, post.Caption) is { } caption && await own.ChangeCaptionAsync(post, caption))
                {
                    Show.Window.OpenPost(post with { Caption = caption });
                }
            });
            Add(menu, "Delete…", "\uE74D", async () =>
            {
                if (await Show.ConfirmAsync(owner, "Delete this post?", "It disappears for everyone, together with its likes and comments.", "Delete") && await own.DeleteAsync(post))
                {
                    Show.Window.ClosePost();
                }
            });
        }

        // Reporting has several questions that Instagram changes often. Tags, places and descriptions of a shared post are rare to change.
        Add(menu, isOwn ? "Change tags or place on the website" : "Report on the website", "\uE774", () => Show.Window.OpenWebPage(post.Path));
    }

    /// <summary>What a photo or video of a post is called on this PC.</summary>
    public static string FileName(FeedPost post, int index) => $"{post.Username} {post.Code}{(post.Media.Count > 1 ? $" {index + 1}" : "")}";

    private static async Task<string?> AskCaptionAsync(FrameworkElement owner, string caption)
    {
        var box = new TextBox { AcceptsReturn = true, Height = 200, MaxLength = 2200, MinWidth = 400, Text = caption, TextAlignment = TextAlignment.DetectFromContent, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetName(box, "Caption");
        var dialog = new ContentDialog
        {
            XamlRoot = owner.XamlRoot,
            RequestedTheme = owner.ActualTheme,
            Title = "Edit caption",
            Content = box,
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? box.Text.ReplaceLineEndings("\n").Trim() : null;
    }

    public static void Add(MenuFlyout menu, string text, string glyph, Action action)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }
}
