namespace InstagramDesktop.Infrastructure.Integration;

public sealed record IntegrationServiceOptions(string ServiceDirectory)
{
    public TimeSpan StartupTimeout { get; init; } = TimeSpan.FromSeconds(20);

    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan HealthInterval { get; init; } = TimeSpan.FromSeconds(10);

    private string BundledPython => Path.Combine(ServiceDirectory, "python", "python.exe");

    /// <summary>The installed app brings its own Python. The source tree uses the environment from scripts/setup.ps1.</summary>
    public string PythonPath => File.Exists(BundledPython) ? BundledPython : Path.Combine(ServiceDirectory, ".venv", "Scripts", "python.exe");

    /// <summary>Finds the service next to the app, or in one of its parent folders when it runs from the source tree.</summary>
    public static IntegrationServiceOptions FindFrom(string startDirectory)
    {
        for (var directory = new DirectoryInfo(startDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "integration", "instagram_service");
            if (Directory.Exists(candidate))
            {
                return new IntegrationServiceOptions(candidate);
            }
        }

        // The service host reports the missing files, so the window can still open and explain it.
        return new IntegrationServiceOptions(Path.Combine(startDirectory, "integration", "instagram_service"));
    }
}
