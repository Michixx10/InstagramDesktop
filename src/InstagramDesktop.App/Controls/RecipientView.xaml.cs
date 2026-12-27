using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Someone who can get a message, in a list.</summary>
public sealed partial class RecipientView : UserControl
{
    public static readonly DependencyProperty RecipientProperty = DependencyProperty.Register(
        nameof(Recipient), typeof(Recipient), typeof(RecipientView), new PropertyMetadata(null, (view, _) => ((RecipientView)view).ShowPin()));

    private static readonly Pins s_pins = App.Services.GetRequiredService<Pins>();

    public RecipientView() => InitializeComponent();

    public Recipient? Recipient
    {
        get => (Recipient?)GetValue(RecipientProperty);
        set => SetValue(RecipientProperty, value);
    }

    /// <summary>Whether the user can pin them to the top of the list.</summary>
    public bool CanPin
    {
        get => PinButton.Visibility == Visibility.Visible;
        set => PinButton.Visibility = Show.When(value);
    }

    private void ShowPin()
    {
        if (Recipient is not null)
        {
            var isPinned = s_pins.Has(Recipient);
            PinIcon.Glyph = isPinned ? "\uE841" : "\uE718";
            PinIcon.Opacity = isPinned ? 1 : 0.5;
            AutomationProperties.SetName(PinButton, $"{(isPinned ? "Unpin" : "Pin")} {Recipient.Name}");
            ToolTipService.SetToolTip(PinButton, isPinned ? "Unpin" : "Pin to the top");
        }
    }

    private void OnPinClick(object sender, RoutedEventArgs e)
    {
        s_pins.Toggle(Recipient!);
        ShowPin();
        Motion.ScaleTo(PinIcon, 1, from: 0.7f);
    }
}
