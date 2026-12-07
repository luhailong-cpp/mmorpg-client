using System;
using System.Collections.Generic;
using Teampb;

namespace MmorpgClient.Game.Team.Voice
{
    public enum TeamVoiceConnectionState
    {
        Disconnected = 0,
        Preparing = 1,
        Connecting = 2,
        Connected = 3,
        Disconnecting = 4,
        Failed = 5,
    }

    public readonly struct TeamVoiceOpResult
    {
        public bool Succeeded { get; }
        public string ErrorCode { get; }
        public string ErrorMessage { get; }

        public TeamVoiceOpResult(bool succeeded, string errorCode = "", string errorMessage = "")
        {
            Succeeded = succeeded;
            ErrorCode = errorCode ?? string.Empty;
            ErrorMessage = errorMessage ?? string.Empty;
        }

        public static TeamVoiceOpResult Ok() => new TeamVoiceOpResult(true);

        public static TeamVoiceOpResult Fail(string errorCode, string errorMessage = "")
            => new TeamVoiceOpResult(false, errorCode, errorMessage);
    }

    /// <summary>服务端签发的不可变组队实时语音进房参数快照（跨平台统一承载）。</summary>
    public sealed class TeamVoiceJoinRequest
    {
        public TeamVoicePlatform Platform { get; }
        public ulong TeamId { get; }
        public ulong MembershipEpoch { get; }
        public long ExpireAtMs { get; }
        public bool StartMicMuted { get; }
        public bool StartSpeakerMuted { get; }

        // LiveKit（PC / iOS / Android / 标准 WebGL）
        public string LiveKitServerUrl { get; }
        public string LiveKitRoomName { get; }
        public string LiveKitParticipantIdentity { get; }
        public string LiveKitAccessToken { get; }

        // 微信小游戏（wx.joinVoIPChat）
        public string WechatGroupId { get; }
        public string WechatNonceStr { get; }
        public long WechatTimeStamp { get; }
        public string WechatSignature { get; }

        // 抖音小游戏（tt.getRtcEngine / 火山 RTC）
        public string DouyinAppId { get; }
        public string DouyinChannelId { get; }
        public string DouyinUserId { get; }
        public string DouyinToken { get; }

        public TeamVoiceJoinRequest(
            TeamVoicePlatform platform,
            ulong teamId,
            ulong membershipEpoch,
            long expireAtMs,
            bool startMicMuted,
            bool startSpeakerMuted,
            string liveKitServerUrl = "",
            string liveKitRoomName = "",
            string liveKitParticipantIdentity = "",
            string liveKitAccessToken = "",
            string wechatGroupId = "",
            string wechatNonceStr = "",
            long wechatTimeStamp = 0,
            string wechatSignature = "",
            string douyinAppId = "",
            string douyinChannelId = "",
            string douyinUserId = "",
            string douyinToken = "")
        {
            Platform = platform;
            TeamId = teamId;
            MembershipEpoch = membershipEpoch;
            ExpireAtMs = expireAtMs;
            StartMicMuted = startMicMuted;
            StartSpeakerMuted = startSpeakerMuted;
            LiveKitServerUrl = liveKitServerUrl ?? string.Empty;
            LiveKitRoomName = liveKitRoomName ?? string.Empty;
            LiveKitParticipantIdentity = liveKitParticipantIdentity ?? string.Empty;
            LiveKitAccessToken = liveKitAccessToken ?? string.Empty;
            WechatGroupId = wechatGroupId ?? string.Empty;
            WechatNonceStr = wechatNonceStr ?? string.Empty;
            WechatTimeStamp = wechatTimeStamp;
            WechatSignature = wechatSignature ?? string.Empty;
            DouyinAppId = douyinAppId ?? string.Empty;
            DouyinChannelId = douyinChannelId ?? string.Empty;
            DouyinUserId = douyinUserId ?? string.Empty;
            DouyinToken = douyinToken ?? string.Empty;
        }

        public static TeamVoiceJoinRequest FromProto(RequestTeamVoiceTokenResponse resp, bool startMicMuted, bool startSpeakerMuted)
        {
            if (resp == null) throw new ArgumentNullException(nameof(resp));
            return new TeamVoiceJoinRequest(
                resp.Platform,
                resp.TeamId,
                resp.MembershipEpoch,
                resp.ExpireAtMs,
                startMicMuted,
                startSpeakerMuted,
                liveKitServerUrl: resp.Livekit?.ServerUrl,
                liveKitRoomName: resp.Livekit?.RoomName,
                liveKitParticipantIdentity: resp.Livekit?.ParticipantIdentity,
                liveKitAccessToken: resp.Livekit?.AccessToken,
                wechatGroupId: resp.Wechat?.GroupId,
                wechatNonceStr: resp.Wechat?.NonceStr,
                wechatTimeStamp: resp.Wechat?.TimeStamp ?? 0,
                wechatSignature: resp.Wechat?.Signature,
                douyinAppId: resp.Douyin?.AppId,
                douyinChannelId: resp.Douyin?.ChannelId,
                douyinUserId: resp.Douyin?.UserId,
                douyinToken: resp.Douyin?.Token);
        }
    }

    /// <summary>
    /// 极薄的组队实时语音通道抽象（按平台分流实现）：
    /// - PC / iOS / Android / 标准 WebGL → <see cref="LiveKitTeamVoiceChannel"/>
    /// - 微信小游戏 → WechatMinigameVoiceChannel (wx.joinVoIPChat)
    /// - 抖音小游戏 → DouyinMinigameVoiceChannel (tt.getRtcEngine / 火山 RTC)
    /// - 默认未开启或不支持宿主 → <see cref="NullTeamVoiceChannel"/>
    /// </summary>
    public interface ITeamVoiceChannel : IDisposable
    {
        TeamVoicePlatform Platform { get; }
        bool IsSupported { get; }
        TeamVoiceConnectionState ConnectionState { get; }
        bool IsMicMuted { get; }
        bool IsSpeakerMuted { get; }
        IReadOnlyList<string> ActiveSpeakerIds { get; }

        event Action<TeamVoiceConnectionState, string> ConnectionStateChanged;
        event Action<IReadOnlyList<string>> ActiveSpeakersChanged;

        /// <summary>
        /// 进房前置元数据采集（例如微信小游戏先调 wx.login 获取一次性 code 给服务端签 VoIPChat；
        /// 其余平台直接同步返回空串）。严禁在非玩家点击事件中静默触发麦克风权限。
        /// </summary>
        void PrepareJoinMetadata(Action<string> onLoginCodeReady, Action<string> onFailed);

        void Join(TeamVoiceJoinRequest request, Action<TeamVoiceOpResult> onCompleted);

        void Leave();

        void SetMicMuted(bool muted);

        void SetSpeakerMuted(bool muted);
    }
}
