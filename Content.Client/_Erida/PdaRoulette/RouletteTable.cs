// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.UserInterface.Systems;
using Content.Shared._Erida.PdaRoulette;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Erida.PdaRoulette;

public enum RoulettePart : byte
{
    OpponentInfo, Opponent, OpponentItems, ShellReadout, PlayerInfo, Player, Tabletop, Props,
    Item, Lighter, PlayerWounds, OpponentWounds,
}

[Virtual]
public partial class RouletteTable : LayoutContainer
{
    private readonly Dictionary<RoulettePart, Control> _parts = new();
    private RouletteCue? _cue;
    private float _progress;
    private bool _reduced;
    private int _seat;
    private int _turn;
    private bool _showTurn;
    private Texture? _progressTexture;
    private Texture? _floor;
    private Texture? _shotgun;
    private Texture? _sawn;
    private Texture? _flash;
    private Texture? _liveShell;
    private Texture? _blankShell;
    private Texture? _spentLive;
    private Texture? _spentBlank;
    public bool Sawed { get; set; }
    private bool _fromAim;
    private int[] _health = { 1, 1 };
    private int _maxHealth = 1;
    private ProgressColorSystem? _progressColors;
    private UIBox2 _playerRect;
    private UIBox2 _opponentRect;
    private Vector2 _grip;
    private Vector2 _axis = Vector2.UnitX;
    private float _gunScale;

    public void ConfigureArt(Texture floor, Texture shotgun, Texture sawn, Texture flash)
    {
        _floor = floor;
        _shotgun = shotgun;
        _sawn = sawn;
        _flash = flash;
    }

    public void SetShells(Texture live, Texture blank, Texture spentLive, Texture spentBlank)
    {
        _liveShell = live;
        _blankShell = blank;
        _spentLive = spentLive;
        _spentBlank = spentBlank;
    }

    public void SetVitals(int[] health, int max)
    {
        _health = health;
        _maxHealth = max;
        RefreshActors();
    }

    public void Register(RoulettePart part, Control control) => _parts[part] = control;

    public void ConfigureProgress(Texture texture, ProgressColorSystem colors)
    {
        _progressTexture = texture;
        _progressColors = colors;
    }

    public void SetTurn(int seat, int turn, bool show)
    {
        if (_seat != seat || _turn != turn || _showTurn != show)
            InvalidateArrange();
        _seat = seat;
        _turn = turn;
        _showTurn = show;
    }

    protected override Vector2 ArrangeOverride(Vector2 size)
    {
        var w = size.X;
        var h = size.Y;
        var middle = MathF.Floor(h / 2);
        _opponentRect = UIBox2.FromDimensions(MathF.Floor(w / 2) - 26, middle - 66, 52, 52);
        _playerRect = UIBox2.FromDimensions(_opponentRect.Left, middle + 21, 52, 52);
        if (_cue is { Type: RouletteCueType.Intro } && !_reduced)
        {
            var offset = (1 - Ease(_progress)) * 18;
            _opponentRect = UIBox2.FromDimensions(_opponentRect.TopLeft - new Vector2(0, offset), _opponentRect.Size);
            _playerRect = UIBox2.FromDimensions(_playerRect.TopLeft + new Vector2(0, offset), _playerRect.Size);
        }
        if (!_reduced && _cue is { Type: RouletteCueType.Live } hit)
        {
            var recoil = Math.Clamp((_progress - RoulettePresentation.Impact(hit.Type)) / 0.32f, 0, 1);
            var towardViewer = hit.Target == _seat;
            ref var actor = ref (towardViewer ? ref _playerRect : ref _opponentRect);
            var shift = (towardViewer ? 1 : -1) * MathF.Sin(recoil * MathF.PI) * 3;
            actor = UIBox2.FromDimensions(actor.TopLeft + new Vector2(0, shift), actor.Size);
        }
        Place(RoulettePart.OpponentInfo, 20, middle - 64, w / 2 - 124, 48);
        Place(RoulettePart.PlayerInfo, 20, middle + 16, w / 2 - 124, 48);
        Place(RoulettePart.OpponentItems, w / 2 + 100, middle - 68, 136, 58);
        Place(RoulettePart.ShellReadout, w / 2 + 100, middle + 16, w / 2 - 108, 48);
        Place(RoulettePart.Tabletop, MathF.Floor(w / 2) - 64, middle - 28, 128, 64);
        Place(RoulettePart.Opponent, _opponentRect);
        Place(RoulettePart.OpponentWounds, _opponentRect);
        Place(RoulettePart.Player, _playerRect);
        Place(RoulettePart.PlayerWounds, _playerRect);
        Place(RoulettePart.Props, 0, 0, w, h);
        PositionGun(size);
        ArrangeAction();
        return size;
    }

    private Vector2 GripAt(int seat) => ActorRect(seat).Center + new Vector2(9, 3);

