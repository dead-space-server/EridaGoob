// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Text;
using Content.Shared._Erida.CCVar;
using Content.Shared._Erida.Upload;
using Content.Shared._Erida.Upload.Messages;
using Lidgren.Network;
using Robust.Client;
using Robust.Client.Console;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Erida.Upload;

public sealed class ClientChunkedUploadManager : IDisposable
{
    [Dependency] private readonly IBaseClient _baseClient = default!;
    [Dependency] private readonly IClientConsoleHost _consoleHost = default!;
    [Dependency] private readonly IClientNetManager _netManager = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly ILocalizationManager _loc = default!;
    [Dependency] private readonly ILogManager _logManager = default!;
    [Dependency] private readonly IPrototypeManager _prototypeManager = default!;
    [Dependency] private readonly IResourceManager _resourceManager = default!;

    private readonly MemoryContentRoot _contentRoot = new();
    private readonly Queue<OutboundTransfer> _outboundQueue = [];
    private readonly Dictionary<Guid, InboundTransfer> _inboundTransfers = [];
    private readonly HashSet<Guid> _pendingAdminUploads = [];

    private ISawmill _sawmill = default!;
    private bool _initialized;
    private bool _hasUploadedPrototypes;
    private bool _hasUploadedLoc;

    private bool _enabled;
    private int _chunkSizeBytes;
    private int _maxClientBytesPerTick;
    private float _maxFileSizeMb;
    private float _maxBatchSizeMb;
    private bool _compressionEnabled;

    public void Initialize()
    {
        if (_initialized)
            return;

        _initialized = true;
        _sawmill = _logManager.GetSawmill("erida.upload");

        _cfg.OnValueChanged(ECCVars.ChunkedUploadEnabled, v => _enabled = v, true);
        _cfg.OnValueChanged(ECCVars.ChunkedUploadChunkSizeBytes, v => _chunkSizeBytes = ChunkedUploadConstants.ClampChunkSize(v), true);
        _cfg.OnValueChanged(ECCVars.ChunkedUploadMaxClientBytesPerTick, v => _maxClientBytesPerTick = Math.Max(ChunkedUploadConstants.MinChunkSizeBytes, v), true);
        _cfg.OnValueChanged(ECCVars.ChunkedUploadMaxFileSizeMb, v => _maxFileSizeMb = v, true);
        _cfg.OnValueChanged(ECCVars.ChunkedUploadMaxBatchSizeMb, v => _maxBatchSizeMb = v, true);
        _cfg.OnValueChanged(ECCVars.ChunkedUploadCompressionEnabled, v => _compressionEnabled = v, true);

        _resourceManager.AddRoot(ChunkedUploadConstants.UploadMountPrefix, _contentRoot);
        _baseClient.RunLevelChanged += OnRunLevelChanged;

        _netManager.RegisterNetMessage<MsgChunkedUploadStart>(OnDownloadStart);
        _netManager.RegisterNetMessage<MsgChunkedUploadChunk>(OnDownloadChunk);
        _netManager.RegisterNetMessage<MsgChunkedUploadAck>(OnServerAck);
        _netManager.RegisterNetMessage<MsgChunkedUploadReset>(OnServerReset);
    }

    public void Dispose()
    {
        if (_initialized)
            _baseClient.RunLevelChanged -= OnRunLevelChanged;

        _outboundQueue.Clear();
        _inboundTransfers.Clear();
        _pendingAdminUploads.Clear();
        _contentRoot.Dispose();
    }

    public void Update()
    {
        PumpOutboundQueue();
    }

    #region Public Upload API

