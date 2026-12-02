// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Client._Erida.Construction.UI;
using Content.Shared.Construction.Prototypes;
using Robust.Client.Placement;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130
namespace Content.Client.Construction.UI;

internal sealed partial class ConstructionMenuPresenter
{
    private List<EridaConstructionWindow.RecipeEntry>? _catalog;
    private readonly HashSet<ProtoId<ConstructionPrototype>> _favorites = new();
    private ConstructionPrototype? _placementVariant;
    private const string AtmosphericsCategory = "erida-construction-category-atmospherics";
    private const string ElectronicsCategory = "erida-construction-category-electronics";
    private const string LogicCategory = "erida-construction-category-logic";
    private const string SensorsCategory = "erida-construction-category-sensors";
    private const string SignalsCategory = "erida-construction-category-signals";
    private static readonly HashSet<ProtoId<ConstructionGraphPrototype>> AtmosphericsGraphs = new()
    {
        "AirAlarm",
        "AirSensor",
        "FireAlarm",
        "Firelock",
        "GasBinary",
        "GasPipe",
        "GasPipeSensor",
        "GasTrinary",
        "GasUnary",
    };

    private void BindConstructionView()
    {
        _constructionView.ClearAllGhosts += () => _constructionSystem?.ClearAllGhosts();
        _constructionView.FiltersChanged += ApplyRecipeFilters;
        _constructionView.RecipeSelected += SelectRecipe;
        _constructionView.PlacementRefreshRequested += SyncPlacementButtons;
        _constructionView.OnOpen += SyncPlacementButtons;
        _constructionView.RecipePanelShown += PopulateSelectedInfo;
        _constructionView.BuildButtonToggled += BuildButtonToggled;
        _constructionView.EraseButtonToggled += OnEraseButtonToggled;
        _constructionView.RecipeFavorited += ToggleFavorite;

        if (_preferencesManager.Preferences is not { } preferences)
            return;

        foreach (var id in preferences.ConstructionFavorites)
        {
            if (_prototypeManager.HasIndex(id))
                _favorites.Add(id);
        }
    }

    private void OnEraseButtonToggled(bool pressed)
    {
        if (_constructionSystem is not { } system)
            return;

        if (pressed)
            _placementManager.Clear();

        _placementManager.ToggleEraserHijacked(new ConstructionPlacementHijack(system, null));
        _constructionView.EraseButtonPressed = pressed;
    }

    private void ToggleFavorite()
    {
        if (_selected is not { } recipe)
            return;

        var added = _favorites.Add(recipe.ID);
        if (!added)
            _favorites.Remove(recipe.ID);

        _preferencesManager.UpdateConstructionFavorites(new List<ProtoId<ConstructionPrototype>>(_favorites));
        _constructionView.SetRecipeFavorite(recipe.ID, added);
        if (_constructionView.SelectedCategories.Contains(EridaConstructionWindow.FavoritesCategory))
            ApplyRecipeFilters();
    }

    private void BuildButtonToggled(bool pressed)
    {
        if (!pressed)
        {
            _placementManager.Clear();
            return;
        }

        if (_selected == null || _constructionSystem == null)
        {
            _constructionView.BuildButtonPressed = false;
            return;
        }

        if (_selected.Type == ConstructionType.Item)
        {
            _constructionSystem.TryStartItemConstruction(_selected.ID);
            _constructionView.BuildButtonPressed = false;
            return;
        }

        UpdateGhostPlacement();
    }

    private void UpdateGhostPlacement()
    {
        if (ActiveRecipe is not { } recipe || _constructionSystem is not { } system)
            return;

        if (recipe.Type != ConstructionType.Structure)
        {
            _placementManager.Clear();
            return;
        }

        _placementManager.BeginPlacing(
            new PlacementInformation { IsTile = false, PlacementOption = recipe.PlacementMode },
            new ConstructionPlacementHijack(system, recipe));

        _constructionView.BuildButtonPressed = true;
    }

    private void FlipSelectedRecipe()
    {
        if (!IsPlacingConstruction || ActiveRecipe?.Mirror is not { } mirror ||
            !_prototypeManager.TryIndex(mirror, out var variant))
            return;

        _placementVariant = variant.ID == _selected?.ID ? null : variant;
        UpdateGhostPlacement();
        if (_constructionView.IsOpen)
            PopulateSelectedInfo();
    }

