using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.ObjectModel;

namespace TilawaWindows.Library;

/// <summary>Favorites keeps append-on-add storage and displays its manual order in reverse.</summary>
public static class CollectionOrder
{
    public static IReadOnlyList<T> Display<T>(IReadOnlyList<T> stored, bool favorites) => favorites ? stored.Reverse().ToArray() : stored;

    /// <summary>Resolve both identities against the latest storage snapshot, including when Favorites is reversed.</summary>
    public static (int From, int To)? Move<T>(IReadOnlyList<T> stored, T source, T target, Func<T, T, bool> same)
    {
        var from = -1;
        var to = -1;
        for (var i = 0; i < stored.Count; i++)
        {
            if (same(stored[i], source)) from = i;
            if (same(stored[i], target)) to = i;
        }
        return from >= 0 && to >= 0 && from != to ? (from, to) : null;
    }

    // Compare row identities. A drag can already have applied the move in the
    // view, while an edition change can replace every row at the same indices.
    internal static void UpdateRows<T>(ObservableCollection<T> rows, IReadOnlyList<T> next) where T : class
    {
        var first = 0;
        while (first < rows.Count && first < next.Count && rows[first] == next[first]) first++;
        var oldEnd = rows.Count;
        var newEnd = next.Count;
        while (oldEnd > first && newEnd > first && rows[oldEnd - 1] == next[newEnd - 1])
        {
            oldEnd--;
            newEnd--;
        }

        for (var i = first; i < Math.Min(oldEnd, newEnd); i++)
            if (rows[i] != next[i]) rows[i] = next[i];
        for (var i = oldEnd - 1; i >= newEnd; i--) rows.RemoveAt(i);
        for (var i = oldEnd; i < newEnd; i++) rows.Insert(i, next[i]);
    }
}
