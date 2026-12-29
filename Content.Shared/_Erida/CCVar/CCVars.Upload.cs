// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Shared._Erida.CCVar;

public sealed partial class ECCVars
{
    /// <summary>
    /// Master switch for the chunked prototype and resource upload system.
    /// </summary>
    public static readonly CVarDef<bool> ChunkedUploadEnabled =
        CVarDef.Create("erida.upload.enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Payload size in bytes for each network chunk (clamped to 1024..65536).
    /// </summary>
    public static readonly CVarDef<int> ChunkedUploadChunkSizeBytes =
        CVarDef.Create("erida.upload.chunk_size_bytes", 4096, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Total outbound upload bytes the server may send across all clients in a single tick (0 disables the limit).
    /// </summary>
    public static readonly CVarDef<int> ChunkedUploadMaxBytesPerTick =
        CVarDef.Create("erida.upload.max_bytes_per_tick", 0, CVar.SERVERONLY | CVar.ARCHIVE);

    /// <summary>
    /// Maximum upload bytes a client sends to the server per tick.
    /// </summary>
    public static readonly CVarDef<int> ChunkedUploadMaxClientBytesPerTick =
        CVarDef.Create("erida.upload.max_client_bytes_per_tick", 4096, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Maximum bytes sent by the server to each client per tick (0 disables the limit).
    /// </summary>
    public static readonly CVarDef<int> ChunkedUploadMaxDownloadBytesPerTick =
        CVarDef.Create("erida.upload.max_download_bytes_per_tick", 0, CVar.SERVERONLY | CVar.ARCHIVE);

    /// <summary>
    /// Maximum number of clients receiving chunks per tick (0 disables the limit).
    /// </summary>
    public static readonly CVarDef<int> ChunkedUploadMaxConcurrentClients =
        CVarDef.Create("erida.upload.max_concurrent_clients", 0, CVar.SERVERONLY | CVar.ARCHIVE);

    /// <summary>
    /// Maximum uncompressed size in megabytes for a single uploaded file (0 or negative disables).
    /// </summary>
    public static readonly CVarDef<float> ChunkedUploadMaxFileSizeMb =
        CVarDef.Create("erida.upload.max_file_size_mb", 3f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Maximum uncompressed size in megabytes for an entire upload batch (0 or negative disables).
    /// </summary>
    public static readonly CVarDef<float> ChunkedUploadMaxBatchSizeMb =
        CVarDef.Create("erida.upload.max_batch_size_mb", 32f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Whether compressible text/YAML batches are compressed with DeflateStream before chunking.
    /// </summary>
    public static readonly CVarDef<bool> ChunkedUploadCompressionEnabled =
        CVarDef.Create("erida.upload.compression_enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Whether uploaded YAML prototypes are validated on the server before broadcasting to clients.
    /// </summary>
    public static readonly CVarDef<bool> ChunkedUploadValidatePrototypes =
        CVarDef.Create("erida.upload.validate_prototypes", true, CVar.SERVERONLY);

    /// <summary>
    /// Whether uploaded resources and prototypes are cleared on round restart.
    /// </summary>
    public static readonly CVarDef<bool> ChunkedUploadClearOnRoundRestart =
        CVarDef.Create("erida.upload.clear_on_round_restart", false, CVar.SERVERONLY);
}
