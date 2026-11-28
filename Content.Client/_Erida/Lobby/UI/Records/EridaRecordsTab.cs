// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._Erida.Stylesheets;
using Content.Client._Erida.UserInterface;
using Content.Client._Erida.UserInterface.Controls;
using System.Linq;
using Content.Shared._Erida.Records;
using Content.Shared._Erida.Allergies;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._Erida.Lobby.UI.Records;

/// <summary>
/// Character editor tab with the medical, security and employment records the player writes for the character.
/// </summary>
public sealed partial class EridaRecordsTab : ScrollContainer
{
    private const float LabelWidth = 240f;
    private const float RowHeight = 30f;
    private const float Gap = 10f;
    private const int AllergenColumns = 3;

    private static readonly CharacterRecordType[] EntryTypes =
        [CharacterRecordType.Employment, CharacterRecordType.Medical, CharacterRecordType.Security];

    [Dependency] private IPrototypeManager _prototype = default!;

    private readonly LineEdit _weight;
    private readonly LineEdit _contact;
    private readonly LineEdit _features;
    private readonly Dictionary<ProtoId<AllergenPrototype>, CheckBox> _allergens = [];
    private readonly LineEdit _postmortem;
    private readonly Dictionary<CharacterRecordType, ShapedButton> _typeButtons = [];
    private readonly ShapedButton _add;
    private readonly Label _entryHint;
    private readonly BoxContainer _entryList;
    private readonly EridaRecordEntryWindow _entryWindow = new();

    private PlayerProvidedCharacterRecords _records = PlayerProvidedCharacterRecords.DefaultRecords();
    private CharacterRecordType _entryType = CharacterRecordType.Employment;
    private int _editIndex;

    /// <summary>
    /// Raised with the new records after every change.
    /// </summary>
    public event Action<PlayerProvidedCharacterRecords>? RecordsChanged;

    public EridaRecordsTab()
    {
        IoCManager.InjectDependencies(this);
        HScrollEnabled = false;

        _weight = CreateEdit(s => s.Length == 0
            || int.TryParse(s, out var weight) && weight >= 0 && weight <= PlayerProvidedCharacterRecords.MaxWeight);
        _weight.SetWidth = 80;
        _weight.HorizontalExpand = false;
        _weight.OnTextChanged += args =>
        {
            if (int.TryParse(args.Text, out var weight))
                Change(_records.WithWeight(weight));
        };

        _contact = CreateTextEdit(s => _records.WithContactName(s));
        _features = CreateTextEdit(s => _records.WithIdentifyingFeatures(s));
        _postmortem = CreateTextEdit(s => _records.WithPostmortemInstructions(s));

        var general = CreateCard("erida-records-section-general",
            CreateRow("humanoid-profile-editor-cd-records-weight", _weight),
            CreateRow("humanoid-profile-editor-cd-records-contact-name", _contact));

        var security = CreateCard("erida-records-section-security",
            CreateRow("humanoid-profile-editor-cd-records-identifying-features", _features));

        var medical = CreateCard("erida-records-section-medical",
            CreateRow("humanoid-profile-editor-cd-records-postmortem", _postmortem));

        var allergies = CreateCard("erida-records-section-allergies", CreateAllergenGrid());
        allergies.HorizontalExpand = true;

        var leftColumn = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = (int) Gap,
            Children = { general, security, medical },
        };

