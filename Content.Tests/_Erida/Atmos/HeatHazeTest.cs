// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using NUnit.Framework;
using static Content.Shared.Atmos.EntitySystems.SharedGasTileOverlaySystem;

namespace Content.Tests._Erida.Atmos;

[TestFixture]
public sealed class HeatHazeTest
{
    [Test]
    public void HeatAndFireAreIndependent()
    {
        for (byte fire = 0; fire <= 3; fire++)
        {
            var previous = new GasOverlayData(fire, []);
            Assert.That(new GasOverlayData(fire, [], 293f), Is.EqualTo(previous));
            for (var level = 0; level <= 63; level++)
            {
                var data = new GasOverlayData(fire, [], 340f + level * 560f / 63f);
                Assert.That(data.FireState, Is.EqualTo(fire));
                Assert.That(data.HeatHaze, Is.EqualTo(level / 63f));
                Assert.That(data.SameFireAndHeat(previous), Is.EqualTo(level == 0));
                previous = data;
            }

            Assert.That(new GasOverlayData(fire, [], 2000f), Is.EqualTo(previous));
        }
    }
}
