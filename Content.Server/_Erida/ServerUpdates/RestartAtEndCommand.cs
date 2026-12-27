// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Administration;
using Content.Server.GameTicking;
using Content.Server.ServerUpdates;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Erida.ServerUpdates;

[AdminCommand(AdminFlags.Host)]
public sealed partial class RestartAtEndCommand : LocalizedEntityCommands
{
    [Dependency] private readonly GameTicker _gameTicker = default!;
    [Dependency] private readonly ServerUpdateManager _serverUpdates = default!;

    public override string Command => "restartatend";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var reason = string.Join(' ', args).Trim();
        if (reason.Length == 0)
        {
            shell.WriteError(Help);
            return;
        }

        if (_gameTicker.RunLevel is not (GameRunLevel.InRound or GameRunLevel.PostRound))
        {
            shell.WriteError(Loc.GetString("shell-can-only-run-while-round-is-active"));
            return;
        }

        _serverUpdates.ScheduleRoundEndRestart(reason);
    }
}
