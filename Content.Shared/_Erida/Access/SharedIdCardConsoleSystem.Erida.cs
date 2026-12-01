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
    private static readonly HashSet<ProtoId<JobPrototype>> HiddenJobs = ["IAA", "Overall", "Visitor"];

    private JobPrototype[]? _consoleJobs;
    private HashSet<ProtoId<AccessLevelPrototype>>? _jobLevels;
    private HashSet<ProtoId<AccessLevelPrototype>>? _extendedJobLevels;

    [SubscribeLocalEvent]
    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<JobPrototype>() ||
            args.WasModified<DepartmentPrototype>() ||
            args.WasModified<AccessLevelPrototype>() ||
            args.WasModified<AccessGroupPrototype>())
        {
            ResetConsoleCache();
        }
    }

    /// <summary>
    /// BUIs get prototype reloads before entity systems, so a console window resets the cache itself before rebuilding.
    /// </summary>
    public void ResetConsoleCache()
    {
        _consoleJobs = null;
        _jobLevels = null;
        _extendedJobLevels = null;
    }

    public IEnumerable<JobPrototype> GetConsoleJobs()
    {
        if (_consoleJobs != null)
            return _consoleJobs;

        HashSet<ProtoId<JobPrototype>> assigned = [];
        foreach (var department in _prototypes.EnumeratePrototypes<DepartmentPrototype>())
        {
            if (department.ID != SiliconDepartment.Id)
                assigned.UnionWith(department.Roles);
        }

        if (_prototypes.TryIndex(SiliconDepartment, out var silicon))
            assigned.ExceptWith(silicon.Roles);

        _consoleJobs = _prototypes.EnumeratePrototypes<JobPrototype>()
            .Where(job => assigned.Contains(job.ID) &&
                job.OverrideConsoleVisibility.GetValueOrDefault(job.SetPreference) &&
                !HiddenJobs.Contains(job.ID))
            .ToArray();
        return _consoleJobs;
    }

    public HashSet<ProtoId<AccessLevelPrototype>> GetConsoleAccessLevels(EntityUid uid, bool extended)
    {
        if (!TryComp<IdCardConsoleComponent>(uid, out var console))
            return [];

        HashSet<ProtoId<AccessLevelPrototype>> levels = [.. console.AccessLevels];
        if (console.IncludeJobAccess)
            levels.UnionWith(GetJobLevels(extended));

        return levels;
    }

    private HashSet<ProtoId<AccessLevelPrototype>> GetJobLevels(bool extended)
    {
        var cached = extended ? _extendedJobLevels : _jobLevels;
        if (cached != null)
            return cached;

        cached = [];
        foreach (var job in GetConsoleJobs())
        {
            foreach (var level in _jobAccess.GetJobAccess(job, extended))
            {
                if (_prototypes.TryIndex(level, out var access) && access.CanAddToIdCard)
                    cached.Add(level);
            }
        }

        if (extended)
            _extendedJobLevels = cached;
        else
            _jobLevels = cached;

        return cached;
    }
}
