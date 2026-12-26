using System.Collections.ObjectModel;

namespace InstagramDesktop.App.Services;

internal static class Merging
{
    /// <summary>Makes a list on screen equal to a new one with as few changes as possible, so it neither blinks nor jumps.</summary>
    /// <param name="key">What tells two items apart.</param>
    /// <param name="look">What the user sees of an item. An item is only replaced if this changed.</param>
    public static void MergeInto<T>(this IReadOnlyList<T> wanted, ObservableCollection<T> shown, Func<T, string> key, Func<T, string> look)
    {
        var keys = wanted.Select(key).ToHashSet();
        for (var i = shown.Count - 1; i >= 0; i--)
        {
            if (!keys.Contains(key(shown[i])))
            {
                shown.RemoveAt(i);
            }
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            var at = i;
            while (at < shown.Count && key(shown[at]) != key(wanted[i]))
            {
                at++;
            }

            if (at >= shown.Count)
            {
                shown.Insert(i, wanted[i]);
                continue;
            }

            if (at != i)
            {
                shown.Move(at, i);
            }

            if (look(shown[i]) != look(wanted[i]))
            {
                shown[i] = wanted[i];
            }
        }
    }
}
