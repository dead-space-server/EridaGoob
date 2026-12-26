// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Content.Server._Erida.Upload;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;

namespace Content.Server.GameTicking;

public sealed partial class GameTicker
{
    [Dependency] private readonly ServerChunkedUploadSystem _chunkedUpload = default!;

    private async void ReattachAfterUploadSync(ICommonSession session, Entity<MindComponent> mind)
    {
        try
        {
            await _userDb.WaitLoadComplete(session);
            await _chunkedUpload.WaitSyncComplete(session);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (session.Status == SessionStatus.Disconnected || session.AttachedEntity != null)
            return;

        if (RunLevel == GameRunLevel.PreRoundLobby && LobbyEnabled)
        {
            PlayerJoinLobby(session);
            return;
        }

        if (Deleted(mind.Owner) || mind.Comp.CurrentEntity == null || Deleted(mind.Comp.CurrentEntity))
        {
            JoinAsObserver(session);
            return;
        }

        if (_playerManager.SetAttachedEntity(session, mind.Comp.CurrentEntity))
            PlayerJoinGame(session);
        else
            JoinAsObserver(session);
    }
}
