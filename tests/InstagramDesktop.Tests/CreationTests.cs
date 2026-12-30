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

    [Fact]
    public void A_quiet_voice_gets_loud_and_the_click_at_the_start_goes()
    {
        const int Second = VoiceSound.SamplesPerSecond;
        static byte[] Tone(int samples, double loudness, double pitch, double middle = 0) =>
            [.. Enumerable.Range(0, samples).SelectMany(i => BitConverter.GetBytes((short)Math.Clamp(((Math.Sin(i * pitch * 2 * Math.PI / Second) * loudness) + middle) * 32767, -32768, 32767)))];

        var sound = new VoiceSound();
        Assert.True(sound.Add(Tone(Second / 20, 0.9, 1000)) < 0.4);
        Assert.InRange(sound.Add(Tone(Second, 0.07, 1000, middle: 0.4)[(Second / 5)..]), 0.05, 0.5);
        var level = 0.0;
        for (var i = 0; i < 20; i++)
        {
            level = sound.Add(Tone(Second / 10, 0.07, 1000, middle: 0.4));
        }

        // The voice stays as it is while it is heard, without the part that does not move.
        Assert.InRange(level, 0.06, 0.08);
        var (wav, loudness) = sound.Finish();
        Assert.Equal(30, loudness.Count);
        Assert.InRange(loudness[^2], 0.4, 0.6);
        Assert.All(loudness, part => Assert.InRange(part, 0, 1));
        Assert.Equal("RIFF"u8, wav.AsSpan(0, 4));
        Assert.Equal((Second, wav.Length - 44), (BitConverter.ToInt32(wav, 24), BitConverter.ToInt32(wav, 40)));
        Assert.InRange(BitConverter.ToInt16(wav, wav.Length - 44) / 32768.0, -1, 1);
    }

    [Fact]
    public void The_hiss_of_a_microphone_goes_and_the_voice_stays()
    {
        const int Second = VoiceSound.SamplesPerSecond;
        var chance = new Random(1);

        // Every other second, a voice of many tones that slides up and down. Under all of it is a hiss, 22 dB quieter.
        var turn = 0.0;
        double[] voice = [.. Enumerable.Range(0, Second * 6).Select(i =>
        {
            var time = (double)i / Second;
            turn += 2 * Math.PI * (130 + (20 * Math.Sin(4 * time))) / Second;
            return (int)time % 2 == 0 ? 0 : 0.05 * Math.Abs(Math.Sin(9 * time)) * Enumerable.Range(1, 12).Sum(tone => Math.Sin(tone * turn) / tone);
        })];
        double[] Record(Func<int, double> part)
        {
            var sound = new VoiceSound();
            sound.Add([.. voice.SelectMany((_, i) => BitConverter.GetBytes((short)(part(i) * 32767)))]);
            var (wav, _) = sound.Finish();
            return [.. Enumerable.Range(0, voice.Length).Select(i => BitConverter.ToInt16(wav, 44 + (i * 2)) / 32768.0)];
        }

        double Loudness(double[] sound, double from, double to) => 20 * Math.Log10(Math.Sqrt(sound[(int)(from * Second)..(int)(to * Second)].Average(sample => sample * sample)) + 1e-9);
        var recorded = Record(i => voice[i] + ((chance.NextDouble() - 0.5) * 0.012));
        var (word, pause) = (Loudness(recorded, 3.1, 3.9), Loudness(recorded, 2.2, 2.9));
        Assert.InRange(word - pause, 36, 60);

        // Compared with the same voice from a perfect microphone.
        Assert.InRange(word - Loudness(Record(i => voice[i]), 3.1, 3.9), -1, 1);
    }

    [Fact]
    public void The_pop_of_a_microphone_that_is_switched_on_is_not_heard()
    {
        // As a real one does it: at its limit for 30 ms, and back to the middle within half a second. The voice starts after one second and is quiet.
        const int Second = VoiceSound.SamplesPerSecond;
        var sound = new VoiceSound();
        sound.Add([.. Enumerable.Range(0, Second * 4).SelectMany(i =>
        {
            var time = (double)i / Second;
            var swing = -1.3 * Math.Exp(-time / 0.12);
            var voice = time < 1 ? 0 : 0.012 * Math.Abs(Math.Sin(9 * time)) * Math.Sin(200 * 2 * Math.PI * time);
            return BitConverter.GetBytes((short)(Math.Clamp(swing + voice, -1, 1) * 32767));
        })]);
        var loudness = sound.Finish().Loudness;
        Assert.InRange(loudness.Take(9).Max(), 0, loudness.Skip(11).Max() / 4);
    }

    [Fact]
    public void A_long_note_is_no_noise()
    {
        const int Second = VoiceSound.SamplesPerSecond;
        var sound = new VoiceSound();
        sound.Add([.. Enumerable.Range(0, Second * 3).SelectMany(i => BitConverter.GetBytes((short)(Math.Sin(i * 220 * 2 * Math.PI / Second) * 16000)))]);
        Assert.InRange(sound.Finish().Loudness[^5], 0.4, 0.5);
    }

    [Fact]
    public void Bars_go_from_the_quietest_to_the_loudest_part()
    {
        Assert.Equal([0, 1, 0.5], VoiceSound.Bars([0, 0.25, 1, 0.25, 0.375, 0.375], 3));
        Assert.Equal([0, 0.5, 1], VoiceSound.Bars([0.25, 0.75], 3));
        Assert.Equal([0.25, 0.25, 0.25], VoiceSound.Bars([0.25], 3));
        Assert.Equal([0, 0, 0], VoiceSound.Bars([], 3));
        Assert.Equal([0, 0, 0], VoiceSound.Bars([0, 0, 0, 0], 3));
    }

    [Fact]
    public void Silence_stays_silence()
    {
        var sound = new VoiceSound();
        Assert.Equal(0, sound.Add(new byte[20000]));
        Assert.All(sound.Finish().Loudness, part => Assert.Equal(0, part));
        Assert.Empty(new VoiceSound().Finish().Loudness);
    }
}
