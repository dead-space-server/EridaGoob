// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Database;
using Content.Shared.Roles;
using Content.Shared.StationRecords;
using Robust.Shared.Prototypes;
using static Content.Shared.Access.Components.IdCardConsoleComponent;

namespace Content.Server.Access.Systems;

public sealed partial class IdCardConsoleSystem
{
    [Dependency] private readonly StationSystem _station = default!;

    [SubscribeLocalEvent]
    private void OnEditTargetIdMessage(EntityUid uid, IdCardConsoleComponent component, EditTargetIdMessage args)
    {
        component.LastEditSequences[GetNetEntity(args.Actor)] = args.Sequence;

        if (args.Actor is not { Valid: true } player ||
            component.TargetIdSlot.Item is not { Valid: true } target ||
            GetNetEntity(target) != args.Target ||
            !PrivilegedIdIsAuthorized(uid, component, out var privilegedId) ||
            !TryComp<IdCardComponent>(target, out var card))
        {
            // The client has already applied the change locally, so it needs the real state back
            UpdateUserInterface(uid, component, args);
            return;
        }

        switch (args.Edit)
        {
            case CardEdit.FullName:
                WriteDetails(target, card, player, fullName: args.Value);
                break;
            case CardEdit.JobTitle:
                WriteDetails(target, card, player, jobTitle: args.Value);
                break;
            case CardEdit.Preset:
            case CardEdit.Access:
            case CardEdit.AllAccess:
                EditAccess(uid, target, privilegedId.Value, player, card, args);
                break;
        }

        UpdateUserInterface(uid, component, args);
    }

