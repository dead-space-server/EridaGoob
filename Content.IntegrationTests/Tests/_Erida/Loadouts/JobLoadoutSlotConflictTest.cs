// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server.Station.Systems;
using Content.Shared.Clothing;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Erida.Loadouts;

/// <summary>
/// Checks that job equipment never competes for one slot, otherwise the extra items drop under the spawned player.
/// </summary>
[TestFixture]
[TestOf(typeof(StationSpawningSystem))]
public sealed class JobLoadoutSlotConflictTest
{
    /// <summary>
    /// Starting gear must not use a slot that a loadout can fill, and required groups must not share a slot.
    /// </summary>
    [Test]
    public async Task NoSlotConflicts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var entMan = server.EntMan;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();
        var deps = server.ResolveDependency<IDependencyCollection>();
        var whitelist = entMan.System<EntityWhitelistSystem>();

        SortedDictionary<string, SortedSet<string>> errors = [];

        await server.WaitPost(() =>
        {
            Dictionary<string, EntityUid> items = [];

            foreach (var species in protoMan.EnumeratePrototypes<SpeciesPrototype>().Where(s => s.RoundStart))
            {
                if (!protoMan.Index(species.Prototype).TryComp<InventoryComponent>(out var inventory, factory))
                    continue;

                var slots = protoMan.Index<InventoryTemplatePrototype>(inventory.TemplateId).Slots;
                var profile = HumanoidCharacterProfile.DefaultWithSpecies(species.ID);

                foreach (var (job, role) in EnumerateJobs(protoMan))
                {
                    var loadout = new RoleLoadout(role.ID);
                    loadout.SetDefault(profile, null, protoMan);

                    protoMan.TryIndex(job.StartingGear, out var gear);

                    foreach (var slot in slots)
                    {
                        Dictionary<string, string> groups = [];

                        foreach (var groupId in role.Groups)
                        {
                            var group = protoMan.Index(groupId);

                            foreach (var loadoutId in group.Loadouts)
                            {
                                if (!loadout.IsValid(profile, null, loadoutId, deps, out _)
                                    || !FillsSlot(protoMan.Index(loadoutId), slot))
                                    continue;

                                if (Wears(gear, slot))
                                    AddError($"{job.ID}: starting gear {gear!.ID} and loadout {loadoutId} ({groupId}) both use {slot.Name}", species.ID);

                                if (group.MinLimit > 0)
                                    groups.TryAdd(groupId, loadoutId);
                            }
                        }

                        if (groups.Count > 1)
                            AddError($"{job.ID}: required groups {string.Join(", ", groups.Keys)} share {slot.Name}", species.ID);
                    }
                }
            }

            foreach (var item in items.Values)
            {
                entMan.DeleteEntity(item);
            }

            void AddError(string error, string speciesId)
            {
                if (!errors.TryGetValue(error, out var affected))
                    errors[error] = affected = [];

                affected.Add(speciesId);
            }

            bool FillsSlot(LoadoutPrototype loadout, SlotDefinition slot)
            {
                protoMan.TryIndex(loadout.StartingGear, out var loadoutGear);
                return Wears(loadout, slot) || Wears(loadoutGear, slot);
            }

            // Items that fail the slot whitelist are deleted on spawn, so they never conflict.
            bool Wears(IEquipmentLoadout? equipment, SlotDefinition slot)
            {
                var id = equipment?.GetGear(slot.Name);
                if (string.IsNullOrEmpty(id))
                    return false;

                if (slot.Whitelist == null)
                    return true;

                if (!items.TryGetValue(id, out var item))
                    items[id] = item = entMan.Spawn(id);

                return whitelist.IsWhitelistPass(slot.Whitelist, item);
            }
        });

        await pair.CleanReturnAsync();

        Assert.That(errors, Is.Empty, "\n" + string.Join("\n", errors.Select(e => $"{e.Key} ({string.Join(", ", e.Value)})")));
    }

    /// <summary>
    /// A player spawned with the default loadout has nothing left on the floor.
    /// </summary>
    [TestCase("Human")]
    [TestCase("Vox")]
    [TestCase("Plasmaman")]
    public async Task DefaultLoadoutDropsNothing(string species)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var spawning = entMan.System<StationSpawningSystem>();

        List<string> errors = [];

        await server.WaitPost(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies(species);

            foreach (var (job, _) in EnumerateJobs(protoMan))
            {
                var mob = spawning.SpawnPlayerMob(map.GridCoords, job.ID, profile, station: null);

                List<EntityUid> dropped = [];
                var query = entMan.EntityQueryEnumerator<ItemComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out _, out var xform))
                {
                    if (xform.ParentUid == map.Grid.Owner && !entMan.IsQueuedForDeletion(uid))
                        dropped.Add(uid);
                }

                foreach (var uid in dropped)
                {
                    errors.Add($"{job.ID}: {entMan.ToPrettyString(uid)} dropped on spawn");
                    entMan.DeleteEntity(uid);
                }

                entMan.DeleteEntity(mob);
            }
        });

        await pair.CleanReturnAsync();

        Assert.That(errors, Is.Empty, "\n" + string.Join("\n", errors));
    }

    private static IEnumerable<(JobPrototype Job, RoleLoadoutPrototype Role)> EnumerateJobs(IPrototypeManager protoMan)
    {
        foreach (var job in protoMan.EnumeratePrototypes<JobPrototype>())
        {
            if (job.JobEntity == null
                && protoMan.TryIndex<RoleLoadoutPrototype>(LoadoutSystem.GetJobPrototype(job.ID), out var role))
                yield return (job, role);
        }
    }
}
