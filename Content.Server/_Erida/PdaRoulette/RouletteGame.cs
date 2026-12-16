// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared._Erida.PdaRoulette;
using Robust.Shared.Random;

namespace Content.Server._Erida.PdaRoulette;

/// <summary>Server-only rules. The cartridge exposes a filtered snapshot, never this shell queue.</summary>
internal sealed class RouletteGame
{
    public readonly int Id;
    public readonly EntityUid?[] Cards;
    public readonly EntityUid?[] Actors;
    public readonly RoulettePortrait[] Portraits;
    public readonly List<RouletteItem>[] Items = { new(), new() };
    public readonly int[] Health = new int[2];
    public readonly int[] Wins = new int[2];
    public readonly bool[] Cuffed = new bool[2];
    public readonly bool[] Sawed = new bool[2];
    public readonly bool?[] KnownShell = new bool?[2];
    private readonly List<bool> _shells = new();
    private readonly IRobustRandom _random;
    private bool _usedCuffs;
    private int _fallenSeat = -1;
    public int Revision;
    public int Round = 1;
    public int Turn;
    public int Winner = -1;
    public int MaxHealth => Round + 1;
    public bool Finished => Winner >= 0;
    public bool Solo => Cards[1] == null;
    public int Live => _shells.Count(s => s);
    public int Blank => _shells.Count - Live;
    public bool CanCuff => !_usedCuffs && !Cuffed[1 - Turn];
    public readonly List<RouletteCue> Cues = new();
    public TimeSpan ReadyAt;
    public bool Transitioning;
    private int _nextCue;
    public int LastScheduledCue;
    public TimeSpan Deadline;
    public TimeSpan NextBotAction;
    public TimeSpan NextConnectCheck;
    public TimeSpan? DisconnectedSince;

    public RouletteGame(int id, EntityUid card, EntityUid actor, RoulettePortrait player,
        EntityUid? opponentCard, EntityUid? opponentActor, RoulettePortrait opponent, IRobustRandom random)
    {
        Id = id;
        Cards = new EntityUid?[] { card, opponentCard };
        Actors = new EntityUid?[] { actor, opponentActor };
        Portraits = new[] { player, opponent };
        _random = random;
        Emit(RouletteCueType.Intro, 0, 0);
        StartRound();
    }

    private void StartRound()
    {
        Health[0] = Health[1] = MaxHealth;
        Items[0].Clear();
        Items[1].Clear();
        Cuffed[0] = Cuffed[1] = Sawed[0] = Sawed[1] = false;
        _usedCuffs = false;
        Turn = (Round - 1) % 2;
        if (_fallenSeat >= 0)
            Emit(RouletteCueType.Revive, _fallenSeat, _fallenSeat, MaxHealth);
        _fallenSeat = -1;
        Emit(RouletteCueType.RoundStart, Turn, Turn, MaxHealth);
        Reload();
    }

    private void Reload()
    {
        _shells.Clear();
        var count = _random.Next(2, 9);
        var live = _random.Next(1, count);
        for (var i = 0; i < count; i++)
            _shells.Add(i < live);
        _random.Shuffle(_shells);
        KnownShell[0] = KnownShell[1] = null;
        var amount = _random.Next(2, 5);
        for (var seat = 0; seat < 2; seat++)
        {
            for (var i = 0; i < amount && Items[seat].Count < RoulettePresentation.MaxItems; i++)
                Items[seat].Add((RouletteItem) _random.Next(5));
        }
        Emit(RouletteCueType.Reload, Turn, Turn, live: live, blank: count - live);
    }

    public bool CanAct(int seat, RouletteAction action, RouletteItem item)
    {
        if (Finished || Transitioning || seat != Turn)
            return false;
        if (action is RouletteAction.ShootSelf or RouletteAction.ShootOpponent)
            return true;
        if (action != RouletteAction.UseItem || !Items[seat].Contains(item))
            return false;
        return item switch
        {
            RouletteItem.Magnifier => KnownShell[seat] == null,
            RouletteItem.Cigarettes => Health[seat] < MaxHealth,
            RouletteItem.Saw => !Sawed[seat],
            RouletteItem.Handcuffs => CanCuff,
            RouletteItem.Beer => true,
            _ => false,
        };
    }

