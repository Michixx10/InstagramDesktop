using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace InstagramDesktop.Core.Configuration;

/// <summary>A theme that a user made. Each is a small file that docs/themes.md describes. Only the name and three colours have to be there.</summary>
public sealed record OwnTheme : ThemeShapes
{
    public const int LongestName = 40;
    public const int StrongestWallpaper = 100;

    private const int LongestFont = 100;

    // Below this, words are as good as gone, and with them the way back to the settings.
    private const double Unreadable = 2;

    /// <summary>What WCAG asks for between words and what is behind them.</summary>
    public const double Readable = 4.5;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false), new ColorConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        WriteIndented = true,
    };

    /// <summary>The name of its file, or empty before it is saved.</summary>
    [JsonIgnore]
    public string File { get; init; } = "";

    [JsonPropertyOrder(-3)]
    public required string Name { get; init; }

    [JsonPropertyOrder(-2)]
    public required uint Background { get; init; }

    [JsonPropertyOrder(-2)]
    public required uint Text { get; init; }

    /// <summary>Buttons and links, and the user's own messages if those have no colour of their own.</summary>
    [JsonPropertyOrder(-2)]
    public required uint Accent { get; init; }

    // The app finds a fitting colour for each of these that is missing.
    [JsonPropertyOrder(-1)]
    public uint? AccentText { get; init; }

    [JsonPropertyOrder(-1)]
    public uint? Card { get; init; }

    [JsonPropertyOrder(-1)]
    public uint? QuietText { get; init; }

    [JsonPropertyOrder(-1)]
    public uint? Lines { get; init; }

    [JsonPropertyOrder(-1)]
    public uint? Names { get; init; }

    /// <summary>The band at the top of the window. There is none without this.</summary>
    [JsonPropertyOrder(-1)]
    public uint? Band { get; init; }

    [JsonPropertyOrder(-1)]
    public uint? BandEnd { get; init; }

    /// <summary>What is behind the tabs.</summary>
    [JsonPropertyOrder(-1)]
    public uint? Tabs { get; init; }

    [JsonPropertyOrder(-1)]
    public uint? TabsEnd { get; init; }

    [JsonPropertyOrder(-1)]
    public uint? TabsText { get; init; }

    [JsonPropertyOrder(-1)]
    public uint? OwnBubbles { get; init; }

    [JsonPropertyOrder(-1)]
    public uint? OtherBubbles { get; init; }

    /// <summary>The name of a picture in the same folder. The pages lie on it.</summary>
    [JsonPropertyOrder(-1)]
    public string? Wallpaper { get; init; }

    /// <summary>How much of the picture can be seen through the background colour, in percent.</summary>
    [JsonPropertyOrder(-1)]
    public int WallpaperStrength { get; init => field = Math.Clamp(value, 0, StrongestWallpaper); } = 30;

    /// <summary>All colours, with those that were left out. Words that could not be seen at all are black or white.</summary>
    [JsonIgnore]
    public ThemeColors Colors
    {
        get
        {
            var isDark = Rgb.On(Background) == Rgb.White;
            var text = Seen(Text, Background);
            var card = Card ?? Rgb.Mix(Background, Rgb.White, isDark ? 0.05 : 0.6);
            card = Rgb.Contrast(text, card) < Unreadable ? Background : card;
            var tabs = Tabs ?? Background;
            var tabsText = Seen(TabsText ?? (Tabs is null ? text : Rgb.Mix(Rgb.On(tabs), tabs, 0.2)), tabs);
            var chosen = Rgb.Mix(tabs, Rgb.On(tabs), 0.16);
            return new(
                isDark, Background, card, text, Seen(QuietText ?? Rgb.Mix(text, Background, 0.3), Background), Lines ?? Rgb.Mix(Background, text, 0.15),
                Rgb.Mix(Background, text, 0.06), Rgb.Mix(Background, text, 0.12), Accent, Seen(AccentText ?? Rgb.On(Accent), Accent))
            {
                Bars = new(
                    Seen(Names ?? text, card), Band, BandEnd ?? Band ?? 0, tabs, TabsEnd ?? tabs, tabsText, Rgb.Mix(tabs, Rgb.On(tabs), 0.09), chosen, Rgb.Mix(tabs, Rgb.On(tabs), 0.18))
                {
                    BandText = Rgb.On(Band ?? 0),
                    SideChosenText = Tabs is null ? text : Rgb.On(chosen),
                },
                OwnBubble = OwnBubbles is { } own ? (own, Rgb.On(own)) : null,
                OtherBubble = OtherBubbles is { } other ? (other, Rgb.Contrast(text, other) >= Readable ? text : Rgb.On(other)) : null,
            };
        }
    }

    /// <summary>Whether words can be read well even on a part of the picture that has their colour.</summary>
    [JsonIgnore]
    public bool HasReadableWallpaper => Wallpaper is null || Rgb.Contrast(Text, Rgb.Mix(Background, Text, WallpaperStrength / 100.0)) >= Readable;

    /// <summary>A theme of the user's own that looks like another one.</summary>
    public static OwnTheme From(string name, ThemeColors colors, ThemeShapes shapes) => new()
    {
        Name = name,
        Background = colors.Background,
        Text = colors.Text,
        Accent = colors.Accent,
        AccentText = colors.AccentText,
        Card = colors.Card,
        QuietText = colors.SecondaryText,
        Lines = colors.Border,
        Names = colors.Bars?.Name,
        Band = colors.Bars?.Band,
        BandEnd = colors.Bars?.Band is null ? null : colors.Bars.BandEnd,
        Tabs = colors.Bars?.Side,
        TabsEnd = colors.Bars?.SideEnd,
        TabsText = colors.Bars?.SideText,
        Corners = shapes.Corners,
        Pictures = shapes.Pictures,
        Posts = shapes.Posts,
        Buttons = shapes.Buttons,
        Profile = shapes.Profile,
        Font = shapes.Font,
        LogoFont = shapes.LogoFont,
        Bubbles = shapes.Bubbles,
        BubbleCorners = shapes.BubbleCorners,
        Columns = shapes.Columns,
        Gap = shapes.Gap,
        Tiles = shapes.Tiles,
        Icons = shapes.Icons,
        TabIcons = shapes.TabIcons,
    };

    /// <exception cref="JsonException">This is not a theme. The message says why.</exception>
    public static OwnTheme Parse(string text)
    {
        var theme = JsonSerializer.Deserialize<OwnTheme>(text, Json) ?? throw new JsonException("There is nothing in it.");
        var name = theme.Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            throw new JsonException("It has no name.");
        }

        var icons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (tab, code) in theme.TabIcons ?? new Dictionary<string, string>())
        {
            // The part of Unicode that icon fonts use. Anything else would be an ordinary letter, or nothing.
            icons[tab] = int.TryParse(code, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var number) && number is >= 0xE000 and <= 0xF8FF
                ? number.ToString("X4", CultureInfo.InvariantCulture)
                : IsPicture(code) ? code
                : code?.Contains("://", StringComparison.Ordinal) == true ? throw new JsonException($"The icon \"{code}\" is a link. The app can fetch it if you add it there, under \"Icons of the tabs\".")
                : throw new JsonException($"The icon \"{code}\" is neither a code such as E734 nor a JPG, PNG or WebP file beside the theme.");
        }

        return theme with
        {
            Name = name.Length > LongestName ? name[..LongestName].Trim() : name,
            TabIcons = icons,
            Font = FontName(theme.Font),
            LogoFont = FontName(theme.LogoFont),
            Wallpaper = string.IsNullOrWhiteSpace(theme.Wallpaper) ? null
                : IsPicture(theme.Wallpaper) ? theme.Wallpaper
                : throw new JsonException($"The background picture \"{theme.Wallpaper}\" is not a JPG, PNG or WebP file beside the theme."),
        };
    }

    // Themes come from other people. Windows would also take the address of a file here, even one on another computer.
    private static string? FontName(string? font) => string.IsNullOrWhiteSpace(font) ? null
        : font.Length > LongestFont || font.AsSpan().ContainsAny("/\\:#") ? throw new JsonException($"\"{font}\" is not the name of a font.")
        : font.Trim();

    private static bool IsPicture(string? file) => Path.GetFileName(file) == file && Path.GetExtension(file)?.ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp";

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    private static uint Seen(uint color, uint background) => Rgb.Contrast(color, background) < Unreadable ? Rgb.On(background) : color;

    /// <summary>Writes a colour the way websites and drawing programs do: #RRGGBB.</summary>
    private sealed class ColorConverter : JsonConverter<uint>
    {
        public override uint Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var text = reader.TokenType == JsonTokenType.String ? reader.GetString()! : "";
            return text.Length == 7 && text[0] == '#' && uint.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var color)
                ? color
                : throw new JsonException($"The colour \"{text}\" is not written like #1A2B3C.");
        }

        public override void Write(Utf8JsonWriter writer, uint value, JsonSerializerOptions options) => writer.WriteStringValue($"#{value:X6}");
    }
}
