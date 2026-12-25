// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Content.Shared._Erida.Upload;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Utility;

namespace Content.Client._Erida.Upload.Commands;

public sealed class UploadResFolderCommand : IConsoleCommand
{
    [Dependency] private readonly ClientChunkedUploadManager _uploadManager = default!;
    [Dependency] private readonly IResourceManager _resourceManager = default!;

    public string Command => "uploadresfolder";
    public string Description => Loc.GetString("cmd-uploadresfolder-desc");
    public string Help => Loc.GetString("cmd-uploadresfolder-help");

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("cmd-uploadresfolder-wrong-args"));
            shell.WriteLine(Help);
            return;
        }

        var sanitized = args[0].Replace('\\', '/').TrimEnd('/');
        var relativeArg = new ResPath(sanitized).ToRelativePath();
        if (!ChunkedUploadConstants.IsValidRelativeUploadPath(relativeArg))
        {
            shell.WriteError(Loc.GetString("erida-upload-invalid-path", ("path", args[0])));
            return;
        }

        var folderPath = ChunkedUploadConstants.BaseResourceFolderPath / relativeArg;
        if (!_resourceManager.UserData.Exists(folderPath))
        {
            shell.WriteError(Loc.GetString("erida-upload-folder-not-found", ("folder", folderPath)));
            return;
        }

        try
        {
            var found = new List<ResPath>(_resourceManager.UserData.Find($"{folderPath.ToRelativePath()}/").files);
            found.Sort((a, b) => string.Compare(a.CanonPath, b.CanonPath, StringComparison.Ordinal));

            if (found.Count == 0)
            {
                shell.WriteError(Loc.GetString("erida-upload-no-files"));
                return;
            }

            var files = new List<ChunkedUploadFile>(found.Count);
            foreach (var filepath in found)
            {
                using var stream = _resourceManager.UserData.OpenRead(filepath);
                var data = stream.CopyToArray();
                var rel = filepath.RelativeTo(ChunkedUploadConstants.BaseResourceFolderPath);
                files.Add(new ChunkedUploadFile(rel, data));
            }

            if (_uploadManager.TryQueueUpload(ChunkedUploadKind.Resource, files, out var message))
                shell.WriteLine(message);
            else
                shell.WriteError(message);
        }
        catch (Exception e)
        {
            shell.WriteError(e.Message);
        }
    }
}