    private void SelectRecipe(ConstructionPrototype? recipe)
    {
        _selected = recipe;
        _placementVariant = null;
        if (recipe == null)
        {
            _constructionView.SetSelectedRecipe(null);
            if (IsPlacingConstruction)
                _placementManager.Clear();

            _constructionView.ClearRecipeInfo();
            return;
        }

        var startImmediately = !_constructionView.RecipePanelVisible;
        if (IsPlacingConstruction && (!startImmediately || recipe.Type == ConstructionType.Item))
            UpdateGhostPlacement();

        PopulateSelectedInfo();
        if (startImmediately)
            BuildButtonToggled(true);
    }

    private void RefreshRecipes()
    {
        if (_constructionSystem == null)
            return;

        if (_catalog == null)
        {
            _catalog = GetAndSortRecipes(_constructionSystem);
            _constructionView.SetRecipes(_catalog, _favorites);
        }

        ApplyRecipeFilters();
    }

    private void BindRecipeCatalog(ConstructionSystem system)
    {
        system.RecipeCatalogChanged += OnRecipeCatalogChanged;
        OnRecipeCatalogChanged(null);
    }

    private void OnRecipeCatalogChanged(PrototypesReloadedEventArgs? changes)
    {
        _catalog = null;
        PopulateCategories();

        if (_selected is { } selected)
        {
            if (!_prototypeManager.TryIndex(selected.ID, out ConstructionPrototype? current) || current.Hide)
            {
                SelectRecipe(null);
            }
            else
            {
                _selected = current;
                _placementVariant = _placementVariant is { } variant && current.Mirror == variant.ID &&
                                    _prototypeManager.TryIndex(variant.ID, out ConstructionPrototype? currentVariant)
                    ? currentVariant
                    : null;
            }
        }

        if (ActiveConstructionPlacement?.CurrentPrototype is { } placed &&
            (!_prototypeManager.TryIndex(placed.ID, out ConstructionPrototype? currentPlacement) ||
             !ReferenceEquals(placed, currentPlacement) ||
             PlacementDependenciesChanged(placed, changes)))
            _placementManager.Clear();

        if (!_constructionView.IsOpen)
            return;

        RefreshRecipes();
        _constructionView.ClearRecipeInfo();
        PopulateSelectedInfo();
    }

    private bool PlacementDependenciesChanged(ConstructionPrototype placed, PrototypesReloadedEventArgs? changes)
    {
        if (changes == null)
            return false;

        if (changes.TryGetModified<ConstructionGraphPrototype>(out var graphs) && graphs.Contains(placed.Graph))
            return true;

        return changes.TryGetModified<EntityPrototype>(out var entities) &&
               (_constructionSystem == null || !_constructionSystem.TryGetRecipePrototype(placed.ID, out var target) ||
                entities.Contains(target));
    }

    private void ApplyRecipeFilters()
    {
        var categories = _constructionView.SelectedCategories;
        var search = _constructionView.SearchText;
        var player = _playerManager.LocalEntity;
        var showAll = categories.Contains(EridaConstructionWindow.AllCategory);
        var showFavorites = categories.Contains(EridaConstructionWindow.FavoritesCategory);
        var emptyMessage = showFavorites && _favorites.Count == 0
            ? "erida-construction-no-favorites"
            : "erida-construction-no-results";

        var selectionVisible = _constructionView.FilterRecipes(entry =>
            player is { } entity &&
            (showAll || (showFavorites ? _favorites.Contains(entry.Prototype.ID) : MatchesCategories(categories, entry))) &&
            (search.Length == 0 ||
             entry.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
             entry.Prototype.ID.Contains(search, StringComparison.OrdinalIgnoreCase)) &&
            !_whitelistSystem.IsWhitelistFail(entry.Prototype.EntityWhitelist, entity),
            Loc.GetString(emptyMessage));

        if (!selectionVisible)
            SelectRecipe(null);
    }

    private List<EridaConstructionWindow.RecipeEntry> GetAndSortRecipes(ConstructionSystem system)
    {
        var recipes = new List<EridaConstructionWindow.RecipeEntry>();
        foreach (var recipe in _prototypeManager.EnumeratePrototypes<ConstructionPrototype>())
        {
            if (recipe.Hide)
                continue;

            if (!system.TryGetRecipePrototype(recipe.ID, out var targetProtoId))
            {
                _sawmill.Error($"No target prototype for construction recipe '{recipe.ID}'.");
                continue;
            }

            if (_prototypeManager.TryIndex(targetProtoId, out EntityPrototype? proto))
                recipes.Add(new(recipe, proto, AtmosphericsGraphs.Contains(recipe.Graph)));
        }

        recipes.Sort((left, right) => StringComparer.CurrentCultureIgnoreCase.Compare(
            left.Prototype.Name ?? left.Target.Name, right.Prototype.Name ?? right.Target.Name));
        return recipes;
    }

    private static bool IsElectronicsCategory(string category)
    {
        return category is LogicCategory or SensorsCategory or SignalsCategory;
    }

