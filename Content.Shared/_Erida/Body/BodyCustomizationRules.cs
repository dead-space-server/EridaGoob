// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body.Components;
using Content.Shared.Body.Prototypes;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Shared._Erida.Body;

public readonly record struct BodyCapabilities(bool Limbs, bool Organs, bool SkinTone)
{
    public bool CanShowOrgans(bool nsfwContentEnabled) => Organs && nsfwContentEnabled;
}

/// <summary>
/// Keep Settings in the profile. Penis and Vulva are the resolved initial anatomy for this sex.
/// An interactive edit must be rejected when Error is present. Loading a save uses the repaired Settings.
/// </summary>
public readonly record struct InitialBody(
    BodyCustomization Settings,
    BodyCapabilities Capabilities,
    OrganChoice? Penis,
    OrganChoice? Vulva,
    LocId? Error);

/// <summary>Initial profile rules only. Never apply these to an existing body after surgery.</summary>
public static class BodyCustomizationRules
{
    private static readonly ProtoId<BodyCustomizationSpeciesPrototype> Catalog = "RoundStart";

    public static string SlotId(this BodyLimbSlot slot) => slot switch
    {
        BodyLimbSlot.RightArm => "right arm",
        BodyLimbSlot.LeftArm => "left arm",
        BodyLimbSlot.RightHand => "right hand",
        BodyLimbSlot.LeftHand => "left hand",
        BodyLimbSlot.RightLeg => "right leg",
        BodyLimbSlot.LeftLeg => "left leg",
        BodyLimbSlot.RightFoot => "right foot",
        BodyLimbSlot.LeftFoot => "left foot",
        _ => throw new ArgumentOutOfRangeException(nameof(slot)),
    };

    public static BodyCapabilities GetCapabilities(
        ProtoId<SpeciesPrototype> species,
        IPrototypeManager prototypes,
        IComponentFactory factory)
    {
        if (string.IsNullOrEmpty(species.Id)
            || !prototypes.TryIndex(species, out var race)
            || !race.RoundStart
            || !prototypes.Index(Catalog).Species.TryGetValue(species, out var art)
            || !prototypes.TryIndex(race.Prototype, out var entity)
            || !entity.TryComp<BodyComponent>(out var body, factory)
            || body.Prototype is not { } id
            || !prototypes.TryIndex(id, out var template)
            || !HasLimbSlots(template))
            return default;

        return new BodyCapabilities(true, art != BodyArtType.Synthetic, art == BodyArtType.HumanToned);
    }

    /// <summary>Check the actual graph. The name of its root varies between species.</summary>
    public static bool HasLimbSlots(BodyPrototype body)
    {
        bool Connected(string parent, string child) =>
            body.Slots.TryGetValue(parent, out var from)
            && from.Part != null
            && from.Connections.Contains(child)
            && body.Slots.TryGetValue(child, out var to)
            && to.Part != null;

        bool Chain(string root, BodyLimbSlot parent, BodyLimbSlot child) =>
            Connected(root, parent.SlotId()) && Connected(parent.SlotId(), child.SlotId());

        return Connected(body.Root, "groin")
            && Chain(body.Root, BodyLimbSlot.RightArm, BodyLimbSlot.RightHand)
            && Chain(body.Root, BodyLimbSlot.LeftArm, BodyLimbSlot.LeftHand)
            && Chain("groin", BodyLimbSlot.RightLeg, BodyLimbSlot.RightFoot)
            && Chain("groin", BodyLimbSlot.LeftLeg, BodyLimbSlot.LeftFoot);
    }

    public static InitialBody Resolve(
        HumanoidCharacterProfile profile,
        IPrototypeManager prototypes,
        IComponentFactory factory)
    {
        return Resolve(profile.BodyCustomization, profile.Species, profile.Sex, prototypes, factory);
    }

