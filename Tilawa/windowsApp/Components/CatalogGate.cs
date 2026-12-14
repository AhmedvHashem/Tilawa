using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;

namespace TilawaWindows.Components;

/// <summary>Shows a page's content once the catalog has loaded, and its loading and failure states until then.</summary>
public sealed partial class CatalogGate : ContentControl
{
    private readonly Catalog _catalog;
    private readonly Func<UIElement> _content;
    private UIElement? _built;
    private bool _wasLoading;

    public CatalogGate(Catalog catalog, Func<UIElement> content)
    {
        _catalog = catalog;
        _content = content;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        IsTabStop = false;
        Update();
    }

    public void Update()
    {
        var catalog = _catalog;
        if (catalog.IsLoaded)
        {
            Content = _built ??= _content();
            if (_wasLoading)
            {
                _wasLoading = false;
                var message = catalog.Reciters.Count == 0
                    ? L.T("Catalogue loaded with no reciters.")
                    : L.N(catalog.Reciters.Count, "{0} reciter loaded.", "{0} reciters loaded.")
;
                FrameworkElementAutomationPeer.FromElement(this)?.RaiseNotificationEvent(
                    AutomationNotificationKind.ActionCompleted,
                    AutomationNotificationProcessing.MostRecent,
                    message,
                    "CatalogLoaded");
            }
        }
        else if (catalog.Failure != null)
        {
            _wasLoading = false;
            Content = V.StateMessage(Glyph.Warning, L.T("Couldn't reach the catalogue"), L.T("Check your connection and try again."),
                L.T("Try Again"), () => _ = catalog.LoadAsync());
        }
        else
        {
            _wasLoading = true;
            Content = V.Loading(L.T("Loading reciters"));
        }
    }
}
