using System.Text.RegularExpressions;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Tests;

public sealed partial class CheckTests
{
    private static readonly CheckFinding Pin = new("pin one", "The website has no pinPart.");
    private static readonly CheckFinding Block = new("block", "Only doing it would show whether it works.");

    [Fact]
    public void One_broken_thing_does_not_condemn_the_rest()
    {
        Assert.Equal(CheckState.Works, CheckReport.Judge("Comments", 3, [], []).State);
        Assert.Equal(CheckState.Works, CheckReport.Judge("Comments", 3, [], [Block]).State);
        Assert.Equal(CheckState.PartlyBroken, CheckReport.Judge("Comments", 3, [Pin], [Block]).State);

        // What could not be tried does not count as working.
        Assert.Equal(CheckState.Broken, CheckReport.Judge("Comments", 2, [Pin], [Block]).State);
        Assert.Equal(CheckState.Unknown, CheckReport.Judge("Comments", 1, [], [Block]).State);
        Assert.Equal("Doesn't work: pin one\nNot checked: block", CheckReport.Judge("Comments", 3, [Pin], [Block]).Note);
    }

    [Theory]
    [InlineData("PolarisPostRootQuery: status 0", true)]
    [InlineData("/api/v1/feed/saved/posts/: status 429", true)]
    [InlineData("PolarisPostRootQuery: status 400", false)]
    [InlineData("The website has no PolarisPostRootQuery.", false)]
    public void Only_the_connection_and_limits_stop_a_check(string why, bool isInterruption) => Assert.Equal(isInterruption, CheckReport.IsInterruption(why));

    [Fact]
    public void The_report_says_what_to_repair()
    {
        var report = CheckReport.Write("1.2.3", new DateTimeOffset(2030, 1, 2, 0, 0, 0, TimeSpan.Zero), [new CheckResult("Home", CheckState.Works), CheckReport.Judge("Comments", 3, [Pin], [Block])]);

        Assert.StartsWith("Instagram Desktop 1.2.3, checked on 2030-01-02", report, StringComparison.Ordinal);
        Assert.Contains("Home: works", report, StringComparison.Ordinal);
        Assert.Contains("- broken: pin one. The website has no pinPart.", report, StringComparison.Ordinal);
        Assert.Contains("- not checked: block.", report, StringComparison.Ordinal);
        Assert.Contains("docs/architecture.md", report, StringComparison.Ordinal);
    }

    /// <summary>The check has its own list of what the app needs from the website. This finds what is in one of the two places only.</summary>
    [Fact]
    public void The_check_knows_everything_the_app_needs()
    {
        var folder = Path.Combine(FindRepository(), "src", "InstagramDesktop.App", "Services");
        var check = File.ReadAllText(Path.Combine(folder, "Checkup.cs"));
        var app = string.Join("\n", Directory.GetFiles(folder, "*.cs").Where(file => Path.GetFileName(file) != "Checkup.cs").Select(File.ReadAllText));

        var parts = Part().Matches(app).Select(match => match.Groups.Values.Skip(1).First(group => group.Success).Value).ToHashSet();
        Assert.True(parts.Count > 100);
        Assert.Equal([], parts.Where(part => !check.Contains($"\"{part}\"", StringComparison.Ordinal) && !check.Contains($"\"{part}.", StringComparison.Ordinal)));

        // The beginning is enough for an address that is put together.
        var addresses = Address().Matches(app).Select(match => match.Groups[1].Success ? match.Groups[1].Value : $"{match.Groups[2].Value}\"").ToHashSet();
        Assert.True(addresses.Count > 20);
        Assert.Equal([], addresses.Where(address => !check.Contains($"\"{address}", StringComparison.Ordinal)));

        // The other way round: the check looks for nothing that the app does not use any more.
        var checkedParts = Regex.Matches(check, """"([A-Za-z_]\w*(?:Query|Mutation)\w*)"""").Select(match => match.Groups[1].Value);
        Assert.Equal([], checkedParts.Where(part => !app.Contains(part, StringComparison.Ordinal)));
    }

    // Named questions and changes, functions that are called by name, and what the scripts in InstagramPage look for.
    [GeneratedRegex("""
        "(\w+(?:Query|Mutation)(?:_\w+)?)"|find\('(\w+)(?:\.graphql)?'\)|RunAsync\(\s*"(\w+)"
        """)]
    private static partial Regex Part();

    [GeneratedRegex("""
        \$"(/api/v1/[^"{?]+)|"(/api/v1/[^"]+)"
        """)]
    private static partial Regex Address();

    private static string FindRepository()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "Directory.Build.props")))
        {
            folder = folder.Parent!;
        }

        return folder.FullName;
    }
}
