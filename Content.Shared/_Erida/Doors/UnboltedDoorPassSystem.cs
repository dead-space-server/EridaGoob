// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Doors.Components;
using Content.Shared.Tools.Components;
using Robust.Shared.Physics.Events;

namespace Content.Shared._Erida.Doors;

/// <summary>
/// Cancels collisions with doors that have <see cref="DoorBoltComponent"/> when they are neither bolted nor welded.
/// </summary>
public sealed partial class UnboltedDoorPassSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnPreventCollide(Entity<UnboltedDoorPassComponent> ent, ref PreventCollideEvent args)
    {
        if (args.Cancelled
            || !TryComp<DoorBoltComponent>(args.OtherEntity, out var bolt)
            || bolt.BoltsDown
            || TryComp<WeldableComponent>(args.OtherEntity, out var weldable) && weldable.IsWelded)
            return;

        args.Cancelled = true;
    }
}
