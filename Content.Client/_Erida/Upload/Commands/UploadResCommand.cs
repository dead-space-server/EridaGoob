// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using Content.Shared._Erida.Upload;
using Robust.Client.UserInterface;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Utility;

namespace Content.Client._Erida.Upload.Commands;

public sealed class UploadResCommand : IConsoleCommand
{
    [Dependency] private readonly ClientChunkedUploadManager _uploadManager = default!;
    [Dependency] private readonly IFileDialogManager _dialog = default!;

    public string Command => "uploadres";
    public string Description => Loc.GetString("cmd-uploadres-desc");
    public string Help => Loc.GetString("cmd-uploadres-help");

    public async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("cmd-uploadres-wrong-args"));
            shell.WriteLine(Help);
            return;
        }

        var sanitized = args[0].Replace('\\', '/');
        var path = new ResPath(sanitized).ToRelativePath();
        if (!ChunkedUploadConstants.IsValidRelativeUploadPath(path))
        {
            shell.WriteError(Loc.GetString("erida-upload-invalid-path", ("path", args[0])));
            return;
        }

        try
        {
            var filters = string.IsNullOrEmpty(path.Extension)
                ? null
                : new FileDialogFilters(new FileDialogFilters.Group(path.Extension));

            await using var file = await _dialog.OpenFile(filters, FileAccess.Read);
            if (file == null)
            {
                shell.WriteError(Loc.GetString("erida-upload-dialog-cancelled"));
                return;
            }

            var data = file.CopyToArray();
            var files = new List<ChunkedUploadFile>(1);
            files.Add(new ChunkedUploadFile(path, data));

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
