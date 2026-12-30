using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>The comments of one post. Replies stand below the comment they answer. Use this class on the UI thread only.</summary>
/// <param name="asOwn">Makes a comment of the user from its id, its text and the id of the comment it answers.</param>
public sealed partial class CommentFeed(InstagramApi api, FeedPost post, Func<string, string, string, Comment> asOwn) : ObservableObject, IPagedList
{
    // Instagram allows no more.
    private const int MostPinned = 2;

    private readonly HashSet<string> _known = [];
    private string? _next;

    public FeedPost Post => post;

    public ObservableCollection<Comment> Comments { get; } = [];

    public int Count => Comments.Count;

    public bool IsRefreshing => false;

    /// <summary>When the app first read these comments, or null if it has not yet.</summary>
    public DateTimeOffset? ReadAt { get; private set; }

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    public partial bool IsSending { get; private set; }

    [ObservableProperty]
    public partial bool HasMore { get; private set; } = true;

    /// <summary>The comment the user is answering, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReplyText))]
    public partial Comment? ReplyingTo { get; set; }

    /// <summary>Whom the user answers, or empty. A binding to <see cref="ReplyingTo"/> itself would not notice when it becomes null.</summary>
    public string ReplyText => ReplyingTo is null ? "" : $"Replying to {ReplyingTo.Username}";

    /// <summary>Why the comments could not be loaded, otherwise empty.</summary>
    [ObservableProperty]
    public partial string Error { get; private set; } = "";

    /// <summary>Why the user's comment could not be sent, otherwise empty.</summary>
    [ObservableProperty]
    public partial string SendError { get; private set; } = "";

    /// <summary>What the user has written but not sent.</summary>
    public string Draft { get; set; } = "";

    /// <summary>Loads the first comments, or the next ones.</summary>
    public async Task LoadMoreAsync()
    {
        if (IsLoading || !HasMore)
        {
            return;
        }

        IsLoading = true;
        Error = "";
        try
        {
            var batch = await ReadAsync(_next is null
                ? api.QueryAsync("PolarisPostCommentsContainerQuery", new { media_id = post.Id })
                : api.QueryAsync("PolarisPostCommentsPaginationQuery", new { media_id = post.Id, after = _next, first = 20, sort_order = "popular", is_mobile_web = false, liked_by_author_badge_enabled = false }, partOf: post.Path));
            if (!batch.HasList && ReadAt is null && post.Comments > 0)
            {
                throw new InstagramException("The comments could not be loaded.");
            }

            var before = _known.Count;
            foreach (var comment in batch.Comments.Where(comment => _known.Add(comment.Id)))
            {
                Comments.Add(comment);
            }

            HasMore = batch.Next is not null && batch.Next != _next && (_known.Count > before || batch.Comments.Count == 0);
            _next = batch.Next;
            ReadAt ??= DateTimeOffset.Now;
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            Trace.TraceWarning($"Comments could not be loaded: {ex.GetType().Name}");
            Error = "The comments could not be loaded.";
        }

        IsLoading = false;
    }

    // Comments are read again when the post is opened later.
    public Task RefreshAsync() => Task.CompletedTask;

    /// <summary>Shows the replies to a comment below it, or hides them.</summary>
    public async Task ToggleRepliesAsync(Comment comment)
    {
        var place = Comments.IndexOf(comment);
        if (place < 0)
        {
            return;
        }

        if (comment.IsOpen)
        {
            foreach (var reply in Comments.Where(other => other.ParentId == comment.Id).ToList())
            {
                Comments.Remove(reply);
            }

            Comments[place] = comment with { IsOpen = false };
            return;
        }

        // The open one takes its place at once, so a second press closes it again.
        var open = comment with { IsOpen = true };
        Comments[place] = open;
        try
        {
            string? next = null;
            do
            {
                var batch = await ReadAsync(api.GetAsync(
                    "/api/v1/media/{media_id}/comments/{parent_comment_id}/child_comments/",
                    path: new { media_id = post.Id, parent_comment_id = comment.Id },
                    query: next is null ? new { } : new { min_id = next }));
                next = batch.Next == next ? null : batch.Next;
                foreach (var reply in batch.Comments)
                {
                    var parent = Comments.IndexOf(open);
                    if (parent < 0)
                    {
                        return;
                    }

                    if (Comments.All(other => other.Id != reply.Id))
                    {
                        Comments.Insert(parent + 1 + Comments.Count(other => other.ParentId == comment.Id), reply with { ParentId = comment.Id });
                    }
                }
            }
            while (next is not null);
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            SendError = "The replies could not be loaded.";
            if (Comments.IndexOf(open) is >= 0 and var parent)
            {
                Comments[parent] = comment;
            }
        }
    }

