// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Radio;
using Content.Shared._DV.CartridgeLoader.Cartridges;
using Content.Shared.Radio.Components;

namespace Content.Server._DV.CartridgeLoader.Cartridges;

public sealed partial class NanoChatCartridgeSystem
{
    /// <summary>Use NanoChat's actual radio/telecomms delivery contract for PDA game invitations.</summary>
    public bool TryGetGameRecipient(EntityUid loader, uint number, out EntityUid recipient)
    {
        recipient = default;
        if (!_cartridge.TryGetProgram<NanoChatCartridgeComponent>(loader, out var uid, out var comp))
            return false;

        var (failed, recipients) = AttemptMessageDelivery((uid.Value, comp), number);
        // A duplicated number must not silently invite a different card holder.
        if (failed || recipients.Count != 1)
            return false;

        recipient = recipients[0].Owner;
        return true;
    }

    /// <summary>Direct two-way NanoChat radio check between two known PDA/card pairs without scanning all cards.</summary>
    public bool CanConnectGame(EntityUid loaderA, EntityUid cardA, EntityUid loaderB, EntityUid cardB)
    {
        if (!_cartridge.TryGetProgram<NanoChatCartridgeComponent>(loaderA, out var uidA, out var cartA) ||
            !_cartridge.TryGetProgram<NanoChatCartridgeComponent>(loaderB, out var uidB, out var cartB))
            return false;

        if (cartA.Card != cardA || cartB.Card != cardB ||
            !HasComp<ActiveRadioComponent>(uidA.Value) || !HasComp<ActiveRadioComponent>(uidB.Value))
            return false;

        return CanDeliverBetween((uidA.Value, cartA), (uidB.Value, cartB)) &&
               CanDeliverBetween((uidB.Value, cartB), (uidA.Value, cartA));
    }

    private bool CanDeliverBetween(Entity<NanoChatCartridgeComponent> sender, Entity<NanoChatCartridgeComponent> receiver)
    {
        var channel = _prototype.Index(sender.Comp.RadioChannel);
        var sendEv = new RadioSendAttemptEvent(channel, sender);
        RaiseLocalEvent(ref sendEv);
        if (sendEv.Cancelled)
            return false;

        var senderStation = _station.GetOwningStation(sender);
        var receiverStation = _station.GetOwningStation(receiver);
        if (senderStation == null || receiverStation == null)
            return false;

        if (!channel.LongRange && senderStation != receiverStation)
            return false;

        if (!HasActiveServer(senderStation.Value) ||
            receiverStation != senderStation && !HasActiveServer(receiverStation.Value))
            return false;

        var receiveEv = new RadioReceiveAttemptEvent(channel, sender, receiver);
        RaiseLocalEvent(ref receiveEv);
        return !receiveEv.Cancelled;
    }
}
