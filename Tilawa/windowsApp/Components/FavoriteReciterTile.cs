using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.ApplicationModel.DataTransfer;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Platform;

namespace TilawaWindows.Components;

/// <summary>A favorite reciter's card, shown in Favorites and on Home.</summary>
public static class FavoriteReciterTile
{
    /// <summary>A favorite reciter: opens their page, and the star removes them. One that left the catalog keeps its saved name.</summary>
    public static FrameworkElement Create(FavoriteReciterInfo favorite, RecordingActions actions)
    {
        var catalog = actions.Catalog;
        var reciter = catalog.Reciter(favorite);
        var name = reciter?.DisplayName ?? favorite.DisplayName;
        var text = V.VStack(3, V.Text(name, 13, semibold: true));
        if (reciter != null)
        {
            if (reciter.SecondaryName != null) text.Children.Add(V.Arabic(reciter.SecondaryName, 13));
            text.Children.Add(V.Secondary(catalog.Styles(reciter), 11));
        }
        else
        {
            text.Children.Add(V.Secondary(L.T("Unavailable"), 11));
        }
        text.VerticalAlignment = VerticalAlignment.Center;
        var artwork = reciter?.ArtworkName ?? favorite.TileArtwork;
        var content = V.Columns(12, 48, "*");
        content.Add(V.ReciterTile(artwork, 20, 48, 8).At(0), text.At(1));
        content.Margin = new Thickness(0, 0, 36, 0);

        var card = new Button { Style = V.Style("CardButton"), Padding = new Thickness(10), Content = content, IsEnabled = reciter != null };
        card.Named(reciter == null ? L.F("{0}, unavailable", name) : reciter.SecondaryName == null ? name : $"{name}, {reciter.SecondaryName}");
        if (reciter != null) card.Click += (_, _) => actions.Router.OpenReciter(reciter);
        var star = V.IconButton(Glyph.Star, L.T("Remove from Favorites"), () => actions.Library.RemoveFavoriteReciter(favorite), 28, 12);
        ((FontIcon)star.Content).Style = V.Style("AccentIcon");
        AutomationProperties.SetName(star, L.F("Remove {0} from Favorites", name));
        star.HorizontalAlignment = HorizontalAlignment.Right;
        star.Margin = new Thickness(0, 0, 8, 0);
        var tile = new Grid();
        tile.Add(card, star);
        return tile;
    }
}
