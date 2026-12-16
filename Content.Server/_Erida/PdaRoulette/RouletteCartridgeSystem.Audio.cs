// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Erida.PdaRoulette;
using Content.Shared.CartridgeLoader;
using Content.Shared.PDA;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;

namespace Content.Server._Erida.PdaRoulette;

public sealed partial class RouletteCartridgeSystem
{
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    private readonly PriorityQueue<(int Game, string Sound), TimeSpan> _pendingAudio = new();
    private readonly HashSet<EntityUid> _speakers = new();
    private TimeSpan _nextSpeakerUpdate;

    private void SchedulePresentation(RouletteGame game)
    {
        var next = _timing.CurTime > game.ReadyAt ? _timing.CurTime : game.ReadyAt;
        foreach (var cue in game.Cues)
        {
            if (cue.Id <= game.LastScheduledCue)
                continue;
            cue.At = next;
            if (RoulettePresentation.Sound(cue.Type) is { } sound)
                _pendingAudio.Enqueue((game.Id, sound), next + TimeSpan.FromSeconds(RoulettePresentation.SoundDelay(cue.Type)));
            next += TimeSpan.FromSeconds(RoulettePresentation.Duration(cue.Type));
            game.LastScheduledCue = cue.Id;
        }
        game.ReadyAt = next;
    }

    private void UpdateAudioSettings(Entity<RouletteCartridgeComponent> ent, RouletteAudioMessage message)
    {
        if (!_cartridgeQuery.TryComp(ent, out var cartridge) || cartridge.LoaderUid is not { } loader ||
            !_loaderQuery.TryComp(loader, out var device) || device.ActiveProgram != ent.Owner ||
            !_ui.IsUiOpen(loader, PdaUiKey.Key, message.Actor) ||
            !float.IsFinite(message.Music) || !float.IsFinite(message.Effects))
            return;
        if (message.Enabled && _timing.CurTime < ent.Comp.NextSpeakerMessage)
            return;
        ent.Comp.NextSpeakerMessage = _timing.CurTime + TimeSpan.FromSeconds(0.2);
        if (ent.Comp.SpeakerActor != message.Actor)
            StopSpeaker(ent.Comp);
        ent.Comp.SpeakerEnabled = message.Enabled;
        ent.Comp.SpeakerActor = message.Actor;
        ent.Comp.SpeakerExpires = _timing.CurTime + TimeSpan.FromSeconds(25);
        ent.Comp.MusicGain = Math.Clamp(message.Music, 0, 1);
        ent.Comp.EffectsGain = Math.Clamp(message.Effects, 0, 1);
        ent.Comp.MusicTrack = Math.Clamp(message.Track, 0, RoulettePresentation.Tracks.Length - 1);
        if (message.Enabled)
            _speakers.Add(ent.Owner);
        else
        {
            _speakers.Remove(ent.Owner);
            StopSpeaker(ent.Comp);
        }
    }

    private bool CanUseSpeaker(Entity<RouletteCartridgeComponent> ent, EntityUid loader)
    {
        return ent.Comp.SpeakerEnabled && ent.Comp.SpeakerExpires > _timing.CurTime &&
               Exists(ent.Comp.SpeakerActor) && _loaderQuery.TryComp(loader, out var device) &&
               device.ActiveProgram == ent.Owner &&
               _ui.IsUiOpen(loader, PdaUiKey.Key, ent.Comp.SpeakerActor.Value);
    }

    private static AudioParams SpeakerParams(float gain, bool loop = false) =>
        AudioParams.Default.WithVolume(-14f + SharedAudioSystem.GainToVolume(Math.Max(gain, 0.0001f)))
            .WithMaxDistance(4f).WithReferenceDistance(0.75f).WithRolloffFactor(2f).WithLoop(loop);

    private Filter SpeakerAudience(EntityUid loader, RouletteGame game)
    {
        var filter = Filter.Pvs(loader, 0.35f, entityManager: EntityManager);
        // Participants already receive the clear local UI sound; do not double it from either PDA.
        foreach (var actor in game.Actors)
        {
            if (actor is { } uid)
                filter.RemovePlayerByAttachedEntity(uid);
        }
        foreach (var actor in _ui.GetActors(loader, PdaUiKey.Key))
            filter.RemovePlayerByAttachedEntity(actor);
        return filter;
    }

