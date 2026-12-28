using System.Collections.ObjectModel;

namespace InstagramDesktop.App.Services;

internal static class Merging
{
    /// <summary>Makes a list on screen equal to a new one with as few changes as possible, so it neither blinks nor jumps.</summary>
    /// <param name="key">What tells two items apart.</param>
    /// <param name="look">What the user sees of an item. An item is only replaced if this changed.</param>
    public static void MergeInto<T>(this IReadOnlyList<T> wanted, ObservableCollection<T> shown, Func<T, string> key, Func<T, string> look) =>
        Merge(wanted, shown, item => item, item => item, (i, item) => shown[i] = item, key, look);

    /// <summary>The same for a list of places. A changed item stays in its row, so its pictures and buttons stay too.</summary>
    public static void MergeInto<T, TPlace>(this IReadOnlyList<T> wanted, ObservableCollection<TPlace> shown, Func<T, TPlace> create, Func<T, string> key, Func<T, string> look)
        where TPlace : Place<T> =>
        Merge(wanted, shown, create, place => place.Item, (i, item) => shown[i].Item = item, key, look);

    private static void Merge<T, TShown>(
        IReadOnlyList<T> wanted, ObservableCollection<TShown> shown, Func<T, TShown> create, Func<TShown, T> read, Action<int, T> change, Func<T, string> key, Func<T, string> look)
    {
        var keys = wanted.Select(key).ToHashSet();
        for (var i = shown.Count - 1; i >= 0; i--)
        {
            if (!keys.Contains(key(read(shown[i]))))
            {
                shown.RemoveAt(i);
            }
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            var at = i;
            while (at < shown.Count && key(read(shown[at])) != key(wanted[i]))
            {
                at++;
            }

            if (at >= shown.Count)
            {
                shown.Insert(i, create(wanted[i]));
                continue;
            }

            if (at != i)
            {
                // Windows draws the whole list anew for a move, but not for these two.
                var moved = shown[at];
                shown.RemoveAt(at);
                shown.Insert(i, moved);
            }

            if (look(read(shown[i])) != look(wanted[i]))
            {
                change(i, wanted[i]);
            }
        }
    }
}
