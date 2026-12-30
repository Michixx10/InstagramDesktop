using System.Text.Json;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>What the user may change on Instagram about their own profile, posts, stories, highlights and collections. Use this class on the UI thread only.</summary>
public sealed class OwnContent(InstagramApi api, PostActions actions, Profiles profiles, HomeFeed home, Stories stories)
{
    // These make the website load its code for the change.
    internal const string DeleteDialog = "PolarisPostFastDeleteModal.next.react";
    internal const string EditPage = "/accounts/edit/";
    internal const string StatusPage = "/accounts/activity_status/";

    /// <summary>What the website's form says that the profile does not.</summary>
    /// <exception cref="InstagramException" />
    public async Task<bool> IsSuggestedToOthersAsync()
    {
        using var form = JsonDocument.Parse(await api.GetAsync("/api/v1/accounts/edit/web_form_data/"));
        return form.RootElement.TryGetProperty("form_data", out var data) && data.TryGetProperty("chaining_enabled", out var isOn) && isOn.ValueKind == JsonValueKind.True;
    }

    /// <summary>Changes the biography. The rest is sent as it is, because Instagram expects all of it.</summary>
    public Task<bool> SaveProfileAsync(UserProfile profile, string biography, bool isSuggestedToOthers) => DoAsync(
        () => api.RunAsync("PolarisAPISaveProfile", "saveProfile", [new { bio = biography, chainingEnabled = isSuggestedToOthers, fullName = profile.FullName, username = profile.Username }], partOf: EditPage),
        "Your profile is changed.");

    /// <summary>Whether others see when the user is active, and the user sees it of them.</summary>
    /// <exception cref="InstagramException" />
    public async Task<bool> ShowsActivityAsync()
    {
        using var answer = JsonDocument.Parse(await api.QueryAsync("PolarisSettingsActivityStatusRootQuery", new { }, partOf: StatusPage));
        return answer.RootElement.GetProperty("data").GetProperty("xdt_api__v1__get__presence__disabled").GetProperty("disabled").ValueKind == JsonValueKind.False;
    }

    public Task<bool> SetShowsActivityAsync(bool isOn) => actions.TryAsync(
        () => api.SendAsync("PolarisActivityStatusSectionPresenceDisabledMutation", new { disabled = isOn ? 0 : 1 }, partOf: StatusPage),
        isOn ? "Others can see when you're active." : "Nobody can see when you're active.");

    /// <summary>Only followers see the posts and stories of a private account.</summary>
    public Task<bool> SetPrivateAsync(bool isOn) => DoAsync(
        async () =>
        {
            var answer = await api.SendAsync("usePolarisSetPrivateAccountMutation", new { callsite = "polaris_pbd_nux", storage_id = "account_privacy_setting", value = isOn }, partOf: "/accounts/account_privacy/");
            if (!answer.Contains("\"error_name_value\":null", StringComparison.Ordinal))
            {
                throw new InstagramException("Instagram did not change it.");
            }
        },
        isOn ? "Your account is private." : "Your account is public.");

    public Task<bool> SetPictureAsync(DraftItem picture) => DoAsync(
        async () =>
        {
            var photo = await Pictures.SavePhotoAsync(picture, 1);
            await api.LoadPartAsync(EditPage, "PolarisAPIFbUploaderPhoto");
            var upload = await api.UploadAsync(InstagramPage.UploadProfilePicture, photo.File);
            await api.SendAsync("PolarisUserActionSetProfilePicMutation", new { upload_id = upload }, partOf: EditPage);
        },
        "Your profile picture is changed.");

    public Task<bool> RemovePictureAsync() => DoAsync(
        () => api.SendAsync("PolarisUserActionRemoveProfilePicMutation", new { }, partOf: EditPage), "Your profile picture is removed.");

    public Task<bool> ChangeCaptionAsync(FeedPost post, string caption) => DoAsync(
        () => api.PostAsync("/api/v1/media/{media_id}/edit_media/", path: new { media_id = post.Id }, body: new { caption_text = caption }), "Your caption is changed.");

    public async Task<bool> DeleteAsync(FeedPost post)
    {
        var isDone = await DoAsync(() => DeleteAsync(post.Id), "Your post is deleted.");
        if (isDone)
        {
            home.Forget(post.Id);
        }

        return isDone;
    }

    /// <summary>Deletes own stories, or photos and videos of the archive.</summary>
    public Task<bool> DeleteAsync(IReadOnlyList<Story> stories) => DoAsync(
        async () =>
        {
            foreach (var story in stories)
            {
                await DeleteAsync(story.Id);
            }
        },
        stories.Count == 1 ? "Your story is deleted." : $"{stories.Count} stories are deleted.");

