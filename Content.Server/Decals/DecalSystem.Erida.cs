// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Shared.Map.Components;

namespace Content.Server.Decals;

public sealed partial class DecalSystem
{
    /// <summary>
    /// Offset from new grid tile indices to old grid tile indices after a split.
    /// The engine moves the split grid origin close to its tiles, so indices are not preserved.
    /// </summary>
    private Vector2 GetSplitTileOffset(EntityUid oldGrid, EntityUid newGrid)
    {
        var tileSize = Comp<MapGridComponent>(oldGrid).TileSize;
        var newOrigin = _transform.GetWorldPosition(newGrid);
        var local = Vector2.Transform(newOrigin, _transform.GetInvWorldMatrix(oldGrid)) / tileSize;

        return new Vector2(MathF.Round(local.X), MathF.Round(local.Y));
    }
}
