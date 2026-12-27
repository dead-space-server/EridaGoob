// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.Clickable;
using Content.Shared._Erida.Body;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.Client._Erida.Body;

/// <summary>Crop the south-facing layers together. Recoloring reuses both the textures and the crop.</summary>
internal sealed class BodyThumbnail : Control
{
    private readonly IResourceCache _cache;
    private readonly IClickMapManager _clicks;
    private BodyLimbSlot _slot;
    private ProsthesisModelPrototype? _model;
    private SpriteSpecifier.Rsi? _native;
    private ProsthesisColor _tint;
    private Color _skin;
    private Texture[] _frames = [];
    private UIBox2 _region;

    public BodyThumbnail(int size, IResourceCache cache, IClickMapManager clicks)
    {
        _cache = cache;
        _clicks = clicks;
        SetSize = new Vector2(size);
        HorizontalAlignment = HAlignment.Center;
        MouseFilter = MouseFilterMode.Ignore;
    }

    public void Show(BodyLimbSlot slot, ProsthesisModelPrototype? model, ProsthesisColor tint,
        SpriteSpecifier.Rsi? native = null, Color skin = default)
    {
        _tint = tint;
        _skin = skin;
        if (_slot == slot && _model == model && _native == native)
            return;

        _slot = slot;
        _model = model;
        _native = native;
        _frames = [];
        if (model == null && native == null)
            return;

        var path = model?.Sprite ?? native!.RsiPath;
        string[] states = model == null ? [native!.RsiState] : model.Layers[slot];
        var rsi = _cache.GetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / path).RSI;
        var frames = new Texture[states.Length];
        var min = rsi.Size;
        var max = Vector2i.Zero;
        for (var i = 0; i < states.Length; i++)
        {
            if (!rsi.TryGetState(states[i], out var state))
                return;
            frames[i] = state.GetFrame(RsiDirection.South, 0);
            for (var y = 0; y < rsi.Size.Y; y++)
            for (var x = 0; x < rsi.Size.X; x++)
            {
                if (!_clicks.IsOccluding(rsi, states[i], RsiDirection.South, 0, (x, y), exact: true))
                    continue;

                min = new Vector2i(Math.Min(min.X, x), Math.Min(min.Y, y));
                max = new Vector2i(Math.Max(max.X, x + 1), Math.Max(max.Y, y + 1));
            }
        }

        _region = min.X < max.X ? new UIBox2(min, max) : UIBox2.FromDimensions(Vector2.Zero, rsi.Size);
        _frames = frames;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var scale = MathF.Max(1f, MathF.Floor((PixelWidth - 6) / MathF.Max(5f, MathF.Max(_region.Width, _region.Height))));
        var size = _region.Size * scale;
        var box = UIBox2.FromDimensions(((Vector2)PixelSize - size) / 2, size);
        for (var i = 0; i < _frames.Length; i++)
            handle.DrawTextureRectRegion(_frames[i], box, _region, _model?.LayerColor(_slot, i, _tint) ?? _skin);
    }
}
