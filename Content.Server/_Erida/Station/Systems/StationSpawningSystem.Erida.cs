// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Erida.Body;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Map;

namespace Content.Server.Station.Systems;

public sealed partial class StationSpawningSystem
{
    [Dependency] private readonly IComponentFactory _bodyComponentFactory = default!;

    private EntityUid SpawnInitialBody(SpeciesPrototype species, EntityCoordinates coordinates, HumanoidCharacterProfile? profile)
    {
        if (profile == null)
            return SpawnAttachedTo(species.Prototype, coordinates);

        var initial = BodyCustomizationRules.Resolve(profile, _prototypeManager, _bodyComponentFactory);
        if (!initial.Capabilities.Limbs)
            return SpawnAttachedTo(species.Prototype, coordinates);

        // MapInitParts runs before LoadProfile. Only the new entity may consume this choice.
        var uid = EntityManager.CreateEntityUninitialized(species.Prototype, coordinates);
        AddComp<InitialBodyComponent>(uid).Body = initial;
        if (initial.Capabilities.Organs)
            AddComp<BodyOrganRecipientComponent>(uid);
        if (initial.Settings.Breasts is { } choice)
        {
            var appearance = AddComp<BreastAppearanceComponent>(uid);
            appearance.Choice = choice;
            Dirty(uid, appearance);
        }

        EntityManager.InitializeAndStartEntity(uid);
        return uid;
    }
}
