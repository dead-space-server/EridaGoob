// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._Erida.Body;
using Content.Client.Humanoid;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Players.PlayTimeTracking;
using Content.Server.Station.Systems;
using Content.Shared._Erida.Body;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.CCVar;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Prototypes;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Erida.Body;

[TestFixture]
[TestOf(typeof(BodyEditorState))]
[TestOf(typeof(BodyVisualSystem))]
public sealed class EridaBodyEditorClientTest
{
    private static HumanoidCharacterProfile Example => HumanoidCharacterProfile.DefaultWithSpecies("Human")
        .WithBodyCustomization(new BodyCustomization
        {
            RightArm = LimbChoice.Missing,
            RightHand = LimbChoice.Missing,
            LeftHand = LimbChoice.Prosthetic("Bishop", new(31, 82, 91)),
            Mode = OrganMode.Custom,
            Penis = new OrganChoice("PenisKnotted", 3),
            Vulva = new OrganChoice("VulvaOpen", 1),
        });

    [Test]
    public async Task ChangesAreAtomicAndUndoable()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var state = new BodyEditorState(client.ResolveDependency<IPrototypeManager>(), client.ResolveDependency<IComponentFactory>());
            state.Open(HumanoidCharacterProfile.DefaultWithSpecies("Human"));
            state.Mirror = true;
            Assert.That(state.SetKind(LimbKind.Missing), Is.False);
            Assert.That(state.Error, Is.Not.Null);
            Assert.That(state.Value, Is.EqualTo(default(BodyCustomization)));
            Assert.That(state.CanUndo, Is.False);
            Assert.That(state.SetKind(LimbKind.Prosthetic), Is.True);
            Assert.That(state.Value.LeftArm, Is.EqualTo(state.Value.RightHand));
            Assert.That(state.Undo(), Is.True);
            state.Mirror = false;
            Assert.That(state.SetKind(LimbKind.Prosthetic), Is.True);
            state.Select(BodyLimbSlot.LeftHand);
            var custom = new ProsthesisColor(60, 58, 88);
            Assert.That(state.SetColor(custom), Is.True);
            state.Select(BodyLimbSlot.LeftArm);
            state.Saved();
            var before = state.Value;
            Assert.That(state.SetModel("Xion"), Is.False);
            Assert.That(state.Value, Is.EqualTo(before));
            Assert.That(state.CanUndo, Is.False);
            state.BeginDrag();
            Assert.That(state.SetColor(custom), Is.True);
            Assert.That(state.SetColor(custom with { Hue = 30 }), Is.True);
            state.EndDrag();
            Assert.That(state.Value.LeftHand, Is.EqualTo(before.LeftHand));
            Assert.That(state.Undo(), Is.True);
            Assert.That(state.Value, Is.EqualTo(before));
            Assert.That(state.CanUndo, Is.False);
            Assert.That(state.SetModel("Bishop"), Is.True);
            Assert.That(state.Value.LeftHand, Is.EqualTo(state.Value.LeftArm));
            Assert.That(state.SetColor(custom), Is.True);
            var original = state.Value;
            state.Mirror = true;
            Assert.That(state.SetKind(LimbKind.Prosthetic), Is.True);
            Assert.That(state.Value.LeftArm, Is.EqualTo(original.LeftArm));
            Assert.That(state.Value.RightArm, Is.EqualTo(original.LeftArm));
            Assert.That(state.Undo(), Is.True);
            Assert.That(state.Value, Is.EqualTo(original));
            state.Mirror = false;
            Assert.That(state.SetKind(LimbKind.Missing), Is.True);
            state.Select(BodyLimbSlot.LeftHand);
            Assert.That(state.Blocked, Is.True);
            Assert.That(state.SetKind(LimbKind.Prosthetic), Is.False);
            Assert.That(state.Restore(BodyLimbSlot.LeftHand), Is.True);
            Assert.That(state.Value, Is.EqualTo(default(BodyCustomization)));
            state.Mirror = true;
            state.Select(BodyLimbSlot.RightFoot);
            Assert.That(state.SetKind(LimbKind.Missing), Is.False);
            Assert.That(state.Value, Is.EqualTo(default(BodyCustomization)));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ProfileAndSpeciesChangesClosePrivateOptions()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var state = new BodyEditorState(client.ResolveDependency<IPrototypeManager>(), client.ResolveDependency<IComponentFactory>());
            state.Open(Example);
            state.ShowPrivate(true, BodyEditorSection.Breasts);
            Assert.That(state.Section, Is.EqualTo(BodyEditorSection.Breasts));
            Assert.That(state.SetOrgan(BodyOrganKind.Breasts, OrganChoice.DefaultBreasts), Is.True);
            Assert.That(state.Value, Is.EqualTo(Example.BodyCustomization with { Breasts = OrganChoice.DefaultBreasts }));
            Assert.That(state.SetOrgan(BodyOrganKind.Breasts, new OrganChoice("BreastsPair", 10)), Is.False);
            Assert.That(state.SetOrgan(BodyOrganKind.Breasts, null), Is.True);
            Assert.That(state.Undo(), Is.True);
            state.ShowPrivate(true);
            Assert.That(state.Private, Is.True);
            Assert.That(state.SetOrgan(BodyOrganKind.Vulva, null), Is.True);
            Assert.That(state.Value.Penis, Is.EqualTo(Example.BodyCustomization.Penis));
            var edited = Example.WithBodyCustomization(state.Value);
            state.Saved();
            Assert.That(state.Private || state.CanUndo, Is.False);
            Assert.That(state.Reset(), Is.True);
            Assert.That(state.Undo(), Is.True);
            Assert.That(state.Value, Is.EqualTo(edited.BodyCustomization));
            state.Open(edited.WithSex(Sex.Female));
            Assert.That(state.Value, Is.EqualTo(edited.BodyCustomization));
            state.ShowPrivate(false);
            Assert.That(state.Private, Is.False);
            state.Open(edited.WithSpecies("IPC"));
            state.ShowPrivate(true);
            Assert.That(state.Private || state.CanUndo, Is.False);
            Assert.That(state.Value.Penis, Is.Null);
            Assert.That(state.Value.Breasts, Is.Null);
            Assert.That(state.Value.LeftHand, Is.EqualTo(edited.BodyCustomization.LeftHand));
            state.Open(Example);
            Assert.That(state.Value, Is.EqualTo(Example.BodyCustomization));
            Assert.That(state.SetMode(OrganMode.None), Is.True);
            Assert.That(state.Value.Penis, Is.Null);
            Assert.That(state.Value.Vulva, Is.Null);
            Assert.That(state.SetOrgan(BodyOrganKind.Breasts, OrganChoice.DefaultBreasts), Is.True);
            Assert.That(state.Value.Mode, Is.EqualTo(OrganMode.None));
            Assert.That(state.SetMode(OrganMode.Default), Is.True);
            Assert.That(state.Value.Breasts, Is.EqualTo(OrganChoice.DefaultBreasts));
        });
        await pair.CleanReturnAsync();
    }

    private static SpriteComponent.Layer? Layer(IEntityManager em, EntityUid uid, object key)
    {
        var sprite = em.GetComponent<SpriteComponent>(uid);
        var sprites = em.System<SpriteSystem>();
        var found = key is string name
            ? sprites.LayerMapTryGet((uid, sprite), name, out var index, false)
            : sprites.LayerMapTryGet((uid, sprite), (Enum)key, out index, false);
        return found ? sprite.LayerData[index] : null;
    }

    private static string HandLayer => BodyVisualSystem.LayerKey(BodyLimbSlot.LeftHand, 0);

    [Test]
    public async Task EditorUsesProfileCopyAndRevertsToSavedBody()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var preferences = client.ResolveDependency<IClientPreferencesManager>();
            var editor = new HumanoidProfileEditor(
                preferences,
                client.CfgMan,
                client.EntMan,
                client.ResolveDependency<IFileDialogManager>(),
                client.ResolveDependency<ILogManager>(),
                client.ResolveDependency<IPlayerManager>(),
                client.ResolveDependency<IPrototypeManager>(),
                client.ResolveDependency<IResourceCache>(),
                client.ResolveDependency<JobRequirementsManager>(),
                client.ResolveDependency<MarkingManager>());
            var tabs = editor.FindControl<TabContainer>("TabContainer");
            var tab = (BodyEditorTab)tabs.GetChild(1);
            var saved = Example;
            editor.SetProfile(saved, 0);
            tabs.CurrentTab = 1;
            var dummy = editor.PreviewDummy;
            tab.Pick(BodyLimbSlot.RightHand, true);
            Assert.That(editor.IsDirty, Is.True);
            Assert.That(saved.BodyCustomization.RightArm.Kind, Is.EqualTo(LimbKind.Missing));
            Assert.That(editor.Profile!.BodyCustomization.RightArm.Kind, Is.EqualTo(LimbKind.Native));
            Assert.That(editor.PreviewDummy, Is.EqualTo(dummy));
            tabs.CurrentTab = 0;
            tabs.CurrentTab = 1;
            Assert.That(tab.Value, Is.EqualTo(editor.Profile.BodyCustomization));
            editor.ResetToDefault();
            var current = (HumanoidCharacterProfile)preferences.Preferences!.SelectedCharacter;
            Assert.That(tab.Value, Is.EqualTo(current.BodyCustomization));
            Assert.That(editor.Profile!.BodyCustomization, Is.EqualTo(current.BodyCustomization));
            editor.SetProfile(saved, 0);
            editor.SetProfile(null, null);
            Assert.That(tab.Value, Is.EqualTo(default(BodyCustomization)));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DummyReloadAndPixelSelection()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var em = client.EntMan;
            var tab = new BodyEditorTab();
            tab.Open(Example);
            var controller = client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();
            var uid = controller.LoadProfileEntity(Example, null, false);
            var humanoid = em.GetComponent<HumanoidAppearanceComponent>(uid);
            tab.SetDummy(humanoid);
            Assert.That(Layer(em, uid, HandLayer)?.Visible, Is.True);
            Assert.That(Layer(em, uid, HumanoidVisualLayers.RArm)?.Visible, Is.False);
            var view = new SpriteView(uid, em) { Scale = new Vector2(6), Stretch = SpriteView.StretchMode.None };
            var picker = new BodyPicker(view, tab);
            Direction[] directions = [Direction.South, Direction.East, Direction.North, Direction.West];
            foreach (var direction in directions)
            {
                view.OverrideDirection = direction;
                HashSet<BodyLimbSlot> hits = [];
                for (var y = -16; y < 16; y++)
                for (var x = -16; x < 16; x++)
                {
                    var center = picker.Size / 2 + (new Vector2(x, y) + new Vector2(0.5f)) * view.Scale * view.Sprite!.Scale;
                    if (picker.HitTest(center) is { } slot)
                        hits.Add(slot);
                }
                Assert.That(hits, Does.Contain(BodyLimbSlot.LeftHand), direction.ToString());
                Assert.That(hits, Does.Not.Contain(BodyLimbSlot.RightArm));
            }

            var restored = Example;
            tab.Changed += value => restored = restored.WithBodyCustomization(value);
            tab.Pick(BodyLimbSlot.RightHand, true);
            tab.Pick(BodyLimbSlot.LeftHand, true);
            em.System<HumanoidAppearanceSystem>().LoadProfile(uid, restored);
            Assert.That(Layer(em, uid, HandLayer), Is.Null);
            Assert.That(Layer(em, uid, HumanoidVisualLayers.RArm)?.Visible, Is.True);
            Assert.That(Layer(em, uid, HumanoidVisualLayers.LHand)?.Visible, Is.True);
            tab.Open(Example);
            Assert.That(tab.Value, Is.EqualTo(Example.BodyCustomization));
            em.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("Human", "chest_f", "_s")]
    [TestCase("Demon", "torso_f", "")]
    public async Task BreastPreviewPreservesNativeChest(string species, string chest, string tone)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var em = client.EntMan;
            var controller = client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies(species).WithSex(Sex.Female);
            var uid = controller.LoadProfileEntity(profile, null, false);
            var appearance = em.System<HumanoidAppearanceSystem>();
            var humanoid = em.GetComponent<HumanoidAppearanceComponent>(uid);
            var sprite = em.GetComponent<SpriteComponent>(uid);
            void Show(OrganChoice? choice)
            {
                appearance.LoadProfile(uid, profile.WithBodyCustomization(new BodyCustomization { Breasts = choice }));
                Assert.That(Layer(em, uid, HumanoidVisualLayers.Chest)?.State.Name, Is.EqualTo(chest));
            }

            Assert.That(Layer(em, uid, HumanoidVisualLayers.Chest)?.State.Name, Is.EqualTo(chest));
            Show(OrganChoice.DefaultBreasts);
            Assert.That(Layer(em, uid, BodyVisualSystem.BreastsLayer)?.State.Name, Is.EqualTo($"breasts_pair_c{tone}_0_FRONT"));
            Assert.That(Layer(em, uid, BodyVisualSystem.BreastsBehindLayer), Is.Null);
            Show(new OrganChoice("BreastsPairRound", 5));
            Assert.That(Layer(em, uid, BodyVisualSystem.BreastsBehindLayer)?.State.Name, Is.EqualTo($"breasts_pairround_e{tone}_0_BEHIND"));
            Assert.That(Layer(em, uid, BodyVisualSystem.BreastsLayer)?.Color, Is.EqualTo(humanoid.SkinColor));
            var visual = em.GetComponent<BodyVisualComponent>(uid);
            visual.ProsthesesOnly = true;
            appearance.UpdateSprite((uid, humanoid, sprite));
            Assert.That(Layer(em, uid, BodyVisualSystem.BreastsLayer), Is.Null);
            Assert.That(Layer(em, uid, BodyVisualSystem.BreastsBehindLayer), Is.Null);
            visual.ProsthesesOnly = false;
            Show(new OrganChoice("BreastsPair", 2));
            Assert.That(Layer(em, uid, BodyVisualSystem.BreastsLayer)?.State.Name, Is.EqualTo($"breasts_pair_b{tone}_0_FRONT"));
            Assert.That(Layer(em, uid, BodyVisualSystem.BreastsBehindLayer), Is.Null);
            Show(null);
            Assert.That(Layer(em, uid, BodyVisualSystem.BreastsLayer), Is.Null);
            em.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LateObserverReceivesAnatomySurgeryAndUnderwear()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = false });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid mob = default, hand = default, arm = default, organ = default, groin = default;
        NetEntity ownerNet = default, handNet = default, organNet = default;
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var profile = Example.WithBodyCustomization(Example.BodyCustomization with { Breasts = new OrganChoice("BreastsPairRound", 9) });
            mob = em.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, null, profile, null);
            var body = em.System<SharedBodySystem>();
            arm = body.GetBodyChildrenOfType(mob, BodyPartType.Arm).Single().Id;
            hand = body.GetBodyChildrenOfType(mob, BodyPartType.Hand).Single().Id;
            groin = body.GetBodyChildrenOfType(mob, BodyPartType.Groin).Single().Id;
            organ = body.GetBodyOrganEntityComps<EridaPenisComponent>(mob).Single().Owner;
            ownerNet = em.GetNetEntity(mob);
            handNet = em.GetNetEntity(hand);
            organNet = em.GetNetEntity(organ);
        });

        await pair.Connect();
        await pair.RunTicksSync(10);

        void CheckOwner(bool hasHand, bool hasPenis, bool hasVulva, bool hasBreasts = true)
        {
            var em = client.EntMan;
            var uid = em.GetEntity(ownerNet);
            Assert.That(em.HasComponent<BodyVisualComponent>(uid), Is.True);
            Assert.That(Layer(em, uid, HandLayer)?.Visible == true, Is.EqualTo(hasHand), "prosthetic hand");
            Assert.That(Layer(em, uid, HumanoidVisualLayers.LHand)?.Visible, Is.False, "native hand");
            Assert.That(Layer(em, uid, HumanoidVisualLayers.RArm)?.Visible, Is.False, "missing arm");
            Assert.That(Layer(em, uid, BodyVisualSystem.PenisLayer)?.Visible == true, Is.EqualTo(hasPenis), "first organ");
            Assert.That(Layer(em, uid, BodyVisualSystem.VulvaLayer)?.Visible == true, Is.EqualTo(hasVulva), "second organ");
            Assert.That(Layer(em, uid, BodyVisualSystem.BreastsLayer)?.Visible == true, Is.EqualTo(hasBreasts), "chest");
            Assert.That(Layer(em, uid, BodyVisualSystem.BreastsBehindLayer)?.Visible == true, Is.EqualTo(hasBreasts), "behind chest");
        }

        await client.WaitAssertion(() => CheckOwner(true, true, true));
        await server.WaitAssertion(() =>
        {
            var body = server.EntMan.System<SharedBodySystem>();
            Assert.That(body.TryDetachPart(hand), Is.True);
            Assert.That(body.TryRemoveOrgan(organ), Is.True);
            server.EntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(mob, Example);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            CheckOwner(false, false, true);
            var em = client.EntMan;
            var detached = Layer(em, em.GetEntity(handNet), HandLayer);
            Assert.That(detached?.Visible, Is.True);
            var first = Layer(em, em.GetEntity(organNet), "erida-organ");
            Assert.That(first?.Visible, Is.True);
            Assert.That(first!.Color, Is.EqualTo(em.GetComponent<HumanoidAppearanceComponent>(em.GetEntity(ownerNet)).SkinColor));
            client.CfgMan.SetCVar(CCVars.AccessibilityClientCensorNudity, true);
            Assert.That(Layer(em, em.GetEntity(organNet), "erida-organ"), Is.Null);
            client.CfgMan.SetCVar(CCVars.AccessibilityClientCensorNudity, false);
            Assert.That(Layer(em, em.GetEntity(organNet), "erida-organ")?.Visible, Is.True);
        });
        await server.WaitAssertion(() =>
        {
            var body = server.EntMan.System<SharedBodySystem>();
            Assert.That(body.AttachPart(arm, "left hand", hand), Is.True);
            Assert.That(body.InsertOrgan(groin, organ, EridaPenisComponent.Slot), Is.True);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => CheckOwner(true, true, true));
        await server.WaitAssertion(() =>
        {
            var shorts = server.EntMan.Spawn("ClothingUnderwearBoxerShorts", map.MapCoords);
            Assert.That(server.EntMan.System<InventorySystem>().TryEquip(mob, shorts, "underwearb", silent: true, force: true), Is.True);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => CheckOwner(true, false, false));
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.System<InventorySystem>().TryUnequip(mob, "underwearb", silent: true, force: true), Is.True);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => CheckOwner(true, true, true));
        await server.WaitAssertion(() =>
        {
            var top = server.EntMan.Spawn("ClothingUndershirtBra", map.MapCoords);
            Assert.That(server.EntMan.System<InventorySystem>().TryEquip(mob, top, "underweart", silent: true, force: true), Is.True);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => CheckOwner(true, true, true, false));
        await server.WaitAssertion(() =>
            Assert.That(server.EntMan.System<InventorySystem>().TryUnequip(mob, "underweart", silent: true, force: true), Is.True));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            CheckOwner(true, true, true);
            client.CfgMan.SetCVar(CCVars.AccessibilityClientCensorNudity, true);
            CheckOwner(true, false, false, false);
            client.CfgMan.SetCVar(CCVars.AccessibilityClientCensorNudity, false);
            CheckOwner(true, true, true);
        });
        await server.WaitPost(() => server.CfgMan.SetCVar(CCVars.NsfwContentEnabled, false));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => CheckOwner(true, false, false, false));
        await pair.CleanReturnAsync();
    }
}
