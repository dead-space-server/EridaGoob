// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._DV.Traits.Effects;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Speech;
using Robust.Shared.Prototypes;

namespace Content.Shared._Erida.Traits.Effects;

public sealed partial class ModifySpeechEffect : BaseTraitEffect
{
    [DataField]
    public ProtoId<SpeechSoundsPrototype>? SpeechSounds;

    [DataField]
    public ProtoId<SpeechVerbPrototype>? SpeechVerb;

    [DataField]
    public List<ProtoId<EmotePrototype>> AllowedEmotes = [];

    public override void Apply(TraitEffectContext ctx)
    {
        var speech = ctx.EntMan.EnsureComponent<SpeechComponent>(ctx.Player);

        if (SpeechSounds != null)
            speech.SpeechSounds = SpeechSounds;

        if (SpeechVerb != null)
            speech.SpeechVerb = SpeechVerb.Value;

        foreach (var emote in AllowedEmotes)
        {
            if (!speech.AllowedEmotes.Contains(emote))
                speech.AllowedEmotes.Add(emote);
        }

        ctx.EntMan.Dirty(ctx.Player, speech);
    }
}
