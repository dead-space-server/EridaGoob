// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Erida.Construction.UI;

public sealed class EridaConstructionRecipeGrid : Container
{
    private const int Gap = 4;
    private const int TileWidth = 124;

    internal bool Tiled
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
            InvalidateMeasure();
        }
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var width = float.IsFinite(availableSize.X) ? availableSize.X : TileWidth;
        return new Vector2(width, LayoutRows(width, arrange: false));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        LayoutRows(finalSize.X, arrange: true);
        // Keep short lists at the top.
        return finalSize;
    }

    private float LayoutRows(float width, bool arrange)
    {
        var columns = Tiled ? Math.Max(1, (int) ((width + Gap) / (TileWidth + Gap))) : 1;
        var cellWidth = Math.Max(0, (width - Gap * (columns - 1)) / columns);
        var constraint = new Vector2(cellWidth, float.PositiveInfinity);
        var top = 0f;
        var next = 0;
        while (next < ChildCount)
        {
            var first = next;
            var count = 0;
            var rowHeight = 0f;
            for (; next < ChildCount && count < columns; next++)
            {
                var child = GetChild(next);
                if (!child.Visible)
                    continue;

                child.Measure(constraint);
                rowHeight = Math.Max(rowHeight, child.DesiredSize.Y);
                count++;
            }

            if (count == 0)
                break;

            if (arrange)
            {
                var x = 0f;
                for (var index = first; index < next; index++)
                {
                    var child = GetChild(index);
                    if (!child.Visible)
                        continue;

                    child.Arrange(UIBox2.FromDimensions(x, top, cellWidth, rowHeight));
                    x += cellWidth + Gap;
                }
            }

            top += rowHeight + Gap;
        }

        return Math.Max(0, top - Gap);
    }
}
