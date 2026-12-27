// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client._Erida.Body;
using Content.Client._Erida.Lobby;
using Content.Client.Humanoid;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private readonly BodyEditorTab _bodyTab = new();
    private readonly OptionButton _bodyClothing = new() { Visible = false };
    private BodyPicker _bodyPicker = default!;
    private bool EditingBody => _bodyClothing.Visible;
    private PreviewClothing CurrentClothing => !EditingBody ? _previewClothing
        : _bodyClothing.SelectedId == 0 ? PreviewClothing.Underwear : PreviewClothing.Naked;

    private void InitializeBodyTab()
    {
        TabContainer.AddChild(_bodyTab);
        _bodyTab.SetPositionInParent(1);
        TabContainer.SetTabTitle(1, Loc.GetString("body-editor-tab"));

        var parent = SpriteView.Parent!;
        var index = SpriteView.GetPositionInParent();
        SpriteView.Orphan();
        _bodyPicker = new BodyPicker(SpriteView, _bodyTab) { Visible = false };
        var wrapper = new Control { Margin = SpriteView.Margin, Children = { SpriteView, _bodyPicker } };
        SpriteView.Margin = new Thickness(0);
        parent.AddChild(wrapper);
        wrapper.SetPositionInParent(index);
        parent.AddChild(_bodyClothing);
        _bodyClothing.AddItem(Loc.GetString("body-editor-underwear"), 0);
        _bodyClothing.AddItem(Loc.GetString("body-editor-prostheses-only"), 1);
        _bodyClothing.AddItem(Loc.GetString("body-editor-naked"), 2);
        _bodyClothing.SelectId(0);
        _bodyClothing.OnItemSelected += args =>
        {
            _bodyClothing.SelectId(args.Id);
            ReloadPreview();
        };
        _bodyTab.Hovered += _bodyPicker.Highlight;
        _bodyTab.Changed += body =>
        {
            if (Profile == null)
                return;
            Profile = Profile.WithBodyCustomization(body);
            QueueProfilePreview();
            SetDirty();
        };
        Save += _bodyTab.Saved;
        TabContainer.OnTabChanged += tab =>
        {
            var editing = TabContainer.GetChild(tab) == _bodyTab;
            if (EditingBody == editing)
                return;

            _bodyPicker.Visible = _bodyClothing.Visible = editing;
            PreviewClothingButton.Visible = !editing;
            _bodyPicker.Highlight(null);
            if (!editing)
                _bodyTab.ClosePrivate();
            SpriteView.Stretch = editing ? SpriteView.StretchMode.None : SpriteView.StretchMode.Fit;
            SpriteView.Scale = new Vector2(8);
            ReloadPreview();
        };
    }

    private void OpenBodyEditor()
    {
        _bodyPicker.Highlight(null);
        _bodyTab.Open(Profile);
        if (Profile != null)
            Profile.BodyCustomization = _bodyTab.Value;
    }

    private void UpdateBodyPreview()
    {
        if (!EditingBody)
            return;

        _entManager.TryGetComponent<HumanoidAppearanceComponent>(PreviewDummy, out var humanoid);
        _bodyTab.SetDummy(humanoid);
        if (humanoid == null || !_entManager.TryGetComponent<SpriteComponent>(PreviewDummy, out var sprite)
            || !_entManager.TryGetComponent<BodyVisualComponent>(PreviewDummy, out var visual))
            return;

        SpriteView.Scale = new Vector2(8 / MathF.Max(1f, MathF.Max(sprite.Scale.X, sprite.Scale.Y)));
        var isolated = _bodyClothing.SelectedId == 1;
        if (visual.ProsthesesOnly == isolated)
            return;
        visual.ProsthesesOnly = isolated;
        _entManager.System<HumanoidAppearanceSystem>().UpdateSprite((PreviewDummy, humanoid, sprite));
    }
}
