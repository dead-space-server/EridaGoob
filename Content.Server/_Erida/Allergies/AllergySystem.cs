// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using Content.Server.Chat.Systems;
using Content.Server.Popups;
using Content.Shared._Erida.Allergies;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Erida.Allergies;

/// <summary>
/// Gives characters the allergies picked in their records. Allergens in the bloodstream build up a reaction
/// that shows one symptom picked for the character and, when severe, fills the blood with histamine.
/// </summary>
public sealed class AllergySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;

    private readonly Dictionary<ProtoId<AllergenPrototype>, HashSet<ProtoId<ReagentPrototype>>> _allergenReagents = [];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawn);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<AllergenPrototype>() || args.WasModified<ReagentPrototype>())
            _allergenReagents.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<AllergyComponent, BloodstreamComponent>();
        while (query.MoveNext(out var uid, out var allergy, out var bloodstream))
        {
            if (now < allergy.NextUpdate)
                continue;

            allergy.NextUpdate = now + allergy.UpdateInterval;
            if (_mobState.IsDead(uid)
                || !_solution.TryGetSolution(uid, bloodstream.BloodSolutionName, out var bloodEnt, out var blood))
                continue;

            var allergens = FixedPoint2.Zero;
            foreach (var reagent in allergy.Reagents)
            {
                allergens += blood.GetTotalPrototypeQuantity(reagent);
            }

            var treated = blood.GetTotalPrototypeQuantity(allergy.Antihistamine) > FixedPoint2.Zero;
            var decay = allergy.SeverityDecay * (float) allergy.UpdateInterval.TotalSeconds;
            if (treated)
                decay *= allergy.AntihistamineDecayMultiplier;

            var wasReacting = allergy.Severity > 0f;
            allergy.Severity = Math.Clamp(
                allergy.Severity + allergens.Float() * allergy.SeverityPerUnit - decay,
                0f,
                allergy.MaxSeverity);

            if (allergy.Severity <= 0f || treated)
                continue;

            var symptom = allergy.Symptoms.Count > 0 ? allergy.Symptoms[allergy.Symptom % allergy.Symptoms.Count] : null;
            if (!wasReacting)
            {
                allergy.NextSymptom = now + _random.Next(allergy.MinSymptomInterval, allergy.MaxSymptomInterval);
                if (symptom is { Popups.Count: > 0 })
                    _popup.PopupEntity(Loc.GetString(_random.Pick(symptom.Popups)), uid, uid);
            }
            else if (now >= allergy.NextSymptom && symptom != null)
            {
                allergy.NextSymptom = now + _random.Next(allergy.MinSymptomInterval, allergy.MaxSymptomInterval);
                ShowSymptom(uid, symptom);
            }

            if (allergy.Severity <= allergy.SevereSeverity)
                continue;

            var target = FixedPoint2.Min(
                FixedPoint2.New((allergy.Severity - allergy.SevereSeverity) * allergy.ReactionPerSeverity),
                allergy.MaxReaction);
            var amount = FixedPoint2.Min(target - blood.GetTotalPrototypeQuantity(allergy.Reaction), allergy.MaxReactionPerUpdate);
            if (amount > FixedPoint2.Zero)
                _solution.TryAddReagent(bloodEnt.Value, allergy.Reaction.Id, amount, out _);
        }
    }

    private void ShowSymptom(EntityUid uid, AllergySymptom symptom)
    {
        if (symptom.Emote is { } emote && _chat.TryEmoteWithChat(uid, emote))
            return;

        if (symptom.Popups.Count > 0)
            _popup.PopupEntity(Loc.GetString(_random.Pick(symptom.Popups)), uid, uid);
    }

    private void OnPlayerSpawn(PlayerSpawnCompleteEvent args)
    {
        if (args.Profile.CDCharacterRecords is not { Allergens.Count: > 0 } records)
            return;

        foreach (var id in records.Allergens)
        {
            AddAllergen(args.Mob, id);
        }
    }

    /// <summary>
    /// Makes the entity react to every reagent of the allergen, including children of its reagent parents.
    /// </summary>
    public void AddAllergen(EntityUid uid, ProtoId<AllergenPrototype> id)
    {
        if (!TryGetAllergenReagents(id, out var reagents))
            return;

        if (!TryComp<AllergyComponent>(uid, out var allergy))
        {
            allergy = AddComp<AllergyComponent>(uid);
            allergy.NextUpdate = _timing.CurTime + allergy.UpdateInterval;
            if (allergy.Symptoms.Count > 0)
                allergy.Symptom = _random.Next(allergy.Symptoms.Count);
        }

        allergy.Reagents.UnionWith(reagents);
    }

    private bool TryGetAllergenReagents(ProtoId<AllergenPrototype> id, [NotNullWhen(true)] out HashSet<ProtoId<ReagentPrototype>>? reagents)
    {
        if (_allergenReagents.TryGetValue(id, out reagents))
            return true;

        if (!_prototype.TryIndex(id, out var allergen))
            return false;

        reagents = [.. allergen.Reagents];
        if (allergen.ReagentParents.Length > 0)
        {
            foreach (var reagent in _prototype.EnumeratePrototypes<ReagentPrototype>())
            {
                foreach (var (parent, _) in _prototype.EnumerateAllParents<ReagentPrototype>(reagent.ID))
                {
                    if (!allergen.ReagentParents.Contains(parent))
                        continue;

                    reagents.Add(reagent.ID);
                    break;
                }
            }
        }

        _allergenReagents[id] = reagents;
        return true;
    }
}
