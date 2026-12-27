using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>A song or someone's own sound, and the reels that use it. Use this class on the UI thread only.</summary>
public sealed partial class SongFeed : ObservableObject
{
    public SongFeed(InstagramLists lists, string id)
    {
        Id = id;
        Reels = lists.With(id, page => Page = page);
    }

    public string Id { get; }

    public PagedList<FeedPost> Reels { get; }

    /// <summary>What Instagram says about the song. It comes with the first reels, and is null until then.</summary>
    [ObservableProperty]
    public partial SongPage? Page { get; private set; }
}
