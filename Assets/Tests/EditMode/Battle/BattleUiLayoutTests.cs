using System.Collections.Generic;
using System;
using System.Linq;
using System.Reflection;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using MmorpgClient.UI.Ugui;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.World.Tianyong;
using NUnit.Framework;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Battle
{
    /// <summary>
    /// 战斗画布可见区(Expand)× HUD 可交互控件:任何常见分辨率下按钮矩形都必须落在可见设计区内。
    /// 对照用例说明旧的 MatchWidthOrHeight 0.5 在 1920×1080 会把「取消自动」裁出屏。
    /// </summary>
    public sealed class BattleUiLayoutTests
    {
        private static readonly (float w, float h)[] Resolutions =
        {
            (2560f, 1080f), // 设计分辨率
            (1920f, 1080f), // 最常见桌面
            (1920f, 1200f), // 16:10
            (2340f, 1080f), // 手机 19.5:9
            (1280f, 720f),
            (1366f, 768f),
            (2560f, 1440f),
            (3440f, 1440f), // 更宽:横向多出空间
        };

        [Test]
        public void Expand_VisibleRect_AlwaysCoversWholeDesignArea()
        {
            foreach (var (w, h) in Resolutions)
            {
                var visible = BattleUiLayout.VisibleDesignRect(w, h);
                var design = new Rect(0f, 0f, QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
                Assert.IsTrue(BattleUiLayout.Contains(visible, design), $"{w}×{h}:Expand 下设计面应整体可见,实际 {visible}");
            }
        }

        [Test]
        public void AllInteractiveHudRects_AreInsideVisibleArea_AtEveryResolution()
        {
            var rects = BattleUiLayout.InteractiveRects();
            Assert.Greater(rects.Count, 12);
            foreach (var (w, h) in Resolutions)
            {
                var visible = BattleUiLayout.VisibleDesignRect(w, h);
                foreach (var (name, rect) in rects)
                {
                    Assert.IsTrue(BattleUiLayout.Contains(visible, rect), $"{w}×{h}:{name} {rect} 超出可见区 {visible}");
                    Assert.IsTrue(BattleUiLayout.Contains(new Rect(0f, 0f, QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight), rect),
                        $"{name} {rect} 超出设计面");
                }
            }
        }

        [Test]
        public void FivePlayerPartyRendersAllCardsWithoutOverlapAndDimsTheDeadMember()
        {
            var fixture = new GameObject("FivePlayerPartyTest", typeof(RectTransform), typeof(Canvas));
            var party = new BattlePartyCards(fixture.transform);
            try
            {
                var members = new List<BattleActorState>();
                for (ulong id = 1; id <= 5; id++)
                    members.Add(new BattleActorState
                    {
                        ActorId = id, ActorType = eBattleActorType.BattleActorTypePlayer,
                        MaxHealth = 100, MaxMana = 50, IsDead = id == 5,
                        Attributes = new BaseAttributesComp { Health = id == 5 ? 0UL : 100UL, Mana = 50 },
                    });
                party.Refresh(members, id => new BattleTileInfo { Name = $"队员{id}", IsSelf = id == 1 });

                Assert.AreEqual(5, party.Count);
                var root = fixture.transform.Find("PartyCards");
                Assert.AreEqual(5, root.childCount);
                var visible = BattleUiLayout.VisibleDesignRect(1920f, 1080f);
                for (int i = 0; i < members.Count; i++)
                {
                    var card = (RectTransform)root.Find("Card_" + members[i].ActorId);
                    var expected = BattlePartyCards.CardRect(i);
                    Assert.AreEqual(new Vector2(expected.x, -expected.y), card.anchoredPosition);
                    Assert.AreEqual(new Vector2(expected.width, expected.height), card.sizeDelta);
                    Assert.IsTrue(BattleUiLayout.Contains(visible, expected));
                    if (i > 0) Assert.IsFalse(BattlePartyCards.CardRect(i - 1).Overlaps(expected));
                }
                Assert.AreEqual(0.45f, root.Find("Card_5").GetComponent<CanvasGroup>().alpha);
            }
            finally
            {
                party.Clear();
                UnityEngine.Object.DestroyImmediate(fixture);
            }
        }

        [Test]
        public void LegacyMatchWidthOrHeight_WouldClipCancelAutoAt1080p()
        {
            // 复审证据:1920×1080、match 0.5 → scale 0.866,画布宽 2217,两侧各裁 171.5px
            var visible = BattleUiLayout.VisibleDesignRectMatchWidthOrHeight(1920f, 1080f, 0.5f);
            Assert.AreEqual(171.5f, visible.xMin, 1f);
            var cancelAuto = BattleCommandRing.AutoKeyRect((int)AutoBattleCommand.CancelAuto);
            Assert.IsFalse(BattleUiLayout.Contains(visible, cancelAuto), "旧模式下「取消自动」应当被裁出屏(这就是要改 Expand 的原因)");
            var defend = BattleCommandRing.ButtonRect((int)BattleCommand.Defend);
            Assert.IsFalse(BattleUiLayout.Contains(visible, defend));
        }

        [Test]
        public void HudBands_DoNotOverlapEachOther()
        {
            // 顶部带:行动预告条底边 ≤ HudTopBand;底部带:确认条顶边 ≥ HudBottomBand;自动三键/命令环不压舞台横向区
            float orderBottom = BattleActionOrderBar.Top + BattleActionOrderBar.TileHeight;
            Assert.LessOrEqual(orderBottom, BattleStage.HudTopBand);
            Assert.GreaterOrEqual(BattleScreen.ConfirmRect.yMin, BattleStage.HudBottomBand);
            Assert.GreaterOrEqual(BattleScreen.CancelRect.yMin, BattleStage.HudBottomBand);
            Assert.GreaterOrEqual(BattleScreen.TargetHintRect.yMin, BattleStage.HudBottomBand);

            // 预告条满排仍保持原总宽,两侧让开中央计时环。
            var first = BattleActionOrderBar.TileRect(BattleActionOrderBar.MaxTiles, 0);
            var last = BattleActionOrderBar.TileRect(BattleActionOrderBar.MaxTiles, BattleActionOrderBar.MaxTiles - 1);
            Assert.AreEqual(1476f, BattleActionOrderBar.FullWidth);
            Assert.AreEqual(BattleActionOrderBar.FullWidth, last.xMax - first.xMin);
            Assert.GreaterOrEqual(first.xMin - BattleActionOrderBar.NameHorizontalPadding, BattleScreen.LogButtonRect.xMax);
            Assert.LessOrEqual(last.xMax + BattleActionOrderBar.NameHorizontalPadding, BattlePartyCards.CardRect(0).xMin);
            Assert.AreEqual(QdaoUguiTheme.DesignWidth * 0.5f, BattleScreen.TimerRect.center.x);
            Assert.LessOrEqual(BattleScreen.TimerRect.yMax, BattleStage.HudTopBand);
        }

        [Test]
        public void ActionOrder_NamesAndHighlights_ClearCentralCountdown_ForEveryCount()
        {
            for (int count = 1; count <= BattleActionOrderBar.MaxTiles; count++)
            {
                float previousRight = float.NegativeInfinity;
                for (int index = 0; index < count; index++)
                {
                    var tile = BattleActionOrderBar.TileRect(count, index);
                    Assert.GreaterOrEqual(tile.xMin, previousRight, $"{count}人:行动次序[{index}]不能倒排或重叠");
                    previousRight = tile.xMax;
                    var name = new Rect(tile.xMin - BattleActionOrderBar.NameHorizontalPadding,
                        tile.yMin + BattleActionOrderBar.TileWidth + 2f,
                        tile.width + 2f * BattleActionOrderBar.NameHorizontalPadding, 20f);
                    foreach (float scale in new[] { 1f, BattleActionOrderBar.HighlightScale })
                    {
                        // 高亮以瓦片中心缩放,名字也随瓦片一起放大。
                        var scaledTile = ScaleAround(tile, tile.center, scale);
                        var scaledName = ScaleAround(name, tile.center, scale);
                        Assert.IsFalse(scaledTile.Overlaps(BattleScreen.TimerRect),
                            $"{count}人:行动头像[{index}]倍率{scale}遮住计时环");
                        Assert.IsFalse(scaledName.Overlaps(BattleScreen.TimerRect),
                            $"{count}人:行动名字[{index}]倍率{scale}遮住倒计时秒数");
                        Assert.LessOrEqual(scaledTile.yMax, BattleStage.HudTopBand,
                            $"{count}人:高亮头像[{index}]侵入舞台");
                    }
                }
            }
        }

        private static Rect ScaleAround(Rect rect, Vector2 pivot, float scale)
        {
            Vector2 min = pivot + (rect.min - pivot) * scale;
            Vector2 max = pivot + (rect.max - pivot) * scale;
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        [Test]
        public void ChannelBanner_ClearOfToastAndLeftColumn()
        {
            // 直连横幅 /「重新连接」常驻在战斗层;toast 层在其上,同位会叠字 —— 恰在最需要看清连接状态时两段都看不清。
            // 左列(战斗记录面板 / 未行动)、计时环、右上角色卡、行动预告条同理不能压
            var others = new List<(string name, Rect rect)>
            {
                ("toast", BattleUiRoot.ToastRect),
                ("战斗记录面板", BattleLogPanel.PanelRect),
                ("未行动", BattleScreen.PendingTextRect),
                ("计时环", BattleScreen.TimerRect),
            };
            for (int i = 0; i < BattleActionOrderBar.MaxTiles; i++)
                others.Add(($"行动预告条[{i}]", BattleActionOrderBar.TileRect(BattleActionOrderBar.MaxTiles, i)));
            for (int i = 0; i < BattlePartyCards.MaxCards; i++)
                others.Add(($"角色卡[{i}]", BattlePartyCards.CardRect(i)));

            foreach (var (name, rect) in others)
            {
                Assert.IsFalse(BattleScreen.ChannelBannerRect.Overlaps(rect),
                    $"直连横幅 {BattleScreen.ChannelBannerRect} 压住了{name} {rect}");
                Assert.IsFalse(BattleScreen.ReconnectRect.Overlaps(rect),
                    $"「重新连接」{BattleScreen.ReconnectRect} 压住了{name} {rect}");
            }
            Assert.IsFalse(BattleScreen.ChannelBannerRect.Overlaps(BattleScreen.ReconnectRect), "横幅与「重新连接」互压");
            Assert.IsTrue(BattleUiLayout.Contains(new Rect(0f, 0f, QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight),
                BattleScreen.ChannelBannerRect), "直连横幅超出设计面");
        }

        [TestCase(2, 2)]
        [TestCase(24, 4)]
        public void ResultRewards_OverflowCanReachLastRow_AndShowStartsAtTop(int gainedCount, int consumedCount)
        {
            var fixture = new GameObject("BattleResultScrollTest", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            BattleResultPanel panel = null;
            try
            {
                var canvas = fixture.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                ((RectTransform)fixture.transform).sizeDelta = new Vector2(QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
                panel = new BattleResultPanel(fixture.transform, null);
                var root = fixture.transform.Find("BattleResultPanel");
                var viewport = (RectTransform)root.Find("RowsViewport");
                var scroll = viewport.GetComponent<ScrollRect>();
                Assert.NotNull(viewport.GetComponent<RectMask2D>());
                Assert.IsTrue(viewport.GetComponent<Graphic>().raycastTarget, "空白区域也能接收滚轮和拖动");
                Assert.AreNotSame(viewport, scroll.content, "固定视口与可增长内容必须分离");
                Assert.AreEqual(360f, viewport.rect.height);
                Assert.IsTrue(scroll.vertical);
                Assert.IsFalse(scroll.horizontal);
                Assert.AreEqual(ScrollRect.MovementType.Clamped, scroll.movementType);

                // 模拟上一场留下的滚动位置，展示新结算时必须回到顶部。
                scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 1000f);
                scroll.content.anchoredPosition = new Vector2(0f, 200f);
                scroll.velocity = new Vector2(0f, 100f);
                var settlement = new BattleSettlementData();
                for (uint currency = 0; currency < 3; currency++)
                    settlement.CurrencyGains.Add(new BattleCurrencyGain { CurrencyType = currency, Amount = 1 });
                for (uint item = 0; item < gainedCount; item++)
                    settlement.ItemsGained.Add(new BattleItemEntry { ItemTableId = 1000 + item, Count = 1 });
                for (uint item = 0; item < consumedCount; item++)
                    settlement.ItemsConsumed.Add(new BattleItemEntry { ItemTableId = 2000 + item, Count = 1 });
                panel.Show(new BattleEndS2C { Settlement = settlement }, 0);
                Canvas.ForceUpdateCanvases();

                int rowCount = BattleResultPanel.BuildRewardLines(settlement).Count;
                Assert.AreEqual(rowCount * 44f, scroll.content.rect.height);
                Assert.Greater(scroll.content.rect.height, viewport.rect.height);
                Assert.AreEqual(Vector2.zero, scroll.content.anchoredPosition);
                Assert.AreEqual(Vector2.zero, scroll.velocity);
                Assert.AreEqual(1f, scroll.verticalNormalizedPosition, 0.001f);

                scroll.verticalNormalizedPosition = 0f;
                var lastRow = (RectTransform)scroll.content.Find("Row" + (rowCount - 1));
                var bottom = viewport.InverseTransformPoint(lastRow.TransformPoint(lastRow.rect.min));
                Assert.AreEqual(viewport.rect.yMin, bottom.y, 0.01f, "滚到底部能完整看到最后一行战后状态");
            }
            finally
            {
                panel?.Hide();
                UnityEngine.Object.DestroyImmediate(fixture);
            }
        }

        private static readonly MethodInfo TweenTick = typeof(MmorpgClient.UI.Ugui.Tweening.RealtimeTween)
            .GetMethod("UpdateAll", BindingFlags.Static | BindingFlags.NonPublic);

        private static void AdvanceTweens(float seconds)
        {
            for (; seconds > 0f; seconds -= 0.05f)
            {
                float step = Mathf.Min(seconds, 0.05f);
                TweenTick.Invoke(null, new object[] { step, step });
            }
        }

        [Test]
        public void LiveResult_ReturnsToSceneByItself_RecoveredResultWaitsForPlayer()
        {
            var fixture = new GameObject("BattleResultAutoReturnTest", typeof(RectTransform), typeof(Canvas));
            fixture.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            // 两个面板各挂一个父节点:同一面板第二次展示会 Destroy 上次的奖励行,EditMode 下 Destroy 会报错。
            var liveParent = new GameObject("Live", typeof(RectTransform)).transform;
            var recoveredParent = new GameObject("Recovered", typeof(RectTransform)).transform;
            liveParent.SetParent(fixture.transform, false);
            recoveredParent.SetParent(fixture.transform, false);
            BattleResultPanel live = null, recovered = null;
            try
            {
                int liveConfirms = 0, recoveredConfirms = 0;
                live = new BattleResultPanel(liveParent, () => liveConfirms++);
                var liveLabel = liveParent.Find("BattleResultPanel/ConfirmPlate").GetComponentInChildren<TMPro.TMP_Text>();
                live.Show(new BattleEndS2C { Settlement = new BattleSettlementData() }, 0);

                // 奖励飞完、确认键淡入后开始倒数
                for (float waited = 0f; liveLabel.text == BattleResultPanel.LiveConfirmText && waited < 10f; waited += 0.05f)
                    AdvanceTweens(0.05f);
                Assert.AreEqual("返回场景(3)", liveLabel.text);
                AdvanceTweens(BattleResultPanel.AutoReturnSeconds - 0.3f);
                Assert.AreEqual(0, liveConfirms, "倒计时没走完不能提前回场景");
                AdvanceTweens(0.6f);
                Assert.AreEqual(1, liveConfirms, "倒计时走完自动返回场景,不用玩家点");
                AdvanceTweens(5f);
                Assert.AreEqual(1, liveConfirms, "只自动确认一次");

                recovered = new BattleResultPanel(recoveredParent, () => recoveredConfirms++);
                var recoveredLabel = recoveredParent.Find("BattleResultPanel/ConfirmPlate").GetComponentInChildren<TMPro.TMP_Text>();
                recovered.ShowRecovered(new PlayerBattleResult { BattleId = 1 });
                AdvanceTweens(10f);
                Assert.AreEqual(0, recoveredConfirms, "补弹的结果玩家已经在场景里,等玩家点「知道了」");
                Assert.AreEqual(BattleResultPanel.RecoveredConfirmText, recoveredLabel.text);
            }
            finally
            {
                live?.Hide();
                recovered?.Hide();
                UnityEngine.Object.DestroyImmediate(fixture);
                AdvanceTweens(0.05f); // 清掉已作废的补间
            }
        }

        [Test]
        public void LiveResult_WithCoreSettlement_StillAutoReturns_AndDetailWaitsForPlayer()
        {
            var fixture = new GameObject("BattleResultCoreSettlementAutoReturnTest", typeof(RectTransform), typeof(Canvas));
            fixture.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var autoParent = new GameObject("Auto", typeof(RectTransform)).transform;
            var detailParent = new GameObject("Detail", typeof(RectTransform)).transform;
            autoParent.SetParent(fixture.transform, false);
            detailParent.SetParent(fixture.transform, false);
            BattleResultPanel autoPanel = null, detailPanel = null;
            try
            {
                int autoConfirms = 0, detailConfirms = 0;
                autoPanel = new BattleResultPanel(autoParent, () => autoConfirms++);
                var autoLabel = autoParent.Find("BattleResultPanel/ConfirmPlate").GetComponentInChildren<TMPro.TMP_Text>();
                autoPanel.Show(new BattleEndS2C { Settlement = new BattleSettlementData() }, 0, coreSettlementVisible: true);
                for (float waited = 0f; autoLabel.text == BattleResultPanel.LiveConfirmText && waited < 10f; waited += 0.05f)
                    AdvanceTweens(0.05f);
                Assert.AreEqual("返回场景(3)", autoLabel.text, "嵌入核心结算块不应隐式关掉 Show 的自动倒计时");
                AdvanceTweens(BattleResultPanel.AutoReturnSeconds + 0.5f);
                Assert.AreEqual(1, autoConfirms);

                detailPanel = new BattleResultPanel(detailParent, () => detailConfirms++);
                var detailLabel = detailParent.Find("BattleResultPanel/ConfirmPlate").GetComponentInChildren<TMPro.TMP_Text>();
                detailPanel.ShowDetail(new BattleEndS2C { Settlement = new BattleSettlementData() }, 0, coreSettlementVisible: true);
                AdvanceTweens(10f);
                Assert.AreEqual(0, detailConfirms, "从场景浮条主动点「详情」展开后不自动关窗");
                Assert.AreEqual(BattleResultPanel.DetailConfirmText, detailLabel.text);
            }
            finally
            {
                autoPanel?.Hide();
                detailPanel?.Hide();
                UnityEngine.Object.DestroyImmediate(fixture);
                AdvanceTweens(0.05f);
            }
        }

        [Test]
        public void BattleResultBannerModel_SummarizesRewardsLevelUpAndQuickActions()
        {
            var victory = new BattleEndS2C
            {
                BattleId = 1001UL,
                Outcome = eBattleOutcome.BattleOutcomeSideAWin,
                LevelBefore = 1u,
                LevelAfter = 4u,
                ExpGain = 1000UL,
                SilverGain = 320UL,
                ItemsMailed = true,
                MaterialCreditUnitsAdded = 5u,
                MaterialTradableUnitsAdded = 1u,
                SeasonSealPointsAdded = 2u,
                Settlement = new BattleSettlementData
                {
                    BattleId = 1001UL,
                    Outcome = eBattleOutcome.BattleOutcomeSideAWin,
                    PlayerTeamIndex = 0u,
                    TotalRounds = 3u,
                    ExpGain = 800UL,
                    GoldGain = 200UL,
                    ItemsGained = { new BattleItemEntry { ItemTableId = 2001u, Count = 2u } },
                },
            };
            var summary = BattleResultBannerModel.Build(victory, fallbackTeamIndex: 0u);
            Assert.AreEqual(BattleResultBannerOutcomeKind.Victory, summary.OutcomeKind);
            Assert.AreEqual("胜 利", summary.Title);
            Assert.AreEqual("共 3 回合", summary.Subtitle);
            StringAssert.Contains("升级 Lv.1→Lv.4", summary.SummaryLine);
            StringAssert.Contains("经验 +1000", summary.SummaryLine);
            StringAssert.Contains("银两 +320", summary.SummaryLine);
            StringAssert.Contains("道具 ×2(邮件)", summary.SummaryLine);
            StringAssert.Contains("材料 +5(含可交易1)", summary.SummaryLine);
            StringAssert.Contains("赛季印 +2", summary.SummaryLine);
            Assert.AreEqual(BattleResultQuickActionKind.AllocateAttributes, summary.QuickActionKind);
            Assert.AreEqual("前往加点", summary.QuickActionLabel);

            victory.Settlement.TrialFacts = new BattleTrialJournalFacts { JournalEntryId = 105u };
            var trialSummary = BattleResultBannerModel.Build(victory, 0u);
            Assert.AreEqual(BattleResultQuickActionKind.OpenTrialJournal, trialSummary.QuickActionKind);
            Assert.AreEqual(105u, trialSummary.TrialJournalEntryId);

            victory.Settlement.TacticalPuzzleContext = new TacticalPuzzleBattleContext { PuzzleId = 77UL };
            var puzzleSummary = BattleResultBannerModel.Build(victory, 0u);
            Assert.AreEqual(BattleResultQuickActionKind.OpenDetailForPuzzle, puzzleSummary.QuickActionKind);

            var festivalSummary = BattleResultBannerModel.Build(new BattleEndS2C
            {
                BattleId = 1002UL,
                Outcome = eBattleOutcome.BattleOutcomeSideAWin,
                Settlement = new BattleSettlementData { Outcome = eBattleOutcome.BattleOutcomeSideAWin, PlayerTeamIndex = 0u, TotalRounds = 5u },
            }, 0u, isFestivalBeast: true);
            Assert.AreEqual(BattleResultQuickActionKind.OpenDetailForFestival, festivalSummary.QuickActionKind);

            var voidSummary = BattleResultBannerModel.Build(new BattleEndS2C
            {
                BattleId = 1003UL,
                Outcome = eBattleOutcome.BattleOutcomeVoid,
                Settlement = new BattleSettlementData { Outcome = eBattleOutcome.BattleOutcomeVoid },
            }, 0u);
            Assert.AreEqual(BattleResultBannerOutcomeKind.Void, voidSummary.OutcomeKind);
            Assert.AreEqual(BattleResultBannerModel.VoidTitle, voidSummary.Title);
            Assert.AreEqual(BattleResultBannerModel.VoidSummaryLine, voidSummary.SummaryLine);
            Assert.AreEqual(BattleResultQuickActionKind.None, voidSummary.QuickActionKind);
        }

        [Test]
        public void BattleResultBanner_LayoutSafe_AutoDismisses_AndDetailCancelsCountdown()
        {
            Assert.IsFalse(BattleResultBanner.BannerRect.Overlaps(BattleUiRoot.ToastRect), "战果浮条不能压住全局 toast");
            foreach (var (w, h) in Resolutions)
            {
                var visible = BattleUiLayout.VisibleDesignRect(w, h);
                Assert.IsTrue(BattleUiLayout.Contains(visible, BattleResultBanner.BannerRect),
                    $"{w}×{h}:战果浮条超出可见设计区 {visible}");
            }

            var fixture = new GameObject("BattleResultBannerTest", typeof(RectTransform), typeof(Canvas));
            fixture.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            BattleResultBanner banner = null;
            try
            {
                int dismissed = 0, openedDetail = 0, quickCalls = 0;
                BattleResultQuickActionKind quickKind = BattleResultQuickActionKind.None;
                uint quickEntry = 0u;
                banner = new BattleResultBanner(fixture.transform,
                    () => dismissed++,
                    () => openedDetail++,
                    (kind, entry) => { quickCalls++; quickKind = kind; quickEntry = entry; });

                var summary = BattleResultBannerModel.Build(new BattleEndS2C
                {
                    BattleId = 2001UL,
                    Outcome = eBattleOutcome.BattleOutcomeSideAWin,
                    LevelBefore = 1u,
                    LevelAfter = 2u,
                    ExpGain = 300UL,
                    Settlement = new BattleSettlementData
                    {
                        Outcome = eBattleOutcome.BattleOutcomeSideAWin,
                        PlayerTeamIndex = 0u,
                        TotalRounds = 2u,
                    },
                }, 0u);

                banner.Show(summary);
                Assert.IsTrue(banner.IsVisible);
                AdvanceTweens(0.25f); // 淡入完进入 3 秒倒计时
                var dismissLabel = fixture.transform.Find("BattleResultBanner/BannerDismissPlate").GetComponentInChildren<TMPro.TMP_Text>();
                Assert.AreEqual("3s", dismissLabel.text);
                AdvanceTweens(BattleResultBanner.AutoDismissSeconds - 0.5f);
                Assert.AreEqual(0, dismissed, "倒计时未到点不能提前消失");
                AdvanceTweens(1.2f); // 倒计时 + 淡出完成
                Assert.IsFalse(banner.IsVisible);
                Assert.AreEqual(1, dismissed, "倒计时结束自动淡出并通知宿主");

                // 再次展示后点「详情」，立即隐藏浮条且中止自动淡出回调
                banner.Show(summary);
                AdvanceTweens(0.25f);
                fixture.transform.Find("BattleResultBanner/BannerDetailPlate").GetComponent<Button>().onClick.Invoke();
                Assert.IsFalse(banner.IsVisible);
                Assert.AreEqual(1, openedDetail);
                AdvanceTweens(10f);
                Assert.AreEqual(1, dismissed, "点「详情」后不得再触发自动淡出回调");

                // 快捷按钮回调正确且不触发自动淡出回调
                var trialSummary = new BattleResultBannerSummary(
                    2002UL, BattleResultBannerOutcomeKind.Victory, "胜 利", "共 4 回合", "经验 +500",
                    BattleResultQuickActionKind.OpenTrialJournal, "看试炼志", 105u);
                banner.Show(trialSummary);
                AdvanceTweens(0.25f);
                fixture.transform.Find("BattleResultBanner/BannerQuickActionPlate").GetComponent<Button>().onClick.Invoke();
                Assert.IsFalse(banner.IsVisible);
                Assert.AreEqual(1, quickCalls);
                Assert.AreEqual(BattleResultQuickActionKind.OpenTrialJournal, quickKind);
                Assert.AreEqual(105u, quickEntry);
                AdvanceTweens(10f);
                Assert.AreEqual(1, dismissed);
            }
            finally
            {
                banner?.Hide();
                UnityEngine.Object.DestroyImmediate(fixture);
                AdvanceTweens(0.05f);
            }
        }

        [Test]
        public void ProductionGroundPixels_AndUnitFeet_StayAlignedAcrossAspectRatios()
        {
            var fixture = new GameObject("BattleGroundAlignmentTest");
            var navigationBefore = WorldHudNavigation.Instance;
            bool keyboardBefore = GameplayInputGate.IsKeyboardBlocked;
            bool pointerBefore = GameplayInputGate.IsPointerBlocked;
            try
            {
                new GameObject("EventSystem", typeof(EventSystem)).transform.SetParent(fixture.transform, false);
                var ownerGo = new GameObject("BattleOwner");
                ownerGo.SetActive(false);
                ownerGo.transform.SetParent(fixture.transform, false);
                var owner = ownerGo.AddComponent<BattleUiRoot>();
                owner.enabled = false;
                ownerGo.SetActive(true);
                typeof(BattleUiRoot).GetMethod("BuildCanvas", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(owner, null);
                var canvas = ownerGo.GetComponentInChildren<Canvas>(true);
                canvas.GetComponent<CanvasScaler>().enabled = false;
                canvas.renderMode = RenderMode.WorldSpace;
                var canvasRect = (RectTransform)canvas.transform;
                var layer = canvas.transform.Find("BattleLayer");
                Assert.NotNull(layer);
                Assert.IsNull(layer.Find("BattleLetterbox"), "实景战斗不得铺设不透明黑边");
                Image arenaArt = null;
                foreach (var image in layer.GetComponentsInChildren<Image>(true))
                    if (image.name == "BattleArenaArt") arenaArt = image;
                Assert.IsNull(arenaArt, "实景战斗不得切出专用战斗背景图");

                var shadeTransform = layer.Find("BattleBackdropShade");
                Assert.NotNull(shadeTransform, "BattleLayer 下必须挂载全屏暗色蒙皮");
                Assert.AreEqual(0, shadeTransform.GetSiblingIndex(), "暗色蒙皮必须位于 BattleRoot 之前");
                var shade = shadeTransform.GetComponent<Image>();
                Assert.NotNull(shade);
                Assert.NotNull(shade.sprite, "暗色蒙皮应挂接径向暗角贴图");
                Assert.IsTrue(shade.raycastTarget, "暗色蒙皮必须吸收空白点击防止误触寻路");
                Assert.AreEqual(Vector2.zero, shade.rectTransform.anchorMin);
                Assert.AreEqual(Vector2.one, shade.rectTransform.anchorMax);
                Assert.AreEqual(BattleUiStyle.BattleBackdropEdgeAlpha, shade.color.a, 0.0001f);
                var vignetteTex = shade.sprite.texture;
                float centerAlpha = vignetteTex.GetPixel(vignetteTex.width / 2, vignetteTex.height / 2).a * shade.color.a;
                float cornerAlpha = vignetteTex.GetPixel(0, 0).a * shade.color.a;
                Assert.That(centerAlpha, Is.EqualTo(BattleUiStyle.BattleBackdropShade.a).Within(0.03f));
                Assert.That(cornerAlpha, Is.EqualTo(BattleUiStyle.BattleBackdropEdgeAlpha).Within(0.03f));
                Assert.That(cornerAlpha, Is.GreaterThan(centerAlpha + 0.10f), "四周暗角必须明显深于中心区域");
                Assert.NotNull(layer.GetComponent<GameplayInputBlocker>(), "BattleLayer 激活期间必须锁住大世界输入");

                var baguaTransform = layer.Find("BattleRoot/BattleSceneBagua");
                var screenTransform = layer.Find("BattleRoot/BattleScreen");
                Assert.NotNull(baguaTransform, "BattleRoot 下必须挂载地面八卦祥云阵");
                Assert.NotNull(screenTransform);
                Assert.Less(baguaTransform.GetSiblingIndex(), screenTransform.GetSiblingIndex(), "八卦阵必须位于战斗单位与 HUD 之下");
                var bagua = baguaTransform.GetComponent<Image>();
                Assert.NotNull(bagua);
                Assert.IsFalse(bagua.raycastTarget);
                Assert.NotNull(bagua.sprite, "地面八卦祥云阵贴图必须可加载");
                Assert.AreEqual(BattleUiStyle.BattleBaguaTint, bagua.color);

                layer.gameObject.SetActive(true);
                Assert.IsTrue(GameplayInputGate.IsKeyboardBlocked);
                Assert.IsTrue(GameplayInputGate.IsPointerBlocked);
                var stage = (RectTransform)layer.Find("BattleRoot/BattleScreen/World/Stage");
                Assert.NotNull(stage);
                layer.Find("BattleRoot/BattleScreen").gameObject.SetActive(true);

                foreach (var (width, height) in Resolutions)
                {
                    var visible = BattleUiLayout.VisibleDesignRect(width, height);
                    canvasRect.sizeDelta = visible.size;
                    Canvas.ForceUpdateCanvases();
                    LayoutRebuilder.ForceRebuildLayoutImmediate(canvasRect);
                    foreach (bool mine in new[] { false, true })
                    for (int slot = 0; slot < BattleStage.SlotsPerTeam; slot++)
                    {
                        var foot = BattleStage.SlotPosition(mine, slot);
                        var worldFoot = stage.TransformPoint(new UnityEngine.Vector3(
                            stage.rect.xMin + foot.x, stage.rect.yMax - foot.y, 0f));
                        var localInCanvas = canvasRect.InverseTransformPoint(worldFoot);
                        Assert.IsTrue(canvasRect.rect.Contains(new Vector2(localInCanvas.x, localInCanvas.y)),
                            $"{width}x{height}: team={mine} slot={slot} foot escaped visible battle area");
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(fixture);
                if (WorldHudNavigation.Instance != null && WorldHudNavigation.Instance != navigationBefore)
                    UnityEngine.Object.DestroyImmediate(WorldHudNavigation.Instance.gameObject);
            }
            Assert.That(GameplayInputGate.IsKeyboardBlocked, Is.EqualTo(keyboardBefore));
            Assert.That(GameplayInputGate.IsPointerBlocked, Is.EqualTo(pointerBefore));
        }
    }

    public sealed class BattleUiRootLifecycleTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject _fixture;
        private BattleUiRoot _owner;
        private WorldHudNavigation _navigationBefore;

        [SetUp]
        public void SetUp()
        {
            _navigationBefore = WorldHudNavigation.Instance;
            _fixture = new GameObject("BattleUiRootLifecycleTests");
            new GameObject("EventSystem", typeof(EventSystem)).transform.SetParent(_fixture.transform, false);
            var ownerObject = new GameObject("InactiveBattleOwner");
            ownerObject.transform.SetParent(_fixture.transform, false);
            ownerObject.SetActive(false);
            _owner = ownerObject.AddComponent<BattleUiRoot>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_owner != null) Invoke("OnDestroy");
            if (_fixture != null) UnityEngine.Object.DestroyImmediate(_fixture);
            if (WorldHudNavigation.Instance != null && WorldHudNavigation.Instance != _navigationBefore)
                UnityEngine.Object.DestroyImmediate(WorldHudNavigation.Instance.gameObject);
        }

        [Test]
        public void BindingRepairsStaleFlagsAndReplacesSourcesWithoutDuplicateSubscriptions()
        {
            Set("_clientBound", true); Set("_spectateBound", true);
            Bind(null, null);
            Assert.That(Get<bool>("_clientBound"), Is.False);
            Assert.That(Get<bool>("_spectateBound"), Is.False);

            var firstBattle = new BattleClient(new FakeBattleTransport());
            var firstSpectate = new SpectateClient(new FakeBattleTransport());
            Bind(firstBattle, firstSpectate);
            Bind(firstBattle, firstSpectate);
            Assert.That(Subscribers(firstBattle), Is.EqualTo(1));
            Assert.That(Subscribers(firstSpectate), Is.EqualTo(1));

            // 真实引用仍在但标志丢失时，先解除原订阅再绑定，不能重复订阅。
            Set("_clientBound", false); Set("_spectateBound", false);
            Bind(firstBattle, firstSpectate);
            Assert.That(Subscribers(firstBattle), Is.EqualTo(1));
            Assert.That(Subscribers(firstSpectate), Is.EqualTo(1));

            var nextBattle = new BattleClient(new FakeBattleTransport());
            var nextSpectate = new SpectateClient(new FakeBattleTransport());
            Bind(nextBattle, nextSpectate);
            Assert.That(Subscribers(firstBattle), Is.Zero);
            Assert.That(Subscribers(firstSpectate), Is.Zero);
            Assert.That(Subscribers(nextBattle), Is.EqualTo(1));
            Assert.That(Subscribers(nextSpectate), Is.EqualTo(1));
            Assert.That(_owner.Client, Is.SameAs(nextBattle));
            Assert.That(_owner.Spectate, Is.SameAs(nextSpectate));

            Invoke("OnDisable"); Invoke("OnDisable");
            Assert.That(Subscribers(nextBattle), Is.Zero);
            Assert.That(Subscribers(nextSpectate), Is.Zero);
            Assert.That(_owner.Client, Is.Null);
            Assert.That(_owner.Spectate, Is.Null);
            Invoke("OnEnable");
            Bind(nextBattle, nextSpectate);
            Assert.That(Subscribers(nextBattle), Is.EqualTo(1), "重新启用后能正常恢复绑定");
            Assert.That(Subscribers(nextSpectate), Is.EqualTo(1));
        }

        [Test]
        public void LateDisconnectAfterCanvasDestructionClearsPlaybackAndDoesNotTouchNativeUi()
        {
            Invoke("BuildCanvas");
            Set("_battleOpen", true); Set("_spectateOpen", true);
            Set("_playing", true); Set("_spectatePlaying", true);
            Set("_clientBound", true); Set("_spectateBound", true);
            UnityEngine.Object.DestroyImmediate(Get<GameObject>("_canvasGo"));

            Assert.DoesNotThrow(() => Invoke("HandleDisconnected"));
            Assert.That(_owner.IsBattleLayerVisible, Is.False);
            Assert.That(Get<bool>("_playing"), Is.False);
            Assert.That(Get<bool>("_spectatePlaying"), Is.False);
            Assert.DoesNotThrow(() => Invoke("ResyncOpenBattleScreen"));
            Assert.DoesNotThrow(() => Invoke("RefreshEntryVisibility"));
            Assert.DoesNotThrow(() => Invoke("OnDisable"));
            Assert.DoesNotThrow(() => Invoke("Update"));
            Assert.That(Get<GameObject>("_canvasGo") == null, Is.True, "退出阶段不能重新创建画布");
            Assert.That(Get<bool>("_clientBound"), Is.False);
            Assert.That(Get<bool>("_spectateBound"), Is.False);
        }

        [Test]
        public void BattleEnd_ReturnsToSceneImmediately_WithoutWaitingForSettlementUi_AndKeepsModalDimOff()
        {
            Invoke("BuildCanvas");
            var transport = new FakeBattleTransport { PlayerId = 10001UL };
            var client = new BattleClient(transport);
            Bind(client, null);

            var start = new BattleStartS2C
            {
                BattleId = 3001UL,
                State = new BattleStateS2C
                {
                    BattleId = 3001UL,
                    RoundIndex = 1u,
                    Outcome = eBattleOutcome.BattleOutcomeOngoing,
                    Actors =
                    {
                        new BattleActorState
                        {
                            ActorId = 10001UL,
                            ActorType = eBattleActorType.BattleActorTypePlayer,
                            TeamIndex = 0u,
                            Name = "青云道友",
                            MaxHealth = 1000UL,
                            MaxMana = 300UL,
                            Attributes = new BaseAttributesComp { Health = 1000UL, Mana = 300UL, Speed = 100UL },
                        },
                    },
                    PendingActorIds = { 10001UL },
                },
            };
            transport.PushNotify(MmorpgClient.Net.MessageIds.NotifyBattleStart, start);
            Assert.That(_owner.IsBattleLayerVisible, Is.True, "开战后应进入战斗屏");

            var modalDim = Get<Image>("_modalDim");
            var banner = Get<BattleResultBanner>("_resultBanner");
            var panel = Get<BattleResultPanel>("_resultPanel");
            var end = new BattleEndS2C
            {
                BattleId = 3001UL,
                Outcome = eBattleOutcome.BattleOutcomeSideAWin,
                ExpGain = 666UL,
                Settlement = new BattleSettlementData
                {
                    BattleId = 3001UL,
                    Outcome = eBattleOutcome.BattleOutcomeSideAWin,
                    PlayerTeamIndex = 0u,
                    TotalRounds = 2u,
                    ExpGain = 666UL,
                },
            };
            transport.PushNotify(MmorpgClient.Net.MessageIds.NotifyBattleEnd, end);

            Assert.That(_owner.IsBattleLayerVisible, Is.False, "战斗结束后必须立刻退回场景，不依赖结算 UI");
            Assert.That(Get<GameObject>("_battleLayerGo").activeSelf, Is.False);
            Assert.That(modalDim.gameObject.activeSelf, Is.False, "场景轻量浮条不开启全屏暗罩、不阻挡行走与操作");
            Assert.That(banner.IsVisible, Is.True, "回到场景后展示轻量战果浮条");
            Assert.That(panel.IsVisible, Is.False, "不自动弹出全屏模态结算窗");

            // 点击「详情」展开完整结算窗，才开启 ModalDim，且关闭后收起遮罩
            banner.Root.Find("BannerDetailPlate").GetComponent<Button>().onClick.Invoke();
            Assert.That(banner.IsVisible, Is.False);
            Assert.That(panel.IsVisible, Is.True);
            Assert.That(modalDim.gameObject.activeSelf, Is.True);

            Invoke("OnResultConfirmed");
            Assert.That(panel.IsVisible, Is.False);
            Assert.That(modalDim.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void RankedBattleEnd_ReturnsToSceneImmediately_AndDoesNotCoverRankedCanvasWithModalDim()
        {
            Invoke("BuildCanvas");
            var transport = new FakeBattleTransport { PlayerId = 10001UL };
            var client = new BattleClient(transport);
            Bind(client, null);

            int intercepted = 0;
            Func<BattleEndS2C, uint, bool> onEnd = (end, _) => { intercepted++; return true; };
            Func<PlayerBattleResult, bool> onRec = _ => false;
            MmorpgClient.Game.UiDomainEvents.RegisterRankedSettlementHandlers(onEnd, onRec);
            try
            {
                transport.PushNotify(MmorpgClient.Net.MessageIds.NotifyBattleStart, new BattleStartS2C
                {
                    BattleId = 3002UL,
                    State = new BattleStateS2C
                    {
                        BattleId = 3002UL,
                        RoundIndex = 1u,
                        Outcome = eBattleOutcome.BattleOutcomeOngoing,
                        Actors =
                        {
                            new BattleActorState
                            {
                                ActorId = 10001UL,
                                ActorType = eBattleActorType.BattleActorTypePlayer,
                                TeamIndex = 0u,
                                MaxHealth = 1000UL,
                                Attributes = new BaseAttributesComp { Health = 1000UL },
                            },
                        },
                        PendingActorIds = { 10001UL },
                    },
                });
                Assert.That(_owner.IsBattleLayerVisible, Is.True);

                transport.PushNotify(MmorpgClient.Net.MessageIds.NotifyBattleEnd, new BattleEndS2C
                {
                    BattleId = 3002UL,
                    SeasonId = 1u,
                    Outcome = eBattleOutcome.BattleOutcomeSideAWin,
                    Settlement = new BattleSettlementData
                    {
                        BattleId = 3002UL,
                        Outcome = eBattleOutcome.BattleOutcomeSideAWin,
                        PlayerTeamIndex = 0u,
                        TotalRounds = 3u,
                    },
                });

                Assert.That(intercepted, Is.EqualTo(1));
                Assert.That(_owner.IsBattleLayerVisible, Is.False, "排位终局也必须先收起战斗屏回场景");
                Assert.That(Get<Image>("_modalDim").gameObject.activeSelf, Is.False,
                    "BattleUgui(order 200) 的 ModalDim 绝不能打开盖住 RankedUiRoot(order 188)");
                Assert.That(Get<BattleResultBanner>("_resultBanner").IsVisible, Is.False);
                Assert.That(Get<BattleResultPanel>("_resultPanel").IsVisible, Is.False);
            }
            finally
            {
                MmorpgClient.Game.UiDomainEvents.UnregisterRankedSettlementHandlers(onEnd, onRec);
            }
        }

        [Test]
        public void BattleOpen_HidesWorldActorsAndCityPanels_AndBattleEnd_RestoresWorldActors()
        {
            Invoke("BuildCanvas");
            bool keyboardBefore = GameplayInputGate.IsKeyboardBlocked;
            var transport = new FakeBattleTransport { PlayerId = 10002UL };
            var client = new BattleClient(transport);
            var game = new GameClient("http://127.0.0.1:1");
            game.World.SetRootParent(_fixture.transform);
            var panelOwner = new object();
            bool panelHidden = false;
            CityPanelRegistry.Register(panelOwner, () => panelHidden = true);
            try
            {
                Invoke("BindSources", client, null, game);
                transport.PushNotify(MmorpgClient.Net.MessageIds.NotifyBattleStart, new BattleStartS2C
                {
                    BattleId = 3003UL,
                    State = new BattleStateS2C
                    {
                        BattleId = 3003UL,
                        RoundIndex = 1u,
                        Outcome = eBattleOutcome.BattleOutcomeOngoing,
                        Actors =
                        {
                            new BattleActorState
                            {
                                ActorId = 10002UL,
                                ActorType = eBattleActorType.BattleActorTypePlayer,
                                TeamIndex = 0u,
                                MaxHealth = 1000UL,
                                Attributes = new BaseAttributesComp { Health = 1000UL },
                            },
                        },
                        PendingActorIds = { 10002UL },
                    },
                });

                var battleLayer = Get<GameObject>("_battleLayerGo");
                Assert.That(battleLayer.activeSelf, Is.True);
                var shade = battleLayer.transform.Find("BattleBackdropShade")?.GetComponent<Image>();
                Assert.That(shade, Is.Not.Null);
                Assert.That(shade.color.a, Is.InRange(0.55f, 0.90f));
                Assert.That(battleLayer.transform.Find("BattleRoot/BattleSceneBagua"), Is.Not.Null);
                Assert.That(panelHidden, Is.True, "进战应先收起已注册主城弹窗，防止透过蒙皮露底");
                Assert.That(game.World.Root.gameObject.activeSelf, Is.False, "进战应隐藏大世界实体根");
                Assert.That(GameplayInputGate.IsKeyboardBlocked, Is.True, "进战应锁住大世界输入");

                transport.PushNotify(MmorpgClient.Net.MessageIds.NotifyBattleEnd, new BattleEndS2C
                {
                    BattleId = 3003UL,
                    Outcome = eBattleOutcome.BattleOutcomeSideAWin,
                    Settlement = new BattleSettlementData
                    {
                        BattleId = 3003UL,
                        Outcome = eBattleOutcome.BattleOutcomeSideAWin,
                        PlayerTeamIndex = 0u,
                        TotalRounds = 1u,
                    },
                });

                Assert.That(battleLayer.activeSelf, Is.False);
                Assert.That(game.World.Root.gameObject.activeSelf, Is.True, "战后应立即恢复大世界实体根");
                Assert.That(GameplayInputGate.IsKeyboardBlocked, Is.EqualTo(keyboardBefore));
            }
            finally
            {
                Invoke("BindSources", null, null, null);
                CityPanelRegistry.Unregister(panelOwner);
                game.Dispose();
            }
        }

        private void Bind(BattleClient client, SpectateClient spectate) => Invoke("BindSources", client, spectate, null);
        private void Invoke(string name, params object[] args) => typeof(BattleUiRoot).GetMethod(name, Hidden).Invoke(_owner, args);
        private void Set(string name, object value) => typeof(BattleUiRoot).GetField(name, Hidden).SetValue(_owner, value);
        private T Get<T>(string name) => (T)typeof(BattleUiRoot).GetField(name, Hidden).GetValue(_owner);
        private int Subscribers(object source) =>
            (source.GetType().GetField("OnPhaseChanged", Hidden).GetValue(source) as Delegate)?.GetInvocationList()
            .Count(handler => ReferenceEquals(handler.Target, _owner)) ?? 0;
    }
}
