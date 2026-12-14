using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;

namespace TilawaWindows.Components;

/// <summary>Virtualized reciter cards using ItemsRepeater element recycling (~16–24 realized cards instead of 244).</summary>
public sealed partial class ReciterGrid : UserControl
{
    private readonly ReciterCardFactory _factory;
    private readonly ItemsRepeater _repeater;

    public ReciterGrid(Func<ReciterCard> createCard)
    {
        _factory = new ReciterCardFactory(createCard);
        _repeater = new ItemsRepeater
        {
            ItemTemplate = _factory,
            VerticalCacheLength = 0.5,
            Layout = new UniformGridLayout
            {
                MinItemWidth = 200,
                MinColumnSpacing = 16,
                MinRowSpacing = 16,
                ItemsStretch = UniformGridLayoutItemsStretch.Fill,
            },
        };
        Content = _repeater;
        IsTabStop = false;
    }

    public void Show(IReadOnlyList<ReciterItem> reciters, Func<ReciterItem, EditionItem?>? selection = null)
    {
        _factory.Selection = selection;
        _repeater.ItemsSource = reciters;
    }

    public void Refresh()
    {
        foreach (var card in _factory.ActiveCards) card.Refresh();
    }
}

internal sealed partial class ReciterCardFactory(Func<ReciterCard> createCard) : IElementFactory
{
    public Func<ReciterItem, EditionItem?>? Selection { get; set; }
    private readonly Stack<ReciterCard> _pool = [];

    public HashSet<ReciterCard> ActiveCards { get; } = [];

    public UIElement GetElement(ElementFactoryGetArgs args)
    {
        var card = _pool.Count > 0 ? _pool.Pop() : createCard();
        if (args.Data is ReciterItem reciter) card.Bind(reciter, Selection?.Invoke(reciter));
        ActiveCards.Add(card);
        return card;
    }

    public void RecycleElement(ElementFactoryRecycleArgs args)
    {
        if (args.Element is ReciterCard card)
        {
            ActiveCards.Remove(card);
            card.Reset();
            _pool.Push(card);
        }
    }
}
