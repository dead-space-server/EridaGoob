// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using System.Text;
using Content.Client.Stylesheets;
using Content.Shared.Labels.Components;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;

namespace Content.Client._Funkystation.VendingMachines.UI;

public sealed partial class VendingMachineGridSlot
{
    [Dependency] private IResourceCache _resCache = default!;

    private const float NameStripHeight = 16f;
    private const float NameStripInset = 2f;
    private const float NamePadding = 3f;
    private const string Ellipsis = "…";

    private readonly PanelContainer _nameStrip = new()
    {
        PanelOverride = new StyleBoxFlat { BackgroundColor = Color.Black.WithAlpha(0.7f) },
    };

    private readonly Label _nameLabel = new()
    {
        ClipText = true,
        Align = Label.AlignMode.Center,
        VAlign = Label.VAlignMode.Center,
        FontColorOverride = Color.White,
        Margin = new Thickness(NamePadding, 0),
    };

    private Font _nameFont = null!;

    public event Action? Pressed;

    /// <summary>
    /// Name shown on the slot: the label of a labeled container, otherwise the item name.
    /// </summary>
    public string ShortName { get; private set; } = string.Empty;

    private void InitializeErida()
    {
        _nameFont = _resCache.NotoStack(size: 9);
        _nameLabel.FontOverride = _nameFont;

        // Inset by the highlight border thickness so the strip does not cover it.
        _nameStrip.SetSize = new Vector2(SlotSize - NameStripInset * 2, NameStripHeight);
        _nameStrip.AddChild(_nameLabel);
        SlotLayout.AddChild(_nameStrip);
        LayoutContainer.SetPosition(_nameStrip, new Vector2(NameStripInset, SlotSize - NameStripHeight - NameStripInset));

        OnKeyBindDown += OnSlotKeyBindDown;
    }

    private void SetName(EntityPrototype prototype)
    {
        ShortName = GetShortName(prototype);
        _nameLabel.Text = Truncate(ShortName, SlotSize - NameStripInset * 2 - NamePadding * 2);
    }

    private string GetShortName(EntityPrototype prototype)
    {
        if (prototype.TryComp<LabelComponent>(out var label, _componentFactory)
            && !string.IsNullOrWhiteSpace(label.CurrentLabel))
        {
            return _loc.TryGetString(label.CurrentLabel, out var localized) ? localized : label.CurrentLabel;
        }

        return prototype.Name;
    }

    /// <summary>
    /// Cuts the text to fit the width and ends it with an ellipsis, since the label can only clip.
    /// </summary>
    private string Truncate(string text, float maxWidth)
    {
        if (GetTextWidth(text) <= maxWidth)
            return text;

        var available = maxWidth - GetTextWidth(Ellipsis);
        var width = 0f;
        var builder = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            width += GetRuneWidth(rune);
            if (width > available)
                break;

            builder.Append(rune.ToString());
        }

        return builder.ToString().TrimEnd() + Ellipsis;
    }

    private float GetTextWidth(string text)
    {
        var width = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            width += GetRuneWidth(rune);
        }

        return width;
    }

    private float GetRuneWidth(Rune rune)
    {
        return _nameFont.TryGetCharMetrics(rune, 1f, out var metrics) ? metrics.Advance : 0f;
    }

    private void OnSlotKeyBindDown(GUIBoundKeyEventArgs args)
    {
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        args.Handle();
        Pressed?.Invoke();
    }
}
