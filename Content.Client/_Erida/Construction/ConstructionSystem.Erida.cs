// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Construction.Prototypes;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130
namespace Content.Client.Construction;

public sealed partial class ConstructionSystem
{
    internal event Action<PrototypesReloadedEventArgs?>? RecipeCatalogChanged;

    private void OnConstructionPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<ConstructionPrototype>() &&
            !args.WasModified<ConstructionGraphPrototype>() &&
            !args.WasModified<EntityPrototype>())
            return;

        _recipesMetadataCache.Clear();
        _guideCache.Clear();
        WarmupRecipesCache();
        RecipeCatalogChanged?.Invoke(args);
    }
}
