namespace InstagramDesktop.Infrastructure;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InstagramDesktop");

    public static string Settings { get; } = Path.Combine(Root, "settings.json");

    /// <summary>What the app showed last. Windows encrypts it for this user.</summary>
    public static string LastVisit { get; } = Path.Combine(Root, "last-visit.bin");

    /// <summary>Whom the user has pinned for sending. Windows encrypts it for this user.</summary>
    public static string Pinned { get; } = Path.Combine(Root, "pinned.bin");

    public static string Logs { get; } = Path.Combine(Root, "logs");

    /// <summary>The browser profile that holds the Instagram session.</summary>
    public static string WebProfile { get; } = Path.Combine(Root, "web-profile");
}
