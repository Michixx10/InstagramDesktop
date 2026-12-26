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
        new SettingsStore(FilePath).Save(new AppSettings(AppTheme.Dark));
        Assert.Equal(AppTheme.Dark, new SettingsStore(FilePath).Load().Theme);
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
