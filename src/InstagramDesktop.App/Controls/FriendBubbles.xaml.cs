using System.Numerics;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using VirtualKey = Windows.System.VirtualKey;

namespace InstagramDesktop.App.Controls;

/// <summary>
/// Round pictures of the people the user follows who liked or reposted something. Pressing one tells who it is.
/// The user's own repost stands there too. Pressing that one changes what it says.
/// </summary>
public sealed partial class FriendBubbles : UserControl
{
    private const int MostFaces = 4;
    private const int MostReactions = 3;
    private static readonly TimeSpan Stay = TimeSpan.FromSeconds(1);

    private readonly InstagramLists _lists = App.Services.GetRequiredService<InstagramLists>();
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private FeedPost? _shown;
    private FriendAction? _own;

    public FriendBubbles()
    {
        InitializeComponent();
        Box.MaxLength = PostActions.MostRepostLetters;
        Views.Show.WhileLoaded(this, () => { _actions.Changed += OnChanged; ShowOwn(); }, () => _actions.Changed -= OnChanged);
    }

    /// <summary>What this belongs to. Who did something with it follows with <see cref="ShowAsync"/>.</summary>
    public FeedPost? Post
    {
        get;
        set
        {
            field = value;
            _shown = null;
            ShowFriends([]);
            ShowOwn();
        }
    }

    /// <summary>Shows who did something with the post, once it has stayed on screen for a moment.</summary>
    public async Task ShowAsync(Func<bool> isStillThere)
    {
        // A post that is only passed by is not worth a question to Instagram.
        var post = Post;
        await Task.Delay(Stay);
        if (post is null || post != Post || _shown == post || !isStillThere())
        {
            return;
        }

        var actions = await _lists.FriendActionsAsync(post);
        if (actions.FirstOrDefault(action => action.Person.Username == _actions.OwnUsername && action.Id.Length > 0) is { } own)
        {
            _actions.Remember(post, own);
        }

        if (post == Post && _shown != post && isStillThere())
        {
            _shown = post;
            ShowFriends(actions);
        }
    }

    private void ShowOwn()
    {
        var own = Post is null ? null : _actions.RepostOf(Post);
        if (own == _own)
        {
            return;
        }

        var before = _own;
        _own = own;
        Own.Visibility = Views.Show.WhenSet(own);
        ShowIfAny();
        if (own is null)
        {
            OwnCard.Hide();
            return;
        }

        OwnFace.Child = Badged(own.Person, 40, Icon(own.Kind, 11, isOnPicture: true));
        OwnWords.Text = own.Words.Length > 0 ? own.Words : Box.PlaceholderText;
        OwnWords.Opacity = own.Words.Length > 0 ? 1 : 0.7;

        // Only here, so words that are not saved yet survive when the card closes, such as after a look at another window.
        if (before?.Id != own.Id || before.Words != own.Words)
        {
            Box.Text = own.Words;
            Box.SelectionStart = own.Words.Length;
            ShowLetters();
        }

        ShowReactions(own.Reactions);
        AutomationProperties.SetName(
            Own,
            (own.Words.Length > 0 ? $"Your repost: {own.Words}" : "Your repost. Add a comment") + (own.Reactions.Count > 0 ? $". Reactions: {own.Reactions.Count}" : ""));
        if (before is null)
        {
            Motion.Enter(Own, from: new Vector3(0, 16, 0));
        }
    }

