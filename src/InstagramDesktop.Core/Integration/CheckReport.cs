using System.Globalization;
using System.Text;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Core.Integration;

/// <summary>Puts what a check of the app has found into words.</summary>
public static class CheckReport
{
    /// <param name="steps">How many things were looked at.</param>
    public static CheckResult Judge(string name, int steps, IReadOnlyList<CheckFinding> broken, IReadOnlyList<CheckFinding> untried)
    {
        var state = broken.Count == 0 ? (untried.Count == steps ? CheckState.Unknown : CheckState.Works)
            : broken.Count + untried.Count == steps ? CheckState.Broken
            : CheckState.PartlyBroken;
        var lines = new List<string>();
        if (broken.Count > 0)
        {
            lines.Add($"Doesn't work: {Names(broken)}");
        }

        if (untried.Count > 0)
        {
            lines.Add($"Not checked: {Names(untried)}");
        }

        return new CheckResult(name, state, string.Join("\n", lines)) { Broken = broken, Untried = untried };
    }

    /// <summary>Whether this says nothing about the app: there is no connection, or Instagram has had too many questions.</summary>
    public static bool IsInterruption(string why) =>
        why.Contains("status 0", StringComparison.Ordinal) || why.Contains("status 429", StringComparison.Ordinal) || why.Contains("HTTP_TRANSPORT_ERROR", StringComparison.Ordinal);

    /// <summary>The whole result as a text to pass on. It has nothing in it about the user.</summary>
    /// <param name="app">The version of the app.</param>
    public static string Write(string app, DateTimeOffset when, IReadOnlyList<CheckResult> results)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Instagram Desktop {app}, checked on {when:yyyy-MM-dd}");
        foreach (var result in results)
        {
            // The findings follow with their reasons, so the note would only say them twice.
            var note = result.Broken.Count + result.Untried.Count > 0 || result.Note.Length == 0 ? "" : $" ({result.Note})";
            text.AppendLine(CultureInfo.InvariantCulture, $"{result.Name}: {Name(result.State)}{note}");
            foreach (var finding in result.Broken)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  - broken: {finding.What}. {finding.Why}");
            }

            foreach (var finding in result.Untried)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  - not checked: {finding.What}. {finding.Why}");
            }
        }

        if (results.Any(result => result.Broken.Count > 0))
        {
            text.AppendLine();
            text.AppendLine("The names above are in src/InstagramDesktop.App/Services. How to find what Instagram calls them now:");
            text.AppendLine("https://github.com/Michixx10/InstagramDesktop/blob/main/docs/architecture.md#when-instagram-changes-something");
        }

        return text.ToString();
    }

    public static string Name(CheckState state) => state switch
    {
        CheckState.Works => "works",
        CheckState.Old => "out of date",
        CheckState.PartlyBroken => "partly broken",
        CheckState.Broken => "broken",
        CheckState.Checking => "being checked",
        _ => "not checked",
    };

    private static string Names(IEnumerable<CheckFinding> findings) => string.Join(", ", findings.Select(finding => finding.What));
}
