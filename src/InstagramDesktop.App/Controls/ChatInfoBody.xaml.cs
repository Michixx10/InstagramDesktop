using System.ComponentModel;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>The people and settings of a conversation, for the side panel.</summary>
public sealed partial class ChatInfoBody : UserControl
{
    private readonly InboxFeed _inbox = App.Services.GetRequiredService<InboxFeed>();
    private readonly ChatFeed _chat;
    private bool _isUpdating;
    private string _people = "";

    public ChatInfoBody(ChatFeed chat)
    {
        _chat = chat;
        InitializeComponent();
        Update();
        Show.WhileLoaded(this, () => chat.PropertyChanged += OnChatChanged, () => chat.PropertyChanged -= OnChatChanged);
    }

    private ChatThread Thread => _chat.Thread;

    private void OnAvatarClick(object sender, RoutedEventArgs e) => _ = Show.Window.OpenFaceAsync(this, Thread.People[0].Username);

    private void OnChatChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChatFeed.Thread))
        {
            Update();
        }
    }

    private void Update()
    {
        _isUpdating = true;
        Avatar.Pictures = Thread.Avatars;
        AvatarButton.IsHitTestVisible = AvatarButton.IsTabStop = Thread is { IsGroup: false, People.Count: 1 };
        Title.Text = Thread.Title;
        Pin.IsOn = Thread.IsPinned;
        Mute.IsOn = Thread.IsMuted;
        GroupActions.Visibility = LeaveButton.Visibility = Show.When(Thread is { IsGroup: true, HasLeft: false });
        DeleteButton.Visibility = Show.Unless(Thread.HasLeft);
        LeftText.Visibility = Show.When(Thread.HasLeft);
        _isUpdating = false;

        // Every message brings the same people again, with new addresses for their pictures.
        var people = $"{Thread.IsGroup}|{Thread.IsAdmin}|{string.Concat(Thread.People.Select(person => $"{person with { Avatar = null }}{person.Avatar?.AbsolutePath}"))}";
        if (people == _people)
        {
            return;
        }

        _people = people;
        People.Children.Clear();
        foreach (var person in Thread.People)
        {
            var menu = new MenuFlyout();
            Add(menu, "View profile picture", () => _ = Show.Window.OpenFaceAsync(this, person.Username));
            Add(menu, "Set nickname", () => _ = SetNicknameAsync(person.Id, person.Username));
            if (Thread.IsGroup && Thread.IsAdmin)
            {
                Add(menu, "Remove from group", () => _ = RemoveAsync(person));
            }

            People.Children.Add(CreateRow(new PersonView { Person = person }, person.Username, menu));
        }

        var own = new MenuFlyout();
        Add(own, "Set nickname", () => _ = SetNicknameAsync(Thread.OwnNumber, "yourself"));
        People.Children.Add(CreateRow(new TextBlock { Text = "You", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }, "you", own));
    }

    private static Grid CreateRow(FrameworkElement body, string name, MenuFlyout menu)
    {
        var row = new Grid { MinHeight = 44, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } } };
        var more = new Button { Content = new FontIcon { FontSize = 16, Glyph = "\uE712" }, Flyout = menu, Style = (Style)Application.Current.Resources["IconButtonStyle"] };
        AutomationProperties.SetName(more, $"More for {name}");
        Grid.SetColumn(more, 1);
        row.Children.Add(body);
        row.Children.Add(more);
        return row;
    }

    private static void Add(MenuFlyout menu, string text, Action action)
    {
        var item = new MenuFlyoutItem { Text = text };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    private async Task SetNicknameAsync(string userId, string name)
    {
        if (await Show.AskTextAsync(this, $"Nickname for {name}", "Nickname", "", "Save") is { } nickname)
        {
            await _inbox.ChangeAsync(Thread, Thread, chats => chats.SetNicknameAsync(Thread, userId, nickname), "The nickname could not be saved.");
        }
    }

    private async Task RemoveAsync(Person person)
    {
        if (await Show.ConfirmAsync(this, $"Remove {person.Username}?", "They can no longer read or write in this group.", "Remove"))
        {
            await _inbox.ChangeAsync(
                Thread,
                Thread with { People = [.. Thread.People.Where(other => other.Id != person.Id)] },
                chats => chats.RemovePersonAsync(Thread, person.Id),
                "This person could not be removed.");
        }
    }

    private async void OnPinToggled(object sender, RoutedEventArgs e)
    {
        if (!_isUpdating && Pin.IsOn != Thread.IsPinned)
        {
            await _inbox.SetPinnedAsync(Thread, Pin.IsOn);
            Update();
        }
    }

    private void OnMuteToggled(object sender, RoutedEventArgs e)
    {
        if (!_isUpdating && Mute.IsOn != Thread.IsMuted)
        {
            var isOn = Mute.IsOn;
            _ = _inbox.ChangeAsync(Thread, Thread with { IsMuted = isOn }, chats => chats.SetMutedAsync(Thread, isOn), "This could not be changed.");
        }
    }

    private void OnMediaClick(object sender, RoutedEventArgs e) => Show.Window.OpenSide("Photos and videos", new ChatMediaBody(Thread));

    private void OnThemeClick(object sender, RoutedEventArgs e) => Show.Window.OpenSide("Theme", new ChatThemesBody(_chat));

    private async void OnRenameClick(object sender, RoutedEventArgs e)
    {
        if (await Show.AskTextAsync(this, "Change group name", "Group name", Thread.Title, "Save") is { Length: > 0 } title)
        {
            await _inbox.ChangeAsync(Thread, Thread with { Title = title }, chats => chats.RenameAsync(Thread, title), "The name could not be changed.");
        }
    }

    private void OnAddClick(object sender, RoutedEventArgs e) => Show.Window.OpenSide("Add people", new ShareBody("Add", people => _ = _inbox.ChangeAsync(
        Thread, Thread, chats => chats.AddPeopleAsync(Thread, people.Select(person => person.UserId).Where(id => id.Length > 0)), "They could not be added.")));

    private async void OnLeaveClick(object sender, RoutedEventArgs e)
    {
        if (await Show.ConfirmAsync(this, "Leave this group?", "You won't get its messages any more.", "Leave"))
        {
            Show.Window.CloseSide();
            await _inbox.LeaveAsync(Thread);
        }
    }

    private async void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (await Show.ConfirmAsync(this, "Delete this conversation?", "It goes away from your inbox. The others keep it.", "Delete"))
        {
            Show.Window.CloseSide();
            await _inbox.DeleteAsync(Thread);
        }
    }
}
