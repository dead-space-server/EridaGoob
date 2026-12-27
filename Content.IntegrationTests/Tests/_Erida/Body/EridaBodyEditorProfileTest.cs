// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable

using System.IO;
using System.Linq;
using System.Text;
using Content.Client.Humanoid;
using Content.Server.Database;
using Content.Shared._Erida.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Erida.Body;

[TestFixture]
[TestOf(typeof(BodyCustomizationRules))]
public sealed class EridaBodyEditorProfileTest
{
    private static readonly string[] SyntheticSpecies = ["IPC", "Synth"];
    private static readonly string[] LegacyOrInvalidJson = ["", "{}", "null", "[", "[]"];

    private static BodyCustomization Mixed => new()
    {
        RightArm = LimbChoice.Missing,
        RightHand = LimbChoice.Missing,
        LeftArm = LimbChoice.Prosthetic("Bishop", new(360, 0, 100)),
        LeftHand = LimbChoice.Prosthetic("Xion"),
        LeftLeg = LimbChoice.Missing,
        LeftFoot = LimbChoice.Missing,
        RightFoot = LimbChoice.Prosthetic("ZengHu", new(0, 100, 0)),
        Mode = OrganMode.Custom,
        Penis = new OrganChoice("PenisKnotted", 3),
        Vulva = new OrganChoice("VulvaOpen", 1),
        Breasts = new OrganChoice("BreastsPairRound", 9),
    };

    [Test]
    public async Task InitialBodyRules()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var prototypes = pair.Server.ResolveDependency<IPrototypeManager>();
            var factory = pair.Server.ResolveDependency<IComponentFactory>();
            InitialBody Resolve(BodyCustomization body, Sex sex = Sex.Male, string species = "Human") =>
                BodyCustomizationRules.Resolve(body, species, sex, prototypes, factory);

            foreach (var species in prototypes.EnumeratePrototypes<SpeciesPrototype>().Where(p => p.RoundStart))
            {
                var capabilities = BodyCustomizationRules.GetCapabilities(species.ID, prototypes, factory);
                Assert.That(capabilities.Limbs, Is.True, species.ID);
                Assert.That(capabilities.Organs, Is.EqualTo(species.ID is not ("IPC" or "Synth")), species.ID);
                Assert.That(capabilities.CanShowOrgans(false), Is.False);
                Assert.That(capabilities.CanShowOrgans(true), Is.EqualTo(capabilities.Organs));
            }

            var male = Resolve(default);
            Assert.That(male.Settings, Is.EqualTo(default(BodyCustomization)));
            Assert.That(male.Penis, Is.EqualTo(OrganChoice.DefaultPenis));
            Assert.That(male.Vulva, Is.Null);
            var female = Resolve(default, Sex.Female);
            Assert.That(female.Penis, Is.Null);
            Assert.That(female.Vulva, Is.EqualTo(OrganChoice.DefaultVulva));
            Assert.That(Resolve(default, Sex.Unsexed).Penis, Is.Null);
            Assert.That(Resolve(default, Sex.Unsexed).Vulva, Is.Null);
            foreach (var sex in Enum.GetValues<Sex>())
            {
                Assert.That(Resolve(default, sex).Settings.Breasts, Is.Null);
                var automatic = Resolve(new BodyCustomization { Breasts = Mixed.Breasts }, sex);
                Assert.That(automatic.Settings.Breasts, Is.EqualTo(Mixed.Breasts));
                Assert.That(automatic.Settings.Mode, Is.EqualTo(OrganMode.Default));
                var none = Resolve(new BodyCustomization { Mode = OrganMode.None, Breasts = Mixed.Breasts }, sex);
                Assert.That(none.Settings.Breasts, Is.EqualTo(Mixed.Breasts));
                Assert.That(none.Penis, Is.Null);
                Assert.That(none.Vulva, Is.Null);
                foreach (var penis in new OrganChoice?[] { null, Mixed.Penis })
                foreach (var vulva in new OrganChoice?[] { null, Mixed.Vulva })
                {
                    var requested = Mixed with { Penis = penis, Vulva = vulva };
                    var custom = Resolve(requested, sex);
                    Assert.That(custom.Error, Is.Null);
                    Assert.That(custom.Settings, Is.EqualTo(requested));
                    Assert.That(custom.Penis, Is.EqualTo(penis));
                    Assert.That(custom.Vulva, Is.EqualTo(vulva));
                }
            }

            foreach (var species in SyntheticSpecies)
            {
                var synthetic = Resolve(Mixed, species: species);
                Assert.That(synthetic.Error, Is.Not.Null);
                Assert.That(synthetic.Settings, Is.EqualTo(Mixed with
                {
                    Mode = OrganMode.Default, Penis = null, Vulva = null, Breasts = null,
                }));
                Assert.That(synthetic.Penis, Is.Null);
                Assert.That(synthetic.Vulva, Is.Null);
            }

