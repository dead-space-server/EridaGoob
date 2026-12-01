// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Decals;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._Erida.Cargo.UI;

internal sealed class EridaCargoAppearance(IPrototypeManager prototypes, IComponentFactory components)
{
    private static readonly ProtoId<ColorPalettePrototype> DepartmentalPalette = "Departmental";
    private static readonly ProtoId<AccessLevelPrototype> ResearchAccess = "Research";
    private static readonly ProtoId<AccessLevelPrototype> ExternalAccess = "External";
    private static readonly ProtoId<AccessGroupPrototype> ResearchGroup = "Research";

    private static readonly Dictionary<string, string> CategoryDepartments = new()
    {
        ["cargoproduct-category-name-armory"] = "Security",
        ["cargoproduct-category-name-security"] = "Security",
        ["cargoproduct-category-name-atmospherics"] = "Engineering",
        ["cargoproduct-category-name-engineering"] = "Engineering",
        ["cargoproduct-category-name-cargo"] = "Cargo",
        ["cargoproduct-category-name-materials"] = "Cargo",
        ["cargoproduct-category-name-shuttle"] = "Cargo",
        ["cargoproduct-category-name-emergency"] = "Medical",
        ["cargoproduct-category-name-medical"] = "Medical",
        ["cargoproduct-category-name-circuitboards"] = "Science",
        ["cargoproduct-category-name-science"] = "Science",
        [""] = "Service",
        ["cargoproduct-category-name-food"] = "Service",
        ["cargoproduct-category-name-fun"] = "Service",
        ["cargoproduct-category-name-hydroponics"] = "Service",
        ["cargoproduct-category-name-livestock"] = "Service",
        ["cargoproduct-category-name-service"] = "Service",
    };

    private static readonly Dictionary<ProtoId<CargoAccountPrototype>, ProtoId<JobPrototype>> AccountJobs = new()
    {
        ["Cargo"] = "CargoTechnician",
        ["Engineering"] = "StationEngineer",
        ["Medical"] = "MedicalDoctor",
        ["Science"] = "Scientist",
        ["Security"] = "SecurityOfficer",
        ["Service"] = "ServiceWorker",
    };

    private readonly Dictionary<string, (Color[] Colors, string? Tooltip)> _accessStyles = [];

    public static string? CategoryDepartment(string? category)
    {
        return category != null && CategoryDepartments.TryGetValue(category, out var department) ? department : null;
    }

    public JobIconPrototype? AccountIcon(ProtoId<CargoAccountPrototype> account)
    {
        return AccountJobs.TryGetValue(account, out var jobId) && prototypes.TryIndex(jobId, out var job) &&
            prototypes.TryIndex(job.Icon, out var icon) ? icon : null;
    }

    public Color DepartmentColor(string? department)
    {
        return department != null && PaletteColor(department.ToLowerInvariant()) is { } color ? color : Color.Gray;
    }

    public string? SetAccessMarks(BoxContainer marks, EntityPrototype prototype)
    {
        if (!_accessStyles.TryGetValue(prototype.ID, out var style))
        {
            style = GetAccessStyle(prototype);
            _accessStyles.Add(prototype.ID, style);
        }

        foreach (var color in style.Colors)
        {
            marks.AddChild(new PanelContainer
            {
                VerticalExpand = true,
                MouseFilter = Control.MouseFilterMode.Ignore,
                PanelOverride = new StyleBoxFlat { BackgroundColor = color },
            });
        }

        return style.Tooltip;
    }

    private (Color[] Colors, string? Tooltip) GetAccessStyle(EntityPrototype prototype)
    {
        if (!prototype.TryComp(out AccessReaderComponent? reader, components) ||
            !reader.Enabled || reader.ContainerAccessProvider != null)
            return ([], null);

        var accessLists = reader.AccessLists;
        if (accessLists.Count == 0 || accessLists.Any(group => group.Count == 0))
            return ([], null);

        var accesses = accessLists.SelectMany(group => group)
            .Distinct()
            .OrderBy(access => access.Id, StringComparer.Ordinal)
            .ToArray();
        var names = accesses.Select(access => prototypes.TryIndex(access, out var level)
            ? level.GetAccessLevelName()
            : access.Id);
        var colors = accesses.Select(AccessColor).Distinct().ToArray();
        return (colors, Loc.GetString("erida-cargo-product-access", ("access", string.Join(", ", names))));
    }

    private Color AccessColor(ProtoId<AccessLevelPrototype> access)
    {
        var key = access == ResearchAccess ? "science"
            : access == ExternalAccess ? "engineering"
            : access.Id.ToLowerInvariant();
        if (PaletteColor(key) is { } color)
            return color;

        foreach (var group in prototypes.EnumeratePrototypes<AccessGroupPrototype>())
        {
            if (!group.Tags.Contains(access))
                continue;

            var groupKey = group.ID == ResearchGroup.Id ? "science" : group.ID.ToLowerInvariant();
            if (PaletteColor(groupKey) is { } groupColor)
                return groupColor;
        }

        return Color.Gray;
    }

    private Color? PaletteColor(string key)
    {
        if (prototypes.TryIndex(DepartmentalPalette, out var palette) && palette.Colors.TryGetValue(key, out var color))
            return color.WithAlpha(1f);

        return null;
    }
}
