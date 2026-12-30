using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace InstagramDesktop.App.Controls;

/// <summary>A photo or video that was sent in a conversation.</summary>
/// <param name="FileName">What it is called on this PC, without an ending.</param>
public sealed record ChatPicture(string FileName, string Description, PostMedia Media)
{
    public ImageSource? Picture => Show.Picture(Media.Image, 180);

    public Visibility WhenVideo => Show.When(Media.Video is not null);
}

/// <summary>All photos and videos of a conversation, newest first, for the side panel. Those that can only be seen once are not among them.</summary>
public sealed partial class ChatMediaBody : UserControl
{
    private const int Enough = 12;

    private readonly Chats _chats = App.Services.GetRequiredService<Chats>();
    private readonly ChatThread _thread;
    private readonly PagedList<ChatPicture> _pictures;
    private string? _next;
    private bool _isClosed;

    // Instagram has no list of them, so the app goes through the messages, 20 at a time.
    private int _mostPages = 10;

    public ChatMediaBody(ChatThread thread)
    {
        _thread = thread;
        InitializeComponent();
        _pictures = new PagedList<ChatPicture>(_ => ReadAsync(), picture => picture.FileName);
        Tiles.ItemsSource = _pictures.Items;
        State.Source = _pictures;
        Unloaded += (_, _) => _isClosed = true;
    }

    private async Task<Batch<ChatPicture>> ReadAsync()
    {
        State.RetryText = "Try again";
        var found = new List<ChatPicture>();
        var last = DateTimeOffset.Now;
        for (var page = 0; page < _mostPages && found.Count < Enough && !_isClosed; page++)
        {
            ChatBatch batch;
            try
            {
                batch = _next is null ? await _chats.ReadThreadAsync(_thread.Id) : await _chats.ReadOlderMessagesAsync(_thread, _next);
            }
            catch (InstagramException) when (found.Count > 0)
            {
                // What is there already is shown. The next attempt goes on from here.
                break;
            }

            foreach (var message in batch.Messages.OrderByDescending(message => message.SentAt))
            {
                last = message.SentAt;
                found.AddRange(MessageView.Files(message).Select(file => new ChatPicture(
                    file.Name, $"{(file.Media.Video is null ? "Photo" : "Video")} from {(message.IsOwn ? "you" : message.SenderName)}, {last.ToLocalTime():d MMMM yyyy}", file.Media)));
            }

            if (batch.Next is null || batch.Next == _next)
            {
                return new(found, null);
            }

            _next = batch.Next;
        }

        if (found.Count == 0)
        {
            // Someone who only writes would otherwise have years of messages read. Whoever wants that gets there with a few clicks.
            _mostPages *= 2;
            State.RetryText = "Look further back";
            throw new InstagramException($"No {(Tiles.ItemsSourceView.Count > 0 ? "other " : "")}photos or videos since {last.ToLocalTime():d MMMM yyyy}.");
        }

        return new(found, _next);
    }

    private void OnTileClick(object sender, RoutedEventArgs e)
    {
        var pictures = _pictures.Items.ToList();
        Show.Window.OpenPhotos([.. pictures.Select(picture => (picture.FileName, picture.Media))], pictures.IndexOf((ChatPicture)((Button)sender).Tag));
    }

    private void OnTileOpened(object sender, RoutedEventArgs e) => Motion.FadeIn((UIElement)sender);
}
