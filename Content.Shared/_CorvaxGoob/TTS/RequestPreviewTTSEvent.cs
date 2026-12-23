using Content.Shared._Erida.TTS;
using Robust.Shared.Serialization;

namespace Content.Shared._CorvaxGoob.TTS;

// ReSharper disable once InconsistentNaming
[Serializable, NetSerializable]
// Erida start
public sealed class RequestPreviewTTSEvent(
    string voiceId,
    uint requestId,
    string? text = null,
    TTSRatePreset rate = TTSSsmlPresets.DefaultRate,
    TTSPitchPreset pitch = TTSSsmlPresets.DefaultPitch) : EntityEventArgs
{
    public string VoiceId { get; } = voiceId;
    public uint RequestId { get; } = requestId;
    public string? Text { get; } = text;
    public TTSRatePreset Rate { get; } = rate;
    public TTSPitchPreset Pitch { get; } = pitch;
}
// Erida end
