using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Someone's note above their picture. Without a note, it offers to write one.</summary>
public sealed partial class NoteBubble : UserControl
{
    public static readonly DependencyProperty NoteProperty = DependencyProperty.Register(
        nameof(Note), typeof(ChatNote), typeof(NoteBubble), new PropertyMetadata(null, (view, _) => ((NoteBubble)view).Update()));

    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();

    public NoteBubble()
    {
        InitializeComponent();
        Update();
    }

    public ChatNote? Note
    {
        get => (ChatNote?)GetValue(NoteProperty);
        set => SetValue(NoteProperty, value);
    }

    private bool IsOwn => Note is null || Note.Username == _actions.OwnUsername;

    private void Update()
    {
        Avatar.Source = Show.SmallPicture(Note?.Avatar, 64);
        Plus.Visibility = Show.When(Note is null);
        Words.Text = Note switch
        {
            null => "Add a note",
            { Text.Length: > 0 } note => note.Song.Length > 0 ? $"♫ {note.Text}" : note.Text,
            var note => $"♫ {note.Song} • {note.Artist}",
        };
        Username.Text = IsOwn ? "Your note" : Note!.Username;
        AutomationProperties.SetName(Open, Note is null ? "Add a note" : $"{Username.Text}: {Words.Text}");
    }

    private void OnClick(object sender, RoutedEventArgs e) => NoteBody.Open(Open, Note, IsOwn);
}
