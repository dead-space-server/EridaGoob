// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Erida.PdaRoulette;

public sealed class RouletteItemSlot : ContainerButton
{
    private static readonly StyleBoxFlat NormalStyle = MakeStyle(RoulettePalette.Slot, RoulettePalette.Edge);
    private static readonly StyleBoxFlat HoverStyle = MakeStyle(RoulettePalette.SlotHover, RoulettePalette.Warm);
    private static readonly StyleBoxFlat PressedStyle = MakeStyle(RoulettePalette.SlotPressed, RoulettePalette.Edge);
    private static readonly StyleBoxFlat DisabledStyle = MakeStyle(RoulettePalette.SlotDisabled, RoulettePalette.Edge);

    public readonly RouletteItemDisplay Display;
    public Label Count => Display.Count;

    public RouletteItemSlot(Control icon)
    {
        SetSize = new Vector2(44, 40);
        Display = new RouletteItemDisplay(icon) { MouseFilter = MouseFilterMode.Ignore };
        AddChild(Display);
    }

    private static StyleBoxFlat MakeStyle(Color background, Color border) => new(background)
    {
        BorderColor = border,
        BorderThickness = new Thickness(1),
    };

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        InvalidateArrange();
        StyleBoxOverride = DrawMode switch
        {
            DrawModeEnum.Pressed => PressedStyle,
            DrawModeEnum.Hover => HoverStyle,
            DrawModeEnum.Disabled => DisabledStyle,
            _ => NormalStyle,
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
