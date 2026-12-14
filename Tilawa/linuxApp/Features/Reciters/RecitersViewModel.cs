namespace Tilawa.Linux;

/// <summary>Resolve one edition per card for Open and Play. Search reuses the active selection.</summary>
internal sealed class RecitersViewModel(
    Func<string?, string?, bool, Dictionary<CatalogKey, EditionInfo>> resolve)
{
    private (string? Riwayah, string? Style, bool SyncOnly) applied;
    private Dictionary<CatalogKey, EditionInfo>? selection;

    public string? Riwayah { get; set; }
    public string? Style { get; set; }
    public bool SyncOnly { get; set; }
    public bool IsFiltering => Riwayah != null || Style != null || SyncOnly;

    public void Clear() => (Riwayah, Style, SyncOnly) = (null, null, false);
    public void Invalidate() => selection = null;

    public EditionInfo? SelectedEdition(CatalogKey key) => selection?.GetValueOrDefault(key);

    public IEnumerable<ReciterInfo> Filter(IEnumerable<ReciterInfo> reciters, string queryKey)
    {
        var filters = (Riwayah, Style, SyncOnly);
        if (!IsFiltering) selection = null;
        else if (selection == null || filters != applied)
        {
            selection = resolve(Riwayah, Style, SyncOnly);
            applied = filters;
        }
        foreach (var reciter in reciters)
        {
            if (selection != null && !selection.ContainsKey(reciter.Key)) continue;
            if (Text.MatchesPrecomputed(queryKey, reciter.NameKey, reciter.ArabicKey)) yield return reciter;
        }
    }
}
