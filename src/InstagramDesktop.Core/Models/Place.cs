namespace InstagramDesktop.Core.Models;

/// <summary>A place that a post can name.</summary>
/// <param name="PageId">Its page on Facebook, or empty.</param>
public sealed record Place(string Id, string PageId, string Name, string Address, double Latitude, double Longitude)
{
    public string Text => Address.Length > 0 ? $"{Name} • {Address}" : Name;
}
