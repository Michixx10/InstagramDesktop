using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Infrastructure.Settings;

namespace InstagramDesktop.App.ViewModels;

public sealed class SettingsViewModel(IntegrationStatusViewModel integration, SettingsStore store, Background background, Updater updater) : ObservableObject
{
    public IntegrationStatusViewModel Integration { get; } = integration;

    public Updater Updater { get; } = updater;

    public string Version { get; } = $"Version {Updater.Current.ToString(3)}";

    /// <summary>Whether Windows says when someone has written.</summary>
    public bool ShowsMessages
    {
        get => store.Current.ShowsMessages;
        set
        {
            if (value != ShowsMessages)
            {
                store.Current = store.Current with { ShowsMessages = value };
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanShowWords));
            }
        }
    }

    /// <summary>Whether Windows says when someone has commented, or mentioned or tagged the user.</summary>
    public bool ShowsComments
    {
        get => store.Current.ShowsComments;
        set
        {
            if (value != ShowsComments)
            {
                store.Current = store.Current with { ShowsComments = value };
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanShowWords));
            }
        }
    }

    /// <summary>Whether Windows says when someone likes something of the user.</summary>
    public bool ShowsLikes
    {
        get => store.Current.ShowsLikes;
        set
        {
            if (value != ShowsLikes)
            {
                store.Current = store.Current with { ShowsLikes = value };
                OnPropertyChanged();
            }
        }
    }

    /// <summary>Whether Windows says when someone follows the user, or asks to.</summary>
    public bool ShowsFollowers
    {
        get => store.Current.ShowsFollowers;
        set
        {
            if (value != ShowsFollowers)
            {
                store.Current = store.Current with { ShowsFollowers = value };
                OnPropertyChanged();
            }
        }
    }

    /// <summary>Whether the latest conversations stand beside the feed on Home.</summary>
    public bool ShowsChatsOnHome
    {
        get => store.Current.ShowsChatsOnHome;
        set
        {
            if (value != ShowsChatsOnHome)
            {
                store.Current = store.Current with { ShowsChatsOnHome = value };
                OnPropertyChanged();
            }
        }
    }

    /// <summary>Whether every message in a chat says when it was sent.</summary>
    public bool ShowsTimes
    {
        get => store.Current.ShowsTimes;
        set
        {
            if (value != ShowsTimes)
            {
                store.Current = store.Current with { ShowsTimes = value };
                OnPropertyChanged();
            }
        }
    }

    /// <summary>Whether a bar to go to another part of it comes out on a video under the mouse.</summary>
    public bool ShowsPlayBar
    {
        get => store.Current.ShowsPlayBar;
        set
        {
            if (value != ShowsPlayBar)
            {
                store.Current = store.Current with { ShowsPlayBar = value };
                OnPropertyChanged();
            }
        }
    }

    private IReadOnlyList<(string Id, string Name)> _microphones = [];

    public string[] Microphones => [.. _microphones.Select(known => known.Name)];

    /// <summary>The place of the chosen one. The first follows Windows, and stands in for one that is not there.</summary>
    public int MicrophoneIndex
    {
        // The box keeps a place that it got before its list is there, and would then choose the first one by itself.
        get => _microphones.Count == 0 ? -1 : Math.Max(0, _microphones.ToList().FindIndex(known => known.Id == store.Current.Microphone));
        set
        {
            // The box reports -1 while its list changes.
            if (value >= 0 && value != MicrophoneIndex)
            {
                store.Current = store.Current with { Microphone = _microphones[value].Id };
                OnPropertyChanged();
            }
        }
    }

    public async Task ReadMicrophonesAsync()
    {
        _microphones = await VoiceRecorder.ListAsync();
        OnPropertyChanged(nameof(Microphones));
        OnPropertyChanged(nameof(MicrophoneIndex));
    }

    /// <summary>The emojis that stand ready to react to a message.</summary>
    public string[] Reactions => FeedText.Symbols(store.Current.Reactions);

    public bool HasOwnReactions => store.Current.Reactions != AppSettings.UsualReactions;

    public void UpdateReactions()
    {
        OnPropertyChanged(nameof(Reactions));
        OnPropertyChanged(nameof(HasOwnReactions));
    }

    public void ResetReactions()
    {
        store.Current = store.Current with { Reactions = AppSettings.UsualReactions };
        UpdateReactions();
    }

    public bool CanShowWords => ShowsMessages || ShowsComments;

    /// <summary>Whether it also says what they wrote.</summary>
    public bool ShowsWords
    {
        get => store.Current.ShowsWords;
        set
        {
            if (value != ShowsWords)
            {
                store.Current = store.Current with { ShowsWords = value };
                OnPropertyChanged();
            }
        }
    }

    /// <summary>Whether closing the window leaves the app running by the clock.</summary>
    public bool KeepsRunning
    {
        get => store.Current.KeepsRunning;
        set
        {
            if (value != KeepsRunning)
            {
                background.Change(store.Current with { KeepsRunning = value });
                OnPropertyChanged();
            }
        }
    }

    public bool StartsWithWindows
    {
        get => store.Current.StartsWithWindows;
        set
        {
            if (value != StartsWithWindows)
            {
                background.Change(store.Current with { StartsWithWindows = value });
                OnPropertyChanged();
            }
        }
    }
}
