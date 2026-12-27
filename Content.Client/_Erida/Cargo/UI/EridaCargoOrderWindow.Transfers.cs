// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Client.Cargo.Systems;
using Content.Goobstation.Shared.Economy;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Erida.Cargo.UI;

public sealed partial class EridaCargoOrderWindow
{
    private const int WithdrawAction = 0;
    private const int TransferActionId = 1;

    private static readonly TimeSpan AccessCheckInterval = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan FundsRefreshInterval = TimeSpan.FromSeconds(0.2);

    [Dependency] private readonly IGameTiming _timing = default!;

    private readonly List<ProtoId<CargoAccountPrototype>> _destinations = [];
    private readonly AccessReaderSystem _access;
    private readonly CargoSystem _cargo;
    private readonly EntityQuery<StationBankAccountComponent> _bankQuery;
    private readonly EntityQuery<CargoOrderConsoleComponent> _consoleQuery;
    private readonly EntityQuery<AccessReaderComponent> _readerQuery;
    private TimeSpan _nextAccessCheck;
    private TimeSpan _nextFundsRefresh;
    private int? _lastBalance;
    private int _lastReserve;
    private int? _lastCooldown;
    private int _transferLimit;
    private bool _canUseAccount;
    private bool _canToggleLimit;
    private bool _transferUnbounded;

    public event Action<ProtoId<CargoAccountPrototype>?, int>? TransferSubmitted;
    public event Action? TransferLimitToggled;

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var now = _timing.CurTime;
        if (now < _nextFundsRefresh)
            return;

