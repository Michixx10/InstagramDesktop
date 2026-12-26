namespace InstagramDesktop.Core.Models;

/// <summary>One page of a list from instagram.com.</summary>
/// <param name="Next">Where the next page starts, or null if this was the last one.</param>
public sealed record Batch<T>(IReadOnlyList<T> Items, string? Next);
