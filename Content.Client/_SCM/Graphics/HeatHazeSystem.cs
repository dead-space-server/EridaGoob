// SPDX-FileCopyrightText: 2026 C_Quarian, Covral
// SPDX-License-Identifier: AGPL-3.0-only
//
// Ported from https://github.com/Lua-Frontier/Monolith-DS

using Content.Shared._SCM.CCVar;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;

namespace Content.Client._SCM.Graphics;

public sealed partial class HeatHazeSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    private HeatHazeOverlay? _haze;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, SCMCVars.HeatHazeEnabled, UpdateOverlay);
        Subs.CVar(_cfg, CCVars.ReducedMotion, UpdateOverlay, true);
    }

    public override void Shutdown()
    {
        RemoveOverlay();
        base.Shutdown();
    }

    private void UpdateOverlay(bool _)
    {
        if (!_cfg.GetCVar(SCMCVars.HeatHazeEnabled) || _cfg.GetCVar(CCVars.ReducedMotion))
        {
            RemoveOverlay();
            return;
        }

        if (_haze != null)
            return;

        _haze = new HeatHazeOverlay();
        _overlays.AddOverlay(_haze);
    }

    private void RemoveOverlay()
    {
        if (_haze == null)
            return;

        _overlays.RemoveOverlay(_haze);
        _haze.Dispose();
        _haze = null;
    }
}
