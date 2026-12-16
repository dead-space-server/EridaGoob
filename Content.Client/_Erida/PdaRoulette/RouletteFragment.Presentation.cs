// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Robust.Client.UserInterface;
using Content.Client.UserInterface.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Client.Graphics;
using Content.Shared._Erida.PdaRoulette;
using Content.Shared.CCVar;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Erida.PdaRoulette;

public sealed partial class RouletteFragment
{
    private readonly Queue<RouletteCue> _cueQueue = new();
    private readonly Dictionary<RouletteItem, RouletteItemSlot> _itemButtons = new();
    private readonly Dictionary<(bool Player, RouletteItem Item), Control> _statusIcons = new();
    private readonly Dictionary<RouletteItem, RouletteItemDisplay> _opponentSlots = new();
    private RouletteCue? _currentCue;
    private TimeSpan _nextSpeakerHeartbeat;
    private TimeSpan _nextSpeakerChange;
    private bool _speakerDirty;
    private bool _speakerActive;
    private bool SpeakerRequested => VisibleInTree && _state is { Game: not 0 } && !_resultPresented && SpeakerButton.Pressed;
    private bool _resumePresentation;
    private int _lastCue;
    private bool _impactApplied;
    private bool _resultPresented;
    private bool _shotSawed;
    private enum Page : byte { Play, Menu, Invite }
    private Page _page;
    private int[] _shownHealth = new int[2];
    private int[] _shownWins = new int[2];
    private bool[] _shownCuffed = new bool[2];
    private bool[] _shownSawed = new bool[2];
    private int _shownRound;
    private int _shownTurn;
    private (RouletteState State, bool CanAct, bool Result, bool Pending, bool Confirm)? _actionsSignature;
    private (string? Key, int Seconds)? _turnSignature;
    private bool _fromAim;

    private void ConfigureStage()
    {
        Table.Register(RoulettePart.Player, PlayerView);
        Table.Register(RoulettePart.Opponent, OpponentView);
        Table.Register(RoulettePart.Tabletop, Tabletop);
        Table.Register(RoulettePart.Props, Props);
        Table.Register(RoulettePart.PlayerInfo, PlayerInfo);
        Table.Register(RoulettePart.OpponentInfo, OpponentInfo);
        Table.Register(RoulettePart.OpponentItems, OpponentItems);
        Table.Register(RoulettePart.ShellReadout, ShellReadout);
        Table.Register(RoulettePart.Item, EffectItem);
        Table.Register(RoulettePart.Lighter, Lighter);
        Table.Register(RoulettePart.PlayerWounds, PlayerWounds);
        Table.Register(RoulettePart.OpponentWounds, OpponentWounds);
        var sprites = _entities.System<SpriteSystem>();
        var blood = sprites.RsiStateLike(new SpriteSpecifier.Rsi(new("/Textures/_Gabystation/Effects/blood.rsi"), "uniformblood"));
        PlayerWounds.Texture = blood.GetFrame(RsiDirection.North, 0);
        OpponentWounds.Texture = blood.GetFrame(RsiDirection.South, 0);
        Texture Corner(int state, RsiDirection direction) => sprites.RsiStateLike(new SpriteSpecifier.Rsi(
            new("/Textures/_Erida/Structures/Furniture/Tables/generic.rsi"), $"state_{state}")).GetFrame(direction, 0);
        // IconSmoothSystem corner masks for a pair of steel tables joined east-west.
        foreach (var west in new[] { false, true })
        {
            var tile = new Control { SetSize = new(64, 64), MouseFilter = MouseFilterMode.Ignore };
            foreach (var texture in new[] { Corner(west ? 1 : 0, RsiDirection.North), Corner(west ? 0 : 4, RsiDirection.East),
                         Corner(west ? 0 : 1, RsiDirection.South), Corner(west ? 4 : 0, RsiDirection.West) })
                tile.AddChild(new TextureRect { Texture = texture, Stretch = TextureRect.StretchMode.Scale, MouseFilter = MouseFilterMode.Ignore });
            Tabletop.AddChild(tile);
        }
        Table.ConfigureArt(sprites.Frame0(new SpriteSpecifier.Texture(new("/Textures/Tiles/dark_mono.png"))),
            sprites.GetPrototypeIcon("WeaponShotgunDoubleBarreled").Default, sprites.GetPrototypeIcon("WeaponShotgunSawnEmpty").Default,
            sprites.Frame0(new SpriteSpecifier.Rsi(new("/Textures/Objects/Weapons/Guns/Projectiles/projectiles.rsi"), "muzzle_bullet")));
        Texture Shell(string state) => sprites.Frame0(new SpriteSpecifier.Rsi(
            new("/Textures/_Erida/Objects/Weapons/Guns/Ammunition/Casings/shotgun_shell.rsi"), state));
        Table.SetShells(Shell("base"), Shell("blank"), Shell("base-spent"), Shell("blank-spent"));
        Table.ConfigureProgress(sprites.Frame0(new SpriteSpecifier.Rsi(
            new("/Textures/Interface/Misc/progress_bar.rsi"), "icon")), _entities.System<ProgressColorSystem>());
    }

