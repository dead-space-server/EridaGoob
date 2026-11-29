// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Erida.Access.UI;

public sealed class EridaIdCardAccessLayout : Container
{
    private const float MinimumColumnWidth = 208;
    private const float Gap = 5;
    private const int MaximumColumns = 8;

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var width = float.IsFinite(availableSize.X) ? availableSize.X : MinimumColumnWidth;
        return new Vector2(width, Layout(width, arrange: false));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        Layout(finalSize.X, arrange: true);
        return finalSize;
    }

    private float Layout(float width, bool arrange)
    {
        var columns = (int) Math.Clamp(MathF.Floor((width + Gap) / (MinimumColumnWidth + Gap)), 1, MaximumColumns);
        var columnWidth = MathF.Max(0, (width - Gap * (columns - 1)) / columns);
        var columnOffsets = new float[columns];
        var totalHeight = 0f;

        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;

            var column = 0;
            for (var i = 1; i < columns; i++)
            {
                if (columnOffsets[i] < columnOffsets[column])
                    column = i;
            }

            child.Measure(new Vector2(columnWidth, float.PositiveInfinity));
            var top = columnOffsets[column];
            var height = child.DesiredSize.Y;
            if (arrange)
                child.Arrange(UIBox2.FromDimensions(column * (columnWidth + Gap), top, columnWidth, height));

            var bottom = top + height;
            columnOffsets[column] = bottom + Gap;
            totalHeight = MathF.Max(totalHeight, bottom);
        }

        return totalHeight;
    }
}
