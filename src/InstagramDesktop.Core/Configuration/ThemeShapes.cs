namespace InstagramDesktop.Core.Configuration;

public enum PictureShape
{
    Round,
    Rounded,
    Square,
}

public enum PostFrame
{
    Framed,
    Flat,
}

public enum PostButtons
{
    Icons,
    Words,
}

public enum ProfileFrame
{
    Open,
    Card,
    Classic,
}

public enum TileShape
{
    Tall,
    Square,
}

public enum IconSet
{
    Outline,
    Filled,
    Classic,
}

public enum BubbleShape
{
    /// <summary>Several messages of one person look like one piece.</summary>
    Joined,
    Separate,

    /// <summary>The last one has a sharp corner on the side of the person who wrote it.</summary>
    Pointed,
}

/// <summary>What a theme changes besides the colours.</summary>
public record ThemeShapes
{
    public const string UsualLogoFont = "Segoe Script";
    public const int UsualCorners = 16;
    public const int MostCorners = 24;
    public const int FewestColumns = 2;
    public const int MostColumns = 6;
    public const int WidestGap = 20;

    private const int UsualBubble = 18;

    private static readonly ThemeShapes Usual = new();

    /// <summary>The name of the font for all words, or null for the one of Windows.</summary>
    public string? Font { get; init; }

    /// <summary>The name of the font for the word Instagram, or null for the app's own.</summary>
    public string? LogoFont { get; init; }

    /// <summary>How round a card is. Everything smaller, such as a button, follows it.</summary>
    public int Corners { get; init => field = Math.Clamp(value, 0, MostCorners); } = UsualCorners;

    /// <summary>The pictures of people.</summary>
    public PictureShape Pictures { get; init; }

    public PostFrame Posts { get; init; }

    /// <summary>What stands below a post.</summary>
    public PostButtons Buttons { get; init; }

    public ProfileFrame Profile { get; init; }

    /// <summary>The messages of a chat.</summary>
    public BubbleShape Bubbles { get; init; }

    /// <summary>How round messages are. Null to follow <see cref="Corners"/>.</summary>
    public int? BubbleCorners { get; init => field = value is { } round ? Math.Clamp(round, 0, MostCorners) : null; }

    /// <summary>How many photos stand side by side on a profile and in Explore. 0 to leave it to the app.</summary>
    public int Columns { get; init => field = value <= 0 ? 0 : Math.Clamp(value, FewestColumns, MostColumns); }

    /// <summary>The space between these photos.</summary>
    public int Gap { get; init => field = Math.Clamp(value, 0, WidestGap); } = 4;

    public TileShape Tiles { get; init; }

    public IconSet Icons { get; init; }

    /// <summary>Icons that replace those of the set: the English name of a tab, and the code of a character in Segoe Fluent Icons, such as E734, or the name of a picture beside the theme.</summary>
    public IReadOnlyDictionary<string, string> TabIcons { get; init; } = new Dictionary<string, string>();

    public static ThemeShapes Of(AppTheme theme) => theme switch
    {
        AppTheme.Instagram2012 => new()
        {
            Corners = 5, Pictures = PictureShape.Rounded, Posts = PostFrame.Flat, Buttons = PostButtons.Words, Profile = ProfileFrame.Classic, Gap = 6, Tiles = TileShape.Square, Icons = IconSet.Classic,
        },
        AppTheme.Instagram2015 => new() { Corners = 4, Posts = PostFrame.Flat, Profile = ProfileFrame.Card, Gap = 2, Tiles = TileShape.Square, Icons = IconSet.Filled },
        _ => Usual,
    };

    /// <summary>How round something is that has this radius in the app's own look.</summary>
    public double Round(double usual) => usual * Corners / UsualCorners;

    /// <summary>How round a message is that stands alone.</summary>
    public double RoundBubble() => BubbleCorners ?? Round(UsualBubble);

    /// <summary>How round a message is on the side of the person who wrote it, at the top and at the bottom.</summary>
    /// <param name="isFirst">Whether it is the first of several that they sent in a row.</param>
    public (double Top, double Bottom) RoundBubbleSide(bool isFirst, bool isLast)
    {
        var round = RoundBubble();
        var joined = Math.Min(round, Round(4));
        return Bubbles switch
        {
            BubbleShape.Separate => (round, round),
            BubbleShape.Pointed => (round, isLast ? 0 : round),
            _ => (isFirst ? round : joined, isLast ? round : joined),
        };
    }

    /// <summary>How round the picture of a person is.</summary>
    public double RoundPicture(double size) => Pictures switch
    {
        PictureShape.Round => size / 2,
        PictureShape.Rounded => size * 0.15,
        _ => 0,
    };
}
