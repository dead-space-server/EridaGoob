// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Construction.Prototypes;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130
namespace Content.Server.Construction;

public sealed partial class ConstructionSystem
{
    private void OnGuidePrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<ConstructionPrototype>() || args.WasModified<ConstructionGraphPrototype>())
            _guideCache.Clear();
    }
}
