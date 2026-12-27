using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Infrastructure.Settings;

namespace InstagramDesktop.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("instagram-desktop-");

    private string FilePath => Path.Combine(_directory.FullName, "nested", "settings.json");

    [Fact]
    public void Saved_settings_are_loaded_again()
    {
        var settings = new AppSettings(AppTheme.Dark) { Volume = 0.35 };
        new SettingsStore(FilePath).Save(settings);
        Assert.Equal(settings, new SettingsStore(FilePath).Load());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{ not json")]
    [InlineData("null")]
    public void Missing_or_damaged_file_gives_defaults(string? content)
    {
        if (content is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, content);
        }

        Assert.Equal(new AppSettings(), new SettingsStore(FilePath).Load());
    }

    public void Dispose() => _directory.Delete(recursive: true);
}