    public bool TryQueueUpload(
        ChunkedUploadKind kind,
        IReadOnlyList<ChunkedUploadFile> files,
        out string message)
    {
        if (!_enabled)
        {
            message = Loc.GetString("erida-upload-disabled");
            return false;
        }

        if (_netManager.ServerChannel is not { IsConnected: true })
        {
            message = Loc.GetString("erida-upload-not-connected");
            return false;
        }

        if (files.Count == 0)
        {
            message = Loc.GetString("erida-upload-no-files");
            return false;
        }

        long totalBytes = 0;
        foreach (var file in files)
        {
            if (!ChunkedUploadConstants.IsValidRelativeUploadPath(file.RelativePath))
            {
                message = Loc.GetString("erida-upload-invalid-path", ("path", file.RelativePath));
                return false;
            }

            if (ChunkedUploadConstants.ExceedsLimitMb(file.Data.Length, _maxFileSizeMb))
            {
                message = Loc.GetString(
                    "erida-upload-file-too-big",
                    ("filename", file.RelativePath),
                    ("sizeLimit", _maxFileSizeMb));
                return false;
            }

            totalBytes += file.Data.Length;
        }

        if (ChunkedUploadConstants.ExceedsLimitMb(totalBytes, _maxBatchSizeMb))
        {
            message = Loc.GetString("erida-upload-batch-too-big", ("limit", _maxBatchSizeMb));
            return false;
        }

        EncodedUploadBatch encoded;
        try
        {
            encoded = ChunkedUploadCodec.Encode(kind, files, _compressionEnabled);
        }
        catch (Exception e)
        {
            message = e.Message;
            return false;
        }

        var maxBatchBytes = ChunkedUploadConstants.GetMaxUncompressedBytes(_maxBatchSizeMb);
        if (encoded.UncompressedBytes > maxBatchBytes || encoded.WirePayload.Length > maxBatchBytes + 1024)
        {
            message = Loc.GetString("erida-upload-batch-too-big", ("limit", _maxBatchSizeMb));
            return false;
        }

        var transferId = Guid.NewGuid();
        var transfer = new OutboundTransfer(
            transferId,
            kind,
            encoded.WirePayload,
            encoded.Compressed,
            encoded.UncompressedBytes,
            encoded.FileCount);

        _pendingAdminUploads.Add(transferId);
        _outboundQueue.Enqueue(transfer);

        var chunks = (encoded.WirePayload.Length + _chunkSizeBytes - 1) / _chunkSizeBytes;
        message = Loc.GetString(
            "erida-upload-queued",
            ("count", files.Count),
            ("chunks", chunks));
        return true;
    }

    #endregion

    #region Outbound Paced Sender

    private void PumpOutboundQueue()
    {
        if (_outboundQueue.Count == 0)
            return;

        if (_netManager.ServerChannel is not { IsConnected: true } channel)
        {
            _outboundQueue.Clear();
            _pendingAdminUploads.Clear();
            return;
        }

        var budget = _maxClientBytesPerTick;
        var chunkSize = _chunkSizeBytes;

        while (_outboundQueue.Count > 0 && budget > 0)
        {
            if (!channel.CanSendImmediately(NetDeliveryMethod.ReliableOrdered, ChunkedUploadConstants.SequenceChannel))
                break;

            var transfer = _outboundQueue.Peek();

            if (!transfer.StartSent)
            {
                var totalChunks = (transfer.WirePayload.Length + chunkSize - 1) / chunkSize;
                transfer.ChunkSize = chunkSize;
                transfer.TotalChunks = totalChunks;
                transfer.StartSent = true;

                _netManager.ClientSendMessage(new MsgChunkedUploadStart
                {
                    TransferId = transfer.TransferId,
                    Kind = transfer.Kind,
                    Compressed = transfer.Compressed,
                    TotalUncompressedBytes = transfer.UncompressedBytes,
                    TotalWireBytes = transfer.WirePayload.Length,
                    TotalChunks = totalChunks,
                    FileCount = transfer.FileCount,
                });
            }

            if (!channel.CanSendImmediately(NetDeliveryMethod.ReliableOrdered, ChunkedUploadConstants.SequenceChannel))
                break;

            var offset = transfer.NextChunkIndex * transfer.ChunkSize;
            var remaining = transfer.WirePayload.Length - offset;
            var sliceLen = Math.Min(transfer.ChunkSize, remaining);
            var slice = new byte[sliceLen];
            Array.Copy(transfer.WirePayload, offset, slice, 0, sliceLen);

            _netManager.ClientSendMessage(new MsgChunkedUploadChunk
            {
                TransferId = transfer.TransferId,
                ChunkIndex = transfer.NextChunkIndex,
                Data = slice,
            });

            transfer.NextChunkIndex++;
            budget -= sliceLen;

            if (transfer.NextChunkIndex >= transfer.TotalChunks)
                _outboundQueue.Dequeue();
        }
    }

