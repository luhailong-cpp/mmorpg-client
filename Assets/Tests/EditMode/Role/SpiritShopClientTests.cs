using System;
using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.SpiritShop;
using MmorpgClient.Net;
using MmorpgClient.UI.Ugui.SpiritShop;
using NUnit.Framework;
using MmorpgClient.Table;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.Tests.EditMode.Role
{
    public sealed class SpiritShopClientTests
    {
        // 服务端只发配置表行 ID；测试要的展示文字写进客户端配置表，每个用例结束还原。
        private static readonly TableRowOverlay TableText = new TableRowOverlay();

        [TearDown]
        public void RestoreTableText() => TableText.Restore();

        private sealed class FakeTransport : IBattleTransport
        {
            public ulong PlayerId { get; set; } = 8101;
            public bool IsReady { get; set; } = true;
            public event Action Disconnected;

            public readonly List<(uint msgId, IMessage req)> Calls = new();
            private readonly Queue<Action> _pending = new();
            public Func<uint, IMessage, (IMessage resp, string err)> Responder;

            public void RegisterNotify(uint messageId, Action<MessageContent> handler) { }
            public void SendOneWay(uint messageId, IMessage request) { }

            public void Call<TResp>(uint messageId, IMessage request, MessageParser<TResp> parser,
                Action<TResp> onResponse, Action<string> onError) where TResp : IMessage<TResp>
            {
                Calls.Add((messageId, request));
                var (resp, err) = Responder(messageId, request);
                if (err != null) _pending.Enqueue(() => onError(err));
                else _pending.Enqueue(() => onResponse((TResp)resp));
            }

            public void Flush()
            {
                while (_pending.Count > 0) _pending.Dequeue().Invoke();
            }

            public void TriggerDisconnect()
            {
                IsReady = false;
                Disconnected?.Invoke();
            }
        }

        private static global::SpiritShopInfo SampleShopInfo(ulong diamond = 300, ulong bindDiamond = 900,
            uint groupUsed = 60, ulong unitPrice = 60)
        {
            var info = new global::SpiritShopInfo
            {
                ServerTimeMs = 1700000000000UL,
                ShopRevision = 1,
                DiamondBalance = diamond,
                BindDiamondBalance = bindDiamond,
            };
            info.LimitGroups.Add(TableText.Describe(new global::SpiritShopLimitGroupView
            {
                GroupId = SpiritShopModels.StarterLimitGroupId,
                ResetKind = 0,
                MaxWeight = 300,
                UsedWeight = groupUsed,
            }, new SpiritShopLimitGroupTable { Id = SpiritShopModels.StarterLimitGroupId, Name = "首套修行提速终身限额" }));
            var g101 = TableText.Describe(new global::SpiritShopGoodsView
            {
                GoodsId = SpiritShopModels.GoodsStarterPack60,
                TabId = SpiritShopModels.TabStarterPacks,
                SortOrder = 1,
                CurrencyType = SpiritShopModels.CurrencyDiamond,
                UnitPrice = unitPrice,
                MaxBuyPerRequest = 1,
                LimitResetKind = 0,
                LimitCount = 0,
                LimitGroupId = SpiritShopModels.StarterLimitGroupId,
                LimitGroupWeight = 60,
            }, new SpiritShopGoodsTable { Id = SpiritShopModels.GoodsStarterPack60, Name = "初阶修行提速包", Description = "永久绑定仅自用" });
            g101.Items.Add(new global::SpiritShopItemEntry { ItemConfigId = 3001, ItemCount = 30, Bound = true });
            g101.Items.Add(new global::SpiritShopItemEntry { ItemConfigId = 3002, ItemCount = 30, Bound = true });
            info.Goods.Add(g101);

            var g201 = TableText.Describe(new global::SpiritShopGoodsView
            {
                GoodsId = SpiritShopModels.GoodsStarGuaranteeCharm,
                TabId = SpiritShopModels.TabAdvancement,
                SortOrder = 1,
                CurrencyType = SpiritShopModels.CurrencyDiamond,
                UnitPrice = 60,
                MaxBuyPerRequest = 20,
            }, new SpiritShopGoodsTable { Id = SpiritShopModels.GoodsStarGuaranteeCharm, Name = "定星保底符" });
            g201.Items.Add(new global::SpiritShopItemEntry { ItemConfigId = 3405, ItemCount = 1, Bound = true });
            info.Goods.Add(g201);
            return info;
        }

        [Test]
        public void RequestInfo_CachesShelfAndDualBalances_WithoutMixingBindDiamond()
        {
            var net = new FakeTransport();
            object conn = new object();
            float now = 10f;
            net.Responder = (msgId, _) =>
            {
                Assert.AreEqual(MessageIds.GetSpiritShopInfo, msgId);
                return (new global::GetSpiritShopInfoResponse { Info = SampleShopInfo(diamond: 120, bindDiamond: 9999) }, null);
            };

            using var client = new SpiritShopClient(net, () => conn, () => now);
            client.RequestInfo(force: true);
            net.Flush();

            Assert.IsTrue(client.HasInfo);
            Assert.AreEqual(120UL, client.DiamondBalance);
            Assert.AreEqual(9999UL, client.BindDiamondBalance);
            Assert.IsNotNull(client.FindGoods(SpiritShopModels.GoodsStarterPack60));
            Assert.AreEqual(240u, SpiritShopModels.RemainingGroupQuota(client.FindLimitGroup(1)));
        }

        [Test]
        public void BuyGoods_SendsNonZeroKeyAndQuote_AppliesInfoAndBagSnapshot()
        {
            var net = new FakeTransport();
            object conn = new object();
            float now = 10f;
            global::BuySpiritShopGoodsRequest sent = null;
            net.Responder = (msgId, req) =>
            {
                if (msgId == MessageIds.GetSpiritShopInfo)
                    return (new global::GetSpiritShopInfoResponse { Info = SampleShopInfo(diamond: 300, groupUsed: 60) }, null);

                sent = (global::BuySpiritShopGoodsRequest)req;
                var updatedBag = new global::BagInfo
                {
                    Layout = new global::BagLayoutInfo { BagType = 0 },
                };
                return (new global::BuySpiritShopGoodsResponse
                {
                    Info = SampleShopInfo(diamond: 240, groupUsed: 120),
                    Bag = updatedBag,
                }, null);
            };

            using var client = new SpiritShopClient(net, () => conn, () => now);
            global::BagInfo receivedBag = null;
            client.BagReceived += bag => receivedBag = bag;

            client.RequestInfo(force: true);
            net.Flush();

            var quote = client.QuoteFor(SpiritShopModels.GoodsStarterPack60);
            Assert.IsTrue(quote.IsValid);
            bool callbackResult = false;
            bool accepted = client.BuyGoods(quote, 1, ok => callbackResult = ok);
            net.Flush();

            Assert.IsTrue(accepted);
            Assert.IsTrue(callbackResult);
            Assert.IsNotNull(sent);
            Assert.AreNotEqual(0UL, sent.ClientRequestId);
            Assert.AreEqual(SpiritShopModels.CurrencyDiamond, sent.ExpectedCurrencyType);
            Assert.AreEqual(60UL, sent.ExpectedUnitPrice);
            Assert.AreEqual(2, sent.ExpectedItems.Count);
            Assert.AreEqual(3001u, sent.ExpectedItems[0].ItemConfigId);
            Assert.IsTrue(sent.ExpectedItems[0].Bound);
            Assert.AreEqual(240UL, client.DiamondBalance);
            Assert.AreEqual(120u, client.FindLimitGroup(1).UsedWeight);
            Assert.IsNotNull(receivedBag);
            Assert.IsFalse(client.RequiresReconnect);
        }

        [Test]
        public void BuyGoods_RetriesOnceOnUnknownTimeout_LocksOnlyWhenStillUnknown_NotOnCircuitOpenOrRateLimit()
        {
            var net = new FakeTransport();
            object conn = new object();
            float now = 20f;
            int mode = 0; // 0 = circuit open, 1 = rate limit 1008, 2 = timeout twice
            var buyRequestIds = new List<ulong>();

            net.Responder = (msgId, req) =>
            {
                if (msgId == MessageIds.GetSpiritShopInfo)
                    return (new global::GetSpiritShopInfoResponse { Info = SampleShopInfo(diamond: 300, groupUsed: 0) }, null);

                var buyReq = (global::BuySpiritShopGoodsRequest)req;
                buyRequestIds.Add(buyReq.ClientRequestId);
                return mode switch
                {
                    0 => (null, RpcGuard.CircuitOpenError),
                    1 => (null, "server tip=" + (uint)common_error.KRateLimitExceeded),
                    _ => (null, OutstandingCalls.TimeoutDetail),
                };
            };

            using var client = new SpiritShopClient(net, () => conn, () => now);
            client.RequestInfo(force: true);
            net.Flush();
            var quote = client.QuoteFor(SpiritShopModels.GoodsStarterPack60);

            // CircuitOpen 确定未发出，绝不重发也不锁死面板
            mode = 0;
            Assert.IsTrue(client.BuyGoods(quote, 1));
            net.Flush();
            Assert.IsFalse(client.RequiresReconnect);
            Assert.AreEqual(1, buyRequestIds.Count);

            // 1008 限流确定未达 scene，绝不重发也不锁死面板
            now += 5f;
            mode = 1;
            Assert.IsTrue(client.BuyGoods(quote, 1));
            net.Flush();
            Assert.IsFalse(client.RequiresReconnect);
            Assert.AreEqual(2, buyRequestIds.Count);

            // 超时结果不明 -> 用完全相同的幂等键原样重发 1 次；重发仍超时则置 RequiresReconnect = true
            now += 5f;
            mode = 2;
            Assert.IsTrue(client.BuyGoods(quote, 1));
            net.Flush();
            Assert.IsTrue(client.RequiresReconnect);
            Assert.AreEqual(4, buyRequestIds.Count);
            Assert.AreEqual(buyRequestIds[2], buyRequestIds[3]);
            Assert.AreNotEqual(0UL, buyRequestIds[2]);

            // 重连清零后解除恢复锁
            net.TriggerDisconnect();
            Assert.IsFalse(client.RequiresReconnect);
        }

        [Test]
        public void BuyGoods_RejectsStalePriceQuoteLocally_AndRefreshesShelf()
        {
            var net = new FakeTransport();
            object conn = new object();
            float now = 10f;
            ulong serverPrice = 60;
            net.Responder = (msgId, _) =>
            {
                if (msgId == MessageIds.GetSpiritShopInfo)
                    return (new global::GetSpiritShopInfoResponse { Info = SampleShopInfo(unitPrice: serverPrice) }, null);
                Assert.Fail("Stale local quote must be rejected without sending BuySpiritShopGoods.");
                return (null, null);
            };

            using var client = new SpiritShopClient(net, () => conn, () => now);
            client.RequestInfo(force: true);
            net.Flush();
            var oldQuote = client.QuoteFor(SpiritShopModels.GoodsStarterPack60);

            // 服务端热更改价后刷新了货架
            serverPrice = 120;
            now += 5f;
            client.RequestInfo(force: true);
            net.Flush();

            bool sent = client.BuyGoods(oldQuote, 1);
            net.Flush();

            Assert.IsFalse(sent);
            Assert.IsTrue(client.StatusIsError);
            Assert.AreEqual(120UL, client.FindGoods(SpiritShopModels.GoodsStarterPack60).UnitPrice);
        }

        [Test]
        public void Models_EvaluateGroupQuota_And_DescribeAllTips()
        {
            var info = SampleShopInfo(groupUsed: 240);
            var pack60 = SpiritShopModels.FindGoods(info, SpiritShopModels.GoodsStarterPack60);
            var group = SpiritShopModels.FindLimitGroup(info, SpiritShopModels.StarterLimitGroupId);

            Assert.AreEqual(1u, SpiritShopModels.MaxBuyableCount(pack60, group));
            Assert.AreEqual(SpiritShopBuyBlock.None, SpiritShopModels.EvaluateBuy(pack60, group, 1, true, false));
            Assert.AreEqual(SpiritShopBuyBlock.InBattle, SpiritShopModels.EvaluateBuy(pack60, group, 1, true, true));

            group.UsedWeight = 280;
            Assert.AreEqual(0u, SpiritShopModels.MaxBuyableCount(pack60, group));
            Assert.AreEqual(SpiritShopBuyBlock.GroupLimitReached, SpiritShopModels.EvaluateBuy(pack60, group, 1, true, false));

            foreach (spirit_shop_error tip in Enum.GetValues(typeof(spirit_shop_error)))
            {
                if (tip == spirit_shop_error.KSpiritShopErrorOk) continue;
                string text = SpiritShopModels.DescribeTip((uint)tip);
                Assert.IsFalse(string.IsNullOrWhiteSpace(text), $"Missing description for {tip}");
            }
            Assert.IsTrue(SpiritShopModels.TipMeansStale((uint)spirit_shop_error.KSpiritShopPriceChanged));
            Assert.IsTrue(SpiritShopModels.TipMeansStale((uint)spirit_shop_error.KSpiritShopNotInSaleWindow));
            Assert.IsTrue(SpiritShopModels.TipMeansStale((uint)spirit_shop_error.KSpiritShopLevelNotMet));
            Assert.IsTrue(SpiritShopModels.TipMeansStale((uint)spirit_shop_error.KSpiritShopInvalidChoice));
            Assert.IsFalse(SpiritShopModels.TipMeansStale((uint)spirit_shop_error.KSpiritShopCurrencyNotEnough));
        }

        // 401 礼盒每人限 1 份，又占首套共享限额 120 份：哪一种先用完，按钮就因哪一种变灰，限购文字也要跟着说明是哪一种。
        [Test]
        public void GoodsWithBothLimits_LabelNamesTheLimitThatBlocks()
        {
            var info = SampleShopInfo(groupUsed: 180);
            var group = SpiritShopModels.FindLimitGroup(info, SpiritShopModels.StarterLimitGroupId);
            var giftBox = new global::SpiritShopGoodsView
            {
                GoodsId = SpiritShopModels.GoodsSpringBundle401,
                UnitPrice = 180,
                MaxBuyPerRequest = 1,
                LimitCount = 1,
                LimitGroupId = SpiritShopModels.StarterLimitGroupId,
                LimitGroupWeight = 120,
            };
            giftBox.Items.Add(new global::SpiritShopItemEntry { ItemConfigId = 3001, ItemCount = 60, Bound = true });

            Assert.AreEqual(SpiritShopBuyBlock.None, SpiritShopModels.EvaluateBuy(giftBox, group, 1, true, false));
            StringAssert.Contains("180/300", SpiritShopModels.LimitLabel(giftBox, group));

            group.UsedWeight = 240;
            Assert.AreEqual(SpiritShopBuyBlock.GroupLimitReached, SpiritShopModels.EvaluateBuy(giftBox, group, 1, true, false));
            StringAssert.Contains("240/300", SpiritShopModels.LimitLabel(giftBox, group));

            group.UsedWeight = 120;
            giftBox.BoughtCount = 1;
            Assert.AreEqual(SpiritShopBuyBlock.LimitReached, SpiritShopModels.EvaluateBuy(giftBox, group, 1, true, false));
            StringAssert.Contains("1/1", SpiritShopModels.LimitLabel(giftBox, group));
        }

        /// <summary>
        /// 付款前要能看到完整说明：横屏卡片只画一行、竖屏卡片不画。原价划线的标签不能当文字显示，四选一的按钮不能伸出弹窗。
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void ConfirmDialog_ShowsWholeDescription_ParsesTags_AndKeepsChoicesInside(bool portrait)
        {
            // 现有商品里最长的一条英文说明（311 号），放得下它就放得下其余的
            const string longest = "Spring Festival starter (10 Spirit Stones): 45s firecracker & red-gold spark show with crackle SFX " +
                "(+10 Permanent Fortune, instantly unlocking the Spring Chat Bubble; zero RNG, zero currency drop).";
            var info = SampleShopInfo();
            foreach (var (id, grantMode) in new[]
                     {
                         (SpiritShopModels.GoodsSpringBundle401, SpiritShopModels.GrantModeAll),
                         (SpiritShopModels.GoodsSpringChoice402, SpiritShopModels.GrantModeChooseOne),
                     })
            {
                var goods = TableText.Describe(new global::SpiritShopGoodsView
                {
                    GoodsId = id,
                    TabId = SpiritShopModels.TabFestival,
                    CurrencyType = SpiritShopModels.CurrencyDiamond,
                    UnitPrice = 180,
                    OriginalPrice = 300,
                    MaxBuyPerRequest = 1,
                    GrantMode = grantMode,
                }, new SpiritShopGoodsTable { Id = id, Name = "商品" + id, Description = longest });
                foreach (uint item in new uint[] { 3408, 3412, 3411, 3405 })
                    goods.Items.Add(new global::SpiritShopItemEntry { ItemConfigId = item, ItemCount = 3, Bound = true });
                info.Goods.Add(goods);
            }

            var net = new FakeTransport { Responder = (_, __) => (new global::GetSpiritShopInfoResponse { Info = info.Clone() }, null) };
            object conn = new object();
            using var client = new SpiritShopClient(net, () => conn, () => 10f);
            var host = new GameObject("SpiritShopConfirmTest", typeof(RectTransform), typeof(Canvas));
            SpiritShopWindow window = null;
            try
            {
                window = new SpiritShopWindow(host.transform, portraitMode: portrait);
                window.Bind(client);
                window.Show(SpiritShopModels.TabFestival);
                net.Flush();

                RectTransform Open(uint goodsId)
                {
                    window.Root.GetComponentsInChildren<Button>().Single(b => b.name == "SpiritShopBuy_" + goodsId).onClick.Invoke();
                    var area = (RectTransform)window.Root.Find("SpiritShopConfirmOverlay/SpiritShopConfirmFrame/SpiritShopConfirmChoices");
                    Assert.IsTrue(area.gameObject.activeInHierarchy);
                    foreach (var text in window.Root.GetComponentsInChildren<TMP_Text>().Where(t => t.text.Contains("</")))
                        Assert.IsTrue(text.richText, "tags would be shown as text: " + text.text);
                    return area;
                }

                var body = Open(SpiritShopModels.GoodsSpringBundle401);
                var description = body.GetComponentsInChildren<TMP_Text>().Single();
                Assert.AreEqual(longest, description.text);
                Assert.That(description.GetPreferredValues(longest, body.rect.width, 0f).y, Is.LessThanOrEqualTo(body.rect.height));

                var choices = Open(SpiritShopModels.GoodsSpringChoice402).GetComponentsInChildren<Button>();
                Assert.AreEqual(4, choices.Length);
                foreach (var choice in choices)
                {
                    var rect = (RectTransform)choice.transform;
                    Assert.That(rect.anchoredPosition.x + rect.rect.width, Is.LessThanOrEqualTo(body.rect.width), choice.name);
                }
            }
            finally
            {
                window?.Dispose();
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void V2_ChooseOneQuoteAndBuy_SendsChosenIndexAndSingleExpectedItem()
        {
            const ulong startMs = 1801756800000UL;
            const ulong endMs = 1803139199000UL;
            var info = SampleShopInfo(diamond: 500, bindDiamond: 0);
            info.ServerTimeMs = startMs;

            var g401 = TableText.Describe(new global::SpiritShopGoodsView
            {
                GoodsId = SpiritShopModels.GoodsSpringBundle401,
                TabId = SpiritShopModels.TabFestival,
                SortOrder = 1,
                CurrencyType = SpiritShopModels.CurrencyDiamond,
                UnitPrice = 180,
                OriginalPrice = 300,
                MaxBuyPerRequest = 1,
                GrantMode = SpiritShopModels.GrantModeAll,
                StartTimeMs = startMs,
                EndTimeMs = endMs,
                MinLevel = 10,
                LimitCount = 1,
                LimitGroupId = SpiritShopModels.StarterLimitGroupId,
                LimitGroupWeight = 120,
            }, new SpiritShopGoodsTable { Id = SpiritShopModels.GoodsSpringBundle401, Name = "新春四喜大礼盒" });
            g401.Items.Add(new global::SpiritShopItemEntry { ItemConfigId = 3001, ItemCount = 60, Bound = true });
            g401.Items.Add(new global::SpiritShopItemEntry { ItemConfigId = 3002, ItemCount = 60, Bound = true });
            g401.Items.Add(new global::SpiritShopItemEntry { ItemConfigId = 3405, ItemCount = 2, Bound = true });
            g401.Items.Add(new global::SpiritShopItemEntry { ItemConfigId = 3402, ItemCount = 1, Bound = true });
            info.Goods.Add(g401);

            var g402 = TableText.Describe(new global::SpiritShopGoodsView
            {
                GoodsId = SpiritShopModels.GoodsSpringChoice402,
                TabId = SpiritShopModels.TabFestival,
                SortOrder = 2,
                CurrencyType = SpiritShopModels.CurrencyDiamond,
                UnitPrice = 120,
                OriginalPrice = 180,
                MaxBuyPerRequest = 1,
                GrantMode = SpiritShopModels.GrantModeChooseOne,
                StartTimeMs = startMs,
                EndTimeMs = endMs,
                MinLevel = 10,
                LimitCount = 2,
            }, new SpiritShopGoodsTable { Id = SpiritShopModels.GoodsSpringChoice402, Name = "新春秘宝自选匣" });
            g402.Items.Add(new global::SpiritShopItemEntry { ItemConfigId = 3408, ItemCount = 1, Bound = true });
            g402.Items.Add(new global::SpiritShopItemEntry { ItemConfigId = 3412, ItemCount = 1, Bound = true });
            g402.Items.Add(new global::SpiritShopItemEntry { ItemConfigId = 3411, ItemCount = 1, Bound = true });
            g402.Items.Add(new global::SpiritShopItemEntry { ItemConfigId = 3405, ItemCount = 3, Bound = true });
            info.Goods.Add(g402);

            Assert.IsTrue(SpiritShopModels.HasTabGoods(info, SpiritShopModels.TabFestival));
            Assert.AreEqual("6折", SpiritShopModels.ComputeDiscountLabel(180, 300));
            Assert.AreEqual("6.7折", SpiritShopModels.ComputeDiscountLabel(120, 180));
            Assert.AreEqual(string.Empty, SpiritShopModels.ComputeDiscountLabel(180, 0));
            Assert.IsFalse(SpiritShopPurchaseQuote.Of(g401, chosenItemIndex: 1).IsValid);
            Assert.IsFalse(SpiritShopPurchaseQuote.Of(g402, chosenItemIndex: 4).IsValid);

            var net = new FakeTransport();
            object conn = new object();
            float now = 10f;
            global::BuySpiritShopGoodsRequest sent = null;
            net.Responder = (msgId, req) =>
            {
                if (msgId == MessageIds.GetSpiritShopInfo)
                    return (new global::GetSpiritShopInfoResponse { Info = info.Clone() }, null);
                sent = (global::BuySpiritShopGoodsRequest)req;
                return (new global::BuySpiritShopGoodsResponse { Info = info.Clone() }, null);
            };

            using var client = new SpiritShopClient(net, () => conn, () => now);
            client.RequestInfo(force: true);
            net.Flush();

            // 单调时钟推进 5 秒：EstimatedServerNowMs 精准前进 5000ms，不信本机系统时间
            now += 5f;
            Assert.AreEqual(startMs + 5000UL, client.EstimatedServerNowMs);
            Assert.That(SpiritShopModels.FormatRemainingTime(endMs, client.EstimatedServerNowMs), Does.StartWith("剩余 15天"));

            // 自选匣选择下标 2（灵宠幻化符 3411 x1）
            var quote = client.QuoteFor(SpiritShopModels.GoodsSpringChoice402, chosenItemIndex: 2);
            Assert.IsTrue(quote.IsValid);
            Assert.AreEqual(2u, quote.ChosenItemIndex);
            Assert.AreEqual(1, quote.Items.Count);
            Assert.AreEqual(3411u, quote.Items[0].ItemConfigId);

            bool ok = false;
            Assert.IsTrue(client.BuyGoods(quote, 1, r => ok = r));
            net.Flush();

            Assert.IsTrue(ok);
            Assert.IsNotNull(sent);
            Assert.AreEqual(2u, sent.ChosenItemIndex);
            Assert.AreEqual(1, sent.ExpectedItems.Count);
            Assert.AreEqual(3411u, sent.ExpectedItems[0].ItemConfigId);
            Assert.IsTrue(sent.ExpectedItems[0].Bound);

            // 模拟服务器时间跨过 endMs：本地即时拦截 SaleEnded 并自动触发货架刷新
            now += (float)((endMs - startMs) / 1000.0) + 2f;
            Assert.AreEqual("活动已结束", SpiritShopModels.FormatRemainingTime(endMs, client.EstimatedServerNowMs));
            int callsBefore = net.Calls.Count;
            Assert.IsFalse(client.BuyGoods(quote, 1));
            Assert.IsTrue(client.StatusIsError);
            Assert.Greater(net.Calls.Count, callsBefore, "Expired festival goods must trigger shelf refresh.");
        }

        [Test]
        public void HighEnhanceGoods205To207AreHiddenUntilHighEnhanceUnlocked()
        {
            var info = SampleShopInfo();
            info.Goods.Add(TableText.Describe(new global::SpiritShopGoodsView
            {
                GoodsId = SpiritShopModels.GoodsRefineTalisman60,
                TabId = SpiritShopModels.TabAdvancement,
                SortOrder = 50,
                CurrencyType = SpiritShopModels.CurrencyDiamond,
                UnitPrice = 60,
            }, new SpiritShopGoodsTable { Id = SpiritShopModels.GoodsRefineTalisman60, Name = "天工淬灵符（60枚）" }));
            info.Goods.Add(TableText.Describe(new global::SpiritShopGoodsView
            {
                GoodsId = SpiritShopModels.GoodsRefineTalisman300,
                TabId = SpiritShopModels.TabAdvancement,
                SortOrder = 60,
                CurrencyType = SpiritShopModels.CurrencyDiamond,
                UnitPrice = 300,
            }, new SpiritShopGoodsTable { Id = SpiritShopModels.GoodsRefineTalisman300, Name = "天工淬灵符匣（300枚）" }));
            info.Goods.Add(TableText.Describe(new global::SpiritShopGoodsView
            {
                GoodsId = SpiritShopModels.GoodsRefineStoneSupply60,
                TabId = SpiritShopModels.TabAdvancement,
                SortOrder = 70,
                CurrencyType = SpiritShopModels.CurrencyDiamond,
                UnitPrice = 60,
            }, new SpiritShopGoodsTable { Id = SpiritShopModels.GoodsRefineStoneSupply60, Name = "百炼石补给包（60枚）" }));

            Assert.IsTrue(SpiritShopModels.IsHighEnhanceGoods(SpiritShopModels.GoodsRefineTalisman60));
            Assert.IsTrue(SpiritShopModels.IsHighEnhanceGoods(SpiritShopModels.GoodsRefineTalisman300));
            Assert.IsTrue(SpiritShopModels.IsHighEnhanceGoods(SpiritShopModels.GoodsRefineStoneSupply60));
            Assert.IsFalse(SpiritShopModels.IsHighEnhanceGoods(SpiritShopModels.GoodsStarGuaranteeCharm));

            var lockedTab = SpiritShopModels.CollectGoodsForTab(info, SpiritShopModels.TabAdvancement, highEnhanceUnlocked: false);
            Assert.AreEqual(1, lockedTab.Count);
            Assert.AreEqual(SpiritShopModels.GoodsStarGuaranteeCharm, lockedTab[0].GoodsId);

            var unlockedTab = SpiritShopModels.CollectGoodsForTab(info, SpiritShopModels.TabAdvancement, highEnhanceUnlocked: true);
            Assert.AreEqual(4, unlockedTab.Count);
            Assert.AreEqual(SpiritShopModels.GoodsStarGuaranteeCharm, unlockedTab[0].GoodsId);
            Assert.AreEqual(SpiritShopModels.GoodsRefineTalisman60, unlockedTab[1].GoodsId);
            Assert.AreEqual(SpiritShopModels.GoodsRefineTalisman300, unlockedTab[2].GoodsId);
            Assert.AreEqual(SpiritShopModels.GoodsRefineStoneSupply60, unlockedTab[3].GoodsId);
        }
    }
}
