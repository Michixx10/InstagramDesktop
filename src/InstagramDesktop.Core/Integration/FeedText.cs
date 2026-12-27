using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace InstagramDesktop.Core.Integration;

/// <summary>How numbers, times and captions read in the feed.</summary>
public static partial class FeedText
{
    public static string Age(DateTimeOffset takenAt, DateTimeOffset now)
    {
        var age = now - takenAt;
        return age switch
        {
            { TotalMinutes: < 1 } => "now",
            { TotalHours: < 1 } => $"{(int)age.TotalMinutes}m",
            { TotalDays: < 1 } => $"{(int)age.TotalHours}h",
            { TotalDays: < 7 } => $"{(int)age.TotalDays}d",
            _ => $"{(int)age.TotalDays / 7}w",
        };
    }

    public static string Likes(long? likes) => likes switch
    {
        null or <= 0 => "",
        1 => "1 like",
        _ => string.Create(CultureInfo.InvariantCulture, $"{likes:N0} likes"),
    };

    public static string Comments(long comments) => comments switch
    {
        <= 0 => "",
        1 => "View 1 comment",
        _ => string.Create(CultureInfo.InvariantCulture, $"View all {comments:N0} comments"),
    };

    public static string Replies(long replies) => replies switch
    {
        <= 0 => "",
        1 => "View 1 reply",
        _ => string.Create(CultureInfo.InvariantCulture, $"View {replies:N0} replies"),
    };

    /// <summary>Whether a message is nothing but one to three emojis, which stand there large.</summary>
    public static bool IsFewEmojis(string text) =>
        text.Length is > 0 and < 30
        && new StringInfo(text).LengthInTextElements <= 3
        && text.EnumerateRunes().All(rune => rune.Value is 0x200D or 0xFE0F or (>= 0x1F3FB and <= 0x1F3FF) || Rune.GetUnicodeCategory(rune) == UnicodeCategory.OtherSymbol);

    /// <summary>What the user sees as single signs. One emoji can be several characters.</summary>
    public static string[] Symbols(string text)
    {
        List<string> symbols = [];
        for (var parts = StringInfo.GetTextElementEnumerator(text); parts.MoveNext();)
        {
            symbols.Add(parts.GetTextElement());
        }

        return [.. symbols];
    }

    /// <summary>Short from ten thousand on, and never rounded up.</summary>
    public static string Count(long number)
    {
        var (unit, name) = number switch
        {
            < 10_000 => (1, ""),
            < 1_000_000 => (1_000, "K"),
            < 1_000_000_000 => (1_000_000, "M"),
            _ => (1_000_000_000, "B"),
        };
        return unit == 1
            ? number.ToString("N0", CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{number / (unit / 10) / 10m:0.#}{name}");
    }

    /// <summary>Splits a caption into plain text and links. A link has the path it opens on instagram.com.</summary>
    public static IEnumerable<(string Text, string? Path)> Split(string caption)
    {
        var end = 0;
        foreach (Match match in Link().Matches(caption))
        {
            if (match.Index > end)
            {
                yield return (caption[end..match.Index], null);
            }

            var name = match.Value[1..];
            yield return (match.Value, match.Value[0] == '@' ? $"/{name}/" : $"/explore/tags/{Uri.EscapeDataString(name)}/");
            end = match.Index + match.Length;
        }

        if (end < caption.Length)
        {
            yield return (caption[end..], null);
        }
    }

    // Not inside a word, so email addresses stay text. A name can hold dots but not end with one.
    [GeneratedRegex(@"(?<![\w@#.&])(@[A-Za-z0-9_](?:[A-Za-z0-9._]*[A-Za-z0-9_])?|#\w+)")]
    private static partial Regex Link();
}
