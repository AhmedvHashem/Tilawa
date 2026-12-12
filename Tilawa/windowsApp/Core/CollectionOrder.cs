using System;
using System.Collections.Generic;
using System.Linq;

namespace TilawaWindows.Core;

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
}
