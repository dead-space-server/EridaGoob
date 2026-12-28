// SPDX-FileCopyrightText: 2026 C_Quarian, Covral
// SPDX-License-Identifier: AGPL-3.0-only
//
// Ported from https://github.com/Lua-Frontier/Monolith-DS

using Robust.Shared.Configuration;

namespace Content.Shared._SCM.CCVar;

[CVarDefs]
public sealed class SCMCVars
{
    public static readonly CVarDef<bool> HeatHazeEnabled =
        CVarDef.Create("scm.heat_haze", true, CVar.ARCHIVE | CVar.CLIENTONLY);
}
