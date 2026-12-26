// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Administration;

namespace Content.Server.Administration.UI;

public sealed partial class PermissionsEui
{
    private PermissionsEuiState.OnlinePlayerData[] GetOnlinePlayers()
    {
        return _playerManager.Sessions
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Select(s => new PermissionsEuiState.OnlinePlayerData
            {
                UserId = s.UserId,
                UserName = s.Name,
            })
            .ToArray();
    }

    private void SendFeedback(bool isError, string locKey, string? arg = null)
    {
        if (IsShutDown)
            return;

        SendMessage(new PermissionsEuiMsg.ActionFeedback
        {
            IsError = isError,
            LocKey = locKey,
            Arg = arg,
        });
    }
}