            Assert.That(Resolve(Mixed, species: "UnknownSpecies").Settings, Is.EqualTo(default(BodyCustomization)));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task InvalidEditsAreRejectedAndSavesRepairedLocally()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var prototypes = pair.Server.ResolveDependency<IPrototypeManager>();
            var factory = pair.Server.ResolveDependency<IComponentFactory>();
            void Check(BodyCustomization invalid, BodyCustomization repaired, string key)
            {
                var result = BodyCustomizationRules.Resolve(invalid, "Human", Sex.Male, prototypes, factory);
                Assert.That(result.Error?.Id, Is.EqualTo("body-editor-error-" + key));
                Assert.That(result.Settings, Is.EqualTo(repaired));
                var second = BodyCustomizationRules.Resolve(repaired, "Human", Sex.Male, prototypes, factory);
                Assert.That(second.Error, Is.Null);
                Assert.That(second.Settings, Is.EqualTo(repaired));
            }

            Check(Mixed with { RightHand = default }, Mixed, "parent");
            Check(Mixed with { LeftHand = LimbChoice.Missing }, Mixed with { LeftHand = default }, "arm");
            Check(Mixed with { RightFoot = LimbChoice.Missing }, Mixed with { RightFoot = default }, "leg");
            Check(Mixed with { RightLeg = LimbChoice.Missing, RightFoot = LimbChoice.Missing },
                Mixed with { RightFoot = default }, "leg");
            Check(Mixed with { LeftArm = LimbChoice.Prosthetic("Unknown") }, Mixed with { LeftArm = default }, "model");
            Check(Mixed with { LeftArm = new((LimbKind) 255) }, Mixed with { LeftArm = default }, "model");
            Check(Mixed with { LeftHand = LimbChoice.Prosthetic("Xion", new(-1, 150, 100)) }, Mixed, "color");
            Check(Mixed with { Penis = new OrganChoice("Unknown", 3) }, Mixed with { Penis = OrganChoice.DefaultPenis }, "organ");
            Check(Mixed with { Vulva = Mixed.Penis }, Mixed with { Vulva = OrganChoice.DefaultVulva }, "organ");
            Check(Mixed with { Penis = new OrganChoice("PenisKnotted", 4) },
                Mixed with { Penis = new OrganChoice("PenisKnotted", 2) }, "organ");
            Check(Mixed with { Vulva = new OrganChoice("VulvaOpen", 0) }, Mixed, "organ");
            Check(Mixed with { Breasts = Mixed.Penis }, Mixed with { Breasts = OrganChoice.DefaultBreasts }, "organ");
            Check(Mixed with { Breasts = new OrganChoice("BreastsPairRound", 10) },
                Mixed with { Breasts = new OrganChoice("BreastsPairRound", 3) }, "organ");
            Check(Mixed with { Mode = (OrganMode) 255 },
                Mixed with { Mode = OrganMode.Default, Penis = null, Vulva = null }, "mode");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ProfileCopiesYamlAndNetwork()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var client = pair.Client;
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBodyCustomization(Mixed);
            var copy = new HumanoidCharacterProfile(profile);
            Assert.That(profile.MemberwiseEquals(copy), Is.True);
            copy.BodyCustomization = Mixed with { LeftHand = default };
            Assert.That(profile.MemberwiseEquals(copy), Is.False);
            Assert.That(profile.BodyCustomization, Is.EqualTo(Mixed));
            Assert.That(profile.WithSex(Sex.Female).WithSpecies("Dwarf").BodyCustomization, Is.EqualTo(Mixed));

            var serializer = client.ResolveDependency<IRobustSerializer>();
            using var stream = new MemoryStream();
            serializer.Serialize(stream, profile);
            stream.Position = 0;
            Assert.That(serializer.Deserialize<HumanoidCharacterProfile>(stream).BodyCustomization, Is.EqualTo(Mixed));

            var appearance = client.ResolveDependency<IEntityManager>().System<HumanoidAppearanceSystem>();
            BodyCustomization Read(MappingDataNode root)
            {
                using var writer = new StringWriter();
                root.Write(writer);
                using var yaml = new MemoryStream(Encoding.UTF8.GetBytes(writer.ToString()));
                return appearance.FromStream(yaml, client.Session!).BodyCustomization;
            }