    /// <summary>Posts a comment under the user's name. Returns whether Instagram accepted it.</summary>
    public async Task<bool> SendAsync(string text)
    {
        if (IsSending)
        {
            return false;
        }

        IsSending = true;
        SendError = "";
        var answered = ReplyingTo;
        var parentId = answered is null ? "" : answered.ParentId.Length > 0 ? answered.ParentId : answered.Id;
        try
        {
            object data = answered is null
                ? new { comment_text = text, media_id = post.Id }
                : new { comment_text = text, media_id = post.Id, replied_to_comment_fbid = answered.Id };
            var answer = await api.SendAsync("usePolarisCommentCreateMutation", new { data, root_connections = Array.Empty<string>() });
            var own = asOwn(NewId().Match(answer).Groups[1].Value, text, parentId);
            _known.Add(own.Id);
            var parent = parentId.Length == 0 ? null : Comments.FirstOrDefault(comment => comment.Id == parentId);
            Comments.Insert(parent is null ? 0 : Comments.IndexOf(parent) + 1 + Comments.Count(comment => comment.ParentId == parentId), own);
            ReplyingTo = null;
            return true;
        }
        catch (InstagramException)
        {
            SendError = "Instagram did not confirm this comment. Look at the post before you send it again.";
            return false;
        }
        finally
        {
            IsSending = false;
        }
    }

    /// <summary>Deletes one of the user's comments.</summary>
    public async Task DeleteAsync(Comment comment)
    {
        SendError = "";
        try
        {
            await api.SendAsync("usePolarisPostDeleteCommentMutation", new { input = new { comment_id = comment.Id, media_id = post.Id } }, partOf: post.Path);
            foreach (var gone in Comments.Where(other => other.Id == comment.Id || other.ParentId == comment.Id).ToList())
            {
                Comments.Remove(gone);
            }
        }
        catch (InstagramException)
        {
            SendError = "The comment could not be deleted.";
        }
    }

    /// <summary>Keeps a comment on the user's own post above all others for everyone, or lets it go.</summary>
    public async Task SetPinnedAsync(Comment comment, bool isOn)
    {
        SendError = "";
        if (isOn && Comments.Count(other => other.IsPinned) >= MostPinned)
        {
            SendError = $"You can only pin {MostPinned} comments. Unpin another one first.";
            return;
        }

        try
        {
            await api.SendAsync(isOn ? "usePolarisCommentPinActionsPinMutation" : "usePolarisCommentPinActionsUnpinMutation", new { input = new { comment_id = comment.Id, compound_media_id = post.Id } }, partOf: post.Path);
            if (Comments.ToList().FindIndex(other => other.Id == comment.Id) is not (>= 0 and var place))
            {
                return;
            }

            Comments[place] = Comments[place] with { IsPinned = isOn };
            if (isOn)
            {
                // Its replies move along.
                foreach (var (to, moved) in Comments.Where(other => other.Id == comment.Id || other.ParentId == comment.Id).ToArray().Index())
                {
                    Comments.Move(Comments.IndexOf(moved), to);
                }
            }
        }
        catch (InstagramException)
        {
            SendError = $"The comment could not be {(isOn ? "pinned" : "unpinned")}.";
        }
    }

    private static async Task<CommentBatch> ReadAsync(Task<string> answer)
    {
        var text = await answer;
        return await Task.Run(() => CommentParser.Parse(text));
    }

    [GeneratedRegex(@"""pk"":""([0-9]+)""")]
    private static partial Regex NewId();
}
