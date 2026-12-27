// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Erida.CCVar;
using Robust.Shared.Configuration;

namespace Content.Goobstation.Server.Cooking;

public sealed partial class FoodGermSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, ECCVars.FoodGermsEnabled, SetEnabled, true);
    }

    private void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        if (enabled)
            return;

        var query = AllEntityQuery<FoodFloorExposureComponent>();
        while (query.MoveNext(out var uid, out _))
            RemCompDeferred<FoodFloorExposureComponent>(uid);
    }
}
