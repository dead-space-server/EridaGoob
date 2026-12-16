// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared.Access.Systems;

public abstract partial class SharedAccessSystem
{
    public HashSet<ProtoId<AccessLevelPrototype>> GetJobAccess(JobPrototype job, bool extended)
    {
        HashSet<ProtoId<AccessLevelPrototype>> tags = [.. job.Access];
        AddGroupsTo(tags, job.AccessGroups);
        if (extended)
        {
            tags.UnionWith(job.ExtendedAccess);
            AddGroupsTo(tags, job.ExtendedAccessGroups);
        }

        return tags;
    }

    private void AddGroupsTo(HashSet<ProtoId<AccessLevelPrototype>> tags,
        IEnumerable<ProtoId<AccessGroupPrototype>> groups)
    {
        foreach (var group in groups)
        {
            if (_prototypeManager.Resolve<AccessGroupPrototype>(group, out var prototype))
                tags.UnionWith(prototype.Tags);
        }
    }
}
