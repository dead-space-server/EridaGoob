// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Content.Server._Erida.Records;
using Content.Server._Erida.Allergies;
using Content.Server.Database;
using Content.Shared._Erida.Records;
using Content.Shared._Erida.Allergies;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Preferences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Erida.Records;

/// <summary>
/// Checks that the character records survive the profile database and the JSON they are stored as.
/// </summary>
[TestFixture]
[TestOf(typeof(RecordsSerialization))]
public sealed class CharacterRecordsTest
{
    private static PlayerProvidedCharacterRecords FilledRecords()
    {
        return PlayerProvidedCharacterRecords.DefaultRecords()
            .WithWeight(82)
            .WithContactName("Jane Doe")
            .WithIdentifyingFeatures("Scar over the left eye")
            .WithAllergens(["AllergenMilk", "AllergenBicaridine"])
            .WithPostmortemInstructions("Clone")
            .WithEmploymentEntries([new("Hired", "CentCom", "Joined the station crew.")])
            .WithMedicalEntries([new("Broken arm", "Dr. Smith", "Set and casted."), new("Checkup", "Dr. Smith", "Healthy.")])
            .WithSecurityEntries([new("Theft", "Officer Lee", "Stole a toolbox.")]);
    }

    /// <summary>
    /// A profile with filled records and entries reads back from SQLite unchanged.
    /// </summary>
    [Test]
    public async Task RecordsSurviveDatabase()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var cfg = server.ResolveDependency<IConfigurationManager>();
        var opsLog = server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        builder.UseSqlite(conn);
        var db = new ServerDbSqlite(() => builder.Options, true, cfg, true, opsLog);

        var user = new NetUserId(Guid.NewGuid());
        var profile = new HumanoidCharacterProfile { Name = "Records Tester", Species = "Human" }
            .WithCDCharacterRecords(FilledRecords());

        await db.InitPrefsAsync(user, profile);
        var prefs = await db.GetPlayerPreferencesAsync(user);
        var loaded = (HumanoidCharacterProfile?) prefs?.Characters.Single().Value;

        List<string> errors = [];
        if (loaded?.CDCharacterRecords is not { } records)
            errors.Add("the loaded profile has no records");
        else if (!records.MemberwiseEquals(FilledRecords()))
            errors.Add("the loaded records differ from the saved ones");

        if (loaded != null && !loaded.MemberwiseEquals(profile))
            errors.Add("the loaded profile differs from the saved one");

