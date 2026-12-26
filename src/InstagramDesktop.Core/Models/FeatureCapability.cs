namespace InstagramDesktop.Core.Models;

/// <summary>Ordered from worst to best, so the best of several is their maximum.</summary>
public enum CapabilityStatus
{
    Unsupported,
    WebView,
    Partial,
    Native,
}

/// <param name="Feature">Stable feature key, for example <c>home_feed</c>.</param>
public sealed record FeatureCapability(string Feature, CapabilityStatus Status);
