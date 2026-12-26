using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Interfaces;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>Keeps the draft, uploads it and shares it. Use this class on the UI thread only.</summary>
public sealed partial class Publisher : ObservableObject
{
    // What makes the website load its code for new posts.
    private const string Creation = "PolarisCreationModal.next.react";
    private const string PlaceQuery = "PolarisAPILocationSearchQuery";

    private static readonly JsonSerializerOptions WithoutNull = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly InstagramApi _api;
    private readonly PostActions _actions;
    private readonly Profiles _profiles;
    private readonly HomeFeed _home;
    private readonly FeatureLog _features;

    public Publisher(InstagramApi api, PostActions actions, Profiles profiles, HomeFeed home, FeatureLog features, WebSession session)
    {
        _api = api;
        _actions = actions;
        _profiles = profiles;
        _home = home;
        _features = features;
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WebSession.State) && session.State == SessionState.SignedOut)
            {
                Draft = new Draft();
            }
        };
    }

    [ObservableProperty]
    public partial Draft Draft { get; private set; } = new();

    /// <summary>What is going on, or empty while nothing is shared.</summary>
    [ObservableProperty]
    public partial string Progress { get; private set; } = "";

    public void StartOver() => Draft = new Draft();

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
                }
            }
            else
            {
                await SharePostAsync(draft);
            }

            _features.Worked("uploads");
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