    [SubscribeLocalEvent]
    private void OnUiClosed(Entity<IdCardConsoleComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.UiKey is IdCardConsoleUiKey.Key)
            ent.Comp.LastEditSequences.Remove(GetNetEntity(args.Actor));
    }

    /// <summary>
    /// Keeps the upstream console window working through the same checks as <see cref="EditTargetIdMessage"/>.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnWriteToTargetIdMessage(EntityUid uid, IdCardConsoleComponent component, WriteToTargetIdMessage args)
    {
        if (args.Actor is { Valid: true } player &&
            component.TargetIdSlot.Item is { Valid: true } target &&
            PrivilegedIdIsAuthorized(uid, component, out var privilegedId) &&
            TryComp<IdCardComponent>(target, out var card))
        {
            _prototype.TryIndex(args.JobPrototype, out var job);
            WriteDetails(target, card, player, args.FullName, args.JobTitle, job);

            if (_access.TryGetTags(target) is { } tags)
            {
                var editable = GetEditableAccess(uid, privilegedId.Value, UsesExtendedJobAccess(uid));
                var oldTags = tags.ToHashSet();
                HashSet<ProtoId<AccessLevelPrototype>> newTags = [.. oldTags];
                newTags.ExceptWith(editable);
                newTags.UnionWith(args.AccessList.Where(editable.Contains));
                WriteAccess(target, player, oldTags, newTags);
            }
        }

        UpdateUserInterface(uid, component, args);
    }

    private HashSet<ProtoId<AccessLevelPrototype>> GetEditableAccess(EntityUid console, EntityUid privilegedId, bool extended)
    {
        var editable = GetConsoleAccessLevels(console, extended);
        editable.IntersectWith(_accessReader.FindAccessTags(privilegedId));
        return editable;
    }

    private void EditAccess(EntityUid console, EntityUid target, EntityUid privilegedId, EntityUid player,
        IdCardComponent card, EditTargetIdMessage edit)
    {
        if (_access.TryGetTags(target) is not { } tags)
            return;

        var extended = UsesExtendedJobAccess(console);
        var editable = GetEditableAccess(console, privilegedId, extended);
        var oldTags = tags.ToHashSet();
        HashSet<ProtoId<AccessLevelPrototype>> newTags = [.. oldTags];

        switch (edit.Edit)
        {
            case CardEdit.Preset:
                var job = GetConsoleJobs().FirstOrDefault(candidate => candidate.ID == edit.Value);
                if (job == null)
                    return;

                var jobAccess = _access.GetJobAccess(job, extended);
                jobAccess.IntersectWith(editable);
                newTags.ExceptWith(editable);
                newTags.UnionWith(jobAccess);
                WriteDetails(target, card, player, jobTitle: job.LocalizedName, job: job);
                break;
            case CardEdit.Access:
                ProtoId<AccessLevelPrototype> level = edit.Value;
                if (!editable.Contains(level))
                    return;

                if (edit.Enabled)
                    newTags.Add(level);
                else
                    newTags.Remove(level);
                break;
            case CardEdit.AllAccess:
                if (edit.Enabled)
                    newTags.UnionWith(editable);
                else
                    newTags.ExceptWith(editable);
                break;
        }

        WriteAccess(target, player, oldTags, newTags);
    }

    private bool UsesExtendedJobAccess(EntityUid console) =>
        TryComp(_station.GetOwningStation(console), out StationJobsComponent? jobs) && jobs.ExtendedAccess;

    private IdCardConsoleBoundUserInterfaceState BuildConsoleState(EntityUid console, IdCardConsoleComponent component)
    {
        var operatorId = component.PrivilegedIdSlot.Item;
        var targetId = component.TargetIdSlot.Item;
        TryComp<IdCardComponent>(targetId, out var card);
        TryComp<AccessComponent>(targetId, out var access);

        var job = card?.JobPrototype ?? new ProtoId<JobPrototype>(string.Empty);
        if (TryComp<StationRecordKeyStorageComponent>(targetId, out var keyStorage) &&
            keyStorage.Key is { } key &&
            _record.TryGetRecord<GeneralStationRecord>(key, out var record))
        {
            job = record.JobPrototype;
        }

        var validOperator = operatorId is { Valid: true } ? operatorId : null;
        var validTarget = targetId is { Valid: true } ? targetId : null;
        return new IdCardConsoleBoundUserInterfaceState(
            component.PrivilegedIdSlot.HasItem,
            PrivilegedIdIsAuthorized(console, component, out _),
            validTarget.HasValue,
            card?.FullName,
            card?.LocalizedJobTitle,
            access?.Tags.ToList(),
            validOperator is { } operatorEntity ? _accessReader.FindAccessTags(operatorEntity).ToList() : null,
            job,
            validOperator is { } operatorCard ? Name(operatorCard) : string.Empty,
            validTarget is { } targetCard ? Name(targetCard) : string.Empty,
            GetNetEntity(validOperator),
            GetNetEntity(validTarget),
            validTarget.HasValue && UsesExtendedJobAccess(console),
            card?.JobIcon)
        {
            LastEditSequences = new(component.LastEditSequences),
        };
    }

    private void WriteDetails(EntityUid targetId, IdCardComponent card, EntityUid player,
        string? fullName = null, string? jobTitle = null, JobPrototype? job = null)
    {
        if (fullName != null)
            _idCard.TryChangeFullName(targetId, fullName, card, player);

        if (jobTitle != null)
            _idCard.TryChangeJobTitle(targetId, jobTitle, card, player);

        if (job != null)
        {
            if (_prototype.TryIndex(job.Icon, out var icon))
                _idCard.TryChangeJobIcon(targetId, icon, card, player);
            _idCard.TryChangeJobDepartment(targetId, job, card);
            card.JobPrototype = job.ID;
            Dirty(targetId, card);
        }

        UpdateCardRecord(targetId, fullName == null ? null : card.FullName ?? string.Empty,
            jobTitle == null ? null : card.LocalizedJobTitle ?? string.Empty, job);
    }

    private void WriteAccess(EntityUid targetId, EntityUid player,
        HashSet<ProtoId<AccessLevelPrototype>> oldTags, HashSet<ProtoId<AccessLevelPrototype>> newTags)
    {
        if (oldTags.SetEquals(newTags) || !_access.TrySetTags(targetId, newTags))
            return;

        var addedTags = newTags.Except(oldTags).Select(tag => "+" + tag);
        var removedTags = oldTags.Except(newTags).Select(tag => "-" + tag);
        _adminLogger.Add(LogType.Action,
            $"{player} changed access on {targetId}: [{string.Join(", ", addedTags.Concat(removedTags))}] [{string.Join(", ", newTags)}]");
    }

    private void UpdateCardRecord(EntityUid targetId, string? newFullName, string? newJobTitle, JobPrototype? newJobProto)
    {
        if (!TryComp<StationRecordKeyStorageComponent>(targetId, out var keyStorage)
            || keyStorage.Key is not { } key
            || !_record.TryGetRecord<GeneralStationRecord>(key, out var record))
        {
            return;
        }

        if (newFullName != null)
            record.Name = newFullName;
        if (newJobTitle != null)
            record.JobTitle = newJobTitle;

        if (newJobProto != null)
        {
            record.JobPrototype = newJobProto.ID;
            record.JobIcon = newJobProto.Icon;
        }

        _record.Synchronize(key);
    }
}
