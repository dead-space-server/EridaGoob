// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._Erida.Access.UI;

public sealed class EridaIdCardPresetPicker : ContainerButton
{
    private const int PopupWidth = 350;

    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IEntitySystemManager _systems = default!;

    private static readonly ProtoId<DepartmentPrototype> CommandDepartment = "Command";
    private static readonly ProtoId<DepartmentPrototype> CivilianDepartment = "Civilian";
    private static readonly ProtoId<JobPrototype> RadioHostJob = "RadioHost";

    private readonly Label _title = new()
    {
        HorizontalExpand = true,
        ClipText = true,
        VerticalAlignment = VAlignment.Center,
        FontColorOverride = Color.White,
    };
    private readonly TextureRect _icon = CreateIcon();
    private readonly LineEdit _search = new() { HorizontalExpand = true };
    private readonly BoxContainer _list = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6 };
    private readonly Label _empty = new() { HorizontalAlignment = HAlignment.Center };
    private readonly List<(BoxContainer Section, List<(string Name, ContainerButton Button)> Rows)> _sections = [];
    private readonly Popup _popup;

    public event Action<JobPrototype>? OnSelected;

    public EridaIdCardPresetPicker()
    {
        IoCManager.InjectDependencies(this);
        AddStyleClass(StyleClassButton);
        MinHeight = 27;
        AddChild(new BoxContainer
        {
            Margin = new Thickness(6, 0),
            SeparationOverride = 5,
            Children = { _icon, _title, new Label { Text = "▾", VerticalAlignment = VAlignment.Center } },
        });

        _search.PlaceHolder = Loc.GetString("erida-id-console-search-job");
        _search.OnTextChanged += _ => FilterRows();
        _empty.Text = Loc.GetString("erida-id-console-no-jobs");
        _popup = new Popup
        {
            Children =
            {
                new PanelContainer
                {
                    StyleClasses = { StyleClass.PanelDark },
                    SetWidth = PopupWidth,
                    Children =
                    {
                        new BoxContainer
                        {
                            Orientation = BoxContainer.LayoutOrientation.Vertical,
                            Margin = new Thickness(7),
                            SeparationOverride = 5,
                            Children =
                            {
                                _search,
                                new ScrollContainer
                                {
                                    HScrollEnabled = false,
                                    ReturnMeasure = true,
                                    ReserveScrollbarSpace = true,
                                    MaxHeight = 325,
                                    Children = { _list },
                                },
                                _empty,
                            },
                        },
                    },
                },
            },
        };
        _popup.OnPopupHide += _popup.Orphan;
        OnPressed += _ => OpenPopup();
        Select(null);
    }

    public void SetJobs(IEnumerable<JobPrototype> jobs)
    {
        _list.RemoveAllChildren();
        _sections.Clear();
        var remaining = jobs.OrderBy(job => job.LocalizedName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(job => job.ID, StringComparer.Ordinal)
            .ToList();

        var departments = _prototypes.EnumeratePrototypes<DepartmentPrototype>()
            .OrderBy(department => department.ID != CommandDepartment.Id)
            .ThenByDescending(department => department.Primary)
            .ThenBy(department => department, DepartmentUIComparer.Instance);

        foreach (var department in departments)
        {
            var roles = remaining.Where(job => job.ID == RadioHostJob.Id
                ? department.ID == CivilianDepartment.Id
                : department.Roles.Contains(job.ID)).ToArray();
            if (roles.Length == 0)
                continue;

            AddSection(Loc.GetString(department.Name), roles);
            foreach (var job in roles)
                remaining.Remove(job);
        }

        FilterRows();
    }

    public void Select(JobPrototype? job)
    {
        _title.Text = job?.LocalizedName ?? Loc.GetString("erida-id-console-choose-preset");
        ToolTip = job?.LocalizedName;
        SetIcon(_icon, job?.Icon);
    }

    private void AddSection(string title, IEnumerable<JobPrototype> jobs)
    {
        var section = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 2,
            HorizontalExpand = true,
        };
        section.AddChild(new Label { Text = title, FontColorOverride = Color.White, StyleClasses = { StyleClass.LabelSubText } });
        List<(string, ContainerButton)> rows = [];
        foreach (var job in jobs)
        {
            var icon = CreateIcon();
            SetIcon(icon, job.Icon);
            var label = new RichTextLabel { HorizontalExpand = true, MaxWidth = 290 };
            label.SetMessage(job.LocalizedName, Color.White);
            var button = new ContainerButton
            {
                MinHeight = 25,
                HorizontalExpand = true,
                ToolTip = job.LocalizedName,
                StyleClasses = { StyleClassButton },
                Children =
                {
                    new BoxContainer
                    {
                        Margin = new Thickness(6, 1),
                        SeparationOverride = 6,
                        Children = { icon, label },
                    },
                },
            };
            button.OnPressed += _ =>
            {
                _popup.Close();
                OnSelected?.Invoke(job);
            };
            rows.Add((job.LocalizedName, button));
            section.AddChild(button);
        }

        _sections.Add((section, rows));
        _list.AddChild(section);
    }

    private void FilterRows()
    {
        var query = _search.Text.Trim();
        var any = false;
        foreach (var (section, rows) in _sections)
        {
            var sectionVisible = false;
            foreach (var (name, button) in rows)
            {
                button.Visible = name.Contains(query, StringComparison.CurrentCultureIgnoreCase);
                sectionVisible |= button.Visible;
            }

            section.Visible = sectionVisible;
            any |= sectionVisible;
        }

        _empty.Visible = !any;
    }

    private void OpenPopup()
    {
        if (Root == null)
            return;

        _search.Text = string.Empty;
        FilterRows();
        Root.ModalRoot.AddChild(_popup);
        var position = GlobalPosition;
        _popup.Open(UIBox2.FromDimensions(position + new Vector2(0, Height + 2), new Vector2(PopupWidth, 0)),
            altPosUp: position);
        _search.GrabKeyboardFocus();
    }

    protected override void ExitedTree()
    {
        _popup.Close();
        base.ExitedTree();
    }

    private static TextureRect CreateIcon() => new()
    {
        SetSize = new Vector2(16, 16),
        TextureScale = new Vector2(2, 2),
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        VerticalAlignment = VAlignment.Center,
    };

    private void SetIcon(TextureRect rect, ProtoId<JobIconPrototype>? id)
    {
        rect.Texture = id is { } value && _prototypes.TryIndex(value, out var icon)
            ? _systems.GetEntitySystem<SpriteSystem>().Frame0(icon.Icon)
            : null;
        rect.Visible = rect.Texture != null;
    }
}
