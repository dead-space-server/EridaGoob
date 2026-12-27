// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Erida.Body;

[Prototype]
public sealed partial class ProsthesisModelPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public LocId Name;
    [DataField(required: true)] public ResPath Sprite;
    [DataField(required: true)] public Dictionary<BodyLimbSlot, string[]> Layers = [];

    /// <summary>RSI layers are ordered back to front. Only the accent uses the player's tint.</summary>
    public Color LayerColor(BodyLimbSlot slot, int layer, ProsthesisColor tint)
    {
        if (Layers[slot].Length == 1 || layer == 1)
            return tint.ToColor();

        return layer == 0 ? new Color(210, 214, 224) : new Color(72, 83, 98);
    }
}

public enum BodyOrganKind : byte
{
    Penis,
    Vulva,
    Breasts,
}

[Prototype]
public sealed partial class BodyOrganShapePrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public LocId Name;
    [DataField(required: true)] public BodyOrganKind Kind;
    [DataField(required: true)] public ResPath Sprite;
    [DataField(required: true)] public string[] States = [];
    [DataField(required: true)] public string[] SkinStates = [];
    [DataField] public Dictionary<int, string> BehindStates = [];
    [DataField] public Dictionary<int, string> SkinBehindStates = [];

    /// <summary>Sizes in the profile and in the art catalogue are one-based.</summary>
    public string State(int size, bool skinTone) => (skinTone ? SkinStates : States)[size - 1];

    public string? BehindState(int size, bool skinTone) =>
        (skinTone ? SkinBehindStates : BehindStates).GetValueOrDefault(size);
}

public enum BodyArtType : byte
{
    Synthetic,
    Organic,
    HumanToned,
}

[Prototype]
public sealed partial class BodyCustomizationSpeciesPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public Dictionary<ProtoId<SpeciesPrototype>, BodyArtType> Species = [];
}
