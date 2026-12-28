using System.Text.Json;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace InstagramDesktop.App.Controls;

/// <summary>Finds a song for a message or a note. The first press plays it, and the button below takes it. A note plays the part that the user chooses.</summary>
public sealed partial class SongPicker : UserControl
{
    private const string SavedList = "bookmarked";

    private readonly Chats _chats = App.Services.GetRequiredService<Chats>();
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly DispatcherTimer _moving = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Dictionary<string, PagedList<Song>> _lists = [];
    private readonly bool _isForNote;
    private PagedList<Song>? _shown;
    private Song? _picked;
    private Uri? _whole;
    private string _partState = "";
    private bool _hasSavedChanged;

    /// <param name="verb">What the button below says.</param>
    public SongPicker(bool isForNote, string verb)
    {
        _isForNote = isForNote;
        InitializeComponent();
        PickButton.Content = verb;
        _typing.Tick += (_, _) =>
        {
            _typing.Stop();
            Update();
        };
        _moving.Tick += (_, _) => PlayPart();
        Unloaded += (_, _) =>
        {
            _typing.Stop();
            _moving.Stop();
        };
        foreach (var (key, title) in Chats.SongLists)
        {
            Lists.Items.Add(new SelectorBarItem { Text = title, Tag = key, FontSize = 14 });
        }

        Lists.SelectedItem = Lists.Items[0];
    }

    public event Action<Song>? Picked;

    /// <summary>For bindings.</summary>
    public static string SaveName(bool isSaved) => isSaved ? "Remove from saved music" : "Save this song";

    private void Update()
    {
        var words = Search.Text.Trim();
        Lists.Visibility = Show.When(words.Length == 0);
        if (words.Length > 0)
        {
            ShowList(new PagedList<Song>(next => _chats.FindSongsAsync(words, _isForNote, next), song => song.GroupId));
            return;
        }

        var key = (string)Lists.SelectedItem.Tag;
        if (!_lists.TryGetValue(key, out var list))
        {
            _lists[key] = list = new PagedList<Song>(next => _chats.ReadSongsAsync(key, _isForNote, next), song => song.GroupId);
        }
        else if (key == SavedList && _hasSavedChanged)
        {
            _ = list.RefreshAsync();
        }

        _hasSavedChanged &= key != SavedList;
        ShowList(list);
    }

    private void ShowList(PagedList<Song> list)
    {
        _shown = list;
        Songs.ItemsSource = list.Items;
        State.Source = list;
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        _typing.Stop();
        _typing.Start();
    }

    private void OnListChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) => Update();

    private async void OnSongClick(object sender, ItemClickEventArgs e)
    {
        var song = (Song)e.ClickedItem;
        if (_picked?.GroupId == song.GroupId)
        {
            Sound.Toggle();
            return;
        }

        _picked = song;
        _whole = null;
        PlayerTitle.Text = $"{song.Title} • {song.Artist}";
        Sound.Set(null, 0);

        // Instagram's sample is only the beginning, which is what a message plays. A note can play any part.
        var hasParts = _isForNote && song.Seconds > Song.PartSeconds;
        Part.Visibility = Show.When(hasParts);
        if (hasParts)
        {
            PartStart.Tag = Math.Max(24, PartStart.Width * Song.PartSeconds / song.Seconds);
            PartStart.Maximum = song.Seconds - Song.PartSeconds;
            PartStart.Value = song.Start / 1000d;
            ShowPart("Loading the song…");
        }

        _moving.Stop();
        if (Player.Visibility == Visibility.Collapsed)
        {
            Player.Visibility = Visibility.Visible;
            Motion.Enter(Player, new System.Numerics.Vector3(0, 16, 0));
        }

        if (!hasParts)
        {
            Sound.Set(song.Sound, 0);
            Sound.Toggle();
            return;
        }

        var whole = await FindWholeAsync(song);
        if (_picked.GroupId == song.GroupId && IsLoaded)
        {
            _whole = whole;
            ShowPart(whole is null ? "This song cannot be played here" : "");
            PlayPart();
        }
    }

    private async Task<Uri?> FindWholeAsync(Song song)
    {
        try
        {
            return await _chats.FindWholeSongAsync(song);
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            // The note can still have the song, only without listening to it first.
            return null;
        }
    }

    /// <param name="state">What the user should know about the sound, or empty.</param>
    private void ShowPart(string state)
    {
        _partState = state;
        _picked = _picked! with { Start = (long)Math.Round(PartStart.Value * 1000) };
        PartText.Text = string.Join(" • ", new[] { _picked.Part, state }.Where(text => text.Length > 0));
    }

    private void PlayPart()
    {
        _moving.Stop();
        Sound.Set(_whole, Song.PartSeconds, PartStart.Value);
        Sound.Toggle();
    }

    private void OnPartChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_picked is null)
        {
            return;
        }

        // The sound follows once the part rests.
        ShowPart(_partState);
        _moving.Stop();
        _moving.Start();
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        var song = (Song)((Button)sender).Tag;
        var changed = song with { IsSaved = !song.IsSaved };
        var list = _shown!.Items;
        if (list.IndexOf(song) is >= 0 and var at)
        {
            list[at] = changed;
        }

        _hasSavedChanged = true;
        try
        {
            await _chats.SaveSongAsync(song, changed.IsSaved);
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            if (list.IndexOf(changed) is >= 0 and var now)
            {
                list[now] = song;
            }

            _actions.Report(changed.IsSaved ? "This song could not be saved." : "This song could not be removed.");
        }
    }

    private void OnPickClick(object sender, RoutedEventArgs e) => Picked?.Invoke(_picked!);
}
