// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared.Access.Components;

public sealed partial class IdCardConsoleComponent
{
    public enum CardEdit : byte
    {
        FullName,
        JobTitle,
        Preset,
        Access,
        AllAccess,
    }

    [Serializable, NetSerializable]
    public sealed class EditTargetIdMessage(NetEntity target, CardEdit edit, string value = "", bool enabled = false)
        : BoundUserInterfaceMessage
    {
        public readonly NetEntity Target = target;
        public readonly CardEdit Edit = edit;
        public readonly string Value = value;
        public readonly bool Enabled = enabled;
    }
}
