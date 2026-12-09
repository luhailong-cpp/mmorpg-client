using System;
using MmorpgClient.Localization;
using Teampb;

namespace MmorpgClient.Game.Team.Voice
{
    /// <summary>组队实时语音双语文案（随 <see cref="UiText.CurrentLanguage"/> 自动切换中/英，避免英文包残留硬编码中文）。</summary>
    public static class TeamVoiceStrings
    {
        public static bool IsEnglish =>
            string.Equals(UiText.CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);

        public static string JoinVoice => IsEnglish ? "Join Voice" : "开启语音";
        public static string LeaveVoice => IsEnglish ? "Leave Voice" : "退出语音";
        public static string Connecting => IsEnglish ? "Joining..." : "连接中…";
        public static string MicOn => IsEnglish ? "Mic On" : "麦克风开";
        public static string MicMuted => IsEnglish ? "Mic Off" : "已闭麦";
        public static string SpeakerOn => IsEnglish ? "Audio On" : "听筒开";
        public static string SpeakerMuted => IsEnglish ? "Muted" : "已静音";
        public static string SpeakingTag => IsEnglish ? " [Voice]" : " [语音]";

        public static string Preparing => IsEnglish ? "Preparing team voice..." : "正在准备组队语音…";
        public static string RequestingToken => IsEnglish ? "Requesting voice credentials..." : "正在申请语音凭证…";
        public static string Connected => IsEnglish ? "Team voice connected" : "队内语音已连接";
        public static string TeamChangedLeft => IsEnglish ? "Left voice due to team change" : "队伍变动，已自动退出语音";
        public static string DisconnectedLeft => IsEnglish ? "Voice ended after disconnect" : "连接断开，语音已退出";
        public static string ChannelDisconnected => IsEnglish ? "Voice disconnected" : "语音已断开";
        public static string MismatchedTeam => IsEnglish ? "Voice credentials do not match current team" : "语音凭证与当前队伍不匹配";

        public static string PrepareFailed(string detail) => FormatError(IsEnglish ? "Voice setup failed" : "语音准备失败", detail);
        public static string JoinFailed(string detail) => FormatError(IsEnglish ? "Failed to join voice" : "加入语音失败", detail);
        public static string TokenFailed(string detail) => FormatError(IsEnglish ? "Failed to fetch voice credentials" : "获取语音凭证失败", detail);
        public static string Interrupted(string detail) => FormatError(IsEnglish ? "Voice interrupted" : "语音中断", detail);

        public static string FormatServerTip(uint tipId)
        {
            if (tipId == (uint)common_error.KFeatureUnavailable)
                return IsEnglish ? "Team voice is not enabled on this server" : "当前区服暂未开放组队语音";
            if (tipId == (uint)team_error.KTeamHasNotTeamId)
                return IsEnglish ? "Team state changed, please try again" : "当前队伍状态已变更，请重试";
            if (tipId == (uint)common_error.KRateLimitExceeded)
                return IsEnglish ? "Too many requests, please wait" : "操作过于频繁，请稍候再试";
            if (tipId != 0)
                return IsEnglish ? "Voice credential error (" + tipId + ")" : "语音凭证获取失败(" + tipId + ")";
            return IsEnglish ? "Failed to fetch voice credentials" : "语音凭证获取失败";
        }

        private static string FormatError(string prefix, string detail)
        {
            if (string.IsNullOrWhiteSpace(detail)) return prefix;
            return IsEnglish ? prefix + ": " + detail : prefix + "：" + detail;
        }
    }
}