        var columns = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = (int) Gap,
            Children = { leftColumn, allergies },
        };

        var typeRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
        };

        foreach (var type in EntryTypes)
        {
            var button = new ShapedButton
            {
                Text = Loc.GetString(GetTypeName(type)),
                ToggleMode = true,
                MinHeight = 32,
            };
            button.AddStyleClass(EridaStyleClass.ButtonTonal);
            button.OnPressed += _ => SelectType(type);
            _typeButtons[type] = button;
            typeRow.AddChild(button);
        }

        typeRow.AddChild(new Control { HorizontalExpand = true });

        _add = new ShapedButton
        {
            Text = Loc.GetString("humanoid-profile-editor-cd-records-add-entry"),
            Icon = EridaIcons.Get("add"),
            MinHeight = 32,
        };
        _add.AddStyleClass(EridaStyleClass.ButtonFilled);
        _add.OnPressed += _ => OpenEntry(GetEntries().Count);
        typeRow.AddChild(_add);

        _entryList = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
        };

        _entryHint = new Label { Margin = new Thickness(4, 0) };
        _entryHint.AddStyleClass(EridaStyleClass.TextMuted);

        var entries = CreateCard("erida-records-section-entries", typeRow, _entryHint, _entryList);

        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            Margin = new Thickness(Gap),
            SeparationOverride = (int) Gap,
            Children = { columns, entries },
        });

        _entryWindow.OnSave += entry =>
        {
            var list = new List<PlayerProvidedCharacterRecords.RecordEntry>(GetEntries());
            if (_editIndex < list.Count)
                list[_editIndex] = entry;
            else
                list.Add(entry);

            SetEntries(list);
        };

        OnVisibilityChanged += _ => _entryWindow.Close();
        SelectType(_entryType);
    }

    /// <summary>
    /// Shows the records of a newly loaded profile.
    /// </summary>
    public void SetRecords(PlayerProvidedCharacterRecords? records)
    {
        _records = records ?? PlayerProvidedCharacterRecords.DefaultRecords();
        _entryWindow.Close();

        _weight.SetText(_records.Weight.ToString(), false);
        _contact.SetText(_records.EmergencyContactName, false);
        _features.SetText(_records.IdentifyingFeatures, false);
        foreach (var (id, box) in _allergens)
        {
            box.Pressed = _records.Allergens.Contains(id);
        }
        UpdateAllergenLimit();
        _postmortem.SetText(_records.PostmortemInstructions, false);
        RefreshEntries();
    }

    private void Change(PlayerProvidedCharacterRecords records)
    {
        records.EnsureValid();
        _records = records;
        RecordsChanged?.Invoke(records);
    }

    private void SelectType(CharacterRecordType type)
    {
        _entryType = type;
        _entryWindow.Close();

        foreach (var (buttonType, button) in _typeButtons)
        {
            button.Pressed = buttonType == type;
        }

        _entryHint.Text = Loc.GetString($"erida-records-hint-{type.ToString().ToLower()}");

        RefreshEntries();
    }

    private void RefreshEntries()
    {
        _entryList.RemoveAllChildren();

        var entries = GetEntries();
        _add.Disabled = entries.Count >= HumanoidCharacterProfile.MaxCharacterRecordEntries;
        if (entries.Count == 0)
        {
            var empty = new Label { Text = Loc.GetString("erida-records-entries-empty"), Margin = new Thickness(4, 6) };
            empty.AddStyleClass(EridaStyleClass.TextMuted);
            _entryList.AddChild(empty);
            return;
        }

        for (var i = 0; i < entries.Count; i++)
        {
            _entryList.AddChild(CreateEntryRow(entries[i], i, entries.Count));
        }
    }

    private Control CreateEntryRow(PlayerProvidedCharacterRecords.RecordEntry entry, int index, int count)
    {
        var open = new ShapedButton
        {
            Text = entry.Title,
            HorizontalExpand = true,
            MinHeight = 32,
            ToolTip = entry.Involved,
        };
        open.AddStyleClass(EridaStyleClass.ButtonListItem);
        open.Content.HorizontalAlignment = HAlignment.Stretch;
        open.Content.Margin = new Thickness(8, 0);
        open.Label.HorizontalExpand = true;
        open.Label.ClipText = true;
        open.OnPressed += _ => OpenEntry(index);

        var up = CreateIconButton("arrow_upward", "humanoid-profile-editor-cd-records-up", () => Move(index, -1));
        up.Disabled = index == 0;
        var down = CreateIconButton("arrow_downward", "humanoid-profile-editor-cd-records-down", () => Move(index, 1));
        down.Disabled = index == count - 1;
        var remove = CreateIconButton("delete", "humanoid-profile-editor-cd-records-remove-entry", () => Remove(index));

        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 4,
            Children = { open, up, down, remove },
        };
    }

    private void OpenEntry(int index)
    {
        var entries = GetEntries();
        _editIndex = index;
        _entryWindow.SetEntry(index < entries.Count
            ? entries[index]
            : new PlayerProvidedCharacterRecords.RecordEntry("", "", ""),
            _entryType);
        _entryWindow.OpenCentered();
    }

    private void Move(int index, int offset)
    {
        var list = new List<PlayerProvidedCharacterRecords.RecordEntry>(GetEntries());
        var target = index + offset;
        if (target < 0 || target >= list.Count)
            return;

        (list[index], list[target]) = (list[target], list[index]);
        SetEntries(list);
    }

    private void Remove(int index)
    {
        var list = new List<PlayerProvidedCharacterRecords.RecordEntry>(GetEntries());
        if (index >= list.Count)
            return;

        _entryWindow.Close();
        list.RemoveAt(index);
        SetEntries(list);
    }

    private List<PlayerProvidedCharacterRecords.RecordEntry> GetEntries()
    {
        return _entryType switch
        {
            CharacterRecordType.Medical => _records.MedicalEntries,
            CharacterRecordType.Security => _records.SecurityEntries,
            _ => _records.EmploymentEntries,
        };
    }

    private void SetEntries(List<PlayerProvidedCharacterRecords.RecordEntry> entries)
    {
        Change(_entryType switch
        {
            CharacterRecordType.Medical => _records.WithMedicalEntries(entries),
            CharacterRecordType.Security => _records.WithSecurityEntries(entries),
            _ => _records.WithEmploymentEntries(entries),
        });
        RefreshEntries();
    }

    private static string GetTypeName(CharacterRecordType type)
    {
        return type switch
        {
            CharacterRecordType.Medical => "department-Medical",
            CharacterRecordType.Security => "department-Security",
            _ => "humanoid-profile-editor-cd-records-employment",
        };
    }

    private GridContainer CreateAllergenGrid()
    {
        var grid = new GridContainer
        {
            Columns = AllergenColumns,
            HSeparationOverride = 4,
            VSeparationOverride = 4,
        };
        var allergens = _prototype.EnumeratePrototypes<AllergenPrototype>()
            .Select(allergen => (allergen.ID, Name: Loc.GetString(allergen.Name)))
            .OrderBy(allergen => allergen.Name);

        foreach (var (id, name) in allergens)
        {
            var box = new CheckBox
            {
                Text = name,
                HorizontalExpand = true,
                MinHeight = RowHeight,
                Margin = new Thickness(0, 0, 12, 0),
            };
            box.OnToggled += args => ToggleAllergen(id, args.Pressed);
            _allergens[id] = box;
            grid.AddChild(box);
        }

        return grid;
    }

    private void ToggleAllergen(ProtoId<AllergenPrototype> id, bool pressed)
    {
        List<ProtoId<AllergenPrototype>> list = [.. _records.Allergens];
        list.Remove(id);
        if (pressed)
            list.Add(id);

        Change(_records.WithAllergens(list));
        UpdateAllergenLimit();
    }

    private void UpdateAllergenLimit()
    {
        var full = _records.Allergens.Count >= PlayerProvidedCharacterRecords.MaxAllergens;
        foreach (var box in _allergens.Values)
        {
            box.Disabled = full && !box.Pressed;
        }
    }

    private LineEdit CreateTextEdit(Func<string, PlayerProvidedCharacterRecords> with)
    {
        var edit = CreateEdit(s => s.Length <= PlayerProvidedCharacterRecords.TextMedLen);
        edit.OnTextChanged += args => Change(with(args.Text));
        return edit;
    }

    private static LineEdit CreateEdit(Func<string, bool> isValid)
    {
        return new LineEdit
        {
            IsValid = isValid,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        };
    }

    private static ShapedButton CreateIconButton(string icon, string tooltip, Action action)
    {
        var button = new ShapedButton
        {
            Icon = EridaIcons.Get(icon),
            ToolTip = Loc.GetString(tooltip),
            SetWidth = 32,
            MinHeight = 32,
        };
        button.AddStyleClass(EridaStyleClass.ButtonGhost);
        button.OnPressed += _ => action();
        return button;
    }

    private static BoxContainer CreateRow(string label, Control field)
    {
        var text = new Label
        {
            Text = Loc.GetString(label),
            MinWidth = LabelWidth,
            VerticalAlignment = VAlignment.Center,
        };

        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            MinHeight = RowHeight,
            SeparationOverride = 6,
            Children = { text, field },
        };
    }

    private static PanelContainer CreateCard(string title, params Control[] content)
    {
        var heading = new Label { Text = Loc.GetString(title) };
        heading.AddStyleClass(EridaStyleClass.TextMuted);

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Children = { heading },
        };

        foreach (var control in content)
        {
            box.AddChild(control);
        }

        var card = new PanelContainer { Children = { box } };
        card.AddStyleClass(EridaStyleClass.VanillaCard);
        return card;
    }
}
