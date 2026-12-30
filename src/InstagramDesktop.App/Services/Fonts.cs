using System.Runtime.InteropServices;

namespace InstagramDesktop.App.Services;

/// <summary>The fonts on this PC.</summary>
internal static class Fonts
{
    private const byte AnyLetters = 1;
    private const byte OnlySymbols = 2;

    private delegate int Tell(ref LogFont font, nint size, uint type, nint state);

    /// <summary>The names of all fonts that have letters, in the order of the alphabet.</summary>
    public static IReadOnlyList<string> ReadNames()
    {
        var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        var screen = GetDC(0);
        try
        {
            var any = new LogFont { Letters = AnyLetters, FaceName = "" };
            _ = EnumFontFamiliesEx(screen, ref any, Add, 0, 0);
        }
        finally
        {
            _ = ReleaseDC(0, screen);
        }

        return [.. names];

        int Add(ref LogFont font, nint size, uint type, nint state)
        {
            // An @ stands before the same font for writing from top to bottom.
            if (font.Letters != OnlySymbols && font.FaceName is { Length: > 0 } name && name[0] != '@')
            {
                names.Add(name);
            }

            return 1;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct LogFont
    {
        public int Height;
        public int Width;
        public int Escapement;
        public int Orientation;
        public int Weight;
        public byte Italic;
        public byte Underline;
        public byte StrikeOut;
        public byte Letters;
        public byte OutPrecision;
        public byte ClipPrecision;
        public byte Quality;
        public byte PitchAndFamily;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string FaceName;
    }

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint screen);

    [DllImport("gdi32.dll", EntryPoint = "EnumFontFamiliesExW", CharSet = CharSet.Unicode)]
    private static extern int EnumFontFamiliesEx(nint screen, ref LogFont wanted, Tell tell, nint state, uint flags);
}
