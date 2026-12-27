// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Erida.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Client._Erida.Body;

public enum BodyEditorSection : byte
{
    Limbs,
    Breasts,
    Genitals,
}

/// <summary>One editing session. Every input, including a mirrored change, is validated as a whole.</summary>
public sealed class BodyEditorState(IPrototypeManager prototypes, IComponentFactory factory)
{
    private readonly Stack<BodyCustomization> _undo = [];
    private BodyCustomization? _beforeDrag;
    private ProtoId<SpeciesPrototype> _species;
    private Sex _sex;

    public BodyCustomization Value { get; private set; }
    public BodyCapabilities Capabilities { get; private set; }
    public LocId? Error { get; private set; }
    public BodyLimbSlot Selected { get; private set; } = BodyLimbSlot.LeftArm;
    public BodyEditorSection Section { get; private set; }
    public bool Private => Section != BodyEditorSection.Limbs;
    public bool Mirror { get; set; }
    public bool CanUndo => _undo.Count > 0;
    public bool Blocked => ParentMissing(Selected);
    public bool CanMirror => !Blocked && !ParentMissing(Opposite(Selected));

    public static BodyLimbSlot Opposite(BodyLimbSlot slot) => (BodyLimbSlot)((int)slot ^ 1);

    // In each four-slot group the two parents precede the corresponding hands or feet.
    public static BodyLimbSlot Parent(BodyLimbSlot slot) => (BodyLimbSlot)((int)slot & ~2);

    private bool ParentMissing(BodyLimbSlot slot) =>
        slot != Parent(slot) && Value[Parent(slot)].Kind == LimbKind.Missing;

    public void Open(HumanoidCharacterProfile? profile)
    {
        _species = profile?.Species ?? default;
        _sex = profile?.Sex ?? default;
        var body = profile == null ? default : BodyCustomizationRules.Resolve(profile, prototypes, factory);
        Capabilities = body.Capabilities;
        Value = body.Settings;
        Mirror = false;
        Selected = BodyLimbSlot.LeftArm;
        Saved();
    }

    public void Saved()
    {
        _undo.Clear();
        _beforeDrag = null;
        Section = BodyEditorSection.Limbs;
        Error = null;
    }

    public void Select(BodyLimbSlot slot)
    {
        EndDrag();
        Error = null;
        Selected = slot;
        Section = BodyEditorSection.Limbs;
        Mirror &= CanMirror;
    }

    public void ShowPrivate(bool nsfw, BodyEditorSection section = BodyEditorSection.Genitals)
    {
        EndDrag();
        Section = Capabilities.CanShowOrgans(nsfw) ? section : BodyEditorSection.Limbs;
        Error = null;
    }

    public void BeginDrag() => _beforeDrag = Value;

    public void EndDrag()
    {
        if (_beforeDrag is { } start && start != Value)
            _undo.Push(start);
        _beforeDrag = null;
    }

    public bool Undo()
    {
        EndDrag();
        if (!_undo.TryPop(out var previous))
            return false;
        Value = previous;
        Error = null;
        Mirror &= CanMirror;
        return true;
    }

    public bool Reset() => Commit(default);

    public bool Restore(BodyLimbSlot slot)
    {
        Select(slot);
        return ChangeLimbs(default, restore: true);
    }

    public bool SetKind(LimbKind kind)
    {
        var current = Value[Selected];
        if (current.Kind == kind)
            return Mirror && ChangeLimbs(current);

        return ChangeLimbs(kind switch
        {
            LimbKind.Prosthetic => LimbChoice.Prosthetic("Xion"),
            LimbKind.Missing => LimbChoice.Missing,
            _ => default,
        });
    }

    public bool SetModel(ProtoId<ProsthesisModelPrototype> model) =>
        (Mirror || Value[Selected].Model != model) && ChangeLimbs(LimbChoice.Prosthetic(model, Value[Selected].Color));

    public bool SetColor(ProsthesisColor color) =>
        ChangeLimbs(Value[Selected] with { Color = color }, recolor: true);

    private bool ChangeLimbs(LimbChoice choice, bool recolor = false, bool restore = false)
    {
        // Compare children against the initial pair throughout a drag, even if colors cross midway.
        var source = _beforeDrag ?? Value;
        var next = source;
        for (var side = 0; side < (Mirror ? 2 : 1); side++)
        {
            var slot = side == 0 ? Selected : Opposite(Selected);
            var parent = Parent(slot);
            if (restore && ParentMissing(slot))
                next = next.WithLimb(parent, default);

            var old = source[slot];
            var update = recolor ? old with { Color = choice.Color } : choice;
            if (recolor && old.Kind != LimbKind.Prosthetic)
            {
                Error = "body-editor-mirror-prosthesis";
                return false;
            }

            next = next.WithLimb(slot, update);
            if (parent != slot)
                continue;

            var child = slot + 2;
            if (!recolor || source[child] == old)
                next = next.WithLimb(child, update);
        }

        return Commit(next);
    }

    public bool SetMode(OrganMode mode) => Commit(Value with
    {
        Mode = mode,
        Penis = mode == OrganMode.Custom ? Value.Penis : null,
        Vulva = mode == OrganMode.Custom ? Value.Vulva : null,
    });

    public bool SetOrgan(BodyOrganKind kind, OrganChoice? option) => Commit(kind switch
    {
        BodyOrganKind.Penis => Value with { Mode = OrganMode.Custom, Penis = option },
        BodyOrganKind.Vulva => Value with { Mode = OrganMode.Custom, Vulva = option },
        BodyOrganKind.Breasts => Value with { Breasts = option },
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    });

    private bool Commit(BodyCustomization next)
    {
        var resolved = BodyCustomizationRules.Resolve(next, _species, _sex, prototypes, factory);
        Error = resolved.Error;
        if (Error != null || next == Value)
            return false;

        if (_beforeDrag == null)
            _undo.Push(Value);
        Value = next;
        Mirror &= CanMirror;
        return true;
    }
}
