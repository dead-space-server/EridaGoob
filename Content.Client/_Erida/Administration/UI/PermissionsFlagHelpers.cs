// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Shared.Administration;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.Client._Erida.Administration.UI;

/// <summary>
/// Shared visual constants and flag helpers for the Erida permissions panel.
/// </summary>
public static class PermissionsFlagHelpers
{
    public static readonly Color ColorOnline = Color.FromHex("#4ade80");
    public static readonly Color ColorOffline = Color.FromHex("#888888");
    public static readonly Color ColorGranted = Color.FromHex("#4ade80");
    public static readonly Color ColorDenied = Color.FromHex("#f87171");
    public static readonly Color ColorWarning = Color.FromHex("#fbbf24");
    public static readonly Color ColorBadgeOverride = Color.FromHex("#60a5fa");

    /// <summary>
    /// Counts the number of enabled bits in an <see cref="AdminFlags"/> mask.
    /// </summary>
    public static int CountFlags(AdminFlags flags)
    {
        return BitOperations.PopCount((uint) flags);
    }

    /// <summary>
    /// Returns the localized tooltip description for a single <see cref="AdminFlags"/> value.
    /// </summary>
    public static string GetFlagDescription(AdminFlags flag)
    {
        var key = "erida-permissions-flag-desc-" + flag.ToString().ToLowerInvariant();
        return Loc.GetString(key);
    }

    /// <summary>
    /// Resets a <see cref="ConfirmButton"/> out of its confirmation state so switching items
    /// cannot accidentally confirm deletion on a different target.
    /// </summary>
    public static void ResetConfirmButton(ConfirmButton button)
    {
        if (!button.IsConfirming)
            return;

        button.IsConfirming = false;
        button.Text = button.Text;
        // Toggle Disabled to force DrawModeChanged() and clear the confirm-* style pseudo-class.
        button.Disabled = true;
        button.Disabled = false;
    }
}
