// SPDX-License-Identifier: MIT

using Content.Client._Erida.Manifest;
using Content.Client.Eui;
using Content.Client.Lobby;
using Content.Shared.CrewManifest;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Client.State;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client.CrewManifest;

[UsedImplicitly]
public sealed class CrewManifestEui : BaseEui
{
    // Erida start
    [Dependency] private readonly IStateManager _state = default!;

    private readonly BaseWindow _window;
    private readonly Action<string, CrewManifestEntries?> _populate;
    // Erida end

    public CrewManifestEui()
    {
        // Erida start
        if (_state.CurrentState is LobbyState)
        {
            var window = new EridaCrewManifestWindow();
            _window = window;
            _populate = window.Populate;
        }
        else
        {
            var window = new CrewManifestUi();
            _window = window;
            _populate = window.Populate;
        }
        // Erida end

        _window.OnClose += () =>
        {
            SendMessage(new CloseEuiMessage());
        };
    }

    public override void Opened()
    {
        base.Opened();

        _window.OpenCentered();
    }

    public override void Closed()
    {
        base.Closed();

        _window.Close();
    }

    public override void HandleState(EuiStateBase state)
    {
        base.HandleState(state);

        if (state is not CrewManifestEuiState cast)
        {
            return;
        }

        _populate(cast.StationName, cast.Entries); // Erida edit
    }
}
