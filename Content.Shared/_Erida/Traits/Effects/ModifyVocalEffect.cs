// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._DV.Traits.Effects;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid;
using Content.Shared.Speech.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._Erida.Traits.Effects;

public sealed partial class ModifyVocalEffect : BaseTraitEffect
{
    [DataField(required: true)]
    public Dictionary<Sex, ProtoId<EmoteSoundsPrototype>> Sounds = [];

    public override void Apply(TraitEffectContext ctx)
    {
        var vocal = ctx.EntMan.EnsureComponent<VocalComponent>(ctx.Player);
        vocal.Sounds = new Dictionary<Sex, ProtoId<EmoteSoundsPrototype>>(Sounds);

        var ev = new SoundsChangedEvent();
        ctx.EntMan.EventBus.RaiseLocalEvent(ctx.Player, ref ev);
        ctx.EntMan.Dirty(ctx.Player, vocal);
    }
}
