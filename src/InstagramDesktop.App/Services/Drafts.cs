using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Creation;
using InstagramDesktop.Infrastructure.Settings;
using Windows.Foundation;
using Windows.UI;

namespace InstagramDesktop.App.Services;

/// <summary>Turns a draft into what is kept of it, and back.</summary>
internal static class Drafts
{
    public static SavedDraft Pack(Draft draft) => new()
    {
        Id = draft.SavedAs ?? Guid.NewGuid().ToString("N"),
        At = DateTimeOffset.Now,
        IsStory = draft.IsStory,
        Ratio = draft.Ratio,
        Caption = draft.Caption,
        Place = draft.Place,
        Collaborators = [.. draft.Collaborators],
        HidesLikes = draft.HidesLikes,
        DisablesComments = draft.DisablesComments,
        IsAi = draft.IsAi,
        Items = [.. draft.Items.Select(item => new SavedItem
        {
            File = item.File,
            IsVideo = item.IsVideo,
            Zoom = item.Zoom,
            CenterX = item.CenterX,
            CenterY = item.CenterY,
            Look = item.Look,
            Description = item.Description,
            Tags = [.. item.Tags],
            Start = item.Start,
            End = item.End,
            Cover = item.Cover,
            IsMuted = item.IsMuted,
            Background = Number(item.Background),
            StoryScale = item.StoryScale,
            StoryX = item.StoryX,
            StoryY = item.StoryY,
            Texts = [.. item.Texts.Select(text => new SavedText(text.Text, Number(text.Color), text.Size, text.HasPatch, text.X, text.Y))],
            Strokes = [.. item.Strokes.Select(stroke => new SavedStroke(Number(stroke.Color), stroke.Width, [.. stroke.Points.Select(point => new SavedPoint(point.X, point.Y))]))],
        })],
    };

    /// <summary>Reads the files of a saved draft again. Those that can't be read any more are not in it.</summary>
    /// <param name="side">How large the pictures for the page are at most.</param>
    public static async Task<Draft> OpenAsync(SavedDraft saved, DraftStore store, int side)
    {
        var draft = new Draft
        {
            SavedAs = saved.Id,
            IsStory = saved.IsStory,
            Ratio = saved.Ratio,
            Caption = saved.Caption,
            Place = saved.Place,
            HidesLikes = saved.HidesLikes,
            DisablesComments = saved.DisablesComments,
            IsAi = saved.IsAi,
        };
        draft.Collaborators.AddRange(saved.Collaborators);
        foreach (var kept in saved.Items)
        {
            try
            {
                var item = await Pictures.ReadAsync(store.PathOf(kept), side, kept.Cover);
                Fill(item, kept);
                draft.Items.Add(item);
            }
            catch (InstagramException)
            {
                // Whoever asked sees that one is missing.
            }
        }

        // The shape of the post comes from its first picture, so this has to wait for all of them.
        foreach (var item in draft.Items.Where(item => !item.IsVideo && item.Look != PictureLook.None))
        {
            Pictures.UpdatePhoto(item, draft.IsStory ? (double)item.Width / item.Height : draft.ActualRatio);
        }

        return draft;
    }

    private static void Fill(DraftItem item, SavedItem kept)
    {
        item.Zoom = kept.Zoom;
        item.CenterX = kept.CenterX;
        item.CenterY = kept.CenterY;
        item.Look = kept.Look;
        item.Description = kept.Description;
        item.Tags.AddRange(kept.Tags);
        item.Start = kept.Start;
        item.End = kept.End ?? item.Seconds;
        item.IsMuted = kept.IsMuted;
        item.Background = Show.Color(kept.Background);
        item.StoryScale = kept.StoryScale;
        item.StoryX = kept.StoryX;
        item.StoryY = kept.StoryY;
        item.Texts.AddRange(kept.Texts.Select(text => new StoryText { Text = text.Text, Color = Show.Color(text.Color), Size = text.Size, HasPatch = text.HasPatch, X = text.X, Y = text.Y }));
        item.Strokes.AddRange(kept.Strokes.Select(stroke => new StoryStroke(Show.Color(stroke.Color), stroke.Width, [.. stroke.Points.Select(point => new Point(point.X, point.Y))])));
    }

    /// <summary>ARGB, the other way round than <see cref="Show.Color"/>.</summary>
    private static uint Number(Color color) => ((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
}
