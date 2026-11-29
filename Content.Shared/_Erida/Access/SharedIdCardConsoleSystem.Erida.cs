// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Access.Components;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared.Access.Systems;

public abstract partial class SharedIdCardConsoleSystem
{
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SharedAccessSystem _jobAccess = default!;

    private static readonly ProtoId<DepartmentPrototype> SiliconDepartment = "Silicon";

    public IEnumerable<JobPrototype> GetConsoleJobs()
    {
        var assigned = new HashSet<ProtoId<JobPrototype>>();
        foreach (var department in _prototypes.EnumeratePrototypes<DepartmentPrototype>())
        {
            if (department.ID != SiliconDepartment.Id)
                assigned.UnionWith(department.Roles);
        }

        if (_prototypes.TryIndex(SiliconDepartment, out var silicon))
            assigned.ExceptWith(silicon.Roles);

        return _prototypes.EnumeratePrototypes<JobPrototype>()
            .Where(job => assigned.Contains(job.ID) &&
                job.OverrideConsoleVisibility.GetValueOrDefault(job.SetPreference) &&
                job.ID is not ("IAA" or "Overall" or "Visitor"));
    }

    public HashSet<ProtoId<AccessLevelPrototype>> GetConsoleAccessLevels(EntityUid uid, bool extended)
    {
        if (!TryComp<IdCardConsoleComponent>(uid, out var console))
            return [];

        var levels = new HashSet<ProtoId<AccessLevelPrototype>>(console.AccessLevels);
        if (!console.IncludeJobAccess)
            return levels;

        foreach (var job in GetConsoleJobs())
        {
            foreach (var level in _jobAccess.GetJobAccess(job, extended))
            {
                if (_prototypes.TryIndex(level, out var access) && access.CanAddToIdCard)
                    levels.Add(level);
            }
        }

        return levels;
    }
}
