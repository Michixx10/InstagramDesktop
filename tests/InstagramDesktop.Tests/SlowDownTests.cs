using InstagramDesktop.Core.Integration;

namespace InstagramDesktop.Tests;

public class SlowDownTests
{
    private readonly SlowDown _slowDown = new();
    private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Each_refusal_after_a_rest_makes_the_next_one_longer_up_to_ten_minutes()
    {
        Assert.False(_slowDown.IsOn(_now));
        Assert.Equal([1, 2, 4, 8, 10, 10], Enumerable.Range(0, 6).Select(_ => MinutesAfterRefusal()));
    }

    [Fact]
    public void Refusals_during_a_rest_do_not_make_it_longer()
    {
        _slowDown.OnRefused(_now);
        _slowDown.OnRefused(_now.AddSeconds(1));
        _slowDown.OnRefused(_now.AddSeconds(59));
        Assert.False(_slowDown.IsOn(_now.AddMinutes(1)));
    }

    [Fact]
    public void After_a_quiet_time_it_starts_with_one_minute_again()
    {
        MinutesAfterRefusal();
        MinutesAfterRefusal();
        _now = _now.AddMinutes(10);
        Assert.Equal(1, MinutesAfterRefusal());
    }

    private int MinutesAfterRefusal()
    {
        _slowDown.OnRefused(_now);
        var minutes = 0;
        for (; _slowDown.IsOn(_now); _now = _now.AddMinutes(1))
        {
            minutes++;
        }

        return minutes;
    }
}
