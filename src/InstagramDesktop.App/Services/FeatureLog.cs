using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Interfaces;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>Which features have really worked since the user logged in. Nothing is called native before Instagram has answered.</summary>
public sealed class FeatureLog : ObservableObject, IInstagramAdapter
{
    private readonly Dictionary<string, CapabilityStatus> _worked = [];

    public FeatureLog(WebSession session) => session.PropertyChanged += (_, e) =>
    {
        if (e.PropertyName == nameof(WebSession.State) && session.State == SessionState.SignedOut)
        {
            _worked.Clear();
            OnPropertyChanged();
        }
    };

    public void Worked(string feature, CapabilityStatus how = CapabilityStatus.Native)
    {
        if (_worked.TryAdd(feature, how))
        {
            OnPropertyChanged();
        }
    }

    public Task<IReadOnlyList<FeatureCapability>> GetCapabilitiesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FeatureCapability>>([.. _worked.Select(pair => new FeatureCapability(pair.Key, pair.Value))]);
}
