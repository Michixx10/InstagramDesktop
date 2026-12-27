using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure.Settings;

namespace InstagramDesktop.App.Services;

/// <summary>The people and groups that the user wants at the top when they send something. Use this class on the UI thread only.</summary>
public sealed class Pins
{
    private readonly PrivateStore<Recipient[]> _store;
    private readonly Dictionary<string, DateTimeOffset> _askedAt = [];

    public Pins(PrivateStore<Recipient[]> store, WebSession session)
    {
        _store = store;
        All = store.Load() ?? [];
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WebSession.State) && session.State == SessionState.SignedOut)
            {
                All = [];
                store.Delete();
            }
        };
    }

    public event Action? Changed;

    /// <summary>In the order in which they were pinned.</summary>
    public IReadOnlyList<Recipient> All { get; private set; }

    public bool Has(Recipient recipient) => All.Any(pin => pin.Key == recipient.Key);

    public void Toggle(Recipient recipient)
    {
        Keep(Has(recipient) ? [.. All.Where(pin => pin.Key != recipient.Key)] : [.. All, recipient]);
        Changed?.Invoke();
    }

    /// <summary>Takes over new names and pictures.</summary>
    public void Learn(IReadOnlyList<Recipient> found)
    {
        foreach (var recipient in found)
        {
            _askedAt[recipient.Key] = DateTimeOffset.Now;
        }

        Keep([.. All.Select(pin => found.FirstOrDefault(recipient => recipient.Key == pin.Key) ?? pin)]);
    }

    /// <summary>Whom to ask Instagram about again, because the address of a picture only works for some days. Names each of them once a day.</summary>
    public IReadOnlyList<Recipient> TakeOld()
    {
        Recipient[] old = [.. All.Where(pin => DateTimeOffset.Now - _askedAt.GetValueOrDefault(pin.Key) > TimeSpan.FromDays(1))];
        foreach (var pin in old)
        {
            _askedAt[pin.Key] = DateTimeOffset.Now;
        }

        return old;
    }

    private void Keep(Recipient[] pins)
    {
        if (!pins.SequenceEqual(All))
        {
            All = pins;
            _store.Save(pins);
        }
    }
}
