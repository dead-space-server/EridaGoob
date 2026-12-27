// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable

using System.Linq;
using Content.Server._Orion.CloningAppearance.Systems;
using Content.Server.GameTicking;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared._Erida.Body;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Conditions;
using Content.Shared._Shitmed.Medical.Surgery.Pain.Components;
using Content.Shared._Shitmed.Medical.Surgery.Steps;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.CCVar;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Movement.Components;
using Content.Shared.Preferences;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Erida.Body;

[TestFixture]
[TestOf(typeof(StationSpawningSystem))]
[TestOf(typeof(BodyOrganSystem))]
public sealed class EridaBodyEditorSpawnTest
{
    private static readonly string[] GearSlots = ["id", "ears", "jumpsuit", "shoes"];
    private static readonly string[] SyntheticSpecies = ["IPC", "Synth"];

    private static BodyCustomization Mixed => new()
    {
        RightArm = LimbChoice.Missing,
        RightHand = LimbChoice.Missing,
        LeftArm = LimbChoice.Prosthetic("Bishop", new(30, 75, 90)),
        LeftLeg = LimbChoice.Missing,
        LeftFoot = LimbChoice.Missing,
        RightLeg = LimbChoice.Prosthetic("Hephaestus"),
        RightFoot = LimbChoice.Prosthetic("Xion"),
        Mode = OrganMode.Custom,
        Penis = new OrganChoice("PenisKnotted", 3),
        Vulva = new OrganChoice("VulvaOpen", 1),
    };

    private static HumanoidCharacterProfile Profile(BodyCustomization body, string species = "Human") =>
        HumanoidCharacterProfile.DefaultWithSpecies(species).WithSex(Sex.Male).WithBodyCustomization(body);

    private static EntityUid Part(SharedBodySystem system, EntityUid body, BodyPartType type, BodyPartSymmetry? side = null) =>
        system.GetBodyChildrenOfType(body, type, symmetry: side).Single().Id;

    [Test]
    public async Task InitialTreeHandsMovementAndGear()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var body = em.System<SharedBodySystem>();
            var spawner = em.System<StationSpawningSystem>();
            var hands = em.System<SharedHandsSystem>();
            var inventory = em.System<InventorySystem>();
            var mob = spawner.SpawnPlayerMob(map.GridCoords, "Passenger", Profile(Mixed), null);
            var native = spawner.SpawnPlayerMob(map.GridCoords, "Passenger", Profile(default), null);
            Assert.That(em.HasComponent<InitialBodyComponent>(mob), Is.False);
            Assert.That(body.GetBodyChildren(native).Count() - body.GetBodyChildren(mob).Count(), Is.EqualTo(4));
            Assert.That(hands.GetHandCount(native), Is.EqualTo(2));
            Assert.That(hands.GetHandCount(mob), Is.EqualTo(1));
            Assert.That(hands.TryGetHand(mob, SharedBodySystem.GetPartSlotContainerId("left hand"), out _), Is.True);
            Assert.That(body.TryGetRootPart(mob, out var root), Is.True);
            Assert.That(body.CanAttachToSlot(root!.Value.Owner, "right arm"), Is.True);
            var groin = Part(body, mob, BodyPartType.Groin);
            Assert.That(body.CanAttachToSlot(groin, "left leg"), Is.True);
            Assert.That(body.GetBodyChildrenOfType(mob, BodyPartType.Foot, symmetry: BodyPartSymmetry.Left), Is.Empty);
            var arm = Part(body, mob, BodyPartType.Arm);
            var hand = Part(body, mob, BodyPartType.Hand);
            var leg = Part(body, mob, BodyPartType.Leg);
            var foot = Part(body, mob, BodyPartType.Foot);
            Assert.That(body.GetParentPartOrNull(hand), Is.EqualTo(arm));
            Assert.That(body.GetParentPartOrNull(foot), Is.EqualTo(leg));
            Assert.That(em.GetComponent<StartProsthesisComponent>(arm).Color, Is.EqualTo(Mixed.LeftArm.Color));
            Assert.That(em.HasComponent<StartProsthesisComponent>(hand), Is.False);
            Assert.That(em.GetComponent<StartProsthesisComponent>(foot).Model, Is.EqualTo(Mixed.RightFoot.Model));
            var normalLeg = Part(body, native, BodyPartType.Leg, BodyPartSymmetry.Right);
            Assert.That(em.HasComponent<StartProsthesisComponent>(normalLeg), Is.False);
            Assert.That(em.GetComponent<MetaDataComponent>(leg).EntityPrototype,
                Is.SameAs(em.GetComponent<MetaDataComponent>(normalLeg).EntityPrototype));
            var speed = em.GetComponent<MovementSpeedModifierComponent>(mob);
            var normalSpeed = em.GetComponent<MovementSpeedModifierComponent>(native);
            Assert.That(speed.BaseWalkSpeed, Is.GreaterThan(0));
            Assert.That(speed.BaseWalkSpeed, Is.EqualTo(normalSpeed.BaseWalkSpeed / 2));
            Assert.That(speed.BaseSprintSpeed, Is.EqualTo(normalSpeed.BaseSprintSpeed / 2));
            Assert.That(em.GetComponent<BloodstreamComponent>(mob).BleedAmount, Is.Zero);
            Assert.That((float)body.GetBodyOrganEntityComps<NerveSystemComponent>(mob).Single().Comp1.Pain, Is.Zero);
            foreach (var (uid, _) in body.GetBodyChildren(mob))
                Assert.That(em.GetComponent<WoundableComponent>(uid).Wounds.ContainedEntities, Is.Empty);