    private static string ItemKey(RouletteItem item) => item.ToString().ToLowerInvariant();

    private static EntProtoId ItemPrototype(RouletteItem item) => item switch
    {
        RouletteItem.Magnifier => "ForensicScanner", RouletteItem.Beer => "DrinkBeerBottleFull",
        RouletteItem.Cigarettes => "Cigarette", RouletteItem.Saw => "Saw", _ => "Handcuffs",
    };

    private void CreateItemSlots()
    {
        foreach (var item in Enum.GetValues<RouletteItem>())
        {
            var button = new RouletteItemSlot(ItemIcon(item, 24));
            button.OnPressed += _ => Request(RouletteAction.UseItem, item: item);
            PlayerItems.AddChild(button);
            _itemButtons.Add(item, button);

            var opponent = new RouletteItemDisplay(ItemIcon(item, 24))
            {
                SetSize = new System.Numerics.Vector2(44, 28),
                ToolTip = Loc.GetString($"roulette-item-{ItemKey(item)}"),
            };
            OpponentItems.AddChild(opponent);
            _opponentSlots.Add(item, opponent);
        }
        foreach (var player in new[] { true, false })
        foreach (var item in new[] { RouletteItem.Handcuffs, RouletteItem.Saw })
        {
            var icon = ItemIcon(item, 24);
            icon.MouseFilter = MouseFilterMode.Pass;
            icon.ToolTip = Loc.GetString(item == RouletteItem.Saw ? "roulette-sawed" : "roulette-cuffed");
            (player ? PlayerEffects : OpponentEffects).AddChild(icon);
            _statusIcons.Add((player, item), icon);
        }
    }

    private void OpenPage(Page page)
    {
        _page = page;
        _confirmLeave = false;
        UpdatePages();
        RefreshActions();
    }

    private void UpdatePages()
    {
        var match = _state is { Game: not 0 };
        MenuPage.Visible = _page == Page.Menu;
        InvitePage.Visible = _page == Page.Invite && !match;
        Lobby.Visible = _page == Page.Play && !match;
        Match.Visible = _page == Page.Play && match;
        LeaveButton.Visible = _state is { Game: not 0, Finished: false } active && HasControl(active);
        MenuButton.Text = Loc.GetString(_page == Page.Play ? "roulette-menu" : "roulette-return");
        UpdateHeader();
    }

    private void UpdateHeader()
    {
        HeaderTitle.Text = _page switch
        {
            Page.Menu => Loc.GetString("roulette-menu"),
            Page.Invite => Loc.GetString("roulette-invite"),
            _ when _state is { Game: not 0 } && _resultPresented => Loc.GetString("roulette-result-header"),
            _ when _state is { Game: not 0 } state => Loc.GetString("roulette-match-header", ("round", _shownRound),
                ("you", _shownWins[state.Seat]), ("other", _shownWins[1 - state.Seat])),
            _ => Loc.GetString("roulette-play"),
        };
    }

    private void ResetPresentation(RouletteState state, bool fresh)
    {
        _cueQueue.Clear();
        _currentCue = null;
        fresh &= state.Round == 1 && state.Cues.FirstOrDefault()?.Type == RouletteCueType.Intro && state.Revision == 0;
        _lastCue = fresh ? 0 : state.Cues.LastOrDefault()?.Id ?? 0;
        _resultPresented = !fresh && state.Finished;
        _shownHealth = (int[]) state.Health.Clone();
        _shownWins = (int[]) state.Wins.Clone();
        _shownCuffed = (bool[]) state.Cuffed.Clone();
        _shownSawed = (bool[]) state.Sawed.Clone();
        _shownRound = state.Round;
        _shownTurn = state.Turn;
        ShellReadout.Visible = false;
        // Reopening during a deal shows only the remainder of its server-timed reveal.
        if (!fresh && state.Cues.LastOrDefault() is { Type: RouletteCueType.Reload } reload &&
            _timing.CurTime < reload.At + TimeSpan.FromSeconds(RoulettePresentation.Duration(reload.Type)))
        {
            if (reload.At > _timing.CurTime)
                _cueQueue.Enqueue(reload);
            else
            {
                _currentCue = reload;
                _impactApplied = true;
            }
        }
        _actionsSignature = null;
        _nextSpeakerHeartbeat = TimeSpan.Zero;
        EffectItem.Visible = Lighter.Visible = false;
        _fromAim = false;
        _turnSignature = null;
        Table.Animate(null, 0, true);
    }

