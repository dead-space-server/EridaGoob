// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from https://github.com/DeltaV-Station/Delta-v/blob/adb7ed93166a930609d5b708bdcd159eb74d7f11/Content.Server/_CD/Records/Consoles/CharacterRecordConsoleSystem.cs

using Content.Server.Station.Systems;
using Content.Server.StationRecords.Systems;
using Content.Server.StationRecords;
using Content.Shared.CriminalRecords;
using Content.Shared.Power;
using Content.Shared.Security;
using Content.Shared.StationRecords;
using Content.Shared.UserInterface;
using Content.Shared.Verbs;
using Content.Shared._Erida.Records;
using Robust.Server.GameObjects;

namespace Content.Server._Erida.Records.Consoles;

public sealed class CharacterRecordConsoleSystem : EntitySystem
{
    [Dependency] private readonly CharacterRecordsSystem _characterRecords = default!;
    [Dependency] private readonly StationRecordsSystem _records = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        // Erida start
        SubscribeLocalEvent<CharacterRecordsComponent, CharacterRecordsModifiedEvent>(OnRecordsModified);
        SubscribeLocalEvent<CharacterRecordConsoleComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<CharacterRecordConsoleComponent, PowerChangedEvent>(OnPowerChanged);
        // Erida end

        Subs.BuiEvents<CharacterRecordConsoleComponent>(CharacterRecordConsoleKey.Key,
            subr =>
            {
                subr.Event<BoundUIOpenedEvent>((uid, component, _) => UpdateUi(uid, component));
                subr.Event<CharacterRecordConsoleSelectMsg>(OnKeySelect);
                subr.Event<CharacterRecordsConsoleFilterMsg>(OnFilterApplied);
            });
    }

    private void OnFilterApplied(Entity<CharacterRecordConsoleComponent> ent, ref CharacterRecordsConsoleFilterMsg msg)
    {
        ent.Comp.Filter = msg.Filter;
        UpdateUi(ent);
    }

    private void OnKeySelect(Entity<CharacterRecordConsoleComponent> ent, ref CharacterRecordConsoleSelectMsg msg)
    {
        ent.Comp.SelectedIndex = msg.CharacterRecordKey;
        UpdateUi(ent);
    }

    // Erida start
    private void OnRecordsModified(Entity<CharacterRecordsComponent> ent, ref CharacterRecordsModifiedEvent args)
    {
        var query = EntityQueryEnumerator<CharacterRecordConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (!_ui.IsUiOpen(uid, CharacterRecordConsoleKey.Key)
                || GetConsoleStation(uid, console) != ent.Owner)
                continue;

            UpdateUi(uid, console);
        }
    }

    private void OnGetVerbs(Entity<CharacterRecordConsoleComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess
            || !args.CanInteract
            || !TryComp<ActivatableUIComponent>(ent, out var activatable)
            || Equals(activatable.Key, CharacterRecordConsoleKey.Key))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("erida-records-console-verb"),
            Act = () => OpenRecords(ent, user),
        });
    }

    private void OnPowerChanged(Entity<CharacterRecordConsoleComponent> ent, ref PowerChangedEvent args)
    {
        if (!args.Powered)
            _ui.CloseUi(ent.Owner, CharacterRecordConsoleKey.Key);
    }

    private void OpenRecords(EntityUid console, EntityUid user)
    {
        var attempt = new ActivatableUIOpenAttemptEvent(user, false);
        RaiseLocalEvent(console, attempt);
        if (attempt.Cancelled)
            return;

        _ui.OpenUi(console, CharacterRecordConsoleKey.Key, user);
    }

    private EntityUid? GetConsoleStation(EntityUid console, CharacterRecordConsoleComponent comp)
    {
        return comp.ConsoleType is RecordConsoleType.Generic or RecordConsoleType.Admin
            ? _station.GetStationInMap(Transform(console).MapID)
            : _station.GetOwningStation(console);
    }

    private static FullCharacterRecords FilterForConsole(FullCharacterRecords record, RecordConsoleType type)
    {
        if (type is RecordConsoleType.Admin or RecordConsoleType.Generic)
            return record;

        var pRecords = record.PRecords;
        if (type != RecordConsoleType.Employment)
            pRecords = pRecords.WithEmploymentEntries([]);
        if (type != RecordConsoleType.Medical)
        {
            pRecords = pRecords.WithMedicalEntries([])
                .WithAllergens([])
                .WithPostmortemInstructions("");
        }
        if (type != RecordConsoleType.Security)
            pRecords = pRecords.WithSecurityEntries([]).WithIdentifyingFeatures("");

        var security = type == RecordConsoleType.Security;
        return new FullCharacterRecords(pRecords,
            record.StationRecordsKey,
            record.Name,
            record.Age,
            record.JobTitle,
            record.JobIcon,
            record.Species,
            record.Gender,
            record.Sex,
            security ? record.Fingerprint : null,
            security ? record.DNA : null);
    }
    // Erida end

    private void UpdateUi(EntityUid entity, CharacterRecordConsoleComponent? console = null)
    {
        if (!Resolve(entity, ref console))
            return;

        // Begin DeltaV - lpo record tablet requires finding right station without GetOwningStation
        var station = GetConsoleStation(entity, console); // Erida edit
        if (!HasComp<StationRecordsComponent>(station) || !HasComp<CharacterRecordsComponent>(station))
        {
            SendState(entity, new CharacterRecordConsoleState { ConsoleType = console.ConsoleType });
            return;
        }
        // End DeltaV - lpo record tablet requires finding right station without GetOwningStation

        var characterRecords = _characterRecords.QueryRecords(station.Value);
        // Get the name and station records key display from the list of records
        Dictionary<uint, CharacterRecordConsoleState.CharacterInfo> names = [];
        foreach (var (i, r) in characterRecords)
        {
            // Admins get additional info to make it easier to run commands
            // Erida start
            var nameJob = console.ConsoleType == RecordConsoleType.Admin && TryGetNetEntity(r.Owner, out var netEnt)
                ? $"{r.Name} ({netEnt}, {r.JobTitle})"
                : $"{r.Name} ({r.JobTitle})";
            // Erida end

            // Apply any filter the user has set
            if (console.Filter != null)
            {
                if (IsSkippedRecord(console.Filter, r, nameJob))
                    continue;
            }

            if (names.ContainsKey(i))
            {
                Log.Error(
                    $"We somehow have duplicate character record keys, NetEntity: {i}, Entity: {entity}, Character Name: {r.Name}");
            }

            names[i] = new CharacterRecordConsoleState.CharacterInfo
                { CharacterDisplayName = nameJob, StationRecordKey = r.StationRecordsKey };
        }

        var record =
            console.SelectedIndex == null || !characterRecords.TryGetValue(console.SelectedIndex!.Value, out var value)
                ? null
                : value;
        (SecurityStatus, string?)? securityStatus = null;

        // If we need the character's security status, gather it from the criminal records
        if ((console.ConsoleType == RecordConsoleType.Admin ||
             console.ConsoleType == RecordConsoleType.Security)
            && record?.StationRecordsKey != null)
        {
            var key = new StationRecordKey(record.StationRecordsKey.Value, station.Value);
            if (_records.TryGetRecord<CriminalRecord>(key, out var entry))
                securityStatus = (entry.Status, entry.Reason);
        }

        SendState(entity,
            new CharacterRecordConsoleState
            {
                ConsoleType = console.ConsoleType,
                CharacterList = names,
                SelectedIndex = console.SelectedIndex,
                SelectedRecord = record == null ? null : FilterForConsole(record, console.ConsoleType), // Erida edit
                Filter = console.Filter,
                SelectedSecurityStatus = securityStatus,
            });
    }

    private void SendState(EntityUid entity, CharacterRecordConsoleState state)
    {
        _ui.SetUiState(entity, CharacterRecordConsoleKey.Key, state);
    }

    /// <summary>
    /// Almost exactly the same as <see cref="StationRecordsSystem.IsSkipped"/>
    /// </summary>
    private static bool IsSkippedRecord(StationRecordsFilter filter,
        FullCharacterRecords record,
        string nameJob)
    {
        var isFilter = filter.Value.Length > 0;

        if (!isFilter)
            return false;

        var filterLowerCaseValue = filter.Value.ToLower();

        return filter.Type switch
        {
            StationRecordFilterType.Name =>
                !nameJob.Contains(filterLowerCaseValue, StringComparison.CurrentCultureIgnoreCase),
            // DeltaV - start of silicon bio filters fix
            StationRecordFilterType.Prints => record.Fingerprint == null
                || IsFilterWithSomeCodeValue(record.Fingerprint, filterLowerCaseValue),
            StationRecordFilterType.DNA => record.DNA == null
                || IsFilterWithSomeCodeValue(record.DNA, filterLowerCaseValue),
            // DeltaV - start of silicon bio filters fix
            _ => throw new ArgumentOutOfRangeException(nameof(filter), "Invalid Character Record filter type"),
        };
    }

    private static bool IsFilterWithSomeCodeValue(string value, string filter)
    {
        return !value.StartsWith(filter, StringComparison.CurrentCultureIgnoreCase);
    }
}
