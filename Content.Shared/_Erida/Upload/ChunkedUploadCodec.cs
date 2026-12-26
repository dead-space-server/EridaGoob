// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Robust.Shared.Utility;

namespace Content.Shared._Erida.Upload;

public readonly record struct ChunkedUploadFile(ResPath RelativePath, byte[] Data);

public readonly record struct EncodedUploadBatch(
    byte[] WirePayload,
    bool Compressed,
    int UncompressedBytes,
    int FileCount);

public static class ChunkedUploadCodec
{
    private const int CopyBufferSize = 8192;

    public static EncodedUploadBatch Encode(
        ChunkedUploadKind kind,
        IReadOnlyList<ChunkedUploadFile> files,
        bool allowCompression)
    {
        if (!ChunkedUploadConstants.IsValidKind(kind))
            throw new InvalidDataException($"Unsupported upload kind: {kind}");

        if (files.Count == 0)
            throw new InvalidDataException("Upload batch contains no files.");

        if (files.Count > ChunkedUploadConstants.MaxFilesPerBatch)
            throw new InvalidDataException($"Upload batch exceeds maximum file count ({ChunkedUploadConstants.MaxFilesPerBatch}).");

        var raw = SerializeRaw(kind, files);
        var shouldCompress = allowCompression && ShouldCompress(kind, files);

        if (!shouldCompress)
            return new EncodedUploadBatch(raw, false, raw.Length, files.Count);

        var compressed = CompressDeflate(raw);
        if (compressed.Length < raw.Length)
            return new EncodedUploadBatch(compressed, true, raw.Length, files.Count);

        return new EncodedUploadBatch(raw, false, raw.Length, files.Count);
    }

    public static List<ChunkedUploadFile> Decode(
        byte[] wirePayload,
        bool compressed,
        ChunkedUploadKind expectedKind,
        int maxUncompressedBytes)
    {
        if (!ChunkedUploadConstants.IsValidKind(expectedKind))
            throw new InvalidDataException($"Unsupported upload kind: {expectedKind}");

        var raw = compressed
            ? DecompressDeflate(wirePayload, maxUncompressedBytes)
            : wirePayload;

        if (raw.Length > maxUncompressedBytes)
            throw new InvalidDataException($"Decompressed upload payload ({raw.Length} B) exceeds limit ({maxUncompressedBytes} B).");

        return DeserializeRaw(raw, expectedKind);
    }

    private static bool ShouldCompress(ChunkedUploadKind kind, IReadOnlyList<ChunkedUploadFile> files)
    {
        if (kind == ChunkedUploadKind.Prototype)
            return true;

        foreach (var file in files)
        {
            if (!ChunkedUploadConstants.IsPreCompressedExtension(file.RelativePath.Extension))
                return true;
        }

        return false;
    }

    private static byte[] SerializeRaw(ChunkedUploadKind kind, IReadOnlyList<ChunkedUploadFile> files)
    {
        using var ms = new MemoryStream();

        ms.WriteByte(ChunkedUploadConstants.WireFormatVersion);
        ms.WriteByte((byte)kind);
        WriteInt32LittleEndian(ms, files.Count);

        foreach (var file in files)
        {
            if (!ChunkedUploadConstants.IsValidRelativeUploadPath(file.RelativePath))
                throw new InvalidDataException($"Invalid relative upload path: {file.RelativePath}");

            var pathBytes = Encoding.UTF8.GetBytes(file.RelativePath.CanonPath);
            if (pathBytes.Length > ChunkedUploadConstants.MaxPathByteLength)
                throw new InvalidDataException($"Upload path too long: {file.RelativePath}");

            WriteInt32LittleEndian(ms, pathBytes.Length);
            ms.Write(pathBytes, 0, pathBytes.Length);
            WriteInt32LittleEndian(ms, file.Data.Length);
            ms.Write(file.Data, 0, file.Data.Length);
        }

        return ms.ToArray();
    }

    private static void WriteInt32LittleEndian(Stream stream, int value)
    {
        stream.WriteByte((byte)value);
        stream.WriteByte((byte)(value >> 8));
        stream.WriteByte((byte)(value >> 16));
        stream.WriteByte((byte)(value >> 24));
    }

    private static List<ChunkedUploadFile> DeserializeRaw(byte[] raw, ChunkedUploadKind expectedKind)
    {
        using var ms = new MemoryStream(raw, writable: false);
        using var reader = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);

        if (ms.Length < 6)
            throw new InvalidDataException("Upload payload is truncated.");

        var version = reader.ReadByte();
        if (version != ChunkedUploadConstants.WireFormatVersion)
            throw new InvalidDataException($"Unsupported upload wire format version: {version}");

        var kind = (ChunkedUploadKind)reader.ReadByte();
        if (kind != expectedKind)
            throw new InvalidDataException($"Upload kind mismatch: expected {expectedKind}, got {kind}.");

        var fileCount = reader.ReadInt32();
        if (fileCount <= 0 || fileCount > ChunkedUploadConstants.MaxFilesPerBatch)
            throw new InvalidDataException($"Invalid upload file count: {fileCount}");

        var result = new List<ChunkedUploadFile>(fileCount);
        for (var i = 0; i < fileCount; i++)
        {
            var pathLen = reader.ReadInt32();
            if (pathLen <= 0 || pathLen > ChunkedUploadConstants.MaxPathByteLength || ms.Length - ms.Position < pathLen + 4)
                throw new InvalidDataException("Invalid or truncated upload file path length.");

            var pathBytes = reader.ReadBytes(pathLen);
            var pathStr = Encoding.UTF8.GetString(pathBytes);
            if (!ResPath.IsValidPath(pathStr))
                throw new InvalidDataException($"Rejected unsafe upload path: {pathStr}");

            var path = new ResPath(pathStr);

            if (!ChunkedUploadConstants.IsValidRelativeUploadPath(path))
                throw new InvalidDataException($"Rejected unsafe upload path: {pathStr}");

            var dataLen = reader.ReadInt32();
            if (dataLen < 0 || ms.Length - ms.Position < dataLen)
                throw new InvalidDataException($"Invalid or truncated upload data length for {pathStr}.");

            var data = reader.ReadBytes(dataLen);
            result.Add(new ChunkedUploadFile(path, data));
        }

        if (ms.Position != ms.Length)
            throw new InvalidDataException("Upload payload has unexpected trailing bytes.");

        return result;
    }

    private static byte[] CompressDeflate(byte[] raw)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            deflate.Write(raw, 0, raw.Length);
        }

        return output.ToArray();
    }

    private static byte[] DecompressDeflate(byte[] compressed, int maxUncompressedBytes)
    {
        using var input = new MemoryStream(compressed, writable: false);
        using var deflate = new DeflateStream(input, CompressionMode.Decompress, leaveOpen: false);
        using var output = new MemoryStream();

        var buffer = new byte[CopyBufferSize];
        long totalRead = 0;

        while (true)
        {
            var read = deflate.Read(buffer, 0, buffer.Length);
            if (read <= 0)
                break;

            totalRead += read;
            if (totalRead > maxUncompressedBytes)
                throw new InvalidDataException($"Decompressed upload exceeded maximum allowed size ({maxUncompressedBytes} B).");

            output.Write(buffer, 0, read);
        }

        return output.ToArray();
    }
}
