namespace InstagramDesktop.Core.Models;

public enum CheckState
{
    Waiting,
    Checking,
    Works,

    /// <summary>It works, but there is a newer one.</summary>
    Old,

    /// <summary>Nothing of it could be tried.</summary>
    Unknown,

    /// <summary>Some of it works.</summary>
    PartlyBroken,
    Broken,
}

/// <summary>Something that did not work, or that could not be tried.</summary>
/// <param name="What">In the user's words, such as <c>pin a comment</c>.</param>
/// <param name="Why">For whoever repairs it: what the app asked for, and what came back.</param>
public sealed record CheckFinding(string What, string Why);

/// <summary>How one area of the app is doing.</summary>
/// <param name="Note">What there is to say about it besides the findings, or empty.</param>
public sealed record CheckResult(string Name, CheckState State, string Note = "")
{
    public IReadOnlyList<CheckFinding> Broken { get; init; } = [];

    public IReadOnlyList<CheckFinding> Untried { get; init; } = [];
}
