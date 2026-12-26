// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._Erida.Administration.UI;
using Content.Client.Administration.Managers;
using Content.Client.Eui;
using Content.Shared.Administration;
using Content.Shared.Eui;
using JetBrains.Annotations;
using static Content.Shared.Administration.PermissionsEuiMsg;

namespace Content.Client.Administration.UI
{
    [UsedImplicitly]
    public sealed class PermissionsEui : BaseEui
    {
        [Dependency] private readonly IClientAdminManager _adminManager = default!;

        // Erida start
        private readonly PermissionsWindow _window;

        public PermissionsEui()
        {
            IoCManager.InjectDependencies(this);

            _window = new PermissionsWindow(_adminManager);
            _window.OnClose += () => SendMessage(new CloseEuiMessage());

            _window.OnAddAdmin += (name, title, rankId, pos, neg, suspended) =>
            {
                SendMessage(new AddAdmin
                {
                    UserNameOrId = name,
                    Title = title,
                    PosFlags = pos,
                    NegFlags = neg,
                    RankId = rankId,
                    Suspended = suspended,
                });
            };

            _window.OnUpdateAdmin += (userId, title, rankId, pos, neg, suspended) =>
            {
                SendMessage(new UpdateAdmin
                {
                    UserId = userId,
                    Title = title,
                    PosFlags = pos,
                    NegFlags = neg,
                    RankId = rankId,
                    Suspended = suspended,
                });
            };

            _window.OnRemoveAdmin += userId =>
            {
                SendMessage(new RemoveAdmin { UserId = userId });
            };

            _window.OnAddRank += (name, flags) =>
            {
                SendMessage(new AddAdminRank
                {
                    Name = name,
                    Flags = flags,
                });
            };

            _window.OnUpdateRank += (id, name, flags) =>
            {
                SendMessage(new UpdateAdminRank
                {
                    Id = id,
                    Name = name,
                    Flags = flags,
                });
            };

            _window.OnRemoveRank += id =>
            {
                SendMessage(new RemoveAdminRank { Id = id });
            };
        }

        public override void Opened()
        {
            _window.OpenCentered();
        }

        public override void Closed()
        {
            base.Closed();

            _window.Close();
        }

        public override void HandleState(EuiStateBase state)
        {
            if (state is PermissionsEuiState permsState)
                _window.UpdateState(permsState);
        }

        public override void HandleMessage(EuiMessageBase msg)
        {
            base.HandleMessage(msg);

            if (msg is ActionFeedback feedback)
                _window.ShowFeedback(feedback.IsError, feedback.LocKey, feedback.Arg);
        }
        // Erida end
    }
}
