// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._Erida.PdaRoulette;

[RegisterComponent]
public sealed partial class RouletteCartridgeComponent : Component
{
    public TimeSpan NextInvite;
    public TimeSpan NextAction;
    public bool RefreshPending;
    public string? Notice;
    public bool SpeakerEnabled;
    public EntityUid? SpeakerActor;
    public TimeSpan SpeakerExpires;
    public float MusicGain;
    public float EffectsGain;
    public int MusicTrack;
    public int PlayingTrack = -1;
    public int PlayingGame;
    public float PlayingGain;
    public TimeSpan NextSpeakerMessage;
    public EntityUid? MusicStream;
}
