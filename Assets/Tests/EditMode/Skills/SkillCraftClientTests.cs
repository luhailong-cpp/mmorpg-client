using System;
using System.Collections.Generic;
using System.IO;
using MmorpgClient.Game.PlayerFeatures;
using MmorpgClient.Game.Skills;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using MmorpgClient.Table;
using MmorpgClient.UI.Ugui.Skills;
using NUnit.Framework;
using TradePb = Trade;

namespace MmorpgClient.Tests.EditMode.Skills
{
    /// <summary>
    /// SkillCraftClient 与 SkillCraftModels 的无头单测：覆盖分卷宗制书、未学书架研习/拆页、
    /// 主城名匠代打、幂等重放恢复、战斗写锁与纯资格推导。
    /// </summary>
    public sealed class SkillCraftClientTests
    {
        // 服务端只发配置表行 ID；测试要的展示文字写进客户端配置表，每个用例结束还原。
        private static readonly TableRowOverlay TableText = new TableRowOverlay();

        [TearDown]
        public void RestoreTableText() => TableText.Restore();

        private const ulong Player = 9201;
        private string _directory;
        private DurableRequestFileStore _store;
        private SkillFakeTransport _net;
        private object _connection;
        private long _now;
        private bool _battleLocked;
        private SkillCraftClient _client;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "skill-craft-test-" + Guid.NewGuid().ToString("N"));
            _store = new DurableRequestFileStore(_directory);
            _net = new SkillFakeTransport { PlayerId = Player, IsReady = true };
            _connection = new object();
            _now = 10000;
            _battleLocked = false;
            CreateClient();
        }

        private void CreateClient()
        {
            _client = new SkillCraftClient(_net, _net, () => _connection, () => _battleLocked)
            {
                RecoveryStore = _store,
                NowMs = () => _now,
            };
        }

        [TearDown]
        public void TearDown()
        {
            _client.Dispose();
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        private static SkillCraftingStateSnapshot MakeState(ulong revision = 1, uint scrollTier = 2, uint forgeTier = 3,
            ulong fragments = 60, ulong rareScroll = 1, ulong rareInk = 1, ulong gold = 500)
        {
            var state = new SkillCraftingStateSnapshot
            {
                ScrollCraftRevision = revision,
                ForgeMastery = new SkillCraftMasterySnapshot { Tier = forgeTier, TierName = forgeTier >= 3 ? "宗师" : "学徒", BonusRateBps = forgeTier >= 3 ? 1000u : 500u },
                ScrollMastery = new SkillCraftMasterySnapshot { Tier = scrollTier, TierName = scrollTier >= 3 ? "宗师" : "巧匠", Exp = 20, NextTierExp = 50, BonusRateBps = scrollTier >= 3 ? 1000u : 500u },
                GoldBalance = gold,
                FragmentOwned = fragments,
                RareScrollOwned = rareScroll,
                RareInkOwned = rareInk,
            };
            var regular = TableText.Describe(new SkillScrollCatalogInfo
            {
                ScrollId = 3, RarityTier = 0,
                FragmentItemId = 3406, RandomFragmentCount = 20, RandomGoldCost = 50,
                TargetedFragmentCount = 40, TargetedGoldCost = 100, DismantleFragmentCount = 16,
            }, new SkillScrollCraftTable { Id = 3, Name = "兵法成长卷" });
            regular.SkillTableIds.Add(12020);
            regular.SkillTableIds.Add(12021);
            regular.SkillTableIds.Add(12022);
            var rare = TableText.Describe(new SkillScrollCatalogInfo
            {
                ScrollId = 2, RarityTier = 1,
                RareScrollItemId = 3407, RareScrollCount = 1,
                RareInkItemId = 3408, RareInkCount = 1, RareGoldCost = 100,
            }, new SkillScrollCraftTable { Id = 2, Name = "首发绝学卷" });
            rare.SkillTableIds.Add(10041);
            state.Scrolls.Add(regular);
            state.Scrolls.Add(rare);
            return state;
        }

        private void LoadState(SkillCraftingStateSnapshot state = null)
        {
            _client.RefreshState();
            Assert.That(_net.Calls[^1], Is.EqualTo(SceneSkillClientPlayerRpc.GetSkillCraftingStateMessageId));
            _net.Reply(new GetSkillCraftingStateResponse { State = state ?? MakeState() });
        }

        [Test]
        public void RefreshStateAndProxyStallsStoreClonedSnapshots()
        {
            LoadState();
            var snap = _client.State;
            Assert.That(snap.Scrolls.Count, Is.EqualTo(2));
            snap.GoldBalance = 999999;
            Assert.That(_client.State.GoldBalance, Is.EqualTo(500UL), "修改副本不得污染内部状态");

            _client.RefreshProxyStalls();
            Assert.That(_net.Calls[^1], Is.EqualTo(SceneSkillClientPlayerRpc.ListCraftProxyStallsMessageId));
            var stallsResp = new ListCraftProxyStallsResponse();
            stallsResp.Stalls.Add(new CraftProxyStallInfo
            {
                MasterPlayerId = 777, MasterName = "清风道人",
                ForgeMasteryTier = 3, ScrollMasteryTier = 3,
                TopQualityRateBps = 1000, ScrollBonusRateBps = 1000,
                ProxyForgeFeeGold = 80, ProxyScrollFeeGold = 60,
            });
            _net.Reply(stallsResp);
            Assert.That(_client.ProxyStalls.Count, Is.EqualTo(1));
            Assert.That(SkillCraftModels.DescribeProxyStall(_client.ProxyStalls[0]),
                Does.Contain("清风道人").And.Contain("80 银两").And.Contain("60 银两"));
        }

        [Test]
        public void ProxiedCraftOffersAtMostTheQuotedFeeAndReloadsTheStallsWhenRefused()
        {
            LoadState(MakeState(revision: 5));
            _client.RefreshProxyStalls();
            var stalls = new ListCraftProxyStallsResponse();
            stalls.Stalls.Add(new CraftProxyStallInfo { MasterPlayerId = 777, ScrollMasteryTier = 3, ProxyScrollFeeGold = 60 });
            stalls.Stalls.Add(new CraftProxyStallInfo
            {
                MasterPlayerId = 888, ScrollMasteryTier = 3, ProxyScrollFeeGold = 70, TeamFreeProxy = true, ViewerGetsFreeProxy = true,
            });
            _net.Reply(stalls);
            Assert.That(_client.QuotedScrollProxyFee(777), Is.EqualTo(60UL));
            Assert.That(_client.QuotedScrollProxyFee(888), Is.Zero, "同队免费的宗师报价是 0");
            Assert.That(_client.QuotedScrollProxyFee(999), Is.Zero, "不在列表里的宗师没有报价");
            Assert.That(_client.QuotedScrollProxyFee(0), Is.Zero, "亲自制书没有代制费");

            _client.CraftRegularTargeted(3, 12020, proxyMasterPlayerId: 777);
            var craftReq = (CraftSkillBookRequest)_net.LastRequest;
            Assert.That(craftReq.MaxProxyFeeGold, Is.EqualTo(60UL), "下单带上看到的报价:服务器收得更贵就拒绝");

            // 宗师调了价:服务器拒绝、什么都不扣。客户端清掉这笔意图并重拉摊位列表,界面上的报价跟着更新。
            int callsBefore = _net.Calls.Count;
            _net.Reply(new CraftSkillBookResponse
            {
                ClientRequestId = craftReq.ClientRequestId,
                ErrorMessage = new TipInfoMessage { Id = (uint)equip_error.KEquipProxyFeeChanged },
                State = MakeState(revision: 5),
            });
            Assert.That(_client.HasPendingWrite, Is.False);
            Assert.That(_net.Calls.Count, Is.EqualTo(callsBefore + 1));
            Assert.That(_net.Calls[^1], Is.EqualTo(SceneSkillClientPlayerRpc.ListCraftProxyStallsMessageId));
        }

        [Test]
        public void CraftLearnAndDismantleFlowUsesRevisionAndUpdatesState()
        {
            LoadState(MakeState(revision: 5));
            CraftSkillBookResponse crafted = null;
            LearnSkillBookResponse learned = null;
            DismantleSkillBookResponse dismantled = null;
            _client.BookCrafted += r => crafted = r;
            _client.BookLearned += r => learned = r;
            _client.BookDismantled += r => dismantled = r;

            // 1. 常规卷定向拓印
            _client.CraftRegularTargeted(3, 12020, proxyMasterPlayerId: 777);
            var craftReq = (CraftSkillBookRequest)_net.LastRequest;
            Assert.That(craftReq.Mode, Is.EqualTo(CraftSkillBookRequest.Types.CraftMode.TargetedRegular));
            Assert.That(craftReq.ScrollId, Is.EqualTo(3u));
            Assert.That(craftReq.TargetSkillTableId, Is.EqualTo(12020u));
            Assert.That(craftReq.ExpectedRevision, Is.EqualTo(5UL));
            Assert.That(craftReq.ProxyMasterPlayerId, Is.EqualTo(777UL));
            Assert.That(craftReq.ClientRequestId, Is.Not.Zero);

            var nextState = MakeState(revision: 6, fragments: 22, gold: 340);
            nextState.SkillBooks.Add(new CraftedSkillBookEntry
            {
                BookId = 101, SkillTableId = 12020, ScrollId = 3, RarityTier = 0, Bound = false, CrafterName = "清风道人", CrafterPlayerId = 777,
            });
            _net.Reply(new CraftSkillBookResponse
            {
                ClientRequestId = craftReq.ClientRequestId,
                CraftedBook = nextState.SkillBooks[0],
                BonusFragmentsGranted = 2,
                State = nextState,
            });
            Assert.That(crafted.BonusFragmentsGranted, Is.EqualTo(2u));
            Assert.That(_client.Message, Does.Contain("返还 2 张"));
            Assert.That(_client.HasPendingWrite, Is.False);

            // 2. 拆页返还 16 残页
            _now += 5000;
            _client.DismantleBook(101);
            var disReq = (DismantleSkillBookRequest)_net.LastRequest;
            Assert.That(disReq.BookId, Is.EqualTo(101UL));
            Assert.That(disReq.ExpectedRevision, Is.EqualTo(6UL));
            var afterDismantle = MakeState(revision: 7, fragments: 38, gold: 340);
            afterDismantle.SkillBooks.Add(new CraftedSkillBookEntry
            {
                BookId = 102, SkillTableId = 10041, ScrollId = 2, RarityTier = 1, Bound = true,
            });
            _net.Reply(new DismantleSkillBookResponse
            {
                ClientRequestId = disReq.ClientRequestId,
                RefundedFragments = 16,
                State = afterDismantle,
            });
            Assert.That(dismantled.RefundedFragments, Is.EqualTo(16u));
            Assert.That(_client.Message, Does.Contain("16"));

            // 3. 研习稀世书给人物
            _now += 5000;
            _client.LearnBook(102, petId: 0);
            var learnReq = (LearnSkillBookRequest)_net.LastRequest;
            Assert.That(learnReq.BookId, Is.EqualTo(102UL));
            Assert.That(learnReq.ExpectedRevision, Is.EqualTo(7UL));
            var afterLearn = MakeState(revision: 8, fragments: 38, gold: 340);
            afterLearn.BookUnlockedSkillIds.Add(10041);
            _net.Reply(new LearnSkillBookResponse
            {
                ClientRequestId = learnReq.ClientRequestId,
                LearnedSkillTableId = 10041,
                State = afterLearn,
            });
            Assert.That(learned.LearnedSkillTableId, Is.EqualTo(10041u));
            Assert.That(_client.State.BookUnlockedSkillIds, Does.Contain(10041u));
        }

        [Test]
        public void TimeoutPersistsAndReplaysExactClientRequestIdAcrossRecreate()
        {
            LoadState(MakeState(revision: 9));
            _client.CraftRareTargeted(2, 10041);
            var firstReq = ((CraftSkillBookRequest)_net.LastRequest).Clone();
            _net.Fail(RpcStatus.Timeout("rpc timeout"));

            Assert.That(_client.HasPendingWrite, Is.True);
            Assert.That(_store.Load(Player), Is.Not.Empty);

            // 新写操作在原意图未确认前必须被拦截。
            int callsBefore = _net.Calls.Count;
            _client.CraftRegularRandom(3);
            Assert.That(_net.Calls.Count, Is.EqualTo(callsBefore));

            // 模拟断线重建客户端并重放原字节。
            _net.Disconnect();
            _client.Dispose();
            _net.IsReady = true;
            CreateClient();
            _now += 10000;
            _client.TickRecovery();

            Assert.That(_net.Calls[^1], Is.EqualTo(SceneSkillClientPlayerRpc.CraftSkillBookMessageId));
            var replayedReq = (CraftSkillBookRequest)_net.LastRequest;
            Assert.That(replayedReq.ClientRequestId, Is.EqualTo(firstReq.ClientRequestId));
            Assert.That(replayedReq.ExpectedRevision, Is.EqualTo(9UL));
            Assert.That(replayedReq.Mode, Is.EqualTo(CraftSkillBookRequest.Types.CraftMode.TargetedRare));

            _net.Reply(new CraftSkillBookResponse
            {
                ClientRequestId = firstReq.ClientRequestId,
                Replayed = true,
                State = MakeState(revision: 10, rareScroll: 0, rareInk: 0, gold: 400),
            });
            Assert.That(_client.HasPendingWrite, Is.False);
            Assert.That(_store.Load(Player), Is.Empty);
            Assert.That(_client.State.ScrollCraftRevision, Is.EqualTo(10UL));
        }

        [Test]
        public void BattleLockBlocksWritesAndModelsValidateScrollAndProxyRules()
        {
            var state = MakeState(revision: 2, scrollTier: 2, forgeTier: 3, fragments: 25, rareScroll: 1, rareInk: 0, gold: 120);
            LoadState(state);

            _battleLocked = true;
            int before = _net.Calls.Count;
            _client.CraftRegularRandom(3);
            _client.SetProxyStall(true, 80, 0);
            Assert.That(_net.Calls.Count, Is.EqualTo(before));
            Assert.That(_client.Message, Does.Contain("战斗中"));

            _battleLocked = false;
            _client.SetProxyStall(true, 80, 0);
            Assert.That(_net.Calls[^1], Is.EqualTo(SceneSkillClientPlayerRpc.SetCraftProxyStallMessageId));
            var stallReq = (SetCraftProxyStallRequest)_net.LastRequest;
            Assert.That(stallReq.Open, Is.True);
            Assert.That(stallReq.ProxyForgeFeeGold, Is.EqualTo(80UL));
            _net.Reply(new SetCraftProxyStallResponse { State = state });
            Assert.That(_client.Message, Does.Contain("已开启"));

            // 纯资格模型断言
            var regular = state.Scrolls[0];
            var rare = state.Scrolls[1];
            Assert.That(SkillCraftModels.CanCraftRegularRandom(state, regular, 0, out _), Is.True);
            Assert.That(SkillCraftModels.CanCraftRegularTargeted(state, regular, 12020, 0, out string shortFrag), Is.False);
            Assert.That(shortFrag, Does.Contain("悟道残页不足"));
            Assert.That(SkillCraftModels.CanCraftRareTargeted(state, rare, 10041, 0, out string shortInk), Is.False);
            Assert.That(shortInk, Does.Contain("天工秘墨不足"));
            Assert.That(SkillCraftModels.CanOpenProxyStall(state), Is.True);
            Assert.That(SkillCraftModels.IsValidProxyFee(49), Is.False);
            Assert.That(SkillCraftModels.IsValidProxyFee(50), Is.True);
            Assert.That(SkillCraftModels.IsValidProxyFee(100), Is.True);
            Assert.That(SkillCraftModels.IsValidProxyFee(101), Is.False);
            Assert.That(SkillCraftModels.CanDismantleBook(new CraftedSkillBookEntry { RarityTier = 0 }), Is.True);
            Assert.That(SkillCraftModels.CanDismantleBook(new CraftedSkillBookEntry { RarityTier = 1 }), Is.False);
            Assert.That(SkillCraftModels.DescribeBook(
                new CraftedSkillBookEntry { BookId = 1, SkillTableId = 10041, ScrollId = 2, RarityTier = 1, Bound = true, CrafterName = "玄机子", CrafterPlayerId = 30 },
                state, _ => "玄镜映法"),
                Is.EqualTo("玄镜映法（首发绝学卷 · 稀世绝学 · 仅自用 · 宗师·玄机子 亲手撰）"));
        }

        [Test]
        public void SealAndUnsealBookFlowUsesRevisionIdempotencyAndGuardsBoundBooks()
        {
            Assert.That(SkillCraftModels.CanSealBook(new CraftedSkillBookEntry { RarityTier = 0, Bound = false }), Is.True);
            Assert.That(SkillCraftModels.CanSealBook(new CraftedSkillBookEntry { RarityTier = 0, Bound = true }), Is.False);
            Assert.That(SkillCraftModels.CanSealBook(new CraftedSkillBookEntry { RarityTier = 1, Bound = false }), Is.False);

            var init = MakeState(revision: 3);
            init.SkillBooks.Add(new CraftedSkillBookEntry
            {
                BookId = 55, SkillTableId = 12020, ScrollId = 3, RarityTier = 0, Bound = false, CrafterName = "欧冶子", CrafterPlayerId = 20,
            });
            LoadState(init);

            SealSkillBookResponse sealedResp = null;
            UnsealSkillBookResponse unsealedResp = null;
            _client.BookSealed += r => sealedResp = r;
            _client.BookUnsealed += r => unsealedResp = r;

            // 1. 封卷入包：超时断线后保留原幂等键恢复重放。
            _client.SealBook(55);
            Assert.That(_net.Calls[^1], Is.EqualTo(SceneSkillClientPlayerRpc.SealSkillBookMessageId));
            var sealReq = (SealSkillBookRequest)_net.LastRequest;
            Assert.That(sealReq.BookId, Is.EqualTo(55UL));
            Assert.That(sealReq.ExpectedRevision, Is.EqualTo(3UL));
            Assert.That(sealReq.ClientRequestId, Is.Not.Zero);

            _net.Fail(RpcStatus.Timeout("timeout"));
            Assert.That(_client.HasPendingWrite, Is.True);
            Assert.That(_store.Load(Player), Does.StartWith("seal:"));

            _client.Dispose();
            CreateClient();
            _client.BookSealed += r => sealedResp = r;
            _client.BookUnsealed += r => unsealedResp = r;
            _now += 5000;
            _client.RetryPendingWrite();
            var replayedSeal = (SealSkillBookRequest)_net.LastRequest;
            Assert.That(replayedSeal.ClientRequestId, Is.EqualTo(sealReq.ClientRequestId));
            _net.Reply(new SealSkillBookResponse
            {
                ClientRequestId = sealReq.ClientRequestId,
                Replayed = true,
                ItemId = 888001,
                SkillTableId = 12020,
                State = MakeState(revision: 4),
            });
            Assert.That(sealedResp.ItemId, Is.EqualTo(888001UL));
            Assert.That(_client.HasPendingWrite, Is.False);

            // 2. 背包封卷道籍开卷回书架。
            _now += 5000;
            _client.UnsealBook(888001);
            Assert.That(_net.Calls[^1], Is.EqualTo(SceneSkillClientPlayerRpc.UnsealSkillBookMessageId));
            var unsealReq = (UnsealSkillBookRequest)_net.LastRequest;
            Assert.That(unsealReq.ItemId, Is.EqualTo(888001UL));
            Assert.That(unsealReq.ExpectedRevision, Is.EqualTo(4UL));
            var restoredState = MakeState(revision: 5);
            restoredState.SkillBooks.Add(new CraftedSkillBookEntry
            {
                BookId = 56, SkillTableId = 12020, ScrollId = 3, RarityTier = 0, Bound = false, CrafterName = "欧冶子", CrafterPlayerId = 20,
            });
            _net.Reply(new UnsealSkillBookResponse
            {
                ClientRequestId = unsealReq.ClientRequestId,
                UnsealedBook = restoredState.SkillBooks[0],
                State = restoredState,
            });
            Assert.That(unsealedResp.UnsealedBook.BookId, Is.EqualTo(56UL));
            Assert.That(_client.State.SkillBooks.Count, Is.EqualTo(1));
            Assert.That(SkillCraftModels.DescribeSealedBook(new BagItemInfo
            {
                ItemId = 888001, ConfigId = 3414, Bound = false,
                SealedSkillBook = TableText.Describe(new SealedSkillBookInfo { SkillTableId = 12020, ScrollId = 3, CrafterName = "欧冶子", CrafterPlayerId = 20 }, new SkillTable { Id = 12020, Name = "愈战愈勇" }, new SkillScrollCraftTable { Id = 3, Name = "兵法成长卷" }),
            }), Is.EqualTo("【背包封卷】愈战愈勇（兵法成长卷 · 可交易 · 宗师·欧冶子 亲手撰）"));
        }

        [Test]
        public void V2ToV5ProxySortMilestonesBatchDismantleAdvisorAndWantedBoardWorkEndToEnd()
        {
            // ── V2: 西市名匠口碑排序、筛选与雅号招牌设置 ──
            var stalls = new[]
            {
                new CraftProxyStallInfo { MasterPlayerId = 10, MasterName = "甲", ForgeMasteryTier = 3, ProxyForgeFeeGold = 90, ProxyOrdersCompleted = 12, SupremeForgedCount = 2, MasterShowcaseTag = 1, EquippedCraftTitleId = 1 },
                new CraftProxyStallInfo { MasterPlayerId = 20, MasterName = "乙", ForgeMasteryTier = 3, ScrollMasteryTier = 3, ProxyForgeFeeGold = 80, ProxyScrollFeeGold = 70, ProxyOrdersCompleted = 30, SupremeForgedCount = 15, MasterShowcaseTag = 4, EquippedCraftTitleId = 6, TeamFreeProxy = true, ViewerGetsFreeProxy = true },
            };
            var byRep = SkillCraftModels.SortAndFilterProxyStalls(stalls, ProxyStallSortMode.Reputation, ProxyStallFilterMode.All);
            Assert.That(byRep[0].MasterPlayerId, Is.EqualTo(20UL));
            var onlyTeamFree = SkillCraftModels.SortAndFilterProxyStalls(stalls, ProxyStallSortMode.LowestFee, ProxyStallFilterMode.TeamFree);
            Assert.That(onlyTeamFree.Count, Is.EqualTo(1));
            Assert.That(SkillCraftModels.DescribeProxyStall(byRep[0]), Does.Contain("双绝天工·乙"));
            Assert.That(SkillCraftModels.DescribeProxyStall(byRep[0]), Does.Contain("同队0费情义代打"));

            // ── V4: 藏经阁里程碑位图、批量安全拆页与六大流派体检 ──
            var state = MakeState(revision: 10, fragments: 50, gold: 2000);
            state.BookUnlockedSkillIds.Add(12020);
            state.BookUnlockedSkillIds.Add(12021); // 卷 3 共 3 技 -> 已解锁 2 >= ceil(3/2)=2
            var status = SkillCraftModels.GetScrollMilestoneStatus(state, state.Scrolls[0]);
            Assert.That(status.HalfClaimable, Is.True);
            Assert.That(status.FullClaimable, Is.False);

            // 书架：已学常规书(1)、重复未学常规书(2,3)、稀世书(4) -> 安全批量拆页仅选 1 与 3（留孤本 2 与稀世 4）
            state.SkillBooks.Add(new CraftedSkillBookEntry { BookId = 1, SkillTableId = 12020, ScrollId = 3, RarityTier = 0 });
            state.SkillBooks.Add(new CraftedSkillBookEntry { BookId = 2, SkillTableId = 12022, ScrollId = 3, RarityTier = 0 });
            state.SkillBooks.Add(new CraftedSkillBookEntry { BookId = 3, SkillTableId = 12022, ScrollId = 3, RarityTier = 0 });
            state.SkillBooks.Add(new CraftedSkillBookEntry { BookId = 4, SkillTableId = 10041, ScrollId = 2, RarityTier = 1 });
            var safeBatch = SkillCraftModels.SelectSafeBatchDismantleBookIds(state);
            Assert.That(safeBatch, Is.EqualTo(new[] { 1UL, 3UL }));

            var advisor = SkillCraftModels.EvaluateBuildBookAdvisor(state);
            Assert.That(advisor.Count, Is.EqualTo(6));
            Assert.That(advisor[0].UnlockedCount, Is.EqualTo(1)); // 物理破阵流含 12020

            LoadState(state);
            ClaimScrollCollectionMilestoneResponse milestoneResp = null;
            BatchDismantleSkillBooksResponse batchResp = null;
            TradePb.WantedSkillBookOrderView postResp = null;
            TradePb.CommerceOrderView cancelResp = null;
            int fulfillConcluded = 0;
            _client.ScrollMilestoneClaimed += r => milestoneResp = r;
            _client.BooksBatchDismantled += r => batchResp = r;
            _client.WantedOrderPosted += r => postResp = r;
            _client.WantedOrderCanceled += r => cancelResp = r;
            _client.WantedFulfillConcluded += () => ++fulfillConcluded;

            _client.ClaimScrollMilestone(3, 1);
            var mReq = (ClaimScrollCollectionMilestoneRequest)_net.LastRequest;
            Assert.That(mReq.ScrollId, Is.EqualTo(3u));
            Assert.That(mReq.MilestoneTier, Is.EqualTo(1u));
            _net.Reply(new ClaimScrollCollectionMilestoneResponse
            {
                ClientRequestId = mReq.ClientRequestId,
                RewardedFragments = 20,
                State = MakeState(revision: 11, fragments: 70, gold: 2000),
            });
            Assert.That(milestoneResp.RewardedFragments, Is.EqualTo(20u));

            _now += 5000;
            _client.BatchDismantleBooks(safeBatch);
            var bReq = (BatchDismantleSkillBooksRequest)_net.LastRequest;
            Assert.That(bReq.BookIds, Is.EqualTo(safeBatch));
            _net.Reply(new BatchDismantleSkillBooksResponse
            {
                ClientRequestId = bReq.ClientRequestId,
                DismantledCount = 2,
                RefundedFragments = 32,
                State = MakeState(revision: 12, fragments: 102, gold: 2000),
            });
            Assert.That(batchResp.RefundedFragments, Is.EqualTo(32u));

            // ── V5: 西市悬赏求书板(trade 求购单):发榜跟到挂榜、撤单、全服榜翻页、匹配揭榜跟到成交 ──
            _now += 5000;
            _client.PostWantedOrder(12020, 1000, requireMasterSignature: true);
            Assert.That(_net.Calls[^1], Is.EqualTo(ClientPlayerJubaozhaiRpc.CreateWantedSkillBookOrderMessageId));
            var pReq = ((TradePb.CreateWantedSkillBookOrderRequest)_net.LastRequest).Clone();
            Assert.That(pReq.RewardGold, Is.EqualTo(1000UL));
            Assert.That(pReq.RequireMasterSignature, Is.True);
            Assert.That(pReq.ClientRequestId.Length, Is.InRange(8, 80));
            var mine = new TradePb.WantedSkillBookOrderView
            {
                OrderId = "7", PosterPlayerId = Player, PosterName = "买书道友",
                SkillTableId = 12020, ScrollId = 3,
                RequireMasterSignature = true, RewardGold = 1000, SellerNetGold = 950,
                Phase = TradePb.WantedSkillBookOrderPhase.Escrowing, IsMine = true,
            };
            _net.Reply(new TradePb.WantedSkillBookOrderResponse { Order = mine.Clone() });
            Assert.That(postResp.OrderId, Is.EqualTo("7"));
            Assert.That(_client.HasPendingWrite, Is.False);
            Assert.That(_client.WantedFollowUpActive, Is.True);

            // 托管中:按同一请求号重发发榜查,查到挂榜就停,并刷新我的悬赏。
            int callsBefore = _net.Calls.Count;
            _now += 1000;
            _client.TickRecovery();
            Assert.That(_net.Calls.Count, Is.EqualTo(callsBefore)); // 没到间隔不查
            _now += 1000;
            _client.TickRecovery();
            Assert.That(_net.Calls[^1], Is.EqualTo(ClientPlayerJubaozhaiRpc.CreateWantedSkillBookOrderMessageId));
            Assert.That(((TradePb.CreateWantedSkillBookOrderRequest)_net.LastRequest).ClientRequestId, Is.EqualTo(pReq.ClientRequestId));
            mine.Phase = TradePb.WantedSkillBookOrderPhase.Open;
            _net.Reply(new TradePb.WantedSkillBookOrderResponse { Order = mine.Clone() });
            Assert.That(_client.WantedFollowUpActive, Is.False);
            Assert.That(_client.Message, Does.Contain("挂榜"));
            Assert.That(((TradePb.ListWantedSkillBookOrdersRequest)_net.LastRequest).OnlyMine, Is.True);
            _net.Reply(new TradePb.ListWantedSkillBookOrdersResponse { Orders = { mine.Clone() } });
            Assert.That(_client.MyWantedOrders.Count, Is.EqualTo(1));
            Assert.That(SkillCraftModels.CanCancelWantedOrder(_client.MyWantedOrders[0]), Is.True);
            Assert.That(SkillCraftModels.DescribeWantedPhase(_client.MyWantedOrders[0].Phase), Is.EqualTo("挂榜中"));

            _now += 5000;
            _client.CancelWantedOrder("7");
            Assert.That(_net.Calls[^1], Is.EqualTo(ClientPlayerJubaozhaiRpc.CancelCommerceOrderMessageId));
            Assert.That(((TradePb.CancelCommerceOrderRequest)_net.LastRequest).OrderId, Is.EqualTo("7"));
            _net.Reply(new TradePb.CommerceOrderResponse
            {
                Order = new TradePb.CommerceOrderView { OrderId = "7", State = TradePb.CommerceOrderState.Cancelled },
            });
            Assert.That(cancelResp.State, Is.EqualTo(TradePb.CommerceOrderState.Cancelled));
            Assert.That(_client.Message, Does.Contain("全额退回"));
            _net.Reply(new TradePb.ListWantedSkillBookOrdersResponse()); // 撤单之后刷新的我的悬赏
            Assert.That(_client.MyWantedOrders.Count, Is.EqualTo(0));

            // 全服悬赏榜按游标翻页(刷新第一页时也刷新我的悬赏,这里只回公开榜那一条)。
            var other = new TradePb.WantedSkillBookOrderView
            {
                OrderId = "8", PosterPlayerId = 888, PosterName = "买书道友",
                SkillTableId = 12020, ScrollId = 3,
                RequireMasterSignature = true, RewardGold = 1000, SellerNetGold = 950,
                Phase = TradePb.WantedSkillBookOrderPhase.Open,
            };
            _client.RefreshWantedOrders();
            var boardReq = (TradePb.ListWantedSkillBookOrdersRequest)_net.LastRequest;
            Assert.That(boardReq.OnlyMine, Is.False);
            Assert.That(boardReq.Cursor, Is.Empty);
            _net.Reply(new TradePb.ListWantedSkillBookOrdersResponse { Orders = { other.Clone() }, NextCursor = "1000:8" });
            Assert.That(_client.WantedOrders.Count, Is.EqualTo(1));
            Assert.That(_client.HasMoreWantedOrders, Is.True);
            _client.RefreshWantedOrders(nextPage: true);
            Assert.That(((TradePb.ListWantedSkillBookOrdersRequest)_net.LastRequest).Cursor, Is.EqualTo("1000:8"));
            _net.Reply(new TradePb.ListWantedSkillBookOrdersResponse());
            Assert.That(_client.WantedOrders.Count, Is.EqualTo(1));
            Assert.That(_client.HasMoreWantedOrders, Is.False);

            // 揭榜匹配：仅接受未绑定且满足宗师署名要求的 3414 封卷道籍
            var bag = new BagInfo();
            bag.Items.Add(new BagItemInfo
            {
                ItemId = 9002, ConfigId = 3414, Count = 1, Bound = false,
                SealedSkillBook = new SealedSkillBookInfo { SkillTableId = 12020, RarityTier = 0, CrafterTitleId = 6, CrafterName = "欧冶子", CrafterPlayerId = 20 },
            });
            var match = SkillCraftModels.FindMatchingFulfillSource(other, _client.State, bag);
            Assert.That(match.SealedItemId, Is.EqualTo(9002UL));

            _now += 5000;
            _client.FulfillWantedOrderWithSealedItem("8", 9002);
            Assert.That(_net.Calls[^1], Is.EqualTo(ClientPlayerJubaozhaiRpc.FulfillWantedSkillBookOrderMessageId));
            var fReq = ((TradePb.FulfillWantedSkillBookOrderRequest)_net.LastRequest).Clone();
            Assert.That(fReq.OrderId, Is.EqualTo("8"));
            Assert.That(fReq.SealedItemId, Is.EqualTo(9002UL));
            other.Phase = TradePb.WantedSkillBookOrderPhase.Fulfilling;
            other.FulfillerPlayerId = Player;
            _net.Reply(new TradePb.WantedSkillBookOrderResponse { Order = other.Clone() });
            Assert.That(_client.WantedFollowUpActive, Is.True);
            Assert.That(fulfillConcluded, Is.EqualTo(0));

            // 交易中:按同一请求号重发揭榜查结果,成交即结论;税后实得用服务端给的 seller_net_gold。
            _now += 2000;
            _client.TickRecovery();
            var pollReq = (TradePb.FulfillWantedSkillBookOrderRequest)_net.LastRequest;
            Assert.That(pollReq.ClientRequestId, Is.EqualTo(fReq.ClientRequestId));
            Assert.That(pollReq.SealedItemId, Is.EqualTo(9002UL));
            other.Phase = TradePb.WantedSkillBookOrderPhase.Settled;
            _net.Reply(new TradePb.WantedSkillBookOrderResponse { Order = other.Clone() });
            Assert.That(fulfillConcluded, Is.EqualTo(1));
            Assert.That(_client.WantedFollowUpActive, Is.False);
            Assert.That(_client.Message, Does.Contain("950"));
        }

        [Test]
        public void WantedFulfillFromBookshelfSealsFirstAndUncertainReplyReplaysSameRequestIdAcrossRecreate()
        {
            var init = MakeState(revision: 3);
            init.SkillBooks.Add(new CraftedSkillBookEntry { BookId = 55, SkillTableId = 12020, ScrollId = 3, RarityTier = 0, Bound = false });
            LoadState(init);
            int concluded = 0;
            _client.WantedFulfillConcluded += () => ++concluded;

            // 书架书揭榜 = 先在 scene 封卷,封卷回包带回道具号立刻在 trade 揭榜(界面一键)。
            _client.FulfillWantedOrderWithBookshelfBook("8", 55);
            Assert.That(_net.Calls[^1], Is.EqualTo(SceneSkillClientPlayerRpc.SealSkillBookMessageId));
            var sealReq = (SealSkillBookRequest)_net.LastRequest;
            Assert.That(sealReq.BookId, Is.EqualTo(55UL));
            Assert.That(_client.WantedFollowUpActive, Is.True);
            _net.Reply(new SealSkillBookResponse { ClientRequestId = sealReq.ClientRequestId, ItemId = 9100, State = MakeState(revision: 4) });
            Assert.That(_net.Calls[^1], Is.EqualTo(ClientPlayerJubaozhaiRpc.FulfillWantedSkillBookOrderMessageId));
            var fReq = ((TradePb.FulfillWantedSkillBookOrderRequest)_net.LastRequest).Clone();
            Assert.That(fReq.OrderId, Is.EqualTo("8"));
            Assert.That(fReq.SealedItemId, Is.EqualTo(9100UL));

            // 结果没确认(超时):原请求留在本机,重建客户端后按同一请求号重发,不会再扣一次。
            _net.Fail(RpcStatus.Timeout("rpc timeout"));
            Assert.That(_client.HasPendingWrite, Is.True);
            Assert.That(_store.Load(Player), Does.StartWith("tradewantedfulfill:"));
            _net.Disconnect();
            _client.Dispose();
            _net.IsReady = true;
            CreateClient();
            _client.WantedFulfillConcluded += () => ++concluded;
            _now += 10000;
            _client.TickRecovery();
            var replayed = (TradePb.FulfillWantedSkillBookOrderRequest)_net.LastRequest;
            Assert.That(replayed.ClientRequestId, Is.EqualTo(fReq.ClientRequestId));
            Assert.That(replayed.SealedItemId, Is.EqualTo(9100UL));

            // 书不符:原样退回背包,这一次揭榜有了结论,恢复记录清掉。
            _net.Reply(new TradePb.WantedSkillBookOrderResponse
            {
                ErrorMessage = new TipInfoMessage { Id = (uint)trade_error.KTradeWantedBookMismatch },
            });
            Assert.That(_client.HasPendingWrite, Is.False);
            Assert.That(_store.Load(Player), Is.Empty);
            Assert.That(concluded, Is.EqualTo(1));
            Assert.That(_client.Message, Does.Contain("原样退回"));
        }

        [Test]
        public void ProxyDigestAckHotRankSortTopHotAndTitleMaskDecodeWorkEndToEnd()
        {
            var stalls = new[]
            {
                new CraftProxyStallInfo { MasterPlayerId = 10, MasterName = "甲", ForgeMasteryTier = 3, ProxyForgeFeeGold = 90, ProxyOrdersCompleted = 20, SupremeForgedCount = 2, Recent24HOrders = 1, Recent24HSupreme = 0, HotRank = 3 },
                new CraftProxyStallInfo { MasterPlayerId = 20, MasterName = "乙", ForgeMasteryTier = 3, ProxyForgeFeeGold = 80, ProxyOrdersCompleted = 5, SupremeForgedCount = 5, Recent24HOrders = 2, Recent24HSupreme = 2, HotRank = 1, EquippedCraftTitleId = 2 },
                new CraftProxyStallInfo { MasterPlayerId = 30, MasterName = "丙", ScrollMasteryTier = 3, ProxyScrollFeeGold = 70, ProxyOrdersCompleted = 10, SupremeForgedCount = 3, Recent24HOrders = 3, Recent24HSupreme = 1, HotRank = 2 },
                new CraftProxyStallInfo { MasterPlayerId = 40, MasterName = "丁", ForgeMasteryTier = 3, ProxyForgeFeeGold = 60, ProxyOrdersCompleted = 0, SupremeForgedCount = 0, Recent24HOrders = 0, Recent24HSupreme = 0, HotRank = 0 },
            };

            var byHot = SkillCraftModels.SortAndFilterProxyStalls(stalls, ProxyStallSortMode.HotRank, ProxyStallFilterMode.All);
            Assert.That(byHot.Count, Is.EqualTo(4));
            Assert.That(byHot[0].MasterPlayerId, Is.EqualTo(20UL));
            Assert.That(byHot[1].MasterPlayerId, Is.EqualTo(30UL));
            Assert.That(byHot[2].MasterPlayerId, Is.EqualTo(10UL));
            Assert.That(byHot[3].MasterPlayerId, Is.EqualTo(40UL));

            var topHot = SkillCraftModels.TopHotStalls(stalls);
            Assert.That(topHot.Count, Is.EqualTo(3));
            Assert.That((topHot[0].MasterPlayerId, topHot[0].HotRank), Is.EqualTo((20UL, 1u)));
            Assert.That((topHot[1].MasterPlayerId, topHot[1].HotRank), Is.EqualTo((30UL, 2u)));
            Assert.That((topHot[2].MasterPlayerId, topHot[2].HotRank), Is.EqualTo((10UL, 3u)));
            Assert.That(SkillCraftModels.DescribeProxyStall(topHot[0]), Does.Contain("【热榜榜首】"));
            Assert.That(SkillCraftModels.DescribeProxyStall(topHot[0]), Does.Contain("近24h 2单/2极品"));

            var digest = new CraftProxyDigestSummary
            {
                OrdersCompleted = 3,
                SupremeForgedCount = 2,
                RareBooksCraftedCount = 1,
                NetGoldEarned = 266,
                LastBuyerName = "青云侠士",
                NewlyUnlockedTitleMask = (1u << 1) | (1u << 5), // 百炼宗师(2) + 双绝天工(6)
            };
            Assert.That(SkillCraftModels.DecodeUnlockedTitleNames(digest.NewlyUnlockedTitleMask),
                Is.EqualTo(new[] { "百炼宗师", "双绝天工" }));
            string lines = SkillCraftModels.FormatDigestLines(digest);
            Assert.That(lines, Does.Contain("3 单"));
            Assert.That(lines, Does.Contain("266 银两"));
            Assert.That(lines, Does.Contain("青云侠士"));
            Assert.That(lines, Does.Contain("百炼宗师、双绝天工"));

            var stateWithDigest = MakeState(revision: 20, fragments: 50, gold: 2000);
            stateWithDigest.UnreadProxyDigest = digest;
            LoadState(stateWithDigest);
            Assert.That(_client.HasUnreadProxyDigest, Is.True);

            AckCraftProxyDigestResponse acked = null;
            _client.ProxyDigestAcked += r => acked = r;
            _client.AckProxyDigest();
            Assert.That(_net.LastRequest, Is.InstanceOf<AckCraftProxyDigestRequest>());
            _net.Reply(new AckCraftProxyDigestResponse { State = MakeState(revision: 20, fragments: 50, gold: 2000) });
            Assert.That(acked, Is.Not.Null);
            Assert.That(_client.HasUnreadProxyDigest, Is.False);
            Assert.That(_client.Error, Is.Empty);
        }

        [Test]
        public void CraftProxyDigestSpriteResourcesAndSliceMetaContractsAreComplete()
        {
            string projectRoot = Directory.Exists(Path.Combine("Assets", "Resources", "UI", "Ugui", "CraftProxyDigest"))
                ? "."
                : "mmorpg-client";
            string assetsDir = Path.Combine(projectRoot, "Assets", "Resources", "UI", "Ugui", "CraftProxyDigest");
            Assert.That(Directory.Exists(assetsDir), Is.True, $"Missing CraftProxyDigest directory: {assetsDir}");
            Assert.That(File.Exists(assetsDir + ".meta"), Is.True, "Missing CraftProxyDigest.meta");

            string artCatalogSource = File.ReadAllText(Path.Combine(projectRoot, "Assets", "Scripts", "UI", "Ugui", "SeasonEconomyUiArt.cs"));
            Assert.That(artCatalogSource, Does.Contain("CraftProxyDigestRoot = \"UI/Ugui/CraftProxyDigest/\";"));

            var expectedSpecs = new Dictionary<string, (int W, int H, string Border)>
            {
                ["panel_proxy_digest"] = (1300, 540, "{x: 120, y: 80, z: 120, w: 80}"),
                ["banner_hot_masters"] = (1400, 96, "{x: 36, y: 28, z: 36, w: 28}"),
                ["card_hot_master"] = (520, 136, "{x: 36, y: 28, z: 36, w: 28}"),
                ["badge_hot_rank_1"] = (128, 128, "{x: 0, y: 0, z: 0, w: 0}"),
                ["badge_hot_rank_2"] = (128, 128, "{x: 0, y: 0, z: 0, w: 0}"),
                ["badge_hot_rank_3"] = (128, 128, "{x: 0, y: 0, z: 0, w: 0}"),
                ["badge_title_unlocked"] = (128, 128, "{x: 0, y: 0, z: 0, w: 0}"),
                ["icon_digest_scroll"] = (256, 256, "{x: 0, y: 0, z: 0, w: 0}"),
            };

            foreach (var kv in expectedSpecs)
            {
                string key = kv.Key;
                var spec = kv.Value;
                Assert.That(artCatalogSource, Does.Contain($"\"{key}\""), $"SeasonEconomyUiArt.CraftProxyDigestAssetKeys missing {key}");

                string pngPath = Path.Combine(assetsDir, key + ".png");
                string metaPath = pngPath + ".meta";
                Assert.That(File.Exists(pngPath), Is.True, $"Missing sprite PNG: {pngPath}");
                Assert.That(File.Exists(metaPath), Is.True, $"Missing sprite meta: {metaPath}");

                byte[] header = new byte[26];
                using (var fs = File.OpenRead(pngPath))
                {
                    Assert.That(fs.Read(header, 0, header.Length), Is.EqualTo(26));
                }
                Assert.That(header[0], Is.EqualTo(0x89), $"{key} is not a PNG binary");
                Assert.That(header[1], Is.EqualTo(0x50), $"{key} is not a PNG binary");
                int width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
                int height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
                Assert.That((width, height), Is.EqualTo((spec.W, spec.H)), $"Dimension mismatch for {key}");
                Assert.That(header[25], Is.EqualTo((byte)6), $"{key} must be PNG-32 RGBA");

                string meta = File.ReadAllText(metaPath);
                Assert.That(meta, Does.Contain("textureType: 8"), $"{key} meta must import as Sprite");
                Assert.That(meta, Does.Contain("alphaIsTransparency: 1"), $"{key} meta must keep alpha transparency");
                Assert.That(meta, Does.Contain("enableMipMap: 0"), $"{key} meta must disable mipmaps");
                Assert.That(meta, Does.Contain("spriteBorder: " + spec.Border), $"{key} meta border mismatch");
            }
        }

        [Test]
        public void SkillCraftWindow_ScrollsAndProxyStalls_RenderWithoutErrorLogs()
        {
            var errors = new List<string>();
            void OnLog(string condition, string stackTrace, UnityEngine.LogType type)
            {
                if (type == UnityEngine.LogType.Error || type == UnityEngine.LogType.Exception || type == UnityEngine.LogType.Assert)
                    errors.Add(condition);
            }

            var host = new UnityEngine.GameObject("SkillCraftWindowErrorRegressionHost", typeof(UnityEngine.RectTransform));
            var window = new SkillCraftWindow(host.transform);
            UnityEngine.Application.logMessageReceived += OnLog;
            try
            {
                var state = MakeState();
                // 10002 / 10003 / 14003 走 CharacterPet 原型画芯，不应触发 UI/Skills/{id} 缺图报错。
                state.Scrolls[0].SkillTableIds.Add(10002);
                state.Scrolls[0].SkillTableIds.Add(10003);
                state.Scrolls[0].SkillTableIds.Add(14003);
                LoadState(state);

                window.Bind(_client);
                window.Show(SkillCraftPage.Scrolls);
                window.Show(SkillCraftPage.ProxyStalls);

                var paper = host.transform.Find("SkillCraftWindow/SkillCraftComposition/SkillCraftSurface/SkillCraftContent/MyProxyStallPaper") as UnityEngine.RectTransform;
                Assert.That(paper, Is.Not.Null);
                Assert.That(paper.rect.height, Is.GreaterThan(315f));
                Assert.That(errors, Is.Empty, string.Join("\n", errors));
            }
            finally
            {
                UnityEngine.Application.logMessageReceived -= OnLog;
                window.Dispose();
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
    }
}
