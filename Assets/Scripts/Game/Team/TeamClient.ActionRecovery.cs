using System;
using System.Globalization;
using Google.Protobuf;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using Teampb;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Team
{
    public sealed partial class TeamClient
    {
        private DurableRequestFileStore _actionRecovery;
        public DurableRequestFileStore ActionRecovery
        {
            get => _actionRecovery;
            set {
                if (ReferenceEquals(_actionRecovery, value)) return;
                if (_actionRecoveryPlayer != 0) throw new InvalidOperationException("Team action recovery store must be bound before the first request.");
                _actionRecovery = value;
            }
        }
        private IMessage _pendingActionRequest;
        private TeamAction _pendingAction;
        private uint _pendingActionMessage;
        private ulong _pendingActionTarget, _actionRecoveryPlayer;
        private string _pendingActionSaved;
        private bool _actionRecoveryBlocked;
        // 只要有过结果不明的尝试，后续限流只能证明这次未执行，不能抹掉原意图。
        private bool _actionHadUncertainAttempt;
        private float _actionRetryAt;

        // 一个玩家一个原写意图槽；重连、崩溃与UI重建均重放原UUID和完整正文。
        private void RestoreActionIntent()
        {
            if (PlayerId == 0 || _actionRecoveryPlayer == PlayerId) return;
            _actionRecoveryPlayer = PlayerId;
            _pendingActionRequest = null;
            _pendingActionSaved = null;
            _actionRecoveryBlocked = false;
            _actionHadUncertainAttempt = false;

            try {
                string raw = ActionRecovery?.Load(PlayerId) ?? string.Empty;
                if (raw.Length == 0) return;
                var parts = raw.Split(new[] { '\n' }, 5);
                if (parts.Length != 5 || parts[0] != "1") throw new InvalidOperationException();
                var action = (TeamAction)int.Parse(parts[1], CultureInfo.InvariantCulture);
                uint message = uint.Parse(parts[2], CultureInfo.InvariantCulture);
                ulong target = ulong.Parse(parts[3], CultureInfo.InvariantCulture);
                var request = ParseAction(action, message, Convert.FromBase64String(parts[4]));
                var field = request.Descriptor.FindFieldByName("request_id");
                if (field == null || !Guid.TryParseExact((string)field.Accessor.GetValue(request), "D", out var id) || id == Guid.Empty)
                    throw new InvalidOperationException();
                _pendingAction = action; _pendingActionMessage = message; _pendingActionTarget = target;
                _pendingActionRequest = request; _pendingActionSaved = raw;
                // 跨进程留下的记录无法证明之前未执行，必须保守地恢复原请求。
                _actionHadUncertainAttempt = true;
                RefreshQueued = true;
            } catch (Exception) {
                _actionRecoveryBlocked = true;
                Status = UiText.Get(UiTextIds.GAME_TEAM_0006);
            }
        }

        private bool BindActionIntent(TeamAction action, ulong target, uint message, ref IMessage request, out bool replay)
        {
            replay = false;
            // 作废的原件在这里放下。这一发重放的正是它时(ReplayActionIntent 传进来的就是这份原件)到此为止,
            // 不能落到下面被当成新操作、配上新请求号发出去;玩家新点的操作照常按新请求继续。
            bool replayingPending = ReferenceEquals(request, _pendingActionRequest);
            if (DropRetiredActionIntent() && replayingPending) return false;
            if (_actionRecoveryBlocked) { Reject(UiText.Get(UiTextIds.GAME_TEAM_0007)); return false; }
            if (_pendingActionRequest == null) return true;
            if (_pendingAction != action || _pendingActionTarget != target || _pendingActionMessage != message
                || !SameActionPayload(_pendingActionRequest, request)) {
                Reject(UiText.Get(UiTextIds.GAME_TEAM_0008)); return false;
            }
            request = _pendingActionRequest.Descriptor.Parser.ParseFrom(_pendingActionRequest.ToByteArray());
            replay = true;
            return true;
        }

        private static bool SameActionPayload(IMessage original, IMessage request)
        {
            if (original.Descriptor != request.Descriptor) return false;
            IMessage CopyWithoutId(IMessage value) {
                var copy = value.Descriptor.Parser.ParseFrom(value.ToByteArray());
                copy.Descriptor.FindFieldByName("request_id").Accessor.Clear(copy);
                return copy;
            }
            return CopyWithoutId(original).Equals(CopyWithoutId(request));
        }

        private void SaveActionIntent(TeamAction action, ulong target, uint message, IMessage request)
        {
            if (_pendingActionRequest != null) return;
            var field = request.Descriptor.FindFieldByName("request_id");
            if (field == null) throw new InvalidOperationException("Team action request has no request_id field.");
            field.Accessor.SetValue(request, Guid.NewGuid().ToString("D"));
            string raw = "1\n" + ((int)action).ToString(CultureInfo.InvariantCulture) + "\n"
                + message.ToString(CultureInfo.InvariantCulture) + "\n" + target.ToString(CultureInfo.InvariantCulture)
                + "\n" + Convert.ToBase64String(request.ToByteArray());
            ActionRecovery?.Save(PlayerId, raw);
            _pendingActionRequest = request.Descriptor.Parser.ParseFrom(request.ToByteArray());
            _pendingAction = action; _pendingActionMessage = message; _pendingActionTarget = target;
            _pendingActionSaved = raw;
            _actionHadUncertainAttempt = false;
        }

        private string CompleteActionIntent(TeamResponse response)
        {
            if (response.ErrorMessage != null && TipFaults.IsFault(response.ErrorMessage.Id)) {
                _actionHadUncertainAttempt = true;
                _actionRetryAt = _clock() + ReadRetryDelaySeconds; return null;
            }
            return ClearActionIntent(UiText.Get(UiTextIds.GAME_TEAM_0009)) ? null : Status;
        }

        private bool ObserveActionTransportError(TeamAction action, string error)
        {
            // 后台读的限流不能清除另一笔尚未确认的写操作。
            if (_pendingActionRequest == null || _pendingAction != action) return true;
            if (error == RpcGuard.CircuitOpenError
                || (error != null && error.StartsWith(ServerTipPrefix, StringComparison.Ordinal) && IsRateLimited(error)))
            {
                if (_actionHadUncertainAttempt) return true;
                return ClearActionIntent(UiText.Get(UiTextIds.GAME_TEAM_0010));
            }
            _actionHadUncertainAttempt = true;
            return true;
        }

        private bool ClearActionIntent(string failureMessage)
        {
            if (_pendingActionRequest == null) return true;
            try {
                ClearActionIntent();
                return true;
            } catch (Exception) {
                _actionRecoveryBlocked = true;
                Status = failureMessage;
                return false;
            }
        }

        private void ClearActionIntent()
        {
            ActionRecovery?.Clear(PlayerId, _pendingActionSaved);
            _pendingActionRequest = null; _pendingActionSaved = null;
            _actionHadUncertainAttempt = false;
        }

        private bool ReplayActionIntent(float now)
        {
            if (_pendingActionRequest == null || _actionRecoveryBlocked || now < _actionRetryAt) return false;
            _actionRetryAt = now + ReadRetryDelaySeconds;
            return Send(_pendingAction, _pendingActionTarget, _pendingActionMessage, _pendingActionRequest,
                TeamResponse.Parser, false,
                reply => FinishWrite(_pendingAction, _pendingActionTarget, reply, UiText.Get(UiTextIds.GAME_TEAM_0011)));
        }

        /// <summary>
        /// 内存里还挂着的原件被存储作废后(超过保留期,或角色已换主人)就此放下,不再重放:服务端到期会删掉这个请求号的收据,
        /// 原件再发过去会被当成新请求重办一次。之后以重新拉到的队伍状态为准。作废的文件存储自己按不存在处理,不用删。
        /// </summary>
        /// <returns>这次是否放下了原件。</returns>
        private bool DropRetiredActionIntent()
        {
            if (_pendingActionRequest == null || ActionRecovery == null || !ActionRecovery.Retired(PlayerId, _pendingActionSaved)) return false;
            _pendingActionRequest = null; _pendingActionSaved = null; _actionHadUncertainAttempt = false;
            RefreshQueued = true;
            return true;
        }

        private static IMessage ParseAction(TeamAction action, uint message, byte[] bytes)
        {
            switch (action) {
                case TeamAction.Create when message == MessageIds.CreateTeam: return CreateTeamRequest.Parser.ParseFrom(bytes);
                case TeamAction.Apply when message == MessageIds.ApplyJoinTeam: return ApplyJoinTeamRequest.Parser.ParseFrom(bytes);
                case TeamAction.Decide when message == MessageIds.HandleApplication: return HandleApplicationRequest.Parser.ParseFrom(bytes);
                case TeamAction.Invite when message == MessageIds.InviteToTeam: return InviteToTeamRequest.Parser.ParseFrom(bytes);
                case TeamAction.RespondInvite when message == MessageIds.RespondInvite: return RespondInviteRequest.Parser.ParseFrom(bytes);
                case TeamAction.Leave when message == MessageIds.LeaveTeam: return LeaveTeamRequest.Parser.ParseFrom(bytes);
                case TeamAction.Kick when message == MessageIds.KickMember: return KickMemberRequest.Parser.ParseFrom(bytes);
                case TeamAction.Transfer when message == MessageIds.TransferLeader: return TransferLeaderRequest.Parser.ParseFrom(bytes);
                case TeamAction.Disband when message == MessageIds.DisbandTeam: return DisbandTeamRequest.Parser.ParseFrom(bytes);
                case TeamAction.ConfirmRankedPreset when message == ClientPlayerTeamRpc.ConfirmRankedPresetMessageId: return ConfirmRankedPresetRequest.Parser.ParseFrom(bytes);
                case TeamAction.SetFormation when message == MessageIds.SetTeamFormation: return SetTeamFormationRequest.Parser.ParseFrom(bytes);
                case TeamAction.RecallMembers when message == MessageIds.RecallTeamMembers: return RecallTeamMembersRequest.Parser.ParseFrom(bytes);
                default: throw new InvalidOperationException($"Unknown team recovery action={action} message_id={message}.");
            }
        }
    }
}
