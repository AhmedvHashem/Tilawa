using System;
using System.Collections.Generic;
using System.Globalization;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Platform;

namespace TilawaWindows.Features.Reciters;

/// <summary>Search can change on each keystroke. Resolve editions only when the chips change.</summary>
internal sealed class RecitersViewModel(
    Func<string?, string?, bool, Dictionary<(string, int), EditionItem>> resolve)
{
    private (int? Riwayah, string? Style, bool SyncOnly) _filters;
    private Dictionary<(string, int), EditionItem>? _selection;

    public EditionItem? SelectedEdition(ReciterItem reciter) =>
        _selection?.GetValueOrDefault((reciter.Provider, reciter.Id));

    public IReadOnlyList<ReciterItem> Filter(IReadOnlyList<ReciterItem> reciters, string query, int? riwayah, string? style, bool syncOnly)
    {
        var filters = (riwayah, style, syncOnly);
        if (_filters != filters)
        {
            _selection = riwayah == null && style == null && !syncOnly ? null
                : resolve(riwayah?.ToString(CultureInfo.InvariantCulture), style, syncOnly);
            _filters = filters;
        }
        var key = Text.SearchKey(query.Trim());
        if (key.Length == 0 && _selection == null) return reciters;

        var matches = new List<ReciterItem>(reciters.Count);
        foreach (var reciter in reciters)
        {
            if (_selection != null && SelectedEdition(reciter) == null) continue;
            if (key.Length == 0 || reciter.NameKey.MatchesKey(key) || reciter.ArabicKey.MatchesKey(key))
                matches.Add(reciter);
        }
        return matches;
    }
}
