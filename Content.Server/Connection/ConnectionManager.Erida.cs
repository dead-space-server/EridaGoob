// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading.Tasks;
using Content.Server._Erida.Administration;
using Content.Server._Erida.Discord.Linking;
using Content.Server.Database;
using Content.Shared._Erida.CCVar;
using Content.Shared._Erida.Discord.Linking;
using Content.Shared.Players.PlayTimeTracking;
using Robust.Shared.Network;

namespace Content.Server.Connection;

public sealed partial class ConnectionManager
{
    [Dependency] private EridaServerApi _eridaApi = default!;
    [Dependency] private DiscordLinkingManager _discordLinking = default!;

    /// <summary>
    /// A code shown on the deny screen stays valid at least this long, so the player has time to link it.
    /// </summary>
    private static readonly TimeSpan DiscordCodeMinRemaining = TimeSpan.FromMinutes(1);

    private async Task<(ConnectionDenyReason, string, List<BanDef>? bansHit)?> ShouldDenyDiscordLink(
        NetConnectingArgs e,
        EridaPlayerData player,
        bool isAdmin)
    {
        if (!_cfg.GetCVar(ECCVars.DiscordRequireLink) || isAdmin || !await IsFreshAccount(player))
            return null;

        var link = await _eridaApi.GetLinkedUserDataOrNull(e.UserId.UserId);
        if (link == null)
        {
            _sawmill.Warning($"Failed to check Discord link for {e.UserName}");
            return null;
        }

        if (link.Linked)
            return null;

        var (status, code, expires) = await _discordLinking.GetOrCreateCode(e.UserId, DiscordCodeMinRemaining);
        switch (status)
        {
            case DiscordLinkingCodeStatus.AlreadyLinked:
                return null;
            case DiscordLinkingCodeStatus.Ok:
                break;
            default:
                return (ConnectionDenyReason.DiscordLink, Loc.GetString("erida-discord-link-required-no-code"), null);
        }

        var url = _cfg.GetCVar(ECCVars.DiscordAccountLinkingMessageLink);
        var msg = Loc.GetString("erida-discord-link-required", ("code", code.ToString()));
        if (!string.IsNullOrWhiteSpace(url))
            msg += "\n\n" + Loc.GetString("erida-discord-link-required-url", ("url", url));

        var minutes = Math.Max(1, (int) (expires - _gameTiming.RealTime).TotalMinutes);
        msg += "\n\n" + Loc.GetString("erida-discord-link-required-expires", ("minutes", minutes));

        return (ConnectionDenyReason.DiscordLink, msg, null);
    }

    /// <summary>
    /// An account is fresh until it reaches both the minimum account age and the minimum overall playtime.
    /// </summary>
    private async Task<bool> IsFreshAccount(EridaPlayerData player)
    {
        var minAccountAge = TimeSpan.FromMinutes(_cfg.GetCVar(ECCVars.DiscordRequireLinkMinAccountAge));
        var record = await player.Record;
        if (record == null || record.FirstSeenTime > DateTimeOffset.UtcNow - minAccountAge)
            return true;

        var minOverallMinutes = _cfg.GetCVar(ECCVars.DiscordRequireLinkMinOverallMinutes);
        var overall = await player.OverallTime;
        return overall == null || overall.TimeSpent.TotalMinutes < minOverallMinutes;
    }

    /// <remarks>
    /// The code was fetched by <see cref="ShouldDenyDiscordLink"/> with at least <see cref="DiscordCodeMinRemaining"/>
    /// left, so it is still cached here.
    /// </remarks>
    private void AddEridaDenyProperties(ConnectionDenyReason reason, NetUserId user, Dictionary<string, object> properties)
    {
        if (reason != ConnectionDenyReason.DiscordLink || _discordLinking.GetActiveCode(user) is not { } code)
            return;

        properties[DiscordLinkDenyKeys.Code] = code.ToString();

        var url = _cfg.GetCVar(ECCVars.DiscordAccountLinkingMessageLink);
        if (!string.IsNullOrWhiteSpace(url))
            properties[DiscordLinkDenyKeys.Url] = url;
    }

    /// <summary>
    /// Player data shared by the connection checks, loaded from the database on first use.
    /// </summary>
    private sealed class EridaPlayerData(IServerDbManager db, NetUserId user)
    {
        private Task<PlayerRecord?>? _record;
        private Task<PlayTime?>? _overallTime;

        public Task<PlayerRecord?> Record => _record ??= db.GetPlayerRecordByUserId(user);

        public Task<PlayTime?> OverallTime => _overallTime ??= LoadOverallTime();

        private async Task<PlayTime?> LoadOverallTime()
        {
            var times = await db.GetPlayTimes(user);
            return times.Find(p => p.Tracker == PlayTimeTrackingShared.TrackerOverall);
        }
    }
}