    private void ReceiveCues(RouletteState state)
    {
        if (!VisibleInTree)
        {
            ResetPresentation(state, false);
            return;
        }
        if (_lastCue > 0 && state.Cues.Count > 0 && state.Cues[0].Id > _lastCue + 1)
        {
            ResetPresentation(state, false);
            return;
        }
        foreach (var cue in state.Cues)
        {
            if (cue.Id <= _lastCue)
                continue;
            _cueQueue.Enqueue(cue);
            _lastCue = cue.Id;
        }
        UpdatePresentation();
    }

    private void UpdatePresentation()
    {
        if (_state is not { Game: not 0 } state || !VisibleInTree)
            return;
        var now = _timing.CurTime;
        if (_currentCue == null && _cueQueue.TryPeek(out var next) && next.At <= now)
        {
            _currentCue = _cueQueue.Dequeue();
            _impactApplied = false;
            _shotSawed = _shownSawed[next.Actor];
            if (RoulettePresentation.SoundDelay(next.Type) == 0 && RoulettePresentation.Sound(next.Type) is { } sound)
                PlayEffect(sound);
            if (next.Type == RouletteCueType.MatchWon)
            {
                _resultPresented = true;
                StopMusic();
            }
            EffectItem.Visible = RoulettePresentation.IsItem(next.Type);
            if (EffectItem.Visible)
                EffectItem.SetPrototype(ItemPrototype(CueItem(next.Type)));
            RenderHud();
        }
        if (_currentCue is { } cue)
        {
            var progress = Math.Clamp((float) ((now - cue.At).TotalSeconds / RoulettePresentation.Duration(cue.Type)), 0, 1);
            Lighter.Visible = cue.Type == RouletteCueType.Cigarettes && progress < 0.55f;
            Table.Animate(cue, progress, _cfg.GetCVar(CCVars.ReducedMotion), _fromAim);
            if (!_impactApplied && progress >= RoulettePresentation.Impact(cue.Type))
            {
                _impactApplied = true;
                ApplyImpact(cue);
                if (RoulettePresentation.SoundDelay(cue.Type) > 0 && RoulettePresentation.Sound(cue.Type) is { } shot)
                    PlayEffect(shot);
                RenderHud();
            }
            if (progress >= 1)
            {
                _currentCue = null;
                EffectItem.Visible = Lighter.Visible = false;
                _fromAim = cue.Type == RouletteCueType.Aim;
                if (_cueQueue.Count == 0)
                    Table.Animate(null, 0, _cfg.GetCVar(CCVars.ReducedMotion));
                RenderHud();
            }
        }
        UpdateTurnLabel();
    }

    private static RouletteItem CueItem(RouletteCueType type) => type switch
    {
        RouletteCueType.Magnifier => RouletteItem.Magnifier, RouletteCueType.Beer => RouletteItem.Beer,
        RouletteCueType.Cigarettes => RouletteItem.Cigarettes, RouletteCueType.Saw => RouletteItem.Saw,
        _ => RouletteItem.Handcuffs,
    };

    private void ApplyImpact(RouletteCue cue)
    {
        switch (cue.Type)
        {
            case RouletteCueType.Pass:
                _shownTurn = cue.Target;
                break;
            case RouletteCueType.Revive:
                _shownRound = cue.Round;
                _shownHealth[cue.Target] = cue.Value;
                break;
            case RouletteCueType.RoundStart:
                _shownTurn = cue.Actor;
                _shownRound = cue.Round;
                _shownHealth[0] = _shownHealth[1] = cue.Value;
                _shownCuffed[0] = _shownCuffed[1] = _shownSawed[0] = _shownSawed[1] = false;
                break;
            case RouletteCueType.Live:
                _shownHealth[cue.Target] = Math.Max(0, _shownHealth[cue.Target] - cue.Value);
                _shownSawed[cue.Actor] = false;
                break;
            case RouletteCueType.Blank:
                _shownSawed[cue.Actor] = false;
                break;
            case RouletteCueType.Cigarettes:
                _shownHealth[cue.Target]++;
                break;
            case RouletteCueType.Saw:
                _shownSawed[cue.Target] = true;
                break;
            case RouletteCueType.Handcuffs:
                _shownCuffed[cue.Target] = true;
                break;
            case RouletteCueType.Skip:
                _shownCuffed[cue.Target] = false;
                break;
            case RouletteCueType.RoundWon:
                _shownWins[cue.Actor]++;
                break;
        }
    }

