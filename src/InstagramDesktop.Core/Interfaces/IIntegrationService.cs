using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Core.Interfaces;

public interface IIntegrationService : IInstagramAdapter, IAsyncDisposable
{
    ServiceState State { get; }

    /// <summary>Why the service is <see cref="ServiceState.Faulted"/>, otherwise null.</summary>
    string? LastError { get; }

    /// <summary>Raised on a background thread.</summary>
    event Action? StateChanged;

    /// <summary>Starts the service if it is not running. Failures are reported through <see cref="State"/>.</summary>
    Task StartAsync();
}

public sealed class IntegrationServiceException(string message, Exception? inner = null) : Exception(message, inner);
