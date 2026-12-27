// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server.ServerUpdates;

public sealed partial class ServerUpdateManager
{
    private string? _scheduledRestartReason;

    internal void ScheduleRoundEndRestart(string reason)
    {
        _scheduledRestartReason = reason;
        _chatManager.DispatchServerAnnouncement(Loc.GetString("cmd-restartatend-announcement", ("reason", reason)));
    }

    private bool TryShutdownForScheduledRestart()
    {
        if (_scheduledRestartReason is not { } reason)
            return false;

        _server.Shutdown($"Рестарт: {reason}");
        return true;
    }
}
