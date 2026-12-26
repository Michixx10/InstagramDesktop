using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>The profiles the user has opened. Use this class on the UI thread only.</summary>
public sealed class Profiles
{
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);

    private readonly Func<string, ProfileFeed> _create;

    // shortcut: they stay until the app closes or logs out, drop the oldest if that ever uses too much memory.
    private readonly Dictionary<string, ProfileFeed> _feeds = new(StringComparer.OrdinalIgnoreCase);

    public Profiles(WebSession session, InstagramApi api, InstagramLists lists, FeatureLog features)
    {
        _create = username => new ProfileFeed(api, lists, features, username);
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WebSession.State) && session.State == SessionState.SignedOut)
            {
                _feeds.Clear();
            }
        };
    }

    /// <summary>Returns the profile as it was a few minutes ago, or one that still has to load.</summary>
    public ProfileFeed Open(string username)
    {
        if (!_feeds.TryGetValue(username, out var feed) || (feed.Profile is { } profile && DateTimeOffset.Now - profile.ReadAt > Fresh))
        {
            _feeds[username] = feed = _create(username);
        }

        return feed;
    }
}
