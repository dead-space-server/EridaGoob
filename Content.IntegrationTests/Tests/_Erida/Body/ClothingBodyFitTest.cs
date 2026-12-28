// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable

using System.Linq;
using Content.Client._Erida.Body;
using Content.Client._Erida.Clothing.BodyFit;
using Content.Client.Humanoid;
using Content.Client.Inventory;
using Content.Client.Items.Systems;
using Content.Client.Lobby;
using Content.Goobstation.Shared.Stains;
using Content.Server.Station.Systems;
using Content.Shared._Erida.Body;
using Content.Shared._Erida.Clothing.BodyFit;
using Content.Shared.CCVar;
using Content.Shared.Clothing.Components;
using Content.Shared.Foldable;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Erida.Body;

[TestFixture]
[TestOf(typeof(ClothingBodyFitSystem))]
public sealed class ClothingBodyFitTest
{
    [Test]
    public async Task DummyAppliesAndRestoresFitLayers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var em = client.EntMan;
            var controller = client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();
            var appearance = em.System<HumanoidAppearanceSystem>();
            var inventory = em.System<ClientInventorySystem>();
            var sprites = em.System<SpriteSystem>();

            HumanoidCharacterProfile Profile(int? size) => HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithSex(Sex.Female)
                .WithBodyCustomization(new BodyCustomization
                {
                    Breasts = size is { } value ? new OrganChoice("BreastsPair", value) : null,
                });

            string? LayerState(EntityUid uid, string key)
            {
                var sprite = em.GetComponent<SpriteComponent>(uid);
                return sprites.LayerMapTryGet((uid, sprite), key, out var index, false)
                    ? sprite.LayerData[index].State.Name
                    : null;
            }

            EntityUid Equip(EntityUid uid, string proto, string slot)
            {
                var item = em.Spawn(proto, MapCoordinates.Nullspace);
                Assert.That(inventory.TryEquip(uid, item, slot, silent: true, force: true), Is.True);
                return item;
            }

            var small = controller.LoadProfileEntity(Profile(1), null, false);
            var large = controller.LoadProfileEntity(Profile(null), null, false);
            var shirt = Equip(small, "ClothingUndershirtShirt", "underweart");
            Assert.That(LayerState(small, "underweart-0-displacement"), Is.EqualTo("plain-1"));
            appearance.LoadProfile(small, Profile(null));
            Assert.That(LayerState(small, "underweart-0-displacement"), Is.Null);
            appearance.LoadProfile(small, Profile(1));
            Assert.That(inventory.TryUnequip(small, "underweart", silent: true, force: true, reparent: false), Is.True);
            Assert.That(LayerState(small, "underweart-0-displacement"), Is.Null);
            em.DeleteEntity(shirt);

            var smallSuit = Equip(small, "ClothingUniformJumpsuitColorGrey", "jumpsuit");
            var smallPack = Equip(small, "ClothingBackpack", "back");
            var largeSuit = Equip(large, "ClothingUniformJumpsuitColorGrey", "jumpsuit");
            var largePack = Equip(large, "ClothingBackpack", "back");

