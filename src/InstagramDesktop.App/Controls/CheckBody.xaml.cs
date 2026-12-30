using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>What works in the app and what does not, for the side panel. It checks when it opens, and goes on when it closes.</summary>
public sealed partial class CheckBody : UserControl
{
    public CheckBody()
    {
        InitializeComponent();
        _ = Checkup.RunAsync();
    }

    public Checkup Checkup { get; } = App.Services.GetRequiredService<Checkup>();

    public static bool IsChecking(CheckState state) => state == CheckState.Checking;

    public static Visibility WhenGood(CheckState state) => Show.When(state == CheckState.Works);

    public static Visibility WhenBad(CheckState state) => Show.When(state is CheckState.Old or CheckState.PartlyBroken or CheckState.Broken);

    public static Visibility WhenUntold(CheckState state) => Show.When(state is CheckState.Waiting or CheckState.Unknown);

    // A cross if nothing of it works, otherwise a warning.
    public static string BadGlyph(CheckState state) => state == CheckState.Broken ? "\uE711" : "\uE7BA";

    public static string Describe(CheckResult result) => $"{result.Name}: {CheckReport.Name(result.State)}. {result.Note}";

    private Visibility WhenDone(bool isRunning) => Show.When(!isRunning);

    private void OnAgainClick(object sender, RoutedEventArgs e) => _ = Checkup.RunAsync();

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        Show.Copy(Checkup.Report);
        App.Services.GetRequiredService<PostActions>().Report("The report is copied.");
    }
}
