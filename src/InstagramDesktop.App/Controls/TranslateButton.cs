using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Swaps a caption or comment with its translation by Instagram. It hides if there is none.</summary>
public sealed partial class TranslateButton : Button
{
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private string _id = "";
    private string _waitsFor = "";

    public TranslateButton() => Click += async (_, _) =>
    {
        var id = _id;
        if (_waitsFor == id)
        {
            return;
        }

        _waitsFor = id;
        ShowState();
        await _actions.ToggleTranslationAsync(id, IsCaption);
        _waitsFor = _waitsFor == id ? "" : _waitsFor;

        // The list may have given this to another post or comment.
        if (_id == id)
        {
            ShowState();
            Toggled?.Invoke();
        }
    };

    /// <summary>The text to show may be another one now. See <see cref="Pick"/>.</summary>
    public event Action? Toggled;

    public bool IsCaption { get; set; }

    /// <param name="id">The number of the caption or comment, or empty if it has no translation.</param>
    public void Set(string id)
    {
        _id = id;
        Visibility = Show.WhenText(id);
        ShowState();
    }

    /// <summary>The translation if the user wants to see it, otherwise the original.</summary>
    public string Pick(string original) => _actions.TranslationOf(_id) ?? original;

    private void ShowState() =>
        Content = _waitsFor.Length > 0 && _waitsFor == _id ? "Translating\u2026" : _actions.TranslationOf(_id) is null ? "See translation" : "See original";
}
