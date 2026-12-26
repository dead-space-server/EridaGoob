// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Erida.Upload;

namespace Content.Server.Administration.Managers;

public sealed partial class AdminManager
{
    internal void BlockDeprecatedUploadCommands()
    {
        foreach (var command in ChunkedUploadConstants.DeprecatedEngineUploadCommands)
        {
            _commandPermissions.AdminCommands.Remove(command);
            _commandPermissions.AnyCommands.Remove(command);
        }
    }
}
