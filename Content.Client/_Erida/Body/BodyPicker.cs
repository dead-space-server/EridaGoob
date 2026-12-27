// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.Clickable;
using Content.Shared._Erida.Body;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._Erida.Body;

/// <summary>Overlay for the editor's un-stretched, cardinal-facing sprite view.</summary>
public sealed class BodyPicker : Control
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IClickMapManager _clicks = default!;

    private readonly SpriteView _view;
    private readonly BodyEditorTab _tab;
    private BodyLimbSlot? _highlight;

    public BodyPicker(SpriteView view, BodyEditorTab tab)
    {
        IoCManager.InjectDependencies(this);
        _view = view;
        _tab = tab;
        MouseFilter = MouseFilterMode.Stop;
        OnMouseExited += _ => Highlight(null);
    }

    public void Highlight(BodyLimbSlot? slot)
    {
        _highlight = slot;
        ToolTip = slot is { } part ? _tab.Hint(part) : null;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        Highlight(HitTest(args.RelativePosition));
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if ((args.Function == EngineKeyFunctions.UIClick || args.Function == EngineKeyFunctions.UIRightClick)
            && HitTest(args.RelativePosition) is { } slot)
        {
            _tab.Pick(slot, args.Function == EngineKeyFunctions.UIRightClick);
            args.Handle();
        }
    }

    public BodyLimbSlot? HitTest(Vector2 position) => Scan(position, null);

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (_highlight != null)
            Scan(default, handle);
    }

    private BodyLimbSlot? Scan(Vector2 position, DrawingHandleScreen? overlay)
    {
        if (_view.Entity is not { } entity || !_entities.TryGetComponent<BodyVisualComponent>(entity, out var visual))
            return null;

        var sprite = entity.Comp1;
        var zoom = _view.Scale * sprite.Scale;
        var layers = sprite.LayerData;
        for (var i = layers.Count - 1; i >= 0; i--)
        {
            var layer = layers[i];
            if (!layer.Visible || layer.Color.A <= 0 || !visual.Pickable.TryGetValue(layer, out var slot)
                || layer.ActualRsi is not { } rsi || layer.ActualState is not { } state)
                continue;

            var dir = layer.EffectiveDirection(state, Angle.Zero, _view.OverrideDirection);
            var pixel = zoom * layer.Scale;
            var size = rsi.Size * pixel;
            var origin = (Size - size) / 2 + layer.Offset * zoom * new Vector2(32, -32);
            if (overlay != null)
            {
                if (_highlight == slot)
                    overlay.DrawTextureRect(state.GetFrame(dir, layer.AnimationFrame),
                        UIBox2.FromDimensions(origin * UIScale, size * UIScale), Color.White.WithAlpha(0.55f));
                continue;
            }

            var point = (position - origin) / pixel;
            if (point.X >= 0 && point.Y >= 0 && point.X < rsi.Size.X && point.Y < rsi.Size.Y
                && _clicks.IsOccluding(rsi, state.StateId, dir, layer.AnimationFrame, ((int)point.X, (int)point.Y), exact: true))
                return slot;
        }

        return null;
    }
}
