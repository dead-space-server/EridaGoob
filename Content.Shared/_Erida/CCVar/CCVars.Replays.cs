// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Shared._Erida.CCVar;

public sealed partial class ECCVars
{
    public static readonly CVarDef<bool> ReplayUploadEnabled =
        CVarDef.Create("replay.upload_enabled", false, CVar.SERVERONLY);

    public static readonly CVarDef<string> ReplayUploadEndpoint =
        CVarDef.Create("replay.upload_endpoint", "", CVar.SERVERONLY);

    public static readonly CVarDef<string> ReplayUploadRegion =
        CVarDef.Create("replay.upload_region", "", CVar.SERVERONLY);

    public static readonly CVarDef<string> ReplayUploadBucket =
        CVarDef.Create("replay.upload_bucket", "", CVar.SERVERONLY);

    public static readonly CVarDef<string> ReplayUploadAccessKey =
        CVarDef.Create("replay.upload_access_key", "", CVar.SERVERONLY | CVar.CONFIDENTIAL);

    public static readonly CVarDef<string> ReplayUploadSecretKey =
        CVarDef.Create("replay.upload_secret_key", "", CVar.SERVERONLY | CVar.CONFIDENTIAL);
}
