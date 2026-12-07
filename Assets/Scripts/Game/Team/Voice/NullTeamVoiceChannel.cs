using System;
using System.Collections.Generic;
using Teampb;

namespace MmorpgClient.Game.Team.Voice
{
    /// <summary>
    /// 默认空语音通道（首审未启用 LiveKit 宏或运行于无语音能力的宿主时使用）：
    /// 恒定 IsSupported=false，确保前端整块隐藏入口且零原生 SDK 依赖。
    /// </summary>
    public sealed class NullTeamVoiceChannel : ITeamVoiceChannel
    {
        public static readonly NullTeamVoiceChannel Instance = new NullTeamVoiceChannel();
        private static readonly IReadOnlyList<string> EmptySpeakers = Array.Empty<string>();

        public TeamVoicePlatform Platform => TeamVoicePlatform.Unspecified;
        public bool IsSupported => false;
        public TeamVoiceConnectionState ConnectionState => TeamVoiceConnectionState.Disconnected;
        public bool IsMicMuted => true;
        public bool IsSpeakerMuted => false;
        public IReadOnlyList<string> ActiveSpeakerIds => EmptySpeakers;

        public event Action<TeamVoiceConnectionState, string> ConnectionStateChanged
        {
            add { }
            remove { }
        }

        public event Action<IReadOnlyList<string>> ActiveSpeakersChanged
        {
            add { }
            remove { }
        }

        public void PrepareJoinMetadata(Action<string> onLoginCodeReady, Action<string> onFailed)
        {
            onFailed?.Invoke("voice_channel_disabled");
        }

        public void Join(TeamVoiceJoinRequest request, Action<TeamVoiceOpResult> onCompleted)
        {
            onCompleted?.Invoke(TeamVoiceOpResult.Fail("voice_channel_disabled", "voice channel is disabled"));
        }

        public void Leave() { }
        public void SetMicMuted(bool muted) { }
        public void SetSpeakerMuted(bool muted) { }
        public void Dispose() { }
    }
}
