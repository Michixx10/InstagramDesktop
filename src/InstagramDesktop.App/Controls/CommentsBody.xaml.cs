using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using VirtualKey = Windows.System.VirtualKey;

namespace InstagramDesktop.App.Controls;

/// <summary>The comments of a post and a box to write one, for the side panel.</summary>
public sealed partial class CommentsBody : UserControl
{
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();

    public CommentsBody(CommentFeed feed, bool takeFocus = true)
    {
        Feed = feed;
        InitializeComponent();
        State.Source = feed;
        Writing.Visibility = Show.Unless(feed.Post.HasCommentsOff);
        Closed.Visibility = Show.When(feed.Post.HasCommentsOff);
        Box.Text = feed.Draft;
        if (takeFocus)
        {
            Loaded += (_, _) => Box.Focus(FocusState.Programmatic);
        }
    }

    public CommentFeed Feed { get; }

    public static bool CanSend(string text, bool isSending) => !isSending && !string.IsNullOrWhiteSpace(text);

    public static string SendText(bool isSending) => isSending ? "Posting…" : "Post";

    /// <summary>Starts an answer to a comment.</summary>
    public void Reply(Comment comment)
    {
        StopReplying();
        Feed.ReplyingTo = comment;
        var mention = Mention(comment);
        if (!Box.Text.StartsWith(mention, StringComparison.Ordinal))
        {
            Box.Text = mention + Box.Text;
        }

        Box.SelectionStart = Box.Text.Length;
        Box.Focus(FocusState.Programmatic);
    }

    private static string Mention(Comment comment) => $"@{comment.Username} ";

    private void StopReplying()
    {
        if (Feed.ReplyingTo is { } comment && Box.Text.StartsWith(Mention(comment).TrimEnd(), StringComparison.Ordinal))
        {
            Box.Text = Box.Text[(Mention(comment).Length - 1)..].TrimStart();
        }

        Feed.ReplyingTo = null;
    }

    private async Task SendAsync()
    {
        if (!CanSend(Box.Text, Feed.IsSending))
        {
            return;
        }

        // The text box and the website mark a new line differently.
        var isReply = Feed.ReplyingTo is not null;
        if (!await Feed.SendAsync(Box.Text.Trim().ReplaceLineEndings("\n")))
        {
            if (!IsLoaded)
            {
                _actions.Report(Feed.SendError);
            }

            return;
        }

        Feed.Draft = "";
        Box.Text = "";
        if (!isReply)
        {
            Scroller.ChangeView(null, 0, null);
        }
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e) => Feed.Draft = Box.Text;

    private void OnBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && !Show.IsShiftDown)
        {
            e.Handled = true;
            _ = SendAsync();
        }
    }

    private void OnSendClick(object sender, RoutedEventArgs e) => _ = SendAsync();

    private void OnStopReplyClick(object sender, RoutedEventArgs e)
    {
        StopReplying();
        Box.SelectionStart = Box.Text.Length;
        Box.Focus(FocusState.Programmatic);
    }
}
