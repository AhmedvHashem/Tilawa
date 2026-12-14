using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.System;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;

namespace TilawaWindows.Components;

/// <summary>Contract implemented by recycled template roots inside <see cref="VirtualListView"/>.</summary>
public interface IVirtualRow
{
    bool ShowsDivider { set; }
    void Activate(ListViewItem container);
    void SetSelected(bool selected);
}

/// <summary>Lightweight recycled ListViewItem container whose ContentTemplateRoot is an <see cref="IVirtualRow"/>.</summary>
public sealed partial class VirtualRowContainer : ListViewItem
{
    private readonly Action _togglePlay;

    public VirtualRowContainer(string style, Action togglePlay)
    {
        _togglePlay = togglePlay;
        Style = V.Style(style);
        DoubleTapped += (_, e) =>
        {
            if (V.IsInsideButton(e.OriginalSource, this)) return;
            e.Handled = true;
            Activate();
        };
        RegisterPropertyChangedCallback(IsSelectedProperty, (_, _) =>
        {
            if (ContentTemplateRoot is IVirtualRow row) row.SetSelected(IsSelected);
        });
    }

    public void Activate()
    {
        if (ContentTemplateRoot is IVirtualRow row) row.Activate(this);
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Space)
        {
            e.Handled = true;
            _togglePlay();
            return;
        }
        base.OnKeyDown(e);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new VirtualRowPeer(this);

    private sealed partial class VirtualRowPeer(VirtualRowContainer owner) : ListViewItemAutomationPeer(owner), IInvokeProvider
    {
        protected override object GetPatternCore(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Invoke ? this : base.GetPatternCore(patternInterface);

        public void Invoke() => owner.Activate();
    }
}

/// <summary>
/// A natively virtualized ListView using a compiled DataTemplate and ContainerContentChanging.
/// Only visible + 1-viewport cached containers exist in memory regardless of item count.
/// </summary>
public sealed partial class VirtualListView : ListView
{
    private readonly string _containerStyle;
    private readonly Action<ListViewItem, UIElement, object, bool> _prepare;
    private readonly Action<UIElement> _clear;
    private readonly Action _togglePlay;

    /// <summary><paramref name="togglePlay"/> answers Space on a row, which would otherwise select it.</summary>
    public VirtualListView(
        string name,
        string itemTemplateKey,
        string containerStyle,
        Action<ListViewItem, UIElement, object, bool> prepare,
        Action<UIElement> clear,
        Action togglePlay,
        bool reorderable = false)
    {
        _togglePlay = togglePlay;
        _containerStyle = containerStyle;
        _prepare = prepare;
        _clear = clear;
        SelectionMode = ListViewSelectionMode.Single;
        CanDragItems = reorderable;
        CanReorderItems = reorderable;
        AllowDrop = reorderable;
        ItemTemplate = (DataTemplate)Application.Current.Resources[itemTemplateKey];
        if (Application.Current.Resources.TryGetValue("CompactVirtualStackPanel", out var panel) && panel is ItemsPanelTemplate template)
            ItemsPanel = template;
        ContainerContentChanging += OnContainerContentChanging;
        KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter && V.Ancestor<VirtualRowContainer>(e.OriginalSource as DependencyObject) is { } container)
            {
                container.Activate();
                e.Handled = true;
            }
        };
        AutomationProperties.SetName(this, name);
    }

    public HashSet<UIElement> RealizedRows { get; } = [];

    // Keep the header and the scroll viewer mounted. Replacing ItemsSource or
    // clearing it first makes WinUI go back to the top even for a single edit.
    public void UpdateRows(ObservableCollection<SurahRowModel> rows, IReadOnlyList<SurahRowModel> next)
    {
        var selected = SelectedItem as SurahRowModel;
        CollectionOrder.UpdateRows(rows, next);
        if (selected != null && SelectedItem != selected && rows.Contains(selected)) SelectedItem = selected;
        RefreshDividers();
    }

    public void KeepScrollPosition(Action change)
    {
        var scroll = VisualTreeHelper.GetChildrenCount(this) > 0
            ? ((FrameworkElement)VisualTreeHelper.GetChild(this, 0)).FindName("ScrollViewer") as ScrollViewer
            : null;
        var offset = scroll?.VerticalOffset ?? 0;
        change();
        if (scroll == null || offset == 0) return;
        UpdateLayout();
        var target = Math.Min(offset, scroll.ScrollableHeight);
        if (Math.Abs(scroll.VerticalOffset - target) > 0.5)
            scroll.ChangeView(null, target, null, disableAnimation: true);
    }

    protected override DependencyObject GetContainerForItemOverride() => new VirtualRowContainer(_containerStyle, _togglePlay);

    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.ItemContainer is not ListViewItem container) return;
        if (args.InRecycleQueue)
        {
            if (container.ContentTemplateRoot is { } recycled)
            {
                RealizedRows.Remove(recycled);
                _clear(recycled);
            }
            return;
        }
        if (container.ContentTemplateRoot is not { } root || args.Item == null) return;
        var count = Items?.Count ?? 0;
        var showsDivider = args.ItemIndex < 0 || args.ItemIndex < count - 1;
        _prepare(container, root, args.Item, showsDivider);
        SetCardEdges(container, args.ItemIndex == 0, !showsDivider);
        RealizedRows.Add(root);
        args.Handled = true;
    }

    public void RefreshDividers()
    {
        var count = Items?.Count ?? 0;
        for (var i = 0; i < count; i++)
        {
            if (ContainerFromIndex(i) is ListViewItem { ContentTemplateRoot: IVirtualRow row } container)
            {
                row.ShowsDivider = i < count - 1;
                SetCardEdges(container, i == 0, i == count - 1);
            }
        }
    }

    /// <summary>
    /// Draw both ends on the rows themselves so recycling, filtering and reordering move the corners too.
    /// </summary>
    private void SetCardEdges(ListViewItem container, bool first, bool last)
    {
        if (_containerStyle != "CardRowItem") return;
        container.BorderThickness = new Thickness(1, first ? 1 : 0, 1, last ? 1 : 0);
        container.CornerRadius = new CornerRadius(first ? 8 : 0, first ? 8 : 0, last ? 8 : 0, last ? 8 : 0);
    }
}
