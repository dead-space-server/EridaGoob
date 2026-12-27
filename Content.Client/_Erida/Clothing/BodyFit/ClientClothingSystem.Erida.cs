// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._Erida.Body;
using Content.Client._Erida.Clothing.BodyFit;
using Content.Client.Inventory;
using Content.Shared._Erida.Body;
using Content.Shared._Erida.Clothing.BodyFit;
using Content.Shared.Clothing.Components;
using Content.Shared.DisplacementMap;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client.Clothing;

internal readonly record struct BodyFitContext(
    OrganChoice? Choice, ProtoId<SpeciesPrototype>? Species, Sex? Sex, BodyFitResult? Result = null)
{
    public string? SlotAboveHands { get; init; }
    public int? EffectiveSize => Result?.Size ?? Choice?.Size;
}

public sealed partial class ClientClothingSystem
{
    [Dependency] private readonly ClothingBodyFitSystem _bodyFit = default!;

    private static readonly string[] BodyFitSlots = ["underweart", Jumpsuit, "outerClothing", "belt", "back"];
    private static readonly string[] ChestClothingSlots = [Jumpsuit, "outerClothing", "underweart"];
    private readonly HashSet<EntityUid> _refreshingBodyFit = [];

    [SubscribeNetworkEvent]
    private void OnBodyFitCleanup(RoundRestartCleanupEvent args) => _refreshingBodyFit.Clear();

    internal void RestoreAfterHideBase(EntityUid uid)
    {
        if (TryComp<InventoryComponent>(uid, out var inventory))
            UpdateAllSlots(uid, inventory);
    }

    internal void RefreshBodyFit(EntityUid uid, BodyVisualComponent visuals, OrganChoice? choice)
    {
        TryComp<HumanoidAppearanceComponent>(uid, out var human);
        var next = new BodyFitContext(choice, human?.Species, human?.Sex);
        if (next != (visuals.Fit with { Result = null, SlotAboveHands = null }))
            RecomputeBodyFit(uid, visuals, next);
    }

    internal bool IsChestCoveredByClothing(EntityUid uid)
    {
        TryComp<SpriteComponent>(uid, out var sprite);
        TryComp<InventorySlotsComponent>(uid, out var slots);
        var species = CompOrNull<HumanoidAppearanceComponent>(uid)?.Species;
        var choice = CompOrNull<BodyVisualComponent>(uid)?.Fit.Choice;

        foreach (var slot in ChestClothingSlots)
        {
            if (!_inventorySystem.TryGetSlotEntity(uid, slot, out var item))
                continue;

            var hasLayers = false;
            if (sprite != null && slots != null && slots.VisualLayerKeys.TryGetValue(slot, out var keys))
            {
                var proto = Prototype(item.Value);
                foreach (var key in keys)
                {
                    if (key.EndsWith("-displacement", StringComparison.Ordinal)
                        || !_sprite.LayerMapTryGet((uid, sprite), key, out var index, false)
                        || sprite[index] is not SpriteComponent.Layer layer
                        || IsOverlayLayer(key, layer.ShaderPrototype))
                        continue;

                    hasLayers = true;
                    if (!layer.Visible || layer.ActualRsi is not { } rsi || !layer.State.IsValid)
                        continue;

                    var state = layer.State.ToString()!;
                    if (proto != null && species is { } speciesId && choice is { } body)
                    {
                        var actual = new BodyFitLayer(proto.ID, slot, state, rsi.Path, index, true,
                            IsClosedTop(slot, state));
                        if (_bodyFit.TryGetCoverage(speciesId, body, actual, out var coverage))
                        {
                            if (coverage == BodyFitCoverage.Full)
                                return true;
                            continue;
                        }
                    }

                    if (slot == "underweart" || IsClosedTop(slot, state))
                        return true;
                }
            }

            if (hasLayers)
                continue;

            // Equip events can fire before RenderEquipment populates VisualLayerKeys.
            if (TryComp<ClothingComponent>(item.Value, out var clothing)
                && IsOpenPrefix(slot, clothing.EquippedPrefix))
                continue;

            return true;
        }

        return false;
    }

