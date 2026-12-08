// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server._DV.CartridgeLoader.Cartridges;
using Content.Server.CartridgeLoader;
using Content.Shared._DV.NanoChat;
using Content.Shared._Erida.PdaRoulette;
using Content.Shared.CartridgeLoader;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Erida.PdaRoulette;

public sealed partial class RouletteCartridgeSystem : EntitySystem
{
    [Dependency] private readonly CartridgeLoaderSystem _loader = default!;
    [Dependency] private readonly NanoChatCartridgeSystem _chat = default!;
    [Dependency] private readonly SharedNanoChatSystem _nanoChat = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;
    private readonly Dictionary<int, RouletteGame> _games = new();
    private readonly Dictionary<EntityUid, int> _seats = new();
    private readonly Dictionary<int, Invitation> _invitations = new();
    private int _nextId;
    private TimeSpan _nextUpdate;

    private sealed record Invitation(int Id, EntityUid Sender, EntityUid Recipient, EntityUid Actor,
        string SenderName, string RecipientName, TimeSpan Expires);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RouletteCartridgeComponent, CartridgeUiReadyEvent>(OnReady);
        SubscribeLocalEvent<RouletteCartridgeComponent, CartridgeMessageEvent>(OnMessage);
        SubscribeLocalEvent<RouletteCartridgeComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
    }

    private void OnCleanup(RoundRestartCleanupEvent ev)
    {
        CleanupAudio();
        _games.Clear();
        _seats.Clear();
        _invitations.Clear();
        _nextUpdate = TimeSpan.Zero;
    }

    private void OnReady(Entity<RouletteCartridgeComponent> ent, ref CartridgeUiReadyEvent args)
    {
        ent.Comp.Notice = null;
        UpdateUi(ent, args.Loader);
    }

    private bool TryGetCard(EntityUid loader, out Entity<NanoChatCardComponent> card)
    {
        card = default;
        if (!TryComp<PdaComponent>(loader, out var pda) ||
            !TryComp<NanoChatCardComponent>(pda.ContainedId, out var comp))
            return false;
        card = (pda.ContainedId!.Value, comp);
        return true;
    }

    private bool IsBusy(EntityUid card) =>
        _seats.TryGetValue(card, out var id) && _games.TryGetValue(id, out var game) && !game.Finished;

    private bool TryGetLoader(EntityUid card, out EntityUid loader, out Entity<RouletteCartridgeComponent> program)
    {
        loader = default;
        program = default;
        if (!TryComp<NanoChatCardComponent>(card, out var chat) || chat.PdaUid is not { } pda ||
            !TryGetCard(pda, out var inserted) || inserted.Owner != card ||
            !_loader.TryGetProgram<RouletteCartridgeComponent>(pda, out var uid, out var comp))
            return false;
        loader = pda;
        program = (uid.Value, comp);
        return true;
    }

    private bool CanConnect(EntityUid first, EntityUid second)
    {
        return TryGetLoader(first, out var loader, out _) && TryGetLoader(second, out var otherLoader, out _) &&
               TryComp<NanoChatCardComponent>(second, out var card) && card.Number is { } number &&
               TryComp<NanoChatCardComponent>(first, out var firstCard) && firstCard.Number is { } firstNumber &&
               _chat.TryGetGameRecipient(loader, number, out var actual) && actual == second &&
               _chat.TryGetGameRecipient(otherLoader, firstNumber, out var reverse) && reverse == first;
    }

    private void OnMessage(Entity<RouletteCartridgeComponent> ent, ref CartridgeMessageEvent args)
    {
        if (args is RouletteAudioMessage audio)
        {
            UpdateAudioSettings(ent, audio);
            return;
        }
        if (args is not RouletteMessage message || !TryGetEntity(args.LoaderUid, out var loader))
            return;
        if (_timing.CurTime < ent.Comp.NextAction)
        {
            ent.Comp.RefreshPending = true;
            return;
        }
        ent.Comp.NextAction = _timing.CurTime + TimeSpan.FromSeconds(0.15);
        ent.Comp.Notice = null;
        if (!TryGetCard(loader.Value, out var card) ||
            message.Action != RouletteAction.Refresh && message.Card != GetNetEntity(card.Owner))
        {
            UpdateUi(ent, loader.Value);
            return;
        }
        switch (message.Action)
        {
            case RouletteAction.Solo:
                if (!IsBusy(card) && _seats.GetValueOrDefault(card) == message.Game)
                {
                    StartGame(card, message.Actor, null, null);
                    return;
                }
                break;
            case RouletteAction.Invite:
                TryInvite(ent, loader.Value, card, message);
                break;
            case RouletteAction.Accept:
                TryAccept(ent, card, message);
                break;
            case RouletteAction.Decline:
            case RouletteAction.CancelInvite:
                if (_invitations.TryGetValue(message.Invitation, out var invitation) &&
                    (message.Action == RouletteAction.Decline && invitation.Recipient == card.Owner ||
                     message.Action == RouletteAction.CancelInvite && invitation.Sender == card.Owner))
                    _invitations.Remove(invitation.Id);
                break;
            case RouletteAction.Leave:
                if (_seats.TryGetValue(card, out var currentGame) && currentGame == message.Game)
                    Leave(card, message.Actor);
                break;
            case RouletteAction.ShootSelf:
            case RouletteAction.ShootOpponent:
            case RouletteAction.UseItem:
                if (TryPlay(card, message))
                    return;
                break;
        }
        UpdateUi(ent, loader.Value);
    }

    private bool CanInvite(Entity<RouletteCartridgeComponent> ent, EntityUid loader,
        Entity<NanoChatCardComponent> card, RouletteMessage message, out EntityUid recipient)
    {
        recipient = default;
        if (!(card.Comp.Number != message.Number && _nanoChat.GetRecipients((card, card.Comp)).ContainsKey(message.Number) &&
               !IsBusy(card) && _timing.CurTime >= ent.Comp.NextInvite &&
               !_invitations.Values.Any(i => i.Sender == card.Owner) &&
               _chat.TryGetGameRecipient(loader, message.Number, out recipient) &&
               TryGetLoader(recipient, out _, out _) && !IsBusy(recipient)))
            return false;
        var target = recipient;
        return _invitations.Values.Count(i => i.Recipient == target) < 4;
    }

    private void TryInvite(Entity<RouletteCartridgeComponent> ent, EntityUid loader,
        Entity<NanoChatCardComponent> card, RouletteMessage message)
    {
        if (!CanInvite(ent, loader, card, message, out var recipient))
        {
            ent.Comp.Notice = Loc.GetString("roulette-unavailable");
            return;
        }
        ent.Comp.NextInvite = _timing.CurTime + TimeSpan.FromSeconds(10);
        var invite = new Invitation(++_nextId, card, recipient, message.Actor,
            Identity.Name(message.Actor, EntityManager), _nanoChat.GetRecipients((card, card.Comp))[message.Number].Name,
            _timing.CurTime + TimeSpan.FromSeconds(60));
        _invitations.Add(invite.Id, invite);
        if (TryGetLoader(recipient, out var target, out _))
            _loader.SendNotification(target, Loc.GetString("roulette-title"),
                Loc.GetString("roulette-invite-notification", ("name", invite.SenderName)));
    }

    private void TryAccept(Entity<RouletteCartridgeComponent> ent, Entity<NanoChatCardComponent> card,
        RouletteMessage message)
    {
        if (!_invitations.TryGetValue(message.Invitation, out var invite) || invite.Recipient != card.Owner ||
            invite.Expires <= _timing.CurTime || IsBusy(card) || IsBusy(invite.Sender) ||
            !Exists(invite.Actor) || invite.Actor == message.Actor || !CanConnect(invite.Sender, card))
        {
            ent.Comp.Notice = Loc.GetString("roulette-unavailable");
            return;
        }
        _invitations.Remove(invite.Id);
        StartGame(invite.Sender, invite.Actor, card, message.Actor);
    }

    private void StartGame(EntityUid card, EntityUid actor, EntityUid? opponentCard, EntityUid? opponentActor)
    {
        Leave(card, actor);
        if (opponentCard is { } other)
            Leave(other, opponentActor!.Value);
        var opponent = opponentActor is { } target ? Portrait(target) : DealerPortrait();
        var game = new RouletteGame(++_nextId, card, actor, Portrait(actor), opponentCard,
            opponentActor, opponent, _random);
        _games.Add(game.Id, game);
        _seats[card] = game.Id;
        if (opponentCard is { } second)
            _seats[second] = game.Id;
        foreach (var invitation in _invitations.Values.ToArray())
        {
            if (invitation.Sender == card || invitation.Recipient == card ||
                invitation.Sender == opponentCard || invitation.Recipient == opponentCard)
                _invitations.Remove(invitation.Id);
        }
        SchedulePresentation(game);
        ResetDeadline(game);
        NotifyGame(game, "roulette-match-ready");
        UpdateGame(game);
    }

    private void Leave(EntityUid card, EntityUid actor)
    {
        if (!_seats.TryGetValue(card, out var id) || !_games.TryGetValue(id, out var game))
            return;
        var seat = game.Cards[0] == card ? 0 : 1;
        // A stolen PDA may not resign its original participant's game.
        if (!game.Finished && game.Actors[seat] != actor)
            return;
        _seats.Remove(card);
        if (game.Cards[1 - seat] is not { } other || _seats.GetValueOrDefault(other) != id)
        {
            RemoveGame(game);
            return;
        }
        if (!game.Finished)
        {
            game.Finish(1 - seat);
            SchedulePresentation(game);
            ResetDeadline(game);
            UpdateGame(game);
        }
    }

    private bool TryPlay(EntityUid card, RouletteMessage message)
    {
        if (!_seats.TryGetValue(card, out var id) || id != message.Game ||
            !_games.TryGetValue(id, out var game) || game.Revision != message.Revision || _timing.CurTime < game.ReadyAt)
            return false;
        var seat = game.Cards[0] == card ? 0 : 1;
        if (game.Actors[seat] != message.Actor || seat != game.Turn || game.Transitioning || game.Finished)
            return false;
        if (!game.Solo && (!Exists(game.Actors[1 - seat]) || game.DisconnectedSince != null || _timing.CurTime >= game.Deadline ||
            !CanConnect(game.Cards[0]!.Value, game.Cards[1]!.Value)))
            return false;
        var oldTurn = game.Turn;
        var oldRound = game.Round;
        if (!game.TryAct(seat, message.Action, message.Item))
            return false;
        SchedulePresentation(game);
        // Items do not extend a player's turn indefinitely.
        if (game.Turn != oldTurn || game.Round != oldRound || game.Finished)
            ResetDeadline(game);
        else
            game.Deadline += game.ReadyAt - _timing.CurTime;
        game.NextBotAction = game.ReadyAt + TimeSpan.FromSeconds(0.6);
        UpdateGame(game);
        if (game.Turn != oldTurn && !game.Finished)
            NotifyGame(game, "roulette-your-turn", game.Turn);
        return true;
    }

    private void ResetDeadline(RouletteGame game)
    {
        var start = _timing.CurTime > game.ReadyAt ? _timing.CurTime : game.ReadyAt;
        game.Deadline = start + TimeSpan.FromSeconds(game.Finished ? 300 : 120);
        game.NextBotAction = game.ReadyAt + TimeSpan.FromSeconds(0.6);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateAudio();
        if (_timing.CurTime < _nextUpdate)
            return;
        _nextUpdate = _timing.CurTime + TimeSpan.FromSeconds(1);
        foreach (var invite in _invitations.Values.ToArray())
        {
            if (invite.Expires <= _timing.CurTime || !Exists(invite.Actor) || !Exists(invite.Sender) || !Exists(invite.Recipient))
                _invitations.Remove(invite.Id);
        }
        foreach (var game in _games.Values.ToArray())
        {
            if (game.Solo && (!Exists(game.Cards[0]) || !Exists(game.Actors[0])))
            {
                RemoveGame(game);
                continue;
            }
            if (game.Finished)
            {
                if (game.Deadline <= _timing.CurTime)
                    RemoveGame(game);
                continue;
            }
            if (!game.Solo)
            {
                if (!Exists(game.Actors[0]) || !Exists(game.Actors[1]) || !Exists(game.Cards[0]) || !Exists(game.Cards[1]) ||
                    game.DisconnectedSince is { } since && _timing.CurTime - since >= TimeSpan.FromSeconds(60))
                {
                    foreach (var card in game.Cards)
                    {
                        if (card is { } uid && TryGetLoader(uid, out _, out var program))
                            program.Comp.Notice = Loc.GetString("roulette-match-expired");
                    }
                    RemoveGame(game);
                    continue;
                }
                if (!CanConnect(game.Cards[0]!.Value, game.Cards[1]!.Value))
                {
                    game.DisconnectedSince ??= _timing.CurTime;
                    continue;
                }
                if (game.DisconnectedSince is { } lost)
                {
                    game.Deadline += _timing.CurTime - lost;
                    game.DisconnectedSince = null;
                }
                if (!game.Transitioning && _timing.CurTime >= game.ReadyAt && game.Deadline <= _timing.CurTime)
                {
                    game.Finish(1 - game.Turn);
                    SchedulePresentation(game);
                    ResetDeadline(game);
                }
            }
            if (game.TryAdvanceRound(_timing.CurTime))
            {
                SchedulePresentation(game);
                ResetDeadline(game);
                UpdateGame(game);
                if (!game.Solo)
                    NotifyGame(game, "roulette-your-turn", game.Turn);
            }
            if (game.Solo && !game.Transitioning && game.Turn == 1 && game.NextBotAction <= _timing.CurTime)
            {
                game.BotAct();
                SchedulePresentation(game);
                ResetDeadline(game);
            }
        }
        // Refresh only visible roulette programs; background state must not replace another app's BUI state.
        var query = EntityQueryEnumerator<ActiveUserInterfaceComponent, CartridgeLoaderComponent>();
        while (query.MoveNext(out var loader, out _, out var device))
        {
            if (device.ActiveProgram is { } program && TryComp<RouletteCartridgeComponent>(program, out var comp) &&
                _ui.IsUiOpen(loader, PdaUiKey.Key))
                UpdateUi((program, comp), loader, comp.RefreshPending);
        }
    }

    private void NotifyGame(RouletteGame game, string message, int? onlySeat = null)
    {
        for (var i = 0; i < 2; i++)
        {
            if (onlySeat != null && onlySeat != i || game.Cards[i] is not { } card || !TryGetLoader(card, out var loader, out _))
                continue;
            _loader.SendNotification(loader, Loc.GetString("roulette-title"), Loc.GetString(message));
        }
    }

    private void RemoveGame(RouletteGame game)
    {
        _games.Remove(game.Id);
        foreach (var card in game.Cards)
        {
            if (card is { } uid && _seats.GetValueOrDefault(uid) == game.Id)
                _seats.Remove(uid);
        }
    }

    private void UpdateGame(RouletteGame game)
    {
        foreach (var card in game.Cards)
        {
            if (card is not { } uid || _seats.GetValueOrDefault(uid) != game.Id ||
                !TryGetLoader(uid, out var loader, out var program) ||
                !TryComp<CartridgeLoaderComponent>(loader, out var device) || device.ActiveProgram != program.Owner ||
                !_ui.IsUiOpen(loader, PdaUiKey.Key))
                continue;
            UpdateUi(program, loader);
        }
    }

    private void UpdateUi(Entity<RouletteCartridgeComponent> ent, EntityUid loader, bool force = true)
    {
        ent.Comp.RefreshPending = false;
        _ui.TryGetUiState<BoundUserInterfaceState>(loader, PdaUiKey.Key, out var current);
        var previous = current as RouletteState;
        if (!TryGetCard(loader, out var card))
        {
            if (force || previous is not { HasCard: false } || previous.Notice != ent.Comp.Notice)
                _loader.UpdateCartridgeUiState(loader, new RouletteState { Notice = ent.Comp.Notice });
            return;
        }
        if (_seats.TryGetValue(card, out var id) && _games.TryGetValue(id, out var game))
        {
            var seat = game.Cards[0] == card.Owner ? 0 : 1;
            var canControl = _ui.IsUiOpen(loader, PdaUiKey.Key, game.Actors[seat]!.Value);
            if (!force && previous is not null && previous.Game == id && previous.Seat == seat &&
                previous.Revision == game.Revision && previous.Connected == (game.DisconnectedSince == null) &&
                previous.Deadline == game.Deadline && previous.CanControl == canControl && previous.Notice == ent.Comp.Notice)
                return;

            var match = MatchState(game, seat, canControl, GetNetEntity(card.Owner));
            match.Notice = ent.Comp.Notice;
            _loader.UpdateCartridgeUiState(loader, match);
            return;
        }

        var state = new RouletteState { Card = GetNetEntity(card.Owner), Notice = ent.Comp.Notice };
        foreach (var (number, contact) in _nanoChat.GetRecipients((card, card.Comp)).OrderBy(c => c.Value.Name))
        {
            if (number != card.Comp.Number)
                state.Contacts.Add(new RouletteContact(number, contact.Name));
        }
        foreach (var invitation in _invitations.Values)
        {
            if (invitation.Recipient == card.Owner)
                state.Invitations.Add(new RouletteInvitation(invitation.Id, invitation.SenderName));
            if (invitation.Sender == card.Owner)
            {
                state.OutgoingInvitation = invitation.Id;
                state.OutgoingName = invitation.RecipientName;
            }
        }
        if (force || previous == null || !state.SameLobby(previous))
            _loader.UpdateCartridgeUiState(loader, state);
    }

    private static RouletteState MatchState(RouletteGame game, int seat, bool canControl, NetEntity card)
    {
        return new RouletteState
        {
            Card = card,
            Game = game.Id,
            Revision = game.Revision,
            Seat = seat,
            Solo = game.Solo,
            CanControl = canControl,
            Turn = game.Turn,
            Round = game.Round,
            MaxHealth = game.MaxHealth,
            Health = (int[]) game.Health.Clone(),
            Wins = (int[]) game.Wins.Clone(),
            Portraits = game.Portraits,
            Items = new[] { new List<RouletteItem>(game.Items[0]), new List<RouletteItem>(game.Items[1]) },
            Cuffed = (bool[]) game.Cuffed.Clone(),
            Sawed = (bool[]) game.Sawed.Clone(),
            CanCuff = game.CanCuff,
            HasInspectedShell = canControl && game.KnownShell[seat].HasValue,
            Finished = game.Finished,
            Winner = game.Winner,
            Connected = game.DisconnectedSince == null,
            Deadline = game.Deadline,
            Cues = game.Cues.Select(c => c.ForViewer(canControl ? seat : -1)).ToList(),
            ReadyAt = game.ReadyAt,
            Transitioning = game.Transitioning,
        };
    }

    private RoulettePortrait Portrait(EntityUid actor)
    {
        var portrait = new RoulettePortrait { Name = Identity.Name(actor, EntityManager) };
        if (!TryComp<HumanoidAppearanceComponent>(actor, out var humanoid))
        {
            portrait.Prototype = MetaData(actor).EntityPrototype?.ID;
            return portrait;
        }
        var markings = humanoid.MarkingSet.Markings.Values.SelectMany(m => m).Select(m => new Marking(m)).ToList();
        var appearance = new HumanoidCharacterAppearance("HairBald", Color.Black, "FacialHairShaved", Color.Black,
            humanoid.EyeColor, humanoid.SkinColor, markings);
        portrait.Profile = HumanoidCharacterProfile.DefaultWithSpecies(humanoid.Species)
            .WithName(portrait.Name).WithSex(humanoid.Sex).WithCharacterAppearance(appearance)
            .WithHeight(humanoid.Height).WithWidth(humanoid.Width);
        foreach (var slot in new[] { "jumpsuit", "outerClothing", "head", "mask", "eyes", "gloves", "shoes" })
        {
            if (_inventory.TryGetSlotEntity(actor, slot, out var item) && MetaData(item.Value).EntityPrototype is { } prototype)
                portrait.Clothing[slot] = prototype.ID;
        }
        return portrait;
    }

    private RoulettePortrait DealerPortrait()
    {
        return new RoulettePortrait
        {
            Name = Loc.GetString("roulette-dealer"),
            Profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCharacterAppearance(
                new HumanoidCharacterAppearance("HairBald", Color.Black, "FacialHairShaved", Color.Black,
                    Color.FromHex("#a84931"), Color.FromHex("#88877c"), new List<Marking>())),
            Clothing = new Dictionary<string, EntProtoId>
            {
                { "jumpsuit", "ClothingUniformJumpsuitColorBlack" },
                { "outerClothing", "ClothingOuterCoatGentle" },
            },
        };
    }
}
