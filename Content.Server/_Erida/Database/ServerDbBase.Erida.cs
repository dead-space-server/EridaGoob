// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Server._Erida.Records;
using Content.Shared._Erida.Body;
using Content.Shared._Erida.Records;
using Content.Shared._Erida.Roles;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server.Database;

public abstract partial class ServerDbBase
{
    private static readonly JsonSerializerOptions BodyJson = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    private static string SerializeBodyCustomization(HumanoidCharacterProfile profile) =>
        JsonSerializer.Serialize(profile.BodyCustomization, BodyJson);

    // Keep the remaining choices if a single slot in an old save has an incompatible JSON type.
    // Profile validation resolves catalogue IDs and limb dependencies after loading.
    private static BodyCustomization ParseBodyCustomization(Profile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.BodyCustomization))
            return default;

        try
        {
            using var json = JsonDocument.Parse(profile.BodyCustomization);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return default;

            T Read<T>(string name) where T : struct
            {
                if (!root.TryGetProperty(name, out var value))
                    return default;

                try
                {
                    return value.Deserialize<T>();
                }
                catch (JsonException)
                {
                    return default;
                }
            }

            var body = new BodyCustomization { Mode = Read<OrganMode>(nameof(BodyCustomization.Mode)) };
            var breasts = Read<OrganChoice>(nameof(BodyCustomization.Breasts));
            body.Breasts = breasts == default ? null : breasts;
            foreach (var slot in Enum.GetValues<BodyLimbSlot>())
                body = body.WithLimb(slot, Read<LimbChoice>(slot.ToString()));

            if (body.Mode == OrganMode.Custom)
            {
                var penis = Read<OrganChoice>(nameof(BodyCustomization.Penis));
                var vulva = Read<OrganChoice>(nameof(BodyCustomization.Vulva));
                body.Penis = penis == default ? null : penis;
                body.Vulva = vulva == default ? null : vulva;
            }

            return body;
        }
        catch (JsonException)
        {
            return default;
        }
    }

    /// <summary>
    /// Stores the alternate job titles as a JSON object of job id to title id.
    /// </summary>
    private static string SerializeJobAltTitles(HumanoidCharacterProfile humanoid)
    {
        var raw = new Dictionary<string, string>(humanoid.JobAlternateTitles.Count);
        foreach (var (job, title) in humanoid.JobAlternateTitles)
        {
            raw[job.Id] = title.Id;
        }

        return JsonSerializer.Serialize(raw);
    }

    /// <summary>
    /// Reads the alternate job titles stored as a JSON object, broken or empty data gives no titles.
    /// </summary>
    private static Dictionary<ProtoId<JobPrototype>, ProtoId<JobAlternateTitlePrototype>> ParseJobAltTitles(Profile profile)
    {
        Dictionary<ProtoId<JobPrototype>, ProtoId<JobAlternateTitlePrototype>> titles = [];
        if (string.IsNullOrEmpty(profile.JobAlternateTitles))
            return titles;

        Dictionary<string, string>? raw;
        try
        {
            raw = JsonSerializer.Deserialize<Dictionary<string, string>>(profile.JobAlternateTitles);
        }
        catch (JsonException)
        {
            return titles;
        }

        if (raw == null)
            return titles;

        foreach (var (job, title) in raw)
        {
            titles[job] = title;
        }

        return titles;
    }

    private static string SerializeCharacterRecords(HumanoidCharacterProfile humanoid)
    {
        var records = humanoid.CDCharacterRecords ?? PlayerProvidedCharacterRecords.DefaultRecords();
        using var json = RecordsSerialization.Serialize(records);
        return json.RootElement.GetRawText();
    }

    /// <summary>
    /// Reads the character records stored as a JSON object, broken or empty data gives the default records.
    /// </summary>
    private static PlayerProvidedCharacterRecords ParseCharacterRecords(Profile profile)
    {
        if (string.IsNullOrEmpty(profile.CharacterRecords))
            return PlayerProvidedCharacterRecords.DefaultRecords();

        try
        {
            using var json = JsonDocument.Parse(profile.CharacterRecords);
            if (json.RootElement.ValueKind != JsonValueKind.Object)
                return PlayerProvidedCharacterRecords.DefaultRecords();

            return RecordsSerialization.Deserialize(json);
        }
        catch (JsonException)
        {
            return PlayerProvidedCharacterRecords.DefaultRecords();
        }
    }
}
