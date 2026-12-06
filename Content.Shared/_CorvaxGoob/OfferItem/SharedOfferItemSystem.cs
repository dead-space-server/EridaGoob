// erida edit
using Content.Shared._CorvaxNext.Alert.Click;
using Content.Shared.Alert;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._CorvaxGoob.OfferItem;

public abstract partial class SharedOfferItemSystem : EntitySystem
{
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly INetManager _net = default!;

    protected static readonly ProtoId<AlertPrototype> OfferAlert = "Offer";

    public override void Initialize()
    {
        SubscribeLocalEvent<OfferItemComponent, InteractUsingEvent>(SetInReceiveMode);
        SubscribeLocalEvent<OfferItemComponent, MoveEvent>(OnMove);

        InitializeInteractions();

        SubscribeLocalEvent<OfferItemComponent, AcceptOfferAlertEvent>(OnClickAlertEvent);
    }

    private void OnClickAlertEvent(Entity<OfferItemComponent> ent, ref AcceptOfferAlertEvent ev)
    {
        if (ev.Handled)
            return;

        if (ev.AlertId != OfferAlert)
            return;

        ev.Handled = true;

        Receive(ent!);
    }
    /// <summary>
    /// Accepting the offer and receive item
    /// </summary>
    public void Receive(Entity<OfferItemComponent?> ent)
    {
        if (!_timing.IsFirstTimePredicted)
            return;

        if (!Resolve(ent, ref ent.Comp))
            return;

        ClearDeleted((ent, ent.Comp));

        if (!TryComp<OfferItemComponent>(ent.Comp.Target, out var offerItem))
            return;

        ClearDeleted((ent.Comp.Target.Value, offerItem));

        if (offerItem.Hand is null)
            return;

        if (ent.Comp.Target is null)
            return;

        if (!TryComp<HandsComponent>(ent, out var hands))
            return;

        if (offerItem.Item is not null)
        {
            if (!_hands.TryPickup(ent, offerItem.Item.Value, handsComp: hands))
            {
                _popup.PopupClient(Loc.GetString("offer-item-full-hand"), ent, ent);
                return;
            }

            _popup.PopupClient(Loc.GetString("offer-item-give",
                ("item", Identity.Entity(offerItem.Item.Value, EntityManager)),
                ("target", Identity.Entity(ent, EntityManager))), ent.Comp.Target.Value, ent.Comp.Target.Value);

            _popup.PopupPredicted(Loc.GetString("offer-item-give-other",
                    ("user", Identity.Entity(ent.Comp.Target.Value, EntityManager)),
                    ("item", Identity.Entity(offerItem.Item.Value, EntityManager)),
                    ("target", Identity.Entity(ent, EntityManager))),
                ent.Comp.Target.Value,
                ent);
        }

        offerItem.Item = null;
        Dirty(ent);
        UnReceive(ent, ent, offerItem);
    }

    private void SetInReceiveMode(EntityUid uid, OfferItemComponent component, InteractUsingEvent args)
    {
        if (!TryComp<OfferItemComponent>(args.User, out var offerItem))
            return;

        ClearDeleted((uid, component));
        ClearDeleted((args.User, offerItem));

        if (args.User == uid || component.IsInReceiveMode || !offerItem.IsInOfferMode || offerItem.IsInReceiveMode && offerItem.Target != uid)
            return;

        component.IsInReceiveMode = true;
        component.Target = args.User;

        Dirty(uid, component);

        offerItem.Target = uid;
        offerItem.IsInOfferMode = false;

        Dirty(args.User, offerItem);

        if (offerItem.Item == null)
            return;

        _popup.PopupPredicted(Loc.GetString("offer-item-try-give",
            ("item", Identity.Entity(offerItem.Item.Value, EntityManager)),
            ("target", Identity.Entity(uid, EntityManager))), component.Target.Value, component.Target.Value);
        _popup.PopupClient(Loc.GetString("offer-item-try-give-target",
            ("user", Identity.Entity(component.Target.Value, EntityManager)),
            ("item", Identity.Entity(offerItem.Item.Value, EntityManager))), component.Target.Value, uid);

        args.Handled = true;
    }