    private bool OnBodyFitSlotChanged(EntityUid uid, string slot)
    {
        if (Array.IndexOf(BodyFitSlots, slot) < 0 || _refreshingBodyFit.Contains(uid)
            || !TryComp<BodyVisualComponent>(uid, out var visuals))
            return false;

        var previousSize = visuals.Fit.EffectiveSize;
        var redrawn = RecomputeBodyFit(uid, visuals, visuals.Fit, slot);
        var sizeChanged = previousSize != visuals.Fit.EffectiveSize;
        if (sizeChanged || slot is Jumpsuit or "outerClothing" or "underweart")
        {
            var ev = new BodyFitClothingChangedEvent(slot, sizeChanged);
            RaiseLocalEvent(uid, ref ev);
        }

        return redrawn;
    }

    private static DisplacementData? NativeMap(InventoryComponent inventory, Sex? sex, string slot)
    {
        var maps = sex switch
        {
            Sex.Male when inventory.MaleDisplacements.Count > 0 => inventory.MaleDisplacements,
            Sex.Female when inventory.FemaleDisplacements.Count > 0 => inventory.FemaleDisplacements,
            _ => inventory.Displacements,
        };
        return maps.GetValueOrDefault(slot);
    }

    private BodyFitMap? MapFor(BodyFitContext context, BodyFitLayer layer, DisplacementData? original) =>
        context is { Species: { } species, Choice: { } choice, Result: { } result }
            ? _bodyFit.SelectMapSpec(species, choice, result, layer, original)
            : null;

    private bool MapChanged(InventoryComponent inventory, BodyFitLayer layer, BodyFitContext before, BodyFitContext after)
    {
        if ((before.SlotAboveHands == layer.Slot) != (after.SlotAboveHands == layer.Slot))
            return true;

        var oldNative = NativeMap(inventory, before.Sex, layer.Slot);
        var newNative = NativeMap(inventory, after.Sex, layer.Slot);
        var oldMap = MapFor(before, layer, oldNative);
        var newMap = MapFor(after, layer, newNative);
        return oldMap != newMap || newMap == null && oldNative != newNative;
    }

    private bool RecomputeBodyFit(EntityUid uid, BodyVisualComponent visuals, BodyFitContext next,
        string? renderedSlot = null)
    {
        var previous = visuals.Fit;
        if (next.Choice == null && previous.Result == null
            || !TryComp<SpriteComponent>(uid, out var sprite)
            || !TryComp<InventorySlotsComponent>(uid, out var slots)
            || !TryComp<InventoryComponent>(uid, out var inventory))
        {
            visuals.Fit = next with { Result = null, SlotAboveHands = null };
            return false;
        }

        List<BodyFitLayer> layers = [];
        BodyFitLayer? closedSuit = null;
        BodyFitLayer? underwear = null;
        foreach (var slot in BodyFitSlots)
        {
            if (!_inventorySystem.TryGetSlotEntity(uid, slot, out var item)
                || Prototype(item.Value) is not { } proto
                || !slots.VisualLayerKeys.TryGetValue(slot, out var keys))
                continue;

            foreach (var key in keys)
            {
                if (key.EndsWith("-displacement", StringComparison.Ordinal)
                    || !_sprite.LayerMapTryGet((uid, sprite), key, out var index, false)
                    || sprite[index] is not SpriteComponent.Layer layer
                    || IsOverlayLayer(key, layer.ShaderPrototype)
                    || layer.ActualRsi is not { } rsi || !layer.State.IsValid)
                    continue;

                var state = layer.State.ToString()!;
                // Resolve coverage in inventory order even when the fitted top draws above the hands.
                if (slot is "underweart" or Jumpsuit && _sprite.LayerMapTryGet((uid, sprite), slot, out var anchor, false))
                    index = anchor;

                var actual = new BodyFitLayer(proto.ID, slot, state, rsi.Path, index,
                    layer.Visible, IsClosedTop(slot, state));
                layers.Add(actual);
                if (slot == "underweart" && layer.Visible)
                    underwear = actual;
                if (slot == Jumpsuit && layer.Visible && actual.ClosedTop)
                    closedSuit = actual;
            }
        }

        next = next with
        {
            Result = next.Species is { } species ? _bodyFit.Resolve(species, next.Choice, layers) : null,
        };
        next = next with
        {
            SlotAboveHands = (closedSuit ?? underwear) is { } top
                && MapFor(next, top, NativeMap(inventory, next.Sex, top.Slot)) != null
                    ? top.Slot
                    : null,
        };
        visuals.Fit = next;
        if (previous == next)
            return false;

        // Layers are grouped by slot. Render once on the first changed map in each group.
        var redrawn = false;
        string? lastSlot = null;
        _refreshingBodyFit.Add(uid);
        try
        {
            foreach (var layer in layers)
            {
                if (!layer.Visible || layer.Slot == lastSlot || !MapChanged(inventory, layer, previous, next)
                    || !_inventorySystem.TryGetSlotEntity(uid, layer.Slot, out var item))
                    continue;

                lastSlot = layer.Slot;
                redrawn |= renderedSlot == layer.Slot;
                RenderEquipment(uid, item.Value, layer.Slot);
            }
        }
        finally
        {
            _refreshingBodyFit.Remove(uid);
        }

        return redrawn;
    }

