using System.Numerics;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using VirtualKey = Windows.System.VirtualKey;

namespace InstagramDesktop.App.Controls;

/// <summary>
/// Shows a photo or video over the whole window, to look at it closely, to save it or to go on to the ones next to it.
/// Escape or a click beside it closes it. It stays open while the user works in another app, which a flyout does not.
/// </summary>
public sealed partial class PhotoPanel : UserControl
{
    // What stays free around it, for the buttons.
    private static readonly Thickness Around = new(72, 48, 72, 32);

    private IReadOnlyList<(string Name, PostMedia Media)> _files = [];
    private int _index;
    private Control? _opener;

    public PhotoPanel() => InitializeComponent();

    public bool IsOpen { get; private set; }

    public event Action? OpenChanged;

    /// <summary>False while the window is hidden, so no video plays unseen.</summary>
    public bool IsOnScreen
    {
        get;
        set
        {
            field = value;
            (Stage.Child as MediaView)?.IsActive = value && IsOpen;
        }
    }

    /// <param name="files">Each with what the file is called if the user saves it, without an ending.</param>
    public void Open(IReadOnlyList<(string Name, PostMedia Media)> files, int index)
    {
        _opener = IsOpen ? _opener : FocusManager.GetFocusedElement(XamlRoot) as Control;
        _files = files;
        _index = index;
        IsOpen = true;
        Visibility = Visibility.Visible;
        IsHitTestVisible = true;
        Motion.FadeIn(this);
        ShowFile(from: new Vector3(0, 24, 0));
        OpenChanged?.Invoke();
    }

    /// <summary>Returns false if it was closed already.</summary>
    public bool Close()
    {
        if (!IsOpen)
        {
            return false;
        }

        IsOpen = false;
        IsHitTestVisible = false;
        (Stage.Child as MediaView)?.IsActive = false;
        Motion.FadeOut(
            this,
            () =>
            {
                // Another one may have opened in the meantime.
                if (!IsOpen)
                {
                    Visibility = Visibility.Collapsed;
                    Stage.Child = null;
                }
            },
            milliseconds: 150);
        OpenChanged?.Invoke();
        _opener?.Focus(FocusState.Programmatic);
        return true;
    }

    private void ShowFile(Vector3 from)
    {
        var media = _files[_index].Media;
        (Stage.Child as MediaView)?.IsActive = false;
        PreviousButton.Visibility = Show.When(_index > 0);
        NextButton.Visibility = Show.When(_index < _files.Count - 1);

        // What is still being sent comes from this PC.
        SaveButton.Visibility = Show.When(media.Largest.Scheme == Uri.UriSchemeHttps);
        Control view;
        if (media.Video is null)
        {
            view = new ZoomView(media, Around);
            Stage.Child = view;
        }
        else
        {
            var video = new MediaView { IsWhole = true };
            view = video;
            Stage.Child = view;
            Fit();
            video.Show([media]);
            video.IsActive = IsOnScreen;
        }

        Motion.Enter(view, from);
        if (!view.Focus(FocusState.Programmatic))
        {
            CloseButton.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>A video is only as large as its picture, so a click beside it is one beside it.</summary>
    private void Fit()
    {
        if (Stage.Child is MediaView video)
        {
            var (width, height) = (Math.Max(ActualWidth - Around.Left - Around.Right, 0), Math.Max(ActualHeight - Around.Top - Around.Bottom, 0));
            var ratio = _files[_index].Media.Ratio;
            video.Width = ratio > 0 ? Math.Min(width, height / ratio) : width;
            video.Height = ratio > 0 ? video.Width * ratio : height;
        }
    }

    private bool Move(int step)
    {
        if (_index + step < 0 || _index + step >= _files.Count)
        {
            return false;
        }

        _index += step;
        ShowFile(from: new Vector3(24 * step, 0, 0));
        return true;
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        // A photo that is zoomed in moves with these keys first.
        if (e.Key is VirtualKey.Left or VirtualKey.Right)
        {
            Move(e.Key == VirtualKey.Right ? 1 : -1);
            e.Handled = true;
        }
    }

    private void OnTapped(object sender, TappedRoutedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, Beside) || (Stage.Child as ZoomView)?.IsBeside(e.OriginalSource) == true)
        {
            Close();
        }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Fit();

    private void OnPreviousClick(object sender, RoutedEventArgs e) => Move(-1);

    private void OnNextClick(object sender, RoutedEventArgs e) => Move(1);

    private void OnSaveClick(object sender, RoutedEventArgs e) => _ = App.Services.GetRequiredService<MediaSaver>().SaveAsync([_files[_index]]);

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