            foreach (var slot in GearSlots)
                Assert.That(inventory.TryGetSlotEntity(mob, slot, out _), Is.True, slot);

            var items = em.EntityQueryEnumerator<ItemComponent, TransformComponent>();
            while (items.MoveNext(out var uid, out _, out var xform))
            {
                if (!em.IsQueuedForDeletion(uid))
                    Assert.That(xform.ParentUid, Is.Not.EqualTo(map.Grid.Owner), $"Dropped item {em.ToPrettyString(uid)}");
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RestoreDefaultsExistingBodiesAndJobEntities()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var body = em.System<SharedBodySystem>();
            var spawner = em.System<StationSpawningSystem>();
            var cloning = em.System<CloningAppearanceSystem>();
            var profile = Profile(Mixed);
            var npc = em.Spawn("MobHuman", map.MapCoords);
            var npcGroin = Part(body, npc, BodyPartType.Groin);
            Assert.That(body.CanInsertOrgan(npcGroin, EridaPenisComponent.Slot), Is.False);
            Assert.That(spawner.SpawnPlayerMob(map.GridCoords, null, profile, null, npc), Is.EqualTo(npc));
            Assert.That(body.CanInsertOrgan(npcGroin, EridaPenisComponent.Slot), Is.False);
            Assert.That(body.GetBodyChildrenOfType(npc, BodyPartType.Hand).Count(), Is.EqualTo(2));

            var brain = spawner.SpawnPlayerMob(map.GridCoords, "StationAi", profile, null);
            Assert.That(em.GetComponent<MetaDataComponent>(brain).EntityPrototype?.ID, Is.EqualTo("StationAiBrain"));
            Assert.That(em.HasComponent<BodyOrganRecipientComponent>(brain), Is.False);
            Assert.That(em.HasComponent<InitialBodyComponent>(brain), Is.False);

            foreach (var sex in Enum.GetValues<Sex>())
            {
                var restored = cloning.SpawnProfileEntity(map.GridCoords, Profile(default).WithSex(sex));
                Assert.That(body.GetBodyOrganEntityComps<EridaPenisComponent>(restored).Count, Is.EqualTo(sex == Sex.Male ? 1 : 0));
                Assert.That(body.GetBodyOrganEntityComps<EridaVulvaComponent>(restored).Count, Is.EqualTo(sex == Sex.Female ? 1 : 0));
            }

            var clone = cloning.SpawnProfileEntity(map.GridCoords, profile);
            Assert.That(body.GetBodyChildrenOfType(clone, BodyPartType.Hand).Count(), Is.EqualTo(1));
            Assert.That(body.GetBodyOrganEntityComps<EridaPenisComponent>(clone).Single().Comp1.Choice, Is.EqualTo(Mixed.Penis));
            Assert.That(body.GetBodyOrganEntityComps<EridaVulvaComponent>(clone).Single().Comp1.Choice, Is.EqualTo(Mixed.Vulva));
        });
        await pair.CleanReturnAsync();
    }

    private static bool Valid(IEntityManager em, EntityUid body, EntityUid part, EntProtoId surgery)
    {
        var id = em.System<SharedSurgerySystem>().GetSingleton(surgery)!.Value;
        var valid = new SurgeryValidEvent(body, part);
        em.EventBus.RaiseLocalEvent(id, ref valid);
        return !valid.Cancelled;
    }

    // Exercise Shitmed's operation and step components directly, without a UI or a timed do-after.
    private static void Operate(IEntityManager em, EntityUid user, EntityUid body, EntityUid part, EntProtoId surgery,
        EntProtoId step, EntityUid tool)
    {
        var system = em.System<SharedSurgerySystem>();
        var operation = system.GetSingleton(surgery)!.Value;
        var action = system.GetSingleton(step)!.Value;
        Assert.That(Valid(em, body, part, surgery), Is.True, surgery.Id);
        Assert.That(em.GetComponent<SurgeryComponent>(operation).Steps, Does.Contain(step));
        var pending = new SurgeryStepCompleteCheckEvent(body, part, operation);
        em.EventBus.RaiseLocalEvent(action, ref pending);
        Assert.That(pending.Cancelled, Is.True, step.Id);
        var perform = new SurgeryStepEvent(user, body, part, tool, operation, action, false);
        em.EventBus.RaiseLocalEvent(action, ref perform);
    }

    [Test]
    public async Task GroinSurgeryAndProfileReload()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var body = em.System<SharedBodySystem>();
            var spawner = em.System<StationSpawningSystem>();
            var profile = Profile(Mixed);
            var donor = spawner.SpawnPlayerMob(map.GridCoords, null, profile, null);
            var target = spawner.SpawnPlayerMob(map.GridCoords, null, Profile(new() { Mode = OrganMode.None }), null);
            var user = em.Spawn("MobHuman", map.MapCoords);
            var hemostat = em.Spawn("Hemostat", map.MapCoords);
            var cautery = em.Spawn("Cautery", map.MapCoords);
            var from = Part(body, donor, BodyPartType.Groin);
            var to = Part(body, target, BodyPartType.Groin);
            var originalOrgans = body.GetPartOrgans(to).Select(o => o.Id).ToArray();
            Assert.That(body.CanInsertOrgan(to, EridaPenisComponent.Slot), Is.True);
            Assert.That(body.CanInsertOrgan(to, EridaVulvaComponent.Slot), Is.True);
            Assert.That(body.GetBodyOrganEntityComps<EridaPenisComponent>(target), Is.Empty);
            Assert.That(body.GetBodyOrganEntityComps<EridaVulvaComponent>(target), Is.Empty);
            var penis = body.GetBodyOrganEntityComps<EridaPenisComponent>(donor).Single().Owner;
            var vulva = body.GetBodyOrganEntityComps<EridaVulvaComponent>(donor).Single().Owner;

            void Transfer(EntityUid source, EntityUid sourcePart, EntityUid recipient, EntityUid recipientPart,
                EntProtoId remove, EntProtoId insert, EntityUid organ)
            {
                Operate(em, user, source, sourcePart, remove, "SurgeryStepRemoveOrgan", hemostat);
                Assert.That(em.GetComponent<OrganComponent>(organ).Body, Is.Null);
                Assert.That(Valid(em, source, sourcePart, remove), Is.False);
                Operate(em, user, recipient, recipientPart, insert, "SurgeryStepInsertOrgan", organ);
                Operate(em, user, recipient, recipientPart, insert, "SurgeryStepSealOrganWound", cautery);
                Assert.That(em.GetComponent<OrganComponent>(organ).Body, Is.EqualTo(recipient));
                Assert.That(Valid(em, recipient, recipientPart, insert), Is.False);
            }

            Transfer(donor, from, target, to, "SurgeryRemoveEridaPenis", "SurgeryInsertEridaPenis", penis);
            Assert.That(em.GetComponent<OrganComponent>(vulva).Body, Is.EqualTo(donor));
            Transfer(donor, from, donor, from, "SurgeryRemoveEridaVulva", "SurgeryInsertEridaVulva", vulva);
            Transfer(donor, from, target, to, "SurgeryRemoveEridaVulva", "SurgeryInsertEridaVulva", vulva);

            var extra = em.Spawn("EridaOrganPenis", map.MapCoords);
            Assert.That(body.InsertOrgan(to, extra, EridaPenisComponent.Slot), Is.False);
            Assert.That(body.InsertOrgan(from, extra, EridaVulvaComponent.Slot), Is.False);
            foreach (var species in SyntheticSpecies)
            {
                var robot = spawner.SpawnPlayerMob(map.GridCoords, null, Profile(Mixed, species), null);
                var pelvis = Part(body, robot, BodyPartType.Groin);
                Assert.That(body.GetBodyOrganEntityComps<EridaPenisComponent>(robot), Is.Empty);
                Assert.That(body.CanInsertOrgan(pelvis, EridaPenisComponent.Slot), Is.False);
                Assert.That(em.HasComponent<StartProsthesisComponent>(Part(body, robot, BodyPartType.Arm)), Is.True);
                body.TryCreateOrganSlot(pelvis, EridaPenisComponent.Slot, out _);
                Assert.That(Valid(em, robot, pelvis, "SurgeryInsertEridaPenis"), Is.False);
                Assert.That(body.InsertOrgan(pelvis, extra, EridaPenisComponent.Slot), Is.False);
            }

            var appearance = em.System<SharedHumanoidAppearanceSystem>();
            appearance.LoadProfile(donor, profile);
            appearance.LoadProfile(target, Profile(new() { Mode = OrganMode.None }));
            Assert.That(body.GetBodyOrganEntityComps<EridaPenisComponent>(donor), Is.Empty);
            Assert.That(body.GetBodyOrganEntityComps<EridaVulvaComponent>(donor), Is.Empty);
            Assert.That(em.GetComponent<EridaPenisComponent>(penis).Choice, Is.EqualTo(Mixed.Penis));
            Assert.That(em.GetComponent<EridaVulvaComponent>(vulva).Choice, Is.EqualTo(Mixed.Vulva));
            Assert.That(body.GetPartOrgans(to).Select(o => o.Id), Is.EquivalentTo(originalOrgans.Append(penis).Append(vulva)));
            Assert.That(profile.BodyCustomization, Is.EqualTo(Mixed));

            var containers = em.System<SharedContainerSystem>();
            var npcRoot = containers.GetContainer(user, SharedBodySystem.BodyRootContainerId);
            Assert.That(containers.CanInsert(extra, npcRoot, assumeEmpty: true), Is.False);
            Assert.That(containers.CanInsert(Part(body, target, BodyPartType.Chest), npcRoot, assumeEmpty: true), Is.False);

            var replacement = Part(body, user, BodyPartType.Groin);
            Assert.That(body.TryDetachPart(replacement), Is.True);
            Assert.That(body.TryDetachPart(from), Is.True);
            Assert.That(body.AttachPart(Part(body, donor, BodyPartType.Chest), "groin", replacement), Is.True);
            Assert.That(body.CanInsertOrgan(replacement, EridaVulvaComponent.Slot), Is.True);
            Assert.That(body.InsertOrgan(replacement, extra, EridaPenisComponent.Slot), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MixedArmSurgeryTransfersActualParts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var body = em.System<SharedBodySystem>();
            var spawner = em.System<StationSpawningSystem>();
            var hands = em.System<SharedHandsSystem>();
            var profile = Profile(Mixed);
            var donor = spawner.SpawnPlayerMob(map.GridCoords, null, profile, null);
            var recipient = spawner.SpawnPlayerMob(map.GridCoords, null, Profile(new()
            {
                LeftArm = LimbChoice.Missing,
                LeftHand = LimbChoice.Missing,
            }), null);
            var surgeon = em.Spawn("MobHuman", map.MapCoords);
            var saw = em.Spawn("Saw", map.MapCoords);
            var cautery = em.Spawn("Cautery", map.MapCoords);
            var arm = Part(body, donor, BodyPartType.Arm);
            var hand = Part(body, donor, BodyPartType.Hand);
            var chest = Part(body, recipient, BodyPartType.Chest);

            Operate(em, surgeon, donor, arm, "SurgeryRemovePart", "SurgeryStepRemoveFeature", saw);
            Assert.That(hands.GetHandCount(donor), Is.Zero);
            Assert.That(em.GetComponent<BodyPartComponent>(arm).Body, Is.Null);
            Assert.That(em.GetComponent<BodyPartComponent>(hand).Body, Is.Null);
            Assert.That(em.GetComponent<StartProsthesisComponent>(arm).Model, Is.EqualTo(Mixed.LeftArm.Model));
            Operate(em, surgeon, recipient, chest, "SurgeryAttachLeftArm", "SurgeryStepInsertFeature", arm);
            Operate(em, surgeon, recipient, chest, "SurgeryAttachLeftArm", "SurgeryStepSealWounds", cautery);
            Assert.That(hands.GetHandCount(recipient), Is.EqualTo(1));
            Operate(em, surgeon, recipient, arm, "SurgeryAttachLeftHand", "SurgeryStepInsertFeature", hand);
            Operate(em, surgeon, recipient, arm, "SurgeryAttachLeftHand", "SurgeryStepSealWounds", cautery);
            Assert.That(hands.GetHandCount(recipient), Is.EqualTo(2));
            Assert.That(Part(body, recipient, BodyPartType.Hand, BodyPartSymmetry.Left), Is.EqualTo(hand));
            Assert.That(body.GetParentPartOrNull(hand), Is.EqualTo(arm));
            Assert.That(em.GetComponent<StartProsthesisComponent>(arm).Color, Is.EqualTo(Mixed.LeftArm.Color));
            em.System<SharedHumanoidAppearanceSystem>().LoadProfile(donor, profile);
            Assert.That(hands.GetHandCount(donor), Is.Zero);
            Assert.That(body.GetBodyChildrenOfType(donor, BodyPartType.Arm), Is.Empty);
            Assert.That(profile.BodyCustomization, Is.EqualTo(Mixed));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LateJoinThroughArrivals()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
            Dirty = true,
        });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            Assert.That(em.System<GameTicker>().RunLevel, Is.EqualTo(GameRunLevel.InRound));
            server.CfgMan.SetCVar(CCVars.ArrivalsMap, "/Maps/Test/floor3x3.yml");
            server.CfgMan.SetCVar(CCVars.ArrivalsPlanet, false);
            server.CfgMan.SetCVar(CCVars.ArrivalsShuttles, true);
            var station = em.Spawn(null, map.MapCoords);
            em.AddComponent<StationArrivalsComponent>(station);

            var arrivals = em.System<ArrivalsSystem>();
            var spawn = new PlayerSpawningEvent(null, Profile(Mixed), station);
            arrivals.HandlePlayerSpawning(spawn);
            Assert.That(spawn.SpawnResult, Is.Not.Null);
            var mob = spawn.SpawnResult!.Value;
            Assert.That(em.HasComponent<PendingClockInComponent>(mob), Is.True);
            Assert.That(arrivals.IsOnArrivals(mob), Is.True);
            var body = em.System<SharedBodySystem>();
            Assert.That(em.System<SharedHandsSystem>().GetHandCount(mob), Is.EqualTo(1));
            Assert.That(body.GetBodyOrganEntityComps<EridaVulvaComponent>(mob).Single().Comp1.Choice, Is.EqualTo(Mixed.Vulva));
            Assert.That(em.HasComponent<StartProsthesisComponent>(Part(body, mob, BodyPartType.Leg)), Is.True);
        });
        await pair.CleanReturnAsync();
    }
}