    private int BodyFitAnchor(EntityUid uid, SpriteComponent sprite, string slot, int original)
    {
        if (!TryComp<BodyVisualComponent>(uid, out var visuals) || visuals.Fit.SlotAboveHands != slot)
            return original;

        // Shoes follow the entire glove group, even when gloves are equipped after the top.
        if (_sprite.LayerMapTryGet((uid, sprite), "shoes", out var shoes, false) && shoes > original)
            return shoes - 1;

        return _sprite.LayerMapTryGet((uid, sprite), HumanoidVisualLayers.Face, out var face, false)
            && face > original ? face - 1 : original;
    }

    private const string FunkyStainLayerMarker = "-enum.StainVisualLayers.Layer-";

    private DisplacementData? SelectBodyFit(EntityUid uid, EntityUid item, string slot, string key,
        SpriteComponent.Layer layer, int index, string? shader, DisplacementData? original,
        DisplacementData? inherited = null)
    {
        if (IsFunkyStainLayer(key))
            return layer.Visible && IsCompatibleShader(shader) ? inherited : null;

        if (Array.IndexOf(BodyFitSlots, slot) < 0 || !IsCompatibleShader(shader) || !layer.Visible
            || !TryComp<BodyVisualComponent>(uid, out var visuals)
            || visuals.Fit is not { Species: { } species, Choice: { } choice, Result: { } result }
            || Prototype(item) is not { } prototype || layer.ActualRsi is not { } rsi || !layer.State.IsValid)
            return null;

        var state = layer.State.ToString()!;
        var actual = new BodyFitLayer(prototype.ID, slot, state, rsi.Path, index,
            layer.Visible, IsClosedTop(slot, state));
        return _bodyFit.SelectMap(species, choice, result, actual, original);
    }

    private static bool IsCompatibleShader(string? shader) => shader == null || IsOverlayShader(shader);

    private static bool IsOverlayLayer(string key, string? shader) =>
        IsOverlayShader(shader) || IsFunkyStainLayer(key);

    private static bool IsFunkyStainLayer(string key) =>
        key.Contains(FunkyStainLayerMarker, StringComparison.Ordinal);

    private static bool IsOverlayShader(string? shader) => shader is "Stain" or "StainUV";

    private static bool IsClosedTop(string slot, string state)
    {
        if (slot == Jumpsuit)
            return !state.StartsWith("folded-equipped-", StringComparison.Ordinal);

        if (slot == "outerClothing")
            return !state.StartsWith("open-equipped-", StringComparison.Ordinal);

        return false;
    }

    private static bool IsOpenPrefix(string slot, string? prefix) =>
        (slot == Jumpsuit && prefix == "folded")
        || (slot == "outerClothing" && prefix == "open");
}

[ByRefEvent]
public readonly record struct BodyFitClothingChangedEvent(string Slot, bool SizeChanged);
