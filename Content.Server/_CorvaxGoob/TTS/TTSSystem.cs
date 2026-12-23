using System.Threading.Tasks;
using Content.Server._EinsteinEngines.Language;
using Content.Server.Chat.Systems;
using Content.Server.Communications;
using Content.Shared._CorvaxGoob.TTS;
using Content.Shared._Erida.TTS;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.Players.RateLimiting;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._CorvaxGoob.TTS;

// ReSharper disable once InconsistentNaming
public sealed partial class TTSSystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IPrototypeManager _prototypeManager = default!;
    [Dependency] private readonly TTSManager _ttsManager = default!;
    [Dependency] private readonly SharedTransformSystem _xforms = default!;
    [Dependency] private readonly IRobustRandom _rng = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly LanguageSystem _lang = default!;

    private readonly List<string> _sampleText =
        new()
        {
            "Съешь же ещё этих мягких французских булок, да выпей чаю.",
            "Клоун, прекрати разбрасывать банановые кожурки офицерам под ноги!",
            "Капитан, вы уверены что хотите назначить клоуна на должность главы персонала?",
            "Эс Бэ! Тут человек в сером костюме, с тулбоксом и в маске! Помогите!!",
            "Учёные, тут странная аномалия в баре! Она уже съела мима!",
            "Я надеюсь что инженеры внимательно следят за сингулярностью...",
            "Вы слышали эти странные крики в техах? Мне кажется туда ходить небезопасно.",
            "Вы не видели Гамлета? Мне кажется он забегал к вам на кухню.",
            "Здесь есть доктор? Человек умирает от отравленного пончика! Нужна помощь!",
            "Вам нужно согласие и печать квартирмейстера, если вы хотите сделать заказ на партию дробовиков.",
            "Возле эвакуационного шаттла разгерметизация! Инженеры, нам срочно нужна ваша помощь!",
            "Бармен, налей мне самого крепкого вина, которое есть в твоих запасах!"
        };

    private const int MaxMessageChars = 100 * 2; // same as SingleBubbleCharLimit * 2
    private bool _isEnabled = false;

    public override void Initialize()
    {
        _cfg.OnValueChanged(CCVars.TTSEnabled, v => _isEnabled = v, true);

        SubscribeLocalEvent<TransformSpeechEvent>(OnTransformSpeech);
        SubscribeLocalEvent<TTSComponent, EntitySpokeEvent>(OnEntitySpoke);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);

        SubscribeNetworkEvent<RequestPreviewTTSEvent>(OnRequestPreviewTTS);
        SubscribeLocalEvent<CommunicationConsoleAnnouncementEvent>(OnConsoleAnnouncement);
        SubscribeLocalEvent<CodeChangedAnnouncementEvent>(OnConsoleCodeChanged);

        RegisterRateLimits();
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _ttsManager.ResetCache();
    }

    private async void OnRequestPreviewTTS(RequestPreviewTTSEvent ev, EntitySessionEventArgs args)
    {
        if (!_isEnabled ||
            !_prototypeManager.TryIndex<TTSVoicePrototype>(ev.VoiceId, out var protoVoice))
            return;

        if (HandleRateLimit(args.SenderSession) != RateLimitStatus.Allowed)
            return;

        // Erida start
        string previewText;
        var useCache = true;
        if (!string.IsNullOrWhiteSpace(ev.Text))
        {
            var trimmed = ev.Text.Trim();
            previewText = trimmed.Length > MaxMessageChars
                ? trimmed[..MaxMessageChars]
                : trimmed;
            useCache = false;
        }
        else
        {
            previewText = _rng.Pick(_sampleText);
        }

        var rate = TTSSsmlPresets.ClampRate(ev.Rate);
        var pitch = TTSSsmlPresets.ClampPitch(ev.Pitch);
        var soundData = await GenerateTTS(previewText, protoVoice.Speaker, useCache: useCache, rate: rate, pitch: pitch);
        // Erida end
        if (soundData is null)
            return;

        RaiseNetworkEvent(new PlayTTSEvent(soundData, previewRequestId: ev.RequestId), Filter.SinglePlayer(args.SenderSession)); // Erida edit
    }

    private async void OnEntitySpoke(EntityUid uid, TTSComponent component, EntitySpokeEvent args)
    {
        var voiceId = component.VoicePrototypeId;
        if (!_isEnabled ||
            args.Message.Length > MaxMessageChars ||
            voiceId == null ||
            voiceId == "")
            return;

        var voiceEv = new TransformSpeakerVoiceEvent(uid, voiceId);
        RaiseLocalEvent(uid, voiceEv);
        voiceId = voiceEv.VoiceId;

        if (!_prototypeManager.TryIndex<TTSVoicePrototype>(voiceId, out var protoVoice))
            return;

        if (args.Message is null)
            return;

        if (!args.Language.SpeechOverride.RequireSpeech)
            return;

        var obfuscatedMessage = _lang.ObfuscateSpeech(args.Message, args.Language);

        // Erida start
        // A disguised voice must not keep the wearer's prosody, otherwise the speaker stays recognizable.
        var disguised = voiceId != component.VoicePrototypeId;
        var rate = disguised ? TTSSsmlPresets.DefaultRate : component.Rate;
        var ssmlPitch = disguised ? TTSSsmlPresets.DefaultPitch : component.SsmlPitch;

        if (args.IsWhisper)
            HandleWhisper(uid, args.Message, obfuscatedMessage, args.Language, protoVoice.Speaker, component.Pitch, rate, ssmlPitch);
        else
            HandleSay(uid, args.Message, obfuscatedMessage, args.Language, protoVoice.Speaker, component.Pitch, rate, ssmlPitch);
        // Erida end
    }

    private async void HandleSay(
        EntityUid uid,
        string message,
        string obfMessage,
        LanguagePrototype language,
        string speaker,
        float? pitch = null,
        TTSRatePreset rate = TTSSsmlPresets.DefaultRate,
        TTSPitchPreset ssmlPitch = TTSSsmlPresets.DefaultPitch) // Erida edit
    {
        // Erida start
        var needOriginal = false;
        var needObfuscated = false;

        foreach (var pvsSession in Filter.Pvs(uid).Recipients)
        {
            if (pvsSession.AttachedEntity is not { } attached || TerminatingOrDeleted(attached))
                continue;

            if (HasComp<LanguageKnowledgeComponent>(attached) && !_lang.CanUnderstand(attached, language))
                needObfuscated = true;
            else
                needOriginal = true;
        }

        if (!needOriginal && !needObfuscated)
            return;

        var originalTask = needOriginal ? GenerateTTS(message, speaker, rate: rate, pitch: ssmlPitch) : Task.FromResult<byte[]?>(null);
        var obfuscatedTask = needObfuscated ? GenerateTTS(obfMessage, speaker, rate: rate, pitch: ssmlPitch) : Task.FromResult<byte[]?>(null);

        var originalSoundData = await originalTask;
        var obfuscatedSoundData = await obfuscatedTask;
        if (originalSoundData is null && obfuscatedSoundData is null)
            return;

        if (TerminatingOrDeleted(uid))
            return;

        var netUid = GetNetEntity(uid);
        foreach (var pvsSession in Filter.Pvs(uid).Recipients)
        {
            if (pvsSession.AttachedEntity is not { } attached || TerminatingOrDeleted(attached))
                continue;

            if (obfuscatedSoundData is not null
                && HasComp<LanguageKnowledgeComponent>(attached)
                && !_lang.CanUnderstand(attached, language))
            {
                RaiseNetworkEvent(new PlayTTSEvent(obfuscatedSoundData, netUid, pitch: pitch), attached);
                continue;
            }

            if (originalSoundData is not null)
                RaiseNetworkEvent(new PlayTTSEvent(originalSoundData, netUid, pitch: pitch), attached);
        }
        // Erida end
    }

    private async void HandleWhisper(
        EntityUid uid,
        string message,
        string obfMessage,
        LanguagePrototype language,
        string speaker,
        float? pitch = null,
        TTSRatePreset rate = TTSSsmlPresets.DefaultRate,
        TTSPitchPreset ssmlPitch = TTSSsmlPresets.DefaultPitch) // Erida edit
    {
        // Erida start
        var xformQuery = GetEntityQuery<TransformComponent>();
        if (TerminatingOrDeleted(uid) || !xformQuery.TryGetComponent(uid, out var sourceXform))
            return;

        var sourcePos = _xforms.GetWorldPosition(sourceXform, xformQuery);
        var needOriginal = false;
        var needObfuscated = false;

        foreach (var session in Filter.Pvs(uid).Recipients)
        {
            if (session.AttachedEntity is not { } attached
                || TerminatingOrDeleted(attached)
                || !xformQuery.TryGetComponent(attached, out var xform))
                continue;

            var distance = (sourcePos - _xforms.GetWorldPosition(xform, xformQuery)).Length();
            if (distance > ChatSystem.WhisperClearRange)
                continue;

            if (HasComp<LanguageKnowledgeComponent>(attached) && !_lang.CanUnderstand(attached, language))
                needObfuscated = true;
            else
                needOriginal = true;
        }

        if (!needOriginal && !needObfuscated)
            return;

        var fullTask = needOriginal ? GenerateTTS(message, speaker, true, rate: rate, pitch: ssmlPitch) : Task.FromResult<byte[]?>(null);
        var obfTask = needObfuscated ? GenerateTTS(obfMessage, speaker, true, rate: rate, pitch: ssmlPitch) : Task.FromResult<byte[]?>(null);

        var fullSoundData = await fullTask;
        var obfSoundData = await obfTask;
        if (obfSoundData is null && fullSoundData is null)
            return;

        if (TerminatingOrDeleted(uid) || !xformQuery.TryGetComponent(uid, out sourceXform))
            return;

        sourcePos = _xforms.GetWorldPosition(sourceXform, xformQuery);
        var netUid = GetNetEntity(uid);
        foreach (var session in Filter.Pvs(uid).Recipients)
        {
            if (session.AttachedEntity is not { } attached
                || TerminatingOrDeleted(attached)
                || !xformQuery.TryGetComponent(attached, out var xform))
                continue;

            var distance = (sourcePos - _xforms.GetWorldPosition(xform, xformQuery)).Length();
            if (distance > ChatSystem.WhisperClearRange)
                continue;

            if (obfSoundData is not null
                && HasComp<LanguageKnowledgeComponent>(attached)
                && !_lang.CanUnderstand(attached, language))
            {
                RaiseNetworkEvent(new PlayTTSEvent(obfSoundData, netUid, true, pitch: pitch), session);
                continue;
            }

            if (fullSoundData is not null)
                RaiseNetworkEvent(new PlayTTSEvent(fullSoundData, netUid, true, pitch: pitch), session);
        }
        // Erida end
    }

    // ReSharper disable once InconsistentNaming
    private async Task<byte[]?> GenerateTTS(
        string text,
        string speaker,
        bool isWhisper = false,
        bool useCache = true,
        TTSRatePreset rate = TTSSsmlPresets.DefaultRate,
        TTSPitchPreset pitch = TTSSsmlPresets.DefaultPitch) // Erida edit
    {
        var textSanitized = Sanitize(text);
        if (textSanitized == "") return null;
        if (char.IsLetter(textSanitized[^1]))
            textSanitized += ".";

        // Erida start
        var effectivePitch = isWhisper ? TTSPitchPreset.XLow : pitch;
        var textSsml = ToSsmlText(textSanitized, rate, effectivePitch);

        return await _ttsManager.ConvertTextToSpeech(speaker, textSsml, useCache);
        // Erida end
    }

    public void SendTTSAdminAnnouncement(string text, string voice)
    {
        if (_isPlaying)
            return;

        if (!_isEnabled ||
            text.Length > MaxMessageChars ||
            voice == "None" ||
            voice == "")
            return;

        if (!_prototypeManager.TryIndex<TTSVoicePrototype>(voice, out var protoVoice))
            return;

        SendTTS(Filter.Broadcast(), text, protoVoice.Speaker, ChatSystem.DefaultAnnouncementSound);
    }
}
