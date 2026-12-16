// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.UserInterface.Fragments;
using Content.Shared._Erida.PdaRoulette;
using Content.Shared.CartridgeLoader;
using Robust.Client.UserInterface;

namespace Content.Client._Erida.PdaRoulette;

public sealed partial class RouletteUi : UIFragment
{
    private RouletteFragment? _fragment;
    public override Control GetUIFragmentRoot() => _fragment!;

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        _fragment = new RouletteFragment();
        _fragment.Send += message => userInterface.SendMessage(new CartridgeUiMessage(message));
        _fragment.SendAudio += message => userInterface.SendMessage(new CartridgeUiMessage(message));
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is RouletteState roulette)
            _fragment?.UpdateState(roulette);
    }
}
