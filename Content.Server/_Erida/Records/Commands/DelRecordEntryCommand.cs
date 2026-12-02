// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from https://github.com/DeltaV-Station/Delta-v/blob/adb7ed93166a930609d5b708bdcd159eb74d7f11/Content.Server/_CD/Records/Commands/DelRecordEntryCommand.cs

using Content.Server.Administration;
using Content.Shared._Erida.Records;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Erida.Records.Commands;

[AdminCommand(AdminFlags.Ban)]
public sealed class DelRecordEntryCommand : IConsoleCommand
{
    [Dependency] private readonly IEntityManager _entManager = default!;

    public string Command => "delrecordentry";

    public string Description =>
        "Resets the records of the given entity to the default values. This is not saved to the database and only lasts until the round is over";

    public string Help => $"{Command} <entity> <recordType> <index>";
    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 3)
        {
            shell.WriteLine($"Not enough arguments.\n{Help}");
            return;
        }

        if (!NetEntity.TryParse(args[0], out var uidNet) || !_entManager.TryGetEntity(uidNet, out var uid))
        {
            shell.WriteLine($"Invalid entity id.");
            return;
        }

        if (!Enum.TryParse<CharacterRecordType>(args[1], out var ty))
        {
            shell.WriteLine($"Invalid entry type.");
            return;
        }

        if (!int.TryParse(args[2], out var idx))
        {
            shell.WriteLine($"Invalid index.");
            return;
        }

        // Erida start
        if (!_entManager.System<CharacterRecordsSystem>().DelEntry(uid.Value, ty, idx))
            shell.WriteError("No such record entry.");
        // Erida end
    }

}
