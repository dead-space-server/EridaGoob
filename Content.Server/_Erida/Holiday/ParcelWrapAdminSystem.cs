// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Shared._Erida.Holiday;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared.ParcelWrap.Components;

namespace Content.Server._Erida.Holiday;

/// <summary>
/// Logs all parcel and gift wrap/unwrap actions to admin logs and lets active admin ghosts inspect wrapped contents.
/// </summary>
public sealed partial class ParcelWrapAdminSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _adminManager = default!;

    [SubscribeLocalEvent]
    private void OnParcelWrapped(Entity<WrappedParcelComponent> ent, ref ParcelWrappedEvent args)
    {
        _adminLog.Add(LogType.Storage,
            LogImpact.Low,
            $"{ToPrettyString(args.User):user} wrapped {ToPrettyString(args.Target):target} into {ToPrettyString(ent.Owner):parcel} using {ToPrettyString(args.Wrapper):wrapper}");
    }

    [SubscribeLocalEvent]
    private void OnParcelUnwrapped(Entity<WrappedParcelComponent> ent, ref ParcelUnwrappedEvent args)
    {
        if (args.User is { } user)
        {
            if (args.Contents is { } contents)
            {
                _adminLog.Add(LogType.Storage,
                    LogImpact.Low,
                    $"{ToPrettyString(user):user} unwrapped {ToPrettyString(ent.Owner):parcel} containing {ToPrettyString(contents):contents}");
            }
            else
            {
                _adminLog.Add(LogType.Storage,
                    LogImpact.Low,
                    $"{ToPrettyString(user):user} unwrapped empty {ToPrettyString(ent.Owner):parcel}");
            }

            return;
        }

        if (args.Contents is { } dropped)
        {
            _adminLog.Add(LogType.Storage,
                LogImpact.Low,
                $"{ToPrettyString(ent.Owner):parcel} was destroyed, releasing {ToPrettyString(dropped):contents}");
        }
        else
        {
            _adminLog.Add(LogType.Storage,
                LogImpact.Low,
                $"{ToPrettyString(ent.Owner):parcel} was destroyed while empty");
        }
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<WrappedParcelComponent> ent, ref ExaminedEvent args)
    {
        if (!TryComp<GhostComponent>(args.Examiner, out var ghost)
            || !ghost.CanGhostInteract
            || !_adminManager.IsAdmin(args.Examiner))
            return;

        if (ent.Comp.Contents?.ContainedEntity is not { } contained)
            return;

        args.PushText(Loc.GetString("parcel-wrap-admin-contains", ("name", Name(contained))));
    }
}