    public bool TryAct(int seat, RouletteAction action, RouletteItem item = default)
    {
        if (!CanAct(seat, action, item))
            return false;
        Revision++;
        if (action == RouletteAction.UseItem)
        {
            Items[seat].Remove(item);
            switch (item)
            {
                case RouletteItem.Magnifier:
                    KnownShell[seat] = _shells[0];
                    Emit(RouletteCueType.Magnifier, seat, seat, _shells[0] ? 1 : 0);
                    break;
                case RouletteItem.Beer:
                    var shell = TakeShell();
                    Emit(RouletteCueType.Beer, seat, seat, shell ? 1 : 0);
                    if (_shells.Count == 0)
                        Reload();
                    break;
                case RouletteItem.Cigarettes:
                    Health[seat]++;
                    Emit(RouletteCueType.Cigarettes, seat, seat, 1);
                    break;
                case RouletteItem.Saw:
                    Sawed[seat] = true;
                    Emit(RouletteCueType.Saw, seat, seat);
                    break;
                case RouletteItem.Handcuffs:
                    Cuffed[1 - seat] = true;
                    _usedCuffs = true;
                    Emit(RouletteCueType.Handcuffs, seat, 1 - seat);
                    break;
            }
            return true;
        }

        var target = action == RouletteAction.ShootSelf ? seat : 1 - seat;
        if (_random.Prob(0.12f))
            Emit(RouletteCueType.Aim, seat, target);
        var isLive = TakeShell();
        var damage = Sawed[seat] ? 2 : 1;
        Sawed[seat] = false;
        Emit(isLive ? RouletteCueType.Live : RouletteCueType.Blank, seat, target, isLive ? damage : 0);
        if (isLive)
            Health[target] = Math.Max(0, Health[target] - damage);
        if (Health[target] == 0)
        {
            _fallenSeat = target;
            Emit(RouletteCueType.Death, seat, target);
            var winner = 1 - target;
            Wins[winner]++;
            Emit(RouletteCueType.RoundWon, winner, winner);
            if (Wins[winner] == 2)
                Finish(winner);
            else
            {
                Transitioning = true;
            }
            return true;
        }
        if (isLive || target != seat)
        {
            if (Cuffed[1 - seat])
            {
                Cuffed[1 - seat] = false;
                Emit(RouletteCueType.Skip, seat, 1 - seat);
            }
            else
            {
                Turn = 1 - seat;
                _usedCuffs = false;
                Emit(RouletteCueType.Pass, seat, Turn);
            }
        }
        if (_shells.Count == 0)
            Reload();
        return true;
    }

    private bool TakeShell()
    {
        var shell = _shells[0];
        _shells.RemoveAt(0);
        KnownShell[0] = KnownShell[1] = null;
        return shell;
    }

    public void Finish(int winner)
    {
        if (Finished)
            return;
        Winner = winner;
        Transitioning = false;
        Revision++;
        Emit(RouletteCueType.MatchWon, winner, winner);
    }

    private void Emit(RouletteCueType type, int actor, int target, int value = 0, int live = 0, int blank = 0)
    {
        Cues.Add(new RouletteCue(++_nextCue, type, actor, target, value, Round, live, blank));
        if (Cues.Count > 24)
            Cues.RemoveAt(0);
    }

    public bool TryAdvanceRound(TimeSpan now)
    {
        if (!Transitioning || now < ReadyAt || Finished)
            return false;
        Transitioning = false;
        Round++;
        Revision++;
        StartRound();
        return true;
    }

    public void BotAct()
    {
        // Deliberately use public counts and the bot's own inspected shell, never _shells[0].
        var seat = Turn;
        foreach (var item in new[] { RouletteItem.Cigarettes, RouletteItem.Magnifier, RouletteItem.Handcuffs })
        {
            if (TryAct(seat, RouletteAction.UseItem, item))
                return;
        }
        var live = KnownShell[seat] ?? (Blank == 0 ? true : Live == 0 ? false : (bool?) null);
        if (live != false && TryAct(seat, RouletteAction.UseItem, RouletteItem.Saw))
            return;
        if (live == false && Sawed[seat] && TryAct(seat, RouletteAction.UseItem, RouletteItem.Beer))
            return;
        TryAct(seat, live == false || live == null && Blank > Live && _random.Prob(0.65f)
            ? RouletteAction.ShootSelf : RouletteAction.ShootOpponent);
    }

}
