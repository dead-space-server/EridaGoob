// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Administration.Managers;
using NUnit.Framework;

namespace Content.Tests.Server._Erida.Administration;

[TestFixture, TestOf(typeof(AdminManager))]
public sealed class LoginHostUserTest
{
    [TestCase("", "", false)]
    [TestCase(" ", " ", false)]
    [TestCase("Player", "", false)]
    [TestCase("", "Owner", false)]
    [TestCase("Player", "Owner", false)]
    [TestCase("Owner", "Owner", true)]
    public void OnlyConfiguredNameIsHost(string userName, string hostUser, bool expected)
    {
        Assert.That(AdminManager.IsLoginHostUser(userName, hostUser), Is.EqualTo(expected));
    }
}
