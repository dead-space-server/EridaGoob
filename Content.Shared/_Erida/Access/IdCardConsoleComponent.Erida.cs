// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared.Access.Components;

public sealed partial class IdCardConsoleComponent
{
    [DataField, AutoNetworkedField]
    public bool IncludeJobAccess;

    /// <summary>
    /// The last processed <see cref="EditTargetIdMessage"/>, sent back so its author can drop the edits the server has already applied.
    /// </summary>
    [ViewVariables]
    public NetEntity? LastEditActor;

    [ViewVariables]
    public uint LastEditSequence;

    public enum CardEdit : byte
    {
        FullName,
        JobTitle,
        Preset,
        Access,
        AllAccess,
    }

    [Serializable, NetSerializable]
    public sealed class EditTargetIdMessage(NetEntity target, CardEdit edit, uint sequence, string value = "",
        bool enabled = false) : BoundUserInterfaceMessage
    {
        public readonly NetEntity Target = target;
        public readonly CardEdit Edit = edit;
        public readonly uint Sequence = sequence;
        public readonly string Value = value;
        public readonly bool Enabled = enabled;
    }
}
