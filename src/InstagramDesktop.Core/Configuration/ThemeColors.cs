namespace InstagramDesktop.Core.Configuration;

/// <summary>The colours of a theme, as RGB. It builds on the light or the dark one, which keeps everything that is not named here.</summary>
public sealed record ThemeColors(
    bool IsDark, uint Background, uint Card, uint Text, uint SecondaryText, uint Border, uint Hover, uint Pressed, uint Accent, uint AccentText)
{
    /// <summary>Set if names, the top of the window or the tabs have colours of their own.</summary>
    public BarColors? Bars { get; init; }

    /// <summary>The user's own messages. Null to look like the main buttons.</summary>
    public (uint Fill, uint Text)? OwnBubble { get; init; }

    /// <summary>The messages of others. Null to look like something that is pressed.</summary>
    public (uint Fill, uint Text)? OtherBubble { get; init; }

    /// <summary>Null for the light and the dark theme and the one that follows Windows.</summary>
    public static ThemeColors? Of(AppTheme theme) => theme switch
    {
        AppTheme.Black => new(true, 0x000000, 0x101010, 0xF5F5F5, 0xA3A3A3, 0x262626, 0x171717, 0x242424, 0x4A5DF9, 0xFFFFFF),
        AppTheme.Instagram2015 => new(false, 0xFAFAFA, 0xFFFFFF, 0x2E2F31, 0x6B6D71, 0xE1E3E6, 0xF0F2F4, 0xE4E7EB, 0x125688, 0xFFFFFF)
        {
            Bars = new(Name: 0x125688, Band: 0x125688, BandEnd: 0x125688, Side: 0x27282B, SideEnd: 0x27282B, SideText: 0xA7A9AD, SideHover: 0x3A3B3F, SideChosen: 0x121314, SideEdge: 0x1B1C1E),
        },
        AppTheme.Instagram2012 => new(false, 0xDBDCDE, 0xF4F4F4, 0x2A2D31, 0x54585E, 0xB9BBBF, 0xCFD1D4, 0xC3C5C9, 0x2A6596, 0xFFFFFF)
        {
            Bars = new(Name: 0x2A6596, Band: 0x507EA0, BandEnd: 0x2F6088, Side: 0x5D5D5D, SideEnd: 0x3F3F3F, SideText: 0xE0E0E0, SideHover: 0x353535, SideChosen: 0x121212, SideEdge: 0x2B2B2B),
        },
        AppTheme.Ocean => new(true, 0x071A2B, 0x0C2438, 0xEAF4FB, 0x93AEC2, 0x17364F, 0x0E2A41, 0x163853, 0x38BDF8, 0x04202F),
        AppTheme.Forest => new(true, 0x0E1A14, 0x15241C, 0xEEF5F0, 0x9DB3A5, 0x23382C, 0x182A20, 0x21382B, 0x5CCB8A, 0x06210F),
        AppTheme.Plum => new(true, 0x1A0F24, 0x241633, 0xF6EEFB, 0xB7A3C6, 0x372449, 0x281939, 0x36234B, 0xE879C6, 0x2B0A22),
        AppTheme.Sunset => new(true, 0x1D1210, 0x291A17, 0xFBF0EC, 0xC4A59C, 0x3D2823, 0x2C1C18, 0x3C2722, 0xFF8A5B, 0x2C0F04),
        AppTheme.Blossom => new(false, 0xFFF5F7, 0xFFFFFF, 0x3A1A24, 0x85566A, 0xF3D3DC, 0xFDE8EE, 0xF9DAE3, 0xC92C63, 0xFFFFFF),
        AppTheme.Sand => new(false, 0xFAF5EC, 0xFFFDF8, 0x33281A, 0x716049, 0xE6DAC6, 0xF2E9DA, 0xE9DDC9, 0xA8551B, 0xFFFFFF),
        AppTheme.Lavender => new(false, 0xF7F5FF, 0xFFFFFF, 0x221B3A, 0x675F85, 0xDDD7F2, 0xEEEAFC, 0xE3DDF7, 0x6D4AE0, 0xFFFFFF),
        AppTheme.Mint => new(false, 0xF1FAF6, 0xFFFFFF, 0x12291F, 0x4F6B5F, 0xCFE6DB, 0xE4F4EC, 0xD5EBE0, 0x0B7A57, 0xFFFFFF),
        _ => null,
    };
}

/// <summary>Such as in an old Instagram, which had a blue band at the top, dark tabs and blue names.</summary>
/// <param name="Band">Null to have no band.</param>
public sealed record BarColors(uint Name, uint? Band, uint BandEnd, uint Side, uint SideEnd, uint SideText, uint SideHover, uint SideChosen, uint SideEdge)
{
    public uint BandText { get; init; } = Rgb.White;

    public uint SideChosenText { get; init; } = Rgb.White;
}
