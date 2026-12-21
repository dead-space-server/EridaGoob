// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Content.Shared.Verbs;

namespace Content.Shared.Pinpointer;

public abstract partial class SharedPinpointerSystem
{
    [SubscribeLocalEvent]
    private void OnGetUtilityVerbs(Entity<PinpointerComponent> ent, ref GetVerbsEvent<UtilityVerb> args)
    {
        if (!args.CanInteract
            || !args.CanAccess
            || !ent.Comp.CanRetarget
            || ent.Comp.IsActive)
            return;

        if (Whitelist.IsWhitelistFail(ent.Comp.RetargetingWhitelist, args.Target)
            || Whitelist.IsWhitelistPass(ent.Comp.RetargetingBlacklist, args.Target))
            return;

        var target = args.Target;
        var user = args.User;
        args.Verbs.Add(new UtilityVerb
        {
            Act = () => TryRetarget(ent, user, target),
            IconEntity = GetNetEntity(ent.Owner),
            Text = Loc.GetString("pinpointer-verb-link"),
        });
    }

    private void TryRetarget(Entity<PinpointerComponent> ent, EntityUid user, EntityUid target)
    {
        var (uid, component) = ent;
        if (Whitelist.IsWhitelistFail(component.RetargetingWhitelist, target)
            || Whitelist.IsWhitelistPass(component.RetargetingBlacklist, target))
            return;

        component.Targets.Clear();
        component.Targets.Add(target);
        _adminLogger.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(user):player} set target of {ToPrettyString(uid):pinpointer} to {ToPrettyString(target):target}");
        if (component.UpdateTargetName)
            component.TargetName = Identity.Name(target, EntityManager);

        _popup.PopupPredicted(Loc.GetString("pinpointer-link-success"), uid, user);
    }
}
