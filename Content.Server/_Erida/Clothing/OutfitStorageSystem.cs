// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Inventory;
using Content.Shared.Roles;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;

namespace Content.Server._Erida.Clothing;

/// <summary>
/// Fills the storage of outfits whose backpack comes from the job loadout instead of the starting gear.
/// </summary>
public sealed class OutfitStorageSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedStorageSystem _storage = default!;

    private const string BackSlot = "back";

    /// <summary>
    /// Puts the starting gear storage into the items worn by the target.
    /// Does nothing if the starting gear has its own backpack, because it is already filled.
    /// </summary>
    public void FillLoadoutStorage(EntityUid target, StartingGearPrototype gear)
    {
        if (!string.IsNullOrEmpty(((IEquipmentLoadout) gear).GetGear(BackSlot)))
            return;

        var coords = Transform(target).Coordinates;

        foreach (var (slot, items) in gear.Storage)
        {
            if (!_inventory.TryGetSlotEntity(target, slot, out var container)
                || !TryComp<StorageComponent>(container, out var storage))
                continue;

            foreach (var item in items)
            {
                _storage.Insert(container.Value, Spawn(item, coords), out _, storageComp: storage, playSound: false);
            }
        }
    }
}