    #endregion

    #region Inbound Download & Lifecycle

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs e)
    {
        if (e.OldLevel is not (ClientRunLevel.InGame or ClientRunLevel.Connected))
            return;

        if (e.NewLevel is ClientRunLevel.InGame or ClientRunLevel.Connected)
            return;

        _contentRoot.Clear();
        _outboundQueue.Clear();
        _inboundTransfers.Clear();
        _pendingAdminUploads.Clear();

        if (_hasUploadedPrototypes)
        {
            _hasUploadedPrototypes = false;
            _hasUploadedLoc = false;
            _prototypeManager.Reset();
        }
        else if (_hasUploadedLoc)
        {
            _hasUploadedLoc = false;
            _loc.ReloadLocalizations();
        }
    }

    private void OnServerReset(MsgChunkedUploadReset msg)
    {
        _contentRoot.Clear();
        _inboundTransfers.Clear();
        _hasUploadedPrototypes = false;
        _hasUploadedLoc = false;
        _prototypeManager.Reset();
        _sawmill.Info("Cleared uploaded content on server round reset.");
    }

    private void OnServerAck(MsgChunkedUploadAck msg)
    {
        if (!_pendingAdminUploads.Remove(msg.TransferId))
            return;

        if (msg.Success)
        {
            _sawmill.Info(msg.Message);
            _consoleHost.WriteLine(null, msg.Message);
        }
        else
        {
            if (_outboundQueue.Count > 0 && _outboundQueue.Peek().TransferId == msg.TransferId)
                _outboundQueue.Dequeue();

            _sawmill.Info($"Upload rejected by server: {msg.Message}");
            var formatted = new FormattedMessage();
            formatted.PushColor(Color.Red);
            formatted.AddText(Loc.GetString("erida-upload-server-rejected", ("reason", msg.Message)));
            formatted.Pop();
            _consoleHost.WriteLine(null, formatted);
        }
    }

    private void OnDownloadStart(MsgChunkedUploadStart msg)
    {
        if (!ChunkedUploadConstants.IsValidKind(msg.Kind)
            || msg.TotalWireBytes <= 0
            || msg.TotalWireBytes > ChunkedUploadConstants.HardMaxUncompressedBatchBytes + 1024
            || msg.TotalChunks <= 0)
        {
            if (msg.IsLastInitialSyncBatch)
                SendClientAck(msg.TransferId, true, false, "Invalid download header.");
            return;
        }

        _inboundTransfers[msg.TransferId] = new InboundTransfer(
            msg.TransferId,
            msg.Kind,
            msg.Compressed,
            msg.TotalWireBytes,
            msg.TotalChunks,
            msg.IsLastInitialSyncBatch,
            new byte[msg.TotalWireBytes]);
    }

    private void OnDownloadChunk(MsgChunkedUploadChunk msg)
    {
        if (!_inboundTransfers.TryGetValue(msg.TransferId, out var transfer))
            return;

        if (msg.ChunkIndex != transfer.ExpectedChunkIndex
            || transfer.ReceivedBytes + msg.Data.Length > transfer.TotalWireBytes)
        {
            _sawmill.Error($"Corrupted download chunk for transfer {msg.TransferId}.");
            _inboundTransfers.Remove(msg.TransferId);
            SendClientAck(transfer, false, "Corrupted download chunk.");
            return;
        }

        Array.Copy(msg.Data, 0, transfer.Buffer, transfer.ReceivedBytes, msg.Data.Length);
        transfer.ReceivedBytes += msg.Data.Length;
        transfer.ExpectedChunkIndex++;

        if (transfer.ExpectedChunkIndex < transfer.TotalChunks)
            return;

        _inboundTransfers.Remove(msg.TransferId);

        if (transfer.ReceivedBytes != transfer.TotalWireBytes)
        {
            _sawmill.Error($"Incomplete download transfer {msg.TransferId}.");
            SendClientAck(transfer, false, "Incomplete download transfer.");
            return;
        }

        ApplyDownloadBatch(transfer);
    }

    private void ApplyDownloadBatch(InboundTransfer transfer)
    {
        List<ChunkedUploadFile> files;
        try
        {
            var maxBytes = ChunkedUploadConstants.HardMaxUncompressedBatchBytes;
            files = ChunkedUploadCodec.Decode(transfer.Buffer, transfer.Compressed, transfer.Kind, maxBytes);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to decode downloaded {transfer.Kind} batch: {e}");
            SendClientAck(transfer, false, e.Message);
            return;
        }

        try
        {
            if (transfer.Kind == ChunkedUploadKind.Resource)
            {
                var anyLoc = false;
                foreach (var file in files)
                {
                    _contentRoot.AddOrUpdateFile(file.RelativePath, file.Data);
                    if (file.RelativePath.Extension.Equals("ftl", StringComparison.OrdinalIgnoreCase))
                        anyLoc = true;
                }

                if (anyLoc)
                {
                    _hasUploadedLoc = true;
                    _loc.ReloadLocalizations();
                }
            }
            else
            {
                Dictionary<Type, HashSet<string>> changed = [];
                foreach (var file in files)
                {
                    var yaml = Encoding.UTF8.GetString(file.Data);
                    if (yaml.Length > 0 && yaml[0] == '\uFEFF')
                        yaml = yaml[1..];
                    _prototypeManager.LoadString(yaml, overwrite: true, changed: changed);
                }

                _prototypeManager.ReloadPrototypes(changed);
                _loc.ReloadLocalizations();
                _hasUploadedPrototypes = true;
            }

            SendClientAck(transfer, true, string.Empty);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to apply downloaded {transfer.Kind} batch: {e}");
            SendClientAck(transfer, false, e.Message);
        }
    }

    private void SendClientAck(InboundTransfer transfer, bool success, string message)
    {
        SendClientAck(transfer.TransferId, transfer.IsLastInitialSyncBatch, success, message);
    }

    private void SendClientAck(Guid transferId, bool initialSyncComplete, bool success, string message)
    {
        if (_netManager.ServerChannel is not { IsConnected: true })
            return;

        _netManager.ClientSendMessage(new MsgChunkedUploadAck
        {
            TransferId = transferId,
            Success = success,
            InitialSyncComplete = initialSyncComplete,
            Message = message,
        });
    }

    #endregion

    private sealed class OutboundTransfer(
        Guid transferId,
        ChunkedUploadKind kind,
        byte[] wirePayload,
        bool compressed,
        int uncompressedBytes,
        int fileCount)
    {
        public readonly Guid TransferId = transferId;
        public readonly ChunkedUploadKind Kind = kind;
        public readonly byte[] WirePayload = wirePayload;
        public readonly bool Compressed = compressed;
        public readonly int UncompressedBytes = uncompressedBytes;
        public readonly int FileCount = fileCount;
        public bool StartSent;
        public int ChunkSize;
        public int TotalChunks;
        public int NextChunkIndex;
    }

    private sealed class InboundTransfer(
        Guid transferId,
        ChunkedUploadKind kind,
        bool compressed,
        int totalWireBytes,
        int totalChunks,
        bool isLastInitialSyncBatch,
        byte[] buffer)
    {
        public readonly Guid TransferId = transferId;
        public readonly ChunkedUploadKind Kind = kind;
        public readonly bool Compressed = compressed;
        public readonly int TotalWireBytes = totalWireBytes;
        public readonly int TotalChunks = totalChunks;
        public readonly bool IsLastInitialSyncBatch = isLastInitialSyncBatch;
        public readonly byte[] Buffer = buffer;
        public int ExpectedChunkIndex;
        public int ReceivedBytes;
    }
}
