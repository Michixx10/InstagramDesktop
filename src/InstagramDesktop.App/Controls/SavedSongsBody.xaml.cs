using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>The songs and sounds that the user has saved, for the side panel.</summary>
public sealed partial class SavedSongsBody : UserControl
{
    public SavedSongsBody()
    {
        InitializeComponent();
        var songs = App.Services.GetRequiredService<InstagramLists>().SavedSongs();
        List.ItemsSource = songs.Items;
        State.Source = songs;
    }

    /// <summary>For bindings.</summary>
    public static string RowName(string title, string details) => $"{title}, {details}";

    private void OnSongClick(object sender, RoutedEventArgs e) => Show.Window.Open(InstagramSite.SongPath(((Song)((Button)sender).Tag).GroupId));
}
