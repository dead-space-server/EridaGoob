// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared._Erida.PdaRoulette;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Erida.PdaRoulette;

public partial class RouletteTable
{
    public void Animate(RouletteCue? cue, float progress, bool reduced, bool fromAim = false)
    {
        _progress = progress;
        // Shells fade in DrawProps without moving any controls during the deal.
        if (cue is { Type: RouletteCueType.Reload } && ReferenceEquals(cue, _cue) && reduced == _reduced)
            return;
        _cue = cue;
        _reduced = reduced;
        _fromAim = fromAim;
        RefreshActors();
        if (_parts.GetValueOrDefault(RoulettePart.Tabletop) is { } tabletop)
        {
            var shade = 0.76f * LightLevel;
            tabletop.Modulate = new Color(shade, shade, shade);
        }
        if (_parts.GetValueOrDefault(RoulettePart.Item) is SpriteView { Visible: true } item)
        {
            var rotation = Angle.FromDegrees(ItemAngle());
            if (item.WorldRotation != rotation)
                item.WorldRotation = rotation;
            item.Modulate = Color.White.WithAlpha(reduced ? 1 : Math.Clamp(Math.Min(progress * 8, (1 - progress) * 6), 0, 1));
        }
        InvalidateArrange();
    }

    private static float Ease(float value) => value * value * (3 - 2 * value);
    private float EjectStart => _cue is { Type: RouletteCueType.Live or RouletteCueType.Blank } ? 0.3f : 0.75f;
    private float LightLevel => _cue switch
    {
        { Type: RouletteCueType.Intro } => _reduced ? 1 : 0.15f + Ease(_progress) * 0.85f,
        { Type: RouletteCueType.Aim } when !_reduced => 1 - 0.18f * Ease(_progress),
        { Type: RouletteCueType.Live } when !_reduced && _progress is > 0.12f and < 0.55f =>
            0.45f + 0.55f * MathF.Abs(MathF.Cos((_progress - 0.12f) / 0.43f * MathF.PI)),
        _ => 1,
    };

    private void RefreshActors()
    {
        for (var seat = 0; seat < 2; seat++)
        {
            var player = seat == _seat;
            var alpha = _health[seat] <= 0 ? 0f : 1f;
            if (_cue is { Type: RouletteCueType.Death } death && death.Target == seat)
                alpha = 0;
            else if (_cue is { Type: RouletteCueType.Revive } revive && revive.Target == seat)
                alpha = Ease(Math.Clamp((_progress - 0.45f) / 0.5f, 0, 1));
            else if (_cue is { Type: RouletteCueType.Intro })
                alpha = _reduced ? 1 : Ease(_progress);
            if (_cue is { Type: RouletteCueType.Live } fatal && fatal.Target == seat && _health[seat] <= 0)
                alpha = 1 - Ease(Math.Clamp((_progress - 0.12f) / 0.88f, 0, 1));
            var wounded = 1 - Math.Clamp((float) _health[seat] / _maxHealth, 0, 1);
            var color = Color.InterpolateBetween(Color.White, RoulettePalette.Damage, wounded * 0.18f);
            if (_cue is { Type: RouletteCueType.Live } hit && hit.Target == seat && _progress is > 0.12f and < 0.7f)
                color = Color.InterpolateBetween(color, RoulettePalette.Damage, MathF.Sin((_progress - 0.12f) / 0.58f * MathF.PI) * 0.7f);
            if (_cue is { Type: RouletteCueType.Cigarettes } healing && healing.Target == seat && _progress >= 0.75f)
                color = Color.InterpolateBetween(color, RoulettePalette.Heal, (1 - _progress) * 2);
            if (_cue is { Type: RouletteCueType.Revive } revived && revived.Target == seat && _progress is > 0.55f and < 0.8f)
                color = Color.InterpolateBetween(color, RoulettePalette.Heal, 0.6f);
            if (_parts.GetValueOrDefault(player ? RoulettePart.Player : RoulettePart.Opponent) is { } view)
                view.Modulate = color.WithAlpha(alpha * LightLevel);
            if (_parts.GetValueOrDefault(player ? RoulettePart.PlayerWounds : RoulettePart.OpponentWounds) is { } wounds)
                wounds.Modulate = Color.White.WithAlpha(wounded * alpha * LightLevel * 0.85f);
        }
    }

    private float WorkProgress => Math.Clamp((_progress - 0.15f) / 0.6f, 0, 1);

    private float ItemAngle()
    {
        if (_cue == null)
            return 0;
        return _cue.Type switch
        {
            RouletteCueType.Saw => -35,
            RouletteCueType.Beer => _reduced ? -55 : -55 * MathF.Sin(WorkProgress * MathF.PI),
            RouletteCueType.Cigarettes => -30,
            RouletteCueType.Magnifier => _reduced ? 0 : MathF.Sin(WorkProgress * MathF.PI * 2) * 12,
            _ => 0,
        };
    }