    public static InitialBody Resolve(
        BodyCustomization requested,
        ProtoId<SpeciesPrototype> species,
        Sex sex,
        IPrototypeManager prototypes,
        IComponentFactory factory)
    {
        var capabilities = GetCapabilities(species, prototypes, factory);
        if (!capabilities.Limbs)
            return new(default, default, null, null, "body-editor-error-species");

        LocId? error = null;
        var settings = requested;

        LimbChoice ValidateLimb(BodyLimbSlot slot)
        {
            var choice = requested[slot];
            switch (choice.Kind)
            {
                case LimbKind.Missing:
                case LimbKind.Native:
                    if (choice.Model != null || choice.Color != null)
                        error ??= "body-editor-error-model";
                    return new(choice.Kind);
                case LimbKind.Prosthetic when choice.Model is { } model
                                              && !string.IsNullOrEmpty(model.Id)
                                              && prototypes.TryIndex(model, out var series)
                                              && series.Layers.TryGetValue(slot, out var layers)
                                              && layers.Length > 0:
                    if (choice.Color is { Hue: >= 0 and <= 360, Saturation: >= 0 and <= 100, Value: >= 0 and <= 100 })
                        return choice;

                    error ??= "body-editor-error-color";
                    return LimbChoice.Prosthetic(model);
                default:
                    error ??= "body-editor-error-model";
                    return default;
            }
        }

        bool ValidateChain(BodyLimbSlot parent, BodyLimbSlot child)
        {
            var first = ValidateLimb(parent);
            var second = ValidateLimb(child);
            if (first.Kind == LimbKind.Missing && second.Kind != LimbKind.Missing)
            {
                error ??= "body-editor-error-parent";
                second = LimbChoice.Missing;
            }

            settings = settings.WithLimb(parent, first).WithLimb(child, second);
            return second.Kind != LimbKind.Missing;
        }

        void ValidatePair(BodyLimbSlot right, BodyLimbSlot handOrFoot, BodyLimbSlot left, BodyLimbSlot other, LocId reason)
        {
            var rightComplete = ValidateChain(right, handOrFoot);
            var leftComplete = ValidateChain(left, other);
            if (rightComplete || leftComplete)
                return;

            // Prefer restoring just one child, preserving any valid prosthesis on either side.
            error ??= reason;
            if (settings[right].Kind != LimbKind.Missing)
                settings = settings.WithLimb(handOrFoot, default);
            else if (settings[left].Kind != LimbKind.Missing)
                settings = settings.WithLimb(other, default);
            else
                settings = settings.WithLimb(right, default).WithLimb(handOrFoot, default);
        }

        ValidatePair(BodyLimbSlot.RightArm, BodyLimbSlot.RightHand, BodyLimbSlot.LeftArm, BodyLimbSlot.LeftHand,
            "body-editor-error-arm");
        ValidatePair(BodyLimbSlot.RightLeg, BodyLimbSlot.RightFoot, BodyLimbSlot.LeftLeg, BodyLimbSlot.LeftFoot,
            "body-editor-error-leg");

        OrganChoice? ValidateOrgan(OrganChoice? selection, BodyOrganKind kind, OrganChoice fallback)
        {
            if (selection is not { } value)
                return null;

            if (string.IsNullOrEmpty(value.Shape.Id)
                || !prototypes.TryIndex(value.Shape, out var shape)
                || shape.Kind != kind)
            {
                error ??= "body-editor-error-organ";
                return fallback;
            }

            if (value.Size >= 1 && value.Size <= shape.States.Length && value.Size <= shape.SkinStates.Length)
                return value;

            error ??= "body-editor-error-organ";
            return value with { Size = fallback.Size };
        }

        if (settings.Breasts != null && !capabilities.Organs)
        {
            error ??= "body-editor-error-species";
            settings.Breasts = null;
        }
        else
            settings.Breasts = ValidateOrgan(settings.Breasts, BodyOrganKind.Breasts, OrganChoice.DefaultBreasts);

        if (settings.Mode is not (OrganMode.Default or OrganMode.None or OrganMode.Custom))
        {
            error ??= "body-editor-error-mode";
            settings.Mode = OrganMode.Default;
        }

        if (!capabilities.Organs && settings.Mode == OrganMode.Custom)
        {
            error ??= "body-editor-error-species";
            settings.Mode = OrganMode.Default;
        }

        if (settings.Mode == OrganMode.Custom)
        {
            settings.Penis = ValidateOrgan(settings.Penis, BodyOrganKind.Penis, OrganChoice.DefaultPenis);
            settings.Vulva = ValidateOrgan(settings.Vulva, BodyOrganKind.Vulva, OrganChoice.DefaultVulva);
            return new(settings, capabilities, settings.Penis, settings.Vulva, error);
        }

        if (settings.Penis != null || settings.Vulva != null)
            error ??= "body-editor-error-mode";

        settings.Penis = null;
        settings.Vulva = null;
        var automatic = capabilities.Organs && settings.Mode == OrganMode.Default;
        return new(settings, capabilities,
            automatic && sex == Sex.Male ? OrganChoice.DefaultPenis : null,
            automatic && sex == Sex.Female ? OrganChoice.DefaultVulva : null,
            error);
    }
}
