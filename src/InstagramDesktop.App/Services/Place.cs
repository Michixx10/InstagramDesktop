using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>A place in a list on screen. What stands in it can change, while Windows would draw the whole row anew for another item.</summary>
public partial class Place<T>(T item) : ObservableObject
{
    [ObservableProperty]
    public partial T Item { get; set; } = item;
}

/// <summary>For XAML, which does not know the type above.</summary>
public sealed partial class ThreadPlace(ChatThread thread) : Place<ChatThread>(thread);

/// <inheritdoc cref="ThreadPlace" />
public sealed partial class RowPlace(ChatRow row) : Place<ChatRow>(row);
