// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Containers.ItemSlots;
using Content.Shared.CrewManifest;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
using static Content.Shared.Access.Components.IdCardConsoleComponent;

namespace Content.Client._Erida.Access.UI;

[UsedImplicitly]
public sealed class EridaIdCardConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private EridaIdCardConsoleWindow? _window;

    protected override void Open()
    {
        base.Open();
        var window = this.CreateWindow<EridaIdCardConsoleWindow>();
        _window = window;
        window.InitializeConsole(Owner);
        window.OnClose += () => _window = null;
        window.PrivilegedIdButton.OnPressed += _ => SendMessage(new ItemSlotButtonPressedEvent(PrivilegedIdCardSlotId));
        window.TargetIdButton.OnPressed += _ => SendMessage(new ItemSlotButtonPressedEvent(TargetIdCardSlotId));
        window.ManifestButton.OnPressed += _ => SendMessage(new CrewManifestOpenUiMessage());
        window.OnEdit += message => SendMessage(message);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is IdCardConsoleBoundUserInterfaceState cardState)
            _window?.UpdateState(cardState);
    }

    public override void OnProtoReload(PrototypesReloadedEventArgs args)
    {
        base.OnProtoReload(args);
        _window?.ReloadPrototypes();
    }
}
