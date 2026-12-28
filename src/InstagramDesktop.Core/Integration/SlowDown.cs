namespace InstagramDesktop.Core.Integration;

/// <summary>Lets the app's own checks rest after Instagram has refused something. What the user does never waits for this.</summary>
public sealed class SlowDown
{
    private static readonly TimeSpan Shortest = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(10);

    private TimeSpan _rest;
    private DateTimeOffset _until;

    public bool IsOn(DateTimeOffset now) => now < _until;

    public void OnRefused(DateTimeOffset now)
    {
        // Several requests are often refused together, and count once.
        if (IsOn(now))
        {
            return;
        }

        // Refused again soon after the last rest, so this one is longer.
        _rest = now - _until < Longest ? TimeSpan.FromTicks(Math.Min(_rest.Ticks * 2, Longest.Ticks)) : Shortest;
        _until = now + _rest;
    }
}
