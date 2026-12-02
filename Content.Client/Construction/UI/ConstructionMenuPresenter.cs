// SPDX-License-Identifier: AGPL-3.0-or-later

// Erida start
using Content.Client._Erida.Construction.UI;
using Content.Client.Lobby;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Content.Goobstation.Common.CCVar; // Goobstation
using Content.Shared.Construction.Prototypes;
using Content.Shared.Whitelist;
using Robust.Client.GameObjects;
using Robust.Client.Placement;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration; // Goobstation
// Erida end
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client.Construction.UI
{
    // Erida start
    /// <summary>
    /// Connects the player's menu to the construction system.
    /// </summary>
    internal sealed partial class ConstructionMenuPresenter : IDisposable
    // Erida end
    {
        [Dependency] private readonly EntityManager _entManager = default!;
        [Dependency] private readonly IEntitySystemManager _systemManager = default!;
        [Dependency] private readonly IPrototypeManager _prototypeManager = default!;
        [Dependency] private readonly IPlacementManager _placementManager = default!;
        [Dependency] private readonly IUserInterfaceManager _uiManager = default!;
        [Dependency] private readonly IPlayerManager _playerManager = default!;
        [Dependency] private readonly IClientPreferencesManager _preferencesManager = default!;
        [Dependency] private readonly ILogManager _logManager = default!;

        private readonly SpriteSystem _spriteSystem;
        private readonly ISawmill _sawmill;

        private readonly EridaConstructionWindow _constructionView; // Erida edit
        private readonly EntityWhitelistSystem _whitelistSystem;
        private readonly IConfigurationManager _cfg; // Goobstation

        private ConstructionSystem? _constructionSystem;
        private ConstructionPrototype? _selected;
        // Erida start
        private bool _autoFocusSearch; // Goobstation
        // Erida end

        private bool CraftingAvailable
        {
            get => _uiManager.GetActiveUIWidget<GameTopMenuBar>().CraftingButton.Visible;
            set
            {
                _uiManager.GetActiveUIWidget<GameTopMenuBar>().CraftingButton.Visible = value;
                if (!value)
                    _constructionView.Close();
            }
        }

        /// <summary>
        /// Does the window have focus? If the window is closed, this will always return false.
        /// </summary>
        private bool IsAtFront => _constructionView.IsOpen && _constructionView.IsAtFront();

        private bool WindowOpen
        {
            get => _constructionView.IsOpen;
            set
            {
                if (value && CraftingAvailable)
                {
                    if (_constructionView.IsOpen)
                        _constructionView.MoveToFront();
                    // Erida start
                    else
                    {
                        RefreshRecipes();
                        PopulateSelectedInfo();
                        _constructionView.OpenCentered();
                    }
                    // Erida end
                }
                else
                    _constructionView.Close();
            }
        }

        /// <summary>
        /// Constructs a new instance of <see cref="ConstructionMenuPresenter" />.
        /// </summary>
        public ConstructionMenuPresenter()
        {
            // Erida start
            IoCManager.InjectDependencies(this);
            _constructionView = new EridaConstructionWindow();
            // Erida end
            _whitelistSystem = _entManager.System<EntityWhitelistSystem>();
            _spriteSystem = _entManager.System<SpriteSystem>();
            _sawmill = _logManager.GetSawmill("construction.ui");
            _cfg = IoCManager.Resolve<IConfigurationManager>(); // Goobstation

            PopulateCategories(); // Erida edit

            // This is required so that if we load after the system is initialized, we can bind to it immediately
            if (_systemManager.TryGetEntitySystem<ConstructionSystem>(out var constructionSystem))
                SystemBindingChanged(constructionSystem);

            _systemManager.SystemLoaded += OnSystemLoaded;
            _systemManager.SystemUnloaded += OnSystemUnloaded;

            _placementManager.PlacementChanged += OnPlacementChanged;

            _constructionView.OnClose +=
                () => _uiManager.GetActiveUIWidget<GameTopMenuBar>().CraftingButton.Pressed = false;
            // Erida start
            BindConstructionView();
            // Erida end

            // Goobstation EDIT START
            _autoFocusSearch = _cfg.GetCVar(GoobCVars.AutoFocusSearchOnBuildMenu);
            _cfg.OnValueChanged(GoobCVars.AutoFocusSearchOnBuildMenu, UpdateAutoFocus, false);
            // Goobstation EDIT END
        }

        private void UpdateAutoFocus(bool value) { _autoFocusSearch = value; } // Goobstation EDIT

        public void OnHudCraftingButtonToggled(BaseButton.ButtonToggledEventArgs args)
        {
            WindowOpen = args.Pressed;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _cfg.UnsubValueChanged(GoobCVars.AutoFocusSearchOnBuildMenu, UpdateAutoFocus); // Erida edit
            _constructionView.Dispose();

            SystemBindingChanged(null);
            _systemManager.SystemLoaded -= OnSystemLoaded;
            _systemManager.SystemUnloaded -= OnSystemUnloaded;

            _placementManager.PlacementChanged -= OnPlacementChanged;
        }

        private void OnPlacementChanged(object? sender, EventArgs e)
        {
            _constructionView.ResetPlacement();
        }

        // Erida start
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
        // Erida end

        private void OnSystemLoaded(object? sender, SystemChangedArgs args)
        {
            if (args.System is ConstructionSystem system)
                SystemBindingChanged(system);
        }

        private void OnSystemUnloaded(object? sender, SystemChangedArgs args)
        {
            if (args.System is ConstructionSystem)
                SystemBindingChanged(null);
        }

        // Erida start
        private void SystemBindingChanged(ConstructionSystem? newSystem)
        {
            if (_constructionSystem == newSystem)
                return;

            if (_constructionSystem != null)
                UnbindFromSystem();

            if (newSystem != null)
                BindToSystem(newSystem);
        }
        // Erida end

        private void BindToSystem(ConstructionSystem system)
        {
            _constructionSystem = system;

            // Erida start
            if (_constructionView.IsOpen)
                RefreshRecipes();
            // Erida end

            system.ToggleCraftingWindow += SystemOnToggleMenu;
            system.FlipConstructionPrototype += SystemFlipConstructionPrototype;
            system.CraftingAvailabilityChanged += SystemCraftingAvailabilityChanged;
            system.ConstructionGuideAvailable += SystemGuideAvailable;
            if (_uiManager.GetActiveUIWidgetOrNull<GameTopMenuBar>() != null)
            {
                CraftingAvailable = system.CraftingEnabled;
            }
        }

        private void UnbindFromSystem()
        {
            var system = _constructionSystem;

            if (system is null)
                throw new InvalidOperationException();

            system.ToggleCraftingWindow -= SystemOnToggleMenu;
            system.FlipConstructionPrototype -= SystemFlipConstructionPrototype;
            system.CraftingAvailabilityChanged -= SystemCraftingAvailabilityChanged;
            system.ConstructionGuideAvailable -= SystemGuideAvailable;
            _constructionSystem = null;
        }

        private void SystemCraftingAvailabilityChanged(object? sender, CraftingAvailabilityChangedArgs e)
        {
            if (_uiManager.ActiveScreen == null)
                return;
            CraftingAvailable = e.Available;
        }

        private void SystemOnToggleMenu(object? sender, EventArgs eventArgs)
        {
            ToggleMenu();
            // Goobstation EDIT START
            if (_autoFocusSearch)
            {
                _constructionView.FocusSearch(); // Erida edit
            }
            // Goobstation EDIT END
        }

        public void ToggleMenu()
        {
            if (!CraftingAvailable)
                return;

            if (WindowOpen)
            {
                if (IsAtFront)
                {
                    WindowOpen = false;
                    _uiManager.GetActiveUIWidget<GameTopMenuBar>()
                        .CraftingButton.SetClickPressed(false); // This does not call CraftingButtonToggled
                }
                else
                    _constructionView.MoveToFront();
            }
            else
            {
                WindowOpen = true;
                _uiManager.GetActiveUIWidget<GameTopMenuBar>()
                    .CraftingButton.SetClickPressed(true); // This does not call CraftingButtonToggled
            }
        }

        private void SystemFlipConstructionPrototype(object? sender, EventArgs eventArgs)
        {
            // Erida start
            if (!IsPlacingConstruction || ActiveRecipe?.Mirror is not { } mirror ||
                !_prototypeManager.TryIndex(mirror, out var variant))
                return;

            _placementVariant = variant.ID == _selected?.ID ? null : variant;
            UpdateGhostPlacement();
            PopulateSelectedInfo();
            // Erida end
        }

        private void SystemGuideAvailable(object? sender, string e)
        {
            if (!CraftingAvailable)
                return;

            if (!WindowOpen)
                return;

            // Erida start
            if (ActiveRecipe is { } recipe && recipe.ID == e)
                UpdateGuide(recipe);
            // Erida end
        }
    }
}