    private void RenderHud()
    {
        UpdateHeader();
        if (_state is not { Game: not 0 } state)
            return;
        PlayerHealth.Text = $"{_shownHealth[state.Seat]}/{_shownRound + 1}";
        OpponentHealth.Text = $"{_shownHealth[1 - state.Seat]}/{_shownRound + 1}";
        PlayerHealth.ToolTip = Loc.GetString("roulette-health", ("health", _shownHealth[state.Seat]), ("max", _shownRound + 1));
        OpponentHealth.ToolTip = Loc.GetString("roulette-health", ("health", _shownHealth[1 - state.Seat]), ("max", _shownRound + 1));
        foreach (var ((player, item), icon) in _statusIcons)
        {
            var seat = player ? state.Seat : 1 - state.Seat;
            icon.Visible = item == RouletteItem.Saw ? _shownSawed[seat] : _shownCuffed[seat];
        }
        var reload = _currentCue?.Type == RouletteCueType.Reload;
        var inspecting = state.CanControl && _impactApplied &&
            _currentCue is { Type: RouletteCueType.Magnifier, Value: >= 0 } scan && scan.Actor == state.Seat;
        ShellReadout.Visible = reload || inspecting;
        LiveShells.Visible = BlankShells.Visible = reload;
        KnownShell.Visible = inspecting;
        if (_currentCue is { Type: RouletteCueType.Reload } shells)
        {
            LiveShells.Text = Loc.GetString("roulette-shells-live", ("count", shells.Live));
            BlankShells.Text = Loc.GetString("roulette-shells-blank", ("count", shells.Blank));
        }
        else if (inspecting)
        {
            var live = _currentCue!.Value == 1;
            KnownShell.Text = Loc.GetString(live ? "roulette-known-live" : "roulette-known-blank");
            KnownShell.Modulate = live ? RoulettePalette.Damage : RoulettePalette.Heal;
        }
        PlayerHealth.FontColorOverride = HealthColor(_shownHealth[state.Seat]);
        OpponentHealth.FontColorOverride = HealthColor(_shownHealth[1 - state.Seat]);
        var actor = _currentCue?.Actor ?? _shownTurn;
        var sawed = _currentCue is { Type: RouletteCueType.Live or RouletteCueType.Blank } ? _shotSawed : _shownSawed[actor];
        Table.Sawed = sawed;
        Table.SetTurn(state.Seat, _shownTurn, !_resultPresented);
        Table.SetVitals(_shownHealth, _shownRound + 1);
        PlayerName.Modulate = actor == state.Seat && !_resultPresented ? RoulettePalette.Warm : Color.White;
        OpponentName.Modulate = actor != state.Seat && !_resultPresented ? RoulettePalette.Warm : Color.White;
        TurnLabel.Modulate = RoulettePalette.Warm;
        ItemCapacity.Text = $"{state.Items[state.Seat].Count}/{RoulettePresentation.MaxItems}";
        ItemCapacity.ToolTip = Loc.GetString("roulette-item-cap", ("max", RoulettePresentation.MaxItems));
    }

    private Color HealthColor(int health) => health <= 0 ? Color.Gray : health == 1 ? RoulettePalette.Damage :
        health < _shownRound + 1 ? RoulettePalette.Warm : Color.White;

    private bool HasControl(RouletteState state) =>
        state.CanControl && (state.Controller == null ||
            _players.LocalEntity is { } local && _entities.GetNetEntity(local) == state.Controller);

    private bool CanSubmit() => _state is { Game: not 0, Finished: false, Connected: true, Transitioning: false } state &&
        HasControl(state) && state.Turn == state.Seat && _timing.CurTime >= state.ReadyAt &&
        (state.Solo || _timing.CurTime < state.Deadline) && _currentCue == null && _cueQueue.Count == 0 && !_pending;