        _nextFundsRefresh = now + FundsRefreshInterval;
        RefreshFunds();
    }

    private void InitializeTransfers()
    {
        TransferAction.AddItem(Loc.GetString("cargo-console-menu-account-action-option-withdraw"), WithdrawAction);
        TransferAction.SelectId(WithdrawAction);
        TransferAction.OnItemSelected += args =>
        {
            TransferAction.SelectId(args.Id);
            UpdateTransferAction();
        };
        Destination.OnItemSelected += args => Destination.SelectId(args.Id);
        TransferAmount.IsValid = value => value >= 0;
        TransferAmount.ValueChanged += _ => UpdateTransferButtons();
        ConfirmTransfer.OnPressed += _ => SubmitTransfer();
        ToggleTransferLimit.OnPressed += _ => TransferLimitToggled?.Invoke();

        SetUnavailableBalance();
        UpdateTransferAction();
    }

    private void RefreshFunds()
    {
        if (_personal)
            return;

        if (_state == null ||
            !_entities.TryGetEntity(_state.Station, out var station) ||
            !_bankQuery.TryComp(station, out var bank) ||
            !_consoleQuery.TryComp(_owner, out var console) ||
            !_cargo.TryGetAccount((station.Value, bank), console.Account, out var balance))
        {
            if (_lastBalance != null)
            {
                _lastBalance = null;
                _lastCooldown = null;
                _nextAccessCheck = TimeSpan.Zero;
                SetUnavailableBalance();
                TransferCooldown.Visible = false;
                UpdateTransferButtons();
            }

            return;
        }

        var reserve = _entities.TryGetComponent<StationEconomyComponent>(station.Value, out var economy) &&
                      economy.TreasuryAccount == console.Account ? economy.Reserve : 0;
        balance = Math.Max(0, balance - reserve);
        var limit = (int) Math.Min(balance, Math.Floor(balance * console.TransferLimit));
        if (_lastBalance != balance || _lastReserve != reserve)
        {
            _lastReserve = reserve;
            Balance.Text = reserve > 0
                ? Loc.GetString("erida-cargo-available", ("amount", Money(balance)))
                : Loc.GetString("erida-cargo-balance", ("balance", Money(balance)));
            ReserveSummary.Visible = reserve > 0;
            ReserveSummary.Text = Loc.GetString("erida-cargo-reserve", ("amount", Money(reserve)));
            ReserveHint.Text = ReserveSummary.Text;
            ReserveHint.Visible = reserve > 0 && MainTabs.CurrentTab != FundsTab;
        }

        if (_lastBalance == null || limit != _transferLimit || _transferUnbounded != console.TransferUnbounded)
        {
            _transferLimit = limit;
            _transferUnbounded = console.TransferUnbounded;
            TransferLimit.Text = Loc.GetString(
                _transferUnbounded ? "erida-cargo-transfer-unrestricted" : "erida-cargo-transfer-limit",
                ("limit", Money(limit)));
            ToggleTransferLimit.Text = Loc.GetString(
                _transferUnbounded ? "erida-cargo-restore-limit" : "erida-cargo-remove-limit");
        }

        _lastBalance = balance;
        if (MainTabs.CurrentTab != FundsTab)
            return;

        var now = _timing.CurTime;
        if (now >= _nextAccessCheck)
        {
            _nextAccessCheck = now + AccessCheckInterval;
            UpdateAccess(console);
        }

        var cooldown = Math.Max(0, (int) Math.Ceiling((console.NextAccountActionTime - now).TotalSeconds));
        if (_lastCooldown != cooldown)
        {
            _lastCooldown = cooldown;
            TransferCooldown.Visible = cooldown > 0;
            if (cooldown > 0)
                TransferCooldown.Text = Loc.GetString("erida-cargo-transfer-cooldown", ("seconds", cooldown));
        }

        var accounts = _cargo.GetAccounts((station.Value, bank));
        if (DestinationsChanged(accounts, console.Account))
            PopulateDestinations(accounts.Keys, console.Account);

        UpdateTransferButtons();
    }

    /// <summary>
    /// Checks access without <see cref="AccessReaderSystem.IsAllowed(EntityUid, EntityUid, AccessReaderComponent?)"/>,
    /// which would write to the console's access log on every poll.
    /// </summary>
    private void UpdateAccess(CargoOrderConsoleComponent console)
    {
        if (_player.LocalEntity is not { } actor)
        {
            _canUseAccount = false;
            _canToggleLimit = false;
            return;
        }

        var items = _access.FindPotentialAccessItems(actor);
        var tags = _access.FindAccessTags(actor, items);
        _access.FindStationRecordKeys(actor, out var keys, items);
        _canUseAccount = !_readerQuery.TryComp(_owner, out var reader) || _access.IsAllowed(tags, keys, _owner, reader);
        var limitAccess = console.RemoveLimitAccess;
        _canToggleLimit = limitAccess.Overlaps(tags);
    }

    private void SetUnavailableBalance()
    {
        ReserveSummary.Visible = false;
        ReserveHint.Visible = false;
        var unavailable = Loc.GetString("erida-cargo-unavailable-value");
        Balance.Text = Loc.GetString("erida-cargo-balance", ("balance", unavailable));
        TransferLimit.Text = Loc.GetString("erida-cargo-transfer-limit", ("limit", unavailable));
    }

    private bool DestinationsChanged(
        IReadOnlyDictionary<ProtoId<CargoAccountPrototype>, int> accounts,
        ProtoId<CargoAccountPrototype> source)
    {
        if (_destinations.Count != accounts.Count - 1)
            return true;

        foreach (var id in _destinations)
        {
            if (id == source || !accounts.ContainsKey(id))
                return true;
        }

        return false;
    }

    private void PopulateDestinations(
        IEnumerable<ProtoId<CargoAccountPrototype>> accounts,
        ProtoId<CargoAccountPrototype> source)
    {
        var previous = SelectedDestination();
        _destinations.Clear();
        Destination.Clear();
        foreach (var id in accounts.Where(id => id != source).OrderBy(id => id.Id, StringComparer.Ordinal))
        {
            var label = _prototypes.TryIndex(id, out var account)
                ? Loc.GetString("erida-cargo-destination-account",
                    ("name", Loc.GetString(account.Name)), ("code", Loc.GetString(account.Code)))
                : id.Id;

            Destination.AddItem(label, _destinations.Count);
            _destinations.Add(id);
        }

        if (_destinations.Count > 0)
        {
            var index = previous is { } selected ? _destinations.IndexOf(selected) : -1;
            Destination.SelectId(Math.Max(index, 0));
            if (TransferAction.ItemCount == 1)
                TransferAction.AddItem(Loc.GetString("cargo-console-menu-account-action-button"), TransferActionId);
        }
        else if (TransferAction.ItemCount > 1)
        {
            TransferAction.SelectId(WithdrawAction);
            TransferAction.RemoveItem(TransferAction.GetIdx(TransferActionId));
        }

        UpdateTransferAction();
    }

    private ProtoId<CargoAccountPrototype>? SelectedDestination()
    {
        if (_destinations.Count == 0)
            return null;

        return _destinations[Destination.SelectedId];
    }

    private void UpdateTransferAction()
    {
        var transfer = TransferAction.SelectedId == TransferActionId;
        DestinationRow.Visible = transfer;
        ConfirmTransfer.Text = Loc.GetString(transfer
            ? "cargo-console-menu-account-action-button"
            : "cargo-console-menu-account-action-option-withdraw");
        UpdateTransferButtons();
    }

    private void UpdateTransferButtons()
    {
        ConfirmTransfer.Disabled = !_canUseAccount || _lastBalance == null || _lastCooldown != 0 ||
                                   TransferAmount.Value <= 0 || TransferAmount.Value > _transferLimit;
        ToggleTransferLimit.Disabled = !_canToggleLimit || _lastBalance == null;
    }

    private void SubmitTransfer()
    {
        RefreshFunds();
        if (ConfirmTransfer.Disabled)
            return;

        var destination = TransferAction.SelectedId == TransferActionId ? SelectedDestination() : null;
        TransferSubmitted?.Invoke(destination, TransferAmount.Value);
    }
}