    private void OnMove(EntityUid uid, OfferItemComponent component, MoveEvent args)
    {
        if (ClearDeleted((uid, component)))
        {
            UnOffer(uid, component);
            return;
        }

        if (component.Target is null ||
            _transform.InRange(args.NewPosition,
                Transform(component.Target.Value).Coordinates,
                component.MaxOfferDistance)
            )
            return;

        UnOffer(uid, component);
    }

    /// <summary>
    /// Resets the <see cref="OfferItemComponent"/> of the user and the target
    /// </summary>
    protected void UnOffer(EntityUid uid, OfferItemComponent component)
    {
        ClearDeleted((uid, component));

        if (component.Target is { } target && TryComp<OfferItemComponent>(target, out var offerItem))
        {
            ClearDeleted((target, offerItem));

            if (component.Item is { } item)
                PopupOfferCancelled(uid, target, item);
            else if (offerItem.Item is { } targetItem)
                PopupOfferCancelled(target, uid, targetItem);

            offerItem.IsInOfferMode = false;
            offerItem.IsInReceiveMode = false;
            offerItem.Hand = null;
            offerItem.Target = null;
            offerItem.Item = null;

            Dirty(target, offerItem);
        }

        component.IsInOfferMode = false;
        component.IsInReceiveMode = false;
        component.Hand = null;
        component.Target = null;
        component.Item = null;

        Dirty(uid, component);
    }

    /// <summary>
    /// Cancels the transfer of the item
    /// </summary>
    protected void UnReceive(EntityUid uid, OfferItemComponent? component = null, OfferItemComponent? offerItem = null)
    {
        if (component is null && !TryComp(uid, out component))
            return;

        ClearDeleted((uid, component));

        if (component.Target is not { } offerer)
            return;

        if (offerItem is null && !TryComp(offerer, out offerItem))
            return;

        // The caller may pass the offering side directly, so ClearDeleted never ran on it.
        if (offerItem.Item is { } item && !TerminatingOrDeleted(item))
            PopupOfferCancelled(offerer, uid, item);

        if (!offerItem.IsInReceiveMode)
        {
            offerItem.Target = null;
            component.Target = null;
        }

        offerItem.Item = null;
        offerItem.Hand = null;
        component.IsInReceiveMode = false;

        Dirty(uid, component);
        Dirty(offerer, offerItem);
    }

    /// <summary>
    /// Offers are also cancelled from the server-only update, where client popups never show.
    /// </summary>
    private void PopupOfferCancelled(EntityUid offerer, EntityUid receiver, EntityUid item)
    {
        if (_net.IsClient)
            return;

        _popup.PopupEntity(Loc.GetString("offer-item-no-give",
            ("item", Identity.Entity(item, EntityManager)),
            ("target", Identity.Entity(receiver, EntityManager))), offerer, offerer);
        _popup.PopupEntity(Loc.GetString("offer-item-no-give-target",
            ("user", Identity.Entity(offerer, EntityManager)),
            ("item", Identity.Entity(item, EntityManager))), offerer, receiver);
    }

    /// <summary>
    /// Forgets the offered item once it is deleted and cancels the offer once the partner is deleted.
    /// Reading the name or transform of a deleted entity crashes the server.
    /// </summary>
    /// <returns>True if a reference was cleared.</returns>
    protected bool ClearDeleted(Entity<OfferItemComponent> ent)
    {
        var changed = false;

        if (ent.Comp.Item is { } item && TerminatingOrDeleted(item))
        {
            ent.Comp.Item = null;
            changed = true;
        }

        // Without a partner the offer cannot finish, and a stuck receive mode blocks new offers.
        if (ent.Comp.Target is { } target && TerminatingOrDeleted(target))
        {
            ent.Comp.IsInOfferMode = false;
            ent.Comp.IsInReceiveMode = false;
            ent.Comp.Hand = null;
            ent.Comp.Target = null;
            ent.Comp.Item = null;
            changed = true;
        }

        if (changed)
            Dirty(ent);

        return changed;
    }

    /// <summary>
    /// Returns true if <see cref="OfferItemComponent.IsInOfferMode"/> = true
    /// </summary>
    protected bool IsInOfferMode(EntityUid? entity, OfferItemComponent? component = null)
    {
        return entity is not null && Resolve(entity.Value, ref component, false) && component.IsInOfferMode;
    }
}
