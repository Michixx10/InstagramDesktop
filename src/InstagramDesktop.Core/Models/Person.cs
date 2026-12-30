namespace InstagramDesktop.Core.Models;

/// <summary>An account in a list, such as followers or search results.</summary>
/// <param name="Id">The account's number on Instagram.</param>
/// <param name="Note">A short line under the name, or empty.</param>
/// <param name="IsFollowing">Null if this data does not say.</param>
public sealed record Person(
    string Id,
    string Username,
    string FullName,
    Uri? Avatar,
    bool IsVerified,
    string Note = "",
    bool? IsFollowing = null,
    bool HasRequested = false)
{
    /// <summary>What Instagram calls the account in conversations, or empty if this data does not say.</summary>
    public string ContactId { get; init; } = "";

    /// <summary>Whether they liked what the list is about. Only the viewers of a story say so.</summary>
    public bool HasLiked { get; init; }

    public string Path => $"/{Username}/";

    /// <summary>What stands under the username.</summary>
    public string Details => Note.Length == 0 || FullName.Length == 0 ? FullName + Note : $"{FullName} • {Note}";
}

public enum SearchTermKind
{
    Words,
    Hashtag,
    Place,
}

/// <summary>Something else the search found or remembers.</summary>
/// <param name="Id">Its number on Instagram. Words have none.</param>
public sealed record SearchTerm(SearchTermKind Kind, string Id, string Text, string Details, string Path);

/// <summary>One line of the search: a person or a term, and the other is null.</summary>
public sealed record SearchHit(Person? Person, SearchTerm? Term)
{
    public string Key => Person?.Path ?? Term!.Path;
}
