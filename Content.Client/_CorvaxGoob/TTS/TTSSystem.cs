using Content.Shared.Chat;
using Content.Shared._CorvaxGoob.TTS;
using Content.Shared._Erida.TTS;
using Robust.Client.Audio;
using Robust.Client.ResourceManagement;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;
using Content.Shared._CorvaxGoob;
using Robust.Shared.Prototypes;
using Robust.Shared.Audio.Components;
using Robust.Shared.Spawners;
using Content.Shared.CCVar;

namespace Content.Client._CorvaxGoob.TTS;

/// <summary>
/// Plays TTS audio in world
/// </summary>
// ReSharper disable once InconsistentNaming
public sealed partial class TTSSystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IResourceManager _res = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly IPrototypeManager _prototypeManager = default!;

    private ISawmill _sawmill = default!;
    private static MemoryContentRoot _contentRoot = new();
    private static readonly ResPath Prefix = ResPath.Root / "TTS";

    private static readonly float MinimalPitchToPlay = 0.3f;

    private static bool _contentRootAdded;

    /// <summary>
    /// Reducing the volume of the TTS when whispering. Will be converted to logarithm.
    /// </summary>
    private const float WhisperFade = 4f;

    /// <summary>
    /// The volume at which the TTS sound will not be heard.
    /// </summary>
    private const float MinimalVolume = -10f;

    private float _volume = 0.0f;
    private int _fileIdx = 0;
    // Erida start
    private EntityUid? _previewStream;
    private uint _lastPreviewRequestId;
    private uint? _pendingPreviewRequestId;
    // Erida end

    public override void Initialize()
    {
        if (!_contentRootAdded)
        {
            _contentRootAdded = true;
            _res.AddRoot(Prefix, _contentRoot);
        }

        _sawmill = Logger.GetSawmill("tts");
        _cfg.OnValueChanged(CCVars.TTSVolume, OnTtsVolumeChanged, true);
        _cfg.OnValueChanged(CCVars.AnnouncementsSound, OnAnnouncementsVolumeChanged, true);
        SubscribeNetworkEvent<PlayTTSEvent>(OnPlayTTS);
        SubscribeNetworkEvent<TTSAnnouncedEvent>(OnAnnounced);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        StopPreviewTTS(); // Erida edit
        _cfg.UnsubValueChanged(CCVars.TTSVolume, OnTtsVolumeChanged);
        _cfg.UnsubValueChanged(CCVars.AnnouncementsSound, OnAnnouncementsVolumeChanged);
    }

    // Erida start
    public void RequestPreviewTTS(
        string voiceId,
        string? text = null,
        TTSRatePreset rate = TTSSsmlPresets.DefaultRate,
        TTSPitchPreset pitch = TTSSsmlPresets.DefaultPitch)
    {
        StopPreviewTTS();
        _pendingPreviewRequestId = ++_lastPreviewRequestId;
        RaiseNetworkEvent(new RequestPreviewTTSEvent(voiceId, _lastPreviewRequestId, text, rate, pitch));
    }

    public void StopPreviewTTS()
    {
        _pendingPreviewRequestId = null;
        _previewStream = _audio.Stop(_previewStream);
    }
    // Erida end

    private void OnTtsVolumeChanged(float volume)
    {
        _volume = volume;
    }

    private void OnPlayTTS(PlayTTSEvent ev)
    {
        // Erida start
        if (_volume <= 0f)
            return;
        // Erida end

        _sawmill.Verbose($"Play TTS audio {ev.Data.Length} bytes from {ev.SourceUid} entity");

        var filePath = new ResPath($"{_fileIdx++}.ogg");
        _contentRoot.AddOrUpdateFile(filePath, ev.Data);

        var audioResource = new AudioResource();
        audioResource.Load(IoCManager.Instance!, Prefix / filePath);

        var audioParams = AudioParams.Default
            .WithVolume(AdjustVolume(ev.IsWhisper))
            .WithMaxDistance(AdjustDistance(ev.IsWhisper));

        if (ev.Pitch.HasValue)
            audioParams = audioParams.WithPitchScale(ev.Pitch.Value);

        var soundSpecifier = new ResolvedPathSpecifier(Prefix / filePath);

        (EntityUid Entity, AudioComponent Component)? audio;

        if (ev.SourceUid != null)
        {
            var sourceUid = GetEntity(ev.SourceUid.Value);

            if (!Exists(sourceUid) || Deleted(sourceUid))
            {
                _contentRoot.RemoveFile(filePath);
                return;
            }

            audio = _audio.PlayEntity(audioResource.AudioStream, sourceUid, soundSpecifier, audioParams);
        }
        else
        {
            // Erida start
            if (ev.PreviewRequestId == null || ev.PreviewRequestId != _pendingPreviewRequestId)
            {
                _contentRoot.RemoveFile(filePath);
                return;
            }

            StopPreviewTTS();
            audio = _audio.PlayGlobal(audioResource.AudioStream, soundSpecifier, audioParams);
            _previewStream = audio?.Entity;
            // Erida end
        }

        // Edits TimedDespawn time property for correctly pitch appling
        if (audio.HasValue
            && ev.Pitch.HasValue
            && ev.Pitch.Value != 1
            && ev.Pitch.Value > MinimalPitchToPlay
            && TryComp<TimedDespawnComponent>(audio.Value.Entity, out var timedDespawn))
        {
            timedDespawn.Lifetime = timedDespawn.Lifetime / ev.Pitch.Value;
        }

        _contentRoot.RemoveFile(filePath);
    }

    private float AdjustVolume(bool isWhisper)
    {
        var volume = MinimalVolume + SharedAudioSystem.GainToVolume(_volume);

        if (isWhisper)
        {
            volume -= SharedAudioSystem.GainToVolume(WhisperFade);
        }

        return volume;
    }

    private float AdjustDistance(bool isWhisper)
    {
        return isWhisper ? SharedChatSystem.WhisperMuffledRange : SharedChatSystem.VoiceRange;
    }
}
