// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Chat.Prototypes;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Erida.Allergies;

/// <summary>
/// Builds up a reaction while allergens are in the bloodstream. A mild reaction shows one symptom picked
/// for the entity, a severe one also fills the bloodstream with the reaction reagent.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(AllergySystem))]
public sealed partial class AllergyComponent : Component
{
    [DataField]
    public HashSet<ProtoId<ReagentPrototype>> Reagents = [];

    [DataField]
    public ProtoId<ReagentPrototype> Reaction = "Histamine";

    /// <summary>
    /// While this reagent is in the bloodstream the symptoms are suppressed and the reaction wears off faster.
    /// </summary>
    [DataField]
    public ProtoId<ReagentPrototype> Antihistamine = "Diphenhydramine";

    /// <summary>
    /// How strong the reaction is. Grows with allergens in the bloodstream and wears off over time.
    /// </summary>
    [DataField]
    public float Severity;

    /// <summary>
    /// Severity gained per unit of allergens in the bloodstream on each update.
    /// </summary>
    [DataField]
    public float SeverityPerUnit = 0.2f;

    [DataField]
    public float MaxSeverity = 30f;

    /// <summary>
    /// Severity lost per second.
    /// </summary>
    [DataField]
    public float SeverityDecay = 0.05f;

    [DataField]
    public float AntihistamineDecayMultiplier = 4f;

    /// <summary>
    /// Above this severity the reaction reagent is added to the bloodstream.
    /// </summary>
    [DataField]
    public float SevereSeverity = 15f;

    /// <summary>
    /// The reaction reagent is topped up to this much per point of severity above <see cref="SevereSeverity"/>.
    /// </summary>
    [DataField]
    public float ReactionPerSeverity = 4f;

    [DataField]
    public FixedPoint2 MaxReactionPerUpdate = 3;

    [DataField]
    public FixedPoint2 MaxReaction = 60;

    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(2);

    [DataField]
    public List<AllergySymptom> Symptoms =
    [
        new() { Emote = "Cough", Popups = ["erida-allergy-symptom-cough-1", "erida-allergy-symptom-cough-2"] },
        new() { Emote = "Sneeze", Popups = ["erida-allergy-symptom-sneeze-1", "erida-allergy-symptom-sneeze-2"] },
        new() { Popups = ["erida-allergy-symptom-itch-1", "erida-allergy-symptom-itch-2"] },
        new() { Popups = ["erida-allergy-symptom-eyes-1", "erida-allergy-symptom-eyes-2"] },
    ];

    /// <summary>
    /// Index in <see cref="Symptoms"/> of the symptom this entity shows, picked when the component is added.
    /// </summary>
    [DataField]
    public int Symptom;

    [DataField]
    public TimeSpan MinSymptomInterval = TimeSpan.FromSeconds(15);

    [DataField]
    public TimeSpan MaxSymptomInterval = TimeSpan.FromSeconds(40);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextSymptom;
}

/// <summary>
/// One way an allergic reaction shows itself.
/// </summary>
[DataDefinition]
public sealed partial class AllergySymptom
{
    /// <summary>
    /// Emote performed when the symptom shows. Without it, or when the emote fails, a popup is shown instead.
    /// </summary>
    [DataField]
    public ProtoId<EmotePrototype>? Emote;

    /// <summary>
    /// Popups shown to the entity when the reaction starts and when the symptom shows without an emote.
    /// </summary>
    [DataField(required: true)]
    public List<LocId> Popups = [];
}
