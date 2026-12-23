using Content.Shared._Erida.TTS;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._CorvaxGoob.TTS;

/// <summary>
/// Apply TTS for entity chat say messages
/// </summary>
[RegisterComponent, NetworkedComponent]
// ReSharper disable once InconsistentNaming
public sealed partial class TTSComponent : Component
{
    /// <summary>
    /// Prototype of used voice for TTS.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite)]
    [DataField("voice")]
    public ProtoId<TTSVoicePrototype>? VoicePrototypeId { get; set; } = "Monolith2";

    /// <summary>
    /// Pitch of played TTS sound.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite)]
    [DataField("pitch")]
    public float Pitch { get; set; } = 1;

    // Erida start
    [ViewVariables(VVAccess.ReadWrite)]
    [DataField("rate")]
    public TTSRatePreset Rate { get; set; } = TTSSsmlPresets.DefaultRate;

    [ViewVariables(VVAccess.ReadWrite)]
    [DataField("ssmlPitch")]
    public TTSPitchPreset SsmlPitch { get; set; } = TTSSsmlPresets.DefaultPitch;
    // Erida end
}
