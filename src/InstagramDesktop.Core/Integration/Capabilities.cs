using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Core.Integration;

public static class Capabilities
{
    /// <summary>Keeps the best status any adapter reports for each feature, in the order features first appear.</summary>
    public static IReadOnlyList<FeatureCapability> Combine(IEnumerable<FeatureCapability> all) =>
    [
        .. all.GroupBy(capability => capability.Feature).Select(same => new FeatureCapability(
            same.Key,
            same.Max(capability => capability.Status))),
    ];
}
