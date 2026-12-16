// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.CartridgeLoader;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Erida.PdaRoulette;

[Serializable, NetSerializable]
public enum RouletteAction : byte
{
    Refresh, Solo, Invite, Accept, Decline, CancelInvite, Leave, ShootSelf, ShootOpponent, UseItem,
}

[Serializable, NetSerializable]
public enum RouletteItem : byte { Magnifier, Beer, Cigarettes, Saw, Handcuffs }

[Serializable, NetSerializable]
public enum RouletteCueType : byte
{
    RoundStart, Reload, Live, Blank, Magnifier, Beer, Cigarettes, Saw, Handcuffs, Skip, RoundWon, MatchWon, Intro, Pass, Death, Revive, Aim,
}

/// <summary>Ordered presentation events. A shot and its resulting victory are separate events.</summary>
[Serializable, NetSerializable]
public sealed class RouletteCue(int id, RouletteCueType type, int actor, int target, int value, int round,
    int live = 0, int blank = 0)
{
    public readonly int Id = id;
    public readonly RouletteCueType Type = type;
    public readonly int Actor = actor;
    public readonly int Target = target;
    public readonly int Value = value;
    public readonly int Round = round;
    public readonly int Live = live;
    public readonly int Blank = blank;
    public TimeSpan At;

    public RouletteCue ForViewer(int seat) => new(Id, Type, Actor, Target,
        Type == RouletteCueType.Magnifier && Actor != seat ? -1 : Value, Round, Live, Blank) { At = At };
}

[Serializable, NetSerializable]
public sealed class RouletteAudioMessage(bool enabled, float music, float effects, int track) : CartridgeMessageEvent
{
    public readonly bool Enabled = enabled;
    public readonly float Music = music;
    public readonly float Effects = effects;
    public readonly int Track = track;
}

[Serializable, NetSerializable]
public sealed class RouletteMessage(RouletteAction action, int game = 0, int revision = 0,
    uint number = 0, int invitation = 0, RouletteItem item = default, NetEntity? card = null) : CartridgeMessageEvent
{
    public readonly NetEntity? Card = card;
    public readonly RouletteAction Action = action;
    public readonly int Game = game;
    public readonly int Revision = revision;
    public readonly uint Number = number;
    public readonly int Invitation = invitation;
    public readonly RouletteItem Item = item;
}

/// <summary>Public avatar snapshot. Never depends on a remote mob being in the viewer's PVS.</summary>
[Serializable, NetSerializable]
public sealed class RoulettePortrait
{
    public string Name = string.Empty;
    public ProtoId<SpeciesPrototype>? Species;
    public Sex Sex;
    public Color EyeColor;
    public Color SkinColor;
    public float Height = 1f;
    public float Width = 1f;
    public List<Marking> Markings = [];
    public EntProtoId? Prototype;
    public Dictionary<string, EntProtoId> Clothing = [];
}

[Serializable, NetSerializable]
public sealed record RouletteContact(uint Number, string Name);

[Serializable, NetSerializable]
public sealed record RouletteInvitation(int Id, string Name);

[Serializable, NetSerializable]
public sealed class RouletteState : BoundUserInterfaceState
{
    public NetEntity? Card;
    public NetEntity? Controller;
    public bool HasCard => Card.HasValue;
    public bool CanControl;
    public bool Solo;
    public List<RouletteContact> Contacts = new();
    public List<RouletteInvitation> Invitations = new();
    public int OutgoingInvitation;
    public string? OutgoingName;
    public string? Notice;
    public int Game;
    public int Revision;
    public int Seat;
    public int Turn;
    public int Round;
    public int MaxHealth;
    public int[] Health = new int[2];
    public int[] Wins = new int[2];
    public RoulettePortrait[] Portraits = Array.Empty<RoulettePortrait>();
    public List<RouletteItem>[] Items = Array.Empty<List<RouletteItem>>();
    public bool[] Cuffed = new bool[2];
    public bool[] Sawed = new bool[2];
    public bool CanCuff;
    public bool HasInspectedShell;
    public bool Finished;
    public int Winner = -1;
    public bool Connected = true;
    public TimeSpan Deadline;
    public List<RouletteCue> Cues = new();
    public TimeSpan ReadyAt;
    public bool Transitioning;

    public bool SameLobby(RouletteState other) =>
        Game == 0 && other.Game == 0 && Card == other.Card && Notice == other.Notice &&
        OutgoingInvitation == other.OutgoingInvitation && OutgoingName == other.OutgoingName &&
        Contacts.SequenceEqual(other.Contacts) && Invitations.SequenceEqual(other.Invitations);
}
