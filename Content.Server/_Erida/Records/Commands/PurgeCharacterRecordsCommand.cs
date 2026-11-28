// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from https://github.com/DeltaV-Station/Delta-v/blob/adb7ed93166a930609d5b708bdcd159eb74d7f11/Content.Server/_CD/Records/Commands/PurgeCharacterRecordsCommand.cs

using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Erida.Records.Commands;

[AdminCommand(AdminFlags.Ban)]
public sealed class PurgeCharacterRecordsCommand : IConsoleCommand
{
    [Dependency] private readonly IEntityManager _entManager = default!;

    public string Command => "purgecharacterrecords";

    public string Description =>
        "Resets the records of the given entity to the default values. This is not saved to the database and only lasts until the round is over";

    public string Help => $"{Command} <entity>";
    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 1)
        {
            shell.WriteLine($"Not enough arguments.\n{Help}");
            return;
        }

        if (!NetEntity.TryParse(args[0], out var uidNet) || !_entManager.TryGetEntity(uidNet, out var uid))
        {
            shell.WriteLine($"Invalid entity id.");
            return;
        }

        // Erida start
        if (!_entManager.System<CharacterRecordsSystem>().ResetRecord(uid.Value))
            shell.WriteError("The entity has no character records.");
        // Erida end
    }

}
