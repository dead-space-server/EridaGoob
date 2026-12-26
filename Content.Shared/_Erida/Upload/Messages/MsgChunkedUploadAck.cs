// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Lidgren.Network;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._Erida.Upload.Messages;

public sealed class MsgChunkedUploadAck : NetMessage
{
    public override MsgGroups MsgGroup => MsgGroups.String;
    public override NetDeliveryMethod DeliveryMethod => NetDeliveryMethod.ReliableOrdered;
    public override int SequenceChannel => ChunkedUploadConstants.SequenceChannel;

    public Guid TransferId;
    public bool Success;
    public bool InitialSyncComplete;
    public string Message = string.Empty;

    public override int EstimateBufferSize() => 32 + Message.Length;

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        TransferId = buffer.ReadGuid();
        Success = buffer.ReadBoolean();
        InitialSyncComplete = buffer.ReadBoolean();
        buffer.ReadPadBits();
        Message = buffer.ReadString();
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        buffer.Write(TransferId);
        buffer.Write(Success);
        buffer.Write(InitialSyncComplete);
        buffer.WritePadBits();
        buffer.Write(Message);
    }
}
