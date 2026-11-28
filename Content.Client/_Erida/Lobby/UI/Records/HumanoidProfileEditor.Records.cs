// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._Erida.Lobby.UI.Records;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private EridaRecordsTab _recordsTab = default!;

    private void InitializeRecordsTab()
    {
        _recordsTab = new EridaRecordsTab();
        _recordsTab.RecordsChanged += records =>
        {
            if (Profile is null)
                return;

            Profile = Profile.WithCDCharacterRecords(records);
            SetDirty();
        };

        TabContainer.AddChild(_recordsTab);
        TabContainer.SetTabTitle(TabContainer.ChildCount - 1, Loc.GetString("humanoid-profile-editor-cd-records-tab"));
    }

    private void UpdateRecordsTab()
    {
        _recordsTab.SetRecords(Profile?.CDCharacterRecords);
    }
}
