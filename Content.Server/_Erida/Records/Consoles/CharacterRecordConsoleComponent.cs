// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from https://github.com/DeltaV-Station/Delta-v/blob/adb7ed93166a930609d5b708bdcd159eb74d7f11/Content.Server/_CD/Records/Consoles/CharacterRecordConsoleComponent.cs

using Content.Shared._Erida.Records;
using Content.Shared.StationRecords;

namespace Content.Server._Erida.Records.Consoles;

[RegisterComponent]
public sealed partial class CharacterRecordConsoleComponent : Component
{
    [ViewVariables(VVAccess.ReadOnly)]
    public uint? SelectedIndex { get; set; }

    [ViewVariables(VVAccess.ReadOnly)]
    public StationRecordsFilter? Filter;

    [DataField(required: true), ViewVariables(VVAccess.ReadOnly)]
    public RecordConsoleType ConsoleType;
}
