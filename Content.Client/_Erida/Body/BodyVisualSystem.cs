// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Client._Erida.Clothing.BodyFit;
using Content.Client.Clothing;
using Content.Client.Humanoid;
using Content.Shared._Erida.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Events;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Erida.Body;

[RegisterComponent]
public sealed partial class BodyVisualComponent : Component
{
    // Only dolls have a preview. Live bodies always read their replicated containers.
    public InitialBody? Preview;
    internal BodyFitContext Fit;
    internal InitialBody? AppliedBody;
    public bool ProsthesesOnly;
    public bool HidBase;
    public readonly List<string> AddedLayers = [];
    public readonly Dictionary<SpriteComponent.Layer, BodyLimbSlot> Pickable = [];
}

/// <summary>Compose profile previews and installed anatomy at the same sprite anchors.</summary>
public sealed partial class BodyVisualSystem : EntitySystem
{
    [Dependency] private readonly ClientClothingSystem _clothing = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IComponentFactory _factory = default!;
    [Dependency] private readonly IConfigurationManager _config = default!;
    [Dependency] private readonly MarkingManager _markings = default!;
    [Dependency] private readonly SpriteSystem _sprites = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly SharedBodySystem _body = default!;
    [Dependency] private readonly HumanoidAppearanceSystem _humanoid = default!;

    public const string PenisLayer = "erida-penis";
    public const string VulvaLayer = "erida-vulva";
    public const string BreastsLayer = "erida-breasts";
    public const string BreastsBehindLayer = "erida-breasts-behind";
    private const string DetachedLayer = "erida-organ";
    private static readonly BodyLimbSlot[] Slots = Enum.GetValues<BodyLimbSlot>();
    private static readonly HumanoidVisualLayers[] Anchors =
    [
        HumanoidVisualLayers.RArm, HumanoidVisualLayers.LArm,
        HumanoidVisualLayers.RHand, HumanoidVisualLayers.LHand,
        HumanoidVisualLayers.RLeg, HumanoidVisualLayers.LLeg,
        HumanoidVisualLayers.RFoot, HumanoidVisualLayers.LFoot,
    ];

    private readonly HashSet<EntityUid> _pending = [];
    private readonly HashSet<EntityUid> _redraw = [];

    public static HumanoidVisualLayers Anchor(BodyLimbSlot slot) => Anchors[(int)slot];
    public static string LayerKey(BodyLimbSlot slot, int layer) => $"erida-{slot}-{layer}";

    public void SetPreview(EntityUid uid, HumanoidCharacterProfile profile)
    {
        if (IsClientSide(uid))
            EnsureComp<BodyVisualComponent>(uid).Preview = BodyCustomizationRules.Resolve(profile, _prototypes, _factory);
    }

