// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Numerics;
using Content.Server._Lavaland.DeployableGrid;
using Content.Shared._Erida.DeployableGrid;
using Content.Shared._Lavaland.DeployableGrid;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Erida.DeployableGrid;

/// <summary>
/// Checks that shelter capsules deploy over clearable decor and are blocked by everything else anchored.
/// </summary>
[TestFixture]
[TestOf(typeof(DeployableGridClearanceSystem))]
public sealed class ShelterDeployTest
{
    [TestCase("ShelterCapsule", 60.5f, null, true)]
    [TestCase("ShelterCapsule", 0.5f, null, true)]
    [TestCase("ShelterCapsule", 60.5f, "FloraAshSprouts", true)]
    [TestCase("ShelterCapsule", 60.5f, "BasaltTwo", true)]
    [TestCase("ShelterCapsule", 60.5f, "FruitCactus", true)]
    [TestCase("ShelterCapsule", 60.5f, "WallRockBasalt", false)]
    [TestCase("ShelterCapsule", 60.5f, "FloorLavaEntity", false)]
    [TestCase("ShelterCapsuleLuxury", 60.5f, "SerakaMushroom", true)]
    [TestCase("ShelterCapsuleLuxury", 0.5f, "Lavashroom", true)]
    [TestCase("ShelterCapsuleLuxury", 60.5f, "FloraRockSolid", false)]
    public async Task DeployTest(string capsule, float position, string obstacle, bool expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = entMan.System<SharedMapSystem>();
        var deploy = entMan.System<DeployableGridSystem>();

        var map = EntityUid.Invalid;
        EntityUid? blocker = null;
        List<string> errors = [];

        await server.WaitPost(() =>
        {
            map = mapSys.CreateMap(out _);
            var grid = entMan.EnsureComponent<MapGridComponent>(map);
            var pos = new Vector2(position, position);
            var center = (Vector2i) pos.Floored();

            for (var x = -10; x <= 10; x++)
            {
                for (var y = -10; y <= 10; y++)
                {
                    mapSys.SetTile(map, grid, center + new Vector2i(x, y), new Tile(1));
                }
            }

            var coords = new EntityCoordinates(map, pos);
            if (obstacle != null)
            {
                // Biomes anchor everything they load
                blocker = entMan.SpawnEntity(obstacle, coords.Offset(Vector2.One));
                var xform = entMan.GetComponent<TransformComponent>(blocker.Value);
                if (!xform.Anchored)
                    entMan.System<SharedTransformSystem>().AnchorEntity(blocker.Value, xform);
            }

            var uid = entMan.SpawnEntity(capsule, coords);
            var comp = entMan.GetComponent<DeployableGridComponent>(uid);
            var deployed = deploy.TryDeployShelterCapsule((uid, comp));
            if (deployed != expected)
                errors.Add($"{capsule} at {position} over {obstacle ?? "nothing"}: expected deployed {expected}, got {deployed}");
        });

        await server.WaitRunTicks(1);

        await server.WaitPost(() =>
        {
            if (blocker != null && entMan.Deleted(blocker.Value) != expected)
                errors.Add($"{capsule}: expected {obstacle} deleted {expected}, got {!expected}");

            entMan.DeleteEntity(map);
        });

        await pair.CleanReturnAsync();

        Assert.That(errors, Is.Empty, "\n" + string.Join("\n", errors));
    }
}
