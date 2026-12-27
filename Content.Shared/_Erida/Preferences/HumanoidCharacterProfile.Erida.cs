// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using Content.Shared._Erida.Body;
using Content.Shared._Erida.Records;
using Content.Shared._Erida.Roles;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    [DataField]
    public BodyCustomization BodyCustomization { get; set; }

    public HumanoidCharacterProfile WithBodyCustomization(BodyCustomization body) =>
        new(this) { BodyCustomization = body };

    private void ValidateBodyCustomization(IPrototypeManager prototypes, IComponentFactory factory) =>
        BodyCustomization = BodyCustomizationRules.Resolve(this, prototypes, factory).Settings;

    /// <summary>
    /// Alternate title picked for each job, jobs without an entry use their own name.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<JobPrototype>, ProtoId<JobAlternateTitlePrototype>> JobAlternateTitles { get; set; } = [];

    /// <summary>
    /// Most entries a character can have in each of its record lists.
    /// </summary>
    public const int MaxCharacterRecordEntries = 15;

    /// <summary>
    /// Medical, security and employment records the player wrote for this character.
    /// </summary>
    [DataField]
    public PlayerProvidedCharacterRecords? CDCharacterRecords { get; set; } = PlayerProvidedCharacterRecords.DefaultRecords();

    public HumanoidCharacterProfile WithCDCharacterRecords(PlayerProvidedCharacterRecords records)
    {
        return new(this) { CDCharacterRecords = records };
    }

    public HumanoidCharacterProfile WithJobAltTitle(ProtoId<JobPrototype> job, ProtoId<JobAlternateTitlePrototype>? title)
    {
        var titles = new Dictionary<ProtoId<JobPrototype>, ProtoId<JobAlternateTitlePrototype>>(JobAlternateTitles);

        if (title is { } value)
            titles[job] = value;
        else
            titles.Remove(job);

        return new(this) { JobAlternateTitles = titles };
    }

    public bool TryGetJobAltTitle(
        ProtoId<JobPrototype> job,
        IPrototypeManager prototypes,
        [NotNullWhen(true)] out JobAlternateTitlePrototype? title)
    {
        title = null;
        return JobAlternateTitles.TryGetValue(job, out var id)
               && prototypes.TryIndex(id, out title)
               && title.Job == job;
    }

    private bool JobAltTitlesEqual(HumanoidCharacterProfile other)
    {
        if (JobAlternateTitles.Count != other.JobAlternateTitles.Count)
            return false;

        foreach (var (job, title) in JobAlternateTitles)
        {
            if (!other.JobAlternateTitles.TryGetValue(job, out var otherTitle) || otherTitle != title)
                return false;
        }

        return true;
    }

    private void ValidateJobAltTitles(IPrototypeManager prototypes)
    {
        foreach (var job in JobAlternateTitles.Keys)
        {
            if (!TryGetJobAltTitle(job, prototypes, out _))
                JobAlternateTitles.Remove(job);
        }
    }

    private bool CharacterRecordsEqual(HumanoidCharacterProfile other)
    {
        if (CDCharacterRecords is not { } records || other.CDCharacterRecords is not { } otherRecords)
            return CDCharacterRecords == other.CDCharacterRecords;

        return records.MemberwiseEquals(otherRecords);
    }

    private void ValidateCharacterRecords(IPrototypeManager prototypes)
    {
        CDCharacterRecords ??= PlayerProvidedCharacterRecords.DefaultRecords();
        CDCharacterRecords.Allergens.RemoveAll(allergen => !prototypes.HasIndex(allergen));
        CDCharacterRecords.EnsureValid();

        List<PlayerProvidedCharacterRecords.RecordEntry>[] lists =
            [CDCharacterRecords.EmploymentEntries, CDCharacterRecords.MedicalEntries, CDCharacterRecords.SecurityEntries];
        foreach (var list in lists)
        {
            if (list.Count > MaxCharacterRecordEntries)
                list.RemoveRange(MaxCharacterRecordEntries, list.Count - MaxCharacterRecordEntries);
        }
    }
}
