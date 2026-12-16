// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Erida.Cargo.UI;

public sealed class EridaCargoStripePanel : Container
{
    public EridaCargoStripePanel()
    {
        AddChild(new StripeBack
        {
            HasTopEdge = false,
            HasBottomEdge = false,
            HasMargins = false,
            ModulateSelfOverride = new Color(0.80f, 0.80f, 0.90f, 0.52f),
            MouseFilter = MouseFilterMode.Ignore,
        });
    }
}
