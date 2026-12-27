// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body.Components;
using Content.Shared.Body.Events;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Erida.Body;

/// <summary>Enforce the same recipient and slot constraints for surgery and direct container transfers.</summary>
public sealed partial class BodyOrganSystem : EntitySystem
{
    [Dependency] private readonly SharedBodySystem _body = default!;
    [Dependency] private readonly IComponentFactory _factory = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly INetManager _net = default!;

    private const string PenisContainer = SharedBodySystem.OrganSlotContainerIdPrefix + EridaPenisComponent.Slot;
    private const string VulvaContainer = SharedBodySystem.OrganSlotContainerIdPrefix + EridaVulvaComponent.Slot;

    [SubscribeLocalEvent]
    private void OnPartAdded(Entity<BodyOrganRecipientComponent> recipient, ref BodyPartAddedEvent args)
    {
        if (_net.IsClient)
            return;

        // A replacement pelvis can come from an NPC or from RestoreBody.
        if (args.Part.Comp.PartType == BodyPartType.Groin)
            EnsureSlots(args.Part);
        else if (args.Slot == SharedBodySystem.BodyRootContainerId && args.Part.Comp.Children.Count > 0)
        {
            foreach (var (uid, part) in _body.GetBodyPartChildren(args.Part, args.Part.Comp))
            {
                if (part.PartType == BodyPartType.Groin)
                    EnsureSlots((uid, part));
            }
        }
    }

    private void EnsureSlots(Entity<BodyPartComponent> groin)
    {
        if (!groin.Comp.Organs.ContainsKey(EridaPenisComponent.Slot))
            _body.TryCreateOrganSlot(groin, EridaPenisComponent.Slot, out _, groin.Comp);
        if (!groin.Comp.Organs.ContainsKey(EridaVulvaComponent.Slot))
            _body.TryCreateOrganSlot(groin, EridaVulvaComponent.Slot, out _, groin.Comp);
    }

    [SubscribeLocalEvent]
    private void OnRemoved(Entity<EridaPenisComponent> ent, ref OrganRemovedFromBodyEvent args) =>
        RememberColor(ent, args.OldBody);

    [SubscribeLocalEvent]
    private void OnRemoved(Entity<EridaVulvaComponent> ent, ref OrganRemovedFromBodyEvent args) =>
        RememberColor(ent, args.OldBody);

    private void RememberColor(EntityUid organ, EntityUid body)
    {
        if (_net.IsClient || TerminatingOrDeleted(organ) || !TryComp<HumanoidAppearanceComponent>(body, out var host))
            return;

        var state = EnsureComp<DetachedOrganAppearanceComponent>(organ);
        state.Color = host.SkinColor;
        state.SkinTone = BodyCustomizationRules.GetCapabilities(host.Species, _prototypes, _factory).SkinTone;
        Dirty(organ, state);
    }

    private bool HasInstalledOrgans(EntityUid uid, BodyPartComponent part)
    {
        if (!part.Organs.ContainsKey(EridaPenisComponent.Slot) && !part.Organs.ContainsKey(EridaVulvaComponent.Slot))
            return false;

        foreach (var (_, organ) in _body.GetPartOrgans(uid, part))
        {
            if (organ.SlotId is EridaPenisComponent.Slot or EridaVulvaComponent.Slot)
                return true;
        }

        return false;
    }

    [SubscribeLocalEvent]
    private void OnRootInsert(Entity<BodyComponent> body, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Cancelled || args.Container.ID != SharedBodySystem.BodyRootContainerId)
            return;

        if (HasComp<EridaPenisComponent>(args.EntityUid) || HasComp<EridaVulvaComponent>(args.EntityUid))
        {
            args.Cancel();
            return;
        }

        if (HasComp<BodyOrganRecipientComponent>(body) || !TryComp<BodyPartComponent>(args.EntityUid, out var root)
            || root.Children.Count == 0 && root.PartType != BodyPartType.Groin)
            return;

        foreach (var (uid, part) in _body.GetBodyPartChildren(args.EntityUid, root))
        {
            if (HasInstalledOrgans(uid, part))
            {
                args.Cancel();
                return;
            }
        }
    }

    [SubscribeLocalEvent]
    private void OnInsert(Entity<BodyPartComponent> parent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        var id = args.Container.ID;
        if (id.StartsWith(SharedBodySystem.PartSlotContainerIdPrefix, StringComparison.Ordinal))
        {
            if (HasComp<EridaPenisComponent>(args.EntityUid) || HasComp<EridaVulvaComponent>(args.EntityUid)
                || TryComp<BodyPartComponent>(args.EntityUid, out var groin) && groin.PartType == BodyPartType.Groin
                && !HasComp<BodyOrganRecipientComponent>(parent.Comp.Body) && HasInstalledOrgans(args.EntityUid, groin))
                args.Cancel();

            return;
        }

        if (!id.StartsWith(SharedBodySystem.OrganSlotContainerIdPrefix, StringComparison.Ordinal))
            return;

        var isPenis = HasComp<EridaPenisComponent>(args.EntityUid);
        var isVulva = HasComp<EridaVulvaComponent>(args.EntityUid);
        if (isPenis != (id == PenisContainer) || isVulva != (id == VulvaContainer)
            || (isPenis || isVulva) && (parent.Comp.PartType != BodyPartType.Groin
                || !HasComp<BodyOrganRecipientComponent>(parent.Comp.Body)))
            args.Cancel();
    }
}
