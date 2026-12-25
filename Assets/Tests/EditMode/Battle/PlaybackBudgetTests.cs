using MmorpgClient.Game.Battle.Presentation;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Battle
{
    /// <summary>
    /// 回合演出对着服务端时间表播(PlaybackBudget.PaceSlot),以及战斗服务器的时钟(BattleServerClock)。
    /// 用例统一用两次出手的时间表:战斗 0 到 3 秒,回合结束 3 到 6 秒,6 秒起收集指令。
    /// </summary>
    public sealed class PlaybackBudgetTests
    {
        private const float Eps = 1e-3f;
        private const long RoundEndStartMs = 3_000L;
        private const long CollectStartMs = 6_000L;

        /// <summary>前 roundEndBeatIndex 拍是出手,其余是回合结束的结算。</summary>
        private static TurnPlan Plan(int roundEndBeatIndex, params (float Seconds, bool StartsSlot)[] beats)
        {
            var plan = new TurnPlan { RoundEndBeatIndex = roundEndBeatIndex };
            foreach (var beat in beats)
                plan.Beats.Add(new Beat { DurationSeconds = beat.Seconds, StartsSlot = beat.StartsSlot });
            return plan;
        }

        private static float? Pace(TurnPlan plan, int index, long nowMs)
            => PlaybackBudget.PaceSlot(plan, index, nowMs, RoundEndStartMs, CollectStartMs);

        [Test]
        public void ShortAction_PlaysAtNormalSpeed_AndWaitsOutItsShare()
        {
            var plan = Plan(2, (0.9f, true), (0.9f, true));

            Assert.AreEqual(1f, Pace(plan, 0, 0).Value, Eps);
            Assert.AreEqual(1.5f, plan.Beats[0].DurationSeconds, Eps);
            Assert.AreEqual(1f, Pace(plan, 1, 1_500).Value, Eps);
            Assert.AreEqual(1.5f, plan.Beats[1].DurationSeconds, Eps);
        }

        [Test]
        public void LongAction_SpeedsUp_AndLeavesTheNextOneItsShare()
        {
            var plan = Plan(2, (3f, true), (0.9f, true));

            Assert.AreEqual(2f, Pace(plan, 0, 0).Value, Eps);
            Assert.AreEqual(3f, plan.Beats[0].DurationSeconds, Eps);
            Assert.AreEqual(1f, Pace(plan, 1, 1_500).Value, Eps);
            Assert.AreEqual(1.5f, plan.Beats[1].DurationSeconds, Eps);
        }

        [Test]
        public void ActionWithSeveralBeats_IsPacedOnce_AndWaitsOnItsLastBeat()
        {
            // 一次出手 = 攻击 0.9 秒 + 反击或倒下 0.3 秒
            var plan = Plan(3, (0.9f, true), (0.3f, false), (0.9f, true));

            Assert.AreEqual(1f, Pace(plan, 0, 0).Value, Eps);
            Assert.AreEqual(0.9f, plan.Beats[0].DurationSeconds, Eps);
            Assert.AreEqual(0.6f, plan.Beats[1].DurationSeconds, Eps);
            Assert.IsNull(Pace(plan, 1, 900));
        }

        [Test]
        public void LateResult_CatchesUp_ButNeverFasterThanMaxSpeed()
        {
            // 晚到 2 秒:剩 1 秒两次出手平分
            Assert.AreEqual(1.8f, Pace(Plan(2, (0.9f, true), (0.9f, true)), 0, 2_000).Value, Eps);
            Assert.AreEqual(PlaybackBudget.MaxSpeed, Pace(Plan(1, (0.9f, true)), 0, 2_900).Value, Eps);
            Assert.AreEqual(PlaybackBudget.MaxSpeed, Pace(Plan(1, (0.9f, true)), 0, 3_500).Value, Eps);
        }

        [Test]
        public void RoundEndSettlement_OnlySpeedsUp_AndTakesNoTimeFromActions()
        {
            var plan = Plan(1, (0.9f, true), (0.6f, true), (0.6f, false));
            Assert.AreEqual(1f, Pace(plan, 0, 0).Value, Eps);
            Assert.AreEqual(3f, plan.Beats[0].DurationSeconds, Eps, "唯一一次出手独占整段战斗时间");
            Assert.AreEqual(1f, Pace(plan, 1, 3_000).Value, Eps);
            Assert.AreEqual(0.6f, plan.Beats[2].DurationSeconds, Eps, "结算不等满:剩下的时间显示倒计时");

            float available = (CollectStartMs - RoundEndStartMs) / 1000f - PlaybackBudget.RoundEndReserveSeconds;
            Assert.AreEqual(5f / available, Pace(Plan(0, (5f, true)), 0, 3_000).Value, Eps);
        }

        [Test]
        public void ServerClock_KeepsTheMostTimelySample()
        {
            var clock = new BattleServerClock();
            clock.Observe(battleId: 7, serverTimeMs: 10_000, localNowMs: 1_000);
            Assert.AreEqual(13_000L, clock.NowMs(4_000, fallbackMs: -1));

            clock.Observe(7, 12_000, 3_500); // 路上多花了半秒,估得更差
            Assert.AreEqual(13_000L, clock.NowMs(4_000, -1));
            clock.Observe(7, 14_000, 4_900); // 更及时
            Assert.AreEqual(14_100L, clock.NowMs(5_000, -1));
        }

        [Test]
        public void ServerClock_RecalibratesPerBattle_AndFallsBackWithoutServerTime()
        {
            var clock = new BattleServerClock();
            Assert.AreEqual(-1L, clock.NowMs(1_000, fallbackMs: -1));

            clock.Observe(7, 10_000, 1_000);
            clock.Observe(8, 0, 2_000); // 换了一场,这一帧没带服务端时间
            Assert.AreEqual(-1L, clock.NowMs(2_000, -1));
            clock.Observe(8, 5_000, 2_000);
            clock.Observe(8, 0, 3_000);
            Assert.AreEqual(5_500L, clock.NowMs(2_500, -1));
        }
    }
}
