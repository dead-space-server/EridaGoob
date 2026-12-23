// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._Erida.TTS;

/// <summary>
/// Discrete SSML speech rate presets supported by the TTS API.
/// </summary>
[Serializable, NetSerializable]
public enum TTSRatePreset : byte
{
    Slow = 0,
    Medium = 1,
    Fast = 2,
}

/// <summary>
/// Discrete SSML speech pitch presets supported by the TTS API.
/// </summary>
[Serializable, NetSerializable]
public enum TTSPitchPreset : byte
{
    XLow = 0,
    Low = 1,
    Medium = 2,
    High = 3,
    XHigh = 4,
}

/// <summary>
/// Helpers for validating and formatting TTS SSML prosody presets.
/// </summary>
public static class TTSSsmlPresets
{
    public const TTSRatePreset DefaultRate = TTSRatePreset.Fast;
    public const TTSPitchPreset DefaultPitch = TTSPitchPreset.Medium;

    public static TTSRatePreset ClampRate(TTSRatePreset rate)
    {
        return Enum.IsDefined(rate) ? rate : DefaultRate;
    }

    public static TTSPitchPreset ClampPitch(TTSPitchPreset pitch)
    {
        return Enum.IsDefined(pitch) ? pitch : DefaultPitch;
    }

    public static string ToSsmlValue(TTSRatePreset rate)
    {
        return rate switch
        {
            TTSRatePreset.Slow => "slow",
            TTSRatePreset.Medium => "medium",
            _ => "fast",
        };
    }

    public static string ToSsmlValue(TTSPitchPreset pitch)
    {
        return pitch switch
        {
            TTSPitchPreset.XLow => "x-low",
            TTSPitchPreset.Low => "low",
            TTSPitchPreset.High => "high",
            TTSPitchPreset.XHigh => "x-high",
            _ => "medium",
        };
    }
}
