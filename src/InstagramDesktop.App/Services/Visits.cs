using InstagramDesktop.Core.Interfaces;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.UI.Xaml;

namespace InstagramDesktop.App.Services;

/// <summary>Lets the app start with what it showed last, while Instagram still loads. Use this class on the UI thread only.</summary>
public sealed class Visits(PrivateStore<LastVisit> store, WebSession session, HomeFeed feed, InboxFeed inbox, PostActions actions)
{
    private const int MostPosts = 10;
    private const int MostStories = 30;
    private const int MostThreads = 20;

    // The addresses of the pictures work for a day at least.
    private static readonly TimeSpan Longest = TimeSpan.FromDays(1);

    // Windows ends the app without a word when the PC restarts, so what is saved must not be much older than that.
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(5) };

    public void Open()
    {
        _timer.Tick += (_, _) => Save();
        _timer.Start();
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WebSession.State) && session.State == SessionState.SignedOut)
            {
                store.Delete();
            }
        };
        if (store.Load() is { } visit && DateTimeOffset.Now - visit.At < Longest)
        {
            // Versions before 1.12 saved slideshows without the names of their pictures, which sending them needs.
            feed.Preload(visit with { Posts = [.. visit.Posts.Where(post => post.Media.Count == 1 || post.Media.All(media => media.Id.Length > 0))] });
            inbox.Preload(visit.Threads);
        }
    }

    public void Save()
    {
        var list = feed.Posts(HomeFeed.Kinds[0].Key);
        if (session.State != SessionState.SignedIn || list.ReadAt is not { } readAt || list.Items.Count == 0)
        {
            return;
        }

        // The next visit goes on where this one ended, not with posts the user has already passed.
        var posts = list.Newest;
        var first = !list.HasNew && feed.LastSeen is { } seen ? Math.Max(0, list.Items.IndexOf(seen)) : 0;
        store.Save(new LastVisit(
            readAt,
            feed.OwnUsername,
            feed.OwnPicture,
            [.. posts.Skip(Math.Min(first, Math.Max(0, posts.Count - MostPosts))).Take(MostPosts).Select(AsItIsNow)],
            [.. feed.Stories.Take(MostStories)],
            [.. inbox.Threads.Take(MostThreads)]) { Seen = feed.TakeSeen(), Known = feed.Known });
    }

    /// <summary>A post with what the user has done since it was read.</summary>
    private FeedPost AsItIsNow(FeedPost post) => post with
    {
        IsLiked = actions.IsLiked(post),
        Likes = actions.Likes(post),
        IsSaved = actions.IsSaved(post),
        IsFollowingAuthor = post.IsFollowingAuthor is { } was ? actions.IsFollowing(post.AuthorId, was, post.ReadAt) : null,
    };
}