            var sprite = em.GetComponent<SpriteComponent>(large);
            appearance.LoadProfile(large, Profile(null));
            var baselineCount = sprite.LayerData.Count;
            Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("jumpsuit-female"));
            Assert.That(LayerState(large, "back-0-displacement"), Is.Null);

            appearance.LoadProfile(large, Profile(9));
            Assert.That(LayerState(small, "jumpsuit-0-displacement"), Is.EqualTo("female-1"));
            Assert.That(LayerState(small, "back-0-displacement"), Is.EqualTo("straps-1"));
            Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("female-9"));
            Assert.That(LayerState(large, "back-0-displacement"), Is.EqualTo("straps-9"));

            // Salvage webbing keeps the current size without affecting other dummies.
            Assert.That(sprites.LayerMapTryGet((large, sprite), "jumpsuit-0", out var suitIndex, false), Is.True);
            var originalSuit = sprite.LayerData[suitIndex];
            var salvage = Equip(large, "ClothingBeltSalvageWebbing", "belt");
            Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("female-9"));
            Assert.That(LayerState(large, "belt-0-displacement"), Is.EqualTo("harness-9"));
            Assert.That(sprites.LayerMapTryGet((large, sprite), "jumpsuit-0", out suitIndex, false), Is.True);
            Assert.That(sprite.LayerData[suitIndex], Is.SameAs(originalSuit));
            Assert.That(LayerState(large, "back-0-displacement"), Is.EqualTo("straps-9"));
            Assert.That(LayerState(small, "jumpsuit-0-displacement"), Is.EqualTo("female-1"));
            Assert.That(LayerState(small, "back-0-displacement"), Is.EqualTo("straps-1"));
            Assert.That(inventory.TryUnequip(large, "belt", silent: true, force: true, reparent: false), Is.True);

            string[] panelBelts =
            [
                "ClothingBeltMilitaryWebbingMedFilled", "ClothingBeltMilitaryWebbingERT",
                "ClothingBeltSecurityWebbingMedical", "ClothingBeltSecurityWebbingContractor",
                "ClothingBeltMercWebbing", "ClothingBeltNTNavyWebbing", "ClothingBeltInteQWebbing",
                "ClothingBeltMilitaryWebbingCMO", "ClothingBeltMilitaryWebbingBSO", "ClothingBeltDeathsquadWebbing",
            ];
            foreach (var proto in panelBelts)
            {
                var belt = Equip(large, proto, "belt");
                Assert.That(LayerState(large, "belt-0-displacement"), Is.EqualTo("panel-5"), proto);
                Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("female-5"), proto);
                Assert.That(inventory.TryUnequip(large, "belt", silent: true, force: true, reparent: false), Is.True);
                em.DeleteEntity(belt);
            }

            // Security webbing compresses to 5; adding armor compresses the whole outfit to 3.
            var webbing = Equip(large, "ClothingBeltSecurityWebbing", "belt");
            Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("female-5"));
            Assert.That(LayerState(large, "belt-0-displacement"), Is.EqualTo("panel-5"));
            Assert.That(LayerState(large, "back-0-displacement"), Is.EqualTo("straps-5"));

            var armor = Equip(large, "ClothingOuterArmorBasic", "outerClothing");
            Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("female-3"));
            Assert.That(LayerState(large, "outerClothing-0-displacement"), Is.EqualTo("armor-3"));
            Assert.That(LayerState(large, "belt-0-displacement"), Is.EqualTo("panel-3"));
            Assert.That(LayerState(large, "back-0-displacement"), Is.EqualTo("straps-3"));
            Assert.That(LayerState(small, "jumpsuit-0-displacement"), Is.EqualTo("female-1"));
            Assert.That(LayerState(small, "back-0-displacement"), Is.EqualTo("straps-1"));

            // Unequipping armor and webbing restores the prior silhouettes in reverse order.
            Assert.That(inventory.TryUnequip(large, "outerClothing", silent: true, force: true, reparent: false), Is.True);
            Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("female-5"));
            Assert.That(LayerState(large, "belt-0-displacement"), Is.EqualTo("panel-5"));
            Assert.That(LayerState(large, "back-0-displacement"), Is.EqualTo("straps-5"));

            Assert.That(inventory.TryUnequip(large, "belt", silent: true, force: true, reparent: false), Is.True);
            Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("female-9"));
            Assert.That(LayerState(large, "back-0-displacement"), Is.EqualTo("straps-9"));

            // Hardsuit locks the outer geometry regardless of body size beneath it.
            var hardsuit = Equip(large, "ClothingOuterHardsuitEngineering", "outerClothing");
            Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("jumpsuit-female"));
            Assert.That(LayerState(large, "outerClothing-0-displacement"), Is.Null);
            Assert.That(LayerState(large, "back-0-displacement"), Is.EqualTo("straps-rigid"));

            appearance.LoadProfile(large, Profile(1));
            Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("jumpsuit-female"));
            Assert.That(LayerState(large, "outerClothing-0-displacement"), Is.Null);
            Assert.That(LayerState(large, "back-0-displacement"), Is.EqualTo("straps-rigid"));

            Assert.That(inventory.TryUnequip(large, "outerClothing", silent: true, force: true, reparent: false), Is.True);
            Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("female-1"));
            Assert.That(LayerState(large, "back-0-displacement"), Is.EqualTo("straps-1"));

            // Unknown closed outer clothing falls back to native displacement until supported.
            appearance.LoadProfile(large, Profile(7));
            var coat = Equip(large, "ClothingOuterCoatLab", "outerClothing");
            Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("jumpsuit-female"));
            Assert.That(LayerState(large, "back-0-displacement"), Is.Null);
            Assert.That(inventory.TryUnequip(large, "outerClothing", silent: true, force: true, reparent: false), Is.True);
            Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("female-7"));
            Assert.That(LayerState(large, "back-0-displacement"), Is.EqualTo("straps-7"));

            // Equipping armor before jumpsuit and backpack yields the same compressed outfit.
            Assert.That(inventory.TryUnequip(large, "jumpsuit", silent: true, force: true, reparent: false), Is.True);
            Assert.That(LayerState(large, "back-0-displacement"), Is.Null);
            Assert.That(inventory.TryUnequip(large, "back", silent: true, force: true, reparent: false), Is.True);
            Assert.That(inventory.TryEquip(large, armor, "outerClothing", silent: true, force: true), Is.True);
            Assert.That(inventory.TryEquip(large, largeSuit, "jumpsuit", silent: true, force: true), Is.True);
            Assert.That(inventory.TryEquip(large, largePack, "back", silent: true, force: true), Is.True);
            Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("female-3"));
            Assert.That(LayerState(large, "outerClothing-0-displacement"), Is.EqualTo("armor-3"));
            Assert.That(LayerState(large, "back-0-displacement"), Is.EqualTo("straps-3"));
            Assert.That(inventory.TryUnequip(large, "outerClothing", silent: true, force: true, reparent: false), Is.True);

            // A partial panel must fit both exposed layers even without a jumpsuit.
            Assert.That(inventory.TryUnequip(large, "jumpsuit", silent: true, force: true, reparent: false), Is.True);
            Assert.That(inventory.TryEquip(large, webbing, "belt", silent: true, force: true), Is.True);
            Assert.That(LayerState(large, BodyVisualSystem.BreastsLayer), Does.StartWith("breasts_pair_e_"));
            Assert.That(LayerState(large, BodyVisualSystem.BreastsBehindLayer), Does.StartWith("breasts_pair_e_"));
            appearance.LoadProfile(large, Profile(8));
            Assert.That(LayerState(large, BodyVisualSystem.BreastsLayer), Does.StartWith("breasts_pair_e_"));
            Assert.That(inventory.TryUnequip(large, "belt", silent: true, force: true, reparent: false), Is.True);
            Assert.That(LayerState(large, BodyVisualSystem.BreastsLayer), Does.StartWith("breasts_pair_h_"));
            Assert.That(LayerState(large, BodyVisualSystem.BreastsBehindLayer), Does.StartWith("breasts_pair_h_"));
            Assert.That(inventory.TryEquip(large, largeSuit, "jumpsuit", silent: true, force: true), Is.True);

            // Clearing the breast choice restores vanilla jumpsuit displacement and the baseline layer count.
            appearance.LoadProfile(large, Profile(null));
            Assert.That(LayerState(large, "jumpsuit-0-displacement"), Is.EqualTo("jumpsuit-female"));
            Assert.That(LayerState(large, "back-0-displacement"), Is.Null);
            Assert.That(sprite.LayerData.Count, Is.EqualTo(baselineCount));

            EntityUid[] toDelete = [salvage, armor, webbing, hardsuit, coat, smallSuit, smallPack, largeSuit, largePack, small, large];
            foreach (var uid in toDelete)
                em.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ResolveVisibleOutfit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var fit = client.EntMan.System<ClothingBodyFitSystem>();
            var body = new OrganChoice("BreastsPair", 7);
            var suit = new BodyFitLayer("ClothingUniformJumpsuitColorGrey", "jumpsuit", "equipped-INNERCLOTHING",
                new ResPath("/Textures/_Goobstation/Clothing/Uniforms/Jumpsuit/color/grey.rsi"), 24, ClosedTop: true);
            var pack = new BodyFitLayer("ClothingBackpack", "back", "equipped-BACKPACK",
                new ResPath("/Textures/_Erida/Clothing/Back/Backpacks/backpack.rsi"), 40);
            var panel = new BodyFitLayer("ClothingBeltSecurityWebbing", "belt", "equipped-BELT",
                new ResPath("/Textures/_Erida/Clothing/Belt/securitywebbing.rsi"), 38);
            var harness = new BodyFitLayer("ClothingBeltSalvageWebbing", "belt", "equipped-BELT",
                new ResPath("/Textures/_Erida/Clothing/Belt/salvagewebbing.rsi"), 38);
            var armor = new BodyFitLayer("ClothingOuterArmorBasic", "outerClothing", "equipped-OUTERCLOTHING",
                new ResPath("/Textures/_Erida/Clothing/OuterClothing/Armor/security.rsi"), 35, ClosedTop: true);
            var rigid = new BodyFitLayer("ClothingOuterHardsuitEngineering", "outerClothing", "equipped-OUTERCLOTHING",
                new ResPath("/Textures/_Erida/Clothing/OuterClothing/Hardsuits/engineering.rsi"), 35, ClosedTop: true);

            BodyFitResult? Resolve(params BodyFitLayer[] layers) => fit.Resolve("Human", body, layers);

            Assert.That(fit.Resolve("Human", null, [suit]), Is.Null);
            Assert.That(fit.Resolve("Vox", body, [suit]), Is.Null);
            Assert.That(fit.Resolve("Resomi", body, [suit]), Is.Null);
            Assert.That(fit.Resolve("Human", new OrganChoice("PenisHuman", 1), [suit]), Is.Null);
            Assert.That(fit.Resolve("Human", new OrganChoice("BreastsPairRound", 8), [suit])?.Size, Is.EqualTo(8));
            Assert.That(fit.Resolve("Reptilian", body with { Size = 4 }, [suit])?.Size, Is.EqualTo(4));
            int[] sizes = [0, 1, 2, 4, 6, 8, 9, 10];
            foreach (var size in sizes)
            {
                var result = fit.Resolve("Human", body with { Size = size }, [suit, armor]);
                Assert.That(result?.Size, Is.EqualTo(size switch
                {
                    >= 1 and <= 2 => size,
                    >= 3 and <= 9 => 3,
                    _ => (int?) null,
                }));
            }

            Assert.That(Resolve(), Is.Null);
            Assert.That(Resolve(suit with { Sprite = pack.Sprite }, pack), Is.Null);
            Assert.That(Resolve(suit with { Slot = "belt" }), Is.Null);
            Assert.That(Resolve(suit with { Item = pack.Item }), Is.Null);
            Assert.That(Resolve(suit, armor with { State = "unknown" }), Is.Null);
            Assert.That(Resolve(suit, armor with { State = "open", ClosedTop = false }), Is.EqualTo(Resolve(suit)));
            Assert.That(Resolve(suit with { State = "folded-equipped-INNERCLOTHING" }, pack)?.Coverage,
                Is.EqualTo(BodyFitCoverage.Open));
            Assert.That(Resolve(panel, pack)?.Coverage, Is.EqualTo(BodyFitCoverage.Partial));
            Assert.That(Resolve(suit, harness, pack), Is.EqualTo(
                new BodyFitResult(7, BodyFitCoverage.Full, "HumanSalvageWebbing")));
            Assert.That(Resolve(suit, panel, pack)?.Size, Is.EqualTo(5));
            Assert.That(Resolve(suit, rigid, pack), Is.EqualTo(
                new BodyFitResult(0, BodyFitCoverage.Full, "HumanEngineeringHardsuit")));

            Assert.That(Resolve(suit, rigid, panel, pack), Is.EqualTo(Resolve(suit, rigid, pack)));
            Assert.That(Resolve(pack, harness, rigid, suit), Is.EqualTo(Resolve(suit, rigid, pack)));
            var chameleon = pack with { Item = "ClothingBackpackChameleon" };
            Assert.That(Resolve(chameleon), Is.Not.Null);
            Assert.That(Resolve(chameleon with
            {
                Sprite = new ResPath("/Textures/_Erida/Clothing/Back/Satchels/satchel.rsi"),
            }), Is.Null);

            BodyFitLayer[] outfit = [suit, panel, armor, pack];
            var expected = new BodyFitResult(3, BodyFitCoverage.Full, "HumanSecurityWebbing");
            Assert.That(Resolve(outfit), Is.EqualTo(expected));
            Assert.That(fit.Resolve("Human", body, outfit.Reverse()), Is.EqualTo(expected));
            Assert.That(Resolve(suit, pack, armor with { Visible = false }), Is.EqualTo(
                new BodyFitResult(7, BodyFitCoverage.Full, "HumanGreyJumpsuit")));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DummyStatesStainsColorProfileAndCensorship()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var em = client.EntMan;
            var controller = client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();
            var appearance = em.System<HumanoidAppearanceSystem>();
            var inventory = em.System<ClientInventorySystem>();
            var foldable = em.System<FoldableSystem>();
            var items = em.System<ItemSystem>();
            var sprites = em.System<SpriteSystem>();

            HumanoidCharacterProfile Profile(int? size, Sex sex = Sex.Female, string species = "Human") =>
                HumanoidCharacterProfile.DefaultWithSpecies(species)
                    .WithSex(sex)
                    .WithBodyCustomization(new BodyCustomization
                    {
                        Breasts = size is { } value ? new OrganChoice("BreastsPair", value) : null,
                    });

            SpriteComponent.Layer? Layer(EntityUid uid, string key)
            {
                var sprite = em.GetComponent<SpriteComponent>(uid);
                return sprites.LayerMapTryGet((uid, sprite), key, out var index, false)
                    ? sprite.LayerData[index]
                    : null;
            }

            EntityUid Equip(EntityUid uid, string proto, string slot)
            {
                var item = em.Spawn(proto, MapCoordinates.Nullspace);
                Assert.That(inventory.TryEquip(uid, item, slot, silent: true, force: true), Is.True);
                return item;
            }

            var dummy = controller.LoadProfileEntity(Profile(7), null, false);
            foreach (var (proto, count) in new[]
            {
                ("ClothingUniformJumpsuitPyjamaSyndicateBlack", 1),
                ("ClothingUniformJumpsuitCasualBlue", 2),
            })
            {
                var uniform = Equip(dummy, proto, "jumpsuit");
                for (var i = 0; i < count; i++)
                    Assert.That(Layer(dummy, $"jumpsuit-{i}-displacement")?.State.Name, Is.EqualTo("female-7"), proto);

                Assert.That(inventory.TryUnequip(dummy, "jumpsuit", silent: true, force: true, reparent: false), Is.True);
                em.DeleteEntity(uniform);
            }

            var suit = Equip(dummy, "ClothingUniformJumpsuitColorGrey", "jumpsuit");
            var pack = Equip(dummy, "ClothingBackpack", "back");

            Assert.That(Layer(dummy, "jumpsuit-0-displacement")?.State.Name, Is.EqualTo("female-7"));
            Assert.That(Layer(dummy, "back-0-displacement")?.State.Name, Is.EqualTo("straps-7"));
            Assert.That(Layer(dummy, BodyVisualSystem.BreastsLayer), Is.Null);

            // Idle profile reload and equipping a non-compressing backpack do not redraw the jumpsuit layer.
            var suitLayerBefore = Layer(dummy, "jumpsuit-0");
            appearance.LoadProfile(dummy, Profile(7));
            Assert.That(ReferenceEquals(suitLayerBefore, Layer(dummy, "jumpsuit-0")), Is.True);
            Assert.That(inventory.TryUnequip(dummy, "back", silent: true, force: true, reparent: false), Is.True);
            Assert.That(ReferenceEquals(suitLayerBefore, Layer(dummy, "jumpsuit-0")), Is.True);
            Assert.That(inventory.TryEquip(dummy, pack, "back", silent: true, force: true), Is.True);
            Assert.That(ReferenceEquals(suitLayerBefore, Layer(dummy, "jumpsuit-0")), Is.True);

            // Folding the jumpsuit opens chest coverage immediately and drops back straps.
            var suitFold = em.GetComponent<FoldableComponent>(suit);
            foldable.SetFolded(suit, suitFold, true);
            Assert.That(Layer(dummy, "jumpsuit-0")?.State.Name, Is.EqualTo("folded-equipped-INNERCLOTHING"));
            Assert.That(Layer(dummy, "jumpsuit-0-displacement")?.State.Name, Is.EqualTo("jumpsuit-female"));
            Assert.That(Layer(dummy, "back-0-displacement"), Is.Null);
            Assert.That(Layer(dummy, BodyVisualSystem.BreastsLayer)?.Visible, Is.True);

            // Underwear still covers the chest under a folded jumpsuit.
            string[] braProtos = ["ClothingUndershirtBra", "ClothingUnderbra_alt", "ClothingUnderbra", "ClothingUndersports_bra", "ClothingUnderbra_strapless"];
            foreach (var proto in braProtos)
            {
                var bra = Equip(dummy, proto, "underweart");
                Assert.That(Layer(dummy, "underweart-0-displacement")?.State.Name, Is.EqualTo("bra-7"), proto);
                Assert.That(Layer(dummy, BodyVisualSystem.BreastsLayer), Is.Null);
                Assert.That(inventory.TryUnequip(dummy, "underweart", silent: true, force: true, reparent: false), Is.True);
                Assert.That(Layer(dummy, "underweart-0-displacement"), Is.Null);
                Assert.That(Layer(dummy, BodyVisualSystem.BreastsLayer)?.Visible, Is.True);
                em.DeleteEntity(bra);
            }

            var sprite = em.GetComponent<SpriteComponent>(dummy);
            var gloves = Equip(dummy, "ClothingHandsGlovesColorYellow", "gloves");
            foreach (var proto in new[] { "ClothingUndershirtBraKinky", "ClothingUndershirtFishnetBodyAlt" })
            {
                var sheer = Equip(dummy, proto, "underweart");
                Assert.That(Layer(dummy, "underweart-0-displacement"), Is.Not.Null, proto);
                Assert.That(Layer(dummy, BodyVisualSystem.BreastsLayer)?.Visible, Is.True, proto);
                var skin = sprites.LayerMapGet((dummy, sprite), BodyVisualSystem.BreastsLayer);
                Assert.That(skin, Is.GreaterThan(sprites.LayerMapGet((dummy, sprite), "gloves-0")), proto);
                Assert.That(skin, Is.LessThan(sprites.LayerMapGet((dummy, sprite), "underweart-0-displacement")), proto);
                Assert.That(inventory.TryUnequip(dummy, "underweart", silent: true, force: true, reparent: false), Is.True);
                em.DeleteEntity(sheer);
            }

            Assert.That(inventory.TryUnequip(dummy, "gloves", silent: true, force: true, reparent: false), Is.True);
            em.DeleteEntity(gloves);

            // Hidden chest layers also suppress breast overlays even when the jumpsuit is folded.
            var humanoid = em.GetComponent<HumanoidAppearanceComponent>(dummy);
            humanoid.HiddenLayers[HumanoidVisualLayers.Chest] = SlotFlags.OUTERCLOTHING;
            appearance.UpdateSprite((dummy, humanoid, sprite));
            Assert.That(Layer(dummy, BodyVisualSystem.BreastsLayer), Is.Null);
            humanoid.HiddenLayers.Remove(HumanoidVisualLayers.Chest);
            appearance.UpdateSprite((dummy, humanoid, sprite));
            Assert.That(Layer(dummy, BodyVisualSystem.BreastsLayer)?.Visible, Is.True);

            var preview = em.GetComponent<BodyVisualComponent>(dummy);
            var foldedCount = sprite.LayerData.Count;
            for (var i = 0; i < 2; i++)
            {
                preview.ProsthesesOnly = true;
                appearance.UpdateSprite((dummy, humanoid, sprite));
                preview.ProsthesesOnly = false;
                appearance.UpdateSprite((dummy, humanoid, sprite));
                Assert.That(Layer(dummy, BodyVisualSystem.BreastsLayer)?.Visible, Is.True);
                Assert.That(sprite.LayerData.Count, Is.EqualTo(foldedCount));
            }

            // Unfolding restores fitted clothing and immediately hides the body layer.
            foldable.SetFolded(suit, suitFold, false);
            Assert.That(Layer(dummy, "jumpsuit-0-displacement")?.State.Name, Is.EqualTo("female-7"));
            Assert.That(Layer(dummy, "back-0-displacement")?.State.Name, Is.EqualTo("straps-7"));
            Assert.That(Layer(dummy, BodyVisualSystem.BreastsLayer), Is.Null);

            // Closed unknown labcoat falls back; unzipping it keeps body fit on layers underneath.
            var coat = Equip(dummy, "ClothingOuterCoatLab", "outerClothing");
            var coatFold = em.GetComponent<FoldableComponent>(coat);
            Assert.That(Layer(dummy, "jumpsuit-0-displacement")?.State.Name, Is.EqualTo("jumpsuit-female"));
            Assert.That(Layer(dummy, "back-0-displacement"), Is.Null);
            foldable.SetFolded(coat, coatFold, true);
            Assert.That(Layer(dummy, "outerClothing-0")?.State.Name, Is.EqualTo("open-equipped-OUTERCLOTHING"));
            Assert.That(Layer(dummy, "jumpsuit-0-displacement")?.State.Name, Is.EqualTo("female-7"));
            Assert.That(Layer(dummy, "back-0-displacement")?.State.Name, Is.EqualTo("straps-7"));

            // With only an open coat and no jumpsuit or underwear, breasts are visible; zipping hides them.
            Assert.That(inventory.TryUnequip(dummy, "jumpsuit", silent: true, force: true, reparent: false), Is.True);
            Assert.That(Layer(dummy, BodyVisualSystem.BreastsLayer)?.Visible, Is.True);
            foldable.SetFolded(coat, coatFold, false);
            Assert.That(Layer(dummy, BodyVisualSystem.BreastsLayer), Is.Null);
            Assert.That(inventory.TryUnequip(dummy, "outerClothing", silent: true, force: true, reparent: false), Is.True);
            Assert.That(inventory.TryEquip(dummy, suit, "jumpsuit", silent: true, force: true), Is.True);

            // Stains receive the same body-fit displacement map through outfit recompute.
            void ApplyStain(EntityUid item)
            {
                var stain = em.EnsureComponent<StainableComponent>(item);
                stain.Color = Color.Red;
                stain.Intensity = 0.5f;
                items.VisualsChanged(item);
            }

            const string suitStainKey = "jumpsuit-0-stain";
            const string armorStainKey = "outerClothing-0-stain";

            ApplyStain(suit);
            Assert.That(Layer(dummy, "jumpsuit-0")?.ShaderPrototype, Is.EqualTo("BodyFitDisplacedDraw"));
            Assert.That(Layer(dummy, suitStainKey)?.ShaderPrototype, Is.EqualTo("Stain"));
            Assert.That(Layer(dummy, $"{suitStainKey}-displacement")?.State.Name, Is.EqualTo("female-7"));

            var armor = Equip(dummy, "ClothingOuterArmorBasic", "outerClothing");
            ApplyStain(armor);
            Assert.That(Layer(dummy, "jumpsuit-0")?.ShaderPrototype, Is.EqualTo("BodyFitDisplacedDraw"));
            Assert.That(Layer(dummy, suitStainKey)?.ShaderPrototype, Is.EqualTo("Stain"));
            Assert.That(Layer(dummy, $"{suitStainKey}-displacement")?.State.Name, Is.EqualTo("female-3"));
            Assert.That(Layer(dummy, "outerClothing-0")?.ShaderPrototype, Is.EqualTo("DisplacedDraw"));
            Assert.That(Layer(dummy, armorStainKey)?.ShaderPrototype, Is.EqualTo("Stain"));
            Assert.That(Layer(dummy, $"{armorStainKey}-displacement")?.State.Name, Is.EqualTo("armor-3"));

            Assert.That(inventory.TryUnequip(dummy, "outerClothing", silent: true, force: true, reparent: false), Is.True);
            Assert.That(Layer(dummy, armorStainKey), Is.Null);
            Assert.That(Layer(dummy, $"{armorStainKey}-displacement"), Is.Null);
            Assert.That(Layer(dummy, suitStainKey)?.ShaderPrototype, Is.EqualTo("Stain"));
            Assert.That(Layer(dummy, $"{suitStainKey}-displacement")?.State.Name, Is.EqualTo("female-7"));

            // Layer colors on clothing visuals survive body-fit displacement selection.
            var suitClothing = em.GetComponent<ClothingComponent>(suit);
            suitClothing.ClothingVisuals["jumpsuit"] = new()
            {
                new PrototypeLayerData
                {
                    RsiPath = "_Goobstation/Clothing/Uniforms/Jumpsuit/color/grey.rsi",
                    State = "equipped-INNERCLOTHING",
                    Color = Color.CornflowerBlue,
                },
            };
            items.VisualsChanged(suit);
            Assert.That(Layer(dummy, "jumpsuit-0")?.Color, Is.EqualTo(Color.CornflowerBlue));
            Assert.That(Layer(dummy, "jumpsuit-0-displacement")?.State.Name, Is.EqualTo("female-7"));

            // Sex and species changes recompute fit maps even when OrganChoice is unchanged.
            appearance.LoadProfile(dummy, Profile(7, Sex.Male));
            Assert.That(Layer(dummy, "jumpsuit-0-displacement")?.State.Name, Is.EqualTo("plain-7"));
            Assert.That(Layer(dummy, "back-0-displacement")?.State.Name, Is.EqualTo("straps-7"));
            appearance.LoadProfile(dummy, Profile(7, Sex.Female));
            Assert.That(Layer(dummy, "jumpsuit-0-displacement")?.State.Name, Is.EqualTo("female-7"));

            appearance.LoadProfile(dummy, Profile(7, Sex.Female, "Vox"));
            Assert.That(Layer(dummy, "jumpsuit-0-displacement")?.State.Name, Is.EqualTo("jumpsuit-female"));
            Assert.That(Layer(dummy, "back-0-displacement"), Is.Null);
            appearance.LoadProfile(dummy, Profile(7, Sex.Female, "Human"));
            Assert.That(Layer(dummy, "jumpsuit-0-displacement")?.State.Name, Is.EqualTo("female-7"));
            Assert.That(Layer(dummy, "back-0-displacement")?.State.Name, Is.EqualTo("straps-7"));

            // Client censorship and ProsthesesOnly fall back to native maps and restore when cleared.
            client.CfgMan.SetCVar(CCVars.AccessibilityClientCensorNudity, true);
            Assert.That(Layer(dummy, "jumpsuit-0-displacement")?.State.Name, Is.EqualTo("jumpsuit-female"));
            Assert.That(Layer(dummy, "back-0-displacement"), Is.Null);
            client.CfgMan.SetCVar(CCVars.AccessibilityClientCensorNudity, false);
            Assert.That(Layer(dummy, "jumpsuit-0-displacement")?.State.Name, Is.EqualTo("female-7"));
            Assert.That(Layer(dummy, "back-0-displacement")?.State.Name, Is.EqualTo("straps-7"));

            var visual = em.GetComponent<BodyVisualComponent>(dummy);
            visual.ProsthesesOnly = true;
            appearance.UpdateSprite((dummy, humanoid, sprite));
            Assert.That(Layer(dummy, "jumpsuit-0-displacement")?.State.Name, Is.EqualTo("jumpsuit-female"));
            Assert.That(Layer(dummy, "back-0-displacement"), Is.Null);
            visual.ProsthesesOnly = false;
            appearance.UpdateSprite((dummy, humanoid, sprite));
            Assert.That(Layer(dummy, "jumpsuit-0-displacement")?.State.Name, Is.EqualTo("female-7"));
            Assert.That(Layer(dummy, "back-0-displacement")?.State.Name, Is.EqualTo("straps-7"));

            // Removing HumanoidAppearanceComponent cleans up body visuals and reverts fit maps.
            em.RemoveComponent<HumanoidAppearanceComponent>(dummy);
            Assert.That(Layer(dummy, "back-0-displacement"), Is.Null);
            Assert.That(Layer(dummy, BodyVisualSystem.BreastsLayer), Is.Null);

            EntityUid[] toDelete = [armor, coat, suit, pack, dummy];
            foreach (var uid in toDelete)
                em.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LiveMobParityLateObserverAndFold()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = false });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();

        EntityUid mob = default, suit = default, pack = default, armor = default, bra = default;
        NetEntity mobNet = default;
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithSex(Sex.Female)
                .WithBodyCustomization(new BodyCustomization
                {
                    Breasts = new OrganChoice("BreastsPair", 7),
                });
            mob = em.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, null, profile, null);
            var inv = em.System<InventorySystem>();
            suit = em.Spawn("ClothingUniformJumpsuitColorGrey", map.MapCoords);
            pack = em.Spawn("ClothingBackpack", map.MapCoords);
            armor = em.Spawn("ClothingOuterArmorBasic", map.MapCoords);
            Assert.That(inv.TryEquip(mob, suit, "jumpsuit", silent: true, force: true), Is.True);
            Assert.That(inv.TryEquip(mob, pack, "back", silent: true, force: true), Is.True);
            Assert.That(inv.TryEquip(mob, armor, "outerClothing", silent: true, force: true), Is.True);
            mobNet = em.GetNetEntity(mob);
        });

        await pair.Connect();
        await pair.RunTicksSync(10);

        string? ClientLayerState(string key)
        {
            var em = client.EntMan;
            var uid = em.GetEntity(mobNet);
            var sprite = em.GetComponent<SpriteComponent>(uid);
            return em.System<SpriteSystem>().LayerMapTryGet((uid, sprite), key, out var index, false)
                ? sprite.LayerData[index].State.Name
                : null;
        }

        await client.WaitAssertion(() =>
        {
            Assert.That(ClientLayerState("jumpsuit-0-displacement"), Is.EqualTo("female-3"));
            Assert.That(ClientLayerState("outerClothing-0-displacement"), Is.EqualTo("armor-3"));
            Assert.That(ClientLayerState("back-0-displacement"), Is.EqualTo("straps-3"));
            Assert.That(ClientLayerState(BodyVisualSystem.BreastsLayer), Is.Null);
        });

        // Unequip armor and fold jumpsuit on server: client reveals breasts and drops back straps.
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            Assert.That(em.System<InventorySystem>().TryUnequip(mob, "outerClothing", silent: true, force: true), Is.True);
            Assert.That(em.System<FoldableSystem>().TrySetFolded(suit, em.GetComponent<FoldableComponent>(suit), true), Is.True);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(ClientLayerState("jumpsuit-0-displacement"), Is.EqualTo("jumpsuit-female"));
            Assert.That(ClientLayerState("back-0-displacement"), Is.Null);
            Assert.That(ClientLayerState(BodyVisualSystem.BreastsLayer), Is.Not.Null);
        });

        // Equipping underwear hides breasts even while jumpsuit stays folded.
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            bra = em.Spawn("ClothingUndershirtBra", map.MapCoords);
            Assert.That(em.System<InventorySystem>().TryEquip(mob, bra, "underweart", silent: true, force: true), Is.True);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(ClientLayerState(BodyVisualSystem.BreastsLayer), Is.Null);
            Assert.That(ClientLayerState("underweart-0-displacement"), Is.EqualTo("bra-7"));
        });

        // Removing underwear and unfolding restores full fit; removing BreastAppearanceComponent reverts to native.
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            Assert.That(em.System<InventorySystem>().TryUnequip(mob, "underweart", silent: true, force: true), Is.True);
            Assert.That(em.System<FoldableSystem>().TrySetFolded(suit, em.GetComponent<FoldableComponent>(suit), false), Is.True);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(ClientLayerState("jumpsuit-0-displacement"), Is.EqualTo("female-7"));
            Assert.That(ClientLayerState("back-0-displacement"), Is.EqualTo("straps-7"));
            Assert.That(ClientLayerState(BodyVisualSystem.BreastsLayer), Is.Null);
        });

        await server.WaitAssertion(() => server.EntMan.RemoveComponent<BreastAppearanceComponent>(mob));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(ClientLayerState("jumpsuit-0-displacement"), Is.EqualTo("jumpsuit-female"));
            Assert.That(ClientLayerState("back-0-displacement"), Is.Null);
            Assert.That(ClientLayerState(BodyVisualSystem.BreastsLayer), Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AllSizesShapesSpeciesAndFamilies()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var em = client.EntMan;
            var controller = client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();
            var appearance = em.System<HumanoidAppearanceSystem>();
            var inventory = em.System<ClientInventorySystem>();
            var sprites = em.System<SpriteSystem>();

            HumanoidCharacterProfile Profile(string species, Sex sex, string shape, int size) =>
                HumanoidCharacterProfile.DefaultWithSpecies(species)
                    .WithSex(sex)
                    .WithBodyCustomization(new BodyCustomization
                    {
                        Breasts = new OrganChoice(shape, size),
                    });

            string? LayerState(EntityUid uid, string key)
            {
                var sprite = em.GetComponent<SpriteComponent>(uid);
                return sprites.LayerMapTryGet((uid, sprite), key, out var index, false)
                    ? sprite.LayerData[index].State.Name
                    : null;
            }

            EntityUid Equip(EntityUid uid, string proto, string slot)
            {
                var item = em.Spawn(proto, MapCoordinates.Nullspace);
                Assert.That(inventory.TryEquip(uid, item, slot, silent: true, force: true), Is.True);
                return item;
            }

            // All sizes across all four breast shapes on Human.
            var human = controller.LoadProfileEntity(Profile("Human", Sex.Female, "BreastsPair", 1), null, false);
            var bra = Equip(human, "ClothingUndershirtBraSport", "underweart");
            var gloves = Equip(human, "ClothingHandsGlovesColorYellow", "gloves");
            var sprite = em.GetComponent<SpriteComponent>(human);
            Assert.That(sprites.LayerMapGet((human, sprite), "underweart-0"),
                Is.GreaterThan(sprites.LayerMapGet((human, sprite), "gloves-0")));
            appearance.LoadProfile(human, Profile("Human", Sex.Female, "BreastsPair", 9));
            var braIndex = sprites.LayerMapGet((human, sprite), "underweart-0");
            Assert.That(braIndex, Is.GreaterThan(sprites.LayerMapGet((human, sprite), HumanoidVisualLayers.RHand)));
            Assert.That(braIndex, Is.GreaterThan(sprites.LayerMapGet((human, sprite), HumanoidVisualLayers.LHand)));
            Assert.That(braIndex, Is.GreaterThan(sprites.LayerMapGet((human, sprite), "gloves-0")));
            var blueSuit = Equip(human, "ClothingUniformJumpsuitColorBlue", "jumpsuit");
            Assert.That(sprites.LayerMapGet((human, sprite), "underweart-0"),
                Is.LessThan(sprites.LayerMapGet((human, sprite), "jumpsuit-0")));
            Assert.That(sprites.LayerMapGet((human, sprite), "jumpsuit-0"),
                Is.GreaterThan(sprites.LayerMapGet((human, sprite), "gloves-0")));
            var engPack = Equip(human, "ClothingBackpackEngineering", "back");

            foreach (var (shape, prefix, maxSize) in new[]
            {
                ("BreastsPair", "", 9),
                ("BreastsPairRound", "round-", 9),
            })
            {
                for (var size = 1; size <= maxSize; size++)
                {
                    appearance.LoadProfile(human, Profile("Human", Sex.Female, shape, size));
                    Assert.That(LayerState(human, "underweart-0-displacement"), Is.EqualTo($"{prefix}bra-{size}"));
                    Assert.That(LayerState(human, "jumpsuit-0-displacement"), Is.EqualTo($"{prefix}female-{size}"));
                    Assert.That(LayerState(human, "back-0-displacement"), Is.EqualTo($"straps-{size}"));
                }
            }

            appearance.LoadProfile(human, Profile("Human", Sex.Female, "BreastsPair", 5));
            Assert.That(sprites.LayerMapTryGet((human, sprite), "back-0", out var backIndex, false), Is.True);
            var originalBack = sprite.LayerData[backIndex];
            appearance.LoadProfile(human, Profile("Human", Sex.Female, "BreastsPairRound", 5));
            Assert.That(LayerState(human, "jumpsuit-0-displacement"), Is.EqualTo("round-female-5"));
            Assert.That(sprites.LayerMapTryGet((human, sprite), "back-0", out backIndex, false), Is.True);
            Assert.That(sprite.LayerData[backIndex], Is.SameAs(originalBack));

            // Family hardsuit locks the outer geometry; excluded satchel and duffel keep native rendering.
            var secHardsuit = Equip(human, "ClothingOuterHardsuitSecurity", "outerClothing");
            Assert.That(LayerState(human, "jumpsuit-0-displacement"), Is.EqualTo("jumpsuit-female"));
            Assert.That(LayerState(human, "back-0-displacement"), Is.EqualTo("straps-rigid"));
            Assert.That(LayerState(human, "underweart-0-displacement"), Is.Null);
            var webbing = Equip(human, "ClothingBeltSecurityWebbing", "belt");
            Assert.That(LayerState(human, "back-0-displacement"), Is.EqualTo("straps-rigid"));
            Assert.That(inventory.TryUnequip(human, "belt", silent: true, force: true, reparent: false), Is.True);
            Assert.That(inventory.TryUnequip(human, "outerClothing", silent: true, force: true, reparent: false), Is.True);
            Assert.That(inventory.TryUnequip(human, "back", silent: true, force: true, reparent: false), Is.True);

            appearance.LoadProfile(human, Profile("Human", Sex.Female, "BreastsPair", 9));
            var ian = Equip(human, "ClothingBackpackIan", "back");
            Assert.That(LayerState(human, "back-0-displacement"), Is.Null);
            Assert.That(inventory.TryUnequip(human, "back", silent: true, force: true, reparent: false), Is.True);

            var satchel = Equip(human, "ClothingBackpackSatchel", "back");
            Assert.That(LayerState(human, "back-0-displacement"), Is.Null);
            Assert.That(inventory.TryUnequip(human, "back", silent: true, force: true, reparent: false), Is.True);

            var duffel = Equip(human, "ClothingBackpackDuffel", "back");
            Assert.That(LayerState(human, "back-0-displacement"), Is.Null);
            Assert.That(inventory.TryUnequip(human, "back", silent: true, force: true, reparent: false), Is.True);

            // Digitigrade species (Reptilian and Vulpkanin) compose over their native displacement maps.
            var reptilian = controller.LoadProfileEntity(Profile("Reptilian", Sex.Female, "BreastsPair", 6), null, false);
            var repSuit = Equip(reptilian, "ClothingUniformJumpsuitColorBlue", "jumpsuit");
            var repPack = Equip(reptilian, "ClothingBackpack", "back");
            Assert.That(LayerState(reptilian, "jumpsuit-0-displacement"), Is.EqualTo("digi-female-6"));
            Assert.That(LayerState(reptilian, "back-0-displacement"), Is.EqualTo("straps-6"));
            appearance.LoadProfile(reptilian, Profile("Reptilian", Sex.Male, "BreastsPairRound", 4));
            Assert.That(LayerState(reptilian, "jumpsuit-0-displacement"), Is.EqualTo("round-digi-plain-4"));
            Assert.That(LayerState(reptilian, "back-0-displacement"), Is.EqualTo("straps-4"));

            var vulp = controller.LoadProfileEntity(Profile("Vulpkanin", Sex.Female, "BreastsPair", 8), null, false);
            var vulpSuit = Equip(vulp, "ClothingUniformJumpsuitColorGrey", "jumpsuit");
            var vulpArmor = Equip(vulp, "ClothingOuterArmorBasic", "outerClothing");
            Assert.That(LayerState(vulp, "jumpsuit-0-displacement"), Is.EqualTo("female-3"));
            Assert.That(LayerState(vulp, "outerClothing-0-displacement"), Is.EqualTo("armor-3"));
            appearance.LoadProfile(vulp, Profile("Vulpkanin", Sex.Male, "BreastsPair", 8));
            Assert.That(LayerState(vulp, "jumpsuit-0-displacement"), Is.EqualTo("digi-plain-3"));
            Assert.That(LayerState(vulp, "outerClothing-0-displacement"), Is.EqualTo("digi-armor-3"));

            // Unsupported species (Vox) preserve their native displacement maps untouched.
            var vox = controller.LoadProfileEntity(Profile("Vox", Sex.Female, "BreastsPair", 7), null, false);
            var voxSuit = Equip(vox, "ClothingUniformJumpsuitColorGrey", "jumpsuit");
            var voxPack = Equip(vox, "ClothingBackpack", "back");
            Assert.That(LayerState(vox, "jumpsuit-0-displacement"), Is.EqualTo("jumpsuit"));
            Assert.That(LayerState(vox, "back-0-displacement"), Is.EqualTo("back"));

            foreach (var uid in new[]
            {
                secHardsuit, webbing, ian, satchel, duffel, bra, gloves, blueSuit, engPack, human,
                repSuit, repPack, reptilian,
                vulpSuit, vulpArmor, vulp,
                voxSuit, voxPack, vox,
            })
                em.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }
}
