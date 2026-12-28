// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Erida.Body;
using Content.Shared._Erida.Clothing.BodyFit;
using Content.Shared.DisplacementMap;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.ResourceManagement;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.Client._Erida.Clothing.BodyFit;

/// <summary>Actual equipped layer. Higher sprite indices draw closer to the viewer.</summary>
public readonly record struct BodyFitLayer(
    EntProtoId Item,
    string Slot,
    string State,
    ResPath Sprite,
    int Index,
    bool Visible = true,
    bool ClosedTop = false);

public readonly record struct BodyFitResult(
    int Size,
    BodyFitCoverage Coverage,
    ProtoId<ClothingBodyFitProfilePrototype>? Surface);

internal readonly record struct BodyFitMap(string Shader, ResPath Path, string State)
{
    // TryAddDisplacement mutates CopyToShaderParameters, so never share rendered data.
    public DisplacementData CreateData() => new()
    {
        ShaderOverride = Shader,
        SizeMaps = { [32] = new PrototypeLayerData { RsiPath = Path.ToString(), State = State } },
    };
}

public sealed partial class ClothingBodyFitSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IResourceCache _resources = default!;

    private const string DisplacedDrawShader = "DisplacedDraw";
    private const string BodyFitDisplacedDrawShader = "BodyFitDisplacedDraw";

    private readonly record struct ExactKey(EntProtoId Item, string Slot, string State);
    private readonly record struct SlotStateKey(string Slot, string State);
    private readonly record struct SpriteStateKey(ResPath Sprite, string State);

    private sealed class CompiledProfile
    {
        public required ClothingBodyFitProfilePrototype Prototype;
        public required HashSet<ProtoId<SpeciesPrototype>> Species;
        public required HashSet<ResPath> Sprites;
        public required Dictionary<ProtoId<BodyOrganShapePrototype>, int> ShapeSizes;
    }

    private readonly record struct Rule(CompiledProfile Profile, BodyFitState State);

    private sealed class FamilyRule
    {
        public required HashSet<string> Parents;
        public required HashSet<EntProtoId> ExcludeItems;
        public required HashSet<string> ExcludeParents;
        public required Rule Rule;
    }

    // Prototype data only. No entity references or per-character state survive a calculation.
    private Dictionary<ExactKey, Rule> _exactRules = [];
    private Dictionary<SlotStateKey, List<FamilyRule>> _familyRules = [];
    private readonly Dictionary<ExactKey, Rule?> _resolvedCache = [];
    private readonly Dictionary<SpriteStateKey, bool> _spriteStateCache = [];

    public override void Initialize()
    {
        base.Initialize();
        LoadRules();
    }

    [SubscribeNetworkEvent]
    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        _resolvedCache.Clear();
        _spriteStateCache.Clear();
    }

    [SubscribeLocalEvent]
    private void OnReload(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<ClothingBodyFitPrototype>() || args.WasModified<ClothingBodyFitProfilePrototype>()
            || args.WasModified<BodyOrganShapePrototype>() || args.WasModified<EntityPrototype>())
            LoadRules();
    }

    private void LoadRules()
    {
        Dictionary<ExactKey, Rule> exactRules = [];
        Dictionary<SlotStateKey, List<FamilyRule>> familyRules = [];
        Dictionary<ProtoId<ClothingBodyFitProfilePrototype>, CompiledProfile> compiledProfiles = [];
        HashSet<(string, string, string)> seenParents = [];

        foreach (var fit in _prototypes.EnumeratePrototypes<ClothingBodyFitPrototype>())
        {
            if (fit.Items.Length == 0 && fit.Parents.Length == 0)
                throw new InvalidOperationException($"{fit.ID}: must specify at least one item or parent");

            if (!compiledProfiles.TryGetValue(fit.Profile, out var compiled))
            {
                compiled = CompileProfile(fit.ID, _prototypes.Index(fit.Profile));
                compiledProfiles[fit.Profile] = compiled;
            }

            foreach (var (name, state) in fit.States)
            {
                foreach (var spritePath in compiled.Sprites)
                {
                    if (!_resources.TryGetResource<RSIResource>(spritePath, out var resource)
                        || !resource.RSI.TryGetState(name, out var layer)
                        || layer.RsiDirections != RsiDirectionType.Dir4)
                        throw new InvalidOperationException($"{fit.ID}: expected four directions for {spritePath}/{name}");
                }

                if (state.MaxSize is { } max)
                {
                    foreach (var (shapeId, count) in compiled.ShapeSizes)
                    {
                        if (max < 0 || max > count)
                            throw new InvalidOperationException($"{fit.ID}: invalid size limit {max} for {shapeId}");
                    }
                }

                foreach (var (shapeId, shapeMax) in state.MaxSizeByShape)
                {
                    if (!compiled.ShapeSizes.TryGetValue(shapeId, out var count) || shapeMax < 0 || shapeMax > count)
                        throw new InvalidOperationException($"{fit.ID}: invalid shaped size limit {shapeMax} for {shapeId}");
                }

                var rule = new Rule(compiled, state);

                foreach (var item in fit.Items)
                {
                    var key = new ExactKey(item, fit.Slot, name);
                    if (!_prototypes.HasIndex(item) || !exactRules.TryAdd(key, rule))
                        throw new InvalidOperationException($"{fit.ID}: unknown item or duplicate rule for {key}");
                }

                if (fit.Parents.Length > 0)
                {
                    HashSet<string> parents = [];
                    foreach (var parent in fit.Parents)
                    {
                        if (!_prototypes.HasMapping<EntityPrototype>(parent))
                            throw new InvalidOperationException($"{fit.ID}: unknown parent {parent}");
                        if (!seenParents.Add((parent, fit.Slot, name)))
                            throw new InvalidOperationException($"{fit.ID}: duplicate family rule for {parent}/{fit.Slot}/{name}");
                        parents.Add(parent);
                    }

                    HashSet<EntProtoId> excludeItems = [];
                    foreach (var excluded in fit.ExcludeItems)
                    {
                        if (!_prototypes.HasIndex(excluded))
                            throw new InvalidOperationException($"{fit.ID}: unknown excluded item {excluded}");
                        excludeItems.Add(excluded);
                    }

                    HashSet<string> excludeParents = [];
                    foreach (var excluded in fit.ExcludeParents)
                    {
                        if (!_prototypes.HasMapping<EntityPrototype>(excluded))
                            throw new InvalidOperationException($"{fit.ID}: unknown excluded parent {excluded}");
                        excludeParents.Add(excluded);
                    }

                    var slotState = new SlotStateKey(fit.Slot, name);
                    if (!familyRules.TryGetValue(slotState, out var list))
                    {
                        list = [];
                        familyRules[slotState] = list;
                    }

                    list.Add(new FamilyRule
                    {
                        Parents = parents,
                        ExcludeItems = excludeItems,
                        ExcludeParents = excludeParents,
                        Rule = rule,
                    });
                }
            }
        }

        _exactRules = exactRules;
        _familyRules = familyRules;
        _resolvedCache.Clear();
        _spriteStateCache.Clear();
    }

    private CompiledProfile CompileProfile(string ownerId, ClothingBodyFitProfilePrototype profile)
    {
        if (profile.Species.Length == 0)
            throw new InvalidOperationException($"{ownerId}: profile {profile.ID} must declare at least one species");

        HashSet<ProtoId<SpeciesPrototype>> species = [];
        foreach (var sp in profile.Species)
        {
            if (!_prototypes.HasIndex(sp))
                throw new InvalidOperationException($"{ownerId}: unknown species {sp}");
            species.Add(sp);
        }

        if (profile.Shapes.Count == 0)
            throw new InvalidOperationException($"{ownerId}: profile {profile.ID} must declare at least one shape");

        HashSet<ResPath> sprites = [];
        foreach (var sprite in profile.Sprites)
        {
            var path = SpriteSpecifierSerializer.TextureRoot / sprite;
            if (!_resources.TryGetResource<RSIResource>(path, out var resource)
                || resource.RSI.Size != new Vector2i(32, 32))
                throw new InvalidOperationException($"{ownerId}: expected 32x32 RSI at {path}");
            sprites.Add(path);
        }

        Dictionary<ProtoId<BodyOrganShapePrototype>, int> shapeSizes = [];
        RSIResource? atlas = null;
        ResPath mapPath = default;
        if (profile.Maps is { } maps)
        {
            mapPath = SpriteSpecifierSerializer.TextureRoot / maps;
            if (!_resources.TryGetResource<RSIResource>(mapPath, out atlas)
                || atlas.RSI.Size != new Vector2i(32, 32))
                throw new InvalidOperationException($"{ownerId}: incompatible map {mapPath}");
        }

        foreach (var (shapeId, shapeMaps) in profile.Shapes)
        {
            var shape = _prototypes.Index(shapeId);
            var maxSize = shape.States.Length;
            shapeSizes[shapeId] = maxSize;

            if (atlas == null)
                continue;

            ValidateSizeMap(ownerId, mapPath, atlas, shapeMaps.Sizes, 1, maxSize);
            foreach (var baseMap in shapeMaps.BaseMaps)
                ValidateSizeMap(ownerId, mapPath, atlas, baseMap.Sizes, 1, maxSize);

            foreach (var (surface, sizes) in shapeMaps.SurfaceSizes)
            {
                if (!_prototypes.HasIndex(surface))
                    throw new InvalidOperationException($"{ownerId}: unknown surface profile {surface}");
                ValidateSizeMap(ownerId, mapPath, atlas, sizes, 0, maxSize);
            }
        }

        if (atlas != null)
        {
            foreach (var (surface, sizes) in profile.SurfaceSizes)
            {
                if (!_prototypes.HasIndex(surface))
                    throw new InvalidOperationException($"{ownerId}: unknown surface profile {surface}");

                foreach (var (size, id) in sizes)
                {
                    if (size < 0 || !atlas.RSI.TryGetState(id, out var map)
                        || map.RsiDirections != RsiDirectionType.Dir4)
                        throw new InvalidOperationException($"{ownerId}: invalid surface map {mapPath}/{id} for {surface}/{size}");
                }
            }
        }

        return new CompiledProfile
        {
            Prototype = profile,
            Species = species,
            Sprites = sprites,
            ShapeSizes = shapeSizes,
        };
    }

    private static void ValidateSizeMap(string ownerId, ResPath mapPath, RSIResource atlas,
        Dictionary<int, string> sizes, int minSize, int maxSize)
    {
        foreach (var (size, id) in sizes)
        {
            if (size < minSize || size > maxSize || !atlas.RSI.TryGetState(id, out var map)
                || map.RsiDirections != RsiDirectionType.Dir4)
                throw new InvalidOperationException($"{ownerId}: invalid map {mapPath}/{id} for size {size}");
        }
    }

    private bool TryResolveRule(EntProtoId item, string slot, string state, out Rule rule)
    {
        var key = new ExactKey(item, slot, state);
        if (_exactRules.TryGetValue(key, out rule))
            return true;

        if (_resolvedCache.TryGetValue(key, out var cached))
        {
            if (cached is { } found)
            {
                rule = found;
                return true;
            }

            rule = default;
            return false;
        }

        Rule? resolved = null;
        if (_familyRules.TryGetValue(new SlotStateKey(slot, state), out var candidates)
            && _prototypes.HasIndex(item))
        {
            List<string> lineage = [];
            foreach (var (parentId, _) in _prototypes.EnumerateAllParents<EntityPrototype>(item.Id, includeSelf: true))
                lineage.Add(parentId);

            var bestDepth = int.MaxValue;
            foreach (var candidate in candidates)
            {
                if (candidate.ExcludeItems.Contains(item))
                    continue;

                var excluded = false;
                var matchDepth = int.MaxValue;
                for (var i = 0; i < lineage.Count; i++)
                {
                    var id = lineage[i];
                    if (candidate.ExcludeParents.Contains(id))
                    {
                        excluded = true;
                        break;
                    }

                    if (matchDepth == int.MaxValue && candidate.Parents.Contains(id))
                        matchDepth = i;
                }

                if (excluded || matchDepth >= bestDepth)
                    continue;

                bestDepth = matchDepth;
                resolved = candidate.Rule;
            }
        }

        _resolvedCache[key] = resolved;
        if (resolved is { } matched)
        {
            rule = matched;
            return true;
        }

        rule = default;
        return false;
    }

    private bool IsSupportedSprite(CompiledProfile profile, ResPath sprite, string state)
    {
        if (profile.Sprites.Count > 0)
            return profile.Sprites.Contains(sprite);

        var key = new SpriteStateKey(sprite, state);
        if (_spriteStateCache.TryGetValue(key, out var valid))
            return valid;

        valid = _resources.TryGetResource<RSIResource>(sprite, out var resource)
            && resource.RSI.Size == new Vector2i(32, 32)
            && resource.RSI.TryGetState(state, out var layer)
            && layer.RsiDirections == RsiDirectionType.Dir4;
        _spriteStateCache[key] = valid;
        return valid;
    }

    private bool TryMatch(ProtoId<SpeciesPrototype> species, OrganChoice choice, BodyFitLayer layer, out Rule rule)
    {
        // Named states (especially folded clothing) take precedence over a family default.
        return (TryResolveRule(layer.Item, layer.Slot, layer.State, out rule)
                || TryResolveRule(layer.Item, layer.Slot, "*", out rule))
            && rule.Profile.Species.Contains(species)
            && rule.Profile.ShapeSizes.TryGetValue(choice.Shape, out var maxSize)
            && choice.Size >= 1 && choice.Size <= maxSize
            && IsSupportedSprite(rule.Profile, layer.Sprite, layer.State);
    }

    public bool TryGetCoverage(ProtoId<SpeciesPrototype> species, OrganChoice choice, BodyFitLayer layer,
        out BodyFitCoverage coverage)
    {
        if (!TryMatch(species, choice, layer, out var rule))
        {
            coverage = default;
            return false;
        }

        coverage = rule.State.Coverage;
        return true;
    }

    public DisplacementData? SelectMap(ProtoId<SpeciesPrototype> species, OrganChoice choice,
        BodyFitResult result, BodyFitLayer layer, DisplacementData? original) =>
        SelectMapSpec(species, choice, result, layer, original)?.CreateData();

    internal BodyFitMap? SelectMapSpec(ProtoId<SpeciesPrototype> species, OrganChoice choice,
        BodyFitResult result, BodyFitLayer layer, DisplacementData? original)
    {
        if (!TryMatch(species, choice, layer, out var rule)
            || rule.Profile.Prototype.Maps is not { } path
            || !rule.Profile.Prototype.Shapes.TryGetValue(choice.Shape, out var shapeMaps))
            return null;

        string? state;
        switch (rule.State.Mode)
        {
            case BodyFitMode.Fitted:
            case BodyFitMode.Loose:
            case BodyFitMode.Harness:
            case BodyFitMode.SemiRigid:
                if (result.Size < 1)
                    return null;

                var sizes = shapeMaps.Sizes;
                if (original != null)
                {
                    if (original.ShaderOverride != DisplacedDrawShader
                        || !original.SizeMaps.TryGetValue(32, out var source))
                        return null;

                    Dictionary<int, string>? matchedBase = null;
                    foreach (var baseMap in shapeMaps.BaseMaps)
                    {
                        if (source.State == baseMap.State && source.RsiPath == baseMap.Sprite.ToString())
                        {
                            matchedBase = baseMap.Sizes;
                            break;
                        }
                    }

                    if (matchedBase == null)
                        return null;

                    sizes = matchedBase;
                }

                if (!sizes.TryGetValue(result.Size, out state))
                    return null;
                break;

            case BodyFitMode.Straps:
                if (result.Surface is not { } surface)
                    return null;

                if (shapeMaps.SurfaceSizes.TryGetValue(surface, out var shapedSurface))
                {
                    if (!shapedSurface.TryGetValue(result.Size, out state))
                        return null;
                }
                else if (rule.Profile.Prototype.SurfaceSizes.TryGetValue(surface, out var profileSurface))
                {
                    if (!profileSurface.TryGetValue(result.Size, out state))
                        return null;
                }
                else if (result.Size < 1 || !shapeMaps.Sizes.TryGetValue(result.Size, out state))
                    return null;
                break;

            default:
                return null;
        }

        var shader = rule.State.Mode is BodyFitMode.Fitted or BodyFitMode.Loose
            ? BodyFitDisplacedDrawShader
            : DisplacedDrawShader;
        return new BodyFitMap(shader, path, state);
    }

    /// <summary>Null keeps the original visibility and displacement logic for the entire outfit.</summary>
    public BodyFitResult? Resolve(ProtoId<SpeciesPrototype> species, OrganChoice? choice,
        IEnumerable<BodyFitLayer> layers)
    {
        if (choice is not { } body)
            return null;

        var size = body.Size;
        var coverage = BodyFitCoverage.Open;
        ProtoId<ClothingBodyFitProfilePrototype>? surface = null;
        var surfaceIndex = int.MinValue;
        var rigidSurface = false;
        var matched = false;
        foreach (var layer in layers)
        {
            if (!layer.Visible)
                continue;

            if (!TryMatch(species, body, layer, out var rule))
            {
                if (layer.ClosedTop)
                    return null;
                continue;
            }

            matched = true;
            if (rule.State.Coverage > coverage)
                coverage = rule.State.Coverage;
            if (rule.State.ResolveMaxSize(body.Shape) is { } limit)
                size = Math.Min(size, limit);

            if (rule.State.Mode is BodyFitMode.None or BodyFitMode.Straps)
                continue;

            // A harness drawn above a hard shell cannot replace its zero-size contour.
            var rigid = rule.State.Mode == BodyFitMode.Rigid;
            if (rigidSurface && !rigid || rigidSurface == rigid && layer.Index <= surfaceIndex)
                continue;

            rigidSurface = rigid;
            surfaceIndex = layer.Index;
            surface = rule.Profile.Prototype.ID;
        }

        return matched ? new BodyFitResult(size, coverage, surface) : null;
    }
}
