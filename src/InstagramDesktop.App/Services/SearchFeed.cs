using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>What the user searches for now and did before. It stays while other pages are open. Use this class on the UI thread only.</summary>
public sealed partial class SearchFeed : ObservableObject
{
    private readonly InstagramApi _api;
    private readonly InstagramLists _lists;
    private int _version;

    public SearchFeed(InstagramApi api, InstagramLists lists, WebSession session)
    {
        _api = api;
        _lists = lists;
        Suggested = lists.Suggested();
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WebSession.State) && session.State == SessionState.SignedOut)
            {
                _ = FindAsync("");
                Recent.Clear();
                Suggested = lists.Suggested();
            }
        };
    }

    public ObservableCollection<SearchHit> Recent { get; } = [];

    public PagedList<Person> Suggested { get; private set; }

    /// <summary>What stands in the box.</summary>
    public string Words { get; private set; } = "";

    /// <summary>What <see cref="Words"/> found, or null while the box is empty.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SearchHit>? Found { get; private set; }

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    public partial string Error { get; private set; } = "";

    public async Task FindAsync(string words)
    {
        var version = ++_version;
        Words = words;
        Error = "";
        if (string.IsNullOrWhiteSpace(words))
        {
            IsLoading = false;
            Found = null;
            return;
        }

        IsLoading = true;
        try
        {
            // Instagram only looks for hashtags if the words start like one, so this asks for both.
            words = words.Trim();
            var isPlain = words[0] is not ('#' or '@');
            var people = _lists.SearchAsync(words.TrimStart('@'));
            var hashtags = isPlain && !words.Contains(' ') ? _lists.SearchAsync($"#{words}") : Task.FromResult<IReadOnlyList<SearchHit>>([]);
            SearchHit[] hits = [.. await people, .. (await hashtags).Take(3)];
            if (version == _version)
            {
                Found = isPlain ? [new SearchHit(null, About(words)), .. hits] : hits;
            }
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            if (version == _version)
            {
                Error = "The search did not work. Try again in a moment.";
            }
        }
        finally
        {
            if (version == _version)
            {
                IsLoading = false;
            }
        }
    }

    /// <summary>Leads to posts about some words.</summary>
    public static SearchTerm About(string words) =>
        new(SearchTermKind.Words, "", words, "Posts and reels", $"/explore/search/keyword/?q={Uri.EscapeDataString(words)}");

    public async Task LoadRecentAsync()
    {
        try
        {
            var hits = await _lists.RecentSearchesAsync();
            Recent.Clear();
            foreach (var hit in hits)
            {
                Recent.Add(hit);
            }
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            // The page works without them.
        }
    }

    /// <summary>Puts what the user opened at the top of the recent searches.</summary>
    public Task RememberAsync(SearchHit hit)
    {
        Forget(hit);
        Recent.Insert(0, hit);
        var id = hit.Person?.Id ?? hit.Term!.Id;
        return TryAsync("usePolarisRegisterInRecentSearchesMutation", new
        {
            entity_id = id.Length > 0 ? long.Parse(id) : (long?)null,
            entity_name = hit.Term?.Kind == SearchTermKind.Words ? hit.Term.Text : null,
            entity_type = Type(hit),
        });
    }

    public Task RemoveAsync(SearchHit hit)
    {
        Forget(hit);
        string[] Ids(string type) => Type(hit) == type ? [hit.Person?.Id ?? hit.Term!.Id] : [];
        return TryAsync("PolarisSearchNullStateSectionDismissItemMutation", new
        {
            input = new
            {
                hashtag = Ids("hashtag"),
                keyword_names = Type(hit) == "keyword" ? JsonSerializer.Serialize(new[] { hit.Term!.Text }) : null,
                place = Ids("place"),
                section = "recent",
                user = Ids("user"),
            },
        });
    }

    public Task ClearAsync()
    {
        Recent.Clear();
        return TryAsync("PolarisClearSearchHistoryButtonMutation", new { });
    }

    private void Forget(SearchHit hit)
    {
        if (Recent.FirstOrDefault(other => other.Key == hit.Key) is { } old)
        {
            Recent.Remove(old);
        }
    }

    private static string Type(SearchHit hit) => hit.Term?.Kind switch
    {
        SearchTermKind.Hashtag => "hashtag",
        SearchTermKind.Place => "place",
        SearchTermKind.Words => "keyword",
        _ => "user",
    };

    private async Task TryAsync(string name, object variables)
    {
        try
        {
            await _api.SendAsync(name, variables);
        }
        catch (InstagramException)
        {
            // Not worth a message: the next visit shows what Instagram remembers.
        }
    }
}
