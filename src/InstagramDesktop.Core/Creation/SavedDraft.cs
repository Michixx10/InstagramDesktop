using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Core.Creation;

/// <summary>A post or story that the user put aside, as it is kept on this PC. What a file from an older version does not have keeps the value it has here.</summary>
public sealed record SavedDraft
{
    public string Id { get; init; } = "";

    public DateTimeOffset At { get; init; }

    public bool IsStory { get; init; }

    public double Ratio { get; init; }

    public string Caption { get; init; } = "";

    public Place? Place { get; init; }

    public IReadOnlyList<Person> Collaborators { get; init; } = [];

    public bool HidesLikes { get; init; }

    public bool DisablesComments { get; init; }

    public bool IsAi { get; init; }

    public IReadOnlyList<SavedItem> Items { get; init; } = [];
}

/// <summary>A photo or video of a saved draft, and what the user did with it.</summary>
public sealed record SavedItem
{
    /// <summary>The name of the app's own copy, or a whole path as long as there is none.</summary>
    public string File { get; init; } = "";

    public bool IsVideo { get; init; }

    public double Zoom { get; init; } = 1;

    public double CenterX { get; init; } = 0.5;

    public double CenterY { get; init; } = 0.5;

    public PictureLook Look { get; init; } = PictureLook.None;

    public string Description { get; init; } = "";

    public IReadOnlyList<PersonTag> Tags { get; init; } = [];

    public double Start { get; init; }

    /// <summary>Null for the end of the video.</summary>
    public double? End { get; init; }

    public double Cover { get; init; }

    public bool IsMuted { get; init; }

    /// <summary>ARGB, like all colours here.</summary>
    public uint Background { get; init; } = 0xFF0C1014;

    public double StoryScale { get; init; } = 1;

    public double StoryX { get; init; }

    public double StoryY { get; init; }

    public IReadOnlyList<SavedText> Texts { get; init; } = [];

    public IReadOnlyList<SavedStroke> Strokes { get; init; } = [];
}

/// <param name="X">Where it is on the picture as it is shared, from 0 to 1.</param>
public sealed record PersonTag(Person Person, double X, double Y);

public sealed record SavedText(string Text, uint Color, double Size, bool HasPatch, double X, double Y);

public sealed record SavedStroke(uint Color, double Width, IReadOnlyList<SavedPoint> Points);

public sealed record SavedPoint(double X, double Y);