    private static bool MatchesCategories(IReadOnlySet<string> categories, EridaConstructionWindow.RecipeEntry entry)
    {
        var recipe = entry.Prototype;
        return categories.Contains(recipe.Category) ||
               (categories.Contains(ElectronicsCategory) && IsElectronicsCategory(recipe.Category)) ||
               (categories.Contains(AtmosphericsCategory) && entry.IsAtmospherics);
    }

    private void PopulateCategories()
    {
        var categories = new List<EridaConstructionWindow.CatalogCategory>
        {
            new(EridaConstructionWindow.AllCategory, Pinned: true),
            new(EridaConstructionWindow.FavoritesCategory, Pinned: true),
        };
        var prototypeCategories = new HashSet<string>();
        var hasAtmospherics = false;
        foreach (var prototype in _prototypeManager.EnumeratePrototypes<ConstructionPrototype>())
        {
            if (prototype.Hide)
                continue;

            if (!string.IsNullOrEmpty(prototype.Category))
                prototypeCategories.Add(prototype.Category);

            hasAtmospherics |= AtmosphericsGraphs.Contains(prototype.Graph);
        }

        var rootCategories = prototypeCategories.Where(category => !IsElectronicsCategory(category)).ToList();
        var electronics = new[] { LogicCategory, SensorsCategory, SignalsCategory };
        if (electronics.Any(prototypeCategories.Contains))
            rootCategories.Add(ElectronicsCategory);
        if (hasAtmospherics)
            rootCategories.Add(AtmosphericsCategory);

        foreach (var category in rootCategories.OrderBy(Loc.GetString, StringComparer.CurrentCultureIgnoreCase))
        {
            categories.Add(new(category));
            if (category != ElectronicsCategory)
                continue;

            foreach (var child in electronics.Where(prototypeCategories.Contains))
                categories.Add(new(child));
        }

        _constructionView.SetCategories(categories);
    }

    private ConstructionPrototype? ActiveRecipe => _placementVariant ?? _selected;

    private ConstructionPlacementHijack? ActiveConstructionPlacement =>
        _placementManager is PlacementManager { IsActive: true, Hijack: ConstructionPlacementHijack hijack } &&
        hijack.CurrentConstructionSystem == _constructionSystem
            ? hijack
            : null;

    private bool IsPlacingConstruction => ActiveConstructionPlacement is { CurrentPrototype: not null } &&
        !_placementManager.Eraser;

    private void SyncPlacementButtons()
    {
        _constructionView.BuildButtonPressed = IsPlacingConstruction;
        _constructionView.EraseButtonPressed = _placementManager.Eraser && ActiveConstructionPlacement != null;
    }

    private void PopulateSelectedInfo()
    {
        if (_selected == null || ActiveRecipe is not { } prototype)
            return;

        _constructionView.SetSelectedRecipe(_selected.ID);
        if (!_constructionView.RecipePanelVisible)
            return;

        if (_constructionSystem == null ||
            !_constructionSystem.TryGetRecipePrototype(prototype.ID, out var targetProtoId) ||
            !_prototypeManager.TryIndex(targetProtoId, out EntityPrototype? target))
        {
            _constructionView.ClearRecipeInfo();
            return;
        }

        _constructionView.SetRecipeInfo(prototype, target, _favorites.Contains(_selected.ID));
        UpdateGuide(prototype);
    }

    private void UpdateGuide(ConstructionPrototype prototype)
    {
        if (!_constructionView.RecipePanelVisible)
            return;

        if (_constructionSystem?.GetGuide(prototype) is not { } guide)
        {
            _constructionView.ShowGuideLoading();
            return;
        }

        var preparation = new List<EridaConstructionWindow.RecipeStep>();
        var steps = new List<EridaConstructionWindow.RecipeStep>(guide.Entries.Length);
        var inPreparation = true;
        foreach (var entry in guide.Entries)
        {
            if (entry.Localization is "construction-presenter-to-build" or "construction-presenter-to-craft")
                continue;

            // A blank entry marks the end of preparation.
            if (entry.Localization.Length == 0)
            {
                inPreparation = false;
                continue;
            }

            if (entry.EntryNumber != null)
                inPreparation = false;

            var text = entry.Arguments != null
                ? Loc.GetString(entry.Localization, entry.Arguments)
                : Loc.GetString(entry.Localization);
            var icon = entry.Icon != null ? _spriteSystem.Frame0(entry.Icon) : null;
            (inPreparation ? preparation : steps).Add(new(text, icon, entry.EntryNumber, entry.Padding));
        }

        _constructionView.SetSteps(preparation, steps);
    }
}
