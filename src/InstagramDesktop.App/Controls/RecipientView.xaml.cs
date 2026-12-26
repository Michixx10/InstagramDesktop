using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Someone who can get a message, in a list.</summary>
public sealed partial class RecipientView : UserControl
{
    public static readonly DependencyProperty RecipientProperty = DependencyProperty.Register(
        nameof(Recipient), typeof(Recipient), typeof(RecipientView), new PropertyMetadata(null));

    public RecipientView() => InitializeComponent();

    public Recipient? Recipient
    {
        get => (Recipient?)GetValue(RecipientProperty);
        set => SetValue(RecipientProperty, value);
    }
}
