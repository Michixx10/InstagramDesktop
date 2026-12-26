using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Core.Interfaces;

/// <summary>One way of reaching Instagram. The app combines what all adapters can do.</summary>
public interface IInstagramAdapter
{
    /// <exception cref="IntegrationServiceException">The adapter is unavailable.</exception>
    Task<IReadOnlyList<FeatureCapability>> GetCapabilitiesAsync(CancellationToken cancellationToken = default);
}
