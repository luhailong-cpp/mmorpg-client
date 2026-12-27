using System;
using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;
using Guildpb;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Guild;
using MmorpgClient.Localization;
using MmorpgClient.Net.Generated;
using MmorpgClient.Table;
using MmorpgClient.UI.Ugui.Guild;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.Tests.EditMode.Guild
{
    public sealed class GuildWarClientAndUiTests
    {
        private WarFakeTransport _net;
        private long _monoMs;
        private BattleEndS2C _lastBattleEnd;
        private GuildWarClient _client;

        [SetUp]
        public void SetUp()
        {
            _monoMs = 10_000;
            _lastBattleEnd = null;
            _net = new WarFakeTransport { PlayerId = 2001UL, IsReady = true };
            _client = new GuildWarClient(_net, monotonicMs: () => _monoMs, lastBattleEnd: () => _lastBattleEnd);
        }

        [TearDown]
        public void TearDown()
        {
            _client?.Dispose();
        }

        [Test]
        public void GuildWarV2DeliveredAssets_LoadAll36SpritesWithExpectedThreeSliceBorders()
        {
            Assert.That(GuildWarUiArt.AllAssetKeys.Length, Is.EqualTo(36));
            foreach (string key in GuildWarUiArt.AllAssetKeys)
            {
                var sprite = GuildWarUiArt.Load(key);
                Assert.That(sprite, Is.Not.Null, "Missing GuildWarV2 sprite: " + key);
                Assert.That(sprite.texture, Is.Not.Null, "Missing texture for: " + key);
            }

            AssertHorizontalBorder("bar_banner_hp_track", 18f);
            AssertHorizontalBorder("bar_banner_hp_fill_ally", 18f);
            AssertHorizontalBorder("bar_banner_hp_fill_enemy", 18f);
            AssertHorizontalBorder("alert_banner_siege", 110f);
            AssertHorizontalBorder("alert_banner_bounty", 110f);
            AssertHorizontalBorder("alert_banner_feud", 110f);
            AssertHorizontalBorder("btn_danger_crimson", 35f);
        }

        [Test]
        public void ClaimRepliesReloadTheBagOnlyOnceTheOrderIsSettled()
        {
            int assets = 0; _client.AssetsChanged += () => assets++;
            // 当场投递没有终结(PENDING):交给后台补发,到账另有推送(DELIVERY_DONE)—— 现在不重拉背包。
            _client.ClaimMilestone(2);
            _net.Reply(new ClaimGuildWarMilestoneResponse { AssetOrderStatus = GuildAssetOrderStatus.Pending });
            Assert.That(assets, Is.EqualTo(0));
            Assert.That(_client.Status, Is.EqualTo(UiText.Get(UiTextIds.GAME_GUILD_0223)));

            _client.ClaimMilestone(2);
            _net.Reply(new ClaimGuildWarMilestoneResponse { AssetOrderStatus = GuildAssetOrderStatus.Applied });
            Assert.That(assets, Is.EqualTo(1));
            Assert.That(_client.Status, Is.EqualTo(UiText.Get(UiTextIds.GAME_GUILD_0224)));

            // 部分到账 / 被拒 / 中止都不能说"已到账"。
            _client.ClaimDividend();
            _net.Reply(new ClaimGuildWarDividendResponse { ClaimedCount = 2, AssetOrderStatus = GuildAssetOrderStatus.AppliedPartial });
            Assert.That(_client.Status, Is.EqualTo(UiText.Get(UiTextIds.GAME_GUILD_0320)));
            Assert.That(assets, Is.EqualTo(2));
        }

        [Test]
        public void PostBountyReplyReportsTheReadBackEscrowStatus()
        {
            int assets = 0; _client.AssetsChanged += () => assets++;
            // 当场投递没终结:还在"扣款确认中",结局另有推送 —— 现在不说"已发布",也不重拉背包。
            _client.PostBounty(20011UL, GuildWarBountyTier.NormalSilver, true);
            _net.Reply(new PostGuildWarBountyResponse { Bounty = new GuildWarBountyView { BountyId = 1, Status = GuildWarBountyStatus.EscrowPending } });
            Assert.That(_client.Status, Is.EqualTo(UiText.Get(UiTextIds.GAME_GUILD_0229)));
            Assert.That(assets, Is.EqualTo(0));

            _client.PostBounty(20011UL, GuildWarBountyTier.NormalSilver, true);
            _net.Reply(new PostGuildWarBountyResponse { Bounty = new GuildWarBountyView { BountyId = 2, Status = GuildWarBountyStatus.EscrowFailed } });
            Assert.That(_client.Status, Is.EqualTo(UiText.Get(UiTextIds.GAME_GUILD_0328)));

            _client.PostBounty(20011UL, GuildWarBountyTier.NormalSilver, true);
            _net.Reply(new PostGuildWarBountyResponse { Bounty = new GuildWarBountyView { BountyId = 3, Status = GuildWarBountyStatus.Active } });
            Assert.That(_client.Status, Is.EqualTo(UiText.Get(UiTextIds.GAME_GUILD_0230)));
            Assert.That(assets, Is.EqualTo(2));
        }

        [Test]
        public void BackgroundEscrowOutcomeRefreshesTheOverviewAndKeepsTheNotice()
        {
            _client.RefreshOverview(); _net.Reply(OverviewFixture());
            int calls = _net.CallCount;
            _client.NoteBountyEscrowSettled(false);
            Assert.That(_net.CallCount, Is.EqualTo(calls + 1));
            Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.GetGuildWarOverviewMessageId));
            _net.Reply(OverviewFixture());
            // 重拉成功不拿"总览已更新"盖掉结局提示。
            Assert.That(_client.Status, Is.EqualTo(UiText.Get(UiTextIds.GAME_GUILD_0328)));
            Assert.That(_client.OverviewStale, Is.False);

            _client.NoteBountyEscrowSettled(true);
            _net.Reply(OverviewFixture());
            Assert.That(_client.Status, Is.EqualTo(UiText.Get(UiTextIds.GAME_GUILD_0230)));
        }

        [Test]
        public void WarCreditNotDeliveredNoticeSurvivesTheNextOverviewRefresh()
        {
            _client.RefreshOverview(); _net.Reply(OverviewFixture());
            int calls = _net.CallCount;
            _client.NoteWarCreditNotDelivered();
            Assert.That(_client.Status, Is.EqualTo(UiText.Get(UiTextIds.GAME_GUILD_0320)));
            Assert.That(_net.CallCount, Is.EqualTo(calls), "总览没有变化,不重拉");
            _client.RefreshOverview(); _net.Reply(OverviewFixture());
            Assert.That(_client.Status, Is.EqualTo(UiText.Get(UiTextIds.GAME_GUILD_0320)), "不被总览已更新盖掉");
        }

        [Test]
        public void WarChangeDuringAnInFlightOverviewLeavesItStale()
        {
            _client.RefreshOverview();
            _client.MarkOverviewStale(); // 变动推送到在这一次之后:这一次可能读在变动之前
            _net.Reply(OverviewFixture());
            Assert.That(_client.OverviewStale, Is.True);
            _client.RefreshOverview(); _net.Reply(OverviewFixture());
            Assert.That(_client.OverviewStale, Is.False);
        }

        [Test]
        public void OverviewStanceGarrisonMilestonesDividendBountyAndConflictSpectateFlow()
        {
            _client.RefreshOverview();
            Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.GetGuildWarOverviewMessageId));
            _net.Reply(OverviewFixture());

            Assert.That(_client.Overview, Is.Not.Null);
            Assert.That(_client.Overview.Leylines.Count, Is.EqualTo(3));
            Assert.That(_client.Overview.Milestones.Count, Is.EqualTo(4));
            Assert.That(_client.Overview.HasClaimableReward, Is.True);
            Assert.That(_client.EstimatedServerNowMs, Is.EqualTo(1_795_430_400_000UL));
            _monoMs += 5_000;
            Assert.That(_client.EstimatedServerNowMs, Is.EqualTo(1_795_430_405_000UL));

            // 切和平免战与挂牌迎战
            _client.SetPeaceMode(true);
            Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.SetGuildWarStanceMessageId));
            _net.Reply(new SetGuildWarStanceResponse
            {
                ServerTimeMs = 1_795_430_406_000UL,
                MyStance = new GuildWarStanceView { PeaceMode = true, OpenChallenge = false, MyStreak = 3, MyWeeklyMerit = 145 },
            });
            Assert.That(_client.Overview.MyStance.PeaceMode, Is.True);

            // 登记守旗阵
            _client.RegisterMyGarrison();
            Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.RegisterGuildWarGarrisonMessageId));
            var garrisonResp = new RegisterGuildWarGarrisonResponse();
            garrisonResp.GarrisonSlots.Add(new GuildWarGarrisonSlotView { SlotIndex = 1, PlayerId = 2001UL, PlayerName = "云中客", Level = 60, PetName = "绛铃" });
            _net.Reply(garrisonResp);
            Assert.That(_client.Overview.GarrisonSlots.Count, Is.EqualTo(1));

            // 领取周战功箱与灵脉分红
            _client.ClaimMilestone(2);
            Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.ClaimGuildWarMilestoneMessageId));
            _net.Reply(new ClaimGuildWarMilestoneResponse
            {
                Milestone = new GuildWarMilestoneView { MilestoneId = 2, RequiredMerit = 1200, GuildMerit = 1420, Claimed = true, Claimable = false },
                AssetOrderStatus = GuildAssetOrderStatus.Applied,
            });
            Assert.That(_client.Overview.Milestones.First(x => x.MilestoneId == 2).Claimed, Is.True);

            _client.ClaimDividend();
            Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.ClaimGuildWarDividendMessageId));
            _net.Reply(new ClaimGuildWarDividendResponse
            {
                ClaimedCount = 3,
                Dividend = new GuildWarDividendView { ClaimableCount = 0, ClaimedThisWeek = 5, WeeklyCap = 12, GuildProducedThisWeek = 9, GuildWeeklyCap = 24 },
                AssetOrderStatus = GuildAssetOrderStatus.Applied,
            });
            Assert.That(_client.Overview.Dividend.ClaimableCount, Is.EqualTo(0u));

            // 并发抢点返回 kGuildWarTargetInBattle 触发观战事件
            ulong conflictBattle = 0;
            _client.TargetAlreadyInBattle += id => conflictBattle = id;
            _client.StartLivePvpBattle(20011UL, 1u);
            Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.StartGuildWarBattleMessageId));
            _net.Reply(new StartGuildWarBattleResponse
            {
                ErrorMessage = new TipInfoMessage { Id = (uint)guild_error.KGuildWarTargetInBattle },
                OffenderPlayerId = 20011UL,
                OffenderBattleId = 900777UL,
            });
            Assert.That(conflictBattle, Is.EqualTo(900777UL));
            Assert.That(_client.LastConflictBattleId, Is.EqualTo(900777UL));

            // 发布与追踪追杀令
            _client.PostBounty(20011UL, GuildWarBountyTier.NormalSilver, true);
            Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.PostGuildWarBountyMessageId));
            _net.Reply(new PostGuildWarBountyResponse
            {
                Bounty = new GuildWarBountyView
                {
                    BountyId = 70002UL,
                    TargetPlayerId = 20011UL,
                    TargetName = "剑尘",
                    TargetGuildName = "青云阁",
                    IssuerGuildId = 10002UL,
                    IssuerGuildName = "沧澜盟",
                    Tier = GuildWarBountyTier.NormalSilver,
                    RewardSilver = 4500,
                    PublicBoard = true,
                    Status = GuildWarBountyStatus.Active,
                    CounterKillsToTear = 2,
                },
            });
            Assert.That(_client.Overview.Bounties.Any(x => x.BountyId == 70002UL), Is.True);

            _client.TrackBounty(70002UL);
            Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.TrackGuildWarBountyMessageId));
            _net.Reply(new TrackGuildWarBountyResponse
            {
                TargetOnline = true,
                InSafeZone = false,
                SceneConfigId = 4,
                ChannelNo = 1,
                NextTrackAtMs = 1_795_430_425_000UL,
            });
            var tracked = _client.Overview.Bounties.First(x => x.BountyId == 70002UL);
            Assert.That(tracked.LastSceneConfigId, Is.EqualTo(4u));
            Assert.That(tracked.LastChannelNo, Is.EqualTo(1u));
        }

        [Test]
        public void SettlementSnapshotTakesMaterialFactsOnlyFromTheSameBattleEnd()
        {
            var resp = new GetGuildWarBattleResultResponse { BattleId = 900188UL, Settled = true, Outcome = 2 };

            var same = new GuildWarBattleSettlementSnapshot(resp,
                new BattleEndS2C { BattleId = 900188UL, MaterialCreditUnitsAdded = 0, MaterialPvpLossIneligible = true });
            Assert.That(same.HasMaterialFacts, Is.True);
            Assert.That(same.MaterialPvpLossIneligible, Is.True);

            // 别的局(之后又打了一局)或没收到(断线重登):不显示材料行,也不把别局的数当成这一局的
            var other = new GuildWarBattleSettlementSnapshot(resp, new BattleEndS2C { BattleId = 900189UL, MaterialCreditUnitsAdded = 10 });
            Assert.That(other.HasMaterialFacts, Is.False);
            Assert.That(other.MaterialUnitsAdded, Is.EqualTo(0u));
            Assert.That(new GuildWarBattleSettlementSnapshot(resp).HasMaterialFacts, Is.False);
        }

        // 帮会服务的胜负从进攻方算,结算页要对看的人说:守方打赢了不能写成惜败。
        [TestCase(1u, false, true, false)]
        [TestCase(1u, true, false, true)]
        [TestCase(2u, false, false, true)]
        [TestCase(2u, true, true, false)]
        [TestCase(3u, false, false, false)]
        [TestCase(3u, true, false, false)]
        [TestCase(0u, true, false, false)]
        public void SettlementIsWonOrLostFromTheViewersSide(uint outcome, bool defended, bool won, bool lost)
        {
            var snap = new GuildWarBattleSettlementSnapshot(
                new GetGuildWarBattleResultResponse { BattleId = 5UL, Settled = true, Outcome = outcome }, WarBattleEnd(5UL, defended));
            Assert.That(snap.ViewerWon, Is.EqualTo(won));
            Assert.That(snap.ViewerLost, Is.EqualTo(lost));
        }

        // 结算页给每个上场的人:被打的一方和队员没有发起过开战,输了的人要在这一页对赢家发追杀令。
        [Test]
        public void EveryWarFighterIsTakenToTheSettlementPageOncePerBattle()
        {
            _client.RefreshOverview();
            _net.Reply(OverviewFixture());
            int calls = _net.CallCount;
            var host = new GameObject("GuildWarSettlementTestHost", typeof(RectTransform), typeof(Canvas));
            try
            {
                var window = new GuildWarWindow(host.transform);
                window.SetContext(_client, 10002UL, false);

                _client.ObserveFinishedBattle();
                _lastBattleEnd = WarBattleEnd(1UL);
                _lastBattleEnd.Settlement.MatchMode = (uint)Match.MatchMode.PveSolo;
                _client.ObserveFinishedBattle();
                _lastBattleEnd = WarBattleEnd(2UL);
                _lastBattleEnd.Settlement.Outcome = eBattleOutcome.BattleOutcomeVoid;
                _client.ObserveFinishedBattle();
                Assert.That(_net.CallCount, Is.EqualTo(calls), "没打过、不是帮战、这一局作废:都没有结算可取");

                _lastBattleEnd = WarBattleEnd(3UL, defended: true);
                _client.ObserveFinishedBattle();
                _net.Reply(new GetGuildWarBattleResultResponse { BattleId = 3UL, Settled = true, Outcome = 2, WarBattleKind = GuildWarBattleKind.LeylinePvp });
                Assert.That(window.IsVisible, Is.True);
                Assert.That(window.Page, Is.EqualTo(GuildWarPage.Settlement));
                Assert.That(window.Root.GetComponentsInChildren<TMP_Text>(true).Single(t => t.name == "SettlementTitle").text,
                    Does.Contain(UiText.Get(UiTextIds.GAME_BATTLE_0144)), "守方打赢了");

                window.Hide();
                _client.ObserveFinishedBattle();
                Assert.That(_net.CallCount, Is.EqualTo(calls + 1), "界面每帧都来问,同一局只取一次");
                Assert.That(window.IsVisible, Is.False);

                _lastBattleEnd = WarBattleEnd(4UL);
                _lastBattleEnd.Settlement.MatchMode = (uint)Match.MatchMode.GuildWarSiege;
                _client.ObserveFinishedBattle();
                Assert.That(_net.CallCount, Is.EqualTo(calls + 2), "攻守旗阵也是帮战");

                window.Dispose();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        // 帮战银两每人每周有额度:超出的部分少得多少,结算页要说出来;没被扣就不显示这一行。
        [TestCase(0ul)]
        [TestCase(2400ul)]
        public void SettlementPageSaysHowMuchSilverTheWeeklyCapWithheld(ulong withheld)
        {
            var host = new GameObject("GuildWarSilverCapTestHost", typeof(RectTransform), typeof(Canvas));
            try
            {
                var window = new GuildWarWindow(host.transform);
                window.SetContext(_client, 10002UL, false);
                _lastBattleEnd = WarBattleEnd(5UL);
                _client.ObserveFinishedBattle();
                _net.Reply(new GetGuildWarBattleResultResponse
                {
                    BattleId = 5UL, Settled = true, Outcome = 1, WarBattleKind = GuildWarBattleKind.PanelPvp, DiminishPercent = 100,
                    ContributionGain = 80, SilverGain = 3000UL - withheld, SilverOverWeeklyCap = withheld,
                });

                var texts = window.Root.GetComponentsInChildren<TMP_Text>(true);
                Assert.That(texts.Single(t => t.name == "SettlementGainLine").text, Does.Contain((3000UL - withheld).ToString()), "实得数不用再减一遍");
                var capLine = texts.SingleOrDefault(t => t.name == "SettlementSilverCapLine");
                if (withheld == 0) Assert.That(capLine, Is.Null);
                else Assert.That(capLine.text, Is.EqualTo(UiText.Format(UiTextIds.UI_GUILD_0427, withheld)).And.Contain("2400"));

                window.Dispose();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        // 野外动作条开战时帮战窗口是关着的:被拒要说出来,撞上对方正在战斗要看得见观战弹窗。
        [Test]
        public void FieldActionsAreAnsweredWhileTheWarWindowIsClosed()
        {
            _client.RefreshOverview();
            _net.Reply(OverviewFixture());
            var host = new GameObject("GuildWarFieldAnswerTestHost", typeof(RectTransform), typeof(Canvas));
            try
            {
                var refused = new List<string>();
                _client.ActionRefused += refused.Add;
                var window = new GuildWarWindow(host.transform);
                window.SetContext(_client, 10002UL, false);

                var error = new TipInfoMessage { Id = (uint)guild_error.KGuildWarTeamInvalid };
                _client.AttackFieldPlayer(4001UL);
                _net.Reply(new StartGuildWarBattleResponse { ErrorMessage = error });
                _client.SetPeaceMode(true);
                _net.Reply(new SetGuildWarStanceResponse { ErrorMessage = error });
                Assert.That(refused, Is.EqualTo(new[] { _client.LastError, _client.LastError }));
                Assert.That(_client.LastError, Is.Not.Empty);

                // 后台重拉总览失败不是玩家点的,不飘字。
                _client.RefreshOverview();
                _net.Reply(new GetGuildWarOverviewResponse { ErrorMessage = error });
                Assert.That(refused.Count, Is.EqualTo(2));
                Assert.That(window.IsVisible, Is.False);

                _client.AttackFieldPlayer(4001UL);
                _net.Reply(new StartGuildWarBattleResponse
                {
                    ErrorMessage = new TipInfoMessage { Id = (uint)guild_error.KGuildWarTargetInBattle }, OffenderBattleId = 900777UL,
                });
                Assert.That(FindButton(window.Root, "ConflictWatchNow").gameObject.activeInHierarchy, Is.True);
                window.Dispose();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        // 人在局里,观战自己的对局一定被服务端拒绝:回去走战斗入口的那条路。
        [Test]
        public void ReturningToTheOwnWarBattleDoesNotAskToSpectateIt()
        {
            var overview = OverviewFixture();
            overview.ActiveBattleId = 900500UL;
            _client.RefreshOverview();
            _net.Reply(overview);
            var host = new GameObject("GuildWarReturnTestHost", typeof(RectTransform), typeof(Canvas));
            try
            {
                int returned = 0, watched = 0;
                var window = new GuildWarWindow(host.transform);
                window.ReturnToBattleRequested += () => returned++;
                window.WatchBattleRequested += _ => watched++;
                window.SetContext(_client, 10002UL, false);
                window.Show(GuildWarPage.Main);
                FindButton(window.Root, "ResumeActiveWarBtn").onClick.Invoke();
                Assert.That(returned, Is.EqualTo(1));
                Assert.That(watched, Is.EqualTo(0));
                window.Dispose();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        // 自家灵脉打不了,服务端以同帮拒绝:三处驰援都不能发开战请求。横幅和灵脉卡带人去现场,人在现场时的按钮开守旗阵。
        [Test]
        public void ReinforcingTheOwnLeylineNeverStartsABattle()
        {
            var overview = OverviewFixture();
            overview.Leylines[1].RecommendedSceneId = 3402UL; // 灵脉 2 归 10002(本帮),在 34 号图
            _client.RefreshOverview();
            _net.Reply(overview);
            int calls = _net.CallCount;
            var host = new GameObject("GuildWarReinforceTestHost", typeof(RectTransform), typeof(Canvas));
            try
            {
                var trips = new List<string>();
                var window = new GuildWarWindow(host.transform);
                window.TravelToSceneRequested += (sceneConfigId, sceneId) => trips.Add(sceneConfigId + "/" + sceneId);
                window.SetContext(_client, 10002UL, true);
                window.Show(GuildWarPage.Main);
                Assert.That(FindButton(window.Root, "AttackLeyline_2"), Is.Null);
                FindButton(window.Root, "TravelLeyline_2").onClick.Invoke();

                _net.Push(GuildServiceRpc.NotifyGuildWarAlertMessageId, new GuildWarAlertS2C
                {
                    Kind = GuildWarAlertKind.LeylineUnderSiege, LeylineId = 2, SceneConfigId = 34, AttackerGuildName = "青云阁",
                });
                FindButton(window.AlertRoot, "AlertActionSiege").onClick.Invoke();
                Assert.That(trips, Is.EqualTo(new[] { "34/3402", "34/3402" }));
                Assert.That(window.AlertRoot.gameObject.activeSelf, Is.False);

                GuildWarPage? opened = null;
                var hud = new GuildWarFieldHud(host.transform);
                hud.OpenWarWindowRequested += page => opened = page;
                hud.SetContext(_client, 10002UL, 34u);
                hud.SelectLeylineBanner(2u);
                FindButton(hud.Root, "PickedLeylineSiegeBtn").onClick.Invoke();
                Assert.That(opened, Is.EqualTo(GuildWarPage.Garrison));

                Assert.That(_net.CallCount, Is.EqualTo(calls), "没有一处发请求");
                hud.Dispose();
                window.Dispose();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void SettlementPollingBackoffAlertPushFieldInspectAndFeatureUnavailableDegradeCleanly()
        {
            GuildWarBattleSettlementSnapshot latest = null;
            _client.SettlementOpened += s => latest = s;
            // 660 材料由 scene 结算:结算页取客户端收到的本局 BattleEndS2C,帮会回包里没有
            _lastBattleEnd = WarBattleEnd(900188UL);
            _lastBattleEnd.MaterialCreditUnitsAdded = 15;
            _lastBattleEnd.MaterialTradableUnitsAdded = 1;
            _client.ObserveFinishedBattle();
            Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.GetGuildWarBattleResultMessageId));
            _net.Reply(new GetGuildWarBattleResultResponse { BattleId = 900188UL, Settled = false, WarBattleKind = GuildWarBattleKind.LeylinePvp, Outcome = 1, Rounds = 8 });
            Assert.That(_client.SettlementPolling, Is.True);
            Assert.That(latest, Is.Not.Null);
            Assert.That(latest.Settled, Is.False);

            // 未到 2s 退避窗口不重复发包
            _monoMs += 1_000;
            _client.Tick();
            Assert.That(_net.CallCount, Is.EqualTo(1));

            // 满 2s 退避后自动重查并收口
            _monoMs += 1_500;
            _client.Tick();
            Assert.That(_net.CallCount, Is.EqualTo(2));
            // 等结算时又打完了别的一局:这一局的材料与攻守方照旧取自它自己的终局包
            _lastBattleEnd = new BattleEndS2C { BattleId = 900189UL, MaterialCreditUnitsAdded = 99 };
            _net.Reply(new GetGuildWarBattleResultResponse
            {
                BattleId = 900188UL,
                Settled = true,
                WarBattleKind = GuildWarBattleKind.LeylinePvp,
                Outcome = 1,
                Rounds = 8,
                ContributionGain = 80,
                SilverGain = 3000,
                BountyOutcomeTag = 1,
                BountyJackpotContribution = 200,
                BountyJackpotSilver = 6000,
                DiminishPercent = 100,
                LeylineId = 1,
                BannerHpBefore = 820,
                BannerHpAfter = 720,
            });
            Assert.That(_client.SettlementPolling, Is.False);
            Assert.That(latest.Settled, Is.True);
            Assert.That(latest.HasMaterialFacts, Is.True);
            Assert.That(latest.MaterialUnitsAdded, Is.EqualTo(15u));
            Assert.That(latest.MaterialTradableAdded, Is.EqualTo(1u));

            // 预警推送
            GuildWarAlertSnapshot receivedAlert = null;
            _client.AlertReceived += a => receivedAlert = a;
            _net.Push(GuildServiceRpc.NotifyGuildWarAlertMessageId, new GuildWarAlertS2C
            {
                Kind = GuildWarAlertKind.LeylineUnderSiege,
                LeylineId = 2,
                AttackerGuildName = "青云阁",
                BannerHpPercent = 62,
            });
            Assert.That(receivedAlert, Is.Not.Null);
            Assert.That(receivedAlert.Kind, Is.EqualTo(GuildWarAlertKind.LeylineUnderSiege));

            // 野外巡检
            _client.InspectFieldWarTargets(new[] { 3001UL, 3002UL });
            Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.InspectFieldWarTargetsMessageId));
            var fieldResp = new InspectFieldWarTargetsResponse();
            fieldResp.Targets.Add(new FieldWarTargetBrief { PlayerId = 3001UL, PlayerName = "敌帮剑客", GuildId = 10001UL, GuildName = "青云阁", CanAttackNow = true, ActiveBountyId = 70001UL, ActiveBountyRewardSilver = 4500 });
            _net.Reply(fieldResp);
            Assert.That(_client.FieldTargets.Count, Is.EqualTo(1));

            // 服务端未开启时优雅降级
            _client.RefreshOverview();
            _net.Reply(new GetGuildWarOverviewResponse { ErrorMessage = new TipInfoMessage { Id = (uint)common_error.KFeatureUnavailable } });
            Assert.That(_client.FeatureUnavailable, Is.True);
            Assert.That(_client.LastError, Does.Contain("尚未开启"));
        }

        /// <summary>野外每个人都在问附近的人:人没变就不重问,没回包也不追着问,否则请求量翻几倍。</summary>
        [Test]
        public void FieldPlayersAreAskedAgainOnlyForNewcomersATapOrAfterTheRefreshInterval()
        {
            var bothPlayers = new InspectFieldWarTargetsResponse();
            bothPlayers.Targets.Add(new FieldWarTargetBrief { PlayerId = 3001UL, GuildId = 10001UL });
            bothPlayers.Targets.Add(new FieldWarTargetBrief { PlayerId = 3002UL, GuildId = 10001UL });

            _client.ObserveFieldPlayers(new[] { 3001UL, 3002UL });
            Assert.That(_net.CallCount, Is.EqualTo(1));
            _net.Reply(bothPlayers);

            // 还是这些人:不重问。
            _monoMs += 3_000;
            _client.ObserveFieldPlayers(new[] { 3002UL, 3001UL });
            Assert.That(_net.CallCount, Is.EqualTo(1));

            // 有人走开:当场从列表去掉,不用问;他走回来就算新来的。
            _client.ObserveFieldPlayers(new[] { 3002UL });
            Assert.That(_client.FieldTargets.Select(t => t.PlayerId), Is.EqualTo(new[] { 3002UL }));
            Assert.That(_net.CallCount, Is.EqualTo(1));
            _client.ObserveFieldPlayers(new[] { 3001UL, 3002UL });
            Assert.That(_net.CallCount, Is.EqualTo(2));
            _net.Reply(bothPlayers);

            // 刚点选了人:下一次就重问。
            _client.MarkFieldTargetsStale();
            _client.ObserveFieldPlayers(new[] { 3001UL, 3002UL });
            Assert.That(_net.CallCount, Is.EqualTo(3));

            // 这一问一直没有回包:隔满刷新间隔才再问。
            _monoMs += GuildWarClient.FieldRefreshIntervalMs - 1;
            _client.ObserveFieldPlayers(new[] { 3001UL, 3002UL });
            Assert.That(_net.CallCount, Is.EqualTo(3));
            _monoMs += 1;
            _client.ObserveFieldPlayers(new[] { 3001UL, 3002UL });
            Assert.That(_net.CallCount, Is.EqualTo(4));

            // 附近没人了:列表清空,也不发请求。
            _client.ObserveFieldPlayers(Array.Empty<ulong>());
            Assert.That(_client.FieldTargets, Is.Empty);
            Assert.That(_net.CallCount, Is.EqualTo(4));
        }

        // 帮战接口也会回帮会、组队的通用码(发追杀令职位不够、只有队长能带队开战):要有人看得懂的话,不能只给一个错误码。
        [Test]
        public void GuildWarErrorTextFallsBackToTheTipsOwnText()
        {
            foreach (uint tip in new[] { (uint)guild_error.KGuildRankTooLow, (uint)guild_error.KGuildBusyRetry, (uint)team_error.KTeamNotLeader,
                (uint)guild_error.KGuildWarTargetOffline, (uint)guild_error.KGuildWarTeamInvalid })
            {
                string text = GuildWarText.DescribeError(new TipInfoMessage { Id = tip });
                Assert.That(text, Is.EqualTo(UiText.GetTip(tip)));
                Assert.That(text, Does.Not.Contain(tip.ToString()));
            }
        }

        // 队里有人不合格,整局不开:提示里要有这个人的名字,不然队长得挨个去问。
        [Test]
        public void StartRefusedOverATeammateShowsTheirName()
        {
            var nearby = new InspectFieldWarTargetsResponse();
            nearby.Targets.Add(new FieldWarTargetBrief { PlayerId = 3001UL, PlayerName = "剑尘" });
            _client.ObserveFieldPlayers(new[] { 3001UL });
            _net.Reply(nearby);

            foreach ((ulong teammate, string name) in new[] { (3001UL, "剑尘"), (3002UL, GuildClient.DisplayName(3002UL, null)) })
            {
                _client.AttackFieldPlayer(4001UL);
                _net.Reply(new StartGuildWarBattleResponse
                {
                    ErrorMessage = new TipInfoMessage { Id = (uint)guild_error.KGuildWarTeamInvalid },
                    OffenderPlayerId = teammate,
                });
                Assert.That(_client.LastError, Does.Contain(name));
            }
        }

        [Test]
        public void GuildWarWindowRendersAllPagesPostBountyModalConflictSpectateAndAlertBanner()
        {
            var host = new GameObject("GuildWarWindowTestHost", typeof(RectTransform), typeof(Canvas));
            try
            {
                var window = new GuildWarWindow(host.transform);
                window.SetContext(_client, 10002UL, true);
                window.Show(GuildWarPage.Main);
                _net.Reply(OverviewFixture());

                Assert.That(window.IsVisible, Is.True);
                Assert.That(FindButton(window.Root, "QuickBattleBtn"), Is.Not.Null);
                Assert.That(FindButton(window.Root, "AttackLeyline_1"), Is.Not.Null);
                Assert.That(FindButton(window.Root, "MilestoneChest_2").interactable, Is.True);
                Assert.That(FindImage(window.Root, "LeylineGoldBadge_1"), Is.Not.Null);
                Assert.That(FindImage(window.Root, "LeylineRivalBadge_1"), Is.Not.Null);
                Assert.That(FindImage(window.Root, "LiveTargetRivalBadge_0"), Is.Not.Null);

                // 切守旗阵页
                window.ShowPage(GuildWarPage.Garrison);
                Assert.That(FindButton(window.Root, "RegisterMyGarrisonBtn"), Is.Not.Null);

                // 切追杀榜 -> 仇敌录 -> 打开固定 3 档发单弹框并提交
                window.ShowPage(GuildWarPage.Bounty);
                FindButton(window.Root, "BountySubTab_2").onClick.Invoke();
                FindButton(window.Root, "PostBountyForEnemy_0").onClick.Invoke();
                Assert.That(window.ModalVisible, Is.True);
                Assert.That(FindButton(window.Root, "BountyTier_NormalSilver"), Is.Not.Null);
                Assert.That(FindButton(window.Root, "BountyTier_HeavySilver"), Is.Not.Null);
                Assert.That(FindButton(window.Root, "BountyTier_GuildPublic").interactable, Is.True);
                FindButton(window.Root, "ConfirmPostBounty").onClick.Invoke();
                Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.PostGuildWarBountyMessageId));
                _net.Reply(new PostGuildWarBountyResponse());

                // 并发抢点弹窗触发实时观战
                ulong watched = 0;
                window.WatchBattleRequested += id => watched = id;
                window.ShowConflictSpectateModal(900888UL);
                Assert.That(window.ModalVisible, Is.True);
                FindButton(window.Root, "ConflictWatchNow").onClick.Invoke();
                Assert.That(watched, Is.EqualTo(900888UL));
                Assert.That(window.ModalVisible, Is.False);

                // 大事记 / 结算 / 野外现场页渲染无异常
                window.ShowPage(GuildWarPage.Logs);
                _client.InspectFieldWarTargets(new[] { 20012UL });
                var strangers = new InspectFieldWarTargetsResponse();
                strangers.Targets.Add(new FieldWarTargetBrief { PlayerId = 20012UL, PlayerName = "散修" });
                _net.Reply(strangers);
                window.ShowPage(GuildWarPage.FieldHud);
                // 没有帮会的人只显示名字,前面不留一对空括号。
                Assert.That(window.Root.GetComponentsInChildren<TMP_Text>(true).Single(t => t.name == "FieldTargetText_0").text, Does.StartWith("散修"));
                _lastBattleEnd = WarBattleEnd(900188UL);
                _client.ObserveFinishedBattle();
                _net.Reply(new GetGuildWarBattleResultResponse
                {
                    BattleId = 900188UL, Settled = true, Outcome = 1, Rounds = 6,
                    WarBattleKind = GuildWarBattleKind.PanelPvp,
                    ContributionGain = 80, SilverGain = 3000, DiminishPercent = 100,
                });
                Assert.That(window.Page, Is.EqualTo(GuildWarPage.Settlement));
                Assert.That(FindButton(window.Root, "SettlementContinueWar"), Is.Not.Null);

                // 非阻断预警横幅展示与忽略
                _net.Push(GuildServiceRpc.NotifyGuildWarAlertMessageId, new GuildWarAlertS2C
                {
                    Kind = GuildWarAlertKind.PursuerEnteredMap,
                    AttackerGuildName = "青云阁",
                    SceneConfigId = 4,
                    ChannelNo = 1,
                });
                Assert.That(window.AlertRoot.gameObject.activeSelf, Is.True);
                FindButton(window.AlertRoot, "AlertDismiss").onClick.Invoke();
                Assert.That(window.AlertRoot.gameObject.activeSelf, Is.False);

                window.Dispose();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void FieldHudDisplaysWildEnemiesAndTravelEventsForwardSceneIds()
        {
            _client.RefreshOverview();
            _net.Reply(OverviewFixture());
            _client.InspectFieldWarTargets(new[] { 20011UL });
            var inspectResp = new InspectFieldWarTargetsResponse();
            inspectResp.Targets.Add(new FieldWarTargetBrief
            {
                PlayerId = 20011UL,
                PlayerName = "剑尘",
                GuildId = 10001UL,
                GuildName = "青云阁",
                CanAttackNow = true,
                ActiveBountyId = 70002UL,
                ActiveBountyRewardSilver = 4500UL,
                IsRivalGuild = true,
            });
            _net.Reply(inspectResp);

            var host = new GameObject("FieldHudTestHost", typeof(RectTransform));
            try
            {
                Assert.That(GuildWarFieldHud.IsWildWarScene(9000u), Is.True);
                Assert.That(GuildWarFieldHud.IsWildWarScene(1u), Is.False);
                var hud = new GuildWarFieldHud(host.transform);
                hud.SetContext(_client, 10002UL, 9000u);
                Assert.That(hud.Root.gameObject.activeSelf, Is.True);
                Assert.That(FindButton(hud.Root, "NearbyAttack_0"), Is.Not.Null);
                Assert.That(FindImage(hud.Root, "NearbyRivalBadge_0"), Is.Not.Null);

                hud.SelectFieldTarget(20011UL);
                Assert.That(hud.SelectedTargetPlayerId, Is.EqualTo(20011UL));
                Assert.That(FindImage(hud.Root, "PickedRivalBadge"), Is.Not.Null);
                FindButton(hud.Root, "PickedAttackBtn").onClick.Invoke();
                Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.StartGuildWarBattleMessageId));
                _net.Reply(new StartGuildWarBattleResponse { BattleId = 901234UL, WarBattleKind = GuildWarBattleKind.BountyHunt });

                uint traveledSceneConf = 0;
                ulong traveledSceneId = 0;
                var win = new GuildWarWindow(host.transform);
                win.TravelToSceneRequested += (conf, sid) => { traveledSceneConf = conf; traveledSceneId = sid; };
                win.SetContext(_client, 10002UL, true);
                win.Show(GuildWarPage.Main);
                FindButton(win.Root, "TravelLeyline_1").onClick.Invoke();
                Assert.That(traveledSceneConf, Is.EqualTo(9000u));
                Assert.That(traveledSceneId, Is.EqualTo(0UL));

                hud.Dispose();
                win.Dispose();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void FeudIssueRespondLiveBannerStreakAlertsAndWorldLeylineBannerWork()
        {
            _client.RefreshOverview();
            _net.Reply(OverviewFixture());

            // 1) 下发 2h 约战战书 + 应战转为 ACTIVE
            _client.IssueFeud(10001UL);
            Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.IssueGuildWarFeudMessageId));
            _net.Reply(new IssueGuildWarFeudResponse
            {
                NextIssueAtMs = 1_795_516_810_000UL,
                Feud = new GuildWarFeudView
                {
                    FeudId = 88001UL,
                    IssuerGuildId = 10001UL,
                    IssuerGuildName = "青云阁",
                    TargetGuildId = 10002UL,
                    TargetGuildName = "沧澜盟",
                    Status = GuildWarFeudStatus.Pending,
                    AcceptDeadlineMs = 1_795_431_310_000UL,
                },
            });
            Assert.That(_client.Overview.ActiveFeud, Is.Not.Null);
            Assert.That(_client.Overview.ActiveFeud.Status, Is.EqualTo(GuildWarFeudStatus.Pending));

            var host = new GameObject("FeudAndBannerTestHost", typeof(RectTransform), typeof(Canvas));
            var banner = new GuildWarLeylineWorldBanner();
            try
            {
                var win = new GuildWarWindow(host.transform);
                win.SetContext(_client, 10002UL, true);
                win.Show(GuildWarPage.Main);
                Assert.That(FindButton(win.Root, "AcceptFeudBtn"), Is.Not.Null);
                Assert.That(FindButton(win.Root, "DeclineFeudBtn"), Is.Not.Null);

                // 接战应战
                FindButton(win.Root, "AcceptFeudBtn").onClick.Invoke();
                Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.RespondGuildWarFeudMessageId));
                _net.Reply(new RespondGuildWarFeudResponse
                {
                    Feud = new GuildWarFeudView
                    {
                        FeudId = 88001UL,
                        IssuerGuildId = 10001UL,
                        IssuerGuildName = "青云阁",
                        TargetGuildId = 10002UL,
                        TargetGuildName = "沧澜盟",
                        Status = GuildWarFeudStatus.Active,
                        IssuerWins = 3,
                        TargetWins = 4,
                        IssuerMerit = 360,
                        TargetMerit = 490,
                        EndsAtMs = 1_795_437_620_000UL,
                    },
                });
                Assert.That(_client.Overview.ActiveFeud.Status, Is.EqualTo(GuildWarFeudStatus.Active));
                // 约战直打只打约战对手,不是随便开一局。
                FindButton(win.Root, "FeudFightNowBtn").onClick.Invoke();
                Assert.That(((StartGuildWarBattleRequest)_net.LastRequest).TargetKind, Is.EqualTo(GuildWarTargetKind.FeudOpponent));
                _net.Reply(new StartGuildWarBattleResponse { BattleId = 905554UL, WarBattleKind = GuildWarBattleKind.PanelPvp });

                // 高连胜悬赏与宿敌战书实时捷报横幅
                _net.Push(GuildServiceRpc.NotifyGuildWarAlertMessageId, new GuildWarAlertS2C
                {
                    Kind = GuildWarAlertKind.StreakBounty,
                    AttackerGuildName = "沧澜盟",
                    ActorName = "云中客",
                    DefenderGuildName = "青云阁",
                    TargetName = "剑尘",
                    StreakCount = 5,
                    RewardSilver = 6000,
                });
                Assert.That(win.AlertRoot.gameObject.activeSelf, Is.True);
                Assert.That(FindButton(win.AlertRoot, "AlertActionStreak"), Is.Not.Null);

                // 后到的播报排队,不盖掉正在展示的那条;点忽略后接着展示下一条。
                _net.Push(GuildServiceRpc.NotifyGuildWarAlertMessageId, new GuildWarAlertS2C
                {
                    Kind = GuildWarAlertKind.FeudChallenge,
                    FeudId = 88002UL,
                    AttackerGuildName = "青云阁",
                });
                Assert.That(FindButton(win.AlertRoot, "AlertActionStreak"), Is.Not.Null);
                Assert.That(FindButton(win.AlertRoot, "AlertActionFeud"), Is.Null);
                FindButton(win.AlertRoot, "AlertDismiss").onClick.Invoke();
                Assert.That(FindButton(win.AlertRoot, "AlertActionFeud"), Is.Not.Null);

                // 野外 3D 灵脉战旗实景实体与底栏旗台动作条
                Assert.That(GuildWarLeylineWorldBanner.LeylineIdForScene(9000u), Is.EqualTo(1u));
                Assert.That(GuildWarLeylineWorldBanner.LeylineIdForScene(6u), Is.EqualTo(0u));
                Assert.That(GuildWarLeylineWorldBanner.LeylineIdForScene(2u), Is.EqualTo(0u));
                Assert.That(GuildWarLeylineWorldBanner.LeylineIdForScene(34u), Is.EqualTo(2u));
                Assert.That(GuildWarLeylineWorldBanner.LeylineIdForScene(5u), Is.EqualTo(0u));
                Assert.That(GuildWarLeylineWorldBanner.LeylineIdForScene(3u), Is.EqualTo(0u));
                Assert.That(GuildWarLeylineWorldBanner.LeylineIdForScene(30u), Is.EqualTo(3u));
                Assert.That(GuildWarLeylineWorldBanner.LeylineIdForScene(1u), Is.EqualTo(0u));

                var ley1 = _client.Overview.Leylines[0];
                banner.Sync(9000u, ley1, 10002UL, _client.EstimatedServerNowMs, true, new UnityEngine.Vector3(10f, 0f, 10f));
                Assert.That(banner.IsActive, Is.True);
                Assert.That(banner.ActiveLeylineId, Is.EqualTo(1u));
                Assert.That(banner.RootObject, Is.Not.Null);
                Assert.That(banner.MatchesHit(banner.RootObject.transform), Is.True);
                banner.Tick(1.25f);

                var hud = new GuildWarFieldHud(host.transform);
                hud.SetContext(_client, 10002UL, 9000u);
                hud.UpdateBannerDistance(7.2f);
                Assert.That(FindButton(hud.Root, "FieldLeylineFlagBtn"), Is.Not.Null);
                FindButton(hud.Root, "FieldLeylineFlagBtn").onClick.Invoke();
                Assert.That(hud.SelectedLeylineId, Is.EqualTo(1u));
                Assert.That(FindButton(hud.Root, "PickedLeylineSiegeBtn"), Is.Not.Null);
                FindButton(hud.Root, "PickedLeylineSiegeBtn").onClick.Invoke();
                Assert.That(_net.LastMessageId, Is.EqualTo(GuildServiceRpc.StartGuildWarBattleMessageId));
                _net.Reply(new StartGuildWarBattleResponse { BattleId = 905555UL, WarBattleKind = GuildWarBattleKind.LeylinePvp });

                banner.Hide();
                Assert.That(banner.IsActive, Is.False);
                hud.Dispose();
                win.Dispose();
            }
            finally
            {
                banner.Dispose();
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void BountyDialogTextFollowsTheGuildWarRuleTable()
        {
            var table = new TableRowOverlay();
            try
            {
                table.Add(new GuildWarRuleTable
                {
                    Id = 1, BountyNormalSilver = 6000, BountyHeavySilver = 18000, BountyPublicFunds = 2500,
                    BountyTaxBps = 1250, BountyTtlSec = 36 * 3600, BountyCounterKillTear = 3,
                });
                Assert.That(GuildWarText.BountyTierLabel(GuildWarBountyTier.NormalSilver), Does.Contain("6,000").And.Contain("12.5%"));
                Assert.That(GuildWarText.BountyTierLabel(GuildWarBountyTier.HeavySilver), Does.Contain("18,000").And.Contain("12.5%"));
                Assert.That(GuildWarText.BountyTierLabel(GuildWarBountyTier.GuildPublic), Does.Contain("2,500"));
                Assert.That(GuildWarText.BountyRulesText(), Does.Contain("12.5%").And.Contain("36 小时").And.Contain("3 人"));
            }
            finally
            {
                table.Restore();
            }
        }

        [Test]
        public void AlertTextsTellLeylineReturnBountyOutcomeAndCounterKillApart()
        {
            string returned = GuildWarText.FormatAlert(new GuildWarAlertSnapshot(new GuildWarAlertS2C
            {
                Kind = GuildWarAlertKind.LeylineReturnedUnowned,
                LeylineId = 2,
                AttackerGuildName = "沧澜盟",
                DefenderGuildName = "青云阁",
            }));
            Assert.That(returned, Does.Contain("沧澜盟").And.Contain("青云阁").And.Contain(GuildWarText.LeylineName(2)));
            Assert.That(returned, Is.Not.EqualTo(UiText.Get(UiTextIds.GAME_GUILD_0282)));

            // 追杀令播报口径:攻方帮 / actor 是追兵,守方帮 / target 是目标。
            GuildWarAlertSnapshot Bounty(GuildWarAlertKind kind, GuildWarBountyStatus status, ulong reward, uint kills, uint tear) =>
                new GuildWarAlertSnapshot(new GuildWarAlertS2C
                {
                    Kind = kind,
                    BountyStatus = status,
                    RewardSilver = reward,
                    CounterKills = kills,
                    CounterKillTear = tear,
                    AttackerGuildName = "沧澜盟",
                    ActorName = "云中客",
                    DefenderGuildName = "青云阁",
                    TargetName = "剑尘",
                });
            var hunted = Bounty(GuildWarAlertKind.BountyResolved, GuildWarBountyStatus.Completed, 4501, 0, 0);
            var torn = Bounty(GuildWarAlertKind.BountyResolved, GuildWarBountyStatus.TornByTarget, 2250, 0, 0);
            Assert.That(hunted.BountyStatus, Is.EqualTo(GuildWarBountyStatus.Completed));
            string huntedText = GuildWarText.FormatAlert(hunted);
            string tornText = GuildWarText.FormatAlert(torn);
            Assert.That(huntedText, Does.Contain("云中客").And.Contain("剑尘").And.Contain("4501"));
            Assert.That(tornText, Does.Contain("剑尘").And.Contain("2250"));
            Assert.That(tornText, Is.Not.EqualTo(huntedText));
            // 没带结局(服务端总会带)退回原来的笼统说法。
            Assert.That(GuildWarText.FormatAlert(Bounty(GuildWarAlertKind.BountyResolved, GuildWarBountyStatus.Unspecified, 0, 0, 0)),
                Is.EqualTo(UiText.Format(UiTextIds.GAME_GUILD_0276, "云中客", "剑尘")));

            var counterKill = Bounty(GuildWarAlertKind.BountyCounterKill, GuildWarBountyStatus.Unspecified, 0, 1, 2);
            Assert.That(counterKill.CounterKills, Is.EqualTo(1u));
            Assert.That(counterKill.CounterKillTear, Is.EqualTo(2u));
            Assert.That(GuildWarText.FormatAlert(counterKill), Does.Contain("云中客").And.Contain("剑尘").And.Contain("1/2"));
        }

        [Test]
        public void EmptyNamesShowAPlaceholderByIdAndNoGuildStaysEmpty()
        {
            var target = new GuildWarLiveTargetSnapshot(new GuildWarLiveTargetView { PlayerId = 20011UL, GuildId = 10001UL });
            Assert.That(target.PlayerName, Is.EqualTo(GuildClient.DisplayName(20011UL, null)));
            Assert.That(target.GuildName, Is.EqualTo(UiText.Format(UiTextIds.GAME_GUILD_0318, 10001UL)));
            Assert.That(GuildWarText.GuildName(10001UL, "青云阁"), Is.EqualTo("青云阁"));
            Assert.That(GuildWarText.GuildName(0UL, string.Empty), Is.Empty);
        }

        [Test]
        public void BattlesAgainstTheVeinGuardsNameTheGuardsInsteadOfAPlayer()
        {
            // 攻打无主灵脉:没有守方帮,也没有守方玩家。攻方名单逐个补占位,按当前语种的分隔符拼。
            var siege = new GuildWarRecentLogView { AttackerGuildId = 10002UL, AttackerGuildName = "沧澜盟" };
            siege.AttackerPlayerIds.Add(new[] { 2001UL, 2002UL });
            siege.AttackerNames.Add(new[] { "云中客", string.Empty });
            var log = new GuildWarRecentLogSnapshot(siege);
            Assert.That(log.DefenderGuildName, Is.EqualTo(UiText.Get(UiTextIds.UI_GUILD_0037)));
            Assert.That(log.DefenderSummary, Is.EqualTo(UiText.Get(UiTextIds.GAME_GUILD_0319)));
            Assert.That(log.AttackerSummary, Is.EqualTo("云中客" + UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR) + GuildClient.DisplayName(2002UL, null)));

            var enemy = new GuildWarEnemySnapshot(new GuildWarEnemyView { PlayerId = 20011UL, PlayerName = "剑尘" });
            Assert.That(enemy.VictimName, Is.EqualTo(UiText.Get(UiTextIds.GAME_GUILD_0319)));
        }

        [Test]
        public void FinishedFeudIsReportedWinnerFirst()
        {
            string Report(ulong winner, uint issuerWins, uint targetWins) => GuildWarText.FormatFeudResult(new GuildWarFeudSnapshot(new GuildWarFeudView
            {
                FeudId = 88001UL, IssuerGuildId = 10001UL, IssuerGuildName = "青云阁", TargetGuildId = 10002UL, TargetGuildName = "沧澜盟",
                WinnerGuildId = winner, IssuerWins = issuerWins, TargetWins = targetWins,
            }));
            Assert.That(Report(10001UL, 5, 3), Is.EqualTo(UiText.Format(UiTextIds.GAME_GUILD_0325, "青云阁", 5, 3, "沧澜盟")));
            Assert.That(Report(10002UL, 3, 5), Is.EqualTo(UiText.Format(UiTextIds.GAME_GUILD_0325, "沧澜盟", 5, 3, "青云阁")));
            Assert.That(Report(0UL, 4, 4), Is.EqualTo(UiText.Format(UiTextIds.GAME_GUILD_0326, "青云阁", 4, 4, "沧澜盟")));
            Assert.That(GuildWarText.FormatFeudResult(null), Is.Empty);
        }

        [Test]
        public void OnlyAlertsThatChangeTheWarSceneAskForAFreshOverview()
        {
            bool Changes(GuildWarAlertKind kind) => new GuildWarAlertSnapshot(new GuildWarAlertS2C { Kind = kind }).ChangesWarOverview;
            var sceneChanged = new[]
            {
                GuildWarAlertKind.LeylineCaptured, GuildWarAlertKind.LeylineReturnedUnowned,
                GuildWarAlertKind.BountyResolved, GuildWarAlertKind.BountyCounterKill, GuildWarAlertKind.StreakBounty,
                GuildWarAlertKind.FeudChallenge, GuildWarAlertKind.FeudStarted, GuildWarAlertKind.FeudEnded,
            };
            // 踢馆预警与追兵逼近只是提醒,局面没变,不为它们重拉。
            var remindersOnly = new[] { GuildWarAlertKind.LeylineUnderSiege, GuildWarAlertKind.PursuerEnteredMap, GuildWarAlertKind.Unspecified };
            Assert.That(sceneChanged.Where(k => !Changes(k)), Is.Empty);
            Assert.That(remindersOnly.Where(Changes), Is.Empty);
        }

        [Test]
        public void AlertBannersQueueInArrivalOrderAndOverflowDropsTheOldestWaiting()
        {
            var host = new GameObject("GuildWarAlertQueueTestHost", typeof(RectTransform), typeof(Canvas));
            try
            {
                var win = new GuildWarWindow(host.transform);
                win.SetContext(_client, 10002UL, false);
                GuildWarAlertS2C Captured(string attacker) =>
                    new GuildWarAlertS2C { Kind = GuildWarAlertKind.LeylineCaptured, LeylineId = 1, AttackerGuildName = attacker };
                string Expected(string attacker) => GuildWarText.FormatAlert(new GuildWarAlertSnapshot(Captured(attacker)));
                void Push(string attacker) => _net.Push(GuildServiceRpc.NotifyGuildWarAlertMessageId, Captured(attacker));
                string Shown() => win.AlertRoot.GetComponentsInChildren<TMP_Text>(true).Single(t => t.name == "AlertText").text;

                // 一条在展示、最多 4 条排队:第 6 条到时丢最早排队的那条(帮二)。
                foreach (string g in new[] { "帮一", "帮二", "帮三", "帮四", "帮五", "帮六" }) Push(g);
                var seen = new List<string>();
                for (int guard = 0; win.AlertRoot.gameObject.activeSelf && guard < 10; guard++)
                {
                    seen.Add(Shown());
                    FindButton(win.AlertRoot, "AlertDismiss").onClick.Invoke();
                }
                Assert.That(seen, Is.EqualTo(new[] { "帮一", "帮三", "帮四", "帮五", "帮六" }.Select(Expected).ToArray()));

                // 到时收起,接着展示排队的下一条。
                Push("帮甲");
                Push("帮乙");
                win.Tick(Time.unscaledTime + 7f);
                Assert.That(Shown(), Is.EqualTo(Expected("帮乙")));

                // 换角色清空:正在展示的与排队的都不留。
                Push("帮丙");
                win.ClearAlerts();
                Assert.That(win.AlertRoot.gameObject.activeSelf, Is.False);
                Push("帮丁");
                Assert.That(Shown(), Is.EqualTo(Expected("帮丁")));
                FindButton(win.AlertRoot, "AlertDismiss").onClick.Invoke();
                Assert.That(win.AlertRoot.gameObject.activeSelf, Is.False);

                win.Dispose();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void AssertHorizontalBorder(string key, float expectedX)
        {
            var sprite = GuildWarUiArt.Load(key);
            Assert.That(sprite.border.x, Is.EqualTo(expectedX), key + " left border");
            Assert.That(sprite.border.z, Is.EqualTo(expectedX), key + " right border");
            Assert.That(sprite.border.y, Is.EqualTo(0f), key + " bottom border");
            Assert.That(sprite.border.w, Is.EqualTo(0f), key + " top border");
        }

        private static Button FindButton(UnityEngine.Transform root, string name) =>
            root.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == name);

        private static Image FindImage(UnityEngine.Transform root, string name) =>
            root.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.name == name);

        /// <summary>本人打完一局帮战时 scene 推来的终局包:进攻方编 0 队,防守方编 1 队。</summary>
        private static BattleEndS2C WarBattleEnd(ulong battleId, bool defended = false) => new BattleEndS2C
        {
            BattleId = battleId,
            Settlement = new BattleSettlementData
            {
                BattleId = battleId,
                Outcome = eBattleOutcome.BattleOutcomeSideAWin,
                MatchMode = (uint)Match.MatchMode.GuildWarPvp,
                PlayerTeamIndex = defended ? 1u : 0u,
            },
        };

        private static GetGuildWarOverviewResponse OverviewFixture()
        {
            var resp = new GetGuildWarOverviewResponse
            {
                ServerTimeMs = 1_795_430_400_000UL,
                WeekKey = 202648,
                NextWeeklyResetMs = 1_795_986_000_000UL,
                GoldLeylineId = 1,
                ContributionBalance = 1280,
                PublicBountyUsedToday = 0,
                PublicBountyDailyLimit = 2,
                MyStance = new GuildWarStanceView { PeaceMode = false, OpenChallenge = true, MyStreak = 3, MyWeeklyMerit = 145, MyBountyPayoutsToday = 1, MyBountyPayoutLimit = 5 },
                BannerHonor = new GuildWarBannerHonorView { OccupiedLeylineId = 2 },
                Dividend = new GuildWarDividendView { ClaimableCount = 3, ClaimedThisWeek = 2, WeeklyCap = 12, GuildProducedThisWeek = 9, GuildWeeklyCap = 24, MinPersonalMerit = 30 },
            };
            resp.BannerHonor.RivalGuildIds.Add(10001UL);
            resp.BannerHonor.RivalGuildNames.Add("青云阁");
            resp.Leylines.Add(new GuildWarLeylineView { LeylineId = 1, SceneConfigId = 9000, OwnerGuildId = 10001, OwnerGuildName = "青云阁", BannerHp = 820, BannerMaxHp = 1000, ActiveBattleCount = 2, FeaturedWatchBattleId = 900101, IsGoldLeyline = true, GarrisonCount = 4 });
            resp.Leylines.Add(new GuildWarLeylineView { LeylineId = 2, SceneConfigId = 34, OwnerGuildId = 10002, OwnerGuildName = "沧澜盟", BannerHp = 380, BannerMaxHp = 1000, UnderSiege = true, ActiveBattleCount = 1, FeaturedWatchBattleId = 900102, GarrisonCount = 5 });
            resp.Leylines.Add(new GuildWarLeylineView { LeylineId = 3, SceneConfigId = 30, OwnerGuildId = 10003, OwnerGuildName = "归墟堂", BannerHp = 600, BannerMaxHp = 1000, ShieldUntilMs = 1_795_431_150_000UL, GarrisonCount = 3 });
            resp.Milestones.Add(new GuildWarMilestoneView { MilestoneId = 1, RequiredMerit = 300, GuildMerit = 1420, Claimed = true, Claimable = false });
            resp.Milestones.Add(new GuildWarMilestoneView { MilestoneId = 2, RequiredMerit = 1200, GuildMerit = 1420, Claimed = false, Claimable = true });
            resp.Milestones.Add(new GuildWarMilestoneView { MilestoneId = 3, RequiredMerit = 3000, GuildMerit = 1420, Claimed = false, Claimable = false });
            resp.Milestones.Add(new GuildWarMilestoneView { MilestoneId = 4, RequiredMerit = 6000, GuildMerit = 1420, Claimed = false, Claimable = false });
            resp.StreakBounties.Add(new GuildWarStreakBountyView { PlayerId = 20011, PlayerName = "剑尘", GuildId = 10001, GuildName = "青云阁", Streak = 5, BonusContribution = 200, BonusSilver = 6000 });
            resp.LiveTargets.Add(new GuildWarLiveTargetView { PlayerId = 20011, PlayerName = "剑尘", GuildId = 10001, GuildName = "青云阁", PartySize = 1, Streak = 5, LeylineId = 1, IsRivalGuild = true });
            resp.Enemies.Add(new GuildWarEnemyView { PlayerId = 20011, PlayerName = "剑尘", GuildId = 10001, GuildName = "青云阁", VictimPlayerId = 2002, VictimName = "松风道童", BattleKind = GuildWarBattleKind.LeylinePvp, CanPostBounty = true });
            var log = new GuildWarRecentLogView { BattleId = 900100, WarBattleKind = GuildWarBattleKind.LeylinePvp, AttackerGuildId = 10002, AttackerGuildName = "沧澜盟", DefenderGuildId = 10001, DefenderGuildName = "青云阁", Rounds = 7, BannerHpDelta = -100, SelfParticipated = true };
            log.AttackerPlayerIds.Add(2001UL); log.AttackerNames.Add("云中客");
            log.DefenderPlayerIds.Add(20011UL); log.DefenderNames.Add("剑尘");
            resp.RecentLogs.Add(log);
            return resp;
        }

        private sealed class WarFakeTransport : IBattleTransport
        {
            private readonly Dictionary<uint, Action<MessageContent>> _notifies = new Dictionary<uint, Action<MessageContent>>();
            private Action<IMessage> _pendingReply;

            public ulong PlayerId { get; set; }
            public bool IsReady { get; set; }
            public uint LastMessageId { get; private set; }
            public IMessage LastRequest { get; private set; }
            public int CallCount { get; private set; }
            public event Action Disconnected;

            public void RegisterNotify(uint messageId, Action<MessageContent> handler) => _notifies[messageId] = handler;

            public void Call<TResp>(uint messageId, IMessage request, MessageParser<TResp> parser,
                Action<TResp> onResponse, Action<string> onError) where TResp : IMessage<TResp>
            {
                LastMessageId = messageId;
                LastRequest = request;
                CallCount++;
                _pendingReply = msg => onResponse((TResp)msg);
            }

            public void SendOneWay(uint messageId, IMessage request) { LastMessageId = messageId; }

            public void Reply(IMessage msg)
            {
                var cb = _pendingReply;
                _pendingReply = null;
                Assert.That(cb, Is.Not.Null, "No pending RPC callback.");
                cb(msg);
            }

            public void Push(uint messageId, IMessage msg)
            {
                Assert.That(_notifies.TryGetValue(messageId, out var handler), Is.True, "Notify handler not registered: " + messageId);
                handler(new MessageContent { MessageId = messageId, SerializedMessage = msg.ToByteString() });
            }

            public void TriggerDisconnect()
            {
                IsReady = false;
                Disconnected?.Invoke();
            }
        }
    }
}