    private void PositionGun(Vector2 size)
    {
        var holder = _cue is { Type: RouletteCueType.Pass or RouletteCueType.Live or RouletteCueType.Blank or RouletteCueType.Aim } cue
            ? cue.Actor : _turn;
        _grip = GripAt(holder);
        _gunScale = 1.15f;
        const float rest = -0.12f;
        var angle = rest;
        if (_cue is { Type: RouletteCueType.Pass } pass)
            _grip = Vector2.Lerp(_grip, GripAt(pass.Target), _reduced ? 1 : Ease(_progress));
        else if (_cue is { Type: RouletteCueType.Aim or RouletteCueType.Live or RouletteCueType.Blank } shot)
        {
            var hold = shot.Type == RouletteCueType.Aim;
            var raise = hold ? _progress / 0.6f : _fromAim ? 1 : _progress / RoulettePresentation.Impact(shot.Type);
            var blend = _reduced ? 1 : Ease(Math.Clamp(hold ? raise : Math.Min(raise, (1 - _progress) / 0.25f), 0, 1));
            if (shot.Actor == shot.Target)
            {
                _grip += new Vector2(12, -5) * blend;
                _gunScale -= 0.45f * blend;
            }
            var direction = ActorRect(shot.Target).Center - new Vector2(0, 9) - _grip;
            angle += MathF.IEEERemainder(MathF.Atan2(direction.Y, direction.X) - rest, MathF.Tau) * blend;
        }
        else if (_cue is { Type: RouletteCueType.Beer or RouletteCueType.Cigarettes or RouletteCueType.Handcuffs })
        {
            var setDown = _reduced ? 1 : Ease(Math.Clamp(Math.Min(_progress / 0.16f, (1 - _progress) / 0.2f), 0, 1));
            _grip = Vector2.Lerp(_grip, size / 2 - new Vector2(12, 0), setDown);
        }
        else if (!_showTurn || _health[0] <= 0 || _health[1] <= 0 || _cue is { Type: RouletteCueType.Death or RouletteCueType.RoundWon or RouletteCueType.Revive })
        {
            var settle = _cue?.Type == RouletteCueType.Death && !_reduced ? Ease(_progress) : 1;
            _grip = Vector2.Lerp(_grip, size / 2 - new Vector2(12, 0), settle);
        }
        _axis = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        if (!_reduced && _cue is { Type: RouletteCueType.Live } live)
        {
            var kick = Math.Clamp((_progress - RoulettePresentation.Impact(live.Type)) / 0.22f, 0, 1);
            _grip -= _axis * (MathF.Sin(kick * MathF.PI) * 5);
        }
    }

    private Vector2 BarrelPoint(float along) =>
        _grip + (_axis * along + new Vector2(_axis.Y, -_axis.X) * 4) * _gunScale;

    private UIBox2 ActorRect(int seat) => seat == _seat ? _playerRect : _opponentRect;

    private void Place(RoulettePart part, float x, float y, float w, float h) =>
        Place(part, UIBox2.FromDimensions(x, y, Math.Max(0, w), h));

    private void Place(RoulettePart part, UIBox2 rect)
    {
        if (_parts.TryGetValue(part, out var control))
            control.Arrange(rect);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var w = PixelWidth;
        var h = PixelHeight;
        handle.DrawRect(new UIBox2(0, 0, w, h), RoulettePalette.Backdrop);
        if (_floor == null)
            return;
        const int tileSize = 48;
        var left = MathF.Floor(Width / 2) - 2 * tileSize;
        var tint = Color.White.WithAlpha(0.52f * LightLevel);
        for (var y = 0; y < Height; y += tileSize)
        for (var x = 0; x < 4; x++)
        {
            var rect = UIBox2.FromDimensions(new Vector2(left + x * tileSize, y) * UIScale, new Vector2(tileSize * UIScale));
            handle.DrawTextureRectRegion(_floor, rect, UIBox2.FromDimensions(0, 0, 32, 32), tint);
        }
    }

    internal void DrawProps(DrawingHandleScreen handle)
    {
        var gun = Sawed ? _sawn : _shotgun;
        if (gun != null)
        {
            var saved = handle.GetTransform();
            var transform = Matrix3x2.CreateScale(_gunScale * UIScale) *
                Matrix3x2.CreateRotation(MathF.Atan2(_axis.Y, _axis.X)) * Matrix3x2.CreateTranslation(_grip * UIScale);
            handle.SetTransform(transform * saved);
            handle.DrawTextureRect(gun, UIBox2.FromDimensions(-7, -20, 32, 32), Color.White.WithAlpha(LightLevel));
            if (!_reduced && _flash != null && _cue is { Type: RouletteCueType.Live } live)
            {
                var burst = (_progress - RoulettePresentation.Impact(live.Type)) / 0.12f;
                if (burst is >= 0 and < 1)
                    handle.DrawTextureRect(_flash, UIBox2.FromDimensions(Sawed ? 19 : 24, -12, 20 - 8 * burst, 16),
                        Color.White.WithAlpha(1 - burst));
            }
            handle.SetTransform(saved);
        }
        if (_cue is { Type: RouletteCueType.Reload } reload && _liveShell != null && _blankShell != null)
        {
            var count = reload.Live + reload.Blank;
            var alpha = _reduced ? 1 : Math.Clamp(Math.Min(_progress, 1 - _progress) * 8, 0, 1);
            for (var i = 0; i < count; i++)
            {
                var center = Size / 2 + new Vector2((i - (count - 1) / 2f) * 12, 0);
                handle.DrawTextureRect(i < reload.Live ? _liveShell : _blankShell,
                    UIBox2.FromDimensions((center - new Vector2(15)) * UIScale, new Vector2(30 * UIScale)), Color.White.WithAlpha(alpha));
            }
        }
        var active = _cue?.Actor ?? _turn;
        if (_showTurn && _health[0] > 0 && _health[1] > 0 && (_cue == null || _cue.Type is RouletteCueType.Aim or RouletteCueType.Live or RouletteCueType.Blank))
        {
            var y = MathF.Floor(Height / 2) + (active == _seat ? 28 : -52);
            for (var col = 0; col < 3; col++)
                handle.DrawRect(UIBox2.FromDimensions(new Vector2(8 + col * 2, y - 3 + col) * UIScale,
                    new Vector2(2, 6 - col * 2) * UIScale), RoulettePalette.Warm);
        }
        DrawAction(handle);
    }
}

public sealed class RouletteProps : Control
{
    protected override void Draw(DrawingHandleScreen handle)
    {
        if (Parent is RouletteTable table)
            table.DrawProps(handle);
    }
}
