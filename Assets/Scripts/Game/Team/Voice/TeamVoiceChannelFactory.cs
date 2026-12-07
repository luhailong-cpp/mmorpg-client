namespace MmorpgClient.Game.Team.Voice
{
    /// <summary>
    /// 运行期按平台选择唯一的组队实时语音实现（GoF Factory）：
    /// - 抖音小游戏（tt.getRtcEngine）→ DouyinMinigameVoiceChannel（严格先判 tt 再判 wx）
    /// - 微信小游戏（wx.joinVoIPChat）→ WechatMinigameVoiceChannel
    /// - 标准浏览器 WebGL / PC / iOS / Android → LiveKitTeamVoiceChannel（开启对应编译宏时）或 NullTeamVoiceChannel
    /// </summary>
    public static class TeamVoiceChannelFactory
    {
        public static ITeamVoiceChannel CreateDefault()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            int host = MinigameVoiceNative.Host();
            if (host == 2) return new DouyinMinigameVoiceChannel();
            if (host == 1) return new WechatMinigameVoiceChannel();
            return LiveKitTeamVoiceChannel.IsCompiledEnabled
                ? (ITeamVoiceChannel)new LiveKitTeamVoiceChannel()
                : NullTeamVoiceChannel.Instance;
#else
            return LiveKitTeamVoiceChannel.IsCompiledEnabled
                ? (ITeamVoiceChannel)new LiveKitTeamVoiceChannel()
                : NullTeamVoiceChannel.Instance;
#endif
        }
    }
}
