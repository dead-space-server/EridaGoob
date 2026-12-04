// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Erida.Construction.UI;

public sealed partial class EridaConstructionWindow
{
    private const float CompactWindowMinWidth = 270;
    private const float PanelGap = 8;
    private const float WindowBodyPadding = 20;
    private readonly PanelToggle[] _panelToggles;
    private float _fullWindowMinWidth;
    private float _fullWindowWidth;

    internal bool RecipePanelVisible => RecipeColumn.Visible;
    internal event Action? RecipePanelShown;

    private PanelToggle[] CreatePanelToggles()
    {
        _fullWindowMinWidth = MinWidth;
        _fullWindowWidth = SetWidth;

        var bar = new BoxContainer
        {
            SeparationOverride = 3,
            Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = VAlignment.Center,
        };

        PanelToggle[] toggles =
        [
            AddPanelToggle(bar, CategoriesColumn, 0, "erida-construction-panel-categories", 154),
            AddPanelToggle(bar, CatalogColumn, 1, "erida-construction-panel-catalog", 282),
            AddPanelToggle(bar, RecipeColumn, 2, "erida-construction-panel-recipe", 344),
        ];
        AddTitleBarControl(bar);
        return toggles;
    }

    private PanelToggle AddPanelToggle(BoxContainer bar, Control panel, int column, LocId panelName, float preferredWidth)
    {
        var icon = new PanelToggleIcon(column);
        var button = new ContainerButton
        {
            SetSize = new Vector2(26, 22),
            Children = { icon },
        };
        button.AddStyleClass(ContainerButton.StyleClassButton);
        button.AddStyleClass(StyleClass.ButtonSquare);

        var toggle = new PanelToggle(panel, button, icon, panelName, preferredWidth);
        UpdateToggle(toggle, false);
        button.OnPressed += _ => TogglePanel(toggle);
        bar.AddChild(button);
        return toggle;
    }

    private void TogglePanel(PanelToggle toggle)
    {
        var visibleCount = 0;
        foreach (var item in _panelToggles)
        {
            if (item.Panel.Visible)
                visibleCount++;
        }

        if (toggle.Panel.Visible && visibleCount == 1)
            return;

        if (visibleCount == _panelToggles.Length && Width > 0)
            _fullWindowWidth = Width;

        if (toggle.Panel == CatalogColumn && toggle.Panel.Visible && SearchBar.HasKeyboardFocus())
            SearchBar.ReleaseKeyboardFocus();

        toggle.Panel.Visible = !toggle.Panel.Visible;
        if (!CatalogColumn.Visible)
            Catalog.SetViewport(0, 0);

        visibleCount += toggle.Panel.Visible ? 1 : -1;
        var categoriesOnly = visibleCount == 1 && CategoriesColumn.Visible;
        CategoriesColumn.HorizontalExpand = categoriesOnly;
        CategoriesColumn.SetWidth = categoriesOnly ? float.NaN : CategoriesColumn.MinWidth;

        var minWidth = WindowBodyPadding + PanelGap * (visibleCount - 1);
        var preferredWidth = minWidth;
        foreach (var item in _panelToggles)
        {
            UpdateToggle(item, visibleCount == 1 && item.Panel.Visible);
            if (!item.Panel.Visible)
                continue;

            minWidth += item.Panel.MinWidth;
            preferredWidth += item.PreferredWidth;
        }

        if (visibleCount == _panelToggles.Length)
        {
            minWidth = _fullWindowMinWidth;
            preferredWidth = _fullWindowWidth;
        }

        MinWidth = Math.Max(CompactWindowMinWidth, minWidth);
        var availableWidth = Parent is { Width: > 0 } parent ? parent.Width : preferredWidth;
        SetWidth = Math.Max(MinWidth, Math.Min(preferredWidth, availableWidth));
        InvalidateMeasure();
        CatalogScroll.RefreshLayout();
        DetailScroll.RefreshLayout();

        if (Parent is { Width: > 0 } windowLayer)
        {
            var maxX = Math.Max(0, windowLayer.Width - SetWidth);
            LayoutContainer.SetPosition(this, new Vector2(Math.Clamp(Position.X, 0, maxX), Position.Y));
        }

        if (toggle.Panel == RecipeColumn)
        {
            if (RecipePanelVisible)
                RecipePanelShown?.Invoke();
            else
                ClearRecipeInfo();
        }
    }

    private static void UpdateToggle(PanelToggle toggle, bool lastVisible)
    {
        toggle.Icon.PanelShown = toggle.Panel.Visible;
        toggle.Button.Disabled = lastVisible;
        var text = lastVisible
            ? "erida-construction-last-panel"
            : toggle.Panel.Visible ? "erida-construction-hide-panel" : "erida-construction-show-panel";
        toggle.Button.ToolTip = lastVisible ? Loc.GetString(text) : Loc.GetString(text, ("panel", Loc.GetString(toggle.PanelName)));
    }

    internal void FocusSearch()
    {
        if (CatalogColumn.VisibleInTree)
            SearchBar.GrabKeyboardFocus();
    }

    private sealed record PanelToggle(Control Panel, ContainerButton Button, PanelToggleIcon Icon, LocId PanelName, float PreferredWidth);

    private sealed class PanelToggleIcon : Control
    {
        private static readonly Color InactiveColumn = Color.FromHex("#8990a6");
        private readonly int _panelColumn;
        public bool PanelShown { get; set; } = true;

        public PanelToggleIcon(int panelColumn)
        {
            _panelColumn = panelColumn;
            SetSize = new Vector2(16, 10);
            HorizontalAlignment = HAlignment.Center;
            VerticalAlignment = VAlignment.Center;
            MouseFilter = MouseFilterMode.Ignore;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            var gap = Math.Max(1, MathF.Round(UIScale));
            var width = MathF.Floor((PixelWidth - 2 * gap) / 3);
            var left = (PixelWidth - (width * 3 + gap * 2)) / 2;
            for (var column = 0; column < 3; column++)
            {
                var rect = UIBox2.FromDimensions(left + column * (width + gap), 0, width, PixelHeight);
                var isTarget = column == _panelColumn;
                var color = isTarget ? StyleNano.NanoGold : InactiveColumn.WithAlpha(0.55f);
                handle.DrawRect(rect, color, filled: !isTarget || PanelShown);
            }
        }
    }
}
