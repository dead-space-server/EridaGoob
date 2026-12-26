// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Robust.Shared.Utility;

namespace Content.Shared._Erida.Upload;

public enum ChunkedUploadKind : byte
{
    Resource = 0,
    Prototype = 1,
}

public static class ChunkedUploadConstants
{
    /// <summary>
    /// Dedicated Lidgren sequence channel for chunked upload packets (engine reserves >= 16).
    /// Avoids head-of-line blocking on gameplay/chat channel 0.
    /// </summary>
    public const int SequenceChannel = 5;

    public const byte WireFormatVersion = 1;
    public const int MinChunkSizeBytes = 1024;
    public const int MaxChunkSizeBytes = 65536;
    public const int MaxFilesPerBatch = 4096;
    public const int MaxPathByteLength = 1024;
    public const int HardMaxUncompressedBatchBytes = 128 * 1024 * 1024;
    public const double BytesToMegabytes = 0.000001d;

    public static readonly ResPath UploadMountPrefix = ResPath.Root / "Uploaded";
    public static readonly ResPath BaseResourceFolderPath = new("/UploadFolder");
    public static readonly ResPath BasePrototypeFolderPath = new("/UploadPrototypes");

    public static readonly string[] DeprecatedEngineUploadCommands =
    [
        "loadprototype",
        "uploadfile",
        "uploadfolder",
    ];

    private static readonly HashSet<string> DeprecatedEngineUploadCommandSet = new(DeprecatedEngineUploadCommands, StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> PreCompressedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "png",
        "ogg",
        "webp",
        "jpg",
        "jpeg",
        "mp3",
        "zip",
        "gz",
        "br",
        "zst",
        "flac",
        "opus",
    };

    public static int ClampChunkSize(int value)
    {
        return Math.Clamp(value, MinChunkSizeBytes, MaxChunkSizeBytes);
    }

    public static bool IsDeprecatedEngineUploadCommand(string command)
    {
        return DeprecatedEngineUploadCommandSet.Contains(command);
    }

    public static bool IsPreCompressedExtension(string extension)
    {
        return PreCompressedExtensions.Contains(extension);
    }

    public static bool IsPrototypeExtension(string extension)
    {
        return extension.Equals("yml", StringComparison.OrdinalIgnoreCase)
            || extension.Equals("yaml", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsValidRelativeUploadPath(ResPath path)
    {
        if (path.IsRooted)
            return false;

        var canon = path.CanonPath;
        if (string.IsNullOrWhiteSpace(canon)
            || canon == "."
            || canon.Contains('\0')
            || !ResPath.IsValidPath(canon))
            return false;

        var segments = canon.Split(ResPath.Separator);
        foreach (var segment in segments)
        {
            if (segment == ".." || segment == "." || segment.Length == 0)
                return false;
        }

        return true;
    }

    public static bool IsValidKind(ChunkedUploadKind kind)
    {
        return kind is ChunkedUploadKind.Resource or ChunkedUploadKind.Prototype;
    }

    public static bool ExceedsLimitMb(long bytes, float limitMb)
    {
        return limitMb > 0f && bytes * BytesToMegabytes > limitMb;
    }

    public static int GetMaxUncompressedBytes(float limitMb)
    {
        if (limitMb <= 0f)
            return HardMaxUncompressedBatchBytes;

        var computed = (long)(limitMb / BytesToMegabytes);
        if (computed <= 0 || computed > HardMaxUncompressedBatchBytes)
            return HardMaxUncompressedBatchBytes;

        return (int)computed;
    }
}
