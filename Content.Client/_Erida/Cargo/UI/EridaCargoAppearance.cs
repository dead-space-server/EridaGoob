// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Access;
using Content.Shared.Access.Components;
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

    private readonly Dictionary<string, (Color[] Colors, string? Tooltip)> _accessStyles = new();

    public static string? CategoryDepartment(string? category)
    {
        return category switch
        {
            "cargoproduct-category-name-armory" or "cargoproduct-category-name-security" => "Security",
            "cargoproduct-category-name-atmospherics" or "cargoproduct-category-name-engineering" => "Engineering",
            "cargoproduct-category-name-cargo" or "cargoproduct-category-name-materials"
                or "cargoproduct-category-name-shuttle" => "Cargo",
            "cargoproduct-category-name-emergency" or "cargoproduct-category-name-medical" => "Medical",
            "cargoproduct-category-name-circuitboards" or "cargoproduct-category-name-science" => "Science",
            "" or "cargoproduct-category-name-food" or "cargoproduct-category-name-fun"
                or "cargoproduct-category-name-hydroponics" or "cargoproduct-category-name-livestock"
                or "cargoproduct-category-name-service" => "Service",
            _ => null,
        };
    }

    public JobIconPrototype? AccountIcon(string account)
    {
        var jobId = account switch
        {
            "Cargo" => "CargoTechnician",
            "Engineering" => "StationEngineer",
            "Medical" => "MedicalDoctor",
            "Science" => "Scientist",
            "Security" => "SecurityOfficer",
            "Service" => "ServiceWorker",
            _ => null,
        };

        return jobId != null && prototypes.TryIndex<JobPrototype>(jobId, out var job) &&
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
        var key = access.Id switch
        {
            "Research" => "science",
            "External" => "engineering",
            _ => access.Id.ToLowerInvariant(),
        };
        if (PaletteColor(key) is { } color)
            return color;

        foreach (var group in prototypes.EnumeratePrototypes<AccessGroupPrototype>())
        {
            if (!group.Tags.Contains(access))
                continue;

            var groupKey = group.ID == "Research" ? "science" : group.ID.ToLowerInvariant();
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
