using InstagramDesktop.Core.Creation;

namespace InstagramDesktop.Tests;

public sealed class CreationTests
{
    [Theory]
    [InlineData(4000, 3000, 1.0, 1, 0.5, 0.5, 500, 0, 3000, 3000)] // The middle of a wide photo.
    [InlineData(3000, 4000, 1.0, 1, 0.5, 0.5, 0, 500, 3000, 3000)]
    [InlineData(4000, 3000, 1.0, 2, 0.5, 0.5, 1250, 750, 1500, 1500)] // Zoomed in.
    [InlineData(4000, 3000, 1.0, 1, 0, 0, 0, 0, 3000, 3000)] // Never outside, however far it is moved.
    [InlineData(4000, 3000, 1.0, 1, 1, 1, 1000, 0, 3000, 3000)]
    [InlineData(4000, 3000, 1.0, 0.2, 0.5, 0.5, 500, 0, 3000, 3000)] // Never larger than the photo.
    public void CropStaysInsideThePicture(double width, double height, double ratio, double zoom, double centerX, double centerY, double x, double y, double areaWidth, double areaHeight) =>
        Assert.Equal(new CropArea(x, y, areaWidth, areaHeight), CropArea.Of(width, height, ratio, zoom, centerX, centerY));

    [Theory]
    [InlineData(4000, 3000, false, 4.0 / 3)]
    [InlineData(1080, 1920, false, 0.75)] // Too tall for a photo.
    [InlineData(1080, 1920, true, 0.5625)] // Right for a reel.
    [InlineData(5000, 1000, false, 1.91)]
    public void OriginalShapeIsKeptIfInstagramTakesIt(double width, double height, bool isVideo, double expected) =>
        Assert.Equal(expected, CropArea.ClosestRatio(width, height, isVideo), 6);

    [Theory]
    [InlineData(1080, 1350, 0.8, 1572)] // Portrait.
    [InlineData(3000, 3000, 0.8, 1464)]
    [InlineData(320, 180, 0.8, 1275)] // Wide, and smaller than the story.
    [InlineData(1080, 1920, 0.667, 1672)] // A full screen has to leave room for the name.
    public void AuthorOfAPostStandsBelowItsPictureOnAStory(double width, double height, double scale, double nameY)
    {
        var place = PostOnStory.Place(width, height);
        Assert.Equal(scale, place.Scale, 3);
        Assert.Equal(nameY, place.NameY, 0);
    }

    [Fact]
    public void VideoCropsAreEven() =>
        Assert.Equal((10, 21, 606, 1078), new CropArea(10.9, 21.2, 607.5, 1079.4).ForVideo());

    [Fact]
    public void NoLookLeavesThePictureAlone()
    {
        byte[] pixels = [10, 20, 30, 255];
        PictureLook.None.Apply(pixels, 1, 1);
        Assert.Equal([10, 20, 30, 255], pixels);
    }

    [Fact]
    public void ANeutralLookChangesNothingVisible()
    {
        // Not equal to None, but its values do almost nothing. This goes through all the arithmetic.
        byte[] pixels = [10, 120, 250, 255];
        new PictureLook(Brightness: 1e-9).Apply(pixels, 1, 1);
        Assert.Equal([10, 120, 250, 255], pixels);
    }

    [Fact]
    public void LooksDoWhatTheirNamesSay()
    {
        static byte[] After(PictureLook look)
        {
            byte[] pixels = [60, 120, 180, 200];
            look.Apply(pixels, 1, 1);
            Assert.Equal(200, pixels[3]);
            return pixels;
        }

        Assert.True(After(new(Brightness: 0.5))[1] > 120);
        var gray = After(new(Saturation: -1));
        Assert.True(gray[0] == gray[1] && gray[1] == gray[2]);
        var warm = After(new(Warmth: 0.5));
        Assert.True(warm[2] > 180 && warm[0] < 60);
        Assert.True(After(new(Contrast: 1))[2] > 180);
    }

    [Fact]
    public void VignetteDarkensOnlyTheCorners()
    {
        var pixels = Enumerable.Repeat((byte)200, 21 * 21 * 4).ToArray();
        new PictureLook(Vignette: 1).Apply(pixels, 21, 21);
        Assert.Equal(200, pixels[((10 * 21) + 10) * 4]);
        Assert.True(pixels[0] < 60);
    }
}
