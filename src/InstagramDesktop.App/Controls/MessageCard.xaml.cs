using System.Numerics;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace InstagramDesktop.App.Controls;

/// <summary>Says for a moment who has written, while the user looks at something else in the app. A press opens the conversation.</summary>
public sealed partial class MessageCard : UserControl
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(6) };
    private string _threadId = "";
    private bool _isShown;

    public MessageCard()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Hide();
    }

    /// <summary>A newer message takes the place of the one that is shown.</summary>
    public void Tell(ChatThread thread, string words)
    {
        _threadId = thread.Id;
        Avatar.Pictures = thread.Avatars;
        Title.Text = thread.Title;
        Words.Text = words.ReplaceLineEndings(" ");
        AutomationProperties.SetName(OpenButton, $"{thread.Title}: {words}. Press to open the chat");
        _isShown = true;
        IsHitTestVisible = true;
        Visibility = Visibility.Visible;
        Motion.Enter(this, from: new Vector3(0, -12, 0));
        _timer.Start();
    }

    private void Hide()
    {
        _isShown = false;
        _timer.Stop();
        IsHitTestVisible = false;
        Motion.FadeOut(
            this,
            () =>
            {
                // The next message may have come in the meantime.
                if (!_isShown)
                {
                    Visibility = Visibility.Collapsed;
                }
            },
            milliseconds: 150);
    }

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        Hide();
        Show.Window.OpenChat(_threadId);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Hide();

    // It stays for as long as the mouse is on it.
    private void OnPointerEntered(object sender, PointerRoutedEventArgs e) => _timer.Stop();

    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (_isShown)
        {
            _timer.Start();
        }
    }
}
