using System.Text.Json;
using System.Text.RegularExpressions;
using InstagramDesktop.Core.Models;
using static InstagramDesktop.Core.Integration.InstagramJson;

namespace InstagramDesktop.Core.Integration;

/// <summary>What brings the next part of a screen: the name of a program on Instagram's side, and what it wants to know.</summary>
public sealed record ScreenCall(string Name, IReadOnlyDictionary<string, object?> With);

/// <summary>
/// Reads the screens that Instagram's server builds itself, such as the user's activity. They come as small programs like
/// <c>(a, (b, "username", "user_id"), (b, "some.one", "200"))</c>. The short words in them change all the time, so this only
/// looks for their shape: a list of names beside a list with as many values.
/// </summary>
public static partial class ScreenParser
{
    /// <summary>The posts that the user liked. Only their picture and address are known, not who made them.</summary>
    /// <param name="text">A JSON list with the programs of the screen.</param>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static Batch<FeedPost> ParseLikes(string text)
    {
        var (rows, next) = Read(text);
        return Page(rows.Select(ToLiked).OfType<FeedPost>(), next);
    }

    /// <summary>The comments that the user wrote.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static Batch<WrittenComment> ParseComments(string text)
    {
        var (rows, next) = Read(text);

        // The picture stands with the post, and the comments under it only name the post.
        var pictures = rows.Where(row => Word(row, "post_image_url").Length > 0).DistinctBy(row => Word(row, "post_media_code")).ToDictionary(row => Word(row, "post_media_code"), row => Address(Word(row, "post_image_url")));
        return Page(
            rows.Where(row => row.GetValueOrDefault("user_created_this_comment") is true && Word(row, "comment_text").Length > 0 && Code().IsMatch(Word(row, "post_media_code")))
                .Select(row => new WrittenComment(
                    Word(row, "comment_id"),
                    Word(row, "comment_text"),
                    Word(row, "comment_time"),
                    Word(row, "post_author_username"),
                    pictures.GetValueOrDefault(Word(row, "post_media_code")),
                    Word(row, "post_media_code"))),
            next);
    }

    /// <summary>A list of accounts from the settings, such as those the user has blocked.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static Batch<Person> ParsePeople(string text)
    {
        var (rows, next) = Read(text);
        return Page(
            rows.Where(row => Word(row, "user_id") is { Length: > 0 } id && id.All(char.IsAsciiDigit) && Username().IsMatch(Word(row, "username")))
                .Select(row => new Person(
                    Word(row, "user_id"), Word(row, "username"), Word(row, "secondary_text"), Address(Word(row, "profile_pic_url")), row.GetValueOrDefault("is_verified") is true)),
            next);
    }

    // The same row can stand in a screen several times, once for each program that uses it. PagedList leaves out those.
    private static Batch<T> Page<T>(IEnumerable<T> items, ScreenCall? next)
    {
        T[] all = [.. items];

        // The last page still offers another one.
        return new Batch<T>(all, all.Length > 0 && next is not null ? JsonSerializer.Serialize(next) : null);
    }

    private static FeedPost? ToLiked(Dictionary<string, object?> row)
    {
        var (id, code) = (Word(row, "media_id").Split('_')[0], Word(row, "media_code"));
        return id.Length > 0 && id.All(char.IsAsciiDigit) && Code().IsMatch(code) && Address(Word(row, "media_image_url")) is { } picture
            ? new FeedPost(id, code, "", null, false, "", "", default, null, 0, [new PostMedia(picture, null, 1, Word(row, "accessibility_label"))], IsLiked: true)
            {
                IsReel = Word(row, "media_product_type") == "clips",
            }
            : null;
    }

    private static string Word(Dictionary<string, object?> row, string name) => row.GetValueOrDefault(name) as string ?? "";

    private static (List<Dictionary<string, object?>> Rows, ScreenCall? Next) Read(string text)
    {
        var rows = new List<Dictionary<string, object?>>();
        ScreenCall? next = null;
        foreach (var program in JsonSerializer.Deserialize<string[]>(text) ?? [])
        {
            Read(program, rows, call => next = call);
        }

        return (rows, next);
    }

    private static void Read(string program, List<Dictionary<string, object?>> rows, Action<ScreenCall> onNext)
    {
        // A stack of its own, because nobody knows how deep these are.
        var open = new Stack<List<object?>>([[]]);
        foreach (Match part in Part().Matches(program))
        {
            switch (part.Value[0])
            {
                case '(':
                    open.Push([]);
                    break;
                case ')' when open.Count > 1:
                    var list = open.Pop();
                    open.Peek().Add(Close(list, rows, onNext));
                    break;
                case ')':
                    break;
                case '"':
                    open.Peek().Add(JsonSerializer.Deserialize<string>(part.Value.ReplaceLineEndings("\\n").Replace("\t", "\\t", StringComparison.Ordinal)));
                    break;
                default:
                    open.Peek().Add(part.Value == "null" ? null : new Bare(part.Value));
                    break;
            }
        }
    }

    private static object? Close(List<object?> list, List<Dictionary<string, object?>> rows, Action<ScreenCall> onNext)
    {
        switch (list)
        {
            case [Bare, Bare { Text: "true" or "false" } value]:
                return value.Text == "true";
            case [Bare, Bare value] when long.TryParse(value.Text, out var number):
                return number;
            case [Bare, List<object?> { Count: > 1 } names, List<object?> values] when names.Count == values.Count && names[0] is Bare && names.Skip(1).All(name => name is string):
                var row = new Dictionary<string, object?>();
                foreach (var (name, value) in names.Zip(values).Skip(1))
                {
                    row[(string)name!] = value;
                }

                rows.Add(row);
                return row;
            case [Bare, string name, Dictionary<string, object?> with, ..] when name.StartsWith("com.instagram.", StringComparison.Ordinal) && Word(with, "cursor").Length > 0:
                onNext(new ScreenCall(name, with));
                return null;
            default:
                return list;
        }
    }

    [GeneratedRegex("""[()]|"(?:[^"\\]|\\.)*"|[^\s,()"]+""", RegexOptions.Singleline)]
    private static partial Regex Part();

    /// <summary>A word without quotation marks: the name of a function, a number, or true and false.</summary>
    private sealed record Bare(string Text);
}