    /// <param name="stories">At least one. The first one is the cover.</param>
    public Task<bool> CreateHighlightAsync(string title, string authorId, IReadOnlyList<Story> stories) => DoAsync(
        () => api.PostAsync("/api/v1/highlights/create_reel/", body: new
        {
            cover = JsonSerializer.Serialize(new { media_id = Full(stories[0], authorId) }),
            media_ids = JsonSerializer.Serialize(stories.Select(story => Full(story, authorId))),
            source = "self_profile",
            title,
        }),
        $"“{title}” is on your profile.");

    public Task<bool> ChangeHighlightAsync(string id, string title, string authorId, string done, IReadOnlyList<Story>? added = null, IReadOnlyList<Story>? removed = null) => DoAsync(
        () => api.PostAsync(
            "/api/v1/highlights/{highlight_reel_id_str}/edit_reel/",
            path: new { highlight_reel_id_str = $"highlight:{id}" },
            body: new
            {
                added_media_ids = JsonSerializer.Serialize((added ?? []).Select(story => Full(story, authorId))),
                removed_media_ids = JsonSerializer.Serialize((removed ?? []).Select(story => Full(story, authorId))),
                source = "story_viewer_profile",
                title,
            }),
        done);

    /// <param name="post">Goes into the new collection at once.</param>
    public Task<bool> CreateCollectionAsync(string name, FeedPost? post) => ChangeCollectionsAsync(
        () => api.SendAsync(
            "PolarisAPICreateCollectionMutation", new { input = new { added_media_ids = post is null ? [] : new[] { post.Id }, name } }, partOf: "PolarisCreateCollectionWithPostModal.react"),
        post is null ? $"“{name}” is ready." : $"Saved to “{name}”.",
        post);

    public Task<bool> SetInCollectionAsync(PostCollection collection, FeedPost post, bool isIn) => ChangeCollectionsAsync(
        () => api.SendAsync(
            isIn ? "PolarisAPIEditCollectionAddMediaMutation" : "PolarisAPIEditCollectionRemoveMediaMutation",
            new { input = new { collection_id = collection.Id, media_id = post.Id } },
            partOf: InstagramLists.CollectionPicker),
        isIn ? $"Saved to “{collection.Name}”." : $"Removed from “{collection.Name}”.",
        isIn ? post : null);

    public Task<bool> RenameCollectionAsync(PostCollection collection, string name) => ChangeCollectionsAsync(
        () => api.SendAsync("PolarisAPIEditCollectionMutation", new { input = new { collection_id = collection.Id, name } }, partOf: InstagramLists.CollectionPicker),
        $"It is called “{name}” now.");

    /// <summary>They stop following the user. Instagram does not tell them.</summary>
    public Task<bool> RemoveFollowerAsync(Person person) => DoAsync(
        () => api.PostAsync("/api/v1/friendships/remove_follower/{target_user_id}/", path: new { target_user_id = person.Id }), $"{person.Username} no longer follows you.");

    private static string Full(Story story, string authorId) => $"{story.Id}_{authorId}";

    private async Task DeleteAsync(string mediaId)
    {
        using var answer = JsonDocument.Parse(await api.RunAsync("PolarisAPIDeletePost", "deletePost", [mediaId], partOf: DeleteDialog));
        if (answer.RootElement.ValueKind != JsonValueKind.Object || !answer.RootElement.TryGetProperty("did_delete", out var isDone) || isDone.ValueKind != JsonValueKind.True)
        {
            throw new InstagramException("Instagram did not delete it.");
        }
    }

    /// <param name="added">A post that is in a collection now. Instagram saves it with that.</param>
    private async Task<bool> ChangeCollectionsAsync(Func<Task> action, string done, FeedPost? added = null)
    {
        var isDone = await actions.TryAsync(action, done);
        if (isDone)
        {
            actions.ForgetCollections();
            if (added is not null)
            {
                actions.MarkSaved(added);
            }
        }

        return isDone;
    }

    /// <summary>Does something, says how it went, and reads the user's profile and stories again.</summary>
    private async Task<bool> DoAsync(Func<Task> action, string done)
    {
        var isDone = await actions.TryAsync(action, done);
        if (isDone)
        {
            stories.Forget();
            var own = profiles.Open(actions.OwnUsername);
            _ = own.RefreshAsync();
            if (own.Profile is not null)
            {
                _ = own.Posts(own.Tab).RefreshAsync();
            }
        }

        return isDone;
    }
}
