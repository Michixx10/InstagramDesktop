using System.ComponentModel;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Stands above the reels of a song: what it is, a sample to listen to, and a button to save it.</summary>
public sealed partial class SongHeader : UserControl
{
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private Song? _song;

    public SongHeader()
    {
        InitializeComponent();
        Show.WhileLoaded(
            this,
            () =>
            {
                _actions.Changed += OnChanged;
                Feed?.PropertyChanged += OnFeedChanged;
            },
            () =>
            {
                _actions.Changed -= OnChanged;
                Feed?.PropertyChanged -= OnFeedChanged;
            });
    }

    /// <summary>Set this before it is on a page. For null, it takes no room.</summary>
    public SongFeed? Feed
    {
        get;
        set
        {
            field = value;
            Update();
        }
    }

    private void Update()
    {
        _song = Feed?.Page?.Song;
        Card.Visibility = Show.WhenSet(_song);
        Show.Text(Limit, Feed?.Page?.IsRestricted == true ? "Instagram limits what it shows about this song." : "");
        if (_song is not { } song)
        {
            return;
        }

        Cover.Source = Show.SmallPicture(song.Cover, 104);
        if (song.Cover is { } cover)
        {
            _ = CoverLight.ShineAsync(cover);
        }

        Title.Text = song.Title;
        var hasProfile = song.Username.Length > 0;
        ArtistButton.Visibility = Show.When(hasProfile);
        ArtistLink.Text = song.Artist.Length > 0 ? song.Artist : song.Username;
        AutomationProperties.SetName(ArtistButton, $"Profile of {ArtistLink.Text}");
        Show.Text(Artist, hasProfile ? "" : song.Artist);
        Show.Text(Reels, song.Reels);
        Sound.Visibility = Show.WhenSet(song.Sound);
        Sound.Set(song.Sound, 0);
        ShowSaved();
    }

    private void ShowSaved()
    {
        var isSaved = _actions.IsSaved(_song!);
        SavedIcon.Visibility = Show.When(isSaved);
        SaveText.Text = isSaved ? "Saved" : "Save";
        AutomationProperties.SetName(SaveButton, SongPicker.SaveName(isSaved));
        ToolTipService.SetToolTip(SaveButton, SongPicker.SaveName(isSaved));
    }

    private void OnFeedChanged(object? sender, PropertyChangedEventArgs e) => Update();

    private void OnChanged(string id)
    {
        if (id == _song?.GroupId)
        {
            ShowSaved();
        }
    }

    private void OnArtistClick(object sender, RoutedEventArgs e) => Show.Window.Open($"/{_song!.Username}/");

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        _actions.ToggleSave(_song!);
        Motion.ScaleTo(SaveIcon, 1, from: 0.7f);
    }
}
