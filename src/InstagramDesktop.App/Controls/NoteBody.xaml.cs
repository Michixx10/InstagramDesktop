using System.Text.Json;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using VirtualKey = Windows.System.VirtualKey;

namespace InstagramDesktop.App.Controls;

/// <summary>Someone's note with a box to answer it, or the user's own one with a box for a new one.</summary>
public sealed partial class NoteBody : UserControl
{
    // Instagram does not take longer notes.
    private const int MostLetters = 60;

    private readonly InboxFeed _inbox = App.Services.GetRequiredService<InboxFeed>();
    private readonly Chats _chats = App.Services.GetRequiredService<Chats>();
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly Flyout _flyout;
    private readonly ChatNote? _note;
    private readonly bool _isOwn;
    private Song? _song;

    private NoteBody(ChatNote? note, bool isOwn)
    {
        _note = note;
        _isOwn = isOwn;
        InitializeComponent();
        _flyout = new Flyout { Content = this, ShouldConstrainToRootBounds = false };
        Current.Visibility = Show.WhenSet(note);
        DeleteButton.Visibility = Show.When(isOwn && note is not null);
        ProfileButton.Visibility = Show.Unless(isOwn);
        Audience.Visibility = MusicButton.Visibility = Show.When(isOwn);
        WritingTitle.Visibility = Show.When(isOwn);
        WritingTitle.Text = note is null ? "Share a thought" : "Leave a new note";
        SendButton.Content = isOwn ? "Share" : "Send";
        Box.PlaceholderText = isOwn ? "It stays for 24 hours" : $"Reply to {note?.Username}…";
        Box.MaxLength = isOwn ? MostLetters : 1000;
        AutomationProperties.SetName(Box, isOwn ? "Your note" : "Reply");
        _typing.Tick += (_, _) =>
        {
            _typing.Stop();
            _ = FindSongsAsync();
        };
        if (note is not null)
        {
            Avatar.Source = Show.Picture(note.Avatar, 44);
            Username.Text = isOwn ? "Your note" : note.Username;
            Age.Text = FeedText.Age(note.At, DateTimeOffset.Now);
            Show.Text(Words, note.Text);
            Show.Text(Song, note.Song.Length > 0 ? $"♫ {note.Song}" : "");
            NoteSound.Visibility = Show.WhenSet(note.Sound);
            NoteSound.Set(note.Sound, 0);
        }
    }

    /// <param name="note">Null if the user has none yet.</param>
    public static void Open(FrameworkElement anchor, ChatNote? note, bool isOwn) => new NoteBody(note, isOwn)._flyout.ShowAt(anchor);

    private bool CanSend => _song is not null || !string.IsNullOrWhiteSpace(Box.Text);

    private async Task FindSongsAsync()
    {
        var words = SongSearch.Text.Trim();
        IReadOnlyList<Song> found = [];
        try
        {
            found = await _chats.FindSongsAsync(words);
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            // The empty list says it.
        }

        if (words == SongSearch.Text.Trim())
        {
            Songs.ItemsSource = found;
        }
    }

    private void Pick(Song? song)
    {
        _song = song;
        Picked.Visibility = Show.WhenSet(song);
        PickedText.Text = $"♫ {song?.Title} • {song?.Artist}";
        MusicButton.Visibility = Show.When(song is null);
        Music.Visibility = Visibility.Collapsed;
        SendButton.IsEnabled = CanSend;
    }

    private void Send()
    {
        var text = Box.Text.Trim();
        if (!CanSend)
        {
            return;
        }

        _flyout.Hide();
        _ = _isOwn ? _inbox.ShareNoteAsync(text, isForCloseFriends: Audience.SelectedIndex == 1, _song) : _inbox.ReplyToNoteAsync(_note!, text);
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        SendButton.IsEnabled = CanSend;
        Show.Text(Left, _isOwn ? $"{Box.Text.Length}/{MostLetters}" : "");
    }

    private void OnBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            Send();
        }
    }

    private void OnMusicClick(object sender, RoutedEventArgs e)
    {
        Music.Visibility = Visibility.Visible;
        MusicButton.Visibility = Visibility.Collapsed;
        SongSearch.Focus(FocusState.Programmatic);
        _ = FindSongsAsync();
    }

    private void OnSongSearchChanged(object sender, TextChangedEventArgs e)
    {
        _typing.Stop();
        _typing.Start();
    }

    private void OnSongClick(object sender, ItemClickEventArgs e) => Pick((Song)e.ClickedItem);

    private void OnRemoveSongClick(object sender, RoutedEventArgs e) => Pick(null);

    private void OnSendClick(object sender, RoutedEventArgs e) => Send();

    private void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        _flyout.Hide();
        _ = _inbox.DeleteNoteAsync(_note!);
    }

    private void OnProfileClick(object sender, RoutedEventArgs e)
    {
        _flyout.Hide();
        Show.Window.Open($"/{_note!.Username}/");
    }
}
