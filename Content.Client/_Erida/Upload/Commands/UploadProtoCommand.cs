// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using Content.Shared._Erida.Upload;
using Robust.Client.Console;
using Robust.Client.UserInterface;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Utility;

namespace Content.Client._Erida.Upload.Commands;

public sealed class UploadProtoCommand : IConsoleCommand
{
    public string Command => "uploadproto";
    public string Description => Loc.GetString("cmd-uploadproto-desc");
    public string Help => Loc.GetString("cmd-uploadproto-help");

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        LoadPrototype(shell);
    }

    public static async void LoadPrototype(IConsoleShell? shell = null)
    {
        var dialogManager = IoCManager.Resolve<IFileDialogManager>();
        var uploadManager = IoCManager.Resolve<ClientChunkedUploadManager>();
        var consoleHost = IoCManager.Resolve<IClientConsoleHost>();

        try
        {
            var filters = new FileDialogFilters(new FileDialogFilters.Group("yml", "yaml"));
            await using var stream = await dialogManager.OpenFile(filters, FileAccess.Read);
            if (stream == null)
                return;

            var data = stream.CopyToArray();
            var files = new List<ChunkedUploadFile>(1);
            files.Add(new ChunkedUploadFile(new ResPath("uploaded_prototype.yml"), data));

            if (uploadManager.TryQueueUpload(ChunkedUploadKind.Prototype, files, out var message))
            {
                if (shell != null)
                    shell.WriteLine(message);
                else
                    consoleHost.WriteLine(null, message);
            }
            else
            {
                if (shell != null)
                    shell.WriteError(message);
                else
                    consoleHost.WriteError(null, message);
            }
        }
        catch (Exception e)
        {
            if (shell != null)
                shell.WriteError(e.Message);
            else
                consoleHost.WriteError(null, e.Message);
        }
    }
}