    private void ArrangeAction()
    {
        if (_cue is not { } cue || !RoulettePresentation.IsItem(cue.Type))
            return;
        var actor = ActorRect(cue.Actor);
        var target = ActorRect(cue.Target);
        var mouth = new Vector2(actor.Left + actor.Width / 2 - 6, actor.Top + actor.Height * 0.18f);
        var hand = new Vector2(actor.Right - 24, actor.Top + actor.Height * 0.5f);
        var work = WorkProgress;
        Vector2 position;
        float size;
        switch (cue.Type)
        {
            case RouletteCueType.Saw:
                size = 40;
                var stroke = _reduced ? 0 : MathF.Sin(work * MathF.PI * 14) * 6;
                position = BarrelPoint(16) + new Vector2(stroke - size / 2, -size / 2);
                break;
            case RouletteCueType.Beer:
            case RouletteCueType.Cigarettes:
                size = cue.Type == RouletteCueType.Beer ? 24 : 20;
                var lift = _reduced ? 1 : Ease(Math.Clamp(Math.Min(_progress / 0.18f, (1 - _progress) / 0.22f), 0, 1));
                position = Vector2.Lerp(hand, mouth, lift);
                if (!_reduced && cue.Type == RouletteCueType.Beer)
                    position.Y += MathF.Sin(work * MathF.PI * 6) * 1.5f;
                break;
            case RouletteCueType.Handcuffs:
                size = 28;
                var wrist = new Vector2(target.Right - 24, target.Top + target.Height * 0.48f);
                var transfer = Ease(Math.Clamp(_progress / 0.35f, 0, 1));
                position = _reduced ? wrist : Vector2.Lerp(hand, wrist, transfer) + new Vector2(MathF.Sin(transfer * MathF.PI) * 36, 0);
                break;
            default:
                size = 36;
                position = BarrelPoint(6) - new Vector2(size / 2);
                if (!_reduced)
                    position.X += MathF.Sin(work * MathF.PI * 2) * 9;
                break;
        }
        Place(RoulettePart.Item, position.X, position.Y, size, size);
        var lighter = Vector2.Lerp(hand + new Vector2(10, 4), mouth + new Vector2(8, 10), _reduced ? 1 : Ease(Math.Clamp(_progress / 0.3f, 0, 1)));
        Place(RoulettePart.Lighter, lighter.X, lighter.Y, 20, 20);
    }

    private void DrawEjection(DrawingHandleScreen handle, RouletteCue cue)
    {
        if (_progress < EjectStart)
            return;
        var shell = cue.Type switch
        {
            RouletteCueType.Live => _spentLive,
            RouletteCueType.Blank => _spentBlank,
            RouletteCueType.Beer => cue.Value == 1 ? _liveShell : _blankShell,
            _ => null,
        };
        if (shell == null)
            return;
        var flight = Math.Clamp((_progress - EjectStart) / ((1 - EjectStart) * 0.8f), 0, 1);
        var landing = Size / 2 + new Vector2(32, 4);
        var origin = cue.Type == RouletteCueType.Beer ? Size / 2 - new Vector2(6, 4) : GripAt(cue.Actor);
        var center = _reduced ? landing : Vector2.Lerp(origin, landing, flight) - new Vector2(0, 18 * MathF.Sin(flight * MathF.PI));
        var transform = handle.GetTransform();
        handle.SetTransform(Matrix3x2.CreateRotation(_reduced ? 0 : flight * MathF.PI) *
            Matrix3x2.CreateTranslation(center * UIScale) * transform);
        handle.DrawTextureRect(shell, UIBox2.FromDimensions(new Vector2(-16 * UIScale), new Vector2(32 * UIScale)),
            Color.White.WithAlpha(Math.Clamp((1 - _progress) / ((1 - EjectStart) * 0.16f), 0, 1)));
        handle.SetTransform(transform);
    }

    private void DrawAction(DrawingHandleScreen handle)
    {
        if (_cue is not { } cue)
            return;
        DrawEjection(handle, cue);
        if (RoulettePresentation.IsItem(cue.Type) && _progressTexture != null && _progressColors != null)
        {
            var actor = ActorRect(cue.Actor);
            var position = new Vector2(actor.Right + 8, actor.Top + 4) * UIScale;
            var scale = UIScale * 2;
            var elapsed = _progress * (float) RoulettePresentation.Duration(cue.Type);
            var alpha = _reduced ? 1 : Math.Clamp(Math.Min(elapsed / 0.18f, (1 - _progress) * 12), 0, 1);
            var progress = _progress;
            handle.DrawTextureRect(_progressTexture, UIBox2.FromDimensions(position, new Vector2(48, 14) * UIScale), Color.White.WithAlpha(alpha));
            handle.DrawRect(UIBox2.FromDimensions(position + new Vector2(2, 3) * scale,
                new Vector2(20 * progress, 1) * scale), _progressColors.GetProgressColor(progress).WithAlpha(alpha));
        }
        if (!_reduced && cue.Type == RouletteCueType.Saw && _progress is > 0.15f and < 0.75f)
        {
            var origin = BarrelPoint(16) * UIScale;
            for (var i = 0; i < 3; i++)
            {
                var travel = (WorkProgress * 7 + i / 3f) % 1;
                var speck = origin + new Vector2(6 + travel * 14, travel * travel * 10 - 6) * UIScale;
                handle.DrawRect(UIBox2.FromDimensions(speck, new Vector2(2 * UIScale)), RoulettePalette.Warm.WithAlpha(1 - travel));
            }
        }
        if (cue.Type == RouletteCueType.Cigarettes && _progress is > 0.25f and < 0.5f && _parts.GetValueOrDefault(RoulettePart.Lighter) is { } lighter)
        {
            var flame = lighter.PixelRect.TopLeft + new Vector2(9, -2) * UIScale;
            handle.DrawRect(UIBox2.FromDimensions(flame, new Vector2(3, 5) * UIScale), RoulettePalette.Warm);
        }
        if (!_reduced && cue.Type == RouletteCueType.Cigarettes && _progress is > 0.2f and < 0.85f)
        {
            var actor = ActorRect(cue.Actor);
            var origin = new Vector2(actor.Center.X + 4, actor.Top + 12) * UIScale;
            var travel = WorkProgress * 12;
            handle.DrawCircle(origin + new Vector2(4, -travel) * UIScale, 2 * UIScale, Color.White.WithAlpha(0.35f));
            handle.DrawCircle(origin + new Vector2(8, -travel - 5) * UIScale, 3 * UIScale, Color.White.WithAlpha(0.15f));
        }
    }
}
