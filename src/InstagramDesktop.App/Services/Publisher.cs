using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Creation;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Interfaces;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.UI.Xaml.Media;

namespace InstagramDesktop.App.Services;

/// <summary>Keeps the draft and those that were put aside, uploads it and shares it. Use this class on the UI thread only.</summary>
public sealed partial class Publisher : ObservableObject
{
    // What makes the website load its code for new posts.
    internal const string Creation = "PolarisCreationModal.next.react";
    private const string PlaceQuery = "PolarisAPILocationSearchQuery";

    private static readonly JsonSerializerOptions WithoutNull = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly InstagramApi _api;
    private readonly PostActions _actions;
    private readonly Profiles _profiles;
    private readonly HomeFeed _home;
    private readonly FeatureLog _features;
    private readonly DraftStore _drafts;

    public Publisher(InstagramApi api, PostActions actions, Profiles profiles, HomeFeed home, FeatureLog features, DraftStore drafts, WebSession session)
    {
        _api = api;
        _actions = actions;
        _profiles = profiles;
        _home = home;
        _features = features;
        _drafts = drafts;
        drafts.CleanUp();
        Saved = drafts.Load();
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(WebSession.State))
            {
                return;
            }

            if (session.State == SessionState.SignedOut)
            {
                Draft = new Draft();
                Saved = [];
            }
            else if (session.State == SessionState.SignedIn)
            {
                // Instagram sometimes ends a session by itself. That must not cost the user their work.
                // shortcut: another account that logs in then sees the drafts too, keep the owner with each draft if people share the app.
                Saved = drafts.Load();
            }
        };
        session.LoggedOut += drafts.Clear;
    }

    [ObservableProperty]
    public partial Draft Draft { get; private set; } = new();

    /// <summary>The drafts that were put aside, newest first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SavedDraft> Saved { get; private set; }

    /// <summary>What is going on, or empty while the draft can be changed.</summary>
    [ObservableProperty]
    public partial string Progress { get; private set; } = "";

    public void StartOver() => Draft = new Draft();

    /// <summary>Puts a photo of a post on a new story, with its author's name. It takes the place of the draft once the photo is there.</summary>
    public async Task StartStoryAsync(FeedPost post, PostMedia media)
    {
        var before = Draft;
        Progress = "Getting the picture\u2026";
        try
        {
            // shortcut: a video goes on the story as its cover, because words can't stand on a video yet and the author has to be named. Change it when the app can draw on videos.
            var item = await Pictures.ReadAsync(await MediaSaver.DownloadAsync(media.Video is null ? media.Largest : media.Image, FilePicker.NewFile("")));
            (item.StoryScale, var nameY) = PostOnStory.Place(item.Width, item.Height);

            // Without the @ it is no mention, so nobody is told about the story unless the user wants that.
            item.Texts.Add(new StoryText { Text = post.Username, Color = Microsoft.UI.Colors.White, Size = 48, Y = nameY });

            // Logging out in the meantime starts a new draft, which stays empty.
            if (Draft == before)
            {
                Draft = new Draft { IsStory = true, Items = { item } };
                if (media.Video is not null)
                {
                    _actions.Report("The video goes on your story as a still picture.");
                }
            }
        }
        catch (Exception ex) when (ex is InstagramException or HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            _actions.Report("The picture could not be loaded. Refresh and try again.");
        }
        finally
        {
            Progress = "";
        }
    }

    /// <summary>Puts the draft aside for later. One that can't be saved stays open.</summary>
    public async Task SaveDraftAsync()
    {
        var draft = Draft;
        Progress = "Saving your draft\u2026";
        var isSaved = await _drafts.SaveAsync(Drafts.Pack(draft));
        if (isSaved)
        {
            Saved = _drafts.Load();
            if (Draft == draft)
            {
                Draft = new Draft();
            }
        }

        Progress = "";
        if (isSaved)
        {
            _actions.Report("Your draft is saved.");
        }
        else if (Draft == draft)
        {
            // Otherwise the user has logged out meanwhile.
            _actions.Report("Your draft could not be saved, so it stays open. Are its files still there, and is there enough space on this PC?");
        }
    }

    /// <summary>Goes on with a draft that was put aside. It stays saved until it is shared.</summary>
    public async Task OpenDraftAsync(SavedDraft saved)
    {
        if (Progress.Length > 0)
        {
            return;
        }

        var before = Draft;
        Progress = "Opening your draft\u2026";
        var draft = await Drafts.OpenAsync(saved, _drafts, Pictures.SmallSide);
        var lost = saved.Items.Count - draft.Items.Count;
        if (Draft == before && draft.Items.Count > 0)
        {
            Draft = draft;
        }

        Progress = "";
        if (lost > 0)
        {
            _actions.Report(draft.Items.Count == 0
                ? "The files of this draft can't be read any more, so it can't be opened."
                : $"{(lost == 1 ? "One photo or video" : $"{lost} photos or videos")} of this draft can't be read any more. The rest is here.");
        }
    }

    public void DeleteDraft(SavedDraft saved)
    {
        if (!_drafts.Delete(saved.Id))
        {
            _actions.Report("This draft could not be deleted. Try again in a moment.");
        }

        Saved = _drafts.Load();
    }

    /// <summary>The first picture of a saved draft, with its look. Null if it can't be read any more.</summary>
    public async Task<ImageSource?> PreviewAsync(SavedDraft saved) =>
        (await Drafts.OpenAsync(saved with { Items = [.. saved.Items.Take(1)] }, _drafts, side: 320)).Items.FirstOrDefault()?.Picture;

    /// <exception cref="InstagramException" />
    public async Task<IReadOnlyList<Place>> FindPlacesAsync(string words) =>
        PlaceParser.Parse(await _api.QueryAsync(PlaceQuery, new { request = new { latitude = (double?)null, longitude = (double?)null, search_query = words } }, partOf: Creation));

    /// <summary>Uploads and shares the draft while the user goes on. A draft that could not be shared stays.</summary>
    /// <param name="stories">For a story, the drawn picture of each photo. A video has none.</param>
    public async Task ShareAsync(IReadOnlyDictionary<DraftItem, (string File, int Width, int Height)>? stories = null)
    {
        var draft = Draft;
        var what = draft.IsStory ? "story" : "post";
        try
        {
            Progress = "Getting ready\u2026";
            await _api.LoadPartAsync(Creation, "PolarisCreationAPI");
            if (draft.IsStory)
            {
                // Each one is taken out when it is shared, so trying again never shares it twice.
                foreach (var item in draft.Items.ToArray())
                {
                    Progress = draft.Items.Count > 1 ? $"Sharing your story, {draft.Items.Count} to go\u2026" : "Sharing your story\u2026";
                    await ShareStoryAsync(item, draft.IsAi, stories!.GetValueOrDefault(item));
                    draft.Items.Remove(item);
                    if (draft.SavedAs is { } story)
                    {
                        _drafts.Remove(story, item.File);
                        Saved = _drafts.Load();
                    }
                }
            }
            else
            {
                await SharePostAsync(draft);
            }

            _features.Worked("uploads");
            if (draft.SavedAs is { } id)
            {
                _drafts.Delete(id);
                Saved = _drafts.Load();
            }

            if (Draft == draft)
            {
                Draft = new Draft();
            }

            _actions.Report($"Your {what} is shared.");
            _ = _profiles.Open(_actions.OwnUsername).RefreshAsync();
            _ = _home.RefreshStoriesAsync();
        }
        catch (InstagramException ex)
        {
            _actions.Report($"Your {what} may not have been shared. Look at your profile before you try again. {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            _actions.Report($"Your {what} was not shared, because a file can't be read.");
        }
        finally
        {
            Progress = "";
        }
    }

    private async Task SharePostAsync(Draft draft)
    {
        var ratio = draft.ActualRatio;
        var isMany = draft.Items.Count > 1;
        var uploads = new List<(DraftItem Item, string Id)>();
        foreach (var item in draft.Items)
        {
            Progress = isMany ? $"Uploading {uploads.Count + 1} of {draft.Items.Count}\u2026" : "Uploading\u2026";
            uploads.Add((item, await UploadAsync(item, ratio, isMany)));
        }

        Progress = "Sharing\u2026";
        object? place = draft.Place is { } at ? new
        {
            external_id = at.PageId.Length > 0 ? at.PageId : at.Id,
            external_id_source = at.PageId.Length > 0 ? "facebook_places" : "meta_places",
            lat = at.Latitude,
            lng = at.Longitude,
            meta_place_id = at.Id,
            name = at.Name,
        } : null;
        var collaborators = draft.Collaborators.Select(person => new { userId = person.Id }).ToArray();
        var post = isMany
            ? JsonSerializer.Serialize(new
            {
                caption = draft.Caption,
                collaborators,
                disableComments = draft.DisablesComments,
                disableLikeViewCounts = draft.HidesLikes,
                geoTag = place,
                isGenAiSelfDisclosure = draft.IsAi,
                uploadIds = uploads.Select(upload => upload.Id),
                usertagMap = uploads.Select(upload => new object[] { upload.Id, Tags(upload.Item) }),
                customAccessibilityCaptionMap = uploads.Where(upload => upload.Item.Description.Length > 0).Select(upload => new[] { upload.Id, upload.Item.Description }),
            }, WithoutNull)
            : JsonSerializer.Serialize(new
            {
                caption = draft.Caption,
                collaborators,
                customAccessibilityCaption = uploads[0].Item.Description,
                disableComments = draft.DisablesComments,
                disableLikeViewCounts = draft.HidesLikes,
                geoTag = place,
                isGenAiSelfDisclosure = draft.IsAi,
                type = uploads[0].Item.IsVideo ? "video" : "image",
                uploadId = uploads[0].Id,
                usertags = Tags(uploads[0].Item),
            }, WithoutNull);
        await _api.ShareAsync(InstagramPage.SharePost(post));

        // A video has no places for tags.
        static object[] Tags(DraftItem item) => [.. item.Tags.Select(tag => new { position = item.IsVideo ? [] : new[] { tag.X, tag.Y }, userId = tag.Person.Id })];
    }

    private async Task<string> UploadAsync(DraftItem item, double ratio, bool isInCarousel)
    {
        if (!item.IsVideo)
        {
            var photo = await Pictures.SavePhotoAsync(item, ratio);
            return await _api.UploadAsync(InstagramPage.UploadPhoto(photo.Width, photo.Height, isInCarousel, isStory: false), photo.File);
        }

        var cover = await Pictures.SaveCoverAsync(item, ratio);
        return await _api.UploadAsync(InstagramPage.UploadVideo(item.Width, item.Height, (long)(item.Seconds * 1000), EditOf(item, ratio), isInCarousel, isStory: false), item.File, cover.File);
    }

    /// <summary>What Instagram cuts off the video itself, or null if nothing.</summary>
    private static string? EditOf(DraftItem item, double ratio)
    {
        var area = item.AreaFor(ratio);
        var isWhole = area.IsWhole(item.Width, item.Height);
        var isTrimmed = item.Start > 0 || item.End < item.Seconds;
        if (isWhole && !isTrimmed)
        {
            return item.IsMuted ? """{"mute":true}""" : null;
        }

        var crop = area.ForVideo();
        return JsonSerializer.Serialize(new
        {
            crop_height = crop.Height,
            crop_width = crop.Width,
            crop_x1 = crop.X,
            crop_y1 = crop.Y,
            mute = item.IsMuted,
            trim_end = isTrimmed ? item.End : (double?)null,
            trim_start = isTrimmed ? item.Start : (double?)null,
        }, WithoutNull);
    }

    private async Task ShareStoryAsync(DraftItem item, bool isAi, (string File, int Width, int Height) picture)
    {
        var words = string.Join('\n', item.Texts.Select(text => text.Text));
        string upload;
        if (item.IsVideo)
        {
            var ratio = (double)item.Width / item.Height;
            var cover = await Pictures.SaveCoverAsync(item, ratio);
            upload = await _api.UploadAsync(InstagramPage.UploadVideo(item.Width, item.Height, (long)(item.Seconds * 1000), EditOf(item, ratio), isInCarousel: false, isStory: true), item.File, cover.File);
        }
        else
        {
            upload = await _api.UploadAsync(InstagramPage.UploadPhoto(picture.Width, picture.Height, isInCarousel: false, isStory: true), picture.File);
        }

        await _api.ShareAsync(InstagramPage.ShareStory(upload, words, isAi));
    }
}
