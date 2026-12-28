using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>The user's notifications and follow requests. Use this class on the UI thread only.</summary>
public sealed class ActivityFeed
{
    private readonly InstagramApi _api;
    private readonly WebSession _session;
    private readonly PostActions _actions;
    private readonly FeatureLog _features;
    private int _count;

    public ActivityFeed(InstagramApi api, WebSession session, PostActions actions, FeatureLog features)
    {
        _api = api;
        _session = session;
        _actions = actions;
        _features = features;
        Items = new PagedList<ActivityItem>(
            async _ =>
            {
                var batch = await ReadAsync();
                Requests.Clear();
                foreach (var person in batch.Requests)
                {
                    Requests.Add(person);
                }

                return new Batch<ActivityItem>(batch.Items, null);
            },
            item => item.Id);
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WebSession.State) && session.State == SessionState.SignedOut)
            {
                _count = 0;
                Items.Clear();
                Requests.Clear();
            }
        };
    }

    public PagedList<ActivityItem> Items { get; }

    /// <summary>People who asked to follow the user's private account.</summary>
    public ObservableCollection<Person> Requests { get; } = [];

    /// <summary>Loads what is new and takes the badge away, like on the website.</summary>
    public async Task OpenAsync()
    {
        await Items.RefreshAsync();
        if (Items.Error.Length > 0 || !_session.HasNewNotifications)
        {
            return;
        }

        try
        {
            await _api.PostAsync("/api/v1/news/inbox_seen/");
            await _session.ClearNotificationBadgeAsync();
        }
        catch (InstagramException)
        {
            // The badge stays until the next visit.
        }
    }

    /// <summary>For a timer: reads the notifications if there are new ones. They do not count as seen by this. Does nothing for a while after Instagram has refused something.</summary>
    public async Task<IReadOnlyList<ActivityItem>> LookForNewAsync()
    {
        if (_session.State != SessionState.SignedIn || _api.IsSlowedDown)
        {
            return [];
        }

        try
        {
            var count = await _api.CountNotificationsAsync();
            var items = count > 0 && count != _count ? (await ReadAsync()).Items : [];
            _count = count;
            return items;
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            Trace.TraceWarning($"New notifications could not be looked for: {ex.GetType().Name}");
            return [];
        }
    }

    private async Task<ActivityBatch> ReadAsync()
    {
        var text = await _api.QueryAsync("PolarisActivityFeedStoriesViewQuery", new { inbox_request_data = new { }, pending_request_data = new { } });
        var batch = await Task.Run(() => ActivityParser.Parse(text));
        _features.Worked("notifications");
        return batch;
    }

    public async Task AnswerAsync(Person person, bool isWelcome)
    {
        Requests.Remove(person);
        try
        {
            await _api.SendAsync(isWelcome ? "PolarisFollowRequestButtonsApproveMutation" : "PolarisFollowRequestButtonsIgnoreMutation", new { target_user_id = person.Id }, partOf: "/notifications/");
        }
        catch (InstagramException)
        {
            Requests.Insert(0, person);
            _actions.Report("Instagram did not accept this. Try again in a moment.");
        }
    }
}
