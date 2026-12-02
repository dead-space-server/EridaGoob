// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from https://github.com/DeltaV-Station/Delta-v/blob/adb7ed93166a930609d5b708bdcd159eb74d7f11/Content.Server/_CD/Records/RecordsSerialization.cs

using Content.Shared._Erida.Records;
using Content.Shared._Erida.Allergies;
using Robust.Shared.Prototypes;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Content.Server._Erida.Records;

public static class RecordsSerialization
{
    private static int DeserializeInt(JsonElement e, string key, int def)
    {
        if (e.TryGetProperty(key, out var prop) && prop.TryGetInt32(out var v))
        {
            return v;
        }

        return def;
    }

    [return: NotNullIfNotNull(nameof(def))]
    private static string? DeserializeString(JsonElement e, string key, string? def)
    {
        if (!e.TryGetProperty(key, out var v))
            return def;

        if (v.ValueKind == JsonValueKind.String)
            return v.GetString() ?? def;

        return def;
    }

    // Erida start
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new ProtoIdConverter<AllergenPrototype>() },
    };

    private static List<ProtoId<AllergenPrototype>> DeserializeAllergens(JsonElement e, string key)
    {
        if (!e.TryGetProperty(key, out var list) || list.ValueKind != JsonValueKind.Array)
            return [];

        return list.EnumerateArray()
            .Where(x => x.ValueKind == JsonValueKind.String)
            .Select(x => new ProtoId<AllergenPrototype>(x.GetString()!))
            .ToList();
    }

    private static List<PlayerProvidedCharacterRecords.RecordEntry> DeserializeEntries(JsonElement e, string key)
    {
        if (!e.TryGetProperty(key, out var list) || list.ValueKind != JsonValueKind.Array)
            return [];

        return list.EnumerateArray()
            .Where(x => x.ValueKind == JsonValueKind.Object)
            .Select(x => new PlayerProvidedCharacterRecords.RecordEntry(
                DeserializeString(x, nameof(PlayerProvidedCharacterRecords.RecordEntry.Title), ""),
                DeserializeString(x, nameof(PlayerProvidedCharacterRecords.RecordEntry.Involved), ""),
                DeserializeString(x, nameof(PlayerProvidedCharacterRecords.RecordEntry.Description), "")))
            .ToList();
    }
    // Erida end

    /// <summary>
    /// We need to manually deserialize CharacterRecords because the easy JSON deserializer does not
    /// do exactly what we want. More specifically, we need to more robustly handle missing and extra fields
    /// <br />
    /// <br />
    /// Missing fields are filled in with their default value, extra fields are simply ignored
    /// </summary>
    public static PlayerProvidedCharacterRecords Deserialize(JsonDocument json) // Erida edit
    {
        var e = json.RootElement;
        var def = PlayerProvidedCharacterRecords.DefaultRecords();
        return new PlayerProvidedCharacterRecords(
            weight: DeserializeInt(e, nameof(def.Weight), def.Weight),
            emergencyContactName: DeserializeString(e, nameof(def.EmergencyContactName), def.EmergencyContactName),
            identifyingFeatures: DeserializeString(e, nameof(def.IdentifyingFeatures), def.IdentifyingFeatures),
            allergens: DeserializeAllergens(e, nameof(def.Allergens)), // Erida edit
            postmortemInstructions: DeserializeString(e, nameof(def.PostmortemInstructions), def.PostmortemInstructions),
            medicalEntries: DeserializeEntries(e, nameof(def.MedicalEntries)), // Erida edit
            securityEntries: DeserializeEntries(e, nameof(def.SecurityEntries)), // Erida edit
            employmentEntries: DeserializeEntries(e, nameof(def.EmploymentEntries))); // Erida edit
    }

    // Erida start
    public static JsonDocument Serialize(PlayerProvidedCharacterRecords records)
    {
        records.EnsureValid();
        return JsonSerializer.SerializeToDocument(records, Options);
    }

    private sealed class ProtoIdConverter<T> : JsonConverter<ProtoId<T>> where T : class, IPrototype
    {
        public override ProtoId<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            return new(reader.GetString() ?? string.Empty);
        }

        public override void Write(Utf8JsonWriter writer, ProtoId<T> value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value.Id);
        }
    }
    // Erida end
}
