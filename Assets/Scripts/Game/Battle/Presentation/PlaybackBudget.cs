using System;

namespace MmorpgClient.Game.Battle.Presentation
{
    /// <summary>
    /// 回合演出跟着服务端的时间表走(纯 C#,EditMode 可测)。
    ///
    /// 服务端结算一回合时就定好三个时刻:战斗打到 round_end_start_ms,回合结束停到 action_window_start_ms,
    /// 然后开始收集指令。每次出手播之前,把离「回合结束」还剩的时间平分给没播的出手:动画短就在最后一拍等满,
    /// 长就加快。各端都对着同一份时间表,所以播得一样快;回合结果到得晚,后面的出手会自己追上。
    /// </summary>
    public static class PlaybackBudget
    {
        /// <summary>加快的上限(再快动作就读不出来了)。到上限还赶不上时,调用方在开始收集指令那一刻直接落终态。</summary>
        public const float MaxSpeed = 6f;
        /// <summary>回合结束的结算提前这么久播完,最后一个数字才看得清。</summary>
        public const float RoundEndReserveSeconds = 0.5f;

        /// <summary>
        /// 第 index 拍开始前定这次出手的播放倍率;动画比分到的时间短时,把差额加在这次出手的最后一拍上。
        /// 返回 null = 这一拍不是一次出手的开头,沿用当前倍率。
        /// </summary>
        public static float? PaceSlot(TurnPlan plan, int index, long serverNowMs, long roundEndStartMs, long actionWindowStartMs)
        {
            if (!plan.Beats[index].StartsSlot) return null;

            int end = index + 1;
            while (end < plan.Count && !plan.Beats[end].StartsSlot) end++;
            float naturalSeconds = 0f;
            for (int i = index; i < end; i++)
                naturalSeconds += TurnPlan.EffectiveSeconds(plan.Beats[i], i == plan.Count - 1);

            bool isRoundEnd = index >= plan.RoundEndBeatIndex;
            float availableSeconds;
            if (isRoundEnd)
            {
                availableSeconds = (actionWindowStartMs - serverNowMs) / 1000f - RoundEndReserveSeconds;
            }
            else
            {
                int slotsLeft = 1;
                for (int i = end; i < plan.RoundEndBeatIndex; i++)
                    if (plan.Beats[i].StartsSlot) slotsLeft++;
                availableSeconds = (roundEndStartMs - serverNowMs) / 1000f / slotsLeft;
            }

            if (naturalSeconds > availableSeconds)
                return availableSeconds > 0f ? Math.Min(MaxSpeed, naturalSeconds / availableSeconds) : MaxSpeed;
            if (!isRoundEnd) plan.Beats[end - 1].DurationSeconds += availableSeconds - naturalSeconds;
            return 1f;
        }
    }

    /// <summary>
    /// 战斗服务器的时钟。玩家本机时间可能不准,倒计时和演出节奏都按服务端状态里的 server_time_ms 校准。
    /// 收到得越及时估得越准,所以只留差值最大的那次;换一场战斗(可能换了服务器)重新校准。
    /// </summary>
    public sealed class BattleServerClock
    {
        private ulong _battleId;
        private long? _offsetMs;

        /// <param name="localNowMs">本机单调时钟,不能用会被玩家改动的系统时间。</param>
        public void Observe(ulong battleId, ulong serverTimeMs, long localNowMs)
        {
            if (battleId != _battleId)
            {
                _battleId = battleId;
                _offsetMs = null;
            }
            if (serverTimeMs == 0UL) return;
            long offsetMs = (long)serverTimeMs - localNowMs;
            if (_offsetMs == null || offsetMs > _offsetMs) _offsetMs = offsetMs;
        }

        /// <summary>服务端当前时间;这场战斗还没校准过(战报回放、离线演示)时返回 fallbackMs。</summary>
        public long NowMs(long localNowMs, long fallbackMs)
            => _offsetMs.HasValue ? localNowMs + _offsetMs.Value : fallbackMs;
    }
}
