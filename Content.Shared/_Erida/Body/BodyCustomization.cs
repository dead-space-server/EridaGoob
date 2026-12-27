// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Erida.Body;

public enum BodyLimbSlot : byte
{
    RightArm,
    LeftArm,
    RightHand,
    LeftHand,
    RightLeg,
    LeftLeg,
    RightFoot,
    LeftFoot,
}

[Serializable, NetSerializable]
public enum LimbKind : byte
{
    Native,
    Prosthetic,
    Missing,
}

[Serializable, NetSerializable]
public enum OrganMode : byte
{
    Default,
    None,
    Custom,
}

[Serializable, NetSerializable, DataRecord]
public partial record struct ProsthesisColor(int Hue, int Saturation, int Value)
{
    public static readonly ProsthesisColor Default = new(196, 58, 88);

    public Color ToColor() => Color.FromHsv(new Vector4(Hue % 360 / 360f, Saturation / 100f, Value / 100f, 1));
}

[Serializable, NetSerializable, DataRecord]
public partial record struct LimbChoice(
    LimbKind Kind,
    ProtoId<ProsthesisModelPrototype>? Model = null,
    ProsthesisColor? Color = null)
{
    public static readonly LimbChoice Missing = new(LimbKind.Missing);

    public static LimbChoice Prosthetic(ProtoId<ProsthesisModelPrototype> model, ProsthesisColor? color = null) =>
        new(LimbKind.Prosthetic, model, color ?? ProsthesisColor.Default);
}

[Serializable, NetSerializable, DataRecord]
public partial record struct OrganChoice(ProtoId<BodyOrganShapePrototype> Shape, int Size)
{
    public static readonly OrganChoice DefaultPenis = new("PenisHuman", 2);
    public static readonly OrganChoice DefaultVulva = new("VulvaHuman", 1);
    public static readonly OrganChoice DefaultBreasts = new("BreastsPair", 3);
}

/// <summary>
/// Only fixed slots and catalogue choices cross the network. A default value is a complete
/// native body with sex-dependent organs and the species' original chest.
/// </summary>
[Serializable, NetSerializable, DataDefinition]
public partial record struct BodyCustomization
{
    [DataField] public LimbChoice RightArm { get; set; }
    [DataField] public LimbChoice LeftArm { get; set; }
    [DataField] public LimbChoice RightHand { get; set; }
    [DataField] public LimbChoice LeftHand { get; set; }
    [DataField] public LimbChoice RightLeg { get; set; }
    [DataField] public LimbChoice LeftLeg { get; set; }
    [DataField] public LimbChoice RightFoot { get; set; }
    [DataField] public LimbChoice LeftFoot { get; set; }
    [DataField] public OrganMode Mode { get; set; }
    [DataField] public OrganChoice? Penis { get; set; }
    [DataField] public OrganChoice? Vulva { get; set; }
    [DataField] public OrganChoice? Breasts { get; set; }

    public readonly LimbChoice this[BodyLimbSlot slot] => slot switch
    {
        BodyLimbSlot.RightArm => RightArm,
        BodyLimbSlot.LeftArm => LeftArm,
        BodyLimbSlot.RightHand => RightHand,
        BodyLimbSlot.LeftHand => LeftHand,
        BodyLimbSlot.RightLeg => RightLeg,
        BodyLimbSlot.LeftLeg => LeftLeg,
        BodyLimbSlot.RightFoot => RightFoot,
        BodyLimbSlot.LeftFoot => LeftFoot,
        _ => throw new ArgumentOutOfRangeException(nameof(slot)),
    };

    public readonly BodyCustomization WithLimb(BodyLimbSlot slot, LimbChoice choice) => slot switch
    {
        BodyLimbSlot.RightArm => this with { RightArm = choice },
        BodyLimbSlot.LeftArm => this with { LeftArm = choice },
        BodyLimbSlot.RightHand => this with { RightHand = choice },
        BodyLimbSlot.LeftHand => this with { LeftHand = choice },
        BodyLimbSlot.RightLeg => this with { RightLeg = choice },
        BodyLimbSlot.LeftLeg => this with { LeftLeg = choice },
        BodyLimbSlot.RightFoot => this with { RightFoot = choice },
        BodyLimbSlot.LeftFoot => this with { LeftFoot = choice },
        _ => throw new ArgumentOutOfRangeException(nameof(slot)),
    };
}
