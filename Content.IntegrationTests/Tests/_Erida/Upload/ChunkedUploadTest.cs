// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable

using System;
using System.Collections.Generic;
using System.Text;
using Content.Client._Erida.Upload;
using Content.Client.Administration.Managers;
using Content.Server._Erida.Upload;
using Content.Server.Administration.Managers;
using Content.Shared._Erida.CCVar;
using Content.Shared._Erida.Upload;
using Content.Shared.Administration;
using Robust.Server.Console;
using Robust.Shared;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Erida.Upload;

[TestFixture]
[TestOf(typeof(ServerChunkedUploadSystem))]
public sealed class ChunkedUploadTest
{
    [Test]
    public async Task EngineUploadCommandsAreBlockedAndChunkedUploadsWork()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            Destructive = true,
        });

        var server = pair.Server;
        var client = pair.Client;
        var player = pair.Player!;

        var serverAdmin = (AdminManager)server.ResolveDependency<IAdminManager>();
        var controller = server.ResolveDependency<IConGroupController>();
        var clientAdmin = client.ResolveDependency<IClientAdminManager>();

        await server.WaitPost(() =>
        {
            serverAdmin.PromoteHost(player);
            // Small chunk and per-tick budgets to exercise multi-chunk, multi-tick pacing.
            server.CfgMan.SetCVar(ECCVars.ChunkedUploadChunkSizeBytes, 1024);
            server.CfgMan.SetCVar(ECCVars.ChunkedUploadMaxClientBytesPerTick, 1024);
        });
        await PoolManager.WaitUntil(server, () => serverAdmin.GetAdminData(player)?.HasFlag(AdminFlags.Host) == true);
        await pair.RunTicksSync(10);

        // 1. Engine commands must be disabled everywhere, and legacy netres.enabled forced false.
        Assert.Multiple(() =>
        {
            Assert.That(server.CfgMan.GetCVar(CVars.ResourceUploadingEnabled), Is.False);
            foreach (var deprecated in ChunkedUploadConstants.DeprecatedEngineUploadCommands)
            {
                Assert.That(controller.CanCommand(player, deprecated), Is.False, $"Server allowed deprecated {deprecated}");
                Assert.That(clientAdmin.CanCommand(deprecated), Is.False, $"Client allowed deprecated {deprecated}");
            }

            Assert.That(controller.CanCommand(player, "uploadres"), Is.True);
            Assert.That(controller.CanCommand(player, "uploadresfolder"), Is.True);
            Assert.That(controller.CanCommand(player, "uploadproto"), Is.True);
            Assert.That(controller.CanCommand(player, "uploadprotofolder"), Is.True);
        });

        // 2. Multi-chunk resource upload with default unlimited server delivery.
        Assert.Multiple(() =>
        {
            Assert.That(server.CfgMan.GetCVar(ECCVars.ChunkedUploadMaxBytesPerTick), Is.Zero);
            Assert.That(server.CfgMan.GetCVar(ECCVars.ChunkedUploadMaxDownloadBytesPerTick), Is.Zero);
            Assert.That(server.CfgMan.GetCVar(ECCVars.ChunkedUploadMaxConcurrentClients), Is.Zero);
        });

        var payload = new byte[4096];
        for (var i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)((i * 31) % 256);
        }

        var resPath = new ResPath("erida_test/sample.png");
        await client.WaitPost(() =>
        {
            var clientUpload = client.ResolveDependency<ClientChunkedUploadManager>();
            var files = new List<ChunkedUploadFile> { new(resPath, payload) };
            var ok = clientUpload.TryQueueUpload(ChunkedUploadKind.Resource, files, out var msg);
            Assert.That(ok, Is.True, msg);
        });

        var expectedVfsPath = ChunkedUploadConstants.UploadMountPrefix / resPath;
        var serverRes = server.ResolveDependency<IResourceManager>();
        var clientRes = client.ResolveDependency<IResourceManager>();

        await WaitSyncCondition(pair, () => serverRes.ContentFileExists(expectedVfsPath) && clientRes.ContentFileExists(expectedVfsPath));

        // 3. Chunked prototype folder upload (two interdependent files in one batch).
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(ECCVars.ChunkedUploadMaxBytesPerTick, 2048);
            server.CfgMan.SetCVar(ECCVars.ChunkedUploadMaxDownloadBytesPerTick, 1024);
            server.CfgMan.SetCVar(ECCVars.ChunkedUploadMaxConcurrentClients, 1);
        });
        var baseId = "EridaChunkedBaseTestEntity";
        var childId = "EridaChunkedChildTestEntity";
        var baseYaml = Encoding.UTF8.GetBytes($"""
            - type: entity
              id: {baseId}
              name: Chunked Base Test
            """);
        var childYaml = Encoding.UTF8.GetBytes($"""
            - type: entity
              id: {childId}
              parent: {baseId}
              name: Chunked Child Test
            """);

        await client.WaitPost(() =>
        {
            var clientUpload = client.ResolveDependency<ClientChunkedUploadManager>();
            var files = new List<ChunkedUploadFile>
            {
                new(new ResPath("pack/01_base.yml"), baseYaml),
                new(new ResPath("pack/02_child.yml"), childYaml),
            };
            var ok = clientUpload.TryQueueUpload(ChunkedUploadKind.Prototype, files, out var msg);
            Assert.That(ok, Is.True, msg);
        });

        await WaitSyncCondition(
            pair,
            () => server.ProtoMan.HasIndex<EntityPrototype>(childId) && client.ProtoMan.HasIndex<EntityPrototype>(childId));

        // 4. Invalid prototype batch must fail dry validation BEFORE mutating PrototypeManager (no ReloadPrototypes / Reset).
        var rollbackId = "EridaChunkedShouldRollbackEntity";
        var brokenId = "EridaChunkedBrokenEntity";
        var validExtraYaml = Encoding.UTF8.GetBytes($"""
            - type: entity
              id: {rollbackId}
              name: Should Rollback
            """);
        var brokenYaml = Encoding.UTF8.GetBytes($"""
            - type: entity
              id: {brokenId}
              parent: NonExistentParentPrototype12345
            """);

        var reloadedDuringInvalidUpload = false;
        void OnPrototypesReloaded(PrototypesReloadedEventArgs _) => reloadedDuringInvalidUpload = true;
        server.ProtoMan.PrototypesReloaded += OnPrototypesReloaded;

        try
        {
            await client.WaitPost(() =>
            {
                var clientUpload = client.ResolveDependency<ClientChunkedUploadManager>();
                var files = new List<ChunkedUploadFile>
                {
                    new(new ResPath("bad_pack/01_ok.yml"), validExtraYaml),
                    new(new ResPath("bad_pack/02_bad.yml"), brokenYaml),
                };
                var ok = clientUpload.TryQueueUpload(ChunkedUploadKind.Prototype, files, out var msg);
                Assert.That(ok, Is.True, msg);
            });

            await pair.RunTicksSync(30);
        }
        finally
        {
            server.ProtoMan.PrototypesReloaded -= OnPrototypesReloaded;
        }

        Assert.Multiple(() =>
        {
            Assert.That(reloadedDuringInvalidUpload, Is.False, "Invalid prototype batch must be rejected without reloading or resetting prototypes.");
            Assert.That(server.ProtoMan.HasIndex<EntityPrototype>(brokenId), Is.False);
            Assert.That(server.ProtoMan.HasIndex<EntityPrototype>(rollbackId), Is.False);
            Assert.That(client.ProtoMan.HasIndex<EntityPrototype>(rollbackId), Is.False);
            // Previously accepted prototypes must survive intact.
            Assert.That(server.ProtoMan.HasIndex<EntityPrototype>(childId), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    private static async Task WaitSyncCondition(Pair.TestPair pair, Func<bool> condition, int maxIterations = 60)
    {
        for (var i = 0; i < maxIterations; i++)
        {
            if (condition())
                return;

            await pair.RunTicksSync(2);
        }

        Assert.Fail("Condition did not pass after synced ticks.");
    }
}