    private void UpdateAudio()
    {
        while (_pendingAudio.TryPeek(out var entry, out var due) && due <= _timing.CurTime)
        {
            _pendingAudio.Dequeue();
            if (_speakers.Count == 0 || !_games.TryGetValue(entry.Game, out var game))
                continue;
            foreach (var card in game.Cards)
            {
                if (card is not { } uid || _seats.GetValueOrDefault(uid) != game.Id ||
                    !TryGetLoader(uid, out var loader, out var program) ||
                    !CanUseSpeaker(program, loader) || program.Comp.EffectsGain <= 0)
                    continue;
                var audience = SpeakerAudience(loader, game);
                if (audience.Count == 0)
                    continue;
                _audio.PlayEntity(new SoundPathSpecifier(RoulettePresentation.AudioRoot + entry.Sound + ".ogg"),
                    audience, loader, true, SpeakerParams(program.Comp.EffectsGain));
            }
        }
        if (_speakers.Count == 0 || _timing.CurTime < _nextSpeakerUpdate)
            return;
        _nextSpeakerUpdate = _timing.CurTime + TimeSpan.FromSeconds(0.5);
        _speakers.RemoveWhere(UpdateSpeaker);
    }

    // Return true when the lease ends so idle cartridges leave the update loop.
    private bool UpdateSpeaker(EntityUid uid)
    {
        if (!_rouletteQuery.TryComp(uid, out var comp))
            return true;
        if (!_cartridgeQuery.TryComp(uid, out var cartridge) || cartridge.LoaderUid is not { } loader ||
            !CanUseSpeaker((uid, comp), loader))
        {
            comp.SpeakerEnabled = false;
            StopSpeaker(comp);
            return true;
        }
        if (!TryGetCard(loader, out var card) || !_seats.TryGetValue(card, out var id) ||
            !_games.TryGetValue(id, out var game) || comp.MusicGain <= 0 ||
            game.Finished && (game.Cues.Count == 0 || _timing.CurTime >= game.Cues[^1].At))
        {
            StopSpeaker(comp);
            return false;
        }
        RouletteCue? audibleCue = null;
        for (var i = game.Cues.Count - 1; i >= 0; i--)
        {
            if (game.Cues[i].At <= _timing.CurTime)
            {
                audibleCue = game.Cues[i];
                break;
            }
        }
        var gain = comp.MusicGain * (audibleCue?.Type switch
        {
            RouletteCueType.Aim => 0.5f,
            RouletteCueType.Death or RouletteCueType.RoundWon or RouletteCueType.Revive => 0.2f,
            _ => 1f,
        });
        if (comp.MusicStream is { } stream && comp.PlayingTrack == comp.MusicTrack && comp.PlayingGame == id && Exists(stream))
        {
            if (gain != comp.PlayingGain)
                _audio.SetVolume(stream, SpeakerParams(gain).Volume);
        }
        else
        {
            StopSpeaker(comp);
            var path = RoulettePresentation.MusicPath(comp.MusicTrack);
            comp.MusicStream = _audio.PlayPredicted(
                new SoundPathSpecifier(path), loader, comp.SpeakerActor, SpeakerParams(gain, true))?.Entity;
            comp.PlayingTrack = comp.MusicTrack;
            comp.PlayingGame = id;
        }
        comp.PlayingGain = gain;
        return false;
    }

    private void StopSpeaker(RouletteCartridgeComponent comp)
    {
        _audio.Stop(comp.MusicStream);
        comp.MusicStream = null;
        comp.PlayingTrack = -1;
        comp.PlayingGame = 0;
    }

    private void OnShutdown(Entity<RouletteCartridgeComponent> ent, ref ComponentShutdown args)
    {
        _speakers.Remove(ent.Owner);
        _pendingRefresh.Remove(ent.Owner);
        StopSpeaker(ent.Comp);
    }

    private void CleanupAudio()
    {
        _nextSpeakerUpdate = TimeSpan.Zero;
        _pendingAudio.Clear();
        foreach (var uid in _speakers)
        {
            if (_rouletteQuery.TryComp(uid, out var comp))
            {
                comp.SpeakerEnabled = false;
                StopSpeaker(comp);
            }
        }
        _speakers.Clear();
    }
}
