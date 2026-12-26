using System.Text.Json;
using System.Text.RegularExpressions;
using InstagramDesktop.Core.Models;
using static InstagramDesktop.Core.Integration.InstagramJson;

namespace InstagramDesktop.Core.Integration;

/// <summary>Reads the user's notifications and follow requests.</summary>
public static partial class ActivityParser
{
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static ActivityBatch Parse(string text)
    {
        var items = new List<ActivityItem>();
        var requests = new List<Person>();
        ForEachDocument(text, document =>
        {
            if (Get(document, "data", "xdt_activity_inbox") is { } inbox)
            {
                JsonElement[] stories = [.. Items(inbox, "new_stories"), .. Items(inbox, "old_stories")];
                var buckets = Get(inbox, "partition", "time_bucket");
                string[] headers = [.. Items(buckets, "headers").Select(header => header.GetString() ?? "")];
                int[] starts = [.. Items(buckets, "indices").Select(index => index.GetInt32())];
                var section = "";
                for (var i = 0; i < stories.Length; i++)
                {
                    var bucket = Array.FindLastIndex(starts, start => start <= i);
                    var header = bucket >= 0 && bucket < headers.Length ? headers[bucket] : section;
                    if (ToItem(stories[i], header == section ? "" : header) is { } item)
                    {
                        items.Add(item);
                        section = header;
                    }
                }
            }

            requests.AddRange(Items(Get(document, "data", "xdt_api__v1__friendships__pending"), "users").Select(user => PeopleParser.ToPerson(user)).OfType<Person>());
        });
        return new ActivityBatch(items, requests);
    }

    private static ActivityItem? ToItem(JsonElement story, string heading)
    {
        var args = Get(story, "args");

        // Marked text looks like {name|color|bold|link}.
        var marked = Text(args, "rich_text") is { Length: > 0 } rich ? rich : Text(args, "text");
        string[] bold = [.. Marked().Matches(marked).Select(match => match.Groups[1].Value).Distinct()];
        var text = Marked().Replace(marked, "$1").Trim();
        if (text.Length == 0)
        {
            return null;
        }

        var follower = Get(args, "inline_follow") is null
            ? null
            : Items(args, "users").Select(user => PeopleParser.ToPerson(user)).FirstOrDefault()
                ?? PeopleParser.ToPerson(Get(args, "inline_follow", "user_info"));
        var media = Get(args, "media");
        var code = Text(media, "shortcode") is { Length: > 0 } shortcode ? shortcode : MediaCode().Match(Text(args, "destination")).Groups[1].Value;
        var storyWay = StoryWay().Match(Text(args, "destination"));
        var profile = Text(args, "profile_name") is { Length: > 0 } name ? name : bold.FirstOrDefault("");
        return new ActivityItem(
            Text(story, "pk"),
            heading,
            text,
            bold,
            DateTimeOffset.FromUnixTimeSeconds((long)(Decimal(args, "timestamp") ?? 0)),
            Address(args, "profile_image"),
            Address(media, "image", "url"),
            storyWay.Success ? InstagramSite.StoryPath(storyWay.Groups[1].Value.Replace("%3A", ":"), storyWay.Groups[2].Value)
                : Code().IsMatch(code) ? $"/p/{code}/" : Username().IsMatch(profile) ? $"/{profile}/" : "",
            follower) { Kind = KindOf(Text(story, "notif_name")) };
    }

    /// <param name="name">Instagram's own name for it, such as <c>comment_like</c> or <c>private_user_follow_request</c>.</param>
    private static ActivityKind KindOf(string name)
    {
        var words = name.Split('_');
        bool Has(string start) => words.Any(word => word.StartsWith(start, StringComparison.Ordinal));
        return Has("suggest") || Has("recommend") ? ActivityKind.Other
            : Has("like") ? ActivityKind.Like
            : Has("follow") ? Has("request") ? ActivityKind.FollowRequest : ActivityKind.Follower
            : Has("comment") || Has("mention") || Has("tag") || Has("usertag") ? ActivityKind.Comment
            : ActivityKind.Other;
    }

    [GeneratedRegex(@"\{([^|{}]*)\|[^{}]*\}")]
    private static partial Regex Marked();

    [GeneratedRegex(@"^story_fullscreen\?(?=.*\breel_id=((?:archiveDay(?:%3A|:))?[0-9]+)(?:&|\z))(?=.*\bfeeditem_id=([0-9]+))")]
    private static partial Regex StoryWay();

    [GeneratedRegex(@"(?:/p/|/reel/|shortcode=)([A-Za-z0-9_-]+)")]
    private static partial Regex MediaCode();
}
