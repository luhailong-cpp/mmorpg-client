using System;
using System.Collections.Generic;
using Google.Protobuf;
using Match;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Tournament;
using MmorpgClient.Localization;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Tournament
{
    public sealed class TournamentClientTests
    {
        private sealed class FakeTransport : IBattleTransport
        {
            public sealed class SentCall
            {
                public uint MessageId;
                public IMessage Request;
                public Action<IMessage> Reply;
                public Action<string> Fail;
            }

            public ulong PlayerId { get; set; } = 1001UL;
            public bool IsReady { get; set; } = true;
            public event Action Disconnected;
            public readonly List<SentCall> Calls = new List<SentCall>();

            public void RegisterNotify(uint messageId, Action<MessageContent> handler) { }
            public void SendOneWay(uint messageId, IMessage request) { }

            public void Call<TResp>(uint messageId, IMessage request, MessageParser<TResp> parser,
                Action<TResp> onResponse, Action<string> onError) where TResp : IMessage<TResp>
            {
                Calls.Add(new SentCall
                {
                    MessageId = messageId,
                    Request = request,
                    Reply = msg => onResponse((TResp)msg),
                    Fail = onError,
                });
            }

            public void RaiseDisconnected() => Disconnected?.Invoke();
        }

        private FakeTransport _net;
        private object _conn;
        private float _now;
        private TournamentClient _client;

        [SetUp]
        public void SetUp()
        {
            _net = new FakeTransport();
            _conn = new object();
            _now = 10f;
            _client = new TournamentClient(_net, () => _conn, () => _now);
        }

        [TearDown]
        public void TearDown() => _client.Dispose();

        [Test]
        public void FullFlow_OverviewCreateLineupRegisterStandingsStartCheerAndClaim()
        {
            // 1. 拉取总览（RPC 465）
            Assert.That(_client.RequestOverview(includeHistory: true), Is.True);
            Assert.That(_net.Calls.Count, Is.EqualTo(1));
            Assert.That(_net.Calls[0].MessageId, Is.EqualTo(MatchServiceRpc.GetTournamentOverviewMessageId));

            var overviewResp = new GetTournamentOverviewResponse
            {
                CurrentSeason = new TournamentSeasonView
                {
                    SeasonId = 1,
                    SeasonKey = "t1",
                    Stage = TournamentStage.Registration,
                    Enabled = true,
                    BattleTeamSize = 3,
                    RosterMaxSize = 4,
                    QualifierStartMs = 20_000UL,
                },
                ServerTimeMs = 10_000UL,
            };
            overviewResp.MyRewards.Add(new TournamentPlayerRewardView
            {
                RewardId = 1,
                SeasonId = 1,
                TierKind = TournamentRewardTierKind.TournamentRewardTierChampion,
                DeliveryState = TournamentRewardDeliveryState.TournamentRewardDeliveryClaimable,
            });
            _net.Calls[0].Reply(overviewResp);

            Assert.That(_client.Overview, Is.Not.Null);
            Assert.That(_client.Overview.CurrentStageRemainingMs(_now + 2f), Is.EqualTo(8_000UL));
            Assert.That(_client.Overview.HasClaimableReward, Is.True);

            // 2. 创建战队（RPC 466），服务端拒单时不污染本地快照，确认后写入
            Assert.That(_client.CreateSquad("太玄剑阁"), Is.True);
            Assert.That(_net.Calls[1].MessageId, Is.EqualTo(MatchServiceRpc.CreateTournamentSquadMessageId));
            _net.Calls[1].Reply(new CreateTournamentSquadResponse
            {
                ErrorMessage = new TipInfoMessage { Id = (uint)match_error.KMatchTournamentSquadNameInvalid },
            });
            Assert.That(_client.Overview.HasSquad, Is.False);
            Assert.That(_client.LastError, Does.Contain("不合规"));
            Assert.That(_client.LastErrorTipId, Is.EqualTo((uint)match_error.KMatchTournamentSquadNameInvalid));

            _now += 2f;
            Assert.That(_client.CreateSquad("太玄剑阁"), Is.True);
            Assert.That(_client.LastErrorTipId, Is.EqualTo(0u));
            var sq = new TournamentSquadView
            {
                SquadId = 5001UL,
                SeasonId = 1,
                Name = "太玄剑阁",
                CaptainPlayerId = 1001UL,
                State = TournamentSquadState.Draft,
                MemberCount = 3,
            };
            _net.Calls[2].Reply(new CreateTournamentSquadResponse { Squad = sq });
            Assert.That(_client.Overview.HasSquad, Is.True);
            Assert.That(_client.Overview.IsCaptain(1001UL), Is.True);

            // 3. 调整阵容（RPC 470）& 锁定报名（RPC 471）
            _now += 2f;
            Assert.That(_client.UpdateLineup(new ulong[] { 1001UL, 1002UL, 1004UL }), Is.True);
            Assert.That(_net.Calls[3].MessageId, Is.EqualTo(MatchServiceRpc.UpdateTournamentLineupMessageId));
            _net.Calls[3].Reply(new UpdateTournamentLineupResponse { Squad = sq });

            _now += 2f;
            Assert.That(_client.RegisterSquad(), Is.True);
            Assert.That(_net.Calls[4].MessageId, Is.EqualTo(MatchServiceRpc.RegisterTournamentSquadMessageId));
            var registeredSq = sq.Clone();
            registeredSq.State = TournamentSquadState.Registered;
            _net.Calls[4].Reply(new RegisterTournamentSquadResponse { Squad = registeredSq });
            Assert.That(_client.Overview.MySquad.State, Is.EqualTo(TournamentSquadState.Registered));

            // 4. 积分榜与动态对阵树（RPC 472）
            _now += 2f;
            Assert.That(_client.RequestStandings(1, 1, 20), Is.True);
            Assert.That(_net.Calls[5].MessageId, Is.EqualTo(MatchServiceRpc.ListTournamentStandingsMessageId));
            var standingsResp = new ListTournamentStandingsResponse
            {
                Season = overviewResp.CurrentSeason.Clone(),
                TotalSquads = 4,
            };
            standingsResp.Standings.Add(registeredSq);
            standingsResp.KnockoutBracket.Add(new TournamentMatchView { MatchId = 11, RoundIndex = 1, SlotIndex = 0 });
            standingsResp.KnockoutBracket.Add(new TournamentMatchView { MatchId = 12, RoundIndex = 1, SlotIndex = 1 });
            standingsResp.KnockoutBracket.Add(new TournamentMatchView { MatchId = 13, RoundIndex = 2, SlotIndex = 0 });
            _net.Calls[5].Reply(standingsResp);
            var cols = _client.Standings.GroupKnockoutByRound();
            Assert.That(cols.Count, Is.EqualTo(2));
            Assert.That(cols[0].Count, Is.EqualTo(2));
            Assert.That(cols[1].Count, Is.EqualTo(1));
            Assert.That(TournamentFormatting.KnockoutRoundTitle(4, 1), Is.EqualTo("半决赛"));
            Assert.That(TournamentFormatting.KnockoutRoundTitle(4, 2), Is.EqualTo("全服总决赛"));

            // 5. 发起比赛（RPC 473）触发开战事件
            ulong launchedBattle = 0UL;
            _client.MatchBattleLaunched += id => launchedBattle = id;
            _now += 2f;
            Assert.That(_client.StartMatch(11UL, new ulong[] { 1001UL, 1002UL, 1004UL }), Is.True);
            Assert.That(_net.Calls[6].MessageId, Is.EqualTo(MatchServiceRpc.StartTournamentMatchMessageId));
            _net.Calls[6].Reply(new StartTournamentMatchResponse
            {
                BattleId = 77701UL,
                Match = new TournamentMatchView { MatchId = 11UL, BattleId = 77701UL, State = TournamentMatchState.InBattle },
            });
            Assert.That(launchedBattle, Is.EqualTo(77701UL));
            Assert.That(_client.LastLaunchedBattleId, Is.EqualTo(77701UL));

            // 6. 免费助威（RPC 474）同步更新概览与榜单票数
            _now += 2f;
            Assert.That(_client.CheerSquad(5001UL), Is.True);
            Assert.That(_net.Calls[7].MessageId, Is.EqualTo(MatchServiceRpc.CheerTournamentSquadMessageId));
            _net.Calls[7].Reply(new CheerTournamentSquadResponse { SquadId = 5001UL, SquadCheerCount = 9 });
            Assert.That(_client.Overview.MyCheeredSquadId, Is.EqualTo(5001UL));
            Assert.That(_client.Overview.MyCheeredSquadName, Is.EqualTo("太玄剑阁"));
            Assert.That(_client.Standings.Standings[0].CheerCount, Is.EqualTo(9u));

            // 7. 领奖（RPC 475）更新本地账单为已发至邮箱
            _now += 2f;
            Assert.That(_client.ClaimReward(1u), Is.True);
            Assert.That(_net.Calls[8].MessageId, Is.EqualTo(MatchServiceRpc.ClaimTournamentRewardMessageId));
            var claimResp = new ClaimTournamentRewardResponse();
            claimResp.ClaimedRewards.Add(new TournamentPlayerRewardView
            {
                RewardId = 1,
                SeasonId = 1,
                TierKind = TournamentRewardTierKind.TournamentRewardTierChampion,
                DeliveryState = TournamentRewardDeliveryState.TournamentRewardDeliveryClaimed,
                MailId = 90001UL,
            });
            _net.Calls[8].Reply(claimResp);
            Assert.That(_client.Overview.HasClaimableReward, Is.False);
            Assert.That(_client.Overview.MyRewards[0].MailId, Is.EqualTo(90001UL));
        }

        [Test]
        public void DisconnectAndPlayerSwitch_DiscardStaleCallbacks()
        {
            Assert.That(_client.RequestOverview(false), Is.True);
            var staleCall = _net.Calls[0];
            _net.RaiseDisconnected();
            Assert.That(_client.Overview, Is.Null);

            staleCall.Reply(new GetTournamentOverviewResponse
            {
                CurrentSeason = new TournamentSeasonView { SeasonId = 9, Stage = TournamentStage.Knockout },
            });
            Assert.That(_client.Overview, Is.Null, "断线前在途回包不得污染新会话");

            // 切号不经过断线事件时由 ObserveConnection 同样作废旧回调
            _now += 2f;
            Assert.That(_client.RequestOverview(false), Is.True);
            var prevPlayerCall = _net.Calls[1];
            _net.PlayerId = 2002UL;
            _client.ObserveConnection();
            prevPlayerCall.Reply(new GetTournamentOverviewResponse
            {
                CurrentSeason = new TournamentSeasonView { SeasonId = 8, Stage = TournamentStage.Settled },
            });
            Assert.That(_client.Overview, Is.Null, "切号前在途回包不得污染新角色");
        }

        [Test]
        public void V2_SpectateCheer_MergeCooldownAndReset()
        {
            // 先拉总览使 Overview 带有第 1 季总冠军
            Assert.That(_client.RequestOverview(includeHistory: true), Is.True);
            var ovResp = new GetTournamentOverviewResponse
            {
                CurrentSeason = new TournamentSeasonView
                {
                    SeasonId = 1,
                    Stage = TournamentStage.Settled,
                    Enabled = true,
                    ChampionSquadId = 5001UL,
                    ChampionSquadName = "太玄剑阁",
                },
                ServerTimeMs = 100_000UL,
            };
            _net.Calls[0].Reply(ovResp);

            // V2 RPC 507/508：预设喝彩白名单校验 + 增量合并 + 冷却 + 切场清空
            Assert.That(_client.SendSpectateCheer(77701UL, 0u, 0u), Is.False, "非法 phraseId=0 不发包");
            Assert.That(_client.SendSpectateCheer(77701UL, 7u, 0u), Is.False, "非法 phraseId=7 不发包");
            Assert.That(_client.SendSpectateCheer(77701UL, 3u, 2u), Is.False, "非法 side=2 不发包");

            _now += 2f;
            Assert.That(_client.SendSpectateCheer(77701UL, 3u, 0u), Is.True);
            Assert.That(_net.Calls[1].MessageId, Is.EqualTo(MatchServiceRpc.SendTournamentSpectateCheerMessageId));
            var sendResp = new SendTournamentSpectateCheerResponse
            {
                BattleId = 77701UL,
                CountA = 1UL,
                CountB = 0UL,
                CooldownUntilMs = 115_000UL,
                ServerTimeMs = 110_000UL,
            };
            sendResp.RecentCheers.Add(new TournamentSpectateCheerItem { Seq = 1UL, PhraseId = 3u, Side = 0u, SenderName = "道友甲" });
            _net.Calls[1].Reply(sendResp);
            Assert.That(_client.SpectateCheer, Is.Not.Null);
            Assert.That(_client.SpectateCheer.CountA, Is.EqualTo(1UL));
            Assert.That(_client.SpectateCheer.LatestSeq, Is.EqualTo(1UL));
            Assert.That(_client.SpectateCheer.CooldownRemainingMs(_now + 1f), Is.EqualTo(4_000UL));

            // 增量拉取 RPC 508 自动带 after_seq=1 并保留已有条目
            _now += 2f;
            Assert.That(_client.RequestSpectateCheer(77701UL), Is.True);
            var getReq = (GetTournamentSpectateCheerRequest)_net.Calls[2].Request;
            Assert.That(getReq.AfterSeq, Is.EqualTo(1UL));
            var getResp = new GetTournamentSpectateCheerResponse
            {
                BattleId = 77701UL,
                CountA = 0UL, // 这一次轮询落到缓存略旧的副本上：人气不得回退
                CountB = 2UL,
                ServerTimeMs = 112_000UL,
            };
            getResp.RecentCheers.Add(new TournamentSpectateCheerItem { Seq = 2UL, PhraseId = 6u, Side = 1u, SenderName = "道友乙" });
            _net.Calls[2].Reply(getResp);
            Assert.That(_client.SpectateCheer.CountA, Is.EqualTo(1UL));
            Assert.That(_client.SpectateCheer.CountB, Is.EqualTo(2UL));
            Assert.That(_client.SpectateCheer.RecentCheers.Count, Is.EqualTo(2));
            Assert.That(_client.SpectateCheer.LatestSeq, Is.EqualTo(2UL));

            _client.ClearSpectateCheer();
            Assert.That(_client.SpectateCheer, Is.Null);
        }

        [Test]
        public void SpectateCheer_SwitchingBattleDropsRepliesInFlight()
        {
            Assert.That(_client.RequestSpectateCheer(77701UL), Is.True);
            Assert.That(_client.SendSpectateCheer(77701UL, 1u, 0u), Is.True);

            _client.ClearSpectateCheer(); // 换到下一场
            _now += 2f;
            Assert.That(_client.RequestSpectateCheer(77702UL), Is.True);

            _net.Calls[0].Reply(new GetTournamentSpectateCheerResponse { BattleId = 77701UL, CountA = 9UL, ServerTimeMs = 100_000UL });
            _net.Calls[1].Reply(new SendTournamentSpectateCheerResponse { BattleId = 77701UL, CountA = 9UL, ServerTimeMs = 100_000UL });
            Assert.That(_client.SpectateCheer, Is.Null, "上一场的迟到应答不得写进这一场");
            _now += 2f;
            Assert.That(_client.RequestSpectateCheer(77702UL), Is.False, "这一场的拉取还在途，迟到应答不得提前放开它");

            _net.Calls[2].Reply(new GetTournamentSpectateCheerResponse { BattleId = 77702UL, CountA = 2UL, ServerTimeMs = 104_000UL });
            Assert.That(_client.SpectateCheer.BattleId, Is.EqualTo(77702UL));
            Assert.That(_client.SpectateCheer.CountA, Is.EqualTo(2UL));
        }

        [Test]
        public void SpectateCheer_ErrorsStayOnTheCheerBar()
        {
            Assert.That(_client.RequestOverview(false), Is.True);
            _net.Calls[0].Fail("timeout");
            string windowError = _client.LastError;
            Assert.That(windowError, Is.Not.Empty);
            Assert.That(_client.SpectateCheerError, Is.Empty, "赛事窗口的错误不得出现在喝彩条上");

            Assert.That(_client.SendSpectateCheer(77701UL, 1u, 0u), Is.True);
            _net.Calls[1].Reply(new SendTournamentSpectateCheerResponse
            {
                ErrorMessage = new TipInfoMessage { Id = (uint)match_error.KMatchTournamentSpectateCheerCooldown },
            });
            Assert.That(_client.SpectateCheerError, Is.Not.Empty);
            Assert.That(_client.LastError, Is.EqualTo(windowError), "喝彩的错误不得改掉赛事窗口的");

            _client.ClearSpectateCheer();
            Assert.That(_client.SpectateCheerError, Is.Empty);
        }

        [TestCase((uint)team_error.KTeamMemberNotReady)]
        [TestCase((uint)team_error.KTeamPlayerNotFound)]
        [TestCase((uint)team_error.KTeamInviteLimit)]
        [TestCase((uint)mail_error.KMailRecipientBoxFull)]
        [TestCase((uint)match_error.KMatchInternal)]
        public void DescribeTip_CoversTipsBorrowedFromOtherSystems(uint tipId)
        {
            string text = TournamentClient.DescribeTip(new TipInfoMessage { Id = tipId });
            Assert.That(text, Is.Not.Empty);
            Assert.That(text, Is.Not.EqualTo(UiText.Format(UiTextIds.GAME_TOURNAMENT_0089, tipId)), "不得只给玩家看一个数字");
        }

        [Test]
        public void V3_EmblemWarmupPredictionAndBoard_UpdateStateAndClearOnReset()
        {
            // 先建立赛季与我的战队
            Assert.That(_client.RequestOverview(includeHistory: true), Is.True);
            var sq = new TournamentSquadView
            {
                SquadId = 5001UL,
                SeasonId = 1u,
                Name = "青云剑宗",
                CaptainPlayerId = 1001UL,
                State = TournamentSquadState.Registered,
                MemberCount = 3u,
                EmblemId = 1u,
            };
            _net.Calls[0].Reply(new GetTournamentOverviewResponse
            {
                CurrentSeason = new TournamentSeasonView { SeasonId = 1u, Stage = TournamentStage.Qualifier, Enabled = true, BattleTeamSize = 3u },
                MySquad = sq,
                ServerTimeMs = 200_000UL,
            });

            // 1. 模块 G：建队携带 emblemId 本地校验 + 更换战旗 RPC
            Assert.That(_client.CreateSquad("非法旗队", 99u), Is.False, "非法 emblemId=99 本地拦截");
            Assert.That(_client.UpdateSquadEmblem(0u), Is.False, "非法 emblemId=0 本地拦截");
            _now += 2f;
            Assert.That(_client.UpdateSquadEmblem(6u), Is.True);
            Assert.That(_net.Calls[1].MessageId, Is.EqualTo(MatchServiceRpc.UpdateTournamentSquadEmblemMessageId));
            var updatedSq = sq.Clone();
            updatedSq.EmblemId = 6u;
            _net.Calls[1].Reply(new UpdateTournamentSquadEmblemResponse { Squad = updatedSq });
            Assert.That(_client.Overview.MySquad.EmblemId, Is.EqualTo(6u));

            // 2. 模块 D：热身约战（定向 + 自选火炽灵脉）触发开战事件
            ulong launched = 0UL;
            _client.MatchBattleLaunched += bid => launched = bid;
            _now += 2f;
            Assert.That(_client.StartWarmup(6001UL, TournamentLeylineElement.TournamentLeylineFire, new ulong[] { 1001UL, 1002UL, 1003UL }), Is.True);
            Assert.That(_net.Calls[2].MessageId, Is.EqualTo(MatchServiceRpc.StartTournamentWarmupMessageId));
            var warmReq = (StartTournamentWarmupRequest)_net.Calls[2].Request;
            Assert.That(warmReq.TargetSquadId, Is.EqualTo(6001UL));
            Assert.That(warmReq.LeylineElement, Is.EqualTo(TournamentLeylineElement.TournamentLeylineFire));
            _net.Calls[2].Reply(new StartTournamentWarmupResponse
            {
                BattleId = 88801UL,
                Match = new TournamentMatchView { MatchId = 9001UL, Phase = TournamentMatchPhase.Warmup, BattleId = 88801UL },
            });
            Assert.That(launched, Is.EqualTo(88801UL));

            // 3. 模块 E：拉取对阵树后提交免费预测，立即同步对阵节点选中态与票数
            _now += 2f;
            Assert.That(_client.RequestStandings(1u, 1u, 20u), Is.True);
            var stResp = new ListTournamentStandingsResponse { Season = _client.Overview.Season.Clone(), TotalSquads = 4u };
            stResp.KnockoutBracket.Add(new TournamentMatchView
            {
                MatchId = 7001UL,
                Phase = TournamentMatchPhase.Knockout,
                RoundIndex = 2u,
                SlotIndex = 1u,
                IsThirdPlace = true,
                SquadAId = 5001UL,
                SquadBId = 6001UL,
                State = TournamentMatchState.WaitingOpponent,
            });
            _net.Calls[3].Reply(stResp);

            _now += 2f;
            Assert.That(_client.PredictMatch(7001UL, 5001UL), Is.True);
            Assert.That(_net.Calls[4].MessageId, Is.EqualTo(MatchServiceRpc.PredictTournamentMatchMessageId));
            _net.Calls[4].Reply(new PredictTournamentMatchResponse
            {
                MatchId = 7001UL,
                PredictedSquadId = 5001UL,
                PredictCountA = 12u,
                PredictCountB = 5u,
            });
            Assert.That(_client.Standings.KnockoutBracket[0].MyPredictedSquadId, Is.EqualTo(5001UL));
            Assert.That(_client.Standings.KnockoutBracket[0].PredictCountA, Is.EqualTo(12u));
            Assert.That(_client.Standings.KnockoutBracket[0].PredictCountB, Is.EqualTo(5u));

            // 4. 模块 E：拉取《神机问道榜》并在 Reset() 时清理干净
            _now += 2f;
            Assert.That(_client.RequestPredictionBoard(1u), Is.True);
            Assert.That(_net.Calls[5].MessageId, Is.EqualTo(MatchServiceRpc.GetTournamentPredictionBoardMessageId));
            var boardResp = new GetTournamentPredictionBoardResponse
            {
                SeasonId = 1u,
                MinHitsForReward = 2u,
                MyHitCount = 3u,
                MyTotalPoints = 9u,
                MyRank = 1u,
            };
            boardResp.TopPredictors.Add(new TournamentPredictionRankEntry { Rank = 1u, PlayerId = 1001UL, PlayerName = "神机道长", HitCount = 3u, TotalPredictions = 4u, TotalPoints = 9u });
            _net.Calls[5].Reply(boardResp);
            Assert.That(_client.PredictionBoard, Is.Not.Null);
            Assert.That(_client.PredictionBoard.MyTotalPoints, Is.EqualTo(9u));
            Assert.That(_client.PredictionBoard.TopPredictors.Count, Is.EqualTo(1));

            // 5. 4 个 V3 Tip 描述完整映射
            Assert.That(TournamentClient.DescribeTip(new TipInfoMessage { Id = (uint)match_error.KMatchTournamentEmblemInvalid }), Does.Contain("战旗"));
            Assert.That(TournamentClient.DescribeTip(new TipInfoMessage { Id = (uint)match_error.KMatchTournamentPredictionClosed }), Does.Contain("封盘"));
            Assert.That(TournamentClient.DescribeTip(new TipInfoMessage { Id = (uint)match_error.KMatchTournamentPredictionTargetInvalid }), Does.Contain("对阵双方"));
            Assert.That(TournamentClient.DescribeTip(new TipInfoMessage { Id = (uint)match_error.KMatchTournamentWarmupUnavailable }), Does.Contain("热身"));
            // 服务端按已落盘等级拒绝建队 / 接受邀请:知道本季参赛等级时写明几级,不知道时只说等级不足。
            Assert.That(TournamentClient.DescribeTip(new TipInfoMessage { Id = (uint)match_error.KMatchTournamentLevelTooLow }, 15u), Does.Contain("15"));
            Assert.That(TournamentClient.DescribeTip(new TipInfoMessage { Id = (uint)match_error.KMatchTournamentLevelTooLow }), Does.Contain("等级不足"));

            _client.Reset();
            Assert.That(_client.PredictionBoard, Is.Null);
        }

        [Test]
        public void StartMatch_AlsoUpdatesTheSameMatchInTheBracket()
        {
            var waiting = new TournamentMatchView
            {
                MatchId = 7101UL,
                Phase = TournamentMatchPhase.Knockout,
                BestOf = 3u,
                SquadAId = 5001UL,
                SquadBId = 6001UL,
                State = TournamentMatchState.Intermission,
                MyPredictedSquadId = 5001UL,
            };
            Assert.That(_client.RequestOverview(), Is.True);
            _net.Calls[0].Reply(new GetTournamentOverviewResponse
            {
                CurrentSeason = new TournamentSeasonView { SeasonId = 1u, Stage = TournamentStage.Knockout, Enabled = true },
                MySquad = new TournamentSquadView { SquadId = 5001UL, CaptainPlayerId = 1001UL, State = TournamentSquadState.Registered },
                MyActiveMatch = waiting,
            });
            _now += 2f;
            Assert.That(_client.RequestStandings(1u, 1u, 20u), Is.True);
            var standings = new ListTournamentStandingsResponse { Season = new TournamentSeasonView { SeasonId = 1u } };
            standings.KnockoutBracket.Add(waiting);
            standings.KnockoutBracket.Add(new TournamentMatchView { MatchId = 7102UL, Phase = TournamentMatchPhase.Knockout });
            _net.Calls[1].Reply(standings);

            _now += 2f;
            Assert.That(_client.StartMatch(7101UL, new[] { 1001UL, 1002UL, 1003UL }), Is.True);
            var ready = waiting.Clone();
            ready.ReadyA = true;
            ready.MyPredictedSquadId = 0UL;
            _net.Calls[2].Reply(new StartTournamentMatchResponse { Match = ready });

            Assert.That(_client.Overview.MyActiveMatch.ReadyA, Is.True);
            Assert.That(_client.Standings.FindMatch(7101UL).ReadyA, Is.True, "从对阵树再点开这一场时要显示已就绪");
            Assert.That(_client.Standings.FindMatch(7101UL).MyPredictedSquadId, Is.EqualTo(5001UL), "开赛应答不带竞猜，不能抹掉已投的");
            Assert.That(_client.Standings.FindMatch(7102UL).ReadyA, Is.False);
            Assert.That(_client.Standings.FindMatch(9999UL), Is.Null);
        }

        [Test]
        public void V4_BanLeylineAndHighlights_SyncStandingsOverviewAndReset()
        {
            Assert.That(_client.RequestOverview(), Is.True);
            _net.Calls[0].Reply(new GetTournamentOverviewResponse
            {
                CurrentSeason = new TournamentSeasonView { SeasonId = 1u, Stage = TournamentStage.Knockout, Enabled = true, BattleTeamSize = 3u },
                MySquad = new TournamentSquadView { SquadId = 5001UL, CaptainPlayerId = 1001UL, State = TournamentSquadState.Registered, HonorBits = 0x35u },
                MyActiveMatch = new TournamentMatchView
                {
                    MatchId = 7101UL,
                    Phase = TournamentMatchPhase.Knockout,
                    BestOf = 3u,
                    SquadAId = 5001UL,
                    SquadBId = 6001UL,
                    State = TournamentMatchState.WaitingOpponent,
                },
            });

            _now += 2f;
            Assert.That(_client.RequestStandings(1u, 1u, 20u), Is.True);
            var stResp = new ListTournamentStandingsResponse { Season = _client.Overview.Season.Clone(), TotalSquads = 4u };
            var bracketNode = _client.Overview.MyActiveMatch.Clone();
            bracketNode.MyPredictedSquadId = 6001UL;
            bracketNode.PredictCountA = 3u;
            bracketNode.PredictCountB = 4u;
            stResp.KnockoutBracket.Add(bracketNode);
            _net.Calls[1].Reply(stResp);

            // 1. 模块 H：非法参数本地拦截；合法禁选同步更新 Overview.MyActiveMatch 与 Standings.KnockoutBracket
            Assert.That(_client.BanLeyline(0UL, TournamentLeylineElement.TournamentLeylineMetal), Is.False);
            Assert.That(_client.BanLeyline(7101UL, TournamentLeylineElement.TournamentLeylineUnspecified), Is.False);

            _now += 2f;
            Assert.That(_client.BanLeyline(7101UL, TournamentLeylineElement.TournamentLeylineMetal), Is.True);
            Assert.That(_net.Calls[2].MessageId, Is.EqualTo(MatchServiceRpc.BanTournamentLeylineMessageId));
            var banReq = (BanTournamentLeylineRequest)_net.Calls[2].Request;
            Assert.That(banReq.MatchId, Is.EqualTo(7101UL));
            Assert.That(banReq.LeylineElement, Is.EqualTo(TournamentLeylineElement.TournamentLeylineMetal));

            var updatedMatch = _client.Overview.MyActiveMatch.Clone();
            updatedMatch.BannedLeylineA = TournamentLeylineElement.TournamentLeylineMetal;
            updatedMatch.CurrentLeylineElement = TournamentLeylineElement.TournamentLeylineWood;
            updatedMatch.LeylineSequence.Add(TournamentLeylineElement.TournamentLeylineWood);
            updatedMatch.LeylineSequence.Add(TournamentLeylineElement.TournamentLeylineWater);
            updatedMatch.LeylineSequence.Add(TournamentLeylineElement.TournamentLeylineEarth);
            _net.Calls[2].Reply(new BanTournamentLeylineResponse { Match = updatedMatch });

            Assert.That(_client.Overview.MyActiveMatch.BannedLeylineA, Is.EqualTo(TournamentLeylineElement.TournamentLeylineMetal));
            Assert.That(_client.Standings.KnockoutBracket[0].BannedLeylineA, Is.EqualTo(TournamentLeylineElement.TournamentLeylineMetal));
            Assert.That(_client.Standings.KnockoutBracket[0].LeylineSequence.Count, Is.EqualTo(3));
            Assert.That(_client.Standings.KnockoutBracket[0].MyPredictedSquadId, Is.EqualTo(6001UL), "禁选应答不带竞猜，不得把已投的抹掉");
            Assert.That(_client.Standings.KnockoutBracket[0].PredictCountA, Is.EqualTo(3u));
            Assert.That(_client.Standings.KnockoutBracket[0].PredictCountB, Is.EqualTo(4u));

            // 2. 模块 I：拉取《本季名局录》Top 10 并在 Reset() 时清理干净
            _now += 2f;
            Assert.That(_client.RequestHighlights(1u), Is.True);
            Assert.That(_net.Calls[3].MessageId, Is.EqualTo(MatchServiceRpc.GetTournamentHighlightsMessageId));
            var hiResp = new GetTournamentHighlightsResponse { SeasonId = 1u, ServerTimeMs = 1_800_000_000_000UL };
            hiResp.Highlights.Add(new TournamentHighlightEntry
            {
                Tag = TournamentHighlightTag.Final,
                Match = new TournamentMatchView { MatchId = 7200UL, BestOf = 3u, WinsA = 2u, WinsB = 1u, MvpScore = 950u },
            });
            _net.Calls[3].Reply(hiResp);

            Assert.That(_client.Highlights, Is.Not.Null);
            Assert.That(_client.Highlights.SeasonId, Is.EqualTo(1u));
            Assert.That(_client.Highlights.Highlights.Count, Is.EqualTo(1));
            Assert.That(_client.Highlights.Highlights[0].Tag, Is.EqualTo(TournamentHighlightTag.Final));

            _client.Reset();
            Assert.That(_client.Highlights, Is.Null);
        }
    }
}
