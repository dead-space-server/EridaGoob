using Content.Shared._Erida.TTS;

namespace Content.Server._CorvaxGoob.TTS;

// ReSharper disable once InconsistentNaming
public sealed partial class TTSSystem
{
    // Erida start
    private string ToSsmlText(
        string text,
        TTSRatePreset rate = TTSSsmlPresets.DefaultRate,
        TTSPitchPreset pitch = TTSSsmlPresets.DefaultPitch)
    {
        var rateAttr = TTSSsmlPresets.ToSsmlValue(rate);
        if (pitch == TTSPitchPreset.Medium)
            return $"<speak><prosody rate=\"{rateAttr}\">{text}</prosody></speak>";

        var pitchAttr = TTSSsmlPresets.ToSsmlValue(pitch);
        return $"<speak><prosody rate=\"{rateAttr}\" pitch=\"{pitchAttr}\">{text}</prosody></speak>";
    }
    // Erida end
}