            var node = (MappingDataNode) appearance.ToDataNode(profile);
            Assert.That(Read(node), Is.EqualTo(Mixed));
            Assert.That(((MappingDataNode) node["profile"]).Remove("bodyCustomization"), Is.True);
            Assert.That(Read(node), Is.EqualTo(default(BodyCustomization)));
            var broken = profile.WithBodyCustomization(Mixed with { LeftHand = LimbChoice.Prosthetic("Unknown") });
            Assert.That(Read((MappingDataNode) appearance.ToDataNode(broken)), Is.EqualTo(Mixed with { LeftHand = default }));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SqliteRoundTripAndLegacyRows()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var log = server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        await using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(conn);
        var db = new ServerDbSqlite(() => builder.Options, true, cfg, true, log);
        var user = new NetUserId(Guid.NewGuid());
        var profile = new HumanoidCharacterProfile { Name = "Body Tester", Species = "Human", BodyCustomization = Mixed };
        await db.InitPrefsAsync(user, profile);

        async Task<BodyCustomization> Read()
        {
            var prefs = await db.GetPlayerPreferencesAsync(user);
            return ((HumanoidCharacterProfile) prefs!.Characters.Single().Value).BodyCustomization;
        }

        Assert.That(await Read(), Is.EqualTo(Mixed));
        await using (var ctx = new SqliteServerDbContext(builder.Options))
        {
            await ctx.Database.ExecuteSqlRawAsync("UPDATE profile SET body_customization = json_remove(body_customization, '$.Mode', '$.Penis', '$.Vulva')");
            Assert.That(await Read(), Is.EqualTo(Mixed with { Mode = OrganMode.Default, Penis = null, Vulva = null }));
        }
        foreach (var json in LegacyOrInvalidJson)
        {
            await using var ctx = new SqliteServerDbContext(builder.Options);
            await ctx.Database.ExecuteSqlInterpolatedAsync($"UPDATE profile SET body_customization = {json}");
            Assert.That(await Read(), Is.EqualTo(default(BodyCustomization)));
        }

        await using (var ctx = new SqliteServerDbContext(builder.Options))
        {
            const string damaged = """{"Mode":1,"RightArm":true,"LeftHand":{"Kind":2}}""";
            await ctx.Database.ExecuteSqlInterpolatedAsync($"UPDATE profile SET body_customization = {damaged}");
            Assert.That(await Read(), Is.EqualTo(new BodyCustomization { Mode = OrganMode.None, LeftHand = LimbChoice.Missing }));
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CatalogHasAllFourDirections()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Client.WaitAssertion(() =>
        {
            var prototypes = pair.Client.ResolveDependency<IPrototypeManager>();
            var cache = pair.Client.ResolveDependency<IResourceCache>();
            var loc = pair.Client.ResolveDependency<ILocalizationManager>();
            void Check(ResPath sprite, string state)
            {
                var rsi = cache.GetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / sprite).RSI;
                Assert.That(rsi.TryGetState(state, out var art), Is.True, $"{sprite}: {state}");
                Assert.That(art!.RsiDirections, Is.EqualTo(RsiDirectionType.Dir4), $"{sprite}: {state}");
            }

            var models = prototypes.EnumeratePrototypes<ProsthesisModelPrototype>().ToArray();
            Assert.That(models, Has.Length.EqualTo(7));
            foreach (var model in models)
            {
                Assert.That(loc.HasString(model.Name), Is.True);
                foreach (var slot in Enum.GetValues<BodyLimbSlot>())
                {
                    Assert.That(model.Layers[slot], Is.Not.Empty);
                    foreach (var state in model.Layers[slot])
                        Check(model.Sprite, state);
                }
            }

            bool[] skinTones = [false, true];
            var shapes = prototypes.EnumeratePrototypes<BodyOrganShapePrototype>().ToArray();
            Assert.That(shapes.Count(s => s.Kind == BodyOrganKind.Penis), Is.EqualTo(8));
            Assert.That(shapes.Count(s => s.Kind == BodyOrganKind.Vulva), Is.EqualTo(7));
            Assert.That(shapes.Count(s => s.Kind == BodyOrganKind.Breasts), Is.EqualTo(2));
            foreach (var shape in shapes)
            {
                Assert.That(loc.HasString(shape.Name), Is.True);
                var count = shape.Kind switch
                {
                    BodyOrganKind.Penis => 3,
                    BodyOrganKind.Vulva => 1,
                    BodyOrganKind.Breasts when shape.ID is "BreastsPair" or "BreastsPairRound" => 9,
                    _ => throw new AssertionException(shape.ID),
                };
                Assert.That(shape.States, Has.Length.EqualTo(count));
                Assert.That(shape.SkinStates, Has.Length.EqualTo(count));
                for (var size = 1; size <= count; size++)
                {
                    foreach (var skinTone in skinTones)
                    {
                        Check(shape.Sprite, shape.State(size, skinTone));
                        var behind = shape.BehindState(size, skinTone);
                        var expected = size >= 4;
                        Assert.That(behind != null, Is.EqualTo(expected), $"{shape.ID} {size} {skinTone}");
                        if (behind != null)
                            Check(shape.Sprite, behind);
                    }
                }
            }
        });
        await pair.CleanReturnAsync();
    }
}
