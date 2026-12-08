// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Shared._Erida.PdaRoulette;

[CVarDefs]
public sealed class RouletteCVars
{
    public static readonly CVarDef<float> MusicVolume =
        CVarDef.Create("erida.roulette.music_volume", 0.2f, CVar.CLIENTONLY | CVar.ARCHIVE);
    public static readonly CVarDef<float> SoundVolume =
        CVarDef.Create("erida.roulette.sound_volume", 0.5f, CVar.CLIENTONLY | CVar.ARCHIVE);
    public static readonly CVarDef<int> MusicTrack =
        CVarDef.Create("erida.roulette.music_track", 0, CVar.CLIENTONLY | CVar.ARCHIVE);
    public static readonly CVarDef<bool> Speaker =
        CVarDef.Create("erida.roulette.speaker", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}