    private void RefreshActions()
    {
        if (_state is not { Game: not 0 } state)
            return;
        var canAct = CanSubmit();
        var signature = (state, canAct, _resultPresented, _pending, _confirmLeave);
        if (_actionsSignature == signature)
            return;
        _actionsSignature = signature;
        var canControl = HasControl(state);
        ShootSelf.Disabled = ShootOpponent.Disabled = !canAct;
        LeaveButton.Disabled = !canControl && !state.Finished || state.Finished && !_resultPresented;
        LeaveButton.Text = Loc.GetString(_confirmLeave ? "roulette-confirm-leave" : "roulette-leave");
        ShotActions.Visible = InventoryRow.Visible = !_resultPresented;
        Result.Visible = _resultPresented;
        AgainButton.Visible = state.Solo && canControl;
        AgainButton.Disabled = BackButton.Disabled = _pending;
        if (_resultPresented)
        {
            var won = state.Winner == state.Seat;
            ResultTitle.Text = Loc.GetString(won ? "roulette-won" : "roulette-lost");
            ResultTitle.FontColorOverride = won ? RoulettePalette.Heal : RoulettePalette.Damage;
            ResultScore.Text = $"{_shownWins[state.Seat]} : {_shownWins[1 - state.Seat]}";
            ResultScore.FontColorOverride = Color.White;
        }
        foreach (var (item, controls) in _itemButtons)
        {
            var count = state.Items[state.Seat].Count(i => i == item);
            controls.Count.Visible = count > 0;
            controls.Count.Text = count.ToString();
            var reason = count == 0 ? "roulette-item-empty" : !canAct ? "roulette-item-wait" : item switch
            {
                RouletteItem.Cigarettes when state.Health[state.Seat] >= state.MaxHealth => "roulette-full-health",
                RouletteItem.Saw when state.Sawed[state.Seat] => "roulette-already-sawed",
                RouletteItem.Handcuffs when !state.CanCuff => "roulette-cuffs-used",
                RouletteItem.Magnifier when state.HasInspectedShell => "roulette-already-known",
                _ => null,
            };
            controls.Disabled = reason != null;
            controls.ToolTip = Loc.GetString($"roulette-item-{ItemKey(item)}") + "\n" +
                Loc.GetString($"roulette-item-{ItemKey(item)}-help") + (reason == null ? string.Empty : "\n" + Loc.GetString(reason));
            controls.Display.Modulate = count == 0 ? Color.White.WithAlpha(0.5f) : Color.White;
            var opponentCount = state.Items[1 - state.Seat].Count(i => i == item);
            var opponent = _opponentSlots[item];
            opponent.Visible = opponentCount > 0;
            opponent.Count.Text = $"{opponentCount}";
        }
    }

    private void UpdateTurnLabel()
    {
        if (_state is not { Game: not 0 } state)
            return;
        string? key = null;
        var seconds = 0;
        if (!state.Connected)
            key = "roulette-disconnected";
        else if (!HasControl(state) && !state.Finished)
            key = "roulette-spectating";
        else if (_pending)
            key = "roulette-awaiting";
        else if (!state.Finished && !state.Transitioning && _currentCue == null && _cueQueue.Count == 0 && _timing.CurTime >= state.ReadyAt)
        {
            if (state.Solo)
                key = state.Turn == state.Seat ? "roulette-turn-you-solo" : "roulette-turn-other-solo";
            else
            {
                key = state.Turn == state.Seat ? "roulette-turn-you" : "roulette-turn-other";
                seconds = Math.Max(0, (int) Math.Ceiling((state.Deadline - _timing.CurTime).TotalSeconds));
            }
        }
        if (_turnSignature == (key, seconds))
            return;
        _turnSignature = (key, seconds);
        TurnPanel.Visible = key != null;
        if (key != null)
            TurnLabel.Text = Loc.GetString(key, ("seconds", seconds));
    }

    private void SendSpeakerSettings(bool? enabled = null)
    {
        _nextSpeakerHeartbeat = _timing.CurTime + TimeSpan.FromSeconds(10);
        _nextSpeakerChange = _timing.CurTime + TimeSpan.FromSeconds(0.25);
        _speakerDirty = false;
        var active = enabled ?? SpeakerRequested;
        if (!active && !_speakerActive)
            return;
        _speakerActive = active;
        SendAudio?.Invoke(new RouletteAudioMessage(active,
            MusicVolume.Value / 100, SoundVolume.Value / 100, _cfg.GetCVar(RouletteCVars.MusicTrack)));
    }
}
