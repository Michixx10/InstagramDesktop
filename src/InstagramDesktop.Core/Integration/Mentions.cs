using System.Globalization;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Core.Integration;

/// <summary>A name in a message to a group. Instagram tells its owner about it.</summary>
/// <param name="ContactId">As in <see cref="Person.ContactId"/>. Empty for everyone in the group.</param>
public sealed record Mention(string ContactId, int Offset, int Length);

/// <summary>The names after an @ in messages to groups.</summary>
public static class Mentions
{
    /// <summary>Stands for all people of the group.</summary>
    public const string Everyone = "everyone";

    private const int MostSuggested = 6;

    /// <summary>The start of a name that is being typed, and where its @ stands. Null if there is none.</summary>
    public static (int Start, string Word)? Find(string text, int caret)
    {
        var start = caret > 0 ? text.LastIndexOf('@', caret - 1) : -1;
        if (start < 0 || (start > 0 && !char.IsWhiteSpace(text[start - 1]) && text[start - 1] != '('))
        {
            return null;
        }

        var word = text[(start + 1)..caret];
        return word.All(letter => char.IsLetterOrDigit(letter) || letter is '.' or '_') ? (start, word) : null;
    }

    /// <summary>Whose username, or a part of whose name, starts like this. The last one can be <see cref="Everyone"/>.</summary>
    public static IReadOnlyList<string> Suggest(string word, IEnumerable<Person> people)
    {
        bool Fits(string name) => CultureInfo.InvariantCulture.CompareInfo.IsPrefix(name, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
        return
        [
            .. people.Where(person => person.ContactId.Length > 0 && (Fits(person.Username) || person.FullName.Split(' ').Any(Fits))).Select(person => person.Username).Take(MostSuggested),
            .. Fits(Everyone) ? [Everyone] : Array.Empty<string>(),
        ];
    }

    /// <summary>Whom of the group a message names, and where.</summary>
    public static IReadOnlyList<Mention> In(string text, IReadOnlyList<Person> people)
    {
        List<Mention> found = [];
        var offset = 0;
        foreach (var (part, path) in FeedText.Split(text))
        {
            if (path is not null && part[0] == '@')
            {
                var person = people.FirstOrDefault(person => person.ContactId.Length > 0 && person.Username.Equals(part[1..], StringComparison.OrdinalIgnoreCase));
                if (person is not null || part[1..].Equals(Everyone, StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(new Mention(person?.ContactId ?? "", offset, part.Length));
                }
            }

            offset += part.Length;
        }

        return found;
    }
}
