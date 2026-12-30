using InstagramDesktop.App.Controls;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace InstagramDesktop.App.Models;

/// <summary>An entry in the sidebar.</summary>
/// <param name="Icon">A Segoe Fluent Icons glyph, or path data where that font has no match.</param>
/// <param name="WebTarget">What <c>WebSession.OpenAsync</c> opens for this, or null if it is not on instagram.com.</param>
/// <param name="Features">Capability keys reported by the integration service.</param>
public sealed record Destination(
    string Title, string Icon, string SelectedIcon, string Heading, string Description, string? WebTarget, params string[] Features)
{
    private const string Compass =
        "M12,1.5 A10.5,10.5 0 1 1 12,22.5 A10.5,10.5 0 1 1 12,1.5 Z M17.2,6.8 L14.1,14.1 L6.8,17.2 L9.9,9.9 Z";

    public static IReadOnlyList<Destination> All { get; } =
    [
        new("Home", "\uE80F", "\uEA8A", "Home",
            "Photos, videos and stories from people you follow will appear here.", "/", "home_feed", "stories", "interactions"),
        new("Search", "\uE721", "\uE721", "Search",
            "Look up people by name or username.", "/explore/search/", "search"),
        new("Explore", $"F0 {Compass} M12,3.2 A8.8,8.8 0 1 0 12,20.8 A8.8,8.8 0 1 0 12,3.2 Z", $"F0 {Compass}", "Explore",
            "Posts and videos picked for you will appear here.", "/explore/", "explore"),
        new("Reels", "\uE786", "\uE786", "Reels",
            "Short videos will play here, one after another.", "/reels/", "reels"),
        new("Messages", "\uE724", "\uE725", "Your messages",
            "Conversations, notes and calls with friends will appear here.", "/direct/inbox/", "messages", "notes", "calls"),
        new("Notifications", "\uEB51", "\uEB52", "Notifications",
            "Likes, comments and new followers will appear here.", "/notifications/", "notifications"),
        new("Create", "\uE710", "\uF8AA", "Create",
            "Share photos and videos.", InstagramPage.Create, "uploads"),
        new("Profile", "\uE77B", "\uEA8C", "Profile",
            "Your posts, highlights and followers will appear here.", InstagramPage.Profile, "profiles"),
    ];

    public static Destination Home => All[0];

    public static Destination Profile => All[^1];

    public static Destination Settings { get; } = new("Settings", "\uE713", "\uF8B0", "Settings", "", null);

    /// <summary>What stands for this tab in a theme that looks like an old Instagram. Search and the settings had the same icon as today.</summary>
    private string ClassicIcon => Title switch
    {
        "Home" => "\uEA8A",
        "Explore" => "\uE735",
        "Reels" => "\uE8B2",
        "Messages" => "\uE715",
        "Notifications" => "\uEB52",
        "Create" => "\uE722",
        "Profile" => "\uE779",
        _ => Icon,
    };

    public IconElement CreateIcon(bool selected)
    {
        var own = Look.Shapes.TabIcons.GetValueOrDefault(Title);
        if (Path.HasExtension(own))
        {
            if (App.Services.GetRequiredService<ThemeFiles>().PathOf(own) is { } picture)
            {
                return PictureIcons.Create(picture);
            }

            own = null;
        }

        var icon = own is not null
            ? ((char)Convert.ToInt32(own, 16)).ToString()
            : Look.Shapes.Icons switch
            {
                IconSet.Classic => ClassicIcon,
                IconSet.Filled => SelectedIcon,
                _ => selected ? SelectedIcon : Icon,
            };
        return icon.Length == 1
            ? new FontIcon { Glyph = icon, FontSize = 24 }
            : new PathIcon { Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), icon) };
    }
}
