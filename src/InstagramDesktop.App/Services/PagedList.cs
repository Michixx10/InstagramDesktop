using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>What pages need to show that a list is loading, empty or broken.</summary>
public interface IPagedList : INotifyPropertyChanged
{
    int Count { get; }

    bool IsLoading { get; }

    bool IsRefreshing { get; }

    bool HasMore { get; }

    string Error { get; }

    Task LoadMoreAsync();

    Task RefreshAsync();
}

/// <summary>A list from instagram.com that grows page by page. Use this class on the UI thread only.</summary>
/// <param name="load">Loads the page that starts at the given place, or the first one for null.</param>
/// <param name="key">What tells two items apart.</param>
public sealed partial class PagedList<T>(Func<string?, Task<Batch<T>>> load, Func<T, string> key) : ObservableObject, IPagedList
{
    private const int MostKnownPages = 3;

    private readonly HashSet<string> _known = [];
    private string? _next;
    private int _version;
    private Batch<T>? _newer;
    private int _knownPages;

    public ObservableCollection<T> Items { get; } = [];

    public int Count => Items.Count;

    /// <summary>What a newer first page brought. The list only changes when the user asks for it with <see cref="ShowNew"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNew))]
    public partial IReadOnlyList<T> New { get; private set; } = [];

    public bool HasNew => New.Count > 0;

    /// <summary>When the first page was read, or null if it was not yet.</summary>
    public DateTimeOffset? ReadAt { get; private set; }

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    public partial bool IsRefreshing { get; private set; }

    [ObservableProperty]
    public partial bool HasMore { get; private set; } = true;

    /// <summary>Why the last attempt brought nothing, otherwise empty.</summary>
    [ObservableProperty]
    public partial string Error { get; private set; } = "";

    public Task EnsureLoadedAsync() => ReadAt is null ? LoadAsync() : Task.CompletedTask;

    public Task LoadMoreAsync() => HasMore ? LoadAsync() : Task.CompletedTask;

    /// <summary>Shows items from an earlier visit until Instagram's own arrive. Those then stand below them.</summary>
    public void Preload(IReadOnlyList<T> items)
    {
        if (ReadAt is null && Items.Count == 0)
        {
            Add(items);
        }
    }

    /// <summary>Asks for a newer first page, without a change to what the user looks at.</summary>
    public async Task LookForNewAsync()
    {
        if (ReadAt is null || IsLoading)
        {
            return;
        }

        var version = _version;
        ReadAt = DateTimeOffset.Now;
        try
        {
            var page = await load(null);
            if (version == _version && page.Items.Where(item => !_known.Contains(key(item))).ToArray() is { Length: > 0 } unknown)
            {
                _newer = page;
                New = unknown;
            }
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            // The list that is there still works.
            Trace.TraceWarning($"A list could not be checked for news: {ex.GetType().Name}");
        }
    }

    /// <summary>The latest items that were read, whether they are shown yet or not.</summary>
    public IReadOnlyList<T> Newest => _newer?.Items ?? Items;

    public void ShowNew()
    {
        if (_newer is { } page)
        {
            _version++;
            IsLoading = false;
            Restart();
            Add(page.Items);
            _next = page.Next;
            HasMore = _next is not null;
        }
    }

    /// <summary>Loads the first page again and replaces the list once it is there.</summary>
    public async Task RefreshAsync()
    {
        _version++;
        IsLoading = false;
        IsRefreshing = Items.Count > 0;
        await LoadAsync(isRefresh: true);
    }

    /// <summary>Forgets everything, so the list starts again.</summary>
    public void Clear()
    {
        _version++;
        Restart();
        _next = null;
        ReadAt = null;
        IsLoading = IsRefreshing = false;
        HasMore = true;
        Error = "";
    }

    private void Restart()
    {
        Items.Clear();
        _known.Clear();
        _newer = null;
        _knownPages = 0;
        New = [];
    }

    private void Add(IEnumerable<T> items)
    {
        foreach (var item in items.Where(item => _known.Add(key(item))))
        {
            Items.Add(item);
        }
    }

    private async Task LoadAsync(bool isRefresh = false)
    {
        if (IsLoading)
        {
            return;
        }

        var version = _version;
        IsLoading = true;
        Error = "";
        try
        {
            var start = isRefresh ? null : _next;
            var page = await load(start);
            if (version != _version)
            {
                return;
            }

            if (isRefresh)
            {
                Restart();
            }

            var before = Items.Count;
            var isFirst = ReadAt is null || isRefresh;
            Add(page.Items);
            if (isFirst)
            {
                ReadAt = DateTimeOffset.Now;
                if (before > 0 && Items.Count > before)
                {
                    _newer = page;
                    New = [.. Items.Skip(before)];
                }
            }

            _next = page.Next;

            // A page can hold only what the last visit left. After several of these, the same ones would come again and again.
            _knownPages = Items.Count > before || page.Items.Count == 0 ? 0 : _knownPages + 1;
            HasMore = page.Next is not null && page.Next != start && _knownPages < MostKnownPages;
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            if (version == _version)
            {
                Trace.TraceWarning($"A list could not be loaded: {ex.GetType().Name}");
                Error = ex is InstagramException ? ex.Message : "Instagram sent something the app could not read.";
            }
        }
        finally
        {
            if (version == _version)
            {
                IsRefreshing = false;
                IsLoading = false;
            }
        }
    }
}
