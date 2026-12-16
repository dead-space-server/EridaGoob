// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._Erida.Cargo.UI;

public sealed class EridaCargoMeasuredStack : Container
{
    private float _measuredWidth = float.PositiveInfinity;

    public float Gap { get; set; } = 4;

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _measuredWidth = availableSize.X;
        var width = 0f;
        var height = 0f;
        var nextGap = 0f;
        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;

            child.Measure(new Vector2(availableSize.X, float.PositiveInfinity));
            width = Math.Max(width, child.DesiredSize.X);
            height += nextGap + child.DesiredSize.Y;
            nextGap = Gap;
        }

        return new Vector2(width, height);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var constraint = new Vector2(Math.Min(_measuredWidth, finalSize.X), float.PositiveInfinity);
        var top = 0f;
        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;

            child.Measure(constraint);
            var bottom = top + child.DesiredSize.Y;
            child.Arrange(new UIBox2(0, top, finalSize.X, bottom));
            top = bottom + Gap;
        }

        return finalSize;
    }
}
