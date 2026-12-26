namespace InstagramDesktop.Core.Models;

/// <summary>What is more interesting comes first.</summary>
public enum FriendActionKind
{
    Reposted,
    Commented,
    Liked,
}

/// <summary>What someone thinks of a repost.</summary>
/// <param name="Emoji">Empty if they reposted the same post.</param>
public sealed record RepostReaction(Person Person, string Emoji, string Text);

/// <summary>Something that the user or a person they follow did with a post.</summary>
/// <param name="Words">What they wrote with their repost or as a comment, or empty.</param>
public sealed record FriendAction(Person Person, FriendActionKind Kind, string Words = "")
{
    /// <summary>What Instagram calls a repost, or empty. Changing or answering it needs this.</summary>
    public string Id { get; init; } = "";

    /// <summary>Whether the user likes this repost.</summary>
    public bool IsLiked { get; init; }

    /// <summary>What others did with a repost.</summary>
    public IReadOnlyList<RepostReaction> Reactions { get; init; } = [];

    public string Text => Kind switch
    {
        FriendActionKind.Reposted => "Reposted this",
        FriendActionKind.Commented => "Commented on this",
        _ => "Liked this",
    };

    /// <summary>One group for each person, starting with those who wrote something.</summary>
    public static IReadOnlyList<IReadOnlyList<FriendAction>> ByPerson(IEnumerable<FriendAction> actions) =>
    [
        .. actions
            .GroupBy(action => action.Person.Username)
            .Select(did => (IReadOnlyList<FriendAction>)[.. did.DistinctBy(action => action.Kind).OrderBy(action => action.Kind)])
            .OrderBy(did => did[0].Words.Length == 0)
            .ThenBy(did => did[0].Kind),
    ];
}
