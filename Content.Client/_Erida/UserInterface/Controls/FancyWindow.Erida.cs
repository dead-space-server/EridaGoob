// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Client.UserInterface;

#pragma warning disable IDE0130
namespace Content.Client.UserInterface.Controls;

public partial class FancyWindow
{
    protected void AddTitleBarControl(Control control)
    {
        var titleBar = CloseButton.Parent!;
        titleBar.AddChild(control);
        control.SetPositionInParent(CloseButton.GetPositionInParent());
    }
}