    public void RefreshDetachedOrgans()
    {
        var query = AllEntityQuery<BodyVisualComponent, OrganComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out _, out var organ, out var sprite))
        {
            if (organ.Body == null && !TerminatingOrDeleted(uid))
                DrawDetachedOrgan((uid, sprite));
        }
    }

    public void Queue(EntityUid uid) => _pending.Add(uid);

    [SubscribeNetworkEvent]
    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        _pending.Clear();
        _redraw.Clear();
    }

    [SubscribeLocalEvent]
    private void OnAdded(Entity<HumanoidAppearanceComponent> ent, ref BodyPartAddedEvent args) => Queue(ent);

    [SubscribeLocalEvent]
    private void OnRemoved(Entity<HumanoidAppearanceComponent> ent, ref BodyPartRemovedEvent args) => Queue(ent);

    [SubscribeLocalEvent]
    private void OnEquip(Entity<HumanoidAppearanceComponent> ent, ref DidEquipEvent args)
    {
        SyncCoverage(ent, args.Slot);
    }

    [SubscribeLocalEvent]
    private void OnUnequip(Entity<HumanoidAppearanceComponent> ent, ref DidUnequipEvent args)
    {
        SyncCoverage(ent, args.Slot);
    }

    private void SyncCoverage(Entity<HumanoidAppearanceComponent> ent, string slot)
    {
        // Jumpsuit and outer clothing notify after their actual layers are available.
        if (slot is not ("underweart" or "underwearb" or "legs" or "jumpsuit" or "outerClothing")
            || !TryComp<BodyVisualComponent>(ent, out var visual)
            || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        if (slot == "underweart")
            SyncBreastLayers((ent.Owner, ent.Comp, sprite), visual);
        else
            SyncGroinLayers((ent.Owner, ent.Comp, sprite), visual);
    }

    [SubscribeLocalEvent]
    private void OnClothingChanged(Entity<BodyVisualComponent> ent, ref BodyFitClothingChangedEvent args)
    {
        if (!ent.Comp.HidBase && TryComp<HumanoidAppearanceComponent>(ent, out var humanoid)
            && TryComp<SpriteComponent>(ent, out var sprite))
            SyncBreastLayers((ent.Owner, humanoid, sprite), ent.Comp, args.SizeChanged || args.Slot == "underweart");
    }

    [SubscribeLocalEvent]
    private void OnHumanoidRemoved(Entity<HumanoidAppearanceComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent) || !TryComp<BodyVisualComponent>(ent, out var visuals))
            return;

        if (TryComp<SpriteComponent>(ent, out var sprite))
            Clear((ent.Owner, sprite), visuals);

        _clothing.RefreshBodyFit(ent, visuals, null);
    }

    [SubscribeLocalEvent]
    private void OnBreastsChanged(Entity<BreastAppearanceComponent> ent, ref AfterAutoHandleStateEvent args) => Queue(ent);

    [SubscribeLocalEvent]
    private void OnBreastsRemoved(Entity<BreastAppearanceComponent> ent, ref ComponentShutdown args) => Queue(ent);

    [SubscribeLocalEvent]
    private void OnOrganAdded(Entity<EridaPenisComponent> ent, ref OrganAddedToBodyEvent args) => Queue(args.Body);

    [SubscribeLocalEvent]
    private void OnOrganAdded(Entity<EridaVulvaComponent> ent, ref OrganAddedToBodyEvent args) => Queue(args.Body);

    [SubscribeLocalEvent]
    private void OnOrganRemoved(Entity<EridaPenisComponent> ent, ref OrganRemovedEvent args) => Removed(ent, args.OldBody);

    [SubscribeLocalEvent]
    private void OnOrganRemoved(Entity<EridaVulvaComponent> ent, ref OrganRemovedEvent args) => Removed(ent, args.OldBody);

    private void Removed(EntityUid organ, EntityUid? body)
    {
        if (body != null)
            Queue(body.Value);
        Queue(organ);
    }

    [SubscribeLocalEvent]
    private void OnDetachedColor(Entity<DetachedOrganAppearanceComponent> ent, ref AfterAutoHandleStateEvent args) => Queue(ent);

    [SubscribeLocalEvent]
    private void OnShape(Entity<EridaPenisComponent> ent, ref AfterAutoHandleStateEvent args) => Queue(ent);

    [SubscribeLocalEvent]
    private void OnShape(Entity<EridaVulvaComponent> ent, ref AfterAutoHandleStateEvent args) => Queue(ent);

    [SubscribeLocalEvent]
    private void OnModel(Entity<StartProsthesisComponent> ent, ref AfterAutoHandleStateEvent args) => Queue(ent);

    // State and container events can arrive in either order. Coalesce them once after replication.
    public override void Update(float frameTime)
    {
        if (_pending.Count == 0)
            return;

        foreach (var uid in _pending)
        {
            if (TerminatingOrDeleted(uid))
                continue;

            if (TryComp<OrganComponent>(uid, out var organ) && organ.Body is { } host)
            {
                _redraw.Add(host);
                continue;
            }

            if (TryComp<BodyPartComponent>(uid, out var part) && part.Body is { } owner)
                _redraw.Add(owner);
            _redraw.Add(uid);
        }
        _pending.Clear();

        foreach (var uid in _redraw)
        {
            if (TerminatingOrDeleted(uid) || !TryComp<SpriteComponent>(uid, out var sprite))
                continue;

            if (TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
                _humanoid.UpdateSprite((uid, humanoid, sprite));
            else if (TryComp<StartProsthesisComponent>(uid, out var artificial)
                && TryComp<BodyPartComponent>(uid, out var part))
            {
                if (SlotOf(part) is { } slot)
                    DrawDetachedLimb((uid, sprite), slot, artificial);
            }
            else if (HasComp<OrganComponent>(uid))
                DrawDetachedOrgan((uid, sprite));
        }
        _redraw.Clear();
    }

    private static BodyLimbSlot? SlotOf(BodyPartComponent part)
    {
        if (part.ToHumanoidLayers() is not { } layer)
            return null;

        var index = Array.IndexOf(Anchors, layer);
        return index < 0 ? null : (BodyLimbSlot)index;
    }

    private InitialBody? ReadBody(EntityUid uid, HumanoidAppearanceComponent appearance)
    {
        if (IsClientSide(uid) || !TryComp<BodyComponent>(uid, out var body)
            || !_body.TryGetRootPart(uid, out _, body))
            return null;

        var capabilities = BodyCustomizationRules.GetCapabilities(appearance.Species, _prototypes, _factory);
        if (!capabilities.Limbs)
            return null;

        var actual = new BodyCustomization();
        if (capabilities.Organs && TryComp<BreastAppearanceComponent>(uid, out var breasts))
            actual.Breasts = breasts.Choice;
        foreach (var slot in Slots)
            actual = actual.WithLimb(slot, LimbChoice.Missing);

        OrganChoice? penis = null;
        OrganChoice? vulva = null;
        foreach (var (part, component) in _body.GetBodyChildren(uid, body))
        {
            if (SlotOf(component) is { } slot)
            {
                var choice = TryComp<StartProsthesisComponent>(part, out var prosthesis)
                    ? LimbChoice.Prosthetic(prosthesis.Model, prosthesis.Color)
                    : default;
                actual = actual.WithLimb(slot, choice);
            }
            else if (component.PartType == BodyPartType.Groin && capabilities.Organs)
            {
                foreach (var (id, _) in _body.GetPartOrgans(part, component))
                {
                    if (TryComp<EridaPenisComponent>(id, out var first))
                        penis = first.Choice;
                    else if (TryComp<EridaVulvaComponent>(id, out var second))
                        vulva = second.Choice;
                }
            }
        }

        // Surgery need not satisfy the minimum number of limbs required of a starting profile.
        return new InitialBody(actual, capabilities, penis, vulva, null);
    }

    public void Apply(Entity<HumanoidAppearanceComponent, SpriteComponent> ent)
    {
        TryComp<BodyVisualComponent>(ent, out var visuals);
        var sprite = new Entity<SpriteComponent>(ent, ent.Comp2);
        if (visuals != null)
            Clear(sprite, visuals);

        var body = visuals?.Preview ?? ReadBody(ent, ent.Comp1);
        if (visuals is { ProsthesesOnly: false, HidBase: true })
        {
            _clothing.RestoreAfterHideBase(ent);
            visuals.HidBase = false;
        }

        if (visuals != null || body is { Capabilities.Limbs: true })
        {
            visuals ??= EnsureComp<BodyVisualComponent>(ent);
            visuals.AppliedBody = body;
            _clothing.RefreshBodyFit(ent, visuals, ActiveBreastChoice(visuals, body));
        }

        if (body is not { Capabilities.Limbs: true } current)
            return;

        visuals ??= EnsureComp<BodyVisualComponent>(ent);
        if (visuals.ProsthesesOnly)
        {
            visuals.HidBase = true;
            HideBase(sprite);
        }

        var customLimbs = false;
        foreach (var slot in Slots)
        {
            var choice = current.Settings[slot];
            customLimbs |= choice.Kind != LimbKind.Native;
            var layer = Anchor(slot);
            if (!_sprites.LayerMapTryGet(sprite.AsNullable(), layer, out var index, false))
                continue;

            if (choice.Kind == LimbKind.Native)
            {
                if (visuals.Preview != null)
                    visuals.Pickable[ent.Comp2.LayerData[index]] = slot;
                continue;
            }

            _sprites.LayerSetVisible(sprite.AsNullable(), index, false);
            if (choice is { Kind: LimbKind.Prosthetic, Model: { } model, Color: { } color }
                && !ent.Comp1.HiddenLayers.ContainsKey(layer) && !ent.Comp1.PermanentlyHidden.Contains(layer))
                DrawProsthesis(sprite, visuals, slot, model, color, index + 1);
        }

        if (customLimbs && !visuals.ProsthesesOnly)
            HideConflictingMarkings(sprite, ent.Comp1, current.Settings);

        if (visuals.ProsthesesOnly || Censored || !current.Capabilities.CanShowOrgans(_config.GetCVar(CCVars.NsfwContentEnabled)))
            return;

        if (current.Settings.Breasts is { } breasts && !IsChestCovered(ent))
            DrawBreasts(sprite, visuals, breasts, current.Capabilities.SkinTone, ent.Comp1.SkinColor);

        SyncGroinLayers(ent, visuals);
    }

    private void SyncGroinLayers(Entity<HumanoidAppearanceComponent, SpriteComponent> ent, BodyVisualComponent visuals)
    {
        var sprite = new Entity<SpriteComponent>(ent, ent.Comp2);
        if (visuals.AppliedBody is not { } current || visuals.ProsthesesOnly || Censored
            || !current.Capabilities.CanShowOrgans(_config.GetCVar(CCVars.NsfwContentEnabled))
            || current.Penis == null && current.Vulva == null
            || IsCovered(ent, HumanoidVisualLayers.Groin, MarkingCategories.UndergarmentBottom, GroinSlots)
            || !_sprites.LayerMapTryGet(sprite.AsNullable(), HumanoidVisualLayers.UndergarmentBottom, out var at, false))
        {
            RemoveOrganLayer(sprite, visuals, PenisLayer);
            RemoveOrganLayer(sprite, visuals, VulvaLayer);
            return;
        }

        if (current.Penis is { } penis && !visuals.AddedLayers.Contains(PenisLayer))
            DrawOrgan(sprite, visuals, PenisLayer, penis, current.Capabilities.SkinTone, ent.Comp1.SkinColor, at);
        if (current.Vulva is { } vulva && !visuals.AddedLayers.Contains(VulvaLayer))
            DrawOrgan(sprite, visuals, VulvaLayer, vulva, current.Capabilities.SkinTone, ent.Comp1.SkinColor, at);
    }

    private void HideConflictingMarkings(Entity<SpriteComponent> sprite, HumanoidAppearanceComponent humanoid, BodyCustomization body)
    {
        foreach (var list in humanoid.MarkingSet.Markings.Values)
        foreach (var marking in list)
        {
            if (!_markings.TryGetMarking(marking, out var proto))
                continue;

            foreach (var spec in proto.Sprites)
            {
                if (spec is not SpriteSpecifier.Rsi rsi)
                    continue;

                var layer = proto.BodyPart;
                if (proto.Layering?.TryGetValue(rsi.RsiState, out var name) == true
                    && Enum.TryParse<HumanoidVisualLayers>(name, out var actual))
                    layer = actual;

                var slot = Array.IndexOf(Anchors, layer);
                if (slot >= 0 && body[(BodyLimbSlot)slot].Kind != LimbKind.Native &&
                    _sprites.LayerMapTryGet(sprite.AsNullable(), $"{proto.ID}-{rsi.RsiState}", out var index, false))
                    _sprites.LayerSetVisible(sprite.AsNullable(), index, false);
            }
        }
    }

    private static readonly string[] GroinSlots = ["underwearb", "jumpsuit", "outerClothing", "legs"];

    private bool Censored => _config.GetCVar(CCVars.AccessibilityClientCensorNudity)
        || _config.GetCVar(CCVars.AccessibilityServerCensorNudity);

    private OrganChoice? ActiveBreastChoice(BodyVisualComponent visuals, InitialBody? body) =>
        body is { } active && !visuals.ProsthesesOnly && !Censored
        && active.Capabilities.CanShowOrgans(_config.GetCVar(CCVars.NsfwContentEnabled))
            ? active.Settings.Breasts
            : null;

    private bool IsChestCovered(Entity<HumanoidAppearanceComponent, SpriteComponent> ent) =>
        ent.Comp1.HiddenLayers.ContainsKey(HumanoidVisualLayers.Chest)
        || ent.Comp1.PermanentlyHidden.Contains(HumanoidVisualLayers.Chest)
        || ent.Comp1.MarkingSet.Markings.TryGetValue(MarkingCategories.UndergarmentTop, out var underwear)
        && underwear.Any(m => m.Visible)
        || _clothing.IsChestCoveredByClothing(ent);

    private void SyncBreastLayers(Entity<HumanoidAppearanceComponent, SpriteComponent> ent,
        BodyVisualComponent visuals, bool redraw = false)
    {
        var sprite = new Entity<SpriteComponent>(ent, ent.Comp2);
        var body = visuals.AppliedBody;
        if (body is { } current && ActiveBreastChoice(visuals, current) is { } breasts && !IsChestCovered(ent))
        {
            if (!redraw && visuals.AddedLayers.Contains(BreastsLayer))
                return;

            RemoveOrganLayer(sprite, visuals, BreastsLayer);
            RemoveOrganLayer(sprite, visuals, BreastsBehindLayer);
            DrawBreasts(sprite, visuals, breasts, current.Capabilities.SkinTone, ent.Comp1.SkinColor);
            return;
        }

        RemoveOrganLayer(sprite, visuals, BreastsLayer);
        RemoveOrganLayer(sprite, visuals, BreastsBehindLayer);
    }

    private void RemoveOrganLayer(Entity<SpriteComponent> sprite, BodyVisualComponent visuals, string key)
    {
        if (!visuals.AddedLayers.Remove(key))
            return;

        _sprites.RemoveLayer(sprite.AsNullable(), key, false);
    }

    private bool IsCovered(Entity<HumanoidAppearanceComponent, SpriteComponent> ent,
        HumanoidVisualLayers layer, MarkingCategories category, string[] slots)
    {
        if (ent.Comp1.HiddenLayers.ContainsKey(layer)
            || ent.Comp1.PermanentlyHidden.Contains(layer)
            || ent.Comp1.MarkingSet.Markings.TryGetValue(category, out var underwear)
            && underwear.Any(m => m.Visible))
            return true;

        foreach (var slot in slots)
        {
            if (_inventory.TryGetSlotEntity(ent, slot, out _))
                return true;
        }

        return false;
    }

    private void Clear(Entity<SpriteComponent> sprite, BodyVisualComponent visuals)
    {
        foreach (var key in visuals.AddedLayers)
            _sprites.RemoveLayer(sprite.AsNullable(), key, false);
        visuals.AddedLayers.Clear();
        visuals.Pickable.Clear();
    }

    private void HideBase(Entity<SpriteComponent> sprite)
    {
        foreach (var layer in sprite.Comp.LayerData)
            _sprites.LayerSetVisible(layer, false);
    }

    private void DrawDetachedLimb(Entity<SpriteComponent> sprite, BodyLimbSlot slot, StartProsthesisComponent prosthesis)
    {
        var visuals = EnsureComp<BodyVisualComponent>(sprite);
        Clear(sprite, visuals);
        HideBase(sprite);
        _sprites.SetColor(sprite.AsNullable(), Color.White);
        DrawProsthesis(sprite, visuals, slot, prosthesis.Model, prosthesis.Color, 0);
    }

    private void DrawDetachedOrgan(Entity<SpriteComponent> sprite)
    {
        var visuals = EnsureComp<BodyVisualComponent>(sprite);
        Clear(sprite, visuals);
        var show = _config.GetCVar(CCVars.NsfwContentEnabled) && !Censored;
        if (sprite.Comp.LayerData.Count > 0)
            _sprites.LayerSetVisible(sprite.AsNullable(), 0, !show);
        if (!show)
            return;

        var choice = CompOrNull<EridaPenisComponent>(sprite)?.Choice ?? CompOrNull<EridaVulvaComponent>(sprite)?.Choice;
        if (choice != null)
        {
            TryComp<DetachedOrganAppearanceComponent>(sprite, out var appearance);
            DrawOrgan(sprite, visuals, DetachedLayer, choice.Value, appearance?.SkinTone ?? false,
                appearance?.Color ?? Color.White, 0);
        }
    }

    private void DrawProsthesis(Entity<SpriteComponent> sprite, BodyVisualComponent visuals, BodyLimbSlot slot,
        ProtoId<ProsthesisModelPrototype> model, ProsthesisColor color, int index)
    {
        if (!_prototypes.TryIndex(model, out var series) || !series.Layers.TryGetValue(slot, out var layers))
            return;

        for (var i = 0; i < layers.Length; i++)
        {
            Add(sprite, visuals, LayerKey(slot, i), series.Sprite, layers[i], series.LayerColor(slot, i, color), index + i);
            if (visuals.Preview != null)
                visuals.Pickable[sprite.Comp.LayerData[index + i]] = slot;
        }
    }

    private void DrawBreasts(Entity<SpriteComponent> sprite, BodyVisualComponent visuals,
        OrganChoice choice, bool skinTone, Color color)
    {
        if (visuals.Fit.Result is { } fit)
            choice = choice with { Size = fit.Size };

        if (!_prototypes.TryIndex(choice.Shape, out var shape) || shape.Kind != BodyOrganKind.Breasts
            || choice.Size < 1 || choice.Size > shape.States.Length || choice.Size > shape.SkinStates.Length
            || !_sprites.LayerMapTryGet(sprite.AsNullable(), HumanoidVisualLayers.Chest, out var chest, false)
            || !_sprites.LayerMapTryGet(sprite.AsNullable(), HumanoidVisualLayers.UndergarmentTop, out var top, false))
            return;

        // Keep skin immediately below a sheer top, above the hands and gloves.
        if (visuals.Fit.SlotAboveHands == "underweart"
            && _sprites.LayerMapTryGet(sprite.AsNullable(), "underweart-0-displacement", out var cup, false))
            top = cup;

        Add(sprite, visuals, BreastsLayer, shape.Sprite, shape.State(choice.Size, skinTone), color, top);
        if (shape.BehindState(choice.Size, skinTone) is { } behind)
            Add(sprite, visuals, BreastsBehindLayer, shape.Sprite, behind, color, chest);
    }

    private void DrawOrgan(Entity<SpriteComponent> sprite, BodyVisualComponent visuals, string key, OrganChoice choice,
        bool skinTone, Color color, int index)
    {
        if (_prototypes.TryIndex(choice.Shape, out var shape)
            && choice.Size >= 1 && choice.Size <= shape.States.Length && choice.Size <= shape.SkinStates.Length)
            Add(sprite, visuals, key, shape.Sprite, shape.State(choice.Size, skinTone), color, index);
    }

    private void Add(Entity<SpriteComponent> sprite, BodyVisualComponent visuals, string key,
        ResPath path, string state, Color color, int index)
    {
        var layer = _sprites.AddRsiLayer(sprite.AsNullable(), state, path, index);
        _sprites.LayerMapSet(sprite.AsNullable(), key, layer);
        _sprites.LayerSetColor(sprite.AsNullable(), layer, color);
        visuals.AddedLayers.Add(key);
    }
}
