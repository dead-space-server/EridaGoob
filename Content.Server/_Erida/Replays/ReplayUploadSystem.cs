// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared._Erida.CCVar;
using Content.Shared.CCVar;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Replays;
using Robust.Shared.Utility;

namespace Content.Server._Erida.Replays;

/// <summary>
/// Moves finished replays from the replay directory to an S3 bucket, so they do not pile up on the host.
/// </summary>
/// <remarks>
/// The directory is rescanned periodically, so a failed upload is retried and replays left over
/// from a previous run are picked up too. Old replays are expected to be removed by a bucket lifetime rule.
/// </remarks>
public sealed class ReplayUploadSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ILogManager _logManager = default!;
    [Dependency] private IReplayRecordingManager _replays = default!;
    [Dependency] private IResourceManager _resource = default!;

    private static readonly TimeSpan ScanInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MinFileAge = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan FinishedScanDelay = MinFileAge + TimeSpan.FromSeconds(10);
    private static readonly Regex RoundFileName = new(@"round_(\d+)\.zip$", RegexOptions.Compiled);

    private readonly CancellationTokenSource _cancel = new();
    private readonly SemaphoreSlim _scanLock = new(1, 1);

    private ISawmill _sawmill = default!;

    public override void Initialize()
    {
        base.Initialize();

        _sawmill = _logManager.GetSawmill("erida.replays");
        _replays.RecordingFinished += OnRecordingFinished;

        // Not driven by Update: the simulation is paused while the server is empty, which is often right after a round.
        _ = Task.Run(() => ScanLoop(_cancel.Token));
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _replays.RecordingFinished -= OnRecordingFinished;
        _cancel.Cancel();
    }

    private void OnRecordingFinished(ReplayRecordingFinished args)
    {
        // Waits out MinFileAge: the replay was written just now, and GameTicker moves it in its own handler.
        var cancel = _cancel.Token;
        _ = Task.Run(async () =>
        {
            await Task.Delay(FinishedScanDelay, cancel);
            await Scan(cancel);
        }, cancel);
    }

    private async Task ScanLoop(CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            await Scan(cancel);
            await Task.Delay(ScanInterval, cancel);
        }
    }

    private async Task Scan(CancellationToken cancel)
    {
        if (!_scanLock.Wait(0))
            return;

        try
        {
            if (!_cfg.GetCVar(ECCVars.ReplayUploadEnabled)
                || GetUserDataPath(_cfg.GetCVar(CVars.ReplayDirectory)) is not { } directory
                || !TryCreateUploader(out var uploader))
                return;

            await UploadAll(uploader, directory, cancel);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Nothing awaits the scan, so an exception that escapes it is lost unlogged.
            _sawmill.Error($"Replay scan failed: {e.Message}");
        }
        finally
        {
            _scanLock.Release();
        }
    }

    private async Task UploadAll(S3Uploader uploader, string directory, CancellationToken cancel)
    {
        if (!Directory.Exists(directory))
            return;

        foreach (var path in Directory.EnumerateFiles(directory, "*.zip", SearchOption.AllDirectories))
        {
            // A round can start while a long scan is still uploading.
            if (GetRecordingDir(directory) is { } recordingDir && IsInside(recordingDir, path))
            {
                if (recordingDir == directory)
                    return;

                continue;
            }

            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < MinFileAge)
                continue;

            var key = GetObjectKey(directory, path);
            try
            {
                await uploader.UploadAsync(path, key, cancel);
                File.Delete(path);
                _sawmill.Info($"Uploaded replay {key}");
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                // The file stays for the next scan. Only a problem with this file moves on to the next one:
                // an S3 error is about the endpoint, region, bucket or keys, and the rest would fail the same way.
                _sawmill.Error($"Failed to upload replay {key}: {e.Message}");
                if (e is not (IOException or UnauthorizedAccessException))
                    return;
            }
        }
    }

    private bool TryCreateUploader(out S3Uploader uploader)
    {
        uploader = default!;
        var endpoint = _cfg.GetCVar(ECCVars.ReplayUploadEndpoint);
        var bucket = _cfg.GetCVar(ECCVars.ReplayUploadBucket);
        var accessKey = _cfg.GetCVar(ECCVars.ReplayUploadAccessKey);
        var secretKey = _cfg.GetCVar(ECCVars.ReplayUploadSecretKey);

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var endpointUri)
            || string.IsNullOrEmpty(bucket)
            || string.IsNullOrEmpty(accessKey)
            || string.IsNullOrEmpty(secretKey))
        {
            _sawmill.Warning("Replay upload is enabled but the endpoint, bucket or keys are not set");
            return false;
        }

        uploader = new S3Uploader(endpointUri, _cfg.GetCVar(ECCVars.ReplayUploadRegion), bucket, accessKey, secretKey);
        return true;
    }

    /// <summary>
    /// Stores round replays as round_N.zip whatever replay.auto_record_name is,
    /// so the Discord bot can build a link from the round number alone.
    /// </summary>
    private static string GetObjectKey(string directory, string path)
    {
        if (RoundFileName.Match(Path.GetFileName(path)) is { Success: true } match)
            return $"round_{match.Groups[1].Value}.zip";

        return Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/');
    }

    /// <summary>
    /// The directory the replay being recorded is written into, or null if nothing is recorded.
    /// </summary>
    /// <remarks>
    /// The recording manager puts the record path under replay.directory, so a relative temp dir
    /// lives inside <paramref name="directory"/>. Without a temp dir it writes there directly.
    /// </remarks>
    private string? GetRecordingDir(string directory)
    {
        if (!_replays.IsRecording)
            return null;

        var tempDir = _cfg.GetCVar(CCVars.ReplayAutoRecordTempDir);
        if (string.IsNullOrEmpty(tempDir))
            return directory;

        var replayDir = new ResPath(_cfg.GetCVar(CVars.ReplayDirectory)).ToRootedPath();
        return GetUserDataPath((replayDir / tempDir).ToString()) ?? directory;
    }

    private static bool IsInside(string directory, string path)
    {
        var relative = Path.GetRelativePath(directory, path);
        return relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar) && !Path.IsPathRooted(relative);
    }

    private string? GetUserDataPath(string path)
    {
        if (_resource.UserData.RootDir is not { } root)
            return null;

        return Path.GetFullPath(Path.Combine(root, path.TrimStart('/')));
    }
}
