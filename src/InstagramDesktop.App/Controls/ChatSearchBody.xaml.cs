using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Searches the messages of one conversation, for the side panel.</summary>
public sealed partial class ChatSearchBody : UserControl
{
    private readonly Chats _chats = App.Services.GetRequiredService<Chats>();
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly InboxFeed _inbox = App.Services.GetRequiredService<InboxFeed>();
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly ChatThread _thread;
    private string? _words;

    /// <param name="words">What to search for right away.</param>
    public ChatSearchBody(ChatThread thread, string words = "")
    {
        InitializeComponent();
        _thread = thread;
        Box.Text = words;
        Box.SelectionStart = words.Length;
        _typing.Tick += (_, _) =>
        {
            _typing.Stop();
            Find();
        };
        Loaded += (_, _) =>
        {
            Box.Focus(FocusState.Programmatic);
            Find();
        };
    }

    private void Find()
    {
        var words = Box.Text.Trim();
        if (words == _words)
        {
            return;
        }

        _words = words;
        var found = words.Length == 0 ? null : _chats.FindMessages(_thread, words, _actions.OwnPicture);
        List.ItemsSource = found?.Items;
        State.Source = found;
        State.Visibility = Show.WhenSet(found);
    }

    private void OnPicked(MessageHit hit)
    {
        // Another conversation may be open by now.
        _inbox.Select(_thread);
        if (!Show.Window.HasRoomForSide)
        {
            Show.Window.CloseSide();
        }

        _ = _inbox.Selected?.GoToAsync(hit.MessageId);
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        _typing.Stop();
        _typing.Start();
    }
}
