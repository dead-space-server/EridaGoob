// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Erida.Construction.UI;

public sealed class EridaConstructionRecipeGrid : Container
{
    private const int Gap = 4;
    private const int TileWidth = 124;

    private readonly Dictionary<int, Control> _cards = new();
    private readonly List<float> _rowTops = new();
    private readonly List<float> _rowHeights = new();
    private int _itemCount;
    private int _columns;
    private int _firstCard;
    private int _endCard;
    private float _cellWidth;
    private float _contentHeight;
    private float _measuredWidth = -1;
    private float _measuredScale;
    private float _viewportTop;
    private float _viewportHeight;

    internal Func<int, float, float>? MeasureCard { get; set; }
    internal Func<int, Control>? CreateCard { get; set; }

    internal bool Tiled
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
            SetItemCount(_itemCount);
        }
    }

    internal void SetItemCount(int count)
    {
        RemoveCardsOutside(0, 0);
        _itemCount = count;
        _measuredWidth = -1;
        InvalidateMeasure();
    }

    internal void RemeasureRows()
    {
        _measuredWidth = -1;
        InvalidateMeasure();
    }

    internal Control? GetCard(int index) => _cards.GetValueOrDefault(index);

    internal void SetViewport(float offset, float height)
    {
        if (_viewportTop == offset && _viewportHeight == height)
            return;

        _viewportTop = offset;
        _viewportHeight = height;
        if (height <= 0)
            RemoveCardsOutside(0, 0);

        InvalidateArrange();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var width = float.IsFinite(availableSize.X) ? availableSize.X : TileWidth;
        MeasureRows(width);
        return new Vector2(width, _contentHeight);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        MeasureRows(finalSize.X);
        ArrangeVisibleCards();
        return finalSize;
    }

    private void MeasureRows(float width)
    {
        if (_measuredWidth == width && _measuredScale == UIScale)
            return;

        _measuredWidth = width;
        _measuredScale = UIScale;
        _columns = Tiled ? Math.Max(1, (int) ((width + Gap) / (TileWidth + Gap))) : 1;
        _cellWidth = Math.Max(0, (width - Gap * (_columns - 1)) / _columns);
        _rowTops.Clear();
        _rowHeights.Clear();
        var top = 0f;
        for (var index = 0; index < _itemCount;)
        {
            var end = Math.Min(index + _columns, _itemCount);
            var height = 0f;
            for (; index < end; index++)
                height = Math.Max(height, MeasureCard!(index, _cellWidth));

            _rowTops.Add(top);
            _rowHeights.Add(height);
            top += height + Gap;
        }

        _contentHeight = Math.Max(0, top - Gap);
    }

    private void ArrangeVisibleCards()
    {
        if (_rowTops.Count == 0 || _viewportHeight <= 0)
        {
            RemoveCardsOutside(0, 0);
            return;
        }

        var firstRow = _rowTops.BinarySearch(_viewportTop);
        if (firstRow < 0)
            firstRow = Math.Max(0, ~firstRow - 1);
        if (_rowTops[firstRow] + _rowHeights[firstRow] <= _viewportTop)
            firstRow++;

        var bottom = _viewportTop + _viewportHeight;
        var endRow = firstRow;
        while (endRow < _rowTops.Count && _rowTops[endRow] < bottom)
            endRow++;

        var firstCard = Math.Min(firstRow * _columns, _itemCount);
        var endCard = Math.Min(endRow * _columns, _itemCount);
        RemoveCardsOutside(firstCard, endCard);

        var constraint = new Vector2(_cellWidth, float.PositiveInfinity);
        for (var index = firstCard; index < endCard; index++)
        {
            if (!_cards.TryGetValue(index, out var card))
            {
                card = CreateCard!(index);
                _cards.Add(index, card);
                AddChild(card);
            }

            var row = index / _columns;
            var x = index % _columns * (_cellWidth + Gap);
            card.Measure(constraint);
            card.Arrange(UIBox2.FromDimensions(x, _rowTops[row], _cellWidth, _rowHeights[row]));
        }
    }

    private void RemoveCardsOutside(int first, int end)
    {
        for (var index = _firstCard; index < _endCard; index++)
        {
            if (index >= first && index < end)
                continue;

            if (_cards.Remove(index, out var card))
                RemoveChild(card);
        }

        _firstCard = first;
        _endCard = end;
    }
}
