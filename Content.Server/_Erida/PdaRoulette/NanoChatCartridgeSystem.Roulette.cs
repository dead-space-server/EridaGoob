// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._DV.CartridgeLoader.Cartridges;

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
}
