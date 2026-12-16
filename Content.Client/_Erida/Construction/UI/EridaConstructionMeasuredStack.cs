// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Erida.Construction.UI;

[Virtual]
public class EridaConstructionMeasuredStack : BoxContainer
{
    public EridaConstructionMeasuredStack()
    {
        Orientation = LayoutOrientation.Vertical;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        return base.MeasureOverride(new Vector2(availableSize.X, float.PositiveInfinity));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var constraint = new Vector2(finalSize.X, float.PositiveInfinity);
        var top = 0f;
        var gap = SeparationOverride ?? 0;
        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;

            child.Measure(constraint);
            var bottom = top + child.DesiredSize.Y;
            child.Arrange(new UIBox2(0, top, finalSize.X, bottom));
            top = bottom + gap;
        }

        return finalSize;
    }
}
