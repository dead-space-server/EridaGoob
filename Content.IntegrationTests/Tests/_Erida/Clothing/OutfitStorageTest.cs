// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._Erida.Clothing;
using Content.Server.Clothing.Systems;
using Content.Shared.Inventory;
using Content.Shared.Roles;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Erida.Clothing;

/// <summary>
/// Checks that job outfits fill the backpack, whether it comes from the starting gear or the loadout.
/// </summary>
[TestFixture]
[TestOf(typeof(OutfitStorageSystem))]
public sealed class OutfitStorageTest
{
    [TestCase("BlueshieldOfficerGear")]
    [TestCase("ChiefEngineerGear")]
    [TestCase("HoPGear")]
    [TestCase("BlueShieldOfficerGearDebug")]
    public async Task OutfitFillsBackpack(string gearId)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var gear = server.ResolveDependency<IPrototypeManager>().Index<StartingGearPrototype>(gearId);

        List<string> errors = [];

        await server.WaitPost(() =>
        {
            var mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.System<OutfitSystem>().SetOutfit(mob, gearId);

            if (!entMan.System<InventorySystem>().TryGetSlotEntity(mob, "back", out var back)
                || !entMan.TryGetComponent<StorageComponent>(back, out var storage))
            {
                errors.Add($"{gearId}: no backpack");
                return;
            }

            var stored = storage.Container.ContainedEntities
                .Select(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID)
                .ToList();

            foreach (var item in gear.Storage["back"])
            {
                var count = stored.Count(id => id == item.Id);
                if (count != 1)
                    errors.Add($"{gearId}: expected 1 {item}, got {count}");
            }
        });

        await pair.CleanReturnAsync();

        Assert.That(errors, Is.Empty, "\n" + string.Join("\n", errors));
    }
}
