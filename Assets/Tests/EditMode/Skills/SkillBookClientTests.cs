using System;
using System.Collections.Generic;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Skills;
using MmorpgClient.Net;
using MmorpgClient.Table;
using MmorpgClient.UI.Ugui.Skills;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Skills
{
    /// <summary>
    /// SkillBookClient(技能书业务适配器)经假传输层的行为,服务端契约见 docs/design/class-skills.md §4。
    /// 断言只用生成的消息号与 tip 枚举,不写数字。
    /// </summary>
    public sealed class SkillBookClientTests
    {
        // 服务端只发配置表行 ID；测试要的展示文字写进客户端配置表，每个用例结束还原。
        private static readonly TableRowOverlay TableText = new TableRowOverlay();

        [TearDown]
        public void RestoreTableText() => TableText.Restore();

        private SkillFakeTransport _net;
        private object _connection;
        private SkillBookClient _client;
        private int _changes;

        [SetUp]
        public void SetUp()
        {
            _net = new SkillFakeTransport();
            _connection = new object();
            _client = new SkillBookClient(_net, _net, () => _connection, _ => null);
            _client.Changed += () => ++_changes;
        }

        [TearDown] public void TearDown() => _client.Dispose();

        private static SkillCatalogEntry Row(uint id, uint rank, uint limit, ulong cost, uint blockTip = 0,
            bool passive = false, uint team = 1)
            => TableText.Describe(new SkillCatalogEntry
            {
                SkillTableId = id, IconKey = "UI/Skills/" + id, ClassId = 1, Passive = passive, TargetTeam = team, MaxTargets = 1,
                UnlockLevel = 1, MaxRank = 10, Rank = rank, RankLimit = limit, ManaPercent = 0.03,
                CooldownRounds = 0, NextRankCost = cost, UpgradeBlockTipId = blockTip,
            }, new SkillTable { Id = id, Name = "技能" + id, Description = "说明" });

        private static ListSkillsResponse Book(ulong balance, params SkillCatalogEntry[] rows)
        {
            var book = new ListSkillsResponse { SkillList = new PlayerSkillListComp(), ClassId = 1, PlayerLevel = 30, CurrencyBalance = balance };
            book.Catalog.AddRange(rows);
            return book;
        }

        private void LoadBook(ListSkillsResponse book)
        {
            _client.Refresh(SkillBookContext.Character());
            _net.Reply(book);
        }

        [Test]
        public void LoadoutSwitchRetriesKeepTheOriginalSchemeAndRequestId()
        {
            var book = Book(1000);
            book.Loadout = new SkillLoadoutSnapshot { StateVersion = 1, ActiveSchemeId = 1 };
            LoadBook(book);
            _client.SwitchLoadout(2);
            var original = (SwitchSkillLoadoutRequest)_net.LastRequest;
            _net.Fail("请求超时");

            bool? result = null;
            _client.SwitchLoadout(3, (ok, _) => result = ok);
            Assert.That(result, Is.False);
            Assert.That(_net.Calls.Count, Is.EqualTo(2));

            _client.SwitchLoadout(2);
            var retry = (SwitchSkillLoadoutRequest)_net.LastRequest;
            Assert.That(retry.SchemeId, Is.EqualTo(2u));
            Assert.That(retry.RequestId, Is.EqualTo(original.RequestId));
        }

        [Test]
        public void LoadoutSaveRetriesKeepSelectionsAndRefreshReconcilesTheExactRequest()
        {
            var book = Book(1000);
            book.Loadout = new SkillLoadoutSnapshot { StateVersion = 1, ActiveSchemeId = 1 };
            LoadBook(book);
            _client.SaveLoadout(1, 0, new uint[] { 12101 }, null, null);
            var original = (SaveSkillLoadoutRequest)_net.LastRequest;
            _net.Fail("请求超时");

            _client.SaveLoadout(1, 0, new uint[] { 12102 }, null, null);
            Assert.That(_net.Calls.Count, Is.EqualTo(2), "不同的装配正文不能重发旧请求");

            _client.Refresh(SkillBookContext.Character());
            book.Loadout.LastRequestId = original.RequestId;
            book.Loadout.StateVersion = 2;
            _net.Reply(book);
            _client.SaveLoadout(1, 0, new uint[] { 12102 }, null, null);
            var next = (SaveSkillLoadoutRequest)_net.LastRequest;
            Assert.That(next.RequestId, Is.Not.EqualTo(original.RequestId));
            Assert.That(next.StateVersion, Is.EqualTo(2u));
            Assert.That(next.PassiveSkillIds, Is.EqualTo(new uint[] { 12102 }));
        }

        [Test]
        public void UnifiedSaveForwardsNameAttributesAndResetFlagAndGuardsRetryPayload()
        {
            var book = Book(1000);
            book.Loadout = new SkillLoadoutSnapshot { StateVersion = 3, ActiveSchemeId = 1 };
            LoadBook(book);

            var args = new SkillLoadoutSaveArgs
            {
                SchemeId = 1,
                Name = "破军爆发",
                RoleTag = 1,
                PassiveSkillIds = new uint[] { 12101 },
                UpdateAttributeAllocation = true,
                AttributeAllocated = new Dictionary<uint, uint> { { 103, 40 }, { 101, 10 } },
                ResetAttributeIfNeeded = true,
            };
            _client.SaveLoadout(args);
            var req = (SaveSkillLoadoutRequest)_net.LastRequest;
            Assert.That(req.Name, Is.EqualTo("破军爆发"));
            Assert.That(req.UpdateAttributeAllocation, Is.True);
            Assert.That(req.ResetAttributeIfNeeded, Is.True);
            Assert.That(req.AttributeAllocated[103], Is.EqualTo(40u));
            Assert.That(req.AttributeAllocated[101], Is.EqualTo(10u));

            _net.Fail("请求超时");

            // 改了名称或加点后不得复用旧幂等请求
            bool? mismatchResult = null;
            _client.SaveLoadout(new SkillLoadoutSaveArgs
            {
                SchemeId = 1,
                Name = "改名了",
                RoleTag = 1,
                PassiveSkillIds = new uint[] { 12101 },
                UpdateAttributeAllocation = true,
                AttributeAllocated = new Dictionary<uint, uint> { { 103, 40 }, { 101, 10 } },
                ResetAttributeIfNeeded = true,
            }, (ok, _) => mismatchResult = ok);
            Assert.That(mismatchResult, Is.False);

            // 完全一致的参数重试复用同一个 RequestId
            _client.SaveLoadout(args);
            var retry = (SaveSkillLoadoutRequest)_net.LastRequest;
            Assert.That(retry.RequestId, Is.EqualTo(req.RequestId));
        }

        [Test]
        public void SwitchLoadoutSurfacesAttributeSyncNoticeWithoutFailingSwitch()
        {
            var book = Book(1000);
            book.Loadout = new SkillLoadoutSnapshot { StateVersion = 1, ActiveSchemeId = 1 };
            LoadBook(book);

            bool? okResult = null;
            string msgResult = null;
            _client.SwitchLoadout(2, false, (ok, msg) => { okResult = ok; msgResult = msg; });
            var req = (SwitchSkillLoadoutRequest)_net.LastRequest;
            Assert.That(req.SkipAttributeSync, Is.False);

            book.Loadout.ActiveSchemeId = 2;
            book.Loadout.StateVersion = 2;
            _net.Reply(new SwitchSkillLoadoutResponse
            {
                State = book,
                RequestId = req.RequestId,
                AttributeSyncNotice = "属性方案切换冷却中，已仅切换战法",
            });
            Assert.That(okResult, Is.True);
            Assert.That(msgResult, Does.Contain("属性方案切换冷却中"));
        }

        [Test]
        public void RentLoadoutSlotsUsesNonZeroIdempotentClientRequestIdAndReconcilesOnSuccess()
        {
            var book = Book(1000);
            book.Loadout = new SkillLoadoutSnapshot
            {
                StateVersion = 1,
                ActiveSchemeId = 1,
                UnlockedSchemes = 2,
                MaxSchemes = 7,
                DiamondBalance = 200,
            };
            LoadBook(book);

            _client.RentLoadoutSlots(2u, 1u, 60UL);
            Assert.That(_net.Calls[^1], Is.EqualTo(MessageIds.RentSkillLoadoutSlots));
            var original = (RentSkillLoadoutSlotsRequest)_net.LastRequest;
            Assert.That(original.ClientRequestId, Is.GreaterThan(0UL));
            Assert.That(original.TargetRentedSlots, Is.EqualTo(2u));
            Assert.That(original.AddPeriods, Is.EqualTo(1u));
            Assert.That(original.ExpectedCostDiamond, Is.EqualTo(60UL));

            // 超时后，不同参数禁止覆盖未确认请求
            _net.Fail("请求超时");
            bool? mismatchOk = null;
            _client.RentLoadoutSlots(3u, 1u, 90UL, (ok, _) => mismatchOk = ok);
            Assert.That(mismatchOk, Is.False);
            Assert.That(_net.Calls.Count, Is.EqualTo(2));

            // 同参数重试复用相同 ClientRequestId，服务端成功后刷新快照
            bool? okFlag = null;
            string okMsg = null;
            _client.RentLoadoutSlots(2u, 1u, 60UL, (ok, msg) => { okFlag = ok; okMsg = msg; });
            var retry = (RentSkillLoadoutSlotsRequest)_net.LastRequest;
            Assert.That(retry.ClientRequestId, Is.EqualTo(original.ClientRequestId));

            book.Loadout.StateVersion = 2;
            book.Loadout.UnlockedSchemes = 4;
            book.Loadout.RentedExtraSlots = 2;
            book.Loadout.DiamondBalance = 140;
            _net.Reply(new RentSkillLoadoutSlotsResponse
            {
                State = book,
                ClientRequestId = original.ClientRequestId,
                SpentDiamond = 60UL,
                RentedExtraSlots = 2u,
                RentExpiresAtSec = 999999UL,
            });
            Assert.That(okFlag, Is.True);
            Assert.That(okMsg, Does.Contain("60"));
            Assert.That(_client.State.Snapshot.Loadout.UnlockedSchemes, Is.EqualTo(4u));
            Assert.That(_client.State.Snapshot.Loadout.DiamondBalance, Is.EqualTo(140UL));
        }

        [Test]
        public void BattleLockPreservesReadableRanksAndBlocksUpgradeUntilBattleEnds()
        {
            _client.Dispose();
            bool battle = true;
            _client = new SkillBookClient(_net, _net, () => _connection, _ => null, () => battle);
            LoadBook(Book(100000, Row(10010, 2, 10, 1000)));
            var snapshot = _client.State.Snapshot;
            _client.Upgrade(SkillBookContext.Character(), 10010, 2, 1);
            Assert.That(_net.Calls, Is.EqualTo(new[] { MessageIds.ListSkills }));
            Assert.That(_client.State.Snapshot, Is.SameAs(snapshot));
            Assert.That(_client.State.Snapshot.Find(10010).Rank, Is.EqualTo(2));
            Assert.That(_client.State.IsBusy, Is.False);
            Assert.That(_client.State.IsReadOnly, Is.False, "同步的学习状态不能伪装成离线图鉴");
            battle = false;
            _client.Upgrade(SkillBookContext.Character(), 10010, 2, 1);
            Assert.That(_net.Calls[^1], Is.EqualTo(MessageIds.UpgradeSkill));
        }

        [Test]
        public void StartsDisconnectedUntilRefreshedInGame()
        {
            Assert.That(_client.State.IsConnected, Is.False, "默认断线:没拿到权威技能书之前不能修习");
            Assert.That(_client.State.Snapshot, Is.Null);
        }

        [Test]
        public void BattleCatalogPrefetchKeepsTheVisibleBookAndCachesRevivalRules()
        {
            LoadBook(Book(5000, Row(1101, 1, 10, 200)));
            var visible = _client.State;
            bool completed = false;
            _client.EnsureBattleCatalog(88, success => completed = success);
            var revive = Row(2101, 0, 10, 200, team: 2);
            revive.ClassId = 0;
            revive.AllowDeadTarget = true;
            var pet = Book(5000, revive);
            pet.PetId = 88;
            _net.Reply(pet);
            Assert.That(completed, Is.True);
            Assert.That(_client.State, Is.SameAs(visible));
            Assert.That(_client.FindBattlePresentation(2101).allowDeadTarget, Is.True);
            _net.Disconnect();
            Assert.That(_client.FindBattlePresentation(2101), Is.Null);
        }

        [Test]
        public void WrongPetResponseCannotReplaceTheSelectedBook()
        {
            _client.Refresh(SkillBookContext.Pet(88, "小白"));
            var wrong = Book(5000, Row(1101, 1, 10, 200));
            wrong.PetId = 99;
            _net.Reply(wrong);
            Assert.That(_client.State.Snapshot, Is.Null);
            Assert.That(_client.State.Error, Does.Contain("归属不匹配"));
        }

        [Test]
        public void RefreshSendsListSkillsAndReplacesTheWholeSnapshot()
        {
            _client.Refresh(SkillBookContext.Character());
            Assert.That(_net.Calls, Is.EqualTo(new[] { MessageIds.ListSkills }));
            Assert.That(_client.State.IsLoading, Is.True);

            _net.Reply(Book(5000, Row(1102, 0, 10, 200), Row(1101, 3, 10, 1610)));
            var state = _client.State;
            Assert.That(state.IsLoading, Is.False);
            Assert.That(state.IsConnected, Is.True);
            Assert.That(state.Error, Is.Null.Or.Empty);
            Assert.That(state.Snapshot.CurrencyBalance, Is.EqualTo(5000UL));
            Assert.That(state.Snapshot.PlayerLevel, Is.EqualTo(30u));
            Assert.That(state.Snapshot.Entries.ConvertAll(e => e.Id), Is.EqualTo(new List<uint> { 1101, 1102 }), "按 id 升序");
            var entry = state.Snapshot.Find(1101);
            Assert.That(entry.Rank, Is.EqualTo(3u));
            Assert.That(entry.NextRankCost, Is.EqualTo(1610UL));
            Assert.That(entry.Definition.IconResource, Is.EqualTo("UI/Skills/1101"));
            Assert.That(SkillBookViewState.CanUpgrade(state, entry), Is.True);
        }

        [Test]
        public void ServerBlockReasonBecomesLockedReasonText()
        {
            LoadBook(Book(10, Row(1102, 0, 10, 200, (uint)skill_error.KSkillGoldNotEnough)));
            var entry = _client.State.Snapshot.Find(1102);
            Assert.That(entry.LockedReason, Is.EqualTo(SkillBookMapper.DescribeTip((uint)skill_error.KSkillGoldNotEnough)));
            Assert.That(SkillBookViewState.CanUpgrade(_client.State, entry), Is.False);
        }

        [Test]
        public void UpgradeSendsTheExpectedRankTheUiSaw()
        {
            LoadBook(Book(100000, Row(1102, 2, 10, 1000)));
            _client.Upgrade(SkillBookContext.Character(), 1102, 2, 10);
            Assert.That(_net.Calls[^1], Is.EqualTo(MessageIds.UpgradeSkill));
            var request = (UpgradeSkillRequest)_net.LastRequest;
            Assert.That(request.SkillTableId, Is.EqualTo(1102u));
            Assert.That(request.ExpectedRank, Is.EqualTo(2u));
            Assert.That(request.Count, Is.EqualTo(10u));
            Assert.That(_client.State.IsBusy, Is.True);
        }

        [Test]
        public void SuccessfulUpgradeAdoptsTheServerBookAndReportsPartialStop()
        {
            LoadBook(Book(100000, Row(1102, 0, 2, 200)));
            _client.Upgrade(SkillBookContext.Character(), 1102, 0, 10);
            _net.Reply(new UpgradeSkillResponse
            {
                State = Book(99300, Row(1102, 2, 2, 1000, (uint)skill_error.KSkillLevelNotEnough)),
                UpgradedCount = 2,
                StopTipId = (uint)skill_error.KSkillLevelNotEnough,
            });
            var state = _client.State;
            Assert.That(state.IsBusy, Is.False);
            Assert.That(state.Error, Is.Null.Or.Empty);
            Assert.That(state.Snapshot.Find(1102).Rank, Is.EqualTo(2u), "等级来自回包,不在本地推算");
            Assert.That(state.Snapshot.CurrencyBalance, Is.EqualTo(99300UL));
            Assert.That(state.Message, Does.Contain("提升 2 重"));
            Assert.That(state.Message, Does.Contain(SkillBookMapper.DescribeTip((uint)skill_error.KSkillLevelNotEnough)));
        }

        [Test]
        public void RejectedUpgradeWithFreshBookKeepsUpgradingPossible()
        {
            LoadBook(Book(100000, Row(1102, 1, 10, 500)));
            _client.Upgrade(SkillBookContext.Character(), 1102, 1, 1);
            _net.Reply(new UpgradeSkillResponse
            {
                ErrorMessage = new TipInfoMessage { Id = (uint)skill_error.KSkillRankChanged },
                State = Book(99000, Row(1102, 3, 10, 1000)),
            });
            var state = _client.State;
            Assert.That(state.Error, Is.Null.Or.Empty, "拒绝也带了权威技能书:原因放 Message,不挡下一次修习");
            Assert.That(state.Message, Does.Contain(SkillBookMapper.DescribeTip((uint)skill_error.KSkillRankChanged)));
            Assert.That(state.Snapshot.Find(1102).Rank, Is.EqualTo(3u));
            Assert.That(SkillBookViewState.CanUpgrade(state, state.Snapshot.Find(1102)), Is.True);
        }

        [Test]
        public void TimeoutLeavesTheResultUnconfirmedUntilRefresh()
        {
            LoadBook(Book(100000, Row(1102, 1, 10, 500)));
            _client.Upgrade(SkillBookContext.Character(), 1102, 1, 1);
            _net.Fail("请求超时");
            var state = _client.State;
            Assert.That(state.IsBusy, Is.False, "失败后要清 busy");
            Assert.That(state.Error, Does.Contain("未确认"));
            Assert.That(state.Snapshot.Find(1102).Rank, Is.EqualTo(1u), "不猜成功,不补扣");
            Assert.That(SkillBookViewState.CanUpgrade(state, state.Snapshot.Find(1102)), Is.False, "Error 非空禁止修习");

            _client.Refresh(SkillBookContext.Character());
            _net.Reply(Book(99500, Row(1102, 2, 10, 1000)));
            Assert.That(_client.State.Error, Is.Null.Or.Empty, "成功刷新清掉旧错误");
            Assert.That(_client.State.Snapshot.Find(1102).Rank, Is.EqualTo(2u));
        }

        [Test]
        public void NotSentClearsBusyWithoutClaimingTheRequestReachedTheServer()
        {
            LoadBook(Book(100000, Row(1102, 1, 10, 500)));
            _client.Upgrade(SkillBookContext.Character(), 1102, 1, 1);
            _net.Fail(RpcStatus.NotSent("not ready"));
            Assert.That(_client.State.IsBusy, Is.False);
            Assert.That(_client.State.Error, Does.Contain("未发送"));
            Assert.That(_client.State.Snapshot.CurrencyBalance, Is.EqualTo(100000UL));
            Assert.That(_client.State.Snapshot.Find(1102).Rank, Is.EqualTo(1u));
        }

        [Test]
        public void EnvelopeTipIsReadFromTheStructuredRpcStatus()
        {
            _client.Refresh(SkillBookContext.Character());
            _net.Fail(RpcStatus.ServerTip((uint)skill_error.KSkillUpgradeBusy));
            Assert.That(_client.State.IsLoading, Is.False);
            Assert.That(_client.State.Error, Does.Contain(SkillBookMapper.DescribeTip((uint)skill_error.KSkillUpgradeBusy)));
        }

        [Test]
        public void OnlyOneRequestInFlight()
        {
            LoadBook(Book(100000, Row(1102, 1, 10, 500)));
            _client.Upgrade(SkillBookContext.Character(), 1102, 1, 1);
            _client.Upgrade(SkillBookContext.Character(), 1102, 1, 1);
            _client.Refresh(SkillBookContext.Character());
            Assert.That(_net.Calls.FindAll(id => id == MessageIds.UpgradeSkill).Count, Is.EqualTo(1));
            Assert.That(_net.Calls.FindAll(id => id == MessageIds.ListSkills).Count, Is.EqualTo(1), "只有最开始那次拉取");
        }

        [Test]
        public void InvalidCountIsNotSent()
        {
            LoadBook(Book(100000, Row(1102, 1, 10, 500)));
            _client.Upgrade(SkillBookContext.Character(), 1102, 1, 3);
            Assert.That(_net.Calls.FindAll(id => id == MessageIds.UpgradeSkill).Count, Is.Zero);
            Assert.That(_client.State.Message, Is.EqualTo(SkillBookClient.InvalidCountMessage));
        }

        [Test]
        public void ReplyFromAPreviousConnectionIsDropped()
        {
            _client.Refresh(SkillBookContext.Character());
            _connection = new object();  // 连接被替换(重定向 / 重连)
            _net.Reply(Book(5000, Row(1101, 1, 10, 410)));
            Assert.That(_client.State.Snapshot, Is.Null, "旧连接上的回包不能覆盖新会话");
        }

        [Test]
        public void ReplyAfterSwitchingPlayerIsDropped()
        {
            LoadBook(Book(100000, Row(1102, 1, 10, 500)));
            _client.Upgrade(SkillBookContext.Character(), 1102, 1, 1);
            _net.PlayerId = 2;  // 换号
            _net.Reply(new UpgradeSkillResponse { UpgradedCount = 1, State = Book(99500, Row(1102, 2, 10, 1000)) });
            Assert.That(_client.State.Snapshot, Is.Null, "上一个号的修习回包不能落到新号上");
            Assert.That(_client.State.IsBusy, Is.False);
        }

        [Test]
        public void DisconnectClearsTheAuthoritativeSnapshot()
        {
            LoadBook(Book(100000, Row(1102, 1, 10, 500)));
            _net.Disconnect();
            Assert.That(_client.State.Snapshot, Is.Null);
            Assert.That(_client.State.IsConnected, Is.False);
            Assert.That(_client.State.Message, Is.EqualTo(SkillBookClient.DisconnectedMessage));
        }

        [Test]
        public void RefreshWhileNotInGameDoesNotSend()
        {
            _net.IsReady = false;
            _client.Refresh(SkillBookContext.Character());
            Assert.That(_net.Calls, Is.Empty);
            Assert.That(_client.State.Message, Is.EqualTo(SkillBookClient.NotInGameMessage));
        }

        [Test]
        public void PetContextLoadsAndUpgradesTheOwnedInstance()
        {
            var pet = SkillBookContext.Pet(88, "小白");
            _client.Refresh(pet);
            Assert.That(((ListSkillsRequest)_net.LastRequest).PetId, Is.EqualTo(88UL));
            var book = Book(5000, Row(1101, 0, 10, 200));
            book.PetId = 88;
            _net.Reply(book);
            var state = _client.State;
            Assert.That(pet.Matches(state.Context), Is.True);
            Assert.That(state.IsReadOnly, Is.False);
            Assert.That(state.Snapshot.Find(1101).Rank, Is.Zero);

            _client.Upgrade(pet, 1101, 0, 1);
            Assert.That(((UpgradeSkillRequest)_net.LastRequest).PetId, Is.EqualTo(88UL));
            book.Catalog[0].Rank = 1;
            _net.Reply(new UpgradeSkillResponse { State = book, UpgradedCount = 1 });
            Assert.That(_client.State.Snapshot.Find(1101).Rank, Is.EqualTo(1));
        }

        [Test]
        public void UpgradeReplyAfterSwitchingToPetDoesNotOverwriteThePetView()
        {
            LoadBook(Book(100000, Row(1102, 1, 10, 500)));
            _client.Upgrade(SkillBookContext.Character(), 1102, 1, 1);
            var replyCharacter = _net.ReplyHandler;
            var pet = SkillBookContext.Pet(88, "小白");
            _client.Refresh(pet);
            replyCharacter(new UpgradeSkillResponse { UpgradedCount = 1, State = Book(99500, Row(1102, 2, 10, 1000)) });
            Assert.That(pet.Matches(_client.State.Context), Is.True);

            _client.Refresh(SkillBookContext.Character());  // 回到角色页重新拉取
            Assert.That(_net.Calls[^1], Is.EqualTo(MessageIds.ListSkills));
        }

        [Test]
        public void ServerTipOnRefreshIsAnErrorThatStillAllowsRefresh()
        {
            _client.Refresh(SkillBookContext.Character());
            _net.Reply(new ListSkillsResponse { ErrorMessage = new TipInfoMessage { Id = (uint)common_error.KServiceUnavailable } });
            Assert.That(_client.State.Error, Does.Contain(SkillBookMapper.DescribeTip((uint)common_error.KServiceUnavailable)));
            Assert.That(_client.State.IsLoading, Is.False);
            _client.Refresh(SkillBookContext.Character());
            Assert.That(_net.Calls.Count, Is.EqualTo(2));
        }

        [Test]
        public void EmptyCatalogIsShownAsSuch()
        {
            LoadBook(Book(0));
            Assert.That(_client.State.Snapshot.Entries, Is.Empty);
            Assert.That(_client.State.Message, Is.EqualTo(SkillBookClient.EmptyCatalogMessage));
        }

        [Test]
        public void ChangedFiresForEveryStateTransition()
        {
            int before = _changes;
            LoadBook(Book(5000, Row(1101, 1, 10, 410)));
            Assert.That(_changes - before, Is.GreaterThanOrEqualTo(2), "loading 与回包各通知一次");
        }
    }

    internal sealed class SkillFakeTransport : IBattleTransport, IRpcChannel
    {
        public ulong PlayerId { get; set; } = 1;
        public bool IsReady { get; set; } = true;
        public event Action Disconnected;
        public List<uint> Calls { get; } = new();
        public IMessage LastRequest;
        private Action<IMessage> _pending;
        public Action<IMessage> ReplyHandler => _pending;
        private Action<RpcStatus> _error;
        public void Reply(IMessage response) => _pending(response);
        public void Fail(string error) => Fail(RpcStatus.Timeout(error));
        public void Fail(RpcStatus status) => _error(status);
        public void Disconnect() { IsReady = false; Disconnected?.Invoke(); }
        public void RegisterNotify(uint id, Action<MessageContent> action) { }
        public void SendOneWay(uint id, IMessage request) { }
        public void Call<T>(uint id, IMessage request, MessageParser<T> parser, Action<T> success, Action<string> error)
            where T : IMessage<T>
            => throw new InvalidOperationException("技能书必须走类型化 RPC");
        public void CallMethod<T>(uint id, IMessage request, MessageParser<T> parser, RpcDone<T> done)
            where T : IMessage<T>
        {
            Calls.Add(id);
            LastRequest = request;
            _pending = message => done(RpcStatus.Ok, (T)message);
            _error = status => done(status, default);
        }
    }
}
