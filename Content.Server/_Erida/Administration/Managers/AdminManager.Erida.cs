// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server.Administration.Managers;

public sealed partial class AdminManager
{
    /// <summary>
    /// Commands disabled on FULL_RELEASE builds for all players, including HOST.
    /// Includes cvar because it can override external executable paths (e.g. FFmpeg).
    /// </summary>
    internal static readonly string[] BlockedCommands =
        ["scsi", "csi", "sudo", "cvar", "vvinvoke", "loadprototype"];

    internal bool ExecutionBlocked { get; private set; }

    internal void BlockExecution()
    {
        ExecutionBlocked = true;
        foreach (var command in BlockedCommands)
        {
            _commandPermissions.AdminCommands.Remove(command);
        }
    }

    internal static bool IsLoginHostUser(string userName, string hostUser)
    {
        return !string.IsNullOrWhiteSpace(hostUser) && userName == hostUser;
    }
}
