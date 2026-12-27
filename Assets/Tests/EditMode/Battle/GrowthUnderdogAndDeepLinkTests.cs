using Match;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Ranked;
using MmorpgClient.Game.Share;
using MmorpgClient.Game.TrialJournal;
using MmorpgClient.Localization;
using MmorpgClient.Net;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Battle
{
    public sealed class GrowthUnderdogAndDeepLinkTests
    {
        [TearDown]
        public void TearDown()
        {
            MiniGameShareBridge.TestShareHandler = null;
            MiniGameShareBridge.TestClipboardSink = null;
        }

        [Test]
        public void DeepLinkQueryAndTokenRoundTrip()
        {
            string tjcQuery = MiniGameDeepLinkModels.BuildQueryString(DeepLinkShareKind.TrialChallengeCard, 1089UL);
            Assert.That(tjcQuery, Is.EqualTo("share=tjc&id=1089"));
            Assert.That(MiniGameDeepLinkModels.TryParseQuery(tjcQuery, out var parsedTjc), Is.True);
            Assert.That(parsedTjc.Kind, Is.EqualTo(DeepLinkShareKind.TrialChallengeCard));
            Assert.That(parsedTjc.TargetId, Is.EqualTo(1089UL));

            Assert.That(MiniGameDeepLinkModels.TryParseQuery("https://game.example.com/?share=br&id=900123#frag", out var parsedBr), Is.True);
            Assert.That(parsedBr.Kind, Is.EqualTo(DeepLinkShareKind.BattleReport));
            Assert.That(parsedBr.TargetId, Is.EqualTo(900123UL));

            Assert.That(MiniGameDeepLinkModels.TryParseQuery("?share=duel&id=4455", out var parsedDuel), Is.True);
            Assert.That(parsedDuel.Kind, Is.EqualTo(DeepLinkShareKind.OpenDuelInvite));
            Assert.That(parsedDuel.TargetId, Is.EqualTo(4455UL));

            Assert.That(MiniGameDeepLinkModels.TryParseQuery("share=br&id=0", out _), Is.False);
            Assert.That(MiniGameDeepLinkModels.TryParseQuery("share=unknown&id=99", out _), Is.False);

            string brToken = MiniGameDeepLinkModels.BuildChatToken(DeepLinkShareKind.BattleReport, 778899UL);
            Assert.That(brToken, Is.EqualTo("#BR:778899#"));
            string chatLine = "Watch this comeback " + brToken;
            Assert.That(MiniGameDeepLinkModels.TryParseBattleReportShareId(chatLine, out ulong shareId), Is.True);
            Assert.That(shareId, Is.EqualTo(778899UL));
            Assert.That(MiniGameDeepLinkModels.StripShareToken(chatLine), Is.EqualTo("Watch this comeback"));

            string duelLine = "Join my 1V1 #DUEL:556677# right now";
            Assert.That(MiniGameDeepLinkModels.TryParseAny(duelLine, out var anyDuel), Is.True);
            Assert.That(anyDuel.Kind, Is.EqualTo(DeepLinkShareKind.OpenDuelInvite));
            Assert.That(anyDuel.TargetId, Is.EqualTo(556677UL));
            Assert.That(MiniGameDeepLinkModels.StripShareToken(duelLine), Is.EqualTo("Join my 1V1 right now"));
        }

        [Test]
        public void MiniGameShareBridgeHostVsClipboardFallback()
        {
            string copied = null;
            string sharedTitle = null;
            string sharedQuery = null;

            MiniGameShareBridge.TestClipboardSink = text => copied = text;
            MiniGameShareBridge.TestShareHandler = (title, query) =>
            {
                sharedTitle = title;
                sharedQuery = query;
                return true;
            };

            bool hostUsed = MiniGameShareBridge.ShareOrCopy("TitleA", "share=br&id=12", "TitleA #BR:12#", out string hostToast);
            Assert.That(hostUsed, Is.True);
            Assert.That(sharedTitle, Is.EqualTo("TitleA"));
            Assert.That(sharedQuery, Is.EqualTo("share=br&id=12"));
            Assert.That(copied, Is.EqualTo("TitleA #BR:12#"));
            Assert.That(hostToast, Is.Not.Empty);

            copied = null;
            MiniGameShareBridge.TestShareHandler = (_, _) => false;
            bool fallbackUsed = !MiniGameShareBridge.ShareOrCopy("TitleB", "share=duel&id=34", "#DUEL:34#", out string clipToast);
            Assert.That(fallbackUsed, Is.True);
            Assert.That(copied, Is.EqualTo("#DUEL:34#"));
            Assert.That(clipToast, Does.Contain("#DUEL:34#"));
        }

        [Test]
        public void CounterplayDefeatDiagnosisPrioritiesAndUnderdogPvpHeadline()
        {
            // Priority 1: DiedToUnparriedCleave
            var cleaveEnd = new global::BattleEndS2C
            {
                Outcome = global::eBattleOutcome.BattleOutcomeSideBWin,
                Settlement = new global::BattleSettlementData
                {
                    Outcome = global::eBattleOutcome.BattleOutcomeSideBWin,
                    PlayerTeamIndex = 0u,
                    BossTrialKind = 4u,
                    TotalRounds = 5u,
                    TrialFacts = new global::BattleTrialJournalFacts
                    {
                        DiedToUnparriedCleave = true,
                        BossGuardHealTotal = 5000UL,
                        BossMaxHealth = 10000UL,
                        HitByUnbrokenBarrierBlast = true,
                        AllyControlledTurns = 4u,
                    },
                },
            };
            var cleaveReview = CoreGameplayLoopModels.BuildTacticalReview(cleaveEnd);
            Assert.That(cleaveReview, Is.Not.Null);
            Assert.That(cleaveReview.ReasonHeadline, Is.EqualTo(UiText.Get(UiTextIds.GAME_UNDERDOG_DIAG_CLEAVE_HEAD)));
            Assert.That(cleaveReview.NextMoveTip, Is.EqualTo(UiText.Get(UiTextIds.GAME_UNDERDOG_DIAG_CLEAVE_TIP)));

            // Priority 2: BossGuardHealTotal >= 15% BossMaxHealth when guard heal not broken
            var healEnd = new global::BattleEndS2C
            {
                Outcome = global::eBattleOutcome.BattleOutcomeSideBWin,
                Settlement = new global::BattleSettlementData
                {
                    Outcome = global::eBattleOutcome.BattleOutcomeSideBWin,
                    PlayerTeamIndex = 0u,
                    BossTrialKind = 1u,
                    TotalRounds = 7u,
                    TrialFacts = new global::BattleTrialJournalFacts
                    {
                        BossGuardHealTotal = 1600UL,
                        BossMaxHealth = 10000UL,
                    },
                },
            };
            var healReview = CoreGameplayLoopModels.BuildTacticalReview(healEnd);
            Assert.That(healReview.ReasonHeadline, Is.EqualTo(UiText.Get(UiTextIds.GAME_UNDERDOG_DIAG_HEAL_HEAD)));

            // Priority 3: Unbroken barrier blast
            var barrierEnd = new global::BattleEndS2C
            {
                Outcome = global::eBattleOutcome.BattleOutcomeSideBWin,
                Settlement = new global::BattleSettlementData
                {
                    Outcome = global::eBattleOutcome.BattleOutcomeSideBWin,
                    PlayerTeamIndex = 0u,
                    BossTrialKind = 3u,
                    TotalRounds = 6u,
                    TrialFacts = new global::BattleTrialJournalFacts
                    {
                        HitByUnbrokenBarrierBlast = true,
                    },
                },
            };
            var barrierReview = CoreGameplayLoopModels.BuildTacticalReview(barrierEnd);
            Assert.That(barrierReview.ReasonHeadline, Is.EqualTo(UiText.Get(UiTextIds.GAME_UNDERDOG_DIAG_BARRIER_HEAD)));

            // Priority 4: Controlled >= 2 turns with 0 purify casts
            var controlEnd = new global::BattleEndS2C
            {
                Outcome = global::eBattleOutcome.BattleOutcomeSideBWin,
                Settlement = new global::BattleSettlementData
                {
                    Outcome = global::eBattleOutcome.BattleOutcomeSideBWin,
                    PlayerTeamIndex = 0u,
                    BossTrialKind = 2u,
                    TotalRounds = 8u,
                    TrialFacts = new global::BattleTrialJournalFacts
                    {
                        AllyControlledTurns = 3u,
                        SelfTriggeredAntiControlOrSeasonSkill = false,
                    },
                },
            };
            var controlReview = CoreGameplayLoopModels.BuildTacticalReview(controlEnd);
            Assert.That(controlReview.ReasonHeadline, Is.EqualTo(UiText.Format(UiTextIds.GAME_UNDERDOG_DIAG_CONTROL_HEAD, 3u)));

            // Formal PVP underdog victory (>= 12% lower power)
            var underdogEnd = new global::BattleEndS2C
            {
                Outcome = global::eBattleOutcome.BattleOutcomeSideAWin,
                Settlement = new global::BattleSettlementData
                {
                    Outcome = global::eBattleOutcome.BattleOutcomeSideAWin,
                    PlayerTeamIndex = 0u,
                    MatchMode = (uint)MatchMode.PvpTeam,
                    TotalRounds = 9u,
                    UnderdogDeficitPct = 19u,
                    HighlightKind = global::BattleHighlightKind.BattleHighlightUnderdogReversal,
                },
            };
            var underdogPvp = CoreGameplayLoopModels.BuildTacticalReview(underdogEnd);
            Assert.That(underdogPvp.IsVictory, Is.True);
            Assert.That(underdogPvp.ReasonHeadline, Is.EqualTo(RankedFormatting.UnderdogReversalStampText(19u)));
        }

        [Test]
        public void TrialJournalRestraintTiersAndBossEntryMapping()
        {
            Assert.That(TrialJournalModels.IsValidRestraintTier(0u), Is.True);
            Assert.That(TrialJournalModels.IsValidRestraintTier(3u), Is.True);
            Assert.That(TrialJournalModels.IsValidRestraintTier(4u), Is.False);
            Assert.That(TrialJournalModels.RestraintTierLabel(0u), Is.EqualTo(UiText.Get(UiTextIds.GAME_UNDERDOG_RESTRAINT_NONE)));
            Assert.That(TrialJournalModels.RestraintTierLabel(3u), Is.EqualTo(UiText.Get(UiTextIds.GAME_UNDERDOG_RESTRAINT_TIER3)));

            Assert.That(TrialJournalModels.ComputeLowerPowerPercent(820u, 1000u), Is.EqualTo(18u));
            Assert.That(TrialJournalModels.ComputeLowerPowerPercent(1000u, 1000u), Is.EqualTo(0u));
            Assert.That(TrialJournalModels.ComputeLowerPowerPercent(1200u, 1000u), Is.EqualTo(0u));

            Assert.That(TrialJournalModels.ResolveEntryIdForBossTrial(402u, 13u, 1u), Is.EqualTo(402u));
            Assert.That(TrialJournalModels.ResolveEntryIdForBossTrial(0u, 1u, 1u), Is.EqualTo(101u));
            Assert.That(TrialJournalModels.ResolveEntryIdForBossTrial(0u, 1u, 2u), Is.EqualTo(103u));
            Assert.That(TrialJournalModels.ResolveEntryIdForBossTrial(0u, 4u, 1u), Is.EqualTo(202u));
            Assert.That(TrialJournalModels.ResolveEntryIdForBossTrial(0u, 4u, 2u), Is.EqualTo(204u));
            Assert.That(TrialJournalModels.ResolveEntryIdForBossTrial(0u, 12u, 1u), Is.EqualTo(401u));
            Assert.That(TrialJournalModels.ResolveEntryIdForBossTrial(0u, 14u, 1u), Is.EqualTo(403u));
        }

        [Test]
        public void RankedUnderdogHighlightFormatting()
        {
            Assert.That(RankedFormatting.HighlightDisplayName(BattleHighlightKind.BattleHighlightUnderdogReversal),
                Is.EqualTo(UiText.Get(UiTextIds.GAME_UNDERDOG_BADGE_TITLE)));
            Assert.That(RankedFormatting.UnderdogReversalStampText(11u), Is.Empty);
            Assert.That(RankedFormatting.UnderdogReversalStampText(16u),
                Is.EqualTo(UiText.Format(UiTextIds.GAME_UNDERDOG_STAMP_FMT, 16u)));
        }
    }
}
