// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Lidgren.Network;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._Erida.Upload.Messages;

public sealed class MsgChunkedUploadChunk : NetMessage
{
    public override MsgGroups MsgGroup => MsgGroups.String;
    public override NetDeliveryMethod DeliveryMethod => NetDeliveryMethod.ReliableOrdered;
    public override int SequenceChannel => ChunkedUploadConstants.SequenceChannel;

    public Guid TransferId;
    public int ChunkIndex;
    public byte[] Data = Array.Empty<byte>();

    public override int EstimateBufferSize() => 28 + Data.Length;

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        TransferId = buffer.ReadGuid();
        ChunkIndex = buffer.ReadVariableInt32();

        var length = buffer.ReadVariableInt32();
        if (length <= 0 || length > ChunkedUploadConstants.MaxChunkSizeBytes)
            throw new InvalidOperationException($"Invalid upload chunk length: {length}");

        buffer.AssertAtLeastSize(length);
        Data = buffer.ReadBytes(length);
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        buffer.Write(TransferId);
        buffer.WriteVariableInt32(ChunkIndex);
        buffer.WriteVariableInt32(Data.Length);
        buffer.Write(Data);
    }
}
