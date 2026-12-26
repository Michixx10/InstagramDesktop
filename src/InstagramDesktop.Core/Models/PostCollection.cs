namespace InstagramDesktop.Core.Models;

/// <summary>A group of saved posts. Only the user can see it.</summary>
public sealed record PostCollection(string Id, string Name, Uri? Cover);

/// <summary>One of the user's own old stories.</summary>
/// <param name="ReelId">The day it belongs to, as Instagram names it.</param>
public sealed record ArchivedStory(string ReelId, string AuthorId, Story Story)
{
    public Uri? Picture => Story.Media.Image;

    public bool IsVideo => Story.Media.Video is not null;

    public string Day => Story.TakenAt.ToLocalTime().ToString("d MMM yyyy");

    public string Description => $"{(IsVideo ? "Video" : "Photo")} from {Day}";
}
