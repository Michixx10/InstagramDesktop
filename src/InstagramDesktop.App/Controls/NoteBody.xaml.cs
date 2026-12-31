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
    private const string OwnHint = "It stays for 24 hours";

    private readonly InboxFeed _inbox = App.Services.GetRequiredService<InboxFeed>();
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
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
        ProfileButton.Visibility = LikeButton.Visibility = Show.Unless(isOwn);
        Audience.Visibility = MusicButton.Visibility = Show.When(isOwn);
        WritingTitle.Visibility = Show.When(isOwn);
        WritingTitle.Text = note is null ? "Share a thought" : "Leave a new note";
        SendButton.Content = isOwn ? "Share" : "Send";
        Box.PlaceholderText = isOwn ? OwnHint : $"Reply to {note?.Username}…";
        Box.MaxLength = isOwn ? MostLetters : 1000;
        AutomationProperties.SetName(Box, isOwn ? "Your note" : "Reply");
        if (note is not null)
        {
            Show.WhileLoaded(this, () => { _actions.Changed += OnChanged; ShowLike(); }, () => _actions.Changed -= OnChanged);
            Avatar.Source = Show.SmallPicture(note.Avatar, 44);
            Username.Text = isOwn ? "Your note" : note.Username;
            Age.Text = FeedText.Age(note.At, DateTimeOffset.Now);
            Show.Text(Words, note.Text);
            Song.Text = note.Song;
            Artist.Text = note.Artist;
            SongCard.Visibility = Show.WhenText(note.Song);
            Cover.Source = Show.SmallPicture(note.Cover, 104);
            if (note.Cover is { } cover)
            {
                _ = CoverLight.ShineAsync(cover);
            }

            NoteSound.Visibility = Show.WhenSet(note.Sound);
            NoteSound.Set(note.Sound, Core.Models.Song.PartSeconds, note.SoundStart);
        }
    }

    /// <param name="note">Null if the user has none yet.</param>
    public static void Open(FrameworkElement anchor, ChatNote? note, bool isOwn) => new NoteBody(note, isOwn)._flyout.ShowAt(anchor);

    private bool CanSend => _song is not null || !string.IsNullOrWhiteSpace(Box.Text);

    private void Pick(Song? song)
    {
        _song = song;
        Picked.Visibility = Show.WhenSet(song);
        PickedText.Text = $"♫ {song?.Title} • {song?.Artist}";
        PickedPart.Text = song?.Part ?? "";
        Box.PlaceholderText = song is null ? OwnHint : "Say something about it, if you like";
        MusicButton.Visibility = Show.When(song is null);
        SendButton.IsEnabled = CanSend;
        ShowMusic(isOpen: false);
        Box.Focus(FocusState.Programmatic);
    }

    /// <summary>The list of music needs the room of everything below the text.</summary>
    private void ShowMusic(bool isOpen)
    {
        // Leaving the window stops the song that plays.
        Music.Child = isOpen ? CreateMusic() : null;
        Music.Visibility = Show.When(isOpen);
        MusicButton.Content = isOpen ? "Close music" : "Add music";
        Audience.Visibility = SendButton.Visibility = Show.Unless(isOpen);
        DeleteButton.Visibility = Show.When(!isOpen && _note is not null);
    }

    private SongPicker CreateMusic()
    {
        var picker = new SongPicker(isForNote: true, "Add");
        picker.Picked += Pick;
        return picker;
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

    private void OnChanged(string id)
    {
        if (id == _note!.Id)
        {
            ShowLike();
        }
    }

    private void ShowLike()
    {
        var isLiked = _actions.IsLiked(_note!);
        LikeIcon.Visibility = Show.Unless(isLiked);
        LikedIcon.Visibility = Show.When(isLiked);
        AutomationProperties.SetName(LikeButton, isLiked ? "Unlike note" : "Like note");
    }

    private void OnLikeClick(object sender, RoutedEventArgs e)
    {
        _actions.ToggleLike(_note!);
        Motion.ScaleTo((UIElement)LikeButton.Content, 1, from: 0.7f);
    }

    private void OnMusicClick(object sender, RoutedEventArgs e) => ShowMusic(isOpen: Music.Child is null);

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
