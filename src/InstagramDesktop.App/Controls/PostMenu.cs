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
        if (post.Caption.Length > 0)
        {
            Add(menu, "Copy caption", "\uE8C8", () => Show.Copy(post.Caption));
        }

        if (!isOwn)
        {
            var isHidden = actions.IsHidden(post);
            Add(menu, isHidden ? "Undo \u201cNot interested\u201d" : "Not interested", isHidden ? "\uE7A7" : "\uED1A", () => _ = actions.SetHiddenAsync(post, !isHidden));
        }

        Add(menu, "Save to collection…", "\uE8B7", () => Show.Window.OpenSide("Save to collection", new CollectionsBody(post)));
        if (CanAddToStory(post))
        {
            Add(menu, "Add to your story", "\uECC8", () => _ = AddToStoryAsync(post, index));
        }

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

            // The website archives posts only on this page, not from the post itself.
            Add(menu, "Archive on the website…", "\uE7B8", () => Show.Window.OpenWebPage("/your_activity/photos_and_videos/"));
            Add(menu, "Delete…", "\uE74D", async () =>
            {
                if (await Show.ConfirmAsync(owner, "Delete this post?", "It disappears for everyone, together with its likes and comments.", "Delete") && await own.DeleteAsync(post))
                {
                    Show.Window.ClosePost();
                }
            });
        }

        // Reporting has several questions that Instagram changes often. Tags, places and descriptions of a shared post are rare to change.
        Add(menu, isOwn ? "Change tags or place on the website" : "Report on website", "\uE774", () => Show.Window.OpenWebPage(post.Path));
    }

    /// <summary>Not if the author does not want the post passed on, or shows it to followers only.</summary>
    public static bool CanAddToStory(FeedPost post) =>
        post.Username == App.Services.GetRequiredService<PostActions>().OwnUsername || (post.CanShare && !post.IsAuthorPrivate);

    /// <summary>Makes a story out of a post and opens it. The user can change it there, and only they can share it.</summary>
    /// <param name="index">Which photo or video of the post.</param>
    public static async Task AddToStoryAsync(FeedPost post, int index)
    {
        var publisher = App.Services.GetRequiredService<Publisher>();
        if (publisher.Progress.Length > 0)
        {
            App.Services.GetRequiredService<PostActions>().Report("Something of yours is still on its way. Try again in a moment.");
            return;
        }

        var draft = publisher.Draft;
        var kind = draft.IsStory ? "story" : "post";
        if ((draft.Items.Count > 0 || draft.Caption.Length > 0)
            && !await Show.ConfirmAsync((FrameworkElement)Show.Window.Content, $"Replace your unfinished {kind}?", $"You have not shared the {kind} you are making. This throws it away, with its words and changes. Your own files stay.", "Replace"))
        {
            return;
        }

        Show.Window.OpenCreate();
        await publisher.StartStoryAsync(post, post.Media[index]);
    }

    /// <summary>What a photo or video of a post is called on this PC.</summary>
    public static string FileName(FeedPost post, int index) => $"{post.Username} {post.Code}{(post.Media.Count > 1 ? $" {index + 1}" : "")}";

    private static async Task<string?> AskCaptionAsync(FrameworkElement owner, string caption)
    {
        var box = new TextBox { AcceptsReturn = true, Height = 200, MaxLength = 2200, MinWidth = 400, Text = caption, TextAlignment = TextAlignment.DetectFromContent, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetName(box, "Caption");
        var dialog = new ContentDialog
        {
            Title = "Edit caption",
            Content = box,
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        return await Show.OpenAsync(owner, dialog) ? box.Text.ReplaceLineEndings("\n").Trim() : null;
    }

    public static void Add(MenuFlyout menu, string text, string glyph, Action action)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }
}
