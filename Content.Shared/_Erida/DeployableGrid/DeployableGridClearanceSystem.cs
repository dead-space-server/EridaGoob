// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared._Lavaland.DeployableGrid;
using Robust.Shared.Map.Components;

namespace Content.Shared._Erida.DeployableGrid;

/// <summary>
/// Lets deployable grids ignore marked decor and removes it under the deployed grid.
/// </summary>
public sealed class DeployableGridClearanceSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;

    /// <summary>
    /// Area the grid will occupy when deployed from the given world position.
    /// </summary>
    public Box2 GetDeployBox(DeployableGridComponent comp, Vector2 worldPos)
    {
        var origin = (worldPos + comp.Offset).Rounded();
        return new Box2(origin, origin + comp.BoxSize);
    }

    /// <summary>
    /// Whether the area has anchored entities that cannot be cleared.
    /// </summary>
    public bool IsBlocked(Entity<MapGridComponent> planet, Box2 box)
    {
        foreach (var uid in _map.GetAnchoredEntities(planet, planet.Comp, box))
        {
            if (!HasComp<DeployableGridClearableComponent>(uid))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Deletes all clearable decor in the area.
    /// </summary>
    public void ClearDecor(EntityUid planet, Box2 box)
    {
        if (!TryComp<MapGridComponent>(planet, out var grid))
            return;

        foreach (var uid in _map.GetAnchoredEntities(planet, grid, box))
        {
            if (HasComp<DeployableGridClearableComponent>(uid))
                QueueDel(uid);
        }
    }
}
