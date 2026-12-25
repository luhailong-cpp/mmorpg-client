using System;
using System.Collections.Generic;
using System.IO;
using Google.Protobuf;
using MmorpgClient.Game.Appearance;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.RewardedAd;
using MmorpgClient.Net;
using MmorpgClient.Table;
using NUnit.Framework;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Role
{
    public sealed class AppearanceClientTests
    {
        // 服务端只发配置表行 ID；测试要的展示文字写进客户端配置表，每个用例结束还原。
        private static readonly TableRowOverlay TableText = new TableRowOverlay();

        [TearDown]
        public void RestoreTableText() => TableText.Restore();

        private sealed class FakeTransport : IBattleTransport
        {
            public ulong PlayerId { get; set; } = 9001;
            public bool IsReady { get; set; } = true;
            public event Action Disconnected;

            public readonly List<(uint msgId, IMessage req)> Calls = new();
            private readonly Dictionary<uint, Action<MessageContent>> _notifies = new();
            private readonly Queue<Action> _pending = new();
            public Func<uint, IMessage, (IMessage resp, string err)> Responder;

            public void RegisterNotify(uint messageId, Action<MessageContent> handler) => _notifies[messageId] = handler;

            public void Call<TResp>(uint messageId, IMessage request, MessageParser<TResp> parser,
                Action<TResp> onResponse, Action<string> onError) where TResp : IMessage<TResp>
            {
                Calls.Add((messageId, request));
                var (resp, err) = Responder(messageId, request);
                if (err != null) _pending.Enqueue(() => onError(err));
                else _pending.Enqueue(() => onResponse((TResp)resp));
            }

            public void SendOneWay(uint messageId, IMessage request) { }

            public void Flush()
            {
                while (_pending.Count > 0) _pending.Dequeue().Invoke();
            }

            public void EmitNotify(uint messageId, IMessage payload)
            {
                if (_notifies.TryGetValue(messageId, out var handler))
                    handler(new MessageContent { MessageId = messageId, SerializedMessage = payload.ToByteString() });
            }

            public void TriggerDisconnect()
            {
                IsReady = false;
                Disconnected?.Invoke();
            }
        }

        private static readonly AppearanceMessageIds Ids = new AppearanceMessageIds(442, 443, 444, 445, 447);

        [TestCase(true)]
        [TestCase(false)]
        public void Client_RejectsOldRoleResponseBeforeTheNextTick(bool changeConnection)
        {
            var net = new FakeTransport();
            object connection = new object();
            net.Responder = (_, _) => (new GetAppearanceInfoResponse
            {
                Info = new PlayerAppearanceInfo { PermanentAppearanceId = "old-role", ActiveAppearanceId = "old-role" }
            }, null);
            using var client = new AppearanceClient(net, () => connection, () => 10f, Ids);
            client.RequestInfo(force: true);

            // 刻意不调用 Tick：收包回调本身必须先检查连接和角色代次。
            if (changeConnection) connection = new object();
            else net.PlayerId = ulong.MaxValue - 5;
            net.Flush();

            Assert.That(client.Info, Is.Null, "旧角色回包不得重新填入当前快照");
            Assert.That(client.InfoPending, Is.False);
        }

        [Test]
        public void Client_RejectsQueuedStateNotifyAfterDisconnect()
        {
            var net = new FakeTransport();
            using var client = new AppearanceClient(net, () => net, () => 10f, Ids);
            net.TriggerDisconnect();
            net.EmitNotify(Ids.NotifyState, new AppearanceStateNotify
            {
                Info = new PlayerAppearanceInfo { PermanentAppearanceId = "old-role", ActiveAppearanceId = "old-role" }
            });

            Assert.That(client.Info, Is.Null, "断线后迟到推送不得恢复旧角色快照");
            Assert.That(client.Ready, Is.False);
        }

        [Test]
        public void Models_BitStoragePriceCountdownAndTipsMatchServerContract()
        {
            // bit 0 (byte 0 bit 0) 与 bit 10 (byte 1 bit 2)
            byte[] bits = { 0x01, 0x04 };
            Assert.That(AppearanceModels.IsBitSet(bits, 0), Is.True);
            Assert.That(AppearanceModels.IsBitSet(bits, 1), Is.False);
            Assert.That(AppearanceModels.IsBitSet(bits, 10), Is.True);
            Assert.That(AppearanceModels.IsBitSet(bits, 11), Is.False);
            Assert.That(AppearanceModels.IsBitSet(bits, 99), Is.False);
            Assert.That(AppearanceModels.IsBitSet(null, 0), Is.False);

            Assert.That(AppearanceModels.FormatPriceYuan(1000), Is.EqualTo("10元"));
            Assert.That(AppearanceModels.FormatPriceYuan(1050), Is.EqualTo("10.50元"));
            Assert.That(AppearanceModels.FormatTrialCountdown(3600), Is.EqualTo("1小时00分00秒"));
            Assert.That(AppearanceModels.FormatTrialCountdown(3572), Is.EqualTo("59分32秒"));
            Assert.That(AppearanceModels.FormatTrialCountdown(0), Is.EqualTo("已到期"));

            Assert.That(AppearanceModels.DescribeTip((uint)appearance_error.KAppearanceNoCard), Does.Contain("10元"));
            Assert.That(AppearanceModels.DescribeTip((uint)appearance_error.KAppearanceTrialAlreadyUsed), Does.Contain("限试用 1 次"));
            Assert.That(AppearanceModels.DescribeTip((uint)appearance_error.KAppearanceInvalid), Does.Contain("不存在"));
            Assert.That(AppearanceModels.DescribeTip((uint)appearance_error.KAppearanceNotCardUnlockable), Does.Contain("专属玩法"));
            Assert.That(AppearanceModels.DescribeTip((uint)appearance_error.KAppearanceAlreadyOwned), Does.Contain("免费切换"));
            Assert.That(AppearanceModels.DescribeTip((uint)appearance_error.KAppearanceNotOwned), Does.Contain("尚未拥有"));
        }

        [Test]
        public void Client_FreeSwitchSetsExpectFreeSwitchFlagAndRefreshesOnNotOwnedTip()
        {
            var net = new FakeTransport();
            float now = 50f;
            var conn = new object();
            net.Responder = (msgId, req) =>
            {
                if (msgId == Ids.Switch)
                {
                    var sw = (SwitchAppearanceRequest)req;
                    if (sw.AppearanceId == "02_fire_talisman_boy")
                    {
                        return (new SwitchAppearanceResponse
                        {
                            ErrorMessage = new TipInfoMessage { Id = (uint)appearance_error.KAppearanceNotOwned }
                        }, null);
                    }
                    return (new SwitchAppearanceResponse
                    {
                        ErrorMessage = new TipInfoMessage { Id = 0 },
                        Info = new PlayerAppearanceInfo
                        {
                            PermanentAppearanceId = sw.AppearanceId,
                            ActiveAppearanceId = sw.AppearanceId,
                            OwnedCardCount = 0,
                            ServerNow = 1000,
                        }
                    }, null);
                }
                return (new GetAppearanceInfoResponse
                {
                    Info = new PlayerAppearanceInfo { PermanentAppearanceId = "00_reference_topright_boy", ActiveAppearanceId = "00_reference_topright_boy" }
                }, null);
            };

            using var client = new AppearanceClient(net, () => conn, () => now, Ids);
            Assert.That(client.SwitchAppearance("01_ice_sword_girl", expectFreeSwitch: true), Is.True);
            net.Flush();
            var freeReq = (SwitchAppearanceRequest)net.Calls[0].req;
            Assert.That(freeReq.ExpectFreeSwitch, Is.True);
            Assert.That(client.Status, Is.EqualTo(AppearanceClient.FreeSwitchedMessage));

            now += 2f;
            Assert.That(client.SwitchAppearance("02_fire_talisman_boy", expectFreeSwitch: true), Is.True);
            net.Flush();
            Assert.That(client.StatusIsError, Is.True);
            Assert.That(client.Status, Does.Contain("尚未拥有"));
            Assert.That(net.Calls.Count, Is.EqualTo(3), "收到 KAppearanceNotOwned 应强制刷新面板状态");
            Assert.That(net.Calls[2].msgId, Is.EqualTo(Ids.Get));
        }

        [Test]
        public void Client_SwitchRetriesOnceWithSameIdempotencyKeyOnTimeout()
        {
            var net = new FakeTransport();
            float now = 10f;
            var conn = new object();
            int switchAttempts = 0;
            net.Responder = (msgId, req) =>
            {
                if (msgId == Ids.Switch)
                {
                    switchAttempts++;
                    if (switchAttempts == 1) return (null, OutstandingCalls.TimeoutDetail);
                    return (new SwitchAppearanceResponse
                    {
                        ErrorMessage = new TipInfoMessage { Id = 0 },
                        Replayed = true,
                        Info = new PlayerAppearanceInfo
                        {
                            PermanentAppearanceId = "01_ice_sword_girl",
                            ActiveAppearanceId = "01_ice_sword_girl",
                            OwnedCardCount = 0,
                            ServerNow = 1000,
                        }
                    }, null);
                }
                return (new GetAppearanceInfoResponse(), null);
            };

            using var client = new AppearanceClient(net, () => conn, () => now, Ids);
            Assert.That(client.SwitchAppearance("01_ice_sword_girl"), Is.True);
            net.Flush();

            Assert.That(switchAttempts, Is.EqualTo(2));
            var firstReq = (SwitchAppearanceRequest)net.Calls[0].req;
            var secondReq = (SwitchAppearanceRequest)net.Calls[1].req;
            Assert.That(firstReq.ClientRequestId, Is.Not.EqualTo(0ul));
            Assert.That(secondReq.ClientRequestId, Is.EqualTo(firstReq.ClientRequestId), "超时重发必须携带同一幂等键");
            Assert.That(client.Info.PermanentAppearanceId, Is.EqualTo("01_ice_sword_girl"));
            Assert.That(client.RequiresReconnect, Is.False);
        }

        [Test]
        public void Client_TrialCountdownAndExpiredServerPushRaiseNotice()
        {
            var net = new FakeTransport();
            float now = 100f;
            var conn = new object();
            net.Responder = (msgId, req) =>
            {
                if (msgId == Ids.StartTrial)
                {
                    return (new StartAppearanceTrialResponse
                    {
                        ErrorMessage = new TipInfoMessage { Id = 0 },
                        Info = new PlayerAppearanceInfo
                        {
                            PermanentAppearanceId = "00_reference_topright_boy",
                            ActiveAppearanceId = "02_fire_talisman_boy",
                            TrialAppearanceId = "02_fire_talisman_boy",
                            TrialExpiresAt = 4600,
                            ServerNow = 1000,
                            TrialUsedBits = ByteString.CopyFrom(new byte[] { 0x01 }),
                        }
                    }, null);
                }
                return (new GetAppearanceInfoResponse(), null);
            };

            string notice = null;
            using var client = new AppearanceClient(net, () => conn, () => now, Ids);
            client.Notice += msg => notice = msg;

            Assert.That(client.StartTrial("02_fire_talisman_boy"), Is.True);
            net.Flush();
            Assert.That(client.HasActiveTrial, Is.True);
            Assert.That(client.TrialRemainingSeconds, Is.EqualTo(3600ul));
            now += 120f;
            Assert.That(client.TrialRemainingSeconds, Is.EqualTo(3480ul));

            net.EmitNotify(Ids.NotifyState, new AppearanceStateNotify
            {
                TrialExpired = true,
                Info = new PlayerAppearanceInfo
                {
                    PermanentAppearanceId = "00_reference_topright_boy",
                    ActiveAppearanceId = "00_reference_topright_boy",
                    ServerNow = 4600,
                    TrialUsedBits = ByteString.CopyFrom(new byte[] { 0x01 }),
                }
            });
            Assert.That(client.HasActiveTrial, Is.False);
            Assert.That(notice, Is.EqualTo(AppearanceModels.TrialExpiredText));
        }

        [Test]
        public void BiographyCatalog_MatchesAllNineActiveRawIdsHotReloadSafeAndRejectsAliases()
        {
            byte[] prevBytes = CharacterAppearanceTableManager.Instance.Container.ToByteArray();
            try
            {
                string pbPath = Path.Combine(Application.streamingAssetsPath, "Tables",
                    CharacterAppearanceTableManager.BinaryFileName);
                Assert.That(File.Exists(pbPath), Is.True, "正式导出的 characterappearance.pb 应存在");
                byte[] realBytes = File.ReadAllBytes(pbPath);
                CharacterAppearanceTableManager.Instance.LoadFromBytes(realBytes);

                // 9 原有启用意象 + 32 名著纯Q 2D骨骼角色（16 基础 + 16 春节）+ 200 仙灵名著八方向角色 = 241
                Assert.That(AppearanceBiographyCatalog.All.Count, Is.EqualTo(241));
                foreach (string classicId in MmorpgClient.World.Qdao2DSkeletalRigCatalog.PureSkeletalCharacterIds)
                {
                    Assert.That(AppearanceBiographyCatalog.TryGetByRawAppearanceId(classicId, out var cBio), Is.True,
                        $"名著纯Q 2D骨骼角色应命中人物志：{classicId}");
                    Assert.That(cBio.ArchiveName, Is.Not.Empty, $"{classicId} ArchiveName");
                    Assert.That(cBio.StoryTitle, Is.Not.Empty, $"{classicId} StoryTitle");
                    Assert.That(cBio.StoryBody, Is.Not.Empty, $"{classicId} StoryBody");
                }
                foreach (string style7Id in MmorpgClient.World.Qdao2DSkeletalRigCatalog.Style7XianlingCharacterIds)
                {
                    Assert.That(AppearanceBiographyCatalog.TryGetByRawAppearanceId(style7Id, out var s7Bio), Is.True,
                        $"仙灵名著八方向角色应命中人物志：{style7Id}");
                    Assert.That(s7Bio.ArchiveName, Is.Not.Empty, $"{style7Id} ArchiveName");
                    Assert.That(s7Bio.StoryTitle, Is.Not.Empty, $"{style7Id} StoryTitle");
                    Assert.That(s7Bio.StoryBody, Is.Not.Empty, $"{style7Id} StoryBody");
                }

                var expectedNine = new[]
                {
                    ("00_reference_topright_boy", "陆照禾", "阿禾", "第四只碗", "回来带葱"),
                    ("01_ice_sword_girl", "霜见雪", "", "霜阶扫雪", "别把青石烤裂"),
                    ("02_fire_talisman_boy", "许炽", "小炽", "焦边朱砂", "糖栗子"),
                    ("03_lotus_healer_girl", "苏青莲", "", "药包双结", "心就先安了一半"),
                    ("05_celestial_musician_girl", "林知音", "", "廊下试弦", "灰雀"),
                    ("09_bamboo_archer_girl", "桑听雨", "", "没有画的那一页", "替我空一页吧"),
                    ("10_crimson_spear_girl", "祝停云", "", "纸也赢过一回", "今天纸赢了"),
                    ("15_water_dragon_scholar_boy", "沈澄", "", "半盏未凉", "茶凉了"),
                    ("20_star_formation_master_girl", "星璇", "", "十八星印", "十八枚战法印"),
                };
                foreach (var (rawId, archiveName, nickname, storyTitle, bodySnippet) in expectedNine)
                {
                    Assert.That(AppearanceBiographyCatalog.TryGetByRawAppearanceId(rawId, out var bio), Is.True, $"应命中：{rawId}");
                    Assert.That(bio.ArchiveName, Is.EqualTo(archiveName));
                    Assert.That(bio.Nickname, Is.EqualTo(nickname));
                    Assert.That(bio.StoryTitle, Is.EqualTo(storyTitle));
                    Assert.That(bio.StoryBody, Does.Contain(bodySnippet));
                    Assert.That(bio.BackgroundSummary, Does.Not.Contain("闻砚生"));
                    Assert.That(bio.StoryBody, Does.Not.Contain("闻砚生"));
                }
                Assert.That(AppearanceBiographyCatalog.TryGetByRawAppearanceId("00_reference_topright_boy", out var ahe), Is.True);
                Assert.That(ahe.DisplayArchiveName, Is.EqualTo("陆照禾（阿禾）"));
                Assert.That(AppearanceBiographyCatalog.TryGetByRawAppearanceId("10_crimson_spear_girl", out var tingyun), Is.True);
                Assert.That(tingyun.StoryBody, Does.Contain("沈澄"));

                // 已删除与未配置形象不得命中人物志
                string[] otherIds =
                {
                    "99_no_biography_probe", "30_han_xiangzi",
                    "04_mountain_guardian_boy", "08_alchemy_prodigy_boy", "17_ghost_script_calligrapher_boy"
                };
                foreach (string id in otherIds)
                    Assert.That(AppearanceBiographyCatalog.TryGetByRawAppearanceId(id, out _), Is.False, $"无档案或已删除形象不应命中：{id}");

                // 历史视觉替代 ID 严禁获得任何人物志
                string[] retiredVisualAliases =
                {
                    "QdaoHeadbandBoy", "12_iron_saber_flat_top_boy", "18_desert_sun_monk_girl",
                    "22_lidazui_hair_waiter_saber_boy", "25_lion_drum_guard", "26_osmanthus_healer"
                };
                foreach (string alias in retiredVisualAliases)
                    Assert.That(AppearanceBiographyCatalog.TryGetByRawAppearanceId(alias, out _), Is.False, $"历史视觉替代 ID 不得命中传记：{alias}");

                // 热更契约：加载空人物志的新表快照时，立刻以表快照为准，不回退到旧硬编码文案
                var reloaded = new CharacterAppearanceTableData();
                reloaded.Data.Add(new CharacterAppearanceTable
                {
                    Id = 2,
                    AppearanceId = "00_reference_topright_boy",
                    Name = "金发带Q道童",
                    Enabled = 1,
                });
                CharacterAppearanceTableManager.Instance.LoadFromBytes(reloaded.ToByteArray());
                Assert.That(AppearanceBiographyCatalog.TryGetByRawAppearanceId("00_reference_topright_boy", out _), Is.False);
                Assert.That(AppearanceBiographyCatalog.All.Count, Is.EqualTo(0));
            }
            finally
            {
                CharacterAppearanceTableManager.Instance.LoadFromBytes(prevBytes);
            }
        }

        [Test]
        public void PanelState_SkipFinishAndRereadPreserveSelectionAndListScroll()
        {
            var state = new AppearancePanelState();
            string[] ids =
            {
                "05_celestial_musician_girl", "00_reference_topright_boy", "01_ice_sword_girl",
                "09_bamboo_archer_girl", "10_crimson_spear_girl", "15_water_dragon_scholar_boy"
            };
            state.SyncAvailableAppearances(ids, "05_celestial_musician_girl", "05_celestial_musician_girl");
            state.SelectAppearance("10_crimson_spear_girl", 0.37f);

            Assert.That(state.OpenStory(0.37f), Is.True);
            Assert.That(state.IsStoryOpen, Is.True);
            Assert.That(state.TryGetReadingBiography(out var bio), Is.True);
            Assert.That(bio.StoryTitle, Is.EqualTo("纸也赢过一回"));

            // 跳过后仍选中原人物，列表位置不变
            Assert.That(state.CloseStory(AppearanceStoryCloseReason.Skip), Is.True);
            Assert.That(state.IsStoryOpen, Is.False);
            Assert.That(state.SelectedAppearanceId, Is.EqualTo("10_crimson_spear_girl"));
            Assert.That(state.SavedListScrollNormalized, Is.EqualTo(0.37f).Within(0.0001f));

            // 可再次打开重读，读完返回仍保留原选中与列表位置
            Assert.That(state.OpenStory(0.37f), Is.True);
            Assert.That(state.StoryOpenCount, Is.EqualTo(2));
            Assert.That(state.CloseStory(AppearanceStoryCloseReason.Finished), Is.True);
            Assert.That(state.SelectedAppearanceId, Is.EqualTo("10_crimson_spear_girl"));
            Assert.That(state.SavedListScrollNormalized, Is.EqualTo(0.37f).Within(0.0001f));
        }

        [Test]
        public void PanelState_SwitchClickThenStoryThenReturnThenSwitchNeverMischargesOrCallsRpc()
        {
            var net = new FakeTransport();
            float now = 10f;
            var conn = new object();
            net.Responder = (_, _) => (new GetAppearanceInfoResponse(), null);
            using var client = new AppearanceClient(net, () => conn, () => now, Ids);

            var state = new AppearancePanelState();
            string[] ids = { "05_celestial_musician_girl", "00_reference_topright_boy" };
            state.SyncAvailableAppearances(ids, "05_celestial_musician_girl", "05_celestial_musician_girl");
            state.SelectAppearance("00_reference_topright_boy", 0.72f);

            // 1. 先点旧“切换”一次（同时检验弹窗确认态与遗留武装态）
            state.ArmLegacySwitchConfirmation("00_reference_topright_boy", 10f);
            var firstIntent = state.RequestSwitch("00_reference_topright_boy", "05_celestial_musician_girl", 2, 1);
            Assert.That(firstIntent, Is.EqualTo(AppearanceSwitchIntentOutcome.OpenedSwitchConfirm));
            Assert.That(state.HasPendingSwitchConfirmation, Is.True);
            Assert.That(net.Calls.Count, Is.EqualTo(0), "首次点击切换绝不能直接扣卡发包");

            // 2. 打开故事阅读层，必须清除未提交的旧扣卡确认
            Assert.That(state.OpenStory(0.72f), Is.True);
            Assert.That(state.IsStoryOpen, Is.True);
            Assert.That(state.HasPendingSwitchConfirmation, Is.False);
            Assert.That(state.TryConsumePendingSwitchConfirm(out _), Is.False);
            // 阅读中尝试触发切换必须被隔离忽略
            Assert.That(state.RequestSwitch("00_reference_topright_boy", "05_celestial_musician_girl", 2, 1),
                Is.EqualTo(AppearanceSwitchIntentOutcome.Ignored));

            // 3. 返回详情后，首次再点“切换”必须重新进入确认，绝不直接扣卡
            Assert.That(state.CloseStory(AppearanceStoryCloseReason.Back), Is.True);
            Assert.That(state.HasPendingSwitchConfirmation, Is.False);
            Assert.That(state.SelectedAppearanceId, Is.EqualTo("00_reference_topright_boy"));
            Assert.That(state.SavedListScrollNormalized, Is.EqualTo(0.72f).Within(0.0001f));

            var secondIntent = state.RequestSwitch("00_reference_topright_boy", "05_celestial_musician_girl", 2, 1);
            Assert.That(secondIntent, Is.EqualTo(AppearanceSwitchIntentOutcome.OpenedSwitchConfirm));
            Assert.That(net.Calls.Count, Is.EqualTo(0), "阅读与返回后再次点切换只重进确认，零资产/试用/换形象请求");
        }

        [Test]
        public void PanelState_NoBiographyLeavesNoResidualAndInvalidatedEntryOrDisconnectClosesStory()
        {
            var state = new AppearancePanelState();
            const string noBioId = "99_no_biography_probe";
            string[] ids = { "05_celestial_musician_girl", "09_bamboo_archer_girl", noBioId };
            state.SyncAvailableAppearances(ids, "05_celestial_musician_girl", "05_celestial_musician_girl");

            // 先选有档案的桑听雨，再切到无档案探针条目：不得残留旧正文
            state.SelectAppearance("09_bamboo_archer_girl", 0.5f);
            Assert.That(state.TryGetSelectedBiography(out var bio), Is.True);
            Assert.That(bio.ArchiveName, Is.EqualTo("桑听雨"));

            state.SelectAppearance(noBioId, 0.5f);
            Assert.That(state.TryGetSelectedBiography(out _), Is.False);
            Assert.That(state.OpenStory(0.5f), Is.False);
            Assert.That(state.IsStoryOpen, Is.False);

            // 打开桑听雨故事后若条目从列表失效，立刻关闭阅读层
            state.SelectAppearance("09_bamboo_archer_girl", 0.5f);
            Assert.That(state.OpenStory(0.5f), Is.True);
            state.SyncAvailableAppearances(new[] { "05_celestial_musician_girl", noBioId },
                "05_celestial_musician_girl", "05_celestial_musician_girl");
            Assert.That(state.IsStoryOpen, Is.False);
            Assert.That(state.TryGetReadingBiography(out _), Is.False);

            // 背包 0 张卡点击未拥有可兑换形象 -> 仅弹缺卡商城引导，不触发确认提交
            var noCardOutcome = state.RequestSwitch(noBioId, "05_celestial_musician_girl", 0, 1, targetOwned: false, targetCardUnlockable: true);
            Assert.That(noCardOutcome, Is.EqualTo(AppearanceSwitchIntentOutcome.OpenedNoCardGuide));
            Assert.That(state.IsNoCardGuideOpen, Is.True);
            Assert.That(state.TryConsumePendingSwitchConfirm(out _), Is.False);

            // 已拥有非当前形象 -> 0 卡直接免费切换，不弹确认/缺卡框
            var freeOutcome = state.RequestSwitch(noBioId, "05_celestial_musician_girl", 0, 1, targetOwned: true, targetCardUnlockable: false);
            Assert.That(freeOutcome, Is.EqualTo(AppearanceSwitchIntentOutcome.ReadyForFreeSwitch));
            Assert.That(state.HasOverlay, Is.False);

            // 未拥有且非卡兑换（玩法专属）-> 拒绝扣卡，不弹确认/缺卡框
            var lockedOutcome = state.RequestSwitch(noBioId, "05_celestial_musician_girl", 5, 1, targetOwned: false, targetCardUnlockable: false);
            Assert.That(lockedOutcome, Is.EqualTo(AppearanceSwitchIntentOutcome.LockedExclusive));
            Assert.That(state.HasOverlay, Is.False);

            // 断线/关闭重置清空全部弹层
            state.ResetForCloseOrDisconnect();
            Assert.That(state.HasOverlay, Is.False);
            Assert.That(state.HasPendingSwitchConfirmation, Is.False);
        }

        [Test]
        public void SeriesModelsAndPanelState_FilterAndGateEpilogueByAuthoritativeCompletion()
        {
            var info = new PlayerAppearanceInfo
            {
                PermanentAppearanceId = "00_reference_topright_boy",
                ActiveAppearanceId = "00_reference_topright_boy",
                Appearances =
                {
                    new CharacterAppearanceEntry { ConfigId = 2, AppearanceId = "00_reference_topright_boy", Owned = true, SeriesId = 1 },
                    new CharacterAppearanceEntry { ConfigId = 8, AppearanceId = "09_bamboo_archer_girl", Owned = true, SeriesId = 1 },
                    new CharacterAppearanceEntry { ConfigId = 9, AppearanceId = "10_crimson_spear_girl", Owned = true, SeriesId = 1 },
                    new CharacterAppearanceEntry { ConfigId = 3, AppearanceId = "01_ice_sword_girl", Owned = false, SeriesId = 2 },
                },
                SeriesProgress =
                {
                    TableText.Describe(new CharacterAppearanceSeriesProgress
                    {
                        SeriesId = 1, SeriesKey = "lantern_courtyard",
                        OwnedCount = 3, TotalCount = 3, Completed = true
                    }, new AppearanceSeriesTable { Id = 1, Name = "留灯院旧友", CompletionBadgeName = "留灯同袍", EpilogueTitle = "灯下三碗面" }),
                    TableText.Describe(new CharacterAppearanceSeriesProgress
                    {
                        SeriesId = 2, SeriesKey = "elemental_blades",
                        OwnedCount = 0, TotalCount = 3, Completed = false
                    }, new AppearanceSeriesTable { Id = 2, Name = "水火冰锋", CompletionBadgeName = "三灵同契", EpilogueTitle = "霜火沧澜试" })
                }
            };

            Assert.That(AppearanceSeriesModels.FilterBySeries(info, 0).Count, Is.EqualTo(4));
            Assert.That(AppearanceSeriesModels.FilterBySeries(info, 1).Count, Is.EqualTo(3));
            Assert.That(AppearanceSeriesModels.CountCompletedSeries(info), Is.EqualTo(1));
            Assert.That(AppearanceSeriesModels.TryGetUnlockedEpilogue(info, 2, _ => "正文", out _), Is.False);
            Assert.That(AppearanceSeriesModels.TryGetUnlockedEpilogue(info, 1, _ => "灯下三碗面正文", out var epilogue), Is.True);
            Assert.That(epilogue.BadgeName, Is.EqualTo("留灯同袍"));
            Assert.That(epilogue.EpilogueBody, Is.EqualTo("灯下三碗面正文"));

            var state = new AppearancePanelState();
            state.SyncAvailableAppearances(new[] { "00_reference_topright_boy", "10_crimson_spear_girl" },
                "00_reference_topright_boy", "00_reference_topright_boy");
            state.SelectSeries(1, 0.4f);
            Assert.That(state.SelectedSeriesId, Is.EqualTo(1u));
            state.RequestSwitch("10_crimson_spear_girl", "00_reference_topright_boy", 2, 1);
            Assert.That(state.OpenSeriesEpilogue(1, true, epilogue.EpilogueBody, 0.4f), Is.True);
            Assert.That(state.IsSeriesEpilogueOpen, Is.True);
            Assert.That(state.HasPendingSwitchConfirmation, Is.False);
            Assert.That(state.RequestSwitch("10_crimson_spear_girl", "00_reference_topright_boy", 2, 1),
                Is.EqualTo(AppearanceSwitchIntentOutcome.Ignored));
            Assert.That(state.CloseSeriesEpilogue(), Is.True);
            Assert.That(state.IsSeriesEpilogueOpen, Is.False);

            // 单行四页签宽度分配：3 个现役系列 + 全部 刚好填满 612px 视口；扩展到 5 个系列时自动保留舒适宽度交由横向滚动
            var threeSeries = new List<CharacterAppearanceSeriesProgress>
            {
                TableText.Describe(new CharacterAppearanceSeriesProgress { SeriesId = 1 }, new AppearanceSeriesTable { Id = 1, Name = "留灯院旧友" }),
                TableText.Describe(new CharacterAppearanceSeriesProgress { SeriesId = 2 }, new AppearanceSeriesTable { Id = 2, Name = "水火冰锋" }),
                TableText.Describe(new CharacterAppearanceSeriesProgress { SeriesId = 3 }, new AppearanceSeriesTable { Id = 3, Name = "清音济世" }),
            };
            float[] singleRowWidths = AppearanceSeriesModels.ComputeSeriesTabWidths(threeSeries);
            Assert.That(singleRowWidths.Length, Is.EqualTo(4));
            float singleRowTotal = singleRowWidths[0] + singleRowWidths[1] + singleRowWidths[2] + singleRowWidths[3]
                + AppearanceSeriesModels.DefaultTabGap * 3f;
            Assert.That(singleRowTotal, Is.EqualTo(AppearanceSeriesModels.DefaultTabViewportWidth).Within(0.01f));
            for (int i = 0; i < singleRowWidths.Length; i++)
                Assert.That(singleRowWidths[i], Is.GreaterThanOrEqualTo(76f));

            var fiveSeries = new List<CharacterAppearanceSeriesProgress>(threeSeries)
            {
                TableText.Describe(new CharacterAppearanceSeriesProgress { SeriesId = 4 }, new AppearanceSeriesTable { Id = 4, Name = "星河问道" }),
                TableText.Describe(new CharacterAppearanceSeriesProgress { SeriesId = 5 }, new AppearanceSeriesTable { Id = 5, Name = "碧渊游侠" }),
            };
            float[] overflowWidths = AppearanceSeriesModels.ComputeSeriesTabWidths(fiveSeries);
            float overflowTotal = AppearanceSeriesModels.DefaultTabGap * 5f;
            for (int i = 0; i < overflowWidths.Length; i++) overflowTotal += overflowWidths[i];
            Assert.That(overflowTotal, Is.GreaterThan(AppearanceSeriesModels.DefaultTabViewportWidth));
        }

        [Test]
        public void PanelState_BiographyToStoryToPortraitPreviewReturnsLayerByLayerAndKeepsStoryScroll()
        {
            var state = new AppearancePanelState();
            state.SyncAvailableAppearances(new[] { "00_reference_topright_boy", "10_crimson_spear_girl" },
                "00_reference_topright_boy", "00_reference_topright_boy");
            state.SelectAppearance("10_crimson_spear_girl", 0.41f);

            Assert.That(state.OpenBiography(0.41f), Is.True);
            Assert.That(state.OpenStory(0.41f), Is.True);
            state.SaveStoryPosition(0.28f);

            Assert.That(state.OpenPortraitPreview(0.41f), Is.True);
            Assert.That(state.IsPortraitPreviewOpen, Is.True);
            Assert.That(state.DismissActiveOverlay(), Is.True);
            Assert.That(state.IsStoryOpen, Is.True, "大图返回应回到往事正文层");
            Assert.That(state.SavedStoryScrollNormalized, Is.EqualTo(0.28f).Within(0.0001f));

            Assert.That(state.DismissActiveOverlay(), Is.True);
            Assert.That(state.IsBiographyOpen, Is.True, "往事普通返回应回到人物小传层");
            Assert.That(state.DismissActiveOverlay(), Is.True);
            Assert.That(state.HasOverlay, Is.False);
            Assert.That(state.SavedListScrollNormalized, Is.EqualTo(0.41f).Within(0.0001f));
        }

        [Test]
        public void BuySeriesBundle_SendsSortedMissingIdsQuoteAndHandlesPriceChanged()
        {
            var bundleIds = new AppearanceMessageIds(442, 443, 444, 445, 447, 530, 531, 592);
            var net = new FakeTransport();
            float now = 100f;
            var conn = new object();
            var series = TableText.Describe(new CharacterAppearanceSeriesProgress
            {
                SeriesId = 1,
                OwnedCount = 1,
                TotalCount = 3,
                Completed = false,
                MissingUnlockableCount = 2,
                BundleOriginalDiamond = 200,
                BundleDiscountDiamond = 170,
                BundleDiscountBps = 8500,
            }, new AppearanceSeriesTable { Id = 1, Name = "留灯院旧友" });
            series.MissingAppearanceIds.Add("10_crimson_spear_girl");
            series.MissingAppearanceIds.Add("01_bamboo_flute_girl");
            var initInfo = new PlayerAppearanceInfo
            {
                PermanentAppearanceId = "00_reference_topright_boy",
                ActiveAppearanceId = "00_reference_topright_boy",
                DiamondBalance = 500,
                LightCardTrialQuota = 3,
                LightCardTrialUsed = 1,
            };
            initInfo.SeriesProgress.Add(series);

            Assert.That(AppearanceSeriesModels.CanBuySeriesBundle(series), Is.True);
            Assert.That(AppearanceSeriesModels.SeriesBundleSavingsDiamond(series), Is.EqualTo(30UL));
            Assert.That(AppearanceSeriesModels.FormatSeriesBundleLabel(series), Is.EqualTo("8.5折补齐 · 170灵石(省30)"));

            int buyCalls = 0;
            net.Responder = (msgId, req) =>
            {
                if (msgId == bundleIds.Get) return (new GetAppearanceInfoResponse { Info = initInfo }, null);
                if (msgId == bundleIds.BuySeriesBundle)
                {
                    var buyReq = (BuyAppearanceSeriesBundleRequest)req;
                    Assert.That(buyReq.SeriesId, Is.EqualTo(1u));
                    Assert.That(buyReq.ExpectedPriceDiamond, Is.EqualTo(170UL));
                    Assert.That(buyReq.ExpectedMissingAppearanceIds, Is.EqualTo(new[] { "01_bamboo_flute_girl", "10_crimson_spear_girl" }));
                    buyCalls++;
                    if (buyCalls == 1)
                    {
                        return (new BuyAppearanceSeriesBundleResponse
                        {
                            ErrorMessage = new TipInfoMessage { Id = (uint)appearance_error.KAppearanceSeriesBundlePriceChanged }
                        }, null);
                    }
                    var doneInfo = initInfo.Clone();
                    doneInfo.SeriesProgress[0].OwnedCount = 3;
                    doneInfo.SeriesProgress[0].Completed = true;
                    doneInfo.SeriesProgress[0].MissingUnlockableCount = 0;
                    doneInfo.SeriesProgress[0].MissingAppearanceIds.Clear();
                    return (new BuyAppearanceSeriesBundleResponse
                    {
                        Info = doneInfo,
                        UnlockedCount = 2,
                        SpentDiamond = 170,
                    }, null);
                }
                throw new InvalidOperationException("unexpected msgId " + msgId);
            };

            using var client = new AppearanceClient(net, () => conn, () => now, bundleIds);
            client.RequestInfo(force: true);
            net.Flush();

            Assert.That(client.BuySeriesBundle(1u), Is.True);
            net.Flush();
            Assert.That(client.StatusIsError, Is.True);
            Assert.That(client.Status, Does.Contain("已变动"));

            now += 2f;
            Assert.That(client.BuySeriesBundle(1u), Is.True);
            net.Flush();
            Assert.That(client.StatusIsError, Is.False);
            Assert.That(client.Info.SeriesProgress[0].Completed, Is.True);
        }

        [Test]
        public void ShowcaseCelebrationAndGift_EndToEndClientContractAndBattleChatProjection()
        {
            var b2Ids = new AppearanceMessageIds(442, 443, 444, 445, 447, 530, 531, 592, 593, 594, 595, 596, 597, 598);
            var net = new FakeTransport();
            float now = 100f;
            var conn = new object();

            var info = new PlayerAppearanceInfo
            {
                PermanentAppearanceId = "00_reference_topright_boy",
                ActiveAppearanceId = "00_reference_topright_boy",
                DiamondBalance = 500,
                ServerNow = 2000,
                CelebrationBindGoldWeeklyCap = 3000,
                CosmeticGiftWeeklyLimit = 5,
                CosmeticGiftSendEnabled = true,
            };
            info.ShowcaseCosmetics.Add(TableText.Describe(new ShowcaseCosmeticEntry
            {
                ConfigId = 1,
                CosmeticKey = "formation_metal",
                SlotKind = 1,
                AssetKey = "formation_skin_metal",
                Owned = false,
                CardItemId = 3417,
                CardItemCount = 1,
                OwnedCardCount = 1,
                SpiritShopGoodsId = 307,
            }, new CosmeticShowcaseTable { Id = 1, Name = "庚金阵纹" }));
            info.ShowcaseCosmetics.Add(TableText.Describe(new ShowcaseCosmeticEntry
            {
                ConfigId = 13,
                CosmeticKey = "formation_founder",
                SlotKind = 1,
                AssetKey = "formation_skin_founder",
                Owned = false,
                CardItemId = 0,
                SpiritShopGoodsId = 0,
            }, new CosmeticShowcaseTable { Id = 13, Name = "留灯创始阵纹" }));

            var rows = WardrobeCosmeticModels.BuildShowcaseRows(info, 1u, isSpiritShopSupported: true);
            Assert.That(rows.Count, Is.EqualTo(3));
            var unlockAction = WardrobeCosmeticModels.ResolveShowcasePrimaryAction(rows[1], true, false, false);
            Assert.That(unlockAction.Kind, Is.EqualTo(WardrobePrimaryActionKind.UnlockWithVoucher));
            var exclusiveAction = WardrobeCosmeticModels.ResolveShowcasePrimaryAction(rows[2], true, false, false);
            Assert.That(exclusiveAction.Interactable, Is.False);

            int giftAttempts = 0;
            net.Responder = (msgId, req) =>
            {
                if (msgId == b2Ids.Get) return (new GetAppearanceInfoResponse { Info = info }, null);
                if (msgId == b2Ids.EquipShowcaseCosmetic)
                {
                    var eq = (EquipShowcaseCosmeticRequest)req;
                    Assert.That(eq.SlotKind, Is.EqualTo(1u));
                    Assert.That(eq.CosmeticId, Is.EqualTo(1u));
                    var updated = info.Clone();
                    updated.ShowcaseCosmetics[0].Owned = true;
                    updated.EquippedShowcaseCosmetics[1] = 1;
                    return (new EquipShowcaseCosmeticResponse { Info = updated, SlotKind = 1, EquippedCosmeticId = 1 }, null);
                }
                if (msgId == b2Ids.CastCityCelebration)
                {
                    var cast = (CastCityCelebrationRequest)req;
                    Assert.That(cast.ItemConfigId, Is.EqualTo(3423u));
                    Assert.That(cast.BlessingTemplateId, Is.EqualTo(2u));
                    info.CelebrationFortunePoints = 60;
                    return (new CastCityCelebrationResponse
                    {
                        Celebration = new CityCelebrationView
                        {
                            CelebrationId = 77,
                            CasterPlayerId = 9001,
                            CasterName = "青云道友",
                            ItemConfigId = 3423,
                            BindGoldReward = 0,
                            StartedAtSec = 2000,
                            ExpiresAtSec = 2150,
                            SceneConfigId = 1,
                            BlessingTemplateId = 2,
                            CelebrationKind = 3,
                            FortunePointsAwarded = 60,
                            CheerCount = 0,
                        },
                        TotalFortunePoints = 60,
                        NewlyUnlockedShowcaseIds = { 14u },
                    }, null);
                }
                if (msgId == b2Ids.ClaimCityCelebrationGift)
                {
                    var claim = (ClaimCityCelebrationGiftRequest)req;
                    Assert.That(claim.CelebrationId, Is.EqualTo(77ul));
                    return (new ClaimCityCelebrationGiftResponse
                    {
                        CelebrationId = 77,
                        GrantedBindGold = 0,
                        WeeklyClaimedTotal = 0,
                        WeeklyCap = 0,
                        VisualBuffId = 3,
                        VisualBuffExpiresAtSec = 2900,
                        CheerCount = 1,
                    }, null);
                }
                if (msgId == b2Ids.SendCosmeticGift)
                {
                    var gift = (SendCosmeticGiftRequest)req;
                    Assert.That(gift.TargetPlayerId, Is.EqualTo(9002ul));
                    Assert.That(gift.TargetKind, Is.EqualTo(CosmeticGiftTargetKind.CosmeticGiftTargetTravelPass));
                    Assert.That(gift.TargetIdU32, Is.EqualTo(2u));
                    giftAttempts++;
                    if (giftAttempts == 1) return (null, OutstandingCalls.TimeoutDetail);
                    return (new SendCosmeticGiftResponse
                    {
                        GiftOrderId = 5001,
                        SpentDiamond = 180,
                        DiamondBalance = 320,
                        SentThisWeek = 1,
                        WeeklyLimit = 5,
                        Replayed = true,
                    }, null);
                }
                throw new InvalidOperationException("unexpected msgId " + msgId);
            };

            using var client = new AppearanceClient(net, () => conn, () => now, b2Ids);
            Assert.That(client.IsShowcaseSupported && client.IsCelebrationSupported && client.IsGiftSupported, Is.True);
            client.RequestInfo(force: true);
            net.Flush();

            Assert.That(client.EquipShowcaseCosmetic(1u, 1u, expectFreeEquip: false), Is.True);
            net.Flush();
            Assert.That(WardrobeCosmeticModels.FindEquippedShowcaseCosmeticId(client.Info, 1u), Is.EqualTo(1u));

            now += 2f;
            CityCelebrationNotify pushed = null;
            uint unlockedShowcase = 0u;
            uint grantedVisualBuff = 0u;
            client.CityCelebrationReceived += n => pushed = n;
            client.CelebrationShowcaseUnlocked += id => unlockedShowcase = id;
            client.VisualBuffGranted += (buffId, _) => grantedVisualBuff = buffId;
            Assert.That(client.CastCityCelebration(3423u, 2u), Is.True);
            net.Flush();
            Assert.That(client.TotalFortunePoints, Is.EqualTo(60ul));
            Assert.That(unlockedShowcase, Is.EqualTo(14u));
            net.EmitNotify(b2Ids.NotifyCityCelebration, new CityCelebrationNotify
            {
                Celebration = new CityCelebrationView
                {
                    CelebrationId = 77,
                    CasterPlayerId = 9001,
                    ItemConfigId = 3423,
                    BlessingTemplateId = 2,
                    CelebrationKind = 3,
                    ExpiresAtSec = 2150,
                },
                ActiveCountInScene = 1,
            });
            Assert.That(pushed, Is.Not.Null);
            Assert.That(client.ActiveCityCelebrations.Count, Is.EqualTo(1));

            now += 2f;
            Assert.That(client.ClaimCityCelebrationGift(77ul), Is.True);
            net.Flush();
            Assert.That(client.Info.CelebrationBindGoldClaimed, Is.EqualTo(0u), "0 经济蹭包：贺岁绝不发绑银");
            Assert.That(grantedVisualBuff, Is.EqualTo(3u));
            Assert.That(client.HasActiveVisualBuff, Is.True);
            Assert.That(client.ActiveCityCelebrations[0].ClaimedByMe, Is.True);
            Assert.That(client.ActiveCityCelebrations[0].CheerCount, Is.EqualTo(1u));

            now += 2f;
            Assert.That(client.SendCosmeticGift(9002ul, CosmeticGiftTargetKind.CosmeticGiftTargetTravelPass, 2u, "", 180ul), Is.True);
            net.Flush();
            Assert.That(giftAttempts, Is.EqualTo(2), "赠礼超时应自动使用同一幂等键单次重发");
            Assert.That(client.Info.DiamondBalance, Is.EqualTo(320ul));
            Assert.That(client.Info.CosmeticGiftSentThisWeek, Is.EqualTo(1u));

            // 同步验证战斗单位投影与聊天显示模型消费 M-6 服务端权威皮肤字段。
            var actorSummary = BattleUnitStatusInspector.Inspect(new BattleActorState
            {
                ActorId = 9001,
                FormationSkinId = 1,
                EntranceVictorySkinId = 6,
            });
            Assert.That(actorSummary.FormationSkinId, Is.EqualTo(1u));
            Assert.That(actorSummary.EntranceVictorySkinId, Is.EqualTo(6u));

            var social = new MmorpgClient.Game.Social.SocialState();
            social.Reset(9001);
            social.ApplyPushed(MmorpgClient.Game.Social.SocialChannel.World, new Chatpb.ChatMessage
            {
                Channel = Chatpb.ChatChannelType.World,
                SenderPlayerId = 9002,
                Content = "庆典同乐！",
                SendTimeMs = 1700000000000,
                BubbleSkinId = 9,
                ShareCardSkinId = 11,
            });
            var msgList = social.Messages(MmorpgClient.Game.Social.SocialChannel.World);
            Assert.That(msgList.Count, Is.EqualTo(1));
            Assert.That(msgList[0].BubbleSkinId, Is.EqualTo(9u));
            Assert.That(msgList[0].ShareCardSkinId, Is.EqualTo(11u));
        }

        [Test]
        public void CosmeticGift_PendingWaitsForThePushedResultAndUnlicensedPackagesNeverSend()
        {
            // 服务端先回「已受理」(Pending)，问完好友服务再推结果(fair-monetization-v2-asset-seams.md §2.5)。
            var giftIds = new AppearanceMessageIds(442, 443, 444, 445, 447, 530, 531, 592, 593, 594, 595, 596, 597, 598);
            var net = new FakeTransport();
            float now = 100f;
            var conn = new object();
            var savedChannel = ClientDistributionPolicy.ActiveChannel;
            try
            {
                int giftCalls = 0;
                int infoCalls = 0;
                bool zoneSendEnabled = false;
                SendCosmeticGiftRequest lastGift = null;
                net.Responder = (msgId, req) =>
                {
                    if (msgId == giftIds.Get)
                    {
                        infoCalls++;
                        return (new GetAppearanceInfoResponse
                        {
                            Info = new PlayerAppearanceInfo
                            {
                                DiamondBalance = 500,
                                ServerNow = 2000,
                                CosmeticGiftWeeklyLimit = 5,
                                CosmeticGiftSendEnabled = zoneSendEnabled,
                            },
                        }, null);
                    }
                    if (msgId == giftIds.SendCosmeticGift)
                    {
                        giftCalls++;
                        lastGift = (SendCosmeticGiftRequest)req;
                        return (new SendCosmeticGiftResponse { Pending = true }, null);
                    }
                    throw new InvalidOperationException("unexpected msgId " + msgId);
                };
                using var client = new AppearanceClient(net, () => conn, () => now, giftIds);
                Assert.That(client.IsGiftSupported, Is.True);
                Assert.That(new AppearanceMessageIds(442, 443, 444, 445, 447, 530, 531, 592, 593, 594, 595, 596, 597).IsGiftSupported,
                    Is.False, "没有结果推送的消息号就收不到结果，按不支持处理");

                // 渠道开放、但本区没开放赠礼（区服发行开关）：没拿到快照与快照说不开放都一样，不显示入口，也不发请求(M-8)。
                // 提示要分清：快照没回来是「稍后再试」，快照说不开放才是「没开放」。
                ClientDistributionPolicy.ActiveChannel = ClientDistributionChannel.SteamPc;
                Assert.That(client.CosmeticGiftAvailable, Is.False);
                Assert.That(client.SendCosmeticGift(9002ul, CosmeticGiftTargetKind.CosmeticGiftTargetTravelPass, 2u, "", 180ul), Is.False);
                Assert.That(client.Status, Is.EqualTo(AppearanceModels.DescribeTip((uint)appearance_error.KCosmeticGiftServiceUnavailable)));
                client.RequestInfo(force: true);
                net.Flush();
                Assert.That(client.CosmeticGiftAvailable, Is.False);
                Assert.That(client.SendCosmeticGift(9002ul, CosmeticGiftTargetKind.CosmeticGiftTargetTravelPass, 2u, "", 180ul), Is.False);
                Assert.That(client.Status, Is.EqualTo(MmorpgClient.Localization.UiText.Get(
                    MmorpgClient.Localization.UiTextIds.GAME_APPEARANCE_0160)));

                // 本区开放：入口跟着新快照出现。
                zoneSendEnabled = true;
                client.RequestInfo(force: true);
                net.Flush();
                Assert.That(client.CosmeticGiftAvailable, Is.True);

                // 无版号小游戏包：本区开放也本地就拒，不发请求(M-8)。
                ClientDistributionPolicy.ActiveChannel = ClientDistributionChannel.WechatMinigameUnlicensed;
                Assert.That(client.CosmeticGiftAvailable, Is.False);
                Assert.That(client.SendCosmeticGift(9002ul, CosmeticGiftTargetKind.CosmeticGiftTargetTravelPass, 2u, "", 180ul), Is.False);
                Assert.That(giftCalls, Is.EqualTo(0));
                Assert.That(client.ActionPending, Is.False);

                // Steam 包：请求带上渠道；服务端回 Pending，按钮保持等待。
                ClientDistributionPolicy.ActiveChannel = ClientDistributionChannel.SteamPc;
                now += 2f;
                Assert.That(client.SendCosmeticGift(9002ul, CosmeticGiftTargetKind.CosmeticGiftTargetTravelPass, 2u, "", 180ul), Is.True);
                net.Flush();
                Assert.That(giftCalls, Is.EqualTo(1));
                Assert.That(lastGift.ClientChannel, Is.EqualTo(CosmeticGiftClientChannel.SteamPc));
                ulong firstId = lastGift.ClientRequestId;
                Assert.That(client.ActionPending, Is.True);

                // 结果推送迟迟不来：到点用同一个请求号重发。
                now += AppearanceClient.GiftResultWaitSeconds;
                client.Tick();
                net.Flush();
                Assert.That(giftCalls, Is.EqualTo(2));
                Assert.That(lastGift.ClientRequestId, Is.EqualTo(firstId));

                // 别的单的推送不是这一单的结果。
                net.EmitNotify(giftIds.NotifyCosmeticGiftSendResult, new CosmeticGiftSendResultNotify
                {
                    ClientRequestId = firstId + 1,
                    ErrorMessage = new TipInfoMessage { Id = (uint)appearance_error.KCosmeticGiftNotFriend7Days },
                });
                Assert.That(client.ActionPending, Is.True);

                // 推送到了：成交，更新余额与本周次数，不再重发。
                net.EmitNotify(giftIds.NotifyCosmeticGiftSendResult, new CosmeticGiftSendResultNotify
                {
                    ClientRequestId = firstId,
                    GiftOrderId = 5001,
                    SpentDiamond = 180,
                    DiamondBalance = 320,
                    SentThisWeek = 1,
                    WeeklyLimit = 5,
                });
                Assert.That(client.ActionPending, Is.False);
                Assert.That(client.StatusIsError, Is.False);
                Assert.That(client.Info.DiamondBalance, Is.EqualTo(320ul));
                Assert.That(client.Info.CosmeticGiftSentThisWeek, Is.EqualTo(1u));
                now += AppearanceClient.GiftResultWaitSeconds;
                client.Tick();
                net.Flush();
                Assert.That(giftCalls, Is.EqualTo(2));

                // 好友校验没过：推送带 tip，报错收尾。
                now += 2f;
                Assert.That(client.SendCosmeticGift(9002ul, CosmeticGiftTargetKind.CosmeticGiftTargetTravelPass, 2u, "", 180ul), Is.True);
                net.Flush();
                ulong secondId = lastGift.ClientRequestId;
                Assert.That(secondId, Is.Not.EqualTo(firstId));
                net.EmitNotify(giftIds.NotifyCosmeticGiftSendResult, new CosmeticGiftSendResultNotify
                {
                    ClientRequestId = secondId,
                    ErrorMessage = new TipInfoMessage { Id = (uint)appearance_error.KCosmeticGiftNotFriend7Days },
                });
                Assert.That(client.ActionPending, Is.False);
                Assert.That(client.StatusIsError, Is.True);
                Assert.That(client.Status, Is.EqualTo(AppearanceModels.DescribeTip((uint)appearance_error.KCosmeticGiftNotFriend7Days)));

                // 一直等不到结果：重发到上限之后放开按钮，提示稍后再试。
                now += 2f;
                Assert.That(client.SendCosmeticGift(9002ul, CosmeticGiftTargetKind.CosmeticGiftTargetTravelPass, 2u, "", 180ul), Is.True);
                net.Flush();
                int callsBeforeGivingUp = giftCalls;
                for (int i = 0; i <= AppearanceClient.MaxGiftResultResends; i++)
                {
                    now += AppearanceClient.GiftResultWaitSeconds;
                    client.Tick();
                    net.Flush();
                }
                Assert.That(giftCalls - callsBeforeGivingUp, Is.EqualTo(AppearanceClient.MaxGiftResultResends));
                Assert.That(client.ActionPending, Is.False);
                Assert.That(client.Status, Is.EqualTo(AppearanceModels.DescribeTip((uint)appearance_error.KCosmeticGiftServiceUnavailable)));

                // 放弃等待之后成交推送才到：明说已经成交（不说清楚玩家会再付一次），并重拉快照对上余额。
                string notice = null;
                client.Notice += text => notice = text;
                int infoCallsBefore = infoCalls;
                net.EmitNotify(giftIds.NotifyCosmeticGiftSendResult, new CosmeticGiftSendResultNotify
                {
                    ClientRequestId = lastGift.ClientRequestId,
                    GiftOrderId = 5002,
                    SpentDiamond = 180,
                    DiamondBalance = 140,
                    SentThisWeek = 2,
                    WeeklyLimit = 5,
                });
                net.Flush();
                Assert.That(notice, Is.EqualTo(MmorpgClient.Localization.UiText.Format(
                    MmorpgClient.Localization.UiTextIds.GAME_APPEARANCE_0162, 180ul, 2u, 5u)));
                Assert.That(infoCalls, Is.EqualTo(infoCallsBefore + 1));
            }
            finally
            {
                ClientDistributionPolicy.ActiveChannel = savedChannel;
            }
        }

        // 赠礼价由服务端按百宝阁现价算好下发，界面照着显示、下单原样回传；0 = 现在不能送，入口不出现。
        [Test]
        public void CircuitOpenRejectionDoesNotLockTheWardrobeUntilReconnect()
        {
            var net = new FakeTransport();
            float now = 10f;
            net.Responder = (_, _) => (null, RpcGuard.CircuitOpenError);
            using var client = new AppearanceClient(net, () => net, () => now, Ids);
            Assert.That(client.SwitchAppearance("01_ice_sword_girl"), Is.True);
            net.Flush();
            Assert.That(client.RequiresReconnect, Is.False, "没有发出去的请求不会留下未知结果");
            Assert.That(client.StatusIsError, Is.True);

            now += 5f;
            Assert.That(client.SwitchAppearance("01_ice_sword_girl"), Is.True, "过一会能直接再点");
        }

        [Test]
        public void CosmeticGift_RejectedResendOfAnAcceptedOrderKeepsWaitingForItsResult()
        {
            var giftIds = new AppearanceMessageIds(442, 443, 444, 445, 447, 530, 531, 592, 593, 594, 595, 596, 597, 598);
            var net = new FakeTransport();
            float now = 100f;
            var conn = new object();
            var savedChannel = ClientDistributionPolicy.ActiveChannel;
            try
            {
                ClientDistributionPolicy.ActiveChannel = ClientDistributionChannel.SteamPc;
                string envelopeError = null;
                SendCosmeticGiftRequest lastGift = null;
                net.Responder = (msgId, req) =>
                {
                    if (msgId == giftIds.Get)
                        return (new GetAppearanceInfoResponse { Info = new PlayerAppearanceInfo { ServerNow = 2000, CosmeticGiftSendEnabled = true } }, null);
                    lastGift = (SendCosmeticGiftRequest)req;
                    if (envelopeError != null) return (null, envelopeError);
                    return (new SendCosmeticGiftResponse { Pending = true }, null);
                };
                using var client = new AppearanceClient(net, () => conn, () => now, giftIds);
                client.RequestInfo(force: true);
                net.Flush();
                now += 2f;
                Assert.That(client.SendCosmeticGift(9002ul, CosmeticGiftTargetKind.CosmeticGiftTargetTravelPass, 2u, "", 180ul), Is.True);
                net.Flush();
                ulong requestId = lastGift.ClientRequestId;

                envelopeError = "server tip=" + (uint)common_error.KRateLimitExceeded;
                now += AppearanceClient.GiftResultWaitSeconds;
                client.Tick();
                net.Flush();
                Assert.That(client.ActionPending, Is.True, "重发被限频不等于没送成，这时放开按钮玩家会再付一次");
                Assert.That(client.StatusIsError || client.RequiresReconnect, Is.False);

                net.EmitNotify(giftIds.NotifyCosmeticGiftSendResult, new CosmeticGiftSendResultNotify
                {
                    ClientRequestId = requestId,
                    GiftOrderId = 5001,
                    SpentDiamond = 180,
                    DiamondBalance = 320,
                    SentThisWeek = 1,
                    WeeklyLimit = 5,
                });
                Assert.That(client.ActionPending, Is.False);
                Assert.That(client.Info.CosmeticGiftSentThisWeek, Is.EqualTo(1u));

                // 第一次就被挡在门外的单没有受理过：照常报错收尾。
                now += 2f;
                Assert.That(client.SendCosmeticGift(9002ul, CosmeticGiftTargetKind.CosmeticGiftTargetTravelPass, 2u, "", 180ul), Is.True);
                net.Flush();
                Assert.That(client.ActionPending, Is.False);
                Assert.That(client.StatusIsError, Is.True);
            }
            finally
            {
                ClientDistributionPolicy.ActiveChannel = savedChannel;
            }
        }

        [Test]
        public void CosmeticGift_ZoneClosedAfterTheSnapshotShowsTheTipTextAndHidesTheEntry()
        {
            var giftIds = new AppearanceMessageIds(442, 443, 444, 445, 447, 530, 531, 592, 593, 594, 595, 596, 597, 598);
            var net = new FakeTransport();
            float now = 100f;
            var conn = new object();
            var savedChannel = ClientDistributionPolicy.ActiveChannel;
            try
            {
                ClientDistributionPolicy.ActiveChannel = ClientDistributionChannel.SteamPc;
                uint featureUnavailable = (uint)common_error.KFeatureUnavailable;
                bool zoneSendEnabled = true;
                net.Responder = (msgId, req) =>
                {
                    if (msgId == giftIds.Get)
                        return (new GetAppearanceInfoResponse { Info = new PlayerAppearanceInfo { ServerNow = 2000, CosmeticGiftSendEnabled = zoneSendEnabled } }, null);
                    return (new SendCosmeticGiftResponse { ErrorMessage = new TipInfoMessage { Id = featureUnavailable } }, null);
                };
                using var client = new AppearanceClient(net, () => conn, () => now, giftIds);
                client.RequestInfo(force: true);
                net.Flush();
                Assert.That(client.CosmeticGiftAvailable, Is.True);

                zoneSendEnabled = false;
                now += 2f;
                Assert.That(client.SendCosmeticGift(9002ul, CosmeticGiftTargetKind.CosmeticGiftTargetTravelPass, 2u, "", 180ul), Is.True);
                net.Flush();
                Assert.That(client.Status, Is.EqualTo(MmorpgClient.Localization.UiText.GetTip(featureUnavailable)), "给玩家看文字，不是错误码");
                Assert.That(client.CosmeticGiftAvailable, Is.False);
            }
            finally
            {
                ClientDistributionPolicy.ActiveChannel = savedChannel;
            }
        }

        [Test]
        public void GiftPrices_ComeFromTheServerSnapshotAndZeroMeansNotGiftable()
        {
            var info = new PlayerAppearanceInfo { CharacterGiftPriceDiamond = 110 };
            info.Appearances.Add(new CharacterAppearanceEntry { ConfigId = 1, AppearanceId = "by_card", CardUnlockable = true });
            info.Appearances.Add(new CharacterAppearanceEntry { ConfigId = 2, AppearanceId = "exclusive", CardUnlockable = false });
            info.PetCosmetics.Add(new PetCosmeticEntry { ConfigId = 1, CardItemId = 3411, CardItemCount = 1, GiftPriceDiamond = 130 });
            info.SkillVfxCosmetics.Add(new SkillVfxCosmeticEntry { ConfigId = 1, CardItemId = 3412, CardItemCount = 1, GiftPriceDiamond = 190 });
            info.ShowcaseCosmetics.Add(new ShowcaseCosmeticEntry { ConfigId = 1, SlotKind = 1, CardItemId = 3417, CardItemCount = 1, GiftPriceDiamond = 90 });
            info.ShowcaseCosmetics.Add(new ShowcaseCosmeticEntry { ConfigId = 13, SlotKind = 1 });

            Assert.That(AppearanceModels.CharacterGiftPrice(info, "by_card"), Is.EqualTo(110ul));
            Assert.That(AppearanceModels.CharacterGiftPrice(info, "exclusive"), Is.Zero);
            Assert.That(AppearanceModels.CharacterGiftPrice(info, "not_in_the_catalog"), Is.Zero);
            Assert.That(AppearanceModels.CharacterGiftPrice(info, string.Empty), Is.Zero);
            Assert.That(AppearanceModels.CharacterGiftPrice(null, "by_card"), Is.Zero);

            ulong PriceOf(List<WardrobeCosmeticRowView> rows, uint configId) =>
                rows.Find(row => row.ConfigId == configId).GiftPriceDiamond;
            Assert.That(PriceOf(WardrobeCosmeticModels.BuildPetRows(info, null, _ => false), 1u), Is.EqualTo(130ul));
            Assert.That(PriceOf(WardrobeCosmeticModels.BuildSkillEffectRows(info, 0u, _ => false), 1u), Is.EqualTo(190ul));
            var showcase = WardrobeCosmeticModels.BuildShowcaseRows(info, 1u, isSpiritShopSupported: true);
            Assert.That(PriceOf(showcase, 1u), Is.EqualTo(90ul));
            Assert.That(PriceOf(showcase, 13u), Is.Zero);
        }

        [Test]
        public void CosmeticGiftChannel_MatchesTheDistributionPolicyGiftingSwitch()
        {
            // 服务端按请求里的渠道判赠礼开不开(fail-closed)；客户端的 GiftingEnabled 与之同一张表，两边改要一起改。
            foreach (ClientDistributionChannel channel in Enum.GetValues(typeof(ClientDistributionChannel)))
            {
                var wire = AppearanceModels.ToCosmeticGiftClientChannel(channel);
                bool serverOpens = wire == CosmeticGiftClientChannel.GlobalIos
                    || wire == CosmeticGiftClientChannel.GlobalAndroid
                    || wire == CosmeticGiftClientChannel.SteamPc;
                Assert.That(serverOpens, Is.EqualTo(ClientDistributionPolicy.Resolve(channel).GiftingEnabled), channel.ToString());
            }
            Assert.That(AppearanceModels.ToCosmeticGiftClientChannel((ClientDistributionChannel)99), Is.EqualTo(CosmeticGiftClientChannel.Unspecified));
        }

        [Test]
        public void BatchB3_UtilityExpandAndGuildEmblemCatalog_AndMessageIdWiring()
        {
            Assert.That(MessageIds.ExpandBagCapacity, Is.GreaterThan(0u));
            Assert.That(MessageIds.SavePetSquadPreset, Is.GreaterThan(0u));
            Assert.That(MessageIds.UnlockPetSquadPresetSlot, Is.GreaterThan(0u));
            Assert.That(MessageIds.ExpandSavedBuildSlots, Is.GreaterThan(0u));
            Assert.That(MessageIds.UnlockGuildEmblem, Is.GreaterThan(0u));
            Assert.That(MessageIds.EquipGuildEmblem, Is.GreaterThan(0u));
            Assert.That(UtilityExpandAndGuildEmblemCatalog.GuildEmblems.Length, Is.EqualTo(6));
            Assert.That(UtilityExpandAndGuildEmblemCatalog.GuildEmblems[0].PriceDiamond, Is.EqualTo(180ul));
            Assert.That(UtilityExpandAndGuildEmblemCatalog.GuildEmblems[5].PriceDiamond, Is.EqualTo(300ul));
            Assert.That(UtilityExpandAndGuildEmblemCatalog.IsEmblemUnlocked(0ul, 0u), Is.True);
            Assert.That(UtilityExpandAndGuildEmblemCatalog.IsEmblemUnlocked(0ul, 1u), Is.False);
            Assert.That(UtilityExpandAndGuildEmblemCatalog.IsEmblemUnlocked(1ul << 2, 3u), Is.True);
            Assert.That(UtilityExpandAndGuildEmblemCatalog.GetEmblemResourcePath(6u),
                Is.EqualTo("UI/Ugui/GuildEmblemsV1/guild_emblem_06"));
        }

        [Test]
        public void CityCelebrationV2_CatalogBlessingParadeMilestonesAndDistributionCompliance()
        {
            // 1) 6 档目录齐备，价格/时长/永久福气与服务端对齐
            Assert.That(CityCelebrationModels.Catalog.Length, Is.EqualTo(6));
            Assert.That(CityCelebrationModels.TryFindByItemId(3422u, out var firecracker), Is.True);
            Assert.That(firecracker.GoodsId, Is.EqualTo(311u));
            Assert.That(firecracker.PriceDiamond, Is.EqualTo(10u));
            Assert.That(firecracker.FortunePoints, Is.EqualTo(10u));
            Assert.That(CityCelebrationModels.TryFindByItemId(3423u, out var lion), Is.True);
            Assert.That(lion.Kind, Is.EqualTo(CityCelebrationKind.LionDance));
            Assert.That(lion.VisualBuffId, Is.EqualTo(3u));
            Assert.That(CityCelebrationModels.TryFindByItemId(3424u, out var grand), Is.True);
            Assert.That(grand.Kind, Is.EqualTo(CityCelebrationKind.GrandFireworks));
            Assert.That(grand.FortunePoints, Is.EqualTo(300u));

            // 2) 白名单吉利话夹紧（0/越界回落对应道具默认祝福，无自由文本）
            Assert.That(CityCelebrationModels.ClampBlessingTemplate(0u, 3423u), Is.EqualTo(2u));
            Assert.That(CityCelebrationModels.ClampBlessingTemplate(99u, 3424u), Is.EqualTo(3u));
            Assert.That(CityCelebrationModels.ClampBlessingTemplate(7u, 3422u), Is.EqualTo(7u));

            // 3) 永久福气里程碑与安全区判定
            Assert.That(CityCelebrationModels.CountUnlockedMilestones(0ul), Is.EqualTo(0));
            Assert.That(CityCelebrationModels.CountUnlockedMilestones(10ul), Is.EqualTo(1));
            Assert.That(CityCelebrationModels.CountUnlockedMilestones(100ul), Is.EqualTo(2));
            Assert.That(CityCelebrationModels.CountUnlockedMilestones(300ul), Is.EqualTo(3));
            Assert.That(CityCelebrationModels.IsSafeCelebrationScene(1u), Is.True);
            Assert.That(CityCelebrationModels.IsSafeCelebrationScene(4u), Is.True);
            Assert.That(CityCelebrationModels.IsSafeCelebrationScene(2u), Is.False);

            // 4) 归元城醒狮巡游路径闭环插值处于主城有效包围盒内
            for (int sec = 0; sec <= 60; sec += 5)
            {
                CityCelebrationModels.SampleParadePosition(sec, CityCelebrationModels.DefaultLionParadeSpeed,
                    out float x, out float z, out _, out _);
                Assert.That(x, Is.InRange(124f, 189f));
                Assert.That(z, Is.InRange(63f, 97f));
            }

            // 5) 渠道合规门控：国内无版号小游戏必须物理隐藏「去百宝阁」购买跳转
            var unlicensed = MmorpgClient.Game.RewardedAd.ClientDistributionPolicy.Resolve(
                MmorpgClient.Game.RewardedAd.ClientDistributionChannel.WechatMinigameUnlicensed);
            var steam = MmorpgClient.Game.RewardedAd.ClientDistributionPolicy.Resolve(
                MmorpgClient.Game.RewardedAd.ClientDistributionChannel.SteamPc);
            Assert.That(CityCelebrationModels.ShouldShowPurchaseEntry(unlicensed), Is.False);
            Assert.That(CityCelebrationModels.ShouldShowPurchaseEntry(steam), Is.True);

            // 6) 后进城玩家通过 GetAppearanceInfo 快照同步当前活跃主城庆典
            var net = new FakeTransport();
            float now = 100f;
            var conn = new object();
            net.Responder = (msgId, _) =>
            {
                if (msgId == Ids.Get)
                {
                    return (new GetAppearanceInfoResponse
                    {
                        Info = new PlayerAppearanceInfo
                        {
                            ServerNow = 2010,
                            CelebrationFortunePoints = 100,
                            CelebrationCheerReceived = 5,
                            ActiveCityCelebrations =
                            {
                                new CityCelebrationView
                                {
                                    CelebrationId = 901,
                                    CasterPlayerId = 8888,
                                    CasterName = "归元道长",
                                    ItemConfigId = 3423,
                                    CelebrationKind = 3,
                                    BlessingTemplateId = 2,
                                    StartedAtSec = 2000,
                                    ExpiresAtSec = 2150,
                                    SceneConfigId = 1,
                                }
                            }
                        }
                    }, null);
                }
                throw new InvalidOperationException("unexpected msgId " + msgId);
            };
            using var lateJoiner = new AppearanceClient(net, () => conn, () => now, Ids);
            lateJoiner.RequestInfo(force: true);
            net.Flush();
            Assert.That(lateJoiner.TotalFortunePoints, Is.EqualTo(100ul));
            Assert.That(lateJoiner.TotalCheerReceived, Is.EqualTo(5u));
            Assert.That(lateJoiner.ActiveCityCelebrations.Count, Is.EqualTo(1));
            Assert.That(lateJoiner.ActiveCityCelebrations[0].CelebrationId, Is.EqualTo(901ul));
            now += 200f;
            lateJoiner.Tick();
            Assert.That(lateJoiner.ActiveCityCelebrations.Count, Is.EqualTo(0), "过期庆典应在 Tick 后自动清理");
        }
    }
}
