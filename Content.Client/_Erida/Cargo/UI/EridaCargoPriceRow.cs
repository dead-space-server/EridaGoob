// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._Erida.Cargo.UI;

public sealed class EridaCargoPriceRow : Container
{
    private const float ColumnGap = 8;

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        if (ChildCount != 2)
            return base.MeasureOverride(availableSize);

        var details = Children[0];
        var price = Children[1];
        price.Measure(availableSize);

        var detailsWidth = Math.Max(0, availableSize.X - price.DesiredSize.X - ColumnGap);
        details.Measure(new Vector2(detailsWidth, availableSize.Y));

        return new Vector2(details.DesiredSize.X + ColumnGap + price.DesiredSize.X,
            Math.Max(details.DesiredSize.Y, price.DesiredSize.Y));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        if (ChildCount != 2)
            return base.ArrangeOverride(finalSize);

        var priceWidth = Math.Min(Children[1].DesiredSize.X, finalSize.X);
        var priceLeft = finalSize.X - priceWidth;
        Children[0].Arrange(new UIBox2(0, 0, Math.Max(0, priceLeft - ColumnGap), finalSize.Y));
        Children[1].Arrange(new UIBox2(priceLeft, 0, finalSize.X, finalSize.Y));
        return finalSize;
    }
}