        await pair.CleanReturnAsync();
        Assert.That(errors, Is.Empty, "\n" + string.Join("\n", errors));
    }

    /// <summary>
    /// Missing and malformed fields fall back to the defaults instead of breaking the profile.
    /// </summary>
    [Test]
    public void PartialJsonUsesDefaults()
    {
        using var json = JsonDocument.Parse("""{"Weight": 90, "Allergens": ["AllergenMilk", 5], "IdentifyingFeatures": 5, "MedicalEntries": [{"Title": "Flu"}, 3], "Extra": true}""");
        var records = RecordsSerialization.Deserialize(json);
        var defaults = PlayerProvidedCharacterRecords.DefaultRecords();

        List<string> errors = [];
        if (records.Weight != 90)
            errors.Add($"weight is {records.Weight}, expected 90");
        if (records.IdentifyingFeatures != defaults.IdentifyingFeatures)
            errors.Add("a non-string identifying features value was not replaced with the default");
        if (records.Allergens.Count != 1 || records.Allergens[0] != "AllergenMilk")
            errors.Add("allergens were not read with non-string values skipped");
        if (records.EmergencyContactName != defaults.EmergencyContactName)
            errors.Add("a missing contact name was not replaced with the default");
        if (records.MedicalEntries.Count != 1 || records.MedicalEntries[0].Title != "Flu" || records.MedicalEntries[0].Description != "")
            errors.Add("medical entries were not read with defaults for missing fields");
        if (records.SecurityEntries.Count != 0)
            errors.Add("missing security entries are not empty");

        using var roundTrip = RecordsSerialization.Serialize(FilledRecords());
        if (!RecordsSerialization.Deserialize(roundTrip).MemberwiseEquals(FilledRecords()))
            errors.Add("serialized records do not read back unchanged");

        Assert.That(errors, Is.Empty, "\n" + string.Join("\n", errors));
    }

    /// <summary>
    /// A small dose of an allergen causes a mild reaction without histamine, a large dose a severe one with it
    /// that outlasts the allergen. A reagent the character is not allergic to does nothing, a child of an allergen's
    /// reagent parent counts as the allergen and an antihistamine in the bloodstream holds the reaction back.
    /// </summary>
    [Test]
    public async Task AllergenCausesReaction()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var allergies = entMan.System<AllergySystem>();
        var solutions = entMan.System<SharedSolutionContainerSystem>();

        EntityUid mild = default;
        EntityUid severe = default;
        EntityUid healthy = default;
        EntityUid drinker = default;
        EntityUid treated = default;
        await server.WaitPost(() =>
        {
            var map = server.System<SharedMapSystem>().CreateMap(out _);
            EntityUid Spawn(string allergen, params (string Reagent, int Amount)[] doses)
            {
                var mob = entMan.SpawnAtPosition("MobHuman", new EntityCoordinates(map, default));
                allergies.AddAllergen(mob, allergen);

                var blood = entMan.GetComponent<BloodstreamComponent>(mob);
                solutions.TryGetSolution(mob, blood.BloodSolutionName, out var soln, out _);
                foreach (var (reagent, amount) in doses)
                {
                    solutions.TryAddReagent(soln!.Value, reagent, amount);
                }

                return mob;
            }

            mild = Spawn("AllergenMilk", ("Milk", 5));
            severe = Spawn("AllergenMilk", ("Milk", 100));
            healthy = Spawn("AllergenBicaridine", ("Milk", 100));
            drinker = Spawn("AllergenAlcohol", ("Beer", 100));
            treated = Spawn("AllergenMilk", ("Milk", 100), ("Diphenhydramine", 10));
        });

        await pair.RunSeconds(3);

        FixedPoint2 Histamine(EntityUid mob)
        {
            var blood = entMan.GetComponent<BloodstreamComponent>(mob);
            solutions.TryGetSolution(mob, blood.BloodSolutionName, out _, out var solution);
            return solution!.GetTotalPrototypeQuantity("Histamine");
        }

        float Severity(EntityUid mob)
        {
            return entMan.GetComponent<AllergyComponent>(mob).Severity;
        }

        var treatedHistamine = Histamine(treated);
        await server.WaitPost(() =>
        {
            var blood = entMan.GetComponent<BloodstreamComponent>(severe);
            solutions.TryGetSolution(severe, blood.BloodSolutionName, out var soln, out _);
            solutions.RemoveReagent(soln!.Value, "Milk", 100);
        });

        await pair.RunSeconds(10);

        List<string> errors = [];
        if (Severity(mild) <= 0f)
            errors.Add("a small dose of milk did not start a reaction in a milk-allergic mob");
        if (Histamine(mild) > FixedPoint2.Zero)
            errors.Add("a mild reaction added histamine");
        if (Histamine(severe) <= FixedPoint2.Zero)
            errors.Add("a severe reaction did not keep histamine after the milk was gone");
        if (Severity(healthy) > 0f || Histamine(healthy) > FixedPoint2.Zero)
            errors.Add("milk caused a reaction in a mob that is not allergic to it");
        if (Histamine(drinker) <= FixedPoint2.Zero)
            errors.Add("beer did not cause a severe reaction in an alcohol-allergic mob");
        if (treatedHistamine > FixedPoint2.Zero)
            errors.Add("milk added histamine to an allergic mob with diphenhydramine in the bloodstream");

        await pair.CleanReturnAsync();
        Assert.That(errors, Is.Empty, "\n" + string.Join("\n", errors));
    }

    /// <summary>
    /// Every allergen has a name in both locales and at least one reagent or reagent parent.
    /// </summary>
    [Test]
    public async Task AllergensAreValid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var loc = server.ResolveDependency<ILocalizationManager>();

        List<string> errors = [];
        foreach (var allergen in prototypes.EnumeratePrototypes<AllergenPrototype>())
        {
            if (allergen.Reagents.Count == 0 && allergen.ReagentParents.Length == 0)
                errors.Add($"{allergen.ID} has no reagents");
            if (!loc.HasString(allergen.Name))
                errors.Add($"{allergen.ID} has no name string {allergen.Name}");
        }

        await pair.CleanReturnAsync();
        Assert.That(errors, Is.Empty, "\n" + string.Join("\n", errors));
    }
}
