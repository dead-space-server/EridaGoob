// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared._Erida.CCVar;
using Content.Shared._Erida.Upload;
using Content.Shared._Erida.Upload.Messages;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Lidgren.Network;
using Robust.Server.Player;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Utility;

namespace Content.Server._Erida.Upload;

public sealed partial class ServerChunkedUploadSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private IAdminManager _adminManager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ILocalizationManager _loc = default!;
    [Dependency] private ILogManager _logManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IResourceManager _resourceManager = default!;
    [Dependency] private ISerializationManager _serializationManager = default!;
    [Dependency] private IServerDbManager _serverDb = default!;
    [Dependency] private IServerNetManager _netManager = default!;

    private readonly MemoryContentRoot _contentRoot = new();
    private readonly List<CachedUploadBatch> _cachedResourceBatches = [];
    private readonly List<CachedUploadBatch> _cachedPrototypeBatches = [];
    private readonly List<string> _loadedPrototypeSources = [];

    private readonly Dictionary<INetChannel, InboundTransfer> _inboundTransfers = [];
    private readonly Dictionary<INetChannel, HashSet<Guid>> _rejectedTransferIds = [];
    private readonly Dictionary<INetChannel, Queue<OutboundTransfer>> _outboundQueues = [];
    private readonly List<INetChannel> _activeRecipients = [];

    private readonly HashSet<NetUserId> _syncedPlayers = [];
    private readonly Dictionary<NetUserId, PendingSync> _pendingSyncs = [];

    private ISawmill _sawmill = default!;
    private int _roundRobinCursor;

    private bool _enabled;
    private int _chunkSizeBytes;
    private long _maxBytesPerTick;
    private long _maxDownloadBytesPerTick;
    private int _maxConcurrentClients;
    private float _maxFileSizeMb;
    private float _maxBatchSizeMb;
    private bool _compressionEnabled;
    private bool _validatePrototypes;
    private bool _clearOnRoundRestart;
    private bool _storeUploadedInDb;

    public override void Initialize()
    {
        base.Initialize();

        _sawmill = _logManager.GetSawmill("erida.upload");

        // Ensure engine NetworkResourceManager rejects raw legacy uploads.
        _cfg.SetCVar(CVars.ResourceUploadingEnabled, false);

        _cfg.OnValueChanged(ECCVars.ChunkedUploadEnabled, v => _enabled = v, true);
        _cfg.OnValueChanged(ECCVars.ChunkedUploadChunkSizeBytes, v => _chunkSizeBytes = ChunkedUploadConstants.ClampChunkSize(v), true);
        _cfg.OnValueChanged(ECCVars.ChunkedUploadMaxBytesPerTick, v => _maxBytesPerTick = GetByteBudget(v), true);
        _cfg.OnValueChanged(ECCVars.ChunkedUploadMaxDownloadBytesPerTick, v => _maxDownloadBytesPerTick = GetByteBudget(v), true);
        _cfg.OnValueChanged(ECCVars.ChunkedUploadMaxConcurrentClients, v => _maxConcurrentClients = v == 0 ? int.MaxValue : Math.Max(1, v), true);
        _cfg.OnValueChanged(ECCVars.ChunkedUploadMaxFileSizeMb, v => _maxFileSizeMb = v, true);
        _cfg.OnValueChanged(ECCVars.ChunkedUploadMaxBatchSizeMb, v => _maxBatchSizeMb = v, true);
        _cfg.OnValueChanged(ECCVars.ChunkedUploadCompressionEnabled, v => _compressionEnabled = v, true);
        _cfg.OnValueChanged(ECCVars.ChunkedUploadValidatePrototypes, v => _validatePrototypes = v, true);
        _cfg.OnValueChanged(ECCVars.ChunkedUploadClearOnRoundRestart, v => _clearOnRoundRestart = v, true);
        _cfg.OnValueChanged(CCVars.ResourceUploadingStoreEnabled, v => _storeUploadedInDb = v, true);

        _resourceManager.AddRoot(ChunkedUploadConstants.UploadMountPrefix, _contentRoot);

        _netManager.RegisterNetMessage<MsgChunkedUploadStart>(OnUploadStart);
        _netManager.RegisterNetMessage<MsgChunkedUploadChunk>(OnUploadChunk);
        _netManager.RegisterNetMessage<MsgChunkedUploadAck>(OnUploadAck);
        _netManager.RegisterNetMessage<MsgChunkedUploadReset>();

        _playerManager.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _playerManager.PlayerStatusChanged -= OnPlayerStatusChanged;

        foreach (var pending in _pendingSyncs.Values)
        {
            pending.Tcs.TrySetCanceled();
        }

        _pendingSyncs.Clear();
        _syncedPlayers.Clear();
        _inboundTransfers.Clear();
        _rejectedTransferIds.Clear();
        _outboundQueues.Clear();
        _activeRecipients.Clear();
        _contentRoot.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        PumpOutboundQueues();
    }

    #region Public Sync API

    public bool HasUploadedContent => _cachedResourceBatches.Count > 0 || _cachedPrototypeBatches.Count > 0;

    public bool IsClientSynced(ICommonSession session)
    {
        if (!HasUploadedContent)
            return true;

        return _syncedPlayers.Contains(session.UserId);
    }

    public Task WaitSyncComplete(ICommonSession session)
    {
        if (IsClientSynced(session))
            return Task.CompletedTask;

        if (_pendingSyncs.TryGetValue(session.UserId, out var pending))
            return pending.Tcs.Task;

        return Task.CompletedTask;
    }

    #endregion

    #region Round & Player Lifecycle

    [SubscribeLocalEvent]
    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        PruneDisconnectedChannels();

        if (!_clearOnRoundRestart || !HasUploadedContent)
            return;

        _sawmill.Info("Clearing uploaded resources and prototypes on round restart.");

        _cachedResourceBatches.Clear();
        _cachedPrototypeBatches.Clear();
        _loadedPrototypeSources.Clear();
        _contentRoot.Clear();
        _outboundQueues.Clear();
        _activeRecipients.Clear();
        _roundRobinCursor = 0;

        foreach (var (channel, inbound) in _inboundTransfers)
        {
            RejectTransfer(channel, inbound.TransferId, "Round restarted during upload.");
        }

        _inboundTransfers.Clear();

        foreach (var (userId, pending) in _pendingSyncs)
        {
            _syncedPlayers.Add(userId);
            pending.Tcs.TrySetResult();
        }

        _pendingSyncs.Clear();

        _prototypeManager.Reset();

        _netManager.ServerSendToAll(new MsgChunkedUploadReset());
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        switch (args.NewStatus)
        {
            case SessionStatus.Connected:
                BeginInitialSync(args.Session);
                break;

            case SessionStatus.Disconnected:
                CleanupPlayerState(args.Session);
                break;
        }
    }

    private void BeginInitialSync(ICommonSession session)
    {
        var userId = session.UserId;
        if (!HasUploadedContent)
        {
            _syncedPlayers.Add(userId);
            return;
        }

        _syncedPlayers.Remove(userId);
        if (_pendingSyncs.Remove(userId, out var existing))
            existing.Tcs.TrySetCanceled();

        var totalBatches = _cachedResourceBatches.Count + _cachedPrototypeBatches.Count;
        var index = 0;
        var finalTransferId = Guid.Empty;

        // Resources MUST be queued before prototypes so sprites/audio/ftl exist before YAML reloads.
        foreach (var batch in _cachedResourceBatches)
        {
            index++;
            var isLast = index == totalBatches;
            var id = EnqueueOutbound(session.Channel, batch, isInitialSync: true, isLastInitialSync: isLast);
            if (isLast)
                finalTransferId = id;
        }

        foreach (var batch in _cachedPrototypeBatches)
        {
            index++;
            var isLast = index == totalBatches;
            var id = EnqueueOutbound(session.Channel, batch, isInitialSync: true, isLastInitialSync: isLast);
            if (isLast)
                finalTransferId = id;
        }

        var pending = new PendingSync(
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            finalTransferId);
        _pendingSyncs[userId] = pending;

        _sawmill.Debug($"Queued {totalBatches} cached upload batch(es) for late-joining player {session.Name}.");
    }

    private void CleanupPlayerState(ICommonSession session)
    {
        _syncedPlayers.Remove(session.UserId);

        if (_pendingSyncs.Remove(session.UserId, out var pending))
            pending.Tcs.TrySetCanceled();

        _inboundTransfers.Remove(session.Channel);
        _rejectedTransferIds.Remove(session.Channel);
        _outboundQueues.Remove(session.Channel);
        _activeRecipients.Remove(session.Channel);
    }

    private void PruneDisconnectedChannels()
    {
        for (var i = _activeRecipients.Count - 1; i >= 0; i--)
        {
            var channel = _activeRecipients[i];
            if (!channel.IsConnected || !_outboundQueues.ContainsKey(channel))
            {
                _outboundQueues.Remove(channel);
                _rejectedTransferIds.Remove(channel);
                _activeRecipients.RemoveAt(i);
            }
        }
    }

    #endregion

    #region Inbound Admin Upload

    private bool IsAuthorizedToUpload(ICommonSession session)
    {
        return _adminManager.HasAdminFlag(session, AdminFlags.Query)
            || _adminManager.HasAdminFlag(session, AdminFlags.Host);
    }

    private void RejectTransfer(INetChannel channel, Guid transferId, string message)
    {
        if (!_rejectedTransferIds.TryGetValue(channel, out var rejected))
        {
            rejected = [];
            _rejectedTransferIds[channel] = rejected;
        }
        else if (rejected.Count >= 16)
        {
            rejected.Clear();
        }

        rejected.Add(transferId);
        SendAck(channel, transferId, false, message);
    }

    private void OnUploadStart(MsgChunkedUploadStart msg)
    {
        if (!_playerManager.TryGetSessionByChannel(msg.MsgChannel, out var session))
        {
            msg.MsgChannel.Disconnect("Not in-game.");
            return;
        }

        if (!IsAuthorizedToUpload(session))
        {
            msg.MsgChannel.Disconnect("Not authorized to upload content.");
            return;
        }

        if (!_enabled)
        {
            RejectTransfer(msg.MsgChannel, msg.TransferId, Loc.GetString("erida-upload-disabled"));
            return;
        }

        if (_inboundTransfers.ContainsKey(msg.MsgChannel))
        {
            RejectTransfer(msg.MsgChannel, msg.TransferId, Loc.GetString("erida-upload-already-in-progress"));
            return;
        }

        if (!ChunkedUploadConstants.IsValidKind(msg.Kind))
        {
            RejectTransfer(msg.MsgChannel, msg.TransferId, $"Unsupported upload kind: {msg.Kind}");
            return;
        }

        var maxBatchBytes = ChunkedUploadConstants.GetMaxUncompressedBytes(_maxBatchSizeMb);
        var minChunks = msg.TotalWireBytes > 0
            ? (msg.TotalWireBytes + ChunkedUploadConstants.MaxChunkSizeBytes - 1) / ChunkedUploadConstants.MaxChunkSizeBytes
            : 1;

        if (msg.TotalWireBytes <= 0
            || msg.TotalUncompressedBytes <= 0
            || msg.TotalUncompressedBytes > maxBatchBytes
            || msg.TotalWireBytes > maxBatchBytes + 1024
            || msg.TotalChunks < minChunks
            || msg.TotalChunks > msg.TotalWireBytes
            || msg.FileCount <= 0
            || msg.FileCount > ChunkedUploadConstants.MaxFilesPerBatch)
        {
            RejectTransfer(msg.MsgChannel, msg.TransferId, Loc.GetString("erida-upload-batch-too-big", ("limit", _maxBatchSizeMb)));
            return;
        }

        var transfer = new InboundTransfer(
            msg.TransferId,
            session,
            msg.Kind,
            msg.Compressed,
            msg.TotalUncompressedBytes,
            msg.TotalWireBytes,
            msg.TotalChunks,
            new byte[msg.TotalWireBytes]);

        _inboundTransfers[msg.MsgChannel] = transfer;
        _sawmill.Debug($"Started inbound {msg.Kind} upload {msg.TransferId} from {session.Name} ({msg.TotalWireBytes} B wire, {msg.TotalChunks} chunks).");
    }

    private void OnUploadChunk(MsgChunkedUploadChunk msg)
    {
        if (!_playerManager.TryGetSessionByChannel(msg.MsgChannel, out var session) || !IsAuthorizedToUpload(session))
        {
            msg.MsgChannel.Disconnect("Not authorized to upload content.");
            return;
        }

        if (_rejectedTransferIds.TryGetValue(msg.MsgChannel, out var rejected) && rejected.Contains(msg.TransferId))
            return;

        if (!_inboundTransfers.TryGetValue(msg.MsgChannel, out var transfer))
        {
            msg.MsgChannel.Disconnect("Received upload chunk without active transfer.");
            return;
        }

        if (transfer.TransferId != msg.TransferId || msg.ChunkIndex != transfer.ExpectedChunkIndex)
        {
            _inboundTransfers.Remove(msg.MsgChannel);
            RejectTransfer(msg.MsgChannel, transfer.TransferId, "Out-of-order or mismatched upload chunk.");
            if (msg.TransferId != transfer.TransferId)
                RejectTransfer(msg.MsgChannel, msg.TransferId, "Out-of-order or mismatched upload chunk.");
            return;
        }

        if (transfer.ReceivedBytes + msg.Data.Length > transfer.TotalWireBytes)
        {
            _inboundTransfers.Remove(msg.MsgChannel);
            RejectTransfer(msg.MsgChannel, transfer.TransferId, "Upload payload exceeded declared wire size.");
            return;
        }

        Array.Copy(msg.Data, 0, transfer.Buffer, transfer.ReceivedBytes, msg.Data.Length);
        transfer.ReceivedBytes += msg.Data.Length;
        transfer.ExpectedChunkIndex++;

        if (transfer.ExpectedChunkIndex < transfer.TotalChunks)
            return;

        _inboundTransfers.Remove(msg.MsgChannel);

        if (transfer.ReceivedBytes != transfer.TotalWireBytes)
        {
            SendAck(msg.MsgChannel, msg.TransferId, false, "Upload payload size mismatch on completion.");
            return;
        }

        CompleteInboundTransfer(transfer);
    }

    private void OnUploadAck(MsgChunkedUploadAck msg)
    {
        if (!_playerManager.TryGetSessionByChannel(msg.MsgChannel, out var session))
            return;

        if (!msg.Success)
            _sawmill.Warning($"Client {session.Name} reported error applying upload {msg.TransferId}: {msg.Message}");

        if (!msg.InitialSyncComplete)
            return;

        if (!_pendingSyncs.TryGetValue(session.UserId, out var pending) || pending.FinalTransferId != msg.TransferId)
            return;

        _pendingSyncs.Remove(session.UserId);
        _syncedPlayers.Add(session.UserId);
        pending.Tcs.TrySetResult();

        _sawmill.Debug($"Completed initial upload sync for {session.Name}.");
    }

    private void CompleteInboundTransfer(InboundTransfer transfer)
    {
        List<ChunkedUploadFile> files;
        try
        {
            var maxBatchBytes = ChunkedUploadConstants.GetMaxUncompressedBytes(_maxBatchSizeMb);
            files = ChunkedUploadCodec.Decode(transfer.Buffer, transfer.Compressed, transfer.Kind, maxBatchBytes);
        }
        catch (Exception e)
        {
            _sawmill.Warning($"Rejected malformed upload {transfer.TransferId} from {transfer.Session.Name}: {e.Message}");
            SendAck(transfer.Session.Channel, transfer.TransferId, false, e.Message);
            return;
        }

        foreach (var file in files)
        {
            if (ChunkedUploadConstants.ExceedsLimitMb(file.Data.Length, _maxFileSizeMb))
            {
                SendAck(
                    transfer.Session.Channel,
                    transfer.TransferId,
                    false,
                    Loc.GetString("erida-upload-file-too-big", ("filename", file.RelativePath), ("sizeLimit", _maxFileSizeMb)));
                return;
            }
        }

        if (transfer.Kind == ChunkedUploadKind.Resource)
        {
            ApplyAndBroadcastResources(transfer, files);
        }
        else
        {
            ApplyAndBroadcastPrototypes(transfer, files);
        }
    }

    private void ApplyAndBroadcastResources(InboundTransfer transfer, List<ChunkedUploadFile> files)
    {
        var anyLoc = false;
        long totalBytes = 0;

        foreach (var file in files)
        {
            _contentRoot.AddOrUpdateFile(file.RelativePath, file.Data);
            totalBytes += file.Data.Length;

            if (file.RelativePath.Extension.Equals("ftl", StringComparison.OrdinalIgnoreCase))
                anyLoc = true;

            LogUploadedFileToDb(transfer.Session.UserId, file.RelativePath.CanonPath, file.Data);
        }

        if (anyLoc)
            _loc.ReloadLocalizations();

        var cached = CreateCachedBatch(ChunkedUploadKind.Resource, files);
        _cachedResourceBatches.Add(cached);

        _adminLogger.Add(
            LogType.AdminCommands,
            LogImpact.High,
            $"{transfer.Session.Name} uploaded {files.Count} resource file(s) ({ByteHelpers.FormatBytes(totalBytes)}, wire {ByteHelpers.FormatBytes(cached.WirePayload.Length)}).");

        _sawmill.Info($"Accepted resource batch from {transfer.Session.Name}: {files.Count} file(s), wire {ByteHelpers.FormatBytes(cached.WirePayload.Length)}.");

        BroadcastBatch(cached);
        SendAck(
            transfer.Session.Channel,
            transfer.TransferId,
            true,
            Loc.GetString("erida-upload-server-accepted-resources", ("count", files.Count)));
    }

    private void ApplyAndBroadcastPrototypes(InboundTransfer transfer, List<ChunkedUploadFile> files)
    {
        if (!TryApplyPrototypeBatch(files, out var error))
        {
            _sawmill.Info($"Rejected prototype upload from {transfer.Session.Name}: {error}");
            SendAck(transfer.Session.Channel, transfer.TransferId, false, error);
            return;
        }

        long totalBytes = 0;
        foreach (var file in files)
        {
            totalBytes += file.Data.Length;
            LogUploadedFileToDb(transfer.Session.UserId, $"Prototypes/{file.RelativePath.CanonPath}", file.Data);
        }

        var cached = CreateCachedBatch(ChunkedUploadKind.Prototype, files);
        _cachedPrototypeBatches.Add(cached);

        _adminLogger.Add(
            LogType.AdminCommands,
            LogImpact.High,
            $"{transfer.Session.Name} uploaded {files.Count} prototype file(s) ({ByteHelpers.FormatBytes(totalBytes)}, wire {ByteHelpers.FormatBytes(cached.WirePayload.Length)}).");

        _sawmill.Info($"Accepted prototype batch from {transfer.Session.Name}: {files.Count} file(s), wire {ByteHelpers.FormatBytes(cached.WirePayload.Length)}.");

        BroadcastBatch(cached);
        SendAck(
            transfer.Session.Channel,
            transfer.TransferId,
            true,
            Loc.GetString("erida-upload-server-accepted-prototypes", ("count", files.Count)));
    }

    private CachedUploadBatch CreateCachedBatch(ChunkedUploadKind kind, List<ChunkedUploadFile> files)
    {
        var encoded = ChunkedUploadCodec.Encode(kind, files, _compressionEnabled);
        return new CachedUploadBatch(
            kind,
            encoded.WirePayload,
            encoded.Compressed,
            encoded.UncompressedBytes,
            encoded.FileCount);
    }

    private async void LogUploadedFileToDb(NetUserId userId, string path, byte[] data)
    {
        if (!_storeUploadedInDb)
            return;

        try
        {
            await _serverDb.AddUploadedResourceLogAsync(userId, DateTimeOffset.UtcNow, path, data);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to store uploaded file log for '{path}' in DB: {e}");
        }
    }

    private void SendAck(INetChannel channel, Guid transferId, bool success, string message)
    {
        if (!channel.IsConnected)
            return;

        _netManager.ServerSendMessage(new MsgChunkedUploadAck
        {
            TransferId = transferId,
            Success = success,
            Message = message,
        }, channel);
    }

    #endregion

    #region Outbound Paced Scheduler

    private void BroadcastBatch(CachedUploadBatch batch)
    {
        foreach (var session in _playerManager.Sessions)
        {
            if (session.Status is not (SessionStatus.Connected or SessionStatus.InGame))
                continue;

            if (!session.Channel.IsConnected)
                continue;

            EnqueueOutbound(session.Channel, batch, isInitialSync: false, isLastInitialSync: false);
        }
    }

    private Guid EnqueueOutbound(
        INetChannel channel,
        CachedUploadBatch batch,
        bool isInitialSync,
        bool isLastInitialSync)
    {
        if (!_outboundQueues.TryGetValue(channel, out var queue))
        {
            queue = [];
            _outboundQueues[channel] = queue;
            _activeRecipients.Add(channel);
        }

        var transferId = Guid.NewGuid();
        queue.Enqueue(new OutboundTransfer(
            transferId,
            batch,
            isInitialSync,
            isLastInitialSync));
        return transferId;
    }

    private static long GetByteBudget(int limit) =>
        limit == 0 ? long.MaxValue : Math.Max(ChunkedUploadConstants.MinChunkSizeBytes, limit);

    private void PumpOutboundQueues()
    {
        if (_activeRecipients.Count == 0)
            return;

        var serverBudget = _maxBytesPerTick;
        var clientsServed = 0;
        var scanned = 0;
        var totalRecipients = _activeRecipients.Count;

        if (_roundRobinCursor >= totalRecipients)
            _roundRobinCursor = 0;

        while (serverBudget > 0
            && clientsServed < _maxConcurrentClients
            && scanned < totalRecipients
            && _activeRecipients.Count > 0)
        {
            if (_roundRobinCursor >= _activeRecipients.Count)
                _roundRobinCursor = 0;

            var channel = _activeRecipients[_roundRobinCursor];

            if (!channel.IsConnected || !_outboundQueues.TryGetValue(channel, out var queue) || queue.Count == 0)
            {
                _outboundQueues.Remove(channel);
                _activeRecipients.RemoveAt(_roundRobinCursor);
                totalRecipients = _activeRecipients.Count;
                continue;
            }

            if (!channel.CanSendImmediately(NetDeliveryMethod.ReliableOrdered, ChunkedUploadConstants.SequenceChannel))
            {
                scanned++;
                _roundRobinCursor++;
                continue;
            }

            var clientBudget = Math.Min(_maxDownloadBytesPerTick, serverBudget);
            var bytesSentToClient = SendChunksForChannel(channel, queue, clientBudget);

            if (bytesSentToClient > 0)
            {
                serverBudget -= bytesSentToClient;
                clientsServed++;
            }

            if (queue.Count == 0)
            {
                _outboundQueues.Remove(channel);
                _activeRecipients.RemoveAt(_roundRobinCursor);
                totalRecipients = _activeRecipients.Count;
            }
            else
            {
                scanned++;
                _roundRobinCursor++;
            }
        }
    }

    private long SendChunksForChannel(INetChannel channel, Queue<OutboundTransfer> queue, long clientBudget)
    {
        var sentTotal = 0L;
        var chunkSize = _chunkSizeBytes;

        while (queue.Count > 0 && clientBudget > 0)
        {
            if (!channel.CanSendImmediately(NetDeliveryMethod.ReliableOrdered, ChunkedUploadConstants.SequenceChannel))
                break;

            var transfer = queue.Peek();
            var payload = transfer.Batch.WirePayload;

            if (!transfer.StartSent)
            {
                var totalChunks = (payload.Length + chunkSize - 1) / chunkSize;
                transfer.ChunkSize = chunkSize;
                transfer.TotalChunks = totalChunks;
                transfer.StartSent = true;

                _netManager.ServerSendMessage(new MsgChunkedUploadStart
                {
                    TransferId = transfer.TransferId,
                    Kind = transfer.Batch.Kind,
                    Compressed = transfer.Batch.Compressed,
                    TotalUncompressedBytes = transfer.Batch.UncompressedBytes,
                    TotalWireBytes = payload.Length,
                    TotalChunks = totalChunks,
                    FileCount = transfer.Batch.FileCount,
                    IsInitialSync = transfer.IsInitialSync,
                    IsLastInitialSyncBatch = transfer.IsLastInitialSyncBatch,
                }, channel);
            }

            if (!channel.CanSendImmediately(NetDeliveryMethod.ReliableOrdered, ChunkedUploadConstants.SequenceChannel))
                break;

            var offset = transfer.NextChunkIndex * transfer.ChunkSize;
            var remaining = payload.Length - offset;
            var sliceLen = Math.Min(transfer.ChunkSize, remaining);
            var slice = new byte[sliceLen];
            Array.Copy(payload, offset, slice, 0, sliceLen);

            _netManager.ServerSendMessage(new MsgChunkedUploadChunk
            {
                TransferId = transfer.TransferId,
                ChunkIndex = transfer.NextChunkIndex,
                Data = slice,
            }, channel);

            transfer.NextChunkIndex++;
            sentTotal += sliceLen;
            clientBudget -= sliceLen;

            if (transfer.NextChunkIndex >= transfer.TotalChunks)
                queue.Dequeue();
        }

        return sentTotal;
    }

    #endregion

    private sealed class CachedUploadBatch(
        ChunkedUploadKind kind,
        byte[] wirePayload,
        bool compressed,
        int uncompressedBytes,
        int fileCount)
    {
        public readonly ChunkedUploadKind Kind = kind;
        public readonly byte[] WirePayload = wirePayload;
        public readonly bool Compressed = compressed;
        public readonly int UncompressedBytes = uncompressedBytes;
        public readonly int FileCount = fileCount;
    }

    private sealed class InboundTransfer(
        Guid transferId,
        ICommonSession session,
        ChunkedUploadKind kind,
        bool compressed,
        int totalUncompressedBytes,
        int totalWireBytes,
        int totalChunks,
        byte[] buffer)
    {
        public readonly Guid TransferId = transferId;
        public readonly ICommonSession Session = session;
        public readonly ChunkedUploadKind Kind = kind;
        public readonly bool Compressed = compressed;
        public readonly int TotalUncompressedBytes = totalUncompressedBytes;
        public readonly int TotalWireBytes = totalWireBytes;
        public readonly int TotalChunks = totalChunks;
        public readonly byte[] Buffer = buffer;
        public int ExpectedChunkIndex;
        public int ReceivedBytes;
    }

    private sealed class OutboundTransfer(
        Guid transferId,
        CachedUploadBatch batch,
        bool isInitialSync,
        bool isLastInitialSyncBatch)
    {
        public readonly Guid TransferId = transferId;
        public readonly CachedUploadBatch Batch = batch;
        public readonly bool IsInitialSync = isInitialSync;
        public readonly bool IsLastInitialSyncBatch = isLastInitialSyncBatch;
        public bool StartSent;
        public int ChunkSize;
        public int TotalChunks;
        public int NextChunkIndex;
    }

    private sealed class PendingSync(TaskCompletionSource tcs, Guid finalTransferId)
    {
        public readonly TaskCompletionSource Tcs = tcs;
        public readonly Guid FinalTransferId = finalTransferId;
    }
}
