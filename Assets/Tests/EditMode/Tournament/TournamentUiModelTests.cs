using Match;
using MmorpgClient.Game.Tournament;
using MmorpgClient.Localization;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Tournament
{
    public sealed class TournamentUiModelTests
    {
        private static TournamentOverviewSnapshot MakeOverview(
            TournamentStage stage,
            TournamentSquadView mySquad = null,
            TournamentMatchView activeMatch = null,
            bool claimable = false,
            bool claimed = false,
            bool enabled = true)
        {
            var resp = new GetTournamentOverviewResponse
            {
                CurrentSeason = new TournamentSeasonView
                {
                    SeasonId = 2,
                    SeasonKey = "t2",
                    Stage = stage,
                    Enabled = enabled,
                    BattleTeamSize = 3,
                    RosterMaxSize = 4,
                    QualifierMaxMatches = 6,
                    ParticipationMinMatches = 2,
                    KnockoutTeamCount = 4,
                    QualifierStartMs = 200_000UL,
                    KnockoutStartMs = 300_000UL,
                    SettleStartMs = 400_000UL,
                    EndMs = 500_000UL,
                    WarmupSparEnabled = true,
                    PredictionEnabled = true,
                    LeylineBanEnabled = true,
                },
                MySquad = mySquad,
                MyActiveMatch = activeMatch,
                ServerTimeMs = 150_000UL,
            };
            if (claimable || claimed)
            {
                resp.MyRewards.Add(new TournamentPlayerRewardView
                {
                    RewardId = 1,
                    SeasonId = 2,
                    TierKind = TournamentRewardTierKind.TournamentRewardTierTop4,
                    DeliveryState = claimable
                        ? TournamentRewardDeliveryState.TournamentRewardDeliveryClaimable
                        : TournamentRewardDeliveryState.TournamentRewardDeliveryClaimed,
                });
            }
            resp.HallOfFame.Add(new TournamentSeasonView
            {
                SeasonId = 1,
                ChampionSquadId = 8001UL,
                ChampionSquadName = "玉衡星河",
            });
            return TournamentOverviewSnapshot.FromResponse(resp, localSeconds: 12f);
        }

        private static TournamentSquadView MakeSquad(TournamentSquadState state, uint memberCount = 4, uint played = 2)
        {
            var sq = new TournamentSquadView
            {
                SquadId = 5001UL,
                SeasonId = 2,
                Name = "云上问道",
                CaptainPlayerId = 1001UL,
                State = state,
                MemberCount = memberCount,
                QualifierPlayed = played,
            };
            for (uint i = 0; i < memberCount; i++)
            {
                sq.Members.Add(new TournamentMemberView
                {
                    PlayerId = 1001UL + i,
                    PlayerName = $"道友{i + 1}",
                    Role = i == 0 ? TournamentMemberRole.Captain
                        : (i < 3 ? TournamentMemberRole.Starter : TournamentMemberRole.Substitute),
                    StarterSlot = i < 3 ? i + 1u : 0u,
                });
            }
            return sq;
        }

        [Test]
        public void CalibratedCountdown_UsesRealtimeDeltaFromObservationRatherThanRawRealtime()
        {
            var model = new TournamentUiModel();
            var ov = MakeOverview(TournamentStage.Registration); // ServerTimeMs=150s, QualifierStartMs=200s, CapturedAtLocalSeconds=12s
            // 即使 Unity Time.realtimeSinceStartup 已跑了 9999 秒，新快照到达瞬间剩余仍精确为 50_000ms
            Assert.That(model.ComputeStageRemainingMs(ov, nowRealtimeSeconds: 9999f), Is.EqualTo(50_000UL));
            // 经过 7 秒后精确减少 7_000ms
            Assert.That(model.ComputeStageRemainingMs(ov, nowRealtimeSeconds: 10006f), Is.EqualTo(43_000UL));
        }

        [Test]
        public void DerivePrimaryCta_CoversAllFourStagesAndRoles()
        {
            // 报名期：未入队 -> 创建战队
            var cUnjoined = TournamentUiModel.DerivePrimaryCta(MakeOverview(TournamentStage.Registration), 1001UL, false);
            Assert.That(cUnjoined.Kind, Is.EqualTo(TournamentPrimaryCtaKind.CreateSquad));
            Assert.That(cUnjoined.Interactable, Is.True);

            // 报名期：队长人未满 -> 置灰写明缺额
            var cShort = TournamentUiModel.DerivePrimaryCta(
                MakeOverview(TournamentStage.Registration, MakeSquad(TournamentSquadState.Draft, memberCount: 2)), 1001UL, false);
            Assert.That(cShort.Interactable, Is.False);
            Assert.That(cShort.Label, Does.Contain("还差 1 名队员"));

            // 报名期：队长满 3 人 -> 确认锁定报名；队员 -> 等待队长确认报名
            var fullDraft = MakeOverview(TournamentStage.Registration, MakeSquad(TournamentSquadState.Draft, memberCount: 4));
            Assert.That(TournamentUiModel.DerivePrimaryCta(fullDraft, 1001UL, false).Kind, Is.EqualTo(TournamentPrimaryCtaKind.RegisterSquad));
            Assert.That(TournamentUiModel.DerivePrimaryCta(fullDraft, 1002UL, false).Kind, Is.EqualTo(TournamentPrimaryCtaKind.PreviewSquad));

            // 海选期：队长剩 4 场 -> 发起海选匹配；打满 6 场 -> 置灰完成态
            var qualOpen = MakeOverview(TournamentStage.Qualifier, MakeSquad(TournamentSquadState.Registered, played: 2));
            var cQual = TournamentUiModel.DerivePrimaryCta(qualOpen, 1001UL, false);
            Assert.That(cQual.Kind, Is.EqualTo(TournamentPrimaryCtaKind.StartQualifierMatch));
            Assert.That(cQual.Label, Does.Contain("剩 4 场"));

            var qualDone = MakeOverview(TournamentStage.Qualifier, MakeSquad(TournamentSquadState.Registered, played: 6));
            Assert.That(TournamentUiModel.DerivePrimaryCta(qualDone, 1001UL, false).Interactable, Is.False);

            // 淘汰期：有活跃待开场次 -> 进入淘汰赛备战；己方已就绪 -> 等待对手
            var koMatch = new TournamentMatchView
            {
                MatchId = 8801UL,
                Phase = TournamentMatchPhase.Knockout,
                State = TournamentMatchState.WaitingOpponent,
                SquadAId = 5001UL,
                SquadBId = 6001UL,
            };
            var cKo = TournamentUiModel.DerivePrimaryCta(
                MakeOverview(TournamentStage.Knockout, MakeSquad(TournamentSquadState.Registered), koMatch), 1001UL, false);
            Assert.That(cKo.Kind, Is.EqualTo(TournamentPrimaryCtaKind.StartKnockoutMatch));
            Assert.That(cKo.MatchId, Is.EqualTo(8801UL));

            koMatch.ReadyA = true;
            var cKoWait = TournamentUiModel.DerivePrimaryCta(
                MakeOverview(TournamentStage.Knockout, MakeSquad(TournamentSquadState.Registered), koMatch), 1001UL, false);
            Assert.That(cKoWait.Interactable, Is.False);
            Assert.That(cKoWait.Label, Does.Contain("等待对手"));

            // 结算期：可领奖 -> 领取赛季奖励；已领 -> 置灰已发至邮箱
            var cClaim = TournamentUiModel.DerivePrimaryCta(
                MakeOverview(TournamentStage.Settled, MakeSquad(TournamentSquadState.Eliminated), claimable: true), 1001UL, false);
            Assert.That(cClaim.Kind, Is.EqualTo(TournamentPrimaryCtaKind.ClaimReward));
            Assert.That(cClaim.Interactable, Is.True);

            var cClaimed = TournamentUiModel.DerivePrimaryCta(
                MakeOverview(TournamentStage.Settled, MakeSquad(TournamentSquadState.Eliminated), claimed: true), 1001UL, false);
            Assert.That(cClaimed.Interactable, Is.False);
            Assert.That(cClaimed.Label, Does.Contain("已发至邮箱"));
        }

        [Test]
        public void QualifierCta_LocksWhileMyMatchIsReadyOrInBattle()
        {
            foreach (var state in new[] { TournamentMatchState.Ready, TournamentMatchState.InBattle })
            {
                var match = new TournamentMatchView { MatchId = 7701UL, Phase = TournamentMatchPhase.Qualifier, State = state };
                var ov = MakeOverview(TournamentStage.Qualifier, MakeSquad(TournamentSquadState.Registered, played: 2), match);
                foreach (ulong player in new[] { 1001UL, 1002UL }) // 队长与队员看到的一样
                {
                    var cta = TournamentUiModel.DerivePrimaryCta(ov, player, false);
                    Assert.That(cta.Kind, Is.EqualTo(TournamentPrimaryCtaKind.None), state.ToString());
                    Assert.That(cta.Interactable, Is.False, state.ToString());
                    Assert.That(cta.Label, Is.EqualTo(UiText.Get(UiTextIds.GAME_TOURNAMENT_0107)));
                    Assert.That(cta.MatchId, Is.EqualTo(7701UL));
                }
            }

            // 这一场打完了就能再约下一场；热身局不占海选按钮
            var finished = new TournamentMatchView { MatchId = 7702UL, Phase = TournamentMatchPhase.Qualifier, State = TournamentMatchState.Finished };
            var warmup = new TournamentMatchView { MatchId = 7703UL, Phase = TournamentMatchPhase.Warmup, State = TournamentMatchState.InBattle };
            foreach (var match in new[] { finished, warmup })
            {
                var ov = MakeOverview(TournamentStage.Qualifier, MakeSquad(TournamentSquadState.Registered, played: 2), match);
                Assert.That(TournamentUiModel.DerivePrimaryCta(ov, 1001UL, false).Kind, Is.EqualTo(TournamentPrimaryCtaKind.StartQualifierMatch));
            }
        }

        [Test]
        public void KnockoutCta_OffersPreparationOnlyWhenBothSidesAreKnown()
        {
            var match = new TournamentMatchView
            {
                MatchId = 8803UL,
                Phase = TournamentMatchPhase.Knockout,
                State = TournamentMatchState.WaitingOpponent,
                SquadAId = 5001UL,
            };
            var cta = TournamentUiModel.DerivePrimaryCta(
                MakeOverview(TournamentStage.Knockout, MakeSquad(TournamentSquadState.Registered), match), 1001UL, false);
            Assert.That(cta.Kind, Is.EqualTo(TournamentPrimaryCtaKind.None), "上一轮的对手还没决出，备战会被服务端拒");
            Assert.That(cta.Interactable, Is.False);
            Assert.That(cta.Label, Is.EqualTo(UiText.Get(UiTextIds.GAME_TOURNAMENT_0239)));

            match.SquadBId = 6001UL;
            cta = TournamentUiModel.DerivePrimaryCta(
                MakeOverview(TournamentStage.Knockout, MakeSquad(TournamentSquadState.Registered), match), 1001UL, false);
            Assert.That(cta.Kind, Is.EqualTo(TournamentPrimaryCtaKind.StartKnockoutMatch));
        }

        private static TournamentMatchView MakeIntermission(ulong matchId, uint winsA, bool readyA = false) => new TournamentMatchView
        {
            MatchId = matchId,
            Phase = TournamentMatchPhase.Knockout,
            State = TournamentMatchState.Intermission,
            BestOf = 3u,
            WinsA = winsA,
            ReadyA = readyA,
            SquadAId = 5001UL,
            SquadBId = 6001UL,
        };

        private static TournamentStandingsSnapshot MakeBracket(params TournamentMatchView[] matches)
        {
            var resp = new ListTournamentStandingsResponse { Season = new TournamentSeasonView { SeasonId = 2u } };
            resp.KnockoutBracket.AddRange(matches);
            return TournamentStandingsSnapshot.FromResponse(resp, 1u, TournamentUiModel.DefaultPageSize);
        }

        [Test]
        public void IntermissionModal_FollowsItsOwnMatchAndOnlyNewSnapshots()
        {
            var model = new TournamentUiModel();
            var squad = MakeSquad(TournamentSquadState.Registered);
            // 总览还停在进淘汰赛之前，活跃场次是空的；从对阵树点开局间换阵
            var staleOverview = MakeOverview(TournamentStage.Knockout, squad);
            var bracket = MakeBracket(MakeIntermission(8804UL, winsA: 1u));
            model.ObserveIntermission(staleOverview, bracket);
            model.OpenIntermissionModal(squad, 3u, bracket.KnockoutBracket[0]);
            model.ObserveIntermission(staleOverview, bracket);
            Assert.That(model.IntermissionMatch.MatchId, Is.EqualTo(8804UL), "弹窗要显示点开的那一场，不是总览里的空场次");

            // 总览拉到了同一场，而且本方已就绪：跟着换；榜单没变，不能把旧的未就绪状态盖回来
            var readyOverview = MakeOverview(TournamentStage.Knockout, squad, MakeIntermission(8804UL, winsA: 1u, readyA: true));
            model.ObserveIntermission(readyOverview, bracket);
            Assert.That(model.IntermissionMatch.ReadyA, Is.True);
            model.ObserveIntermission(readyOverview, bracket);
            Assert.That(model.IntermissionMatch.ReadyA, Is.True);

            // 别的场次不顶替；新榜单里的同一场顶替
            model.ObserveIntermission(MakeOverview(TournamentStage.Knockout, squad, MakeIntermission(8899UL, winsA: 0u)), bracket);
            Assert.That(model.IntermissionMatch.MatchId, Is.EqualTo(8804UL));
            model.ObserveIntermission(readyOverview, MakeBracket(MakeIntermission(8804UL, winsA: 2u)));
            Assert.That(model.IntermissionMatch.ReadyA, Is.True, "总览与榜单同时新到时以总览为准");
            model.ObserveIntermission(readyOverview, MakeBracket(MakeIntermission(8804UL, winsA: 2u)));
            Assert.That(model.IntermissionMatch.WinsA, Is.EqualTo(2u));

            model.CloseModal();
            Assert.That(model.IntermissionMatch, Is.Null);
            model.ObserveIntermission(readyOverview, bracket);
            Assert.That(model.IntermissionMatch, Is.Null, "弹窗关着时不自己长出一场来");
        }

        [Test]
        public void BattleTag_NamesTheStageOnlyWhenKnown()
        {
            var qualifier = new TournamentMatchView { MatchId = 7704UL, Phase = TournamentMatchPhase.Qualifier };
            var ov = MakeOverview(TournamentStage.Qualifier, MakeSquad(TournamentSquadState.Registered), qualifier);
            Assert.That(TournamentFormatting.FormatBattleTag(new TournamentBattleContext { MatchId = 7704UL, BestOf = 1u }, ov),
                Is.EqualTo(UiText.Get(UiTextIds.GAME_TOURNAMENT_0137)), "海选单局不能写成淘汰赛");

            var resp = new GetTournamentOverviewResponse { CurrentSeason = new TournamentSeasonView { SeasonId = 2u } };
            resp.FeaturedMatches.Add(new TournamentMatchView { MatchId = 8805UL, Phase = TournamentMatchPhase.Knockout });
            var featured = TournamentOverviewSnapshot.FromResponse(resp, 0f);
            Assert.That(TournamentFormatting.FormatBattleTag(new TournamentBattleContext { MatchId = 8805UL, BestOf = 1u }, featured),
                Is.EqualTo(UiText.Get(UiTextIds.GAME_TOURNAMENT_0138)));

            var unknown = new TournamentBattleContext { MatchId = 9999UL, BestOf = 1u };
            Assert.That(TournamentFormatting.FormatBattleTag(unknown, ov), Is.EqualTo(UiText.Get(UiTextIds.GAME_TOURNAMENT_0107)));
            Assert.That(TournamentFormatting.FormatBattleTag(unknown, null), Is.EqualTo(UiText.Get(UiTextIds.GAME_TOURNAMENT_0107)), "总览还没拉到");

            Assert.That(TournamentFormatting.FormatBattleTag(new TournamentBattleContext { MatchId = 7705UL, IsWarmup = true, BestOf = 1u }, ov),
                Is.EqualTo(UiText.Get(UiTextIds.GAME_TOURNAMENT_0139)));
            Assert.That(TournamentFormatting.FormatBattleTag(new TournamentBattleContext { MatchId = 8806UL, IsThirdPlace = true, BestOf = 1u }, ov),
                Is.EqualTo(UiText.Get(UiTextIds.GAME_TOURNAMENT_0175)));
            Assert.That(TournamentFormatting.FormatBattleTag(new TournamentBattleContext { MatchId = 8806UL, IsThirdPlace = true, BestOf = 3u, WinsA = 1u }, ov),
                Is.EqualTo(UiText.Format(UiTextIds.UI_TOURNAMENT_0019, 3u, 1u, 0u)));
            Assert.That(TournamentFormatting.FormatBattleTag(new TournamentBattleContext { MatchId = 8807UL, BestOf = 3u, WinsB = 1u }, ov),
                Is.EqualTo(UiText.Format(UiTextIds.UI_TOURNAMENT_0020, 3u, 0u, 1u, 1u)), "局号没给时按第 1 局显示");
            Assert.That(TournamentFormatting.FormatBattleTag(null, ov), Is.Empty);
        }

        [Test]
        public void StageTag_CoversEveryStage()
        {
            const string cd = "09:59";
            Assert.That(TournamentFormatting.FormatStageTag(MakeOverview(TournamentStage.Registration), cd),
                Is.EqualTo(UiText.Format(UiTextIds.UI_TOURNAMENT_0044, cd)));
            Assert.That(TournamentFormatting.FormatStageTag(MakeOverview(TournamentStage.Qualifier), cd),
                Is.EqualTo(UiText.Format(UiTextIds.UI_TOURNAMENT_0062, cd)));
            Assert.That(TournamentFormatting.FormatStageTag(MakeOverview(TournamentStage.Qualifier, MakeSquad(TournamentSquadState.Registered, played: 2)), cd),
                Is.EqualTo(UiText.Format(UiTextIds.UI_TOURNAMENT_0061, 2u, 6u)));
            Assert.That(TournamentFormatting.FormatStageTag(MakeOverview(TournamentStage.Knockout), cd),
                Is.EqualTo(UiText.Format(UiTextIds.UI_TOURNAMENT_0066, 4u, cd)));
            Assert.That(TournamentFormatting.FormatStageTag(MakeOverview(TournamentStage.Settled), cd),
                Is.EqualTo(UiText.Format(UiTextIds.UI_TOURNAMENT_0071, cd)));
            Assert.That(TournamentFormatting.FormatStageTag(null, cd), Is.Empty);
        }

        [Test]
        public void HonorLine_ShowsTierNamesNotServerCodes()
        {
            const TournamentRewardTierKind champion = TournamentRewardTierKind.TournamentRewardTierChampion;
            string name = TournamentFormatting.RewardTierDisplayName(champion);
            string both = TournamentFormatting.FormatHonorLine(champion, "tournament_champion", "badge_tournament_champion");
            Assert.That(both, Is.EqualTo(UiText.Format(UiTextIds.UI_TOURNAMENT_0314, name, name)));
            Assert.That(both, Does.Not.Contain("tournament"));
            Assert.That(TournamentFormatting.FormatHonorLine(champion, "tournament_champion", ""), Is.EqualTo(UiText.Format(UiTextIds.UI_TOURNAMENT_0315, name)));
            Assert.That(TournamentFormatting.FormatHonorLine(champion, null, "badge_tournament_champion"), Is.EqualTo(UiText.Format(UiTextIds.UI_TOURNAMENT_0316, name)));
            Assert.That(TournamentFormatting.FormatHonorLine(champion, "", null), Is.Empty);
        }

        [Test]
        public void ChampionStage_PicksCaptainAndComposesNameplate()
        {
            var season = new TournamentSeasonView { SeasonId = 3u, ChampionSquadId = 5001UL, ChampionSquadName = "云上问道", ChampionEmblemId = 2u };
            Assert.That(TournamentFormatting.FindChampionCaptain(season), Is.Null, "没有名单就只立玉座与牌匾，不拿别人顶");
            Assert.That(TournamentFormatting.FindChampionCaptain(null), Is.Null);
            season.ChampionMembers.Add(new TournamentMemberView { PlayerId = 1002UL, Role = TournamentMemberRole.Starter });
            Assert.That(TournamentFormatting.FindChampionCaptain(season).PlayerId, Is.EqualTo(1002UL), "没标队长时取第一名");
            season.ChampionMembers.Add(new TournamentMemberView { PlayerId = 1001UL, Role = TournamentMemberRole.Captain });
            Assert.That(TournamentFormatting.FindChampionCaptain(season).PlayerId, Is.EqualTo(1001UL));

            string emblem = TournamentFormatting.GetEmblemInfo(2u).Name;
            Assert.That(TournamentFormatting.FormatChampionNameplate(season),
                Is.EqualTo(UiText.Format(UiTextIds.UI_TOURNAMENT_0008, 3u, emblem, "云上问道", string.Empty)));
            season.FinalMvpPlayerId = 1001UL;
            season.FinalMvpPlayerName = "问鼎剑仙";
            string[] lines = TournamentFormatting.FormatChampionNameplate(season).Split('\n');
            Assert.That(lines.Length, Is.EqualTo(2), "问鼎之星另起一行，一行排完会比旁边的名字长好几倍");
            Assert.That(lines[1], Does.Contain("问鼎剑仙"));
            season.ChampionSquadName = string.Empty;
            Assert.That(TournamentFormatting.FormatChampionNameplate(season), Does.Contain("5001"), "队名缺了用战队编号");
        }

        private static TournamentSpectateCheerSnapshot MakeCheers(params ulong[] seqs)
        {
            var items = new System.Collections.Generic.List<TournamentSpectateCheerItem>();
            foreach (ulong seq in seqs) items.Add(new TournamentSpectateCheerItem { Seq = seq, PhraseId = 1u });
            return new TournamentSpectateCheerSnapshot(9001UL, 0UL, 0UL, 0UL, items, 1UL, 0f);
        }

        [Test]
        public void CheerFloatCursor_SkipsHistoryButNotTheFirstCheerOfAnEmptyRoom()
        {
            var cursor = new TournamentCheerFloatCursor();
            Assert.That(cursor.TakeNew(null), Is.Empty);
            Assert.That(cursor.TakeNew(MakeCheers()), Is.Empty);
            Assert.That(cursor.TakeNew(MakeCheers(1UL)).Count, Is.EqualTo(1), "空房间里的第一声喝彩要飘出来");
            Assert.That(cursor.TakeNew(MakeCheers(1UL)), Is.Empty, "同一条不飘第二次");
            var fresh = cursor.TakeNew(MakeCheers(1UL, 2UL, 3UL));
            Assert.That(fresh.Count, Is.EqualTo(2));
            Assert.That(fresh[0].Seq, Is.EqualTo(2UL));

            // 换一场：进场时已有的喝彩只对齐，不一次全弹出来
            cursor.Reset();
            Assert.That(cursor.TakeNew(MakeCheers(41UL, 42UL)), Is.Empty);
            Assert.That(cursor.TakeNew(MakeCheers(41UL, 42UL, 43UL)).Count, Is.EqualTo(1));
        }

        [Test]
        public void PredictionBoardAndHighlights_ServeOnlyTheSelectedSeason()
        {
            var ov = MakeOverview(TournamentStage.Knockout); // 本季是第 2 季
            TournamentPredictionBoardSnapshot Board(uint season) =>
                TournamentPredictionBoardSnapshot.FromResponse(new GetTournamentPredictionBoardResponse { SeasonId = season });
            TournamentHighlightsSnapshot Highlights(uint season) =>
                TournamentHighlightsSnapshot.FromResponse(new GetTournamentHighlightsResponse { SeasonId = season });

            var model = new TournamentUiModel();
            Assert.That(model.SelectedPredictionBoard(ov, Board(2u)), Is.Not.Null);
            Assert.That(model.SelectedHighlights(ov, Highlights(2u)), Is.Not.Null);
            Assert.That(model.SelectedPredictionBoard(ov, Board(1u)), Is.Null, "看过往届再切回本季：上一份不能当成本季的");
            Assert.That(model.SelectedHighlights(ov, Highlights(1u)), Is.Null);
            Assert.That(model.SelectedPredictionBoard(ov, Board(3u)), Is.Not.Null, "刚换季、总览还没重拉时，本季的榜已经是下一季的");

            model.SelectedStandingsSeasonId = 1u;
            Assert.That(model.SelectedPredictionBoard(ov, Board(1u)), Is.Not.Null);
            Assert.That(model.SelectedPredictionBoard(ov, Board(2u)), Is.Null);
            Assert.That(model.SelectedHighlights(ov, Highlights(2u)), Is.Null);
            Assert.That(model.SelectedPredictionBoard(ov, null), Is.Null);
            Assert.That(model.SelectedHighlights(ov, null), Is.Null);
        }

        [Test]
        public void TipRecovery_LineupDraft_ReplayGuard_And_SeasonChoices()
        {
            Assert.That(TournamentUiModel.ClassifyTipRecovery((uint)match_error.KMatchTournamentNotOpen).ShowNotOpenEmptyState, Is.True);
            Assert.That(TournamentUiModel.ClassifyTipRecovery((uint)match_error.KMatchTournamentSquadNameInvalid).KeepCreateModalInline, Is.True);
            Assert.That(TournamentUiModel.ClassifyTipRecovery((uint)match_error.KMatchTournamentLineupInvalid).KeepLineupModalInline, Is.True);
            Assert.That(TournamentUiModel.ClassifyTipRecovery((uint)match_error.KMatchTournamentStageClosed).AutoRefreshOverviewOnce, Is.True);
            Assert.That(TournamentUiModel.ClassifyTipRecovery((uint)match_error.KMatchTournamentAlreadyCheered).AutoRefreshOverviewOnce, Is.True);

            var model = new TournamentUiModel();
            var sq = MakeSquad(TournamentSquadState.Registered, memberCount: 4);
            model.OpenLineupModal(sq, 3u, 8801UL, forMatchStart: true);
            Assert.That(model.LineupDraft, Is.EqualTo(new ulong[] { 1001UL, 1002UL, 1003UL }));
            Assert.That(model.ToggleLineupMember(1004UL, 3u), Is.False, "满 3 人时不能再多选第 4 人");
            Assert.That(model.ToggleLineupMember(1003UL, 3u), Is.True);
            Assert.That(model.ToggleLineupMember(1004UL, 3u), Is.True);
            Assert.That(model.IsLineupDraftComplete(3u), Is.True);

            Assert.That(TournamentUiModel.ValidateSquadNameLength("云上问道", out int len) && len == 4, Is.True);
            Assert.That(TournamentUiModel.ValidateSquadNameLength("单", out _), Is.False);
            Assert.That(TournamentUiModel.TryParsePlayerId("10086", out ulong parsed) && parsed == 10086UL, Is.True);
            Assert.That(TournamentUiModel.TryParsePlayerId("abc", out _), Is.False);

            // 战报回放仅对本队已结束且 battle_id != 0 的场次放行
            var finishedMine = new TournamentMatchView { State = TournamentMatchState.Finished, BattleId = 9001UL, SquadAId = 5001UL, SquadBId = 6001UL };
            var finishedOther = new TournamentMatchView { State = TournamentMatchState.Finished, BattleId = 9002UL, SquadAId = 7001UL, SquadBId = 6001UL };
            Assert.That(TournamentUiModel.CanWatchReplay(finishedMine, sq), Is.True);
            Assert.That(TournamentUiModel.CanWatchReplay(finishedOther, sq), Is.False);

            var choices = TournamentUiModel.BuildSeasonChoices(MakeOverview(TournamentStage.Settled, sq));
            Assert.That(choices.Count, Is.EqualTo(2));
            Assert.That(choices[0].SeasonId, Is.EqualTo(0u));
            Assert.That(choices[1].SeasonId, Is.EqualTo(1u));

            // 好友/同帮/附近邀请候选过滤：剔除本人与已在队成员、去重、在线优先
            var filtered = TournamentUiModel.FilterInviteCandidates(new[]
            {
                new TournamentInviteCandidate(1001UL, "本人", "好友", true, true),
                new TournamentInviteCandidate(1002UL, "已在队", "好友", true, true),
                new TournamentInviteCandidate(3001UL, "离线道友", "同帮", false, true),
                new TournamentInviteCandidate(3002UL, "在线道友", "好友", true, true),
                new TournamentInviteCandidate(3002UL, "重复条目", "同帮", true, true),
            }, localPlayerId: 1001UL, mySquad: sq);
            Assert.That(filtered.Count, Is.EqualTo(2));
            Assert.That(filtered[0].PlayerId, Is.EqualTo(3002UL));
            Assert.That(filtered[1].PlayerId, Is.EqualTo(3001UL));
        }

        [Test]
        public void V2_IntermissionCountdown_PublicKnockoutReplay_Leylines_And_PopularitySplit()
        {
            var model = new TournamentUiModel();
            var sq = MakeSquad(TournamentSquadState.Registered, memberCount: 4);
            var interMatch = new TournamentMatchView
            {
                MatchId = 8802UL,
                Phase = TournamentMatchPhase.Knockout,
                State = TournamentMatchState.Intermission,
                SquadAId = sq.SquadId,
                SquadBId = 6002UL,
                BestOf = 3u,
                CurrentGameIndex = 2u,
                WinsA = 1u,
                WinsB = 0u,
                CurrentLeylineElement = TournamentLeylineElement.TournamentLeylineFire,
                IntermissionDeadlineMs = 210_000UL,
                PublicReplayAvailable = true,
            };
            interMatch.GameBattleIds.Add(71001UL);

            var ov = MakeOverview(TournamentStage.Knockout, sq, interMatch); // ServerTimeMs=150_000
            // 校准倒计时：初始精确 60s，走 15s 后精确剩 45s，不漂移、不用壁钟
            Assert.That(model.ComputeIntermissionRemainingMs(ov, interMatch, nowRealtimeSeconds: 5000f), Is.EqualTo(60_000UL));
            Assert.That(model.ComputeIntermissionRemainingMs(ov, interMatch, nowRealtimeSeconds: 5015f), Is.EqualTo(45_000UL));
            Assert.That(model.ComputeIntermissionRemainingMs(ov, interMatch, nowRealtimeSeconds: 5100f), Is.EqualTo(0UL));

            // 局间换阵 CTA
            var ctaCap = TournamentUiModel.DerivePrimaryCta(ov, 1001UL, false);
            Assert.That(ctaCap.Kind, Is.EqualTo(TournamentPrimaryCtaKind.IntermissionSwap));
            Assert.That(ctaCap.Label, Is.EqualTo("局间换阵备战"));
            Assert.That(TournamentFormatting.FormatBo3Score(interMatch), Is.EqualTo("BO3 1:0"));

            // 公开淘汰赛战报：路人（无战队/非参战方）允许回放，且取最新小局 battle_id
            Assert.That(TournamentUiModel.CanWatchReplay(interMatch, mySquad: null), Is.True);
            Assert.That(TournamentUiModel.ResolveLatestReplayBattleId(interMatch), Is.EqualTo(71001UL));

            // 五行灵脉与 6 条确认预设短语完整无缺失
            Assert.That(TournamentFormatting.AllLeylines.Length, Is.EqualTo(5));
            Assert.That(TournamentFormatting.GetLeylineInfo(TournamentLeylineElement.TournamentLeylineEarth).EffectSummary, Does.Contain("护盾"));
            Assert.That(TournamentFormatting.SpectateCheerPresets.Length, Is.EqualTo(6));
            Assert.That(TournamentFormatting.SpectateCheerPresets[2].Label, Is.EqualTo("妙法天成"));
            Assert.That(TournamentFormatting.SpectateCheerPresets[2].HasNativeFloatArt, Is.True);

            // 人气对推比例：0:0 中性 50/50；有数据时按真实比例计算
            var zero = TournamentFormatting.ComputePopularitySplit(0UL, 0UL);
            Assert.That(zero.isNeutral, Is.True);
            Assert.That(zero.ratioA, Is.EqualTo(0.5f));
            var real = TournamentFormatting.ComputePopularitySplit(3UL, 1UL);
            Assert.That(real.isNeutral, Is.False);
            Assert.That(real.ratioA, Is.EqualTo(0.75f).Within(0.001f));
            Assert.That(real.ratioB, Is.EqualTo(0.25f).Within(0.001f));
        }

        [Test]
        public void V3_EmblemsWarmupPredictionMvpAndThirdPlace_FormattingAndGuards()
        {
            // 1. 8 枚官方道家战旗规范化与目录完整
            Assert.That(TournamentFormatting.AllEmblems.Length, Is.EqualTo(8));
            Assert.That(TournamentFormatting.NormalizeEmblemId(0u), Is.EqualTo(1u));
            Assert.That(TournamentFormatting.NormalizeEmblemId(99u), Is.EqualTo(1u));
            Assert.That(TournamentFormatting.GetEmblemInfo(8u).Name, Is.EqualTo("云鼎"));
            Assert.That(TournamentFormatting.GetEmblemInfo(8u).SpriteKey, Is.EqualTo("v3-g-emblem-08"));

            // 2. 奖励档位与场次标题（季军争夺战 / 神机问道纪念 / 热身演练）
            Assert.That(TournamentFormatting.RewardTierDisplayName(TournamentRewardTierKind.TournamentRewardTierThirdPlace), Is.EqualTo("全服季军"));
            Assert.That(TournamentFormatting.RewardTierDisplayName(TournamentRewardTierKind.TournamentRewardTierPrediction), Is.EqualTo("神机问道纪念"));
            Assert.That(TournamentFormatting.MatchPhaseDisplayName(TournamentMatchPhase.Warmup), Is.EqualTo("热身演练"));

            var thirdMatch = new TournamentMatchView
            {
                MatchId = 9901UL,
                Phase = TournamentMatchPhase.Knockout,
                RoundIndex = 2u,
                SlotIndex = 1u,
                IsThirdPlace = true,
                SquadAId = 5001UL,
                SquadBId = 6001UL,
                State = TournamentMatchState.WaitingOpponent,
                MvpPlayerId = 1001UL,
                MvpPlayerName = "问鼎剑仙",
                MvpScore = 980u,
                MvpDamage = 45000UL,
                MvpHealing = 12000UL,
                MvpControls = 4u,
            };
            Assert.That(TournamentFormatting.KnockoutMatchTitle(4u, thirdMatch), Is.EqualTo("季军争夺战"));
            Assert.That(TournamentFormatting.FormatMvpMetrics(thirdMatch), Does.Contain("980").And.Contain("45,000").And.Contain("4 次"));

            // 3. 免费竞猜资格仅放行未开战且双队齐备的淘汰赛
            var knockoutSeason = MakeOverview(TournamentStage.Knockout).Season;
            Assert.That(TournamentUiModel.CanPredictMatch(knockoutSeason, thirdMatch), Is.True);
            thirdMatch.State = TournamentMatchState.InBattle;
            Assert.That(TournamentUiModel.CanPredictMatch(knockoutSeason, thirdMatch), Is.False);
            thirdMatch.State = TournamentMatchState.Ready;
            thirdMatch.WinsB = 1u;
            Assert.That(TournamentUiModel.CanPredictMatch(knockoutSeason, thirdMatch), Is.False); // BO3 下一局就绪：前面几局的结果已知，整个系列赛已锁
            thirdMatch.WinsB = 0u;
            // 服务端关了竞猜或整个赛事：一律不收，不给按钮
            knockoutSeason.PredictionEnabled = false;
            Assert.That(TournamentUiModel.CanPredictMatch(knockoutSeason, thirdMatch), Is.False);
            Assert.That(TournamentUiModel.CanPredictMatch(MakeOverview(TournamentStage.Knockout, enabled: false).Season, thirdMatch), Is.False);

            // 3b. 免费助威：收不收只认服务端给的 CheerWindowOpen（封盘后总览卡不再显示「去选队助威」），投过的不再给按钮
            var openSeason = new TournamentSeasonView { Stage = TournamentStage.Knockout, CheerWindowOpen = true };
            var closedSeason = new TournamentSeasonView { Stage = TournamentStage.Knockout, CheerWindowOpen = false };
            Assert.That(TournamentUiModel.CanCheer(openSeason, hasCheered: false), Is.True);
            Assert.That(TournamentUiModel.CanCheer(closedSeason, hasCheered: false), Is.False);
            Assert.That(TournamentUiModel.CanCheer(openSeason, hasCheered: true), Is.False);
            Assert.That(TournamentUiModel.CanCheer(null, hasCheered: false), Is.False);
            // 列表页逐行再看这支队还在不在比：没进对阵树的队已经出局，服务端不收，不给按钮
            Assert.That(TournamentUiModel.CanCheerSquad(openSeason, false, TournamentSquadState.Registered), Is.True);
            Assert.That(TournamentUiModel.CanCheerSquad(openSeason, false, TournamentSquadState.Eliminated), Is.False);
            Assert.That(TournamentUiModel.CanCheerSquad(closedSeason, false, TournamentSquadState.Registered), Is.False);

            // 4. 热身约战入口仅在报名/海选期且队长满首发人数时开放
            var sq = MakeSquad(TournamentSquadState.Draft, memberCount: 3u);
            Assert.That(TournamentUiModel.CanStartWarmup(MakeOverview(TournamentStage.Registration, sq), 1001UL), Is.True);
            Assert.That(TournamentUiModel.CanStartWarmup(MakeOverview(TournamentStage.Registration, sq), 1002UL), Is.False);
            Assert.That(TournamentUiModel.CanStartWarmup(MakeOverview(TournamentStage.Knockout, sq), 1001UL), Is.False);
            var warmupOff = MakeOverview(TournamentStage.Registration, sq);
            warmupOff.Season.WarmupSparEnabled = false;
            Assert.That(TournamentUiModel.CanStartWarmup(warmupOff, 1001UL), Is.False); // 服务端关了热身

            // 4.1 后台续探测:报名期人数够出战的队就要探测(热身挂单时服务端查全员探测),人数不够的等海选开始;结算后不探测
            Assert.That(MakeOverview(TournamentStage.Registration, sq).SquadMayStartMatch(12f), Is.True);
            var shortSquad = MakeSquad(TournamentSquadState.Draft, memberCount: 2u);
            Assert.That(MakeOverview(TournamentStage.Registration, shortSquad).SquadMayStartMatch(12f), Is.False);
            Assert.That(MakeOverview(TournamentStage.Registration, shortSquad).SquadMayStartMatch(70f), Is.True); // 估算已过海选开始
            Assert.That(MakeOverview(TournamentStage.Qualifier, shortSquad).SquadMayStartMatch(12f), Is.True);
            Assert.That(MakeOverview(TournamentStage.Settled, sq).SquadMayStartMatch(12f), Is.False);
            Assert.That(MakeOverview(TournamentStage.Registration, MakeSquad(TournamentSquadState.Eliminated, memberCount: 3u)).SquadMayStartMatch(12f), Is.False);
            // 报名期人数不够的队要隔一阵重拉总览(队长拉满人时不在操作的队员收不到通知);够了、过了报名期、出局都不用
            Assert.That(MakeOverview(TournamentStage.Registration, shortSquad).SquadShortOfMembers, Is.True);
            Assert.That(MakeOverview(TournamentStage.Registration, sq).SquadShortOfMembers, Is.False);
            Assert.That(MakeOverview(TournamentStage.Qualifier, shortSquad).SquadShortOfMembers, Is.False);
            Assert.That(MakeOverview(TournamentStage.Registration, MakeSquad(TournamentSquadState.Eliminated, memberCount: 2u)).SquadShortOfMembers, Is.False);

            // 5. V3 弹窗生命周期与 Tip 恢复
            var model = new TournamentUiModel();
            model.OpenSelectEmblemModal(5u);
            Assert.That(model.ActiveModal, Is.EqualTo(TournamentModalKind.SelectEmblem));
            Assert.That(model.SelectedEmblemDraft, Is.EqualTo(5u));
            model.OpenWarmupModal(sq, 3u);
            Assert.That(model.ActiveModal, Is.EqualTo(TournamentModalKind.WarmupSpar));
            Assert.That(model.LineupDraft.Count, Is.EqualTo(3));
            model.OpenMvpHighlightModal(thirdMatch);
            Assert.That(model.ActiveModal, Is.EqualTo(TournamentModalKind.MvpHighlight));
            Assert.That(model.InspectedMvpMatch.MvpPlayerId, Is.EqualTo(1001UL));
            model.CloseModal();
            Assert.That(model.InspectedMvpMatch, Is.Null);

            Assert.That(TournamentUiModel.ClassifyTipRecovery((uint)match_error.KMatchTournamentEmblemInvalid).KeepCreateModalInline, Is.True);
            Assert.That(TournamentUiModel.ClassifyTipRecovery((uint)match_error.KMatchTournamentPredictionClosed).AutoRefreshOverviewOnce, Is.True);
            Assert.That(TournamentUiModel.ClassifyTipRecovery((uint)match_error.KMatchTournamentWarmupUnavailable).AutoRefreshOverviewOnce, Is.True);
        }

        private static TournamentStandingsSnapshot MakeStandings(uint seasonId, uint page) =>
            TournamentStandingsSnapshot.FromResponse(
                new ListTournamentStandingsResponse { Season = new TournamentSeasonView { SeasonId = seasonId } },
                page, TournamentUiModel.DefaultPageSize);

        [Test]
        public void Standings_ServeOnlyTheirOwnSeasonAndPage()
        {
            var qualifier = MakeOverview(TournamentStage.Qualifier); // 本季是第 2 季
            var top = MakeStandings(2u, 1u);
            Assert.That(TournamentUiModel.TopStandings(qualifier, top), Is.SameAs(top));
            Assert.That(TournamentUiModel.TopStandings(qualifier, MakeStandings(2u, 3u)), Is.Null, "第 3 页不是前 5 强");
            Assert.That(TournamentUiModel.TopStandings(qualifier, MakeStandings(1u, 1u)), Is.Null, "往届第 1 页不是本季前 5 强");

            var model = new TournamentUiModel();
            Assert.That(model.SelectedStandings(qualifier, MakeStandings(2u, 3u)), Is.Not.Null);
            Assert.That(model.SelectedStandings(qualifier, MakeStandings(1u, 1u)), Is.Null, "往届的队伍不能顶着本季的标题");
            model.SelectedStandingsSeasonId = 1u;
            Assert.That(model.SelectedStandings(qualifier, MakeStandings(1u, 1u)), Is.Not.Null);
            Assert.That(model.SelectedStandings(qualifier, top), Is.Null);
        }

        [Test]
        public void TopStandingsPull_RunsOncePerOverviewSnapshot()
        {
            var model = new TournamentUiModel();
            var qualifier = MakeOverview(TournamentStage.Qualifier);
            Assert.That(model.TryBeginTopStandingsPull(qualifier, null), Is.True);
            // 被限流拒绝时客户端当场再通知一次变化，手上还是同一份总览：再拉就是原地递归
            Assert.That(model.TryBeginTopStandingsPull(qualifier, null), Is.False);
            Assert.That(model.TryBeginTopStandingsPull(qualifier, MakeStandings(2u, 3u)), Is.False);
            Assert.That(model.TryBeginTopStandingsPull(MakeOverview(TournamentStage.Qualifier), null), Is.True, "新的总览可以再补一次");
            Assert.That(model.TryBeginTopStandingsPull(MakeOverview(TournamentStage.Qualifier), MakeStandings(2u, 1u)), Is.False, "已经有本季第 1 页");
            Assert.That(model.TryBeginTopStandingsPull(MakeOverview(TournamentStage.Knockout), null), Is.False, "只有海选总览卡要前 5 强");
            Assert.That(model.TryBeginTopStandingsPull(null, null), Is.False);
        }

        [Test]
        public void V4_LeylineBanHonorsAndHighlights_GuardsAndFormatting()
        {
            // 1. 模块 J：6 枚赛季荣耀铭牌位掩码解码与统计
            Assert.That(TournamentFormatting.AllHonors.Length, Is.EqualTo(6));
            uint bits = (1u << 0) | (1u << 4) | (1u << 5); // 问道初成 + 零封强敌 + 问鼎群仙
            Assert.That(TournamentFormatting.CountUnlockedHonors(bits), Is.EqualTo(3));
            Assert.That(TournamentFormatting.HasHonorBit(bits, 0), Is.True);
            Assert.That(TournamentFormatting.HasHonorBit(bits, 1), Is.False);
            Assert.That(TournamentFormatting.HasHonorBit(bits, 4), Is.True);
            Assert.That(TournamentFormatting.HasHonorBit(bits, 5), Is.True);
            Assert.That(TournamentFormatting.AllHonors[5].SpriteKey, Is.EqualTo("v4-j-honor-06"));

            // 2. 模块 I：名局录标签文案完整映射
            Assert.That(TournamentFormatting.HighlightTagDisplayName(TournamentHighlightTag.Final), Is.EqualTo("总决赛巅峰局"));
            Assert.That(TournamentFormatting.HighlightTagDisplayName(TournamentHighlightTag.Bo3Thriller), Is.EqualTo("决胜三局激战"));
            Assert.That(TournamentFormatting.HighlightTagDisplayName(TournamentHighlightTag.ThirdPlace), Is.EqualTo("季军争夺战"));
            Assert.That(TournamentFormatting.HighlightTagDisplayName(TournamentHighlightTag.HighMvp), Is.EqualTo("高光问鼎局"));

            // 3. 模块 H：仅 BO3 首局开战前参战双方队长允许灵脉禁选
            var sq = MakeSquad(TournamentSquadState.Registered, memberCount: 3u);
            var ov = MakeOverview(TournamentStage.Knockout, sq);
            var bo3 = new TournamentMatchView
            {
                MatchId = 8101UL,
                Phase = TournamentMatchPhase.Knockout,
                BestOf = 3u,
                WinsA = 0u,
                WinsB = 0u,
                SquadAId = sq.SquadId,
                SquadBId = 6001UL,
                State = TournamentMatchState.WaitingOpponent,
            };
            Assert.That(TournamentUiModel.CanBanLeyline(bo3, ov, 1001UL), Is.True);
            Assert.That(TournamentUiModel.CanBanLeyline(bo3, ov, 1002UL), Is.False); // 非队长
            bo3.WinsA = 1u;
            Assert.That(TournamentUiModel.CanBanLeyline(bo3, ov, 1001UL), Is.False); // 已打过 G1
            bo3.WinsA = 0u;
            bo3.BestOf = 1u;
            Assert.That(TournamentUiModel.CanBanLeyline(bo3, ov, 1001UL), Is.False); // BO1 无禁选
            bo3.BestOf = 3u;
            bo3.State = TournamentMatchState.Ready;
            Assert.That(TournamentUiModel.CanBanLeyline(bo3, ov, 1001UL), Is.False); // 双方已就绪,正按当时的灵脉开局
            bo3.State = TournamentMatchState.InBattle;
            Assert.That(TournamentUiModel.CanBanLeyline(bo3, ov, 1001UL), Is.False); // 已开战
            bo3.State = TournamentMatchState.WaitingOpponent;
            ov.Season.LeylineBanEnabled = false;
            Assert.That(TournamentUiModel.CanBanLeyline(bo3, ov, 1001UL), Is.False); // 服务端关了禁选

            // 4. V4 弹窗状态生命周期
            var model = new TournamentUiModel();
            model.OpenBanLeylineModal(bo3);
            Assert.That(model.ActiveModal, Is.EqualTo(TournamentModalKind.BanLeyline));
            Assert.That(model.BanTargetMatch.MatchId, Is.EqualTo(8101UL));
            model.OpenHighlightsModal();
            Assert.That(model.ActiveModal, Is.EqualTo(TournamentModalKind.HighlightsHall));
            model.CloseModal();
            Assert.That(model.ActiveModal, Is.EqualTo(TournamentModalKind.None));
            Assert.That(model.BanTargetMatch, Is.Null);
        }
    }
}
