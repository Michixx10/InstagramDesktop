using System.Diagnostics;
using InstagramDesktop.Core.Interfaces;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure.Integration;

namespace InstagramDesktop.Tests;

/// <summary>These run the real Python service, so scripts/setup.ps1 must have been run.</summary>
public class IntegrationServiceTests
{
    private static readonly IntegrationServiceOptions Options =
        IntegrationServiceOptions.FindFrom(AppContext.BaseDirectory) with { HealthInterval = TimeSpan.FromMilliseconds(200) };

    [Fact]
    public async Task Starts_and_returns_capabilities()
    {
        await using var service = new IntegrationService(Options);
        await service.StartAsync();

        Assert.True(service.State == ServiceState.Running, service.LastError);
        var capabilities = await service.GetCapabilitiesAsync();
        Assert.Contains(new FeatureCapability("home_feed", CapabilityStatus.Unsupported), capabilities);
    }

    [Fact]
    public void An_installed_app_uses_the_Python_it_brings()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var service = folder.CreateSubdirectory(Path.Combine("integration", "instagram_service"));
            var options = IntegrationServiceOptions.FindFrom(folder.FullName);
            Assert.Contains(".venv", options.PythonPath);

            var python = Path.Combine(service.CreateSubdirectory("python").FullName, "python.exe");
            File.WriteAllText(python, "");
            Assert.Equal(python, options.PythonPath);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Restarts_after_a_crash()
    {
        await using var service = new IntegrationService(Options);
        await service.StartAsync();
        var crashed = service.ServiceProcess!;
        var crashedId = crashed.Id;

        crashed.Kill(entireProcessTree: true);

        await WaitUntilAsync(() => service.State == ServiceState.Running && service.ServiceProcess?.Id != crashedId);
        Assert.NotEmpty(await service.GetCapabilitiesAsync());
    }

    [Fact]
    public async Task Dispose_stops_the_process()
    {
        var service = new IntegrationService(Options);
        await service.StartAsync();
        using var process = Process.GetProcessById(service.ServiceProcess!.Id);

        await service.DisposeAsync();

        Assert.True(process.HasExited);
        Assert.Equal(ServiceState.Stopped, service.State);
        await Assert.ThrowsAsync<IntegrationServiceException>(() => service.GetCapabilitiesAsync());
    }

    [Fact]
    public async Task Missing_python_is_reported_instead_of_thrown()
    {
        await using var service = new IntegrationService(new IntegrationServiceOptions(@"Z:\missing"));
        await service.StartAsync();

        Assert.Equal(ServiceState.Faulted, service.State);
        Assert.Contains("setup.ps1", service.LastError);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (!condition())
        {
            await Task.Delay(50, timeout.Token);
        }
    }
}
