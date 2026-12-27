using System.Text.Json;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Finds a song for a message or a note. The first press plays it, and the button below takes it.</summary>
public sealed partial class SongPicker : UserControl
{
    private const string SavedList = "bookmarked";

    private readonly Chats _chats = App.Services.GetRequiredService<Chats>();
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly Dictionary<string, PagedList<Song>> _lists = [];
    private readonly bool _isForNote;
    private PagedList<Song>? _shown;
    private Song? _picked;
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
        Unloaded += (_, _) => _typing.Stop();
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
            ShowList(new PagedList<Song>(_ => _chats.FindSongsAsync(words, _isForNote), song => song.GroupId));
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

    private void OnSongClick(object sender, ItemClickEventArgs e)
    {
        var song = (Song)e.ClickedItem;
        if (_picked?.GroupId != song.GroupId)
        {
            _picked = song;
            PlayerTitle.Text = $"{song.Title} • {song.Artist}";
            Sound.Set(song.Sound, 0);
            if (Player.Visibility == Visibility.Collapsed)
            {
                Player.Visibility = Visibility.Visible;
                Motion.Enter(Player, new System.Numerics.Vector3(0, 16, 0));
            }
        }

        Sound.Toggle();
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
