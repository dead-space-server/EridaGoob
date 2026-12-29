// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.Piping.Components;
using Content.Shared._CorvaxGoob.Power.Generation.FissionGenerator;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Erida.Power;

public sealed class TurbineMaintenanceTest : InteractionTest
{
    [Test]
    public async Task SwapAndServiceParts()
    {
        // InteractionTestMob starts with a single hand.
        await Server.WaitPost(() => HandSys.AddHand(SPlayer, "hand_left", HandLocation.Left));

        // Support both anchored pipe connections and the tile between them.
        for (var x = -1; x <= 1; x++)
        {
            var tile = ToServer(TargetCoords).Offset(new Vector2(x, -1));
            await SetTile(Plating, SEntMan.GetNetCoordinates(tile), MapData.Grid);
        }

        var uid = ToServer(await SpawnTarget("Turbine"));
        var turbine = SEntMan.GetComponent<TurbineComponent>(uid);
        var steel = turbine.CurrentBlade;
        var wornHealth = turbine.BladeHealthMax - 1;
        await Server.WaitPost(() => turbine.BladeHealth = wornHealth);

        var stator = await PlaceInHands("GoldGasTurbineStator");
        await Interact();
        Assert.That(turbine.CurrentStator, Is.EqualTo(ToServer(stator)));
        Assert.That(turbine.BladeHealth, Is.EqualTo(wornHealth));

        await Drop();
        var gold = await PlaceInHands("GoldGasTurbineBlade");
        await Interact();
        Assert.That(turbine.CurrentBlade, Is.EqualTo(ToServer(gold)));
        Assert.That(turbine.BladeHealth, Is.EqualTo(turbine.BladeHealthMax));

        // Swap the original blade back directly from the player's hands.
        await Interact();
        Assert.That(turbine.CurrentBlade, Is.EqualTo(steel));
        Assert.That(turbine.BladeHealth, Is.EqualTo(wornHealth));

        await Drop();
        await Server.WaitPost(() =>
        {
            var slots = SEntMan.System<ItemSlotsSystem>();
            turbine.RPM = 1;
            Assert.That(slots.TryEject(uid, "blade_slot", null, out _), Is.False);
            turbine.RPM = 0;
            Assert.That(slots.TryEject(uid, "blade_slot", null, out _), Is.True);
            turbine.LastGen = 1;
            var update = new AtmosDeviceUpdateEvent(1f, null, null);
            SEntMan.EventBus.RaiseLocalEvent(uid, ref update);
            Assert.That(turbine.Ruined, Is.False);
            Assert.That(turbine.LastGen, Is.Zero);
        });
    }
}
