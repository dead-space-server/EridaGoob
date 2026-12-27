// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Immutable;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Erida.Body;

/// <summary>Server-only, consumed once during construction of the body graph.</summary>
[RegisterComponent]
public sealed partial class InitialBodyComponent : Component
{
    private static readonly ImmutableDictionary<string, BodyLimbSlot> Slots =
        Enum.GetValues<BodyLimbSlot>().ToImmutableDictionary(slot => slot.SlotId());

    public InitialBody Body;

    public LimbChoice Limb(string connection) =>
        Slots.TryGetValue(connection, out var slot) ? Body.Settings[slot] : default;
}

/// <summary>Belongs to the original body, not the current disguise or a transplanted groin.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class BodyOrganRecipientComponent : Component;

/// <summary>Cosmetic choice on the humanoid, independent of installed organs.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class BreastAppearanceComponent : Component
{
    [DataField, AutoNetworkedField] public OrganChoice Choice = OrganChoice.DefaultBreasts;
}

/// <summary>Identity of a civilian prosthesis. The species' normal limb supplies all functional components.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class StartProsthesisComponent : Component
{
    [DataField, AutoNetworkedField] public ProtoId<ProsthesisModelPrototype> Model;
    [DataField, AutoNetworkedField] public ProsthesisColor Color;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class EridaPenisComponent : Component
{
    public const string Slot = "penis";

    [DataField, AutoNetworkedField] public OrganChoice Choice = OrganChoice.DefaultPenis;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class EridaVulvaComponent : Component
{
    public const string Slot = "vulva";

    [DataField, AutoNetworkedField] public OrganChoice Choice = OrganChoice.DefaultVulva;
}

/// <summary>Last host's tint for an organ displayed separately, including to a later observer.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class DetachedOrganAppearanceComponent : Component
{
    [DataField, AutoNetworkedField] public Color Color = Color.White;
    [DataField, AutoNetworkedField] public bool SkinTone;
}
