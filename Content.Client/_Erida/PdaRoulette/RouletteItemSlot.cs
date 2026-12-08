// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Erida.PdaRoulette;

public sealed class RouletteItemSlot : ContainerButton
{
    public readonly RouletteItemDisplay Display;
    public Label Count => Display.Count;

    public RouletteItemSlot(Control icon)
    {
        SetSize = new Vector2(44, 40);
        Display = new RouletteItemDisplay(icon) { MouseFilter = MouseFilterMode.Ignore };
        AddChild(Display);
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        InvalidateArrange();
        StyleBoxOverride = new StyleBoxFlat(DrawMode switch
        {
            DrawModeEnum.Pressed => RoulettePalette.SlotPressed,
            DrawModeEnum.Hover => RoulettePalette.SlotHover,
            DrawModeEnum.Disabled => RoulettePalette.SlotDisabled,
            _ => RoulettePalette.Slot,
        })
        {
            BorderColor = DrawMode == DrawModeEnum.Hover ? RoulettePalette.Warm : RoulettePalette.Edge,
            BorderThickness = new Thickness(1),
        };
    }

    protected override Vector2 ArrangeOverride(Vector2 size)
    {
        var offset = DrawMode == DrawModeEnum.Pressed ? 1 : 0;
        Display.Arrange(UIBox2.FromDimensions(1, 1 + offset, size.X - 2, size.Y - 2));
        return size;
    }
}

public sealed class RouletteItemDisplay : Control
{
    private readonly Control _icon;
    public readonly Label Count;

    public RouletteItemDisplay(Control icon)
    {
        MinSize = new Vector2(40, 26);
        _icon = icon;
        AddChild(icon);
        Count = new Label { Align = Label.AlignMode.Right, MouseFilter = MouseFilterMode.Ignore };
        AddChild(Count);
    }

    protected override Vector2 ArrangeOverride(Vector2 size)
    {
        var y = (size.Y - 24) / 2;
        _icon.Arrange(UIBox2.FromDimensions(2, y, 24, 24));
        Count.Arrange(UIBox2.FromDimensions(28, y, 12, 24));
        return size;
    }
}
