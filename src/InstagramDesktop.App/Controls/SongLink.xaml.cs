using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Names the song of a post, reel or story. Pressing it shows the song and who used it.</summary>
public sealed partial class SongLink : UserControl
{
    private string _id = "";

    public SongLink() => InitializeComponent();

    /// <param name="name">The title and artist. Without them there is nothing to show.</param>
    /// <param name="id">What leads to the page of the song. If that is empty, the name is only text.</param>
    public void Set(string name, string id)
    {
        _id = id;
        Visibility = Show.WhenText(name);
        Link.Text = Plain.Text = $"♫ {name}";
        Open.Visibility = Show.WhenText(id);
        Plain.Visibility = Show.Unless(id.Length > 0);
        AutomationProperties.SetName(Open, $"Song: {name}");
    }

    private void OnClick(object sender, RoutedEventArgs e) => Show.Window.Open(InstagramSite.SongPath(_id));
}
