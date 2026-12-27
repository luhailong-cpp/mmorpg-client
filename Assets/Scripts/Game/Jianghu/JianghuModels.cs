using System;
using System.Globalization;
using MmorpgClient.Net.Generated;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Jianghu
{
    /// <summary>
    /// 江湖恩怨与天墉生死状一期服务端 RPC 消息号契约（全部引用自动生成的 Rpc 常量，零硬编码）。
    /// </summary>
    public readonly struct JianghuMessageIds
    {
        public uint GetProfile { get; }
        public uint SetRefuseStrangers { get; }
        public uint ClearDefeatMark { get; }
        public uint CreateDuelInvite { get; }
        public uint ConfirmDuelMember { get; }
        public uint RespondDuelInvite { get; }
        public uint ListGrudges { get; }
        public uint DismissGrudge { get; }
        public uint NotifyInvite { get; }
        public uint NotifyStatus { get; }
        public uint GetGuildGrudgeWall { get; }

        public bool IsSupported =>
            GetProfile != 0 && SetRefuseStrangers != 0 && ClearDefeatMark != 0
            && CreateDuelInvite != 0 && ConfirmDuelMember != 0 && RespondDuelInvite != 0
            && ListGrudges != 0 && DismissGrudge != 0
            && NotifyInvite != 0 && NotifyStatus != 0
            && GetGuildGrudgeWall != 0;

        public JianghuMessageIds(
            uint getProfile,
            uint setRefuseStrangers,
            uint clearDefeatMark,
            uint createDuelInvite,
            uint confirmDuelMember,
            uint respondDuelInvite,
            uint listGrudges,
            uint dismissGrudge,
            uint notifyInvite,
            uint notifyStatus,
            uint getGuildGrudgeWall)
        {
            GetProfile = getProfile;
            SetRefuseStrangers = setRefuseStrangers;
            ClearDefeatMark = clearDefeatMark;
            CreateDuelInvite = createDuelInvite;
            ConfirmDuelMember = confirmDuelMember;
            RespondDuelInvite = respondDuelInvite;
            ListGrudges = listGrudges;
            DismissGrudge = dismissGrudge;
            NotifyInvite = notifyInvite;
            NotifyStatus = notifyStatus;
            GetGuildGrudgeWall = getGuildGrudgeWall;
        }

        public static JianghuMessageIds Generated => new JianghuMessageIds(
            SceneJianghuClientPlayerRpc.GetJianghuProfileMessageId,
            SceneJianghuClientPlayerRpc.SetJianghuRefuseStrangersMessageId,
            SceneJianghuClientPlayerRpc.ClearJianghuDefeatMarkMessageId,
            MatchServiceRpc.CreateJianghuDuelInviteMessageId,
            MatchServiceRpc.ConfirmJianghuDuelMemberMessageId,
            MatchServiceRpc.RespondJianghuDuelInviteMessageId,
            MatchServiceRpc.ListJianghuGrudgesMessageId,
            MatchServiceRpc.DismissJianghuGrudgeMessageId,
            MatchServiceRpc.NotifyJianghuDuelInviteMessageId,
            MatchServiceRpc.NotifyJianghuDuelStatusMessageId,
            GuildServiceRpc.GetGuildJianghuGrudgeWallMessageId);
    }

    public enum JianghuInviteActionKind : byte
    {
        None = 0,
        CaptainRespond = 1,
        MemberConfirm = 2,
    }

    /// <summary>
    /// 江湖恩怨与天墉生死状纯 C# 文案、倒计时与状态判定辅助（零 UnityEngine 依赖，WebGL2/IL2CPP 安全）。
    /// 所有展示文案严守仙侠江湖合规措辞，无强制约战或敏感违禁词。
    /// </summary>
    public static class JianghuModels
    {
        public const uint ItemGoldWrit = 3415;
        public const uint ItemClearCharm = 3416;
        public const uint SpiritShopGoodsGoldWrit = 305;
        public const uint SpiritShopGoodsClearCharm = 306;
        public const ulong DefaultSilverWritCost = 500;
        public const ulong DefaultSilverClearCost = 1000;
        public const uint StreakHighlightThreshold = 3;

        public static ulong EstimateServerNowMs(ulong anchorServerMs, float anchorClockSec, float nowClockSec)
        {
            if (anchorServerMs == 0) return 0;
            float elapsed = nowClockSec - anchorClockSec;
            if (elapsed <= 0f || float.IsNaN(elapsed) || float.IsInfinity(elapsed)) return anchorServerMs;
            return anchorServerMs + (ulong)(elapsed * 1000.0);
        }

        public static uint RemainingSeconds(ulong expiresAtMs, ulong estimatedServerNowMs)
        {
            if (expiresAtMs == 0 || estimatedServerNowMs == 0 || estimatedServerNowMs >= expiresAtMs) return 0;
            ulong diffMs = expiresAtMs - estimatedServerNowMs;
            return (uint)((diffMs + 999UL) / 1000UL);
        }

        public static string FormatMinutesSeconds(uint totalSeconds)
        {
            uint minutes = totalSeconds / 60u;
            uint seconds = totalSeconds % 60u;
            return $"{minutes.ToString("00", CultureInfo.InvariantCulture)}:{seconds.ToString("00", CultureInfo.InvariantCulture)}";
        }

        public static string FormatDefeatMark(global::JianghuProfileView profile)
        {
            if (profile == null || !profile.HasActiveDefeatMark) return string.Empty;
            string winner = string.IsNullOrWhiteSpace(profile.DefeatMarkWinnerName)
                ? UiText.Get(UiTextIds.GAME_JIANGHU_0039)
                : profile.DefeatMarkWinnerName.Trim();
            return profile.DefeatMarkIsGuildName
                ? UiText.Format(UiTextIds.GAME_JIANGHU_0040,winner)
                : UiText.Format(UiTextIds.GAME_JIANGHU_0041,winner);
        }

        public static string FormatClearBadge() => UiText.Get(UiTextIds.GAME_JIANGHU_0042);

        public static string FormatWritTier(global::Match.JianghuWritTier tier, ulong silverWritCost = DefaultSilverWritCost)
        {
            ulong cost = silverWritCost > 0 ? silverWritCost : DefaultSilverWritCost;
            return tier == global::Match.JianghuWritTier.GoldItem
                ? UiText.Get(UiTextIds.GAME_JIANGHU_0043)
                : UiText.Format(UiTextIds.GAME_JIANGHU_0044,cost.ToString(CultureInfo.InvariantCulture));
        }

        public static string FormatWritShort(global::Match.JianghuWritTier tier)
            => tier == global::Match.JianghuWritTier.GoldItem ? UiText.Get(UiTextIds.GAME_JIANGHU_0045) : UiText.Get(UiTextIds.GAME_JIANGHU_0046);

        public static string FormatWritShort(uint rawTier)
            => rawTier == (uint)global::Match.JianghuWritTier.GoldItem ? UiText.Get(UiTextIds.GAME_JIANGHU_0045) : UiText.Get(UiTextIds.GAME_JIANGHU_0046);

        public static string FormatInviteState(global::Match.JianghuDuelInviteState state) => state switch
        {
            global::Match.JianghuDuelInviteState.AwaitingChallengerTeam => UiText.Get(UiTextIds.GAME_JIANGHU_0047),
            global::Match.JianghuDuelInviteState.PendingTarget => UiText.Get(UiTextIds.GAME_JIANGHU_0048),
            global::Match.JianghuDuelInviteState.AwaitingTargetTeam => UiText.Get(UiTextIds.GAME_JIANGHU_0049),
            global::Match.JianghuDuelInviteState.Matched => UiText.Get(UiTextIds.GAME_JIANGHU_0050),
            global::Match.JianghuDuelInviteState.Declined => UiText.Get(UiTextIds.GAME_JIANGHU_0051),
            global::Match.JianghuDuelInviteState.Aborted => UiText.Get(UiTextIds.GAME_JIANGHU_0052),
            _ => UiText.Get(UiTextIds.GAME_JIANGHU_0053),
        };

        public static string FormatStatusReason(string reasonCode) => reasonCode switch
        {
            "matched" => UiText.Get(UiTextIds.GAME_JIANGHU_0054),
            "declined" => UiText.Get(UiTextIds.GAME_JIANGHU_0055),
            "expired" => UiText.Get(UiTextIds.GAME_JIANGHU_0056),
            "member_declined" => UiText.Get(UiTextIds.GAME_JIANGHU_0057),
            "team_changed" => UiText.Get(UiTextIds.GAME_JIANGHU_0058),
            _ => UiText.Get(UiTextIds.GAME_JIANGHU_0059),
        };

        public static bool IsInviteTerminal(global::Match.JianghuDuelInviteState state)
            => state == global::Match.JianghuDuelInviteState.Matched
                || state == global::Match.JianghuDuelInviteState.Declined
                || state == global::Match.JianghuDuelInviteState.Aborted;

        public static ulong InviteDeadlineMs(global::Match.JianghuDuelInviteView invite)
        {
            if (invite == null) return 0;
            if (invite.State == global::Match.JianghuDuelInviteState.AwaitingChallengerTeam
                || invite.State == global::Match.JianghuDuelInviteState.AwaitingTargetTeam)
            {
                return invite.ConfirmDeadlineMs > 0 ? invite.ConfirmDeadlineMs : invite.ExpiresAtMs;
            }
            return invite.ExpiresAtMs;
        }

        public static JianghuInviteActionKind InviteNeedsMyAction(global::Match.JianghuDuelInviteView invite, ulong myPlayerId)
        {
            if (invite == null || myPlayerId == 0 || IsInviteTerminal(invite.State))
                return JianghuInviteActionKind.None;

            if (invite.State == global::Match.JianghuDuelInviteState.PendingTarget)
                return invite.TargetCaptainId == myPlayerId
                    ? JianghuInviteActionKind.CaptainRespond
                    : JianghuInviteActionKind.None;

            if (invite.State == global::Match.JianghuDuelInviteState.AwaitingChallengerTeam)
            {
                for (int i = 0; i < invite.ChallengerMembers.Count; i++)
                {
                    var m = invite.ChallengerMembers[i];
                    if (m != null && m.PlayerId == myPlayerId && !m.Confirmed)
                        return JianghuInviteActionKind.MemberConfirm;
                }
            }
            else if (invite.State == global::Match.JianghuDuelInviteState.AwaitingTargetTeam)
            {
                for (int i = 0; i < invite.TargetMembers.Count; i++)
                {
                    var m = invite.TargetMembers[i];
                    if (m != null && m.PlayerId == myPlayerId && !m.Confirmed)
                        return JianghuInviteActionKind.MemberConfirm;
                }
            }

            return JianghuInviteActionKind.None;
        }

        public static string FormatStreakBadge(uint winStreak, uint loseStreak)
        {
            if (winStreak >= StreakHighlightThreshold)
                return UiText.Format(UiTextIds.GAME_JIANGHU_0060,winStreak.ToString(CultureInfo.InvariantCulture));
            if (loseStreak > 0)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0061);
            return string.Empty;
        }

        public static string FormatOutcome(uint outcome) => outcome switch
        {
            1 => UiText.Get(UiTextIds.GAME_JIANGHU_0062),
            2 => UiText.Get(UiTextIds.GAME_JIANGHU_0063),
            3 => UiText.Get(UiTextIds.GAME_JIANGHU_0064),
            _ => "—",
        };

        public static string DescribeTip(uint tipId)
        {
            if (tipId == 0) return string.Empty;
            if (tipId == (uint)global::jianghu_error.KJianghuDuelDisabled)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0065);
            if (tipId == (uint)global::jianghu_error.KJianghuBlockedByPeer)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0066);
            if (tipId == (uint)global::jianghu_error.KJianghuTargetRefusesStrangers)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0067);
            if (tipId == (uint)global::jianghu_error.KJianghuSelfRefusesStrangers)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0068);
            if (tipId == (uint)global::jianghu_error.KJianghuSameTargetCooldown)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0069);
            if (tipId == (uint)global::jianghu_error.KJianghuDailyInviteLimitReached)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0070);
            if (tipId == (uint)global::jianghu_error.KJianghuTeamSizeMismatch)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0071);
            if (tipId == (uint)global::jianghu_error.KJianghuTeamChangedAborted)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0072);
            if (tipId == (uint)global::jianghu_error.KJianghuInsufficientWritOrSilver)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0073);
            if (tipId == (uint)global::jianghu_error.KJianghuInvitePendingOrExpired)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0074);
            if (tipId == (uint)global::jianghu_error.KJianghuNotInviteParticipant)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0075);
            if (tipId == (uint)global::jianghu_error.KJianghuNoActiveDefeatMark)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0076);
            if (tipId == (uint)global::jianghu_error.KJianghuGrudgeNotFound)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0077);
            if (tipId == (uint)global::jianghu_error.KJianghuServiceBusy)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0078);
            if (tipId == (uint)global::common_error.KRateLimitExceeded)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0079);
            if (tipId == (uint)global::common_error.KServiceUnavailable)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0080);
            if (tipId == (uint)global::common_error.KInvalidParameter)
                return UiText.Get(UiTextIds.GAME_JIANGHU_0081);
            // 其余的码（对方不在线、正在战斗、上一场的银两还没结完……）用服务端提示表自带的文案，表里也没有才露编号。
            return UiText.TryGetTip(tipId, out string shared)
                ? shared
                : UiText.Format(UiTextIds.GAME_JIANGHU_0082,tipId.ToString(CultureInfo.InvariantCulture));
        }
    }
}
