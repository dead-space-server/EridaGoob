// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Economy;
using Content.Shared.Cargo.BUI;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._Erida.Cargo.UI;

[UsedImplicitly]
public sealed class EridaCargoOrderBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private EridaCargoOrderWindow? _window;

    private PersonalOrderBalanceMessage? _balance;

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        if (message is PersonalOrderBalanceMessage balance)
        {
            _balance = balance;
            _window?.SetPersonalBalance(balance);
        }
    }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<EridaCargoOrderWindow>();
        _window.SetConsole(Owner);
        if (_balance != null)
            _window.SetPersonalBalance(_balance);

        _window.OrderSubmitted += message => SendMessage(message);
        _window.OrderApproved += id => SendMessage(new CargoConsoleApproveOrderMessage(id));
        _window.OrderCanceled += id => SendMessage(new CargoConsoleRemoveOrderMessage(id));
        _window.TransferSubmitted += (account, amount) => SendMessage(new CargoConsoleWithdrawFundsMessage(account, amount));
        _window.TransferLimitToggled += () => SendMessage(new CargoConsoleToggleLimitMessage());

        if (State is CargoConsoleInterfaceState state)
            _window.SetState(state);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is CargoConsoleInterfaceState cargoState)
            _window?.SetState(cargoState);
    }
}
