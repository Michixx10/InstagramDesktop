using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>One profile: who it is, the highlights, and a list for each tab. Use this class on the UI thread only.</summary>
public sealed partial class ProfileFeed(InstagramApi api, InstagramLists lists, FeatureLog features, string username) : ObservableObject
{
    private readonly Dictionary<ProfileTab, PagedList<FeedPost>> _tabs = [];

    public string Username => username;

    public string Path { get; } = $"/{username}/";

    /// <summary>Null until it has loaded.</summary>
    [ObservableProperty]
    public partial UserProfile? Profile { get; private set; }

    public ObservableCollection<Highlight> Highlights { get; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    /// <summary>Why the last attempt brought nothing, otherwise empty.</summary>
    [ObservableProperty]
    public partial string Error { get; private set; } = "";

    /// <summary>What the user was looking at, so Back returns to the same place.</summary>
    public ProfileTab Tab { get; set; }

    public double Offset { get; set; }

    public PagedList<FeedPost> Posts(ProfileTab tab)
    {
        if (!_tabs.TryGetValue(tab, out var posts))
        {
            _tabs[tab] = posts = tab switch
            {
                ProfileTab.Reels => lists.ReelsOf(Profile!.Id),
                ProfileTab.Reposts => lists.RepostsOf(Profile!.Id),
                ProfileTab.Tagged => lists.TaggedWith(Profile!.Id),
                ProfileTab.Saved => lists.Saved(),
                _ => lists.PostsOf(username),
            };
        }

        return posts;
    }

    public Task EnsureLoadedAsync() => Profile is null ? RefreshAsync() : Task.CompletedTask;

    public async Task RefreshAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        Error = "";
        try
        {
            var id = Profile?.Id ?? await lists.FindIdAsync(username);
            if (id.Length == 0)
            {
                Error = "This profile can't be shown. It may not exist, or it may not be visible to you.";
                return;
            }

            // Both at once, because neither needs the other.
            var profile = ReadAsync(api.QueryAsync("PolarisProfilePageContentQuery", new { id, enable_integrity_filters = true }));
            var highlights = ReadAsync(api.QueryAsync("PolarisProfileStoryHighlightsTrayContentQuery", new { user_id = id }));
            Profile = (await profile).Profile ?? throw new InstagramException("The profile could not be read.");
            features.Worked("profiles");
            Highlights.Clear();
            foreach (var highlight in (await highlights).Highlights ?? [])
            {
                Highlights.Add(highlight);
            }
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            Trace.TraceWarning($"A profile could not be loaded: {ex.GetType().Name}");

            // Highlights alone are not worth an error.
            Error = Profile is null ? "This profile could not be loaded." : "";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private static async Task<ProfileBatch> ReadAsync(Task<string> answer)
    {
        var text = await answer;
        return await Task.Run(() => ProfileParser.Parse(text));
    }
}

public enum ProfileTab
{
    Posts,
    Reels,
    Reposts,
    Tagged,
    Saved,
}
