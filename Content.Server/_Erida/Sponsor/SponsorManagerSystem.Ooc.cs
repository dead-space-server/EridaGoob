// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using Content.Server._Orion.ServerProtection.Chat;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._Erida.Sponsor;

public sealed partial class SponsorManagerSystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ChatProtectionSystem _chatProtection = default!;

    /// <summary>
    /// Muted name colors in OOC, lowest rank first. Higher ranks use the last one.
    /// </summary>
    private static readonly Color[] OocColors =
    [
        Color.FromHex("#a3c4dc"),
        Color.FromHex("#b8acd9"),
        Color.FromHex("#dcc79c"),
    ];

    private static Color GetOocColor(int rank)
    {
        return OocColors[Math.Clamp(rank, 1, OocColors.Length) - 1];
    }

    /// <summary>
    /// Wraps an OOC message of an online sponsor with the name in their rank color. The admin OOC color wins over it.
    /// </summary>
    /// <returns>False if the player is not a sponsor.</returns>
    public bool TryWrapOoc(ICommonSession player,
        string message,
        Color? colorOverride,
        [NotNullWhen(true)] out string? wrapped)
    {
        wrapped = null;
        if (!_cachedPlayers.TryGetValue(player.UserId, out var status))
            return false;

        wrapped = Loc.GetString("chat-manager-send-ooc-patron-wrap-message-no-icon",
            ("patronColor", (colorOverride ?? GetOocColor(status.Rank)).ToHex()),
            ("playerName", player.Name),
            ("message", FormattedMessage.EscapeText(message)));
        return true;
    }

    /// <summary>
    /// Sends a sponsor's message from a Discord channel to OOC.
    /// </summary>
    public DiscordOocResult TrySendDiscordOoc(string name, int rank, string message)
    {
        if (!_cfg.GetCVar(CCVars.OocEnabled) && _cfg.GetCVar(CCVars.DisablingOOCDisablesRelay))
            return DiscordOocResult.OocDisabled;

        if (_chatProtection.ContainsOocBannedWord(message))
        {
            _adminLog.Add(LogType.Chat, LogImpact.Medium, $"Discord OOC from {name} blocked by the word filter: {message}");
            return DiscordOocResult.BannedWord;
        }

        var wrapped = Loc.GetString("sponsor-ooc-discord-wrap-message",
            ("color", GetOocColor(rank).ToHex()),
            ("playerName", name),
            ("message", FormattedMessage.EscapeText(message)));

        _chat.ChatMessageToAll(ChatChannel.OOC, message, wrapped, EntityUid.Invalid, hideChat: false, recordReplay: true);
        _adminLog.Add(LogType.Chat, LogImpact.Low, $"Discord OOC from {name}: {message}");
        return DiscordOocResult.Sent;
    }
}

public enum DiscordOocResult : byte
{
    Sent,

    /// <summary>
    /// OOC is disabled and the relay is disabled with it.
    /// </summary>
    OocDisabled,

    /// <summary>
    /// The message has a word from the OOC filter.
    /// </summary>
    BannedWord,
}
