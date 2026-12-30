using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace InstagramDesktop.App.Controls;

/// <summary>One line in a card of the settings: an icon, what it is about, and at the end what changes it. Its look is in Theme.xaml.</summary>
public sealed partial class SettingRow : ContentControl
{
    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(SettingRow), new PropertyMetadata(""));

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(SettingRow), new PropertyMetadata(""));

    public static readonly DependencyProperty NoteProperty =
        DependencyProperty.Register(nameof(Note), typeof(string), typeof(SettingRow), new PropertyMetadata(""));

    public SettingRow() => Tapped += OnTapped;

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>A smaller line below the title, or empty.</summary>
    public string Note
    {
        get => (string)GetValue(NoteProperty);
        set => SetValue(NoteProperty, value);
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (Content is ToggleSwitch or ComboBox)
        {
            // The words stand next to it, so a screen reader needs them here.
            AutomationProperties.SetName((DependencyObject)Content, Title);
            AutomationProperties.SetHelpText((DependencyObject)Content, Note);
        }

        ((UIElement)GetTemplateChild("Icon")).Visibility = Views.Show.When(Glyph.Length > 0);
        ((UIElement)GetTemplateChild("NoteText")).Visibility = Views.Show.When(Note.Length > 0);
    }

    /// <summary>The words switch it too, which is easier to hit.</summary>
    private void OnTapped(object sender, TappedRoutedEventArgs e)
    {
        if (Content is ToggleSwitch { IsEnabled: true } toggle && e.OriginalSource is DependencyObject source && Views.Show.Parent<ToggleSwitch>(source) is null)
        {
            toggle.IsOn = !toggle.IsOn;
        }
    }
}
