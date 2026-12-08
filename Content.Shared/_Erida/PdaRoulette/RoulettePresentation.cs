// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Erida.PdaRoulette;

/// <summary>Shared timing for authoritative action locks, UI feedback and positional PDA audio.</summary>
public static class RoulettePresentation
{
    public const string AudioRoot = "/Audio/_Erida/PdaRoulette/";

    public const int MaxItems = 8;
    public static readonly string[] Tracks = { "room", "techno", "overdose", "jungle", "70k", "koni" };

    public static string MusicPath(int track) => AudioRoot + "music_" + Tracks[Math.Clamp(track, 0, Tracks.Length - 1)] + ".ogg";
    public static string MusicKey(int track) => "roulette-track-" + Tracks[track];

    public static double Duration(RouletteCueType type) => type switch
    {
        // Item clips are compressed in time by 1.25, matching these action locks.
        RouletteCueType.Magnifier => 3.666750,
        RouletteCueType.Beer => 3.998000,
        RouletteCueType.Cigarettes => 2.203813,
        RouletteCueType.Saw => 4.097938,
        RouletteCueType.Handcuffs => 3.262656,
        RouletteCueType.Live => 0.85,
        RouletteCueType.Blank => 0.5,
        RouletteCueType.Reload => 3.0,
        RouletteCueType.RoundStart => 0.6,
        RouletteCueType.RoundWon => 1.2,
        RouletteCueType.MatchWon => 1.5,
        RouletteCueType.Intro => 1.5,
        RouletteCueType.Aim => 2.0,
        RouletteCueType.Pass => 0.45,
        RouletteCueType.Death => 0.85,
        RouletteCueType.Revive => 2.3,
        _ => 0.5,
    };

    public static string? Sound(RouletteCueType type) => type switch
    {
        RouletteCueType.Live => "shot_live",
        RouletteCueType.Blank => "shot_blank",
        RouletteCueType.Reload => "rack",
        RouletteCueType.Magnifier => "use_magnifier",
        RouletteCueType.Beer => "use_beer",
        RouletteCueType.Cigarettes => "use_cigarettes",
        RouletteCueType.Saw => "use_saw",
        RouletteCueType.Handcuffs => "use_handcuffs",
        RouletteCueType.RoundStart => "round_start",
        RouletteCueType.MatchWon => "victory",
        RouletteCueType.Pass => "gun_pass",
        RouletteCueType.Death => "death",
        RouletteCueType.Revive => "revive",
        _ => null,
    };

    public static double SoundDelay(RouletteCueType type) => type is RouletteCueType.Live or RouletteCueType.Blank
        ? Duration(type) * Impact(type) : 0;

    public static float Impact(RouletteCueType type) => type is RouletteCueType.Live or RouletteCueType.Blank
        ? 0.12f : IsItem(type) ? 0.75f : 0;

    public static bool IsItem(RouletteCueType type) => type is RouletteCueType.Magnifier or RouletteCueType.Beer
        or RouletteCueType.Cigarettes or RouletteCueType.Saw or RouletteCueType.Handcuffs;
}
