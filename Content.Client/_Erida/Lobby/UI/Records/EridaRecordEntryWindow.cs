// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._Erida.Stylesheets;
using Content.Client._Erida.UserInterface.Controls;
using Content.Shared._Erida.Records;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._Erida.Lobby.UI.Records;

/// <summary>
/// Edits one record entry: its title, authors and description.
/// </summary>
public sealed class EridaRecordEntryWindow : EridaWindow
{
    private readonly LineEdit _title;
    private readonly LineEdit _involved;
    private readonly TextEdit _description;
    private readonly Label _validation;
    private readonly ShapedButton _save;

    /// <summary>
    /// Raised with the edited entry when it passes validation and the player saves it.
    /// </summary>
    public event Action<PlayerProvidedCharacterRecords.RecordEntry>? OnSave;

    public EridaRecordEntryWindow()
    {
        Title = Loc.GetString("cd-records-entry-edit-popup-title");
        MinSize = new(480, 520);
        SetSize = new(560, 620);
        Resizable = true;

        _title = CreateEdit();
        _involved = CreateEdit();

        _description = new TextEdit
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(4),
        };
        _description.OnTextChanged += _ => Validate();

        var descriptionPanel = new PanelContainer
        {
            VerticalExpand = true,
            Children = { _description },
        };
        descriptionPanel.AddStyleClass(EridaStyleClass.VanillaInset);

        _validation = new Label { HorizontalAlignment = HAlignment.Center };
        _validation.AddStyleClass(EridaStyleClass.Title);
        _validation.AddStyleClass(EridaStyleClass.AccentError);

        _save = CreateButton("cd-records-entry-edit-popup-save", "save", EridaStyleClass.ButtonFilled);
        _save.OnPressed += _ =>
        {
            if (!Validate())
                return;

            OnSave?.Invoke(new PlayerProvidedCharacterRecords.RecordEntry(
                _title.Text.Trim(),
                _involved.Text.Trim(),
                Rope.Collapse(_description.TextRope).Trim()));
            Close();
        };

        Contents.AddChild(_title);
        Contents.AddChild(_involved);
        Contents.AddChild(descriptionPanel);
        Contents.AddChild(_validation);
        Contents.AddChild(_save);
    }

    public void SetEntry(PlayerProvidedCharacterRecords.RecordEntry entry, CharacterRecordType type)
    {
        var prefix = $"erida-records-example-{type.ToString().ToLower()}";
        _title.PlaceHolder = Loc.GetString($"{prefix}-title");
        _involved.PlaceHolder = Loc.GetString($"{prefix}-involved");
        _description.Placeholder = new Rope.Leaf(Loc.GetString($"{prefix}-description"));
        _title.SetText(entry.Title, false);
        _involved.SetText(entry.Involved, false);
        _description.TextRope = new Rope.Leaf(entry.Description);
        Validate();
    }

    private LineEdit CreateEdit()
    {
        var edit = new LineEdit
        {
            HorizontalExpand = true,
            IsValid = s => s.Length <= PlayerProvidedCharacterRecords.TextMedLen,
        };
        edit.OnTextChanged += _ => Validate();
        return edit;
    }

    private bool Validate()
    {
        var description = Rope.Collapse(_description.TextRope);

        string? error = null;
        if (string.IsNullOrWhiteSpace(_title.Text))
            error = Loc.GetString("cd-records-entry-edit-popup-title-required");
        else if (string.IsNullOrWhiteSpace(_involved.Text))
            error = Loc.GetString("cd-records-entry-edit-popup-involved-required");
        else if (string.IsNullOrWhiteSpace(description))
            error = Loc.GetString("cd-records-entry-edit-popup-description-required");
        else if (description.Length > PlayerProvidedCharacterRecords.TextVeryLargeLen)
            error = Loc.GetString("cd-records-entry-edit-popup-description-too-long",
                ("current", description.Length),
                ("max", PlayerProvidedCharacterRecords.TextVeryLargeLen));

        _validation.Text = error ?? string.Empty;
        _validation.Visible = error != null;
        _save.Disabled = error != null;
        return error == null;
    }
}
