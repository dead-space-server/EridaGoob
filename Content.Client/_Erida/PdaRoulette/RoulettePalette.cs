// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Stylesheets.Palette;

namespace Content.Client._Erida.PdaRoulette;

public static class RoulettePalette
{
    public static readonly Color Backdrop = Palettes.Neutral.BackgroundDark;
    public static readonly Color Edge = Palettes.Slate.Element;
    public static readonly Color Warm = Palettes.Gold.Text;
    public static readonly Color Damage = Color.FromHex("#d76f5b");
    public static readonly Color Heal = Color.FromHex("#91bf8a");
    public static readonly Color Slot = Palettes.Slate.Element;
    public static readonly Color SlotHover = Palettes.Slate.HoveredElement;
    public static readonly Color SlotPressed = Palettes.Slate.PressedElement;
    public static readonly Color SlotDisabled = Palettes.Slate.DisabledElement;
}
