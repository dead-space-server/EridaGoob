// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Shared._Erida.CCVar;

[CVarDefs]
public sealed partial class ECCVars
{
    /// <summary>
    /// Webhook for sending bans to discord
    /// </summary>
    public static readonly CVarDef<string> DiscordBanWebhook =
        CVarDef.Create("discord.ban_webhook", "", CVar.SERVERONLY | CVar.CONFIDENTIAL);

    /// <summary>
    /// Webhook for all logs with PlayTime commands
    /// </summary>
    public static readonly CVarDef<string> DiscordPlayTimeWebhook =
        CVarDef.Create("discord.playtime_webhook", "", CVar.SERVERONLY | CVar.CONFIDENTIAL);

    /// <summary>
    /// Webhook for all logs with Balance commands
    /// </summary>
    public static readonly CVarDef<string> DiscordTokensWebhook =
        CVarDef.Create("discord.tokens_webhook", "", CVar.SERVERONLY | CVar.CONFIDENTIAL);

    /// <summary>
    /// Webhook for all logs with permissions panel
    /// </summary>
    public static readonly CVarDef<string> DiscordPermissionsWebhook =
        CVarDef.Create("discord.permissions_webhook", "", CVar.SERVERONLY | CVar.CONFIDENTIAL);

    public static readonly CVarDef<string> DiscordAccountLinkingMessageLink =
        CVarDef.Create("discord.discord_account_linking_message_link", "", CVar.REPLICATED | CVar.SERVER);

    /// <summary>
    /// Refuse connections from fresh accounts without a linked Discord account.
    /// </summary>
    public static readonly CVarDef<bool> DiscordRequireLink =
        CVarDef.Create("discord.require_link", false, CVar.SERVERONLY);

    /// <summary>
    /// Minimum account age in minutes, since the first connection, to join without a linked Discord account.
    /// </summary>
    public static readonly CVarDef<int> DiscordRequireLinkMinAccountAge =
        CVarDef.Create("discord.require_link_min_account_age", 1, CVar.SERVERONLY);

    /// <summary>
    /// Minimum overall playtime in minutes to join without a linked Discord account.
    /// </summary>
    public static readonly CVarDef<int> DiscordRequireLinkMinOverallMinutes =
        CVarDef.Create("discord.require_link_min_overall_minutes", 1, CVar.SERVERONLY);
}
