namespace InstagramDesktop.Infrastructure;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InstagramDesktop");

    public static string Settings { get; } = Path.Combine(Root, "settings.json");

    /// <summary>The themes that the user made.</summary>
    public static string Themes { get; } = Path.Combine(Root, "themes");

    /// <summary>What the app showed last. Windows encrypts it for this user.</summary>
    public static string LastVisit { get; } = Path.Combine(Root, "last-visit.bin");

    /// <summary>Whom the user has pinned for sending. Windows encrypts it for this user.</summary>
    public static string Pinned { get; } = Path.Combine(Root, "pinned.bin");

    /// <summary>What the user has typed in conversations but not sent. Windows encrypts it for this user.</summary>
    public static string Unsent { get; } = Path.Combine(Root, "unsent.bin");

    /// <summary>The posts and stories that were put aside. Windows encrypts it for this user.</summary>
    public static string Drafts { get; } = Path.Combine(Root, "drafts.bin");

    /// <summary>Copies of the photos and videos of these drafts.</summary>
    public static string DraftFiles { get; } = Path.Combine(Root, "drafts");

    /// <summary>The setup file of a newer version, while it is needed.</summary>
    public static string Update { get; } = Path.Combine(Root, "update");

    public static string Logs { get; } = Path.Combine(Root, "logs");

    /// <summary>The browser profile that holds the Instagram session.</summary>
    public static string WebProfile { get; } = Path.Combine(Root, "web-profile");
}
