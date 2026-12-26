using InstagramDesktop.App.Models;
using InstagramDesktop.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace InstagramDesktop.App.Views;

/// <summary>Empty state for a destination whose own page has not been built yet.</summary>
public sealed partial class FeaturePage : Page
{
    public FeaturePage() => InitializeComponent();

    public Destination Destination { get; private set; } = Destination.Home;

    public IntegrationStatusViewModel Integration { get; } = App.Services.GetRequiredService<IntegrationStatusViewModel>();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        Destination = (Destination)e.Parameter;
        Bindings.Update();
    }

    private List<CapabilityItem> ForThisPage(IReadOnlyList<CapabilityItem> all, string notice, bool needsSignIn) =>
        notice.Length > 0 || needsSignIn ? [] : [.. all.Where(item => Destination.Features.Contains(item.Key))];
}
