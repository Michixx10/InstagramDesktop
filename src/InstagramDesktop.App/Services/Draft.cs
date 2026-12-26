using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Creation;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace InstagramDesktop.App.Services;

/// <summary>A post or story the user is making. It stays until it is shared or thrown away, or the app closes.</summary>
public sealed class Draft
{
    public const int MostItems = 20;

    public ObservableCollection<DraftItem> Items { get; } = [];

    /// <summary>Each photo and video becomes a story of its own, instead of all of them one post.</summary>
    public bool IsStory { get; set; }

    /// <summary>The shape of the post, or 0 for the first picture's own.</summary>
    public double Ratio { get; set; }

    public string Caption { get; set; } = "";

    public Place? Place { get; set; }

    public List<Person> Collaborators { get; } = [];

    public bool HidesLikes { get; set; }

    public bool DisablesComments { get; set; }

    /// <summary>Whether the user says that it was made or changed with AI.</summary>
    public bool IsAi { get; set; }

    /// <summary>Every part of a post has the same shape.</summary>
    public double ActualRatio => Ratio > 0 ? Ratio
        : Items is [var only] ? CropArea.ClosestRatio(only.Width, only.Height, only.IsVideo)
        : Items is [var first, ..] ? CropArea.ClosestRatio(first.Width, first.Height, isVideo: false)
        : 1;
}

/// <param name="X">Where it is on the picture as it is shared, from 0 to 1.</param>
public sealed record PersonTag(Person Person, double X, double Y);

/// <summary>Words on a story.</summary>
public sealed class StoryText
{
    public const double Smallest = 36;
    public const double Largest = 288;

    public string Text { get; set; } = "";

    public Color Color { get; set; }

    public double Size { get; set; } = 84;

    /// <summary>Whether the words stand on a coloured patch.</summary>
    public bool HasPatch { get; set; }

    /// <summary>The middle, on a story that is 1080 wide and 1920 high.</summary>
    public double X { get; set; } = 540;

    public double Y { get; set; } = 960;
}

/// <summary>A photo or video of a draft, and what the user does with it. The file itself is never changed.</summary>
public sealed partial class DraftItem(string file, bool isVideo, int width, int height, double seconds) : ObservableObject
{
    public const double LargestZoom = 4;

    public string File => file;

    public bool IsVideo => isVideo;

    /// <summary>The size as it is seen, so a video from an upright phone is taller than wide.</summary>
    public int Width => width;

    public int Height => height;

    public double Seconds { get; } = seconds;

    /// <summary>What the page shows: the changed photo, or the cover of a video.</summary>
    [ObservableProperty]
    public partial ImageSource? Picture { get; set; }

    /// <summary>A small unchanged copy of a photo, for showing changes at once.</summary>
    internal PixelPicture? Small { get; init; }

    [ObservableProperty]
    public partial double Zoom { get; set; } = 1;

    public double CenterX { get; set; } = 0.5;

    public double CenterY { get; set; } = 0.5;

    public PictureLook Look { get; set; } = PictureLook.None;

    /// <summary>What it shows, for people who can't see it.</summary>
    public string Description { get; set; } = "";

    public List<PersonTag> Tags { get; } = [];

    // Of a video, in seconds.
    public double Start { get; set; }

    public double End { get; set; } = seconds;

    public double Cover { get; set; }

    public bool IsMuted { get; set; }

    // Of a photo in a story.
    public Color Background { get; set; } = Color.FromArgb(255, 12, 16, 20);

    public double StoryScale { get; set; } = 1;

    public double StoryX { get; set; }

    public double StoryY { get; set; }

    public List<StoryText> Texts { get; } = [];

    public List<StoryStroke> Strokes { get; } = [];

    public CropArea AreaFor(double ratio) => CropArea.Of(width, height, ratio, Zoom, CenterX, CenterY);
}

/// <summary>A line drawn on a story.</summary>
public sealed record StoryStroke(Color Color, double Width, List<Point> Points);
