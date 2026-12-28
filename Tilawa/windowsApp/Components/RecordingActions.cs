using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Platform;
using TilawaWindows.Playback;
using TilawaWindows.Shell;

namespace TilawaWindows.Components;

/// <summary>What can be done with one recording, wherever it is listed: its menu and the links in its byline.</summary>
public sealed record RecordingActions(Catalog Catalog, UserLibrary Library, NowPlaying NowPlaying, AppRouter Router, Downloads Downloads,
    Imports Imports, ListeningHistory History, Func<XamlRoot?> Root)
{
    /// <summary>Settings, where the storage limit and the network setting are.</summary>
    public void OpenStorage() => Router.Destination = Destination.Settings;

    /// <summary>"Reciter, riwayah · style": what tells a surah's row from the same surah in another recording, said aloud.</summary>
    public string Subject(Recording recording) =>
        $"{Catalog.ReciterName(recording)}, {Catalog.RiwayahShortName(recording)} · {Catalog.Edition(recording)?.RecordingName ?? recording.DisplayStyle}";

    /// <summary>An import's own place, with its row in view.</summary>
    public void ShowImport(ImportEntry import)
    {
        Imports.Reveal(import);
        Router.OpenRoot(Destination.Imports);
    }

    /// <summary>What a row's length is read from: a saved surah's own file, with no connection.</summary>
    public string? LengthUrl(Recording recording, string? url, bool playsSavedCopy = false) =>
        (playsSavedCopy || Downloads.IsSaved(recording.Key)) && Downloads.SavedFile(recording.Key) is { } file ? new Uri(file).AbsoluteUri : url;

    /// <param name="item">The row's own item, for a saved surah the catalog no longer lists.</param>
    public void Menu(IList<MenuFlyoutItemBase> items, Recording recording, Action? play,
        string? collectionId = null, bool queueInsertion = true, QueueItem? item = null)
    {
        item ??= Catalog.Item(recording);
        var reciter = Catalog.Reciter(recording);
        var edition = Catalog.Edition(recording);

        items.Add(V.Item(L.T("Play"), play));
        if (queueInsertion)
        {
            items.Add(V.Item(L.T("Play Next"), item == null ? null : () => NowPlaying.Enqueue(item, next: true)));
            items.Add(V.Item(L.T("Add to Queue"), item == null ? null : () => NowPlaying.Enqueue(item)));
        }
        items.Add(new MenuFlyoutSeparator());
        if (!recording.IsImport)
        {
            items.Add(V.Item(L.T("Go to Reciter"), reciter == null ? null : () => Router.OpenReciter(reciter)));
            items.Add(V.Item(L.T("Go to Recording"), edition == null ? null : () => Router.OpenRecording(edition, recording.ChapterId)));
            items.Add(new MenuFlyoutSeparator());
            DownloadControls.AddTo(items, this, recording);
            items.Add(new MenuFlyoutSeparator());
        }
        items.Add(V.Item(Library.IsFavorite(recording) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
            () => Library.ToggleFavorite(recording)));
        var collections = new MenuFlyoutSubItem { Text = L.T("Add to Collection") };
        foreach (var collection in Library.UserCollections)
        {
            var id = collection.Id;
            collections.Items.Add(V.Item(collection.Name, () => Library.Add(recording, id), !Library.Contains(recording, id)));
        }
        if (collections.Items.Count > 0) collections.Items.Add(new MenuFlyoutSeparator());
        collections.Items.Add(V.Item(L.T("New Collection…"), () => Router.NewCollection(recording)));
        items.Add(collections);
        if (collectionId != null && collectionId != Library.Favorites.Id)
        {
            items.Add(new MenuFlyoutSeparator());
            items.Add(V.Item(L.T("Remove from Collection"), () => Library.Remove(recording, collectionId)));
        }
        if (Catalog.Import(recording) is not { } import) return;
        // An import's own names, its place and its end, wherever it is listed.
        items.Add(new MenuFlyoutSeparator());
        items.Add(V.Item(L.T("Edit Details…"), () => Features.Imports.ImportDialogs.Edit(this, import)));
        items.Add(V.Item(L.T("Show in Imports"), () => ShowImport(import)));
        // Its file is gone: bring it back from the same video, or let the entry go.
        if (Imports.PlayableFile(import) == null)
            items.Add(V.Item(L.T("Reimport"), () => Features.Imports.ImportDialogs.Reimport(this, import), Imports.CanReimport(import)));
        items.Add(new MenuFlyoutSeparator());
        items.Add(V.Item(L.T("Delete from Library…"), () => Features.Imports.ImportDialogs.ConfirmDelete(this, import)));
    }

    /// <summary>Why a held recording can't play: it left the catalog, or an import's file is gone.</summary>
    public static string Unavailable(Recording recording) => recording.IsImport ? L.T("Unavailable · file missing") : L.T("Unavailable");

    /// <summary>The reciter's name when the catalog has no page for them; an import with none says what it is.</summary>
    private string PlainReciter(Recording recording) =>
        Catalog.ReciterName(recording) is { Length: > 0 } name ? name : recording.DisplayStyle;

    /// <summary>The reciter's name, linking to their page, with the Arabic name after it.</summary>
    public FrameworkElement ReciterName(Recording recording, double size = 11.5) =>
        Catalog.Reciter(recording) is { } reciter
            ? V.WithArabic(V.Link(reciter.DisplayName, () => Router.OpenReciter(reciter), size), reciter.SecondaryName, size + 1)
            : V.Secondary(PlainReciter(recording), size);

    /// <summary>
    /// "Reciter · Style", each linking to its page. In a narrow cell the reciter's name trims;
    /// a left-aligned grid sizes its star column to the content until space runs out.
    /// </summary>
    public Grid Byline(Recording recording, bool showsRiwayah = false, double size = 11.5, bool unavailable = false)
    {
        var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        void Place(FrameworkElement element, bool trims)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = trims ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            grid.Add(element.At(grid.ColumnDefinitions.Count - 1));
        }
        void Add(FrameworkElement part, bool trims = false)
        {
            if (grid.Children.Count > 0)
            {
                // A margin, not spaces: a TextBlock drops trailing whitespace.
                var dot = V.Secondary("·", size);
                dot.Margin = new Thickness(4, 0, 4, 0);
                Place(dot, false);
            }
            Place(part, trims);
        }
        if (unavailable) Add(V.Secondary(Unavailable(recording), size));
        // An import with no reciter has only its kind to show.
        if (Catalog.Reciter(recording) is { } reciter) Add(V.Link(reciter.DisplayName, () => Router.OpenReciter(reciter), size), trims: true);
        else if (Catalog.ReciterName(recording) is { Length: > 0 } name) Add(V.Secondary(name, size), trims: true);
        Add(Catalog.Edition(recording) is { } edition
            ? V.Link(edition.RecordingName, () => Router.OpenRecording(edition, recording.ChapterId), size)
            : V.Secondary(recording.DisplayStyle, size));
        if (showsRiwayah) Add(V.Secondary(Catalog.RiwayahShortName(recording), size));
        return grid;
    }
}
