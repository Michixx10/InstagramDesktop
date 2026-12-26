using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Tests;

public class SoftLightTests
{
    [Fact]
    public void One_grey_stays_the_same_everywhere()
    {
        var small = Enumerable.Repeat((byte)120, SoftLight.From * SoftLight.From * 4).ToArray();

        var large = SoftLight.Spread(small);

        Assert.Equal(SoftLight.To * SoftLight.To * 4, large.Length);
        Assert.All(large.Chunk(4), pixel =>
        {
            Assert.All(pixel[..3], part => Assert.InRange(part, 119, 121));
            Assert.Equal(255, pixel[3]);
        });
    }

    [Fact]
    public void Neighbours_never_jump_and_colours_keep_their_side()
    {
        // Red on the left, blue on the right.
        var small = Enumerable.Range(0, SoftLight.From * SoftLight.From)
            .SelectMany(i => i % SoftLight.From < SoftLight.From / 2 ? new byte[] { 0, 0, 255, 0 } : [255, 0, 0, 0]).ToArray();

        var row = SoftLight.Spread(small).Chunk(4).Take(SoftLight.To).ToArray();

        Assert.True(row[0][2] > row[0][0]);
        Assert.True(row[^1][0] > row[^1][2]);
        Assert.All(row.Zip(row.Skip(1)), pair => Assert.InRange(Math.Abs(pair.First[2] - pair.Second[2]), 0, 40));
    }
}
