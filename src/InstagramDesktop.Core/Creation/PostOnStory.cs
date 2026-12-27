namespace InstagramDesktop.Core.Creation;

/// <summary>Where the picture of a post and its author's name start on a story, which is 1080 wide and 1920 high.</summary>
public static class PostOnStory
{
    /// <returns>The scale of the picture in the middle, where 1 is the largest that fits, and the middle of the name below it.</returns>
    public static (double Scale, double NameY) Place(double width, double height)
    {
        var tallest = height * Math.Min(1080 / width, 1920 / height);

        // A full screen picture gets smaller than others, or the name would stand where phones show their own buttons.
        var scale = Math.Min(0.8, 1280 / tallest);
        return (scale, 960 + (tallest * scale / 2) + 72);
    }
}
