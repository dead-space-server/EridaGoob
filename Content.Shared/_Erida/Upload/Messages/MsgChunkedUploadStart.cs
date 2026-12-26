// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Lidgren.Network;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._Erida.Upload.Messages;

public sealed class MsgChunkedUploadStart : NetMessage
{
    public override MsgGroups MsgGroup => MsgGroups.String;
    public override NetDeliveryMethod DeliveryMethod => NetDeliveryMethod.ReliableOrdered;
    public override int SequenceChannel => ChunkedUploadConstants.SequenceChannel;

    public Guid TransferId;
    public ChunkedUploadKind Kind;
    public bool Compressed;
    public int TotalUncompressedBytes;
    public int TotalWireBytes;
    public int TotalChunks;
    public int FileCount;
    public bool IsInitialSync;
    public bool IsLastInitialSyncBatch;

    public override int EstimateBufferSize() => 48;

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        TransferId = buffer.ReadGuid();
        Kind = (ChunkedUploadKind)buffer.ReadByte();
        Compressed = buffer.ReadBoolean();
        IsInitialSync = buffer.ReadBoolean();
        IsLastInitialSyncBatch = buffer.ReadBoolean();
        buffer.ReadPadBits();
        TotalUncompressedBytes = buffer.ReadVariableInt32();
        TotalWireBytes = buffer.ReadVariableInt32();
        TotalChunks = buffer.ReadVariableInt32();
        FileCount = buffer.ReadVariableInt32();
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        buffer.Write(TransferId);
        buffer.Write((byte)Kind);
        buffer.Write(Compressed);
        buffer.Write(IsInitialSync);
        buffer.Write(IsLastInitialSyncBatch);
        buffer.WritePadBits();
        buffer.WriteVariableInt32(TotalUncompressedBytes);
        buffer.WriteVariableInt32(TotalWireBytes);
        buffer.WriteVariableInt32(TotalChunks);
        buffer.WriteVariableInt32(FileCount);
    }
}