    private void ShowReactions(IReadOnlyList<RepostReaction> reactions)
    {
        Reactions.Children.Clear();
        Reactors.Children.Clear();
        ReactorsArea.Visibility = Views.Show.WhenAny(reactions.Count);
        foreach (var reaction in reactions.Take(MostReactions))
        {
            Reactions.Children.Add(Badged(reaction.Person, 26, Sign(reaction, 8)));
        }

        if (reactions.Count > MostReactions)
        {
            Reactions.Children.Add(new Border
            {
                Height = 26,
                Padding = new Thickness(7, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Background = Brush("IgSolidOverlayBrush"),
                CornerRadius = new CornerRadius(13),
                Child = new TextBlock { Text = $"+{reactions.Count - MostReactions}", FontSize = 12, Foreground = Brush("IgOverlayTextBrush"), VerticalAlignment = VerticalAlignment.Center },
            });
        }

        foreach (var reaction in reactions)
        {
            var row = PersonRow(Badged(reaction.Person, 40, Sign(reaction, 11)), reaction.Person.Username, reaction.Text);
            AutomationProperties.SetName(row, $"{reaction.Person.Username}: {reaction.Text} {reaction.Emoji}");
            row.Click += (_, _) =>
            {
                OwnCard.Hide();
                Views.Show.Window.Open(reaction.Person.Path);
            };
            Reactors.Children.Add(row);
        }
    }

    /// <summary>One person in a small card: the picture, the name and what they did.</summary>
    internal static Button PersonRow(FrameworkElement picture, string name, string details) => new()
    {
        Content = PersonCard(picture, name, details),
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Left,
        Style = (Style)Application.Current.Resources["PlainButtonStyle"],
    };

    private static StackPanel PersonCard(FrameworkElement picture, string name, string details)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Line(name, isStrong: true) } };
        if (details.Length > 0)
        {
            words.Children.Add(Line(details, isStrong: false));
        }

        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { picture, words } };
    }

    private static FrameworkElement Sign(RepostReaction reaction, double size) =>
        reaction.Emoji.Length == 0 ? Icon(FriendActionKind.Reposted, size, isOnPicture: true) : Emoji(reaction.Emoji, size);

    internal static TextBlock Emoji(string emoji, double size) => new()
    {
        Text = emoji,
        FontFamily = new FontFamily("Segoe UI Emoji"),
        FontSize = size,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private void ShowIfAny() => Visibility = Views.Show.When(_own is not null || Faces.Children.Count > 0);

    private void ShowFriends(IReadOnlyList<FriendAction> actions)
    {
        var people = FriendAction.ByPerson(actions.Where(action => action.Person.Username != _actions.OwnUsername));
        Faces.Children.Clear();
        Words.Visibility = Visibility.Collapsed;
        if (people.Count == 0)
        {
            ShowIfAny();
            return;
        }

        Views.Show.Text(WordsText, people[0][0].Words);
        Words.Visibility = WordsText.Visibility;

        // The last place says how many more there are.
        var faces = people.Count > MostFaces ? MostFaces - 1 : people.Count;
        foreach (var did in people.Take(faces))
        {
            Faces.Children.Add(Face(Post!, did));
        }

        if (people.Count > faces)
        {
            Faces.Children.Add(More(people, people.Count - faces));
        }

        ShowIfAny();
        Motion.Enter(Words, from: new Vector3(0, 12, 0));
        for (var i = 0; i < Faces.Children.Count; i++)
        {
            Motion.Enter(Faces.Children[i], from: new Vector3(0, 16, 0), delay: TimeSpan.FromMilliseconds(i * 50));
        }
    }

    /// <summary>The picture of whoever did it, with a small sign for what it was.</summary>
    internal static Grid Badged(Person person, int size, FrameworkElement sign)
    {
        var picture = Picture(person, size);
        picture.HorizontalAlignment = HorizontalAlignment.Left;
        picture.VerticalAlignment = VerticalAlignment.Top;
        var badge = new Border
        {
            Width = size / 2,
            Height = size / 2,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Background = Brush("IgSolidOverlayBrush"),
            CornerRadius = new CornerRadius(size / 4.0),
            Child = sign,
        };
        return new Grid { Width = size * 1.15, Height = size * 1.15, Children = { picture, badge } };
    }

    private static Button Face(FeedPost post, IReadOnlyList<FriendAction> did)
    {
        var button = new Button
        {
            Content = Badged(did[0].Person, 40, Icon(did[0].Kind, 11, isOnPicture: true)),
            Style = (Style)Application.Current.Resources["PlainButtonStyle"],
        };
        var flyout = new Flyout { Placement = FlyoutPlacementMode.TopEdgeAlignedLeft };
        flyout.Content = Card(post, did, flyout);
        button.Flyout = flyout;
        AutomationProperties.SetName(button, $"{did[0].Person.Username}: {Summary(did)}");
        return button;
    }

    private static StackPanel Card(FeedPost post, IReadOnlyList<FriendAction> did, Flyout flyout)
    {
        var person = did[0].Person;
        var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { Line(person.Username, isStrong: true) } };
        if (person.IsVerified)
        {
            name.Children.Add(new VerifiedMark { VerticalAlignment = VerticalAlignment.Center });
        }

        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name } };
        if (person.FullName.Length > 0)
        {
            names.Children.Add(Line(person.FullName, isStrong: false));
        }

        var card = new StackPanel
        {
            MinWidth = 200,
            MaxWidth = 280,
            Spacing = 12,
            Children = { new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { Picture(person, 48), names } } },
        };
        foreach (var action in did)
        {
            card.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { Icon(action.Kind, 14, isOnPicture: false), Line(action.Text, isStrong: false) },
            });
            if (action.Words.Length > 0)
            {
                card.Children.Add(new TextBlock { Text = action.Words, IsTextSelectionEnabled = true, TextAlignment = TextAlignment.DetectFromContent, TextWrapping = TextWrapping.Wrap });
            }
        }

        // One box for each person, even if they did several things. A repost comes first, because Instagram can tell them what the answer is about.
        var canAnswer = did[0] is { Kind: FriendActionKind.Reposted, Id.Length: > 0 } || post.CanShare;
        if (canAnswer)
        {
            var answer = new FriendAnswer(post, did[0]);
            answer.Sent += flyout.Hide;
            card.Children.Add(answer);
            card.MinWidth = card.MaxWidth;
        }

        var open = new Button
        {
            Content = "View profile",
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        if (!canAnswer)
        {
            open.Style = (Style)Application.Current.Resources["PrimaryButtonStyle"];
        }

        open.Click += (_, _) =>
        {
            flyout.Hide();
            Views.Show.Window.Open(person.Path);
        };
        card.Children.Add(open);
        return card;
    }

    private static Button More(IReadOnlyList<IReadOnlyList<FriendAction>> people, int hidden)
    {
        var button = new Button
        {
            Width = 40,
            Height = 40,
            Background = Brush("IgSolidOverlayBrush"),
            Content = $"+{hidden}",
            CornerRadius = new CornerRadius(20),
            Style = (Style)Application.Current.Resources["OverlayButtonStyle"],
            VerticalAlignment = VerticalAlignment.Top,
        };
        AutomationProperties.SetName(button, $"{hidden} more people you follow");
        button.Click += (_, _) =>
        {
            Person[] all = [.. people.Select(did => did[0].Person with { Note = Summary(did) })];
            Views.Show.Window.OpenSide("People you follow", new PeopleBody(new PagedList<Person>(_ => Task.FromResult(new Batch<Person>(all, null)), person => person.Id)));
        };
        return button;
    }

    private static string Summary(IReadOnlyList<FriendAction> did) =>
        string.Join(", ", did.Select(action => action.Words.Length > 0 ? $"{action.Text}: {action.Words}" : action.Text));

    internal static Border Picture(Person person, int size)
    {
        var picture = new Border
        {
            Width = size,
            Height = size,
            Background = Brush("IgHoverBrush"),
            BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.White),
            BorderThickness = new Thickness(size is > 40 or < 20 ? 0 : 1.5),
            Child = new Image { Source = Views.Show.SmallPicture(person.Avatar, size), Stretch = Stretch.UniformToFill },
        };
        Look.SetIsPicture(picture, true);
        return picture;
    }

    private static FontIcon Icon(FriendActionKind kind, double size, bool isOnPicture)
    {
        var icon = new FontIcon
        {
            FontSize = size,
            Glyph = kind switch { FriendActionKind.Reposted => "\uE8EE", FriendActionKind.Commented => "\uE90A", _ => "\uEB52" },
        };
        if (isOnPicture || kind == FriendActionKind.Liked)
        {
            icon.Foreground = Brush(kind == FriendActionKind.Liked ? "IgLikedBrush" : "IgOverlayTextBrush");
        }

        return icon;
    }

    private static TextBlock Line(string text, bool isStrong) => new()
    {
        Text = text,
        TextTrimming = TextTrimming.CharacterEllipsis,
        Style = isStrong ? null : (Style)Application.Current.Resources["SecondaryTextStyle"],
        FontWeight = isStrong ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
    };

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];

    private bool CanSave => _own is not null && Box.Text.Trim() != _own.Words;

    private async Task SaveAsync()
    {
        if (!CanSave || !SaveButton.IsEnabled)
        {
            return;
        }

        // The card stays open until Instagram has it, so the words are not lost if that fails.
        SaveButton.IsEnabled = Box.IsEnabled = false;
        var isSaved = await _actions.SayWithRepostAsync(Post!, Box.Text.Trim());
        Box.IsEnabled = true;
        SaveButton.IsEnabled = CanSave;
        if (isSaved)
        {
            OwnCard.Hide();
        }
    }

    private void OnChanged(string id)
    {
        if (Post?.Id == id)
        {
            ShowOwn();
        }
    }

    private void ShowLetters()
    {
        SaveButton.IsEnabled = CanSave;
        Letters.Text = $"{Box.Text.Length}/{PostActions.MostRepostLetters}";
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e) => ShowLetters();

    private void OnBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            _ = SaveAsync();
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => _ = SaveAsync();

    private void OnRemoveClick(object sender, RoutedEventArgs e) => _actions.ToggleRepost(Post!);

    private void OnWordsTapped(object sender, TappedRoutedEventArgs e) => ((Button)Faces.Children[0]).Flyout.ShowAt((FrameworkElement)Faces.Children[0]);
}
