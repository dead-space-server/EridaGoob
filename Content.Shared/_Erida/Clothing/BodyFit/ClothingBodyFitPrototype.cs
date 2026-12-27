// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Erida.Body;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Erida.Clothing.BodyFit;

public enum BodyFitMode : byte
{
    None,
    Fitted,
    Loose,
    Straps,
    Harness,
    SemiRigid,
    Rigid,
}

public enum BodyFitCoverage : byte
{
    Open,
    Partial,
    Full,
}

[Prototype]
public sealed partial class ClothingBodyFitProfilePrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public ProtoId<SpeciesPrototype>[] Species = [];
    [DataField] public ResPath[] Sprites = [];
    [DataField] public ResPath? Maps;
    [DataField] public Dictionary<ProtoId<BodyOrganShapePrototype>, BodyFitShapeMaps> Shapes = [];
    [DataField] public Dictionary<ProtoId<ClothingBodyFitProfilePrototype>, Dictionary<int, string>> SurfaceSizes = [];
}

[DataDefinition]
public sealed partial class BodyFitShapeMaps
{
    [DataField] public Dictionary<int, string> Sizes = [];
    [DataField] public List<BodyFitBaseMap> BaseMaps = [];
    [DataField] public Dictionary<ProtoId<ClothingBodyFitProfilePrototype>, Dictionary<int, string>> SurfaceSizes = [];
}

[DataDefinition]
public sealed partial class BodyFitBaseMap
{
    [DataField(required: true)] public ResPath Sprite;
    [DataField(required: true)] public string State = default!;
    [DataField(required: true)] public Dictionary<int, string> Sizes = [];
}

[Prototype]
public sealed partial class ClothingBodyFitPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField] public EntProtoId[] Items = [];
    [DataField] public string[] Parents = [];
    [DataField] public EntProtoId[] ExcludeItems = [];
    [DataField] public string[] ExcludeParents = [];
    [DataField(required: true)] public string Slot = default!;
    [DataField(required: true)] public ProtoId<ClothingBodyFitProfilePrototype> Profile;
    [DataField(required: true)] public Dictionary<string, BodyFitState> States = [];
}

[DataDefinition]
public sealed partial class BodyFitState
{
    [DataField(required: true)] public BodyFitMode Mode;
    [DataField(required: true)] public BodyFitCoverage Coverage;
    [DataField] public int? MaxSize;
    [DataField] public Dictionary<ProtoId<BodyOrganShapePrototype>, int> MaxSizeByShape = [];

    public int? ResolveMaxSize(ProtoId<BodyOrganShapePrototype> shape) =>
        MaxSizeByShape.TryGetValue(shape, out var shaped) ? shaped : MaxSize;
}
