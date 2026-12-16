// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Erida.Discord.Linking;
using Robust.Client.UserInterface;
using Robust.Shared.Network;

namespace Content.Client.Launcher;

public sealed partial class LauncherConnectingGui
{
    private string? _discordCode;
    private string? _discordUrl;
    private float _copiedTime;

    private void EridaInitialize()
    {
        EridaDiscordCopyButton.OnPressed += _ =>
        {
            if (_discordCode == null)
                return;

            _clipboard.SetText(_discordCode);
            EridaDiscordCopyButton.Text = Loc.GetString("erida-discord-link-copied");
            _copiedTime = 3f;
        };

        EridaDiscordOpenButton.OnPressed += _ =>
        {
            if (_discordUrl != null)
                IoCManager.Resolve<IUriOpener>().OpenUri(_discordUrl);
        };
    }

    private void EridaHandleDisconnectReason(INetStructuredReason? reason)
    {
        _discordCode = reason?.Message.StringOf(DiscordLinkDenyKeys.Code);
        _discordUrl = reason?.Message.StringOf(DiscordLinkDenyKeys.Url);

        EridaDiscordLink.Visible = _discordCode != null;
        EridaDiscordOpenButton.Visible = _discordUrl != null;
    }

    private void EridaFrameUpdate(float frameTime)
    {
        if (_copiedTime <= 0)
            return;

        _copiedTime -= frameTime;
        if (_copiedTime <= 0)
            EridaDiscordCopyButton.Text = Loc.GetString("erida-discord-link-copy-key");
    }
}
