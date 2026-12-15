using MmorpgClient.Localization;

namespace MmorpgClient.Game.Team.Voice
{
    /// <summary>组队实时语音的界面文案，全部取自本地化表。</summary>
    public static class TeamVoiceStrings
    {
        public static string JoinVoice => UiText.Get(UiTextIds.GAME_TEAM_0177);
        public static string LeaveVoice => UiText.Get(UiTextIds.GAME_TEAM_0178);
        public static string Connecting => UiText.Get(UiTextIds.GAME_TEAM_0179);
        public static string MicOn => UiText.Get(UiTextIds.GAME_TEAM_0180);
        public static string MicMuted => UiText.Get(UiTextIds.GAME_TEAM_0181);
        public static string SpeakerOn => UiText.Get(UiTextIds.GAME_TEAM_0182);
        public static string SpeakerMuted => UiText.Get(UiTextIds.GAME_TEAM_0183);
        public static string SpeakingTag => UiText.Get(UiTextIds.GAME_TEAM_0184);

        public static string Preparing => UiText.Get(UiTextIds.GAME_TEAM_0185);
        public static string RequestingToken => UiText.Get(UiTextIds.GAME_TEAM_0186);
        public static string Connected => UiText.Get(UiTextIds.GAME_TEAM_0187);
        public static string TeamChangedLeft => UiText.Get(UiTextIds.GAME_TEAM_0188);
        public static string DisconnectedLeft => UiText.Get(UiTextIds.GAME_TEAM_0189);
        public static string ChannelDisconnected => UiText.Get(UiTextIds.GAME_TEAM_0190);
        public static string MismatchedTeam => UiText.Get(UiTextIds.GAME_TEAM_0191);

        public static string PrepareFailed(string detail) => FormatError(UiTextIds.GAME_TEAM_0192, detail);
        public static string JoinFailed(string detail) => FormatError(UiTextIds.GAME_TEAM_0193, detail);
        public static string TokenFailed(string detail) => FormatError(UiTextIds.GAME_TEAM_0194, detail);
        public static string Interrupted(string detail) => FormatError(UiTextIds.GAME_TEAM_0195, detail);

        public static string FormatServerTip(uint tipId)
        {
            if (tipId == (uint)common_error.KFeatureUnavailable)
                return UiText.Get(UiTextIds.GAME_TEAM_0196);
            if (tipId == (uint)team_error.KTeamHasNotTeamId)
                return UiText.Get(UiTextIds.GAME_TEAM_0197);
            if (tipId == (uint)common_error.KRateLimitExceeded)
                return UiText.Get(UiTextIds.GAME_TEAM_0198);
            if (tipId != 0)
                return UiText.Format(UiTextIds.GAME_TEAM_0199, tipId);
            return UiText.Get(UiTextIds.GAME_TEAM_0200);
        }

        private static string FormatError(uint titleId, string detail)
        {
            string title = UiText.Get(titleId);
            return string.IsNullOrWhiteSpace(detail) ? title : UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, title, detail);
        }
    }
}
