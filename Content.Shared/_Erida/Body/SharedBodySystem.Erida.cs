// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared._Erida.Body;
using Content.Shared.Body.Part;
using Content.Shared.Body.Prototypes;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared.Body.Systems;

public abstract partial class SharedBodySystem
{
    [Dependency] private readonly IComponentFactory _bodyComponentFactory = default!;
    [Dependency] private readonly MetaDataSystem _bodyMeta = default!;

    private static readonly EntProtoId PenisPrototype = "EridaOrganPenis";
    private static readonly EntProtoId VulvaPrototype = "EridaOrganVulva";

    private EntityUid? SpawnInitialPart(Entity<BodyPartComponent> parent,
        string connection,
        BodyPrototypeSlot slot,
        InitialBodyComponent? initial)
    {
        var choice = initial?.Limb(connection) ?? default;
        if (choice.Kind == LimbKind.Missing)
        {
            // Read the same type and symmetry that spawning this species' limb would have supplied.
            if (slot.Part is { } id && Prototypes.Index(id).TryComp<BodyPartComponent>(out var part, _bodyComponentFactory))
                TryCreatePartSlot(parent, connection, part.PartType, part.Symmetry, out _, parent.Comp);
            return null;
        }

        var uid = SpawnAttachedTo(slot.Part, new EntityCoordinates(parent, Vector2.Zero));
        if (choice is not { Kind: LimbKind.Prosthetic, Model: { } model, Color: { } color })
            return uid;

        var prosthesis = AddComp<StartProsthesisComponent>(uid);
        prosthesis.Model = model;
        prosthesis.Color = color;
        Dirty(uid, prosthesis);
        _bodyMeta.SetEntityName(uid, Loc.GetString("body-editor-prosthesis-name",
            ("part", Name(uid)), ("model", Loc.GetString(Prototypes.Index(model).Name))));
        return uid;
    }

    private void SetupInitialOrgans(EntityUid groin, InitialBody initial)
    {
        if (initial.Penis is { } penis
            && TrySpawnInContainer(PenisPrototype, groin, GetOrganContainerId(EridaPenisComponent.Slot), out var first))
        {
            var organ = Comp<EridaPenisComponent>(first.Value);
            organ.Choice = penis;
            Dirty(first.Value, organ);
        }

        if (initial.Vulva is { } vulva
            && TrySpawnInContainer(VulvaPrototype, groin, GetOrganContainerId(EridaVulvaComponent.Slot), out var second))
        {
            var organ = Comp<EridaVulvaComponent>(second.Value);
            organ.Choice = vulva;
            Dirty(second.Value, organ);
        }
    }
}
