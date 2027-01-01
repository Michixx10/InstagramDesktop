using InstagramDesktop.App.Views;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.Media.Playback;

namespace InstagramDesktop.App.Controls;

/// <summary>The sound button of a video, with a slider that comes out of it. How loud it is, is one choice for all videos.</summary>
public sealed partial class SoundControl : UserControl
{
    private const double Quietest = 0.05;
    private static readonly TimeSpan CloseAfter = TimeSpan.FromMilliseconds(250);

    // A finger has to leave the button to reach for the slider.
    private static readonly TimeSpan CloseAfterTouch = TimeSpan.FromSeconds(3);

    private static readonly SettingsStore s_settings = App.Services.GetRequiredService<SettingsStore>();

    // On its way to silence the slider passes all the quiet places, so only one where it rests is kept.
    private static readonly DispatcherTimer s_rest = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private static double s_volume = Kept;

    // The app always starts silent.
    private static bool s_isOff = true;

    private readonly DispatcherTimer _closing = new();
    private bool _isPointerOver;

    static SoundControl() => s_rest.Tick += (_, _) =>
    {
        s_rest.Stop();
        s_settings.Current = s_settings.Current with { Volume = s_volume };
    };

    public SoundControl()
    {
        InitializeComponent();
        _closing.Tick += (_, _) => CloseIfUnused();
        Show.WhileLoaded(
            this,
            () =>
            {
                Changed += Update;
                Update();
            },
            () => Changed -= Update);
    }

    private static event Action? Changed;

    /// <summary>The slider came out, and covers what is to the left of the button, or went back in.</summary>
    public event Action<bool>? OpenChanged;

    /// <summary>What plays the sound. Take it away before it is disposed.</summary>
    public MediaPlayer? Player
    {
        get;
        set
        {
            field = value;
            Update();
        }
    }

    public Style ButtonStyle { get; set; } = (Style)Application.Current.Resources["OverlayButtonStyle"];

    private static double Kept => Math.Clamp(s_settings.Current.Volume, Quietest, 1);

    private static double Shown => s_isOff ? 0 : Math.Round(s_volume * 100);

    private bool IsDragging => Level.PointerCaptures is { Count: > 0 } || Show.Child<Thumb>(Level) is { IsDragging: true };

    /// <summary>Turns the sound of all videos on or off.</summary>
    public static void Toggle()
    {
        s_isOff = !s_isOff;
        Changed?.Invoke();
    }

    private void Update()
    {
        if (Player is { } player)
        {
            player.IsMuted = s_isOff;

            // To the ear, half of an even scale is still almost as loud as all of it.
            player.Volume = s_volume * s_volume;
        }

        Level.Value = Shown;
        Icon.Glyph = Shown switch { 0 => "\uE74F", < 34 => "\uE993", < 67 => "\uE994", _ => "\uE995" };
        AutomationProperties.SetName(OnOff, s_isOff ? "Turn sound on" : "Turn sound off");
    }

    private void OnLevelChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (e.NewValue == Shown)
        {
            return;
        }

        s_isOff = e.NewValue == 0;
        s_rest.Stop();
        if (s_isOff)
        {
            s_volume = Kept;
        }
        else
        {
            s_volume = e.NewValue / 100;
            s_rest.Start();
        }

        Changed?.Invoke();
    }

    private void Open()
    {
        _closing.Stop();
        Pill.IsHitTestVisible = true;
        Motion.FadeTo(Pill, 1);
        OpenChanged?.Invoke(true);
    }

    private void CloseSoon(TimeSpan pause)
    {
        _closing.Interval = pause;
        _closing.Start();
    }

    private void CloseIfUnused()
    {
        if (IsDragging)
        {
            return;
        }

        _closing.Stop();
        if (!_isPointerOver && OnOff.FocusState != FocusState.Keyboard && Level.FocusState != FocusState.Keyboard)
        {
            Pill.IsHitTestVisible = false;
            Motion.FadeTo(Pill, 0);
            OpenChanged?.Invoke(false);
        }
    }

    private void OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _isPointerOver = true;
        Open();
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        _isPointerOver = false;
        CloseSoon(e.Pointer.PointerDeviceType == PointerDeviceType.Touch ? CloseAfterTouch : CloseAfter);
    }

    private void OnGotFocus(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is Control { FocusState: FocusState.Keyboard })
        {
            Open();
        }
    }

    private void OnLostFocus(object sender, RoutedEventArgs e) => CloseSoon(CloseAfter);

    // What is behind this would pause the video, move the window or go to the next story.
    private void OnPointerPressed(object sender, PointerRoutedEventArgs e) => e.Handled = true;

    private void OnTapped(object sender, TappedRoutedEventArgs e) => e.Handled = true;

    private void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e) => e.Handled = true;
}
