using System;
using System.Collections.Generic;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Season;
using MmorpgClient.Game.Skills;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.Skills;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Role
{
    public sealed class WuxingAffinityYinYangTests
    {
        private sealed class FakeTransport : IBattleTransport
        {
            public bool IsReady { get; set; } = true;
            public ulong PlayerId { get; set; } = 88001ul;
            public event Action Disconnected;

            public readonly List<(uint MsgId, IMessage Request)> Sent = new List<(uint, IMessage)>();
            public readonly Dictionary<uint, Func<IMessage, IMessage>> Handlers = new Dictionary<uint, Func<IMessage, IMessage>>();

            public void Call<TResponse>(uint messageId, IMessage request, MessageParser<TResponse> parser,
                Action<TResponse> onOk, Action<string> onError) where TResponse : IMessage<TResponse>
            {
                Sent.Add((messageId, request));
                if (Handlers.TryGetValue(messageId, out var handler))
                {
                    var resp = handler(request);
                    onOk?.Invoke((TResponse)resp);
                }
            }

            public void RegisterNotify(uint messageId, Action<MessageContent> handler) { }
            public void SendOneWay(uint messageId, IMessage request) => Sent.Add((messageId, request));
            public void TriggerDisconnect() => Disconnected?.Invoke();
        }

        [Test]
        public void DefaultElementOfClassDualCycleAndTenStancesMatchServer()
        {
            // 创角门派自然本命五行：1 破军->5土, 2 玄霄->1金, 3 丹心->2木, 4 逐风->4火
            Assert.AreEqual(WuxingExpansionModels.ElementEarth, WuxingExpansionModels.DefaultElementOfClass(1u));
            Assert.AreEqual(WuxingExpansionModels.ElementMetal, WuxingExpansionModels.DefaultElementOfClass(2u));
            Assert.AreEqual(WuxingExpansionModels.ElementWood, WuxingExpansionModels.DefaultElementOfClass(3u));
            Assert.AreEqual(WuxingExpansionModels.ElementFire, WuxingExpansionModels.DefaultElementOfClass(4u));

            // 外圈五行相克：金(1)->木(2)->土(5)->水(3)->火(4)->金(1)
            Assert.IsTrue(WuxingExpansionModels.ElementCounters(1u, 2u));
            Assert.IsTrue(WuxingExpansionModels.ElementCounters(2u, 5u));
            Assert.IsTrue(WuxingExpansionModels.ElementCounters(5u, 3u));
            Assert.IsTrue(WuxingExpansionModels.ElementCounters(3u, 4u));
            Assert.IsTrue(WuxingExpansionModels.ElementCounters(4u, 1u));
            Assert.IsFalse(WuxingExpansionModels.ElementCounters(2u, 1u));

            // 内圈相生泄劲：金(1)->水(3)->木(2)->火(4)->土(5)->金(1)
            Assert.IsTrue(WuxingExpansionModels.ElementDrainsAttacker(1u, 3u));
            Assert.IsTrue(WuxingExpansionModels.ElementDrainsAttacker(3u, 2u));
            Assert.IsTrue(WuxingExpansionModels.ElementDrainsAttacker(2u, 4u));
            Assert.IsTrue(WuxingExpansionModels.ElementDrainsAttacker(4u, 5u));
            Assert.IsTrue(WuxingExpansionModels.ElementDrainsAttacker(5u, 1u));
            Assert.IsFalse(WuxingExpansionModels.ElementDrainsAttacker(5u, 4u));

            Assert.AreEqual(10, WuxingExpansionModels.AffinityStances.Length);
            for (uint elem = 1u; elem <= 5u; ++elem)
            {
                for (uint stance = 1u; stance <= 2u; ++stance)
                {
                    Assert.IsTrue(WuxingExpansionModels.TryFindAffinityStance(elem, stance, out var def));
                    Assert.AreEqual(elem, def.Element);
                    Assert.AreEqual(stance, def.Stance);
                    Assert.IsFalse(string.IsNullOrWhiteSpace(def.Name));
                    Assert.IsFalse(string.IsNullOrWhiteSpace(def.Description));
                }
            }

            string earthSummary = WuxingExpansionModels.FormatDualCycleSummary(WuxingExpansionModels.ElementEarth);
            StringAssert.Contains("水", earthSummary);
            StringAssert.Contains("火", earthSummary);
            StringAssert.Contains("金", earthSummary);

            // 玄霄(2=默认金)切到土(5)后，与金系灵宠(petTableId=1 -> 1=金)可激活土生金相生
            string switchedSynergy = WuxingExpansionModels.DescribeSynergy(2u, 1u, WuxingExpansionModels.ElementEarth);
            StringAssert.Contains("土", switchedSynergy);
            StringAssert.Contains("金", switchedSynergy);

            var build = new global::BattleActorBuildSummary
            {
                PlayerId = 2002ul,
                Name = "玄霄道友",
                FormationId = 1u,
                WuxingElement = WuxingExpansionModels.ElementMetal,
                YinyangStance = WuxingExpansionModels.StanceYang,
            };
            StringAssert.Contains("阳金 · 破障", WuxingExpansionModels.FormatBuildSummary(build));
        }

        [Test]
        public void SeasonClientConfigureWuxingAffinityHandlesNewbieFreeSilverUnlockAndDialToggle()
        {
            Assert.AreNotEqual(0u, SeasonMessageIds.Generated.ConfigureWuxingAffinity);
            Assert.AreEqual("season", RpcGuard.DefaultResolveService(SceneSeasonClientPlayerRpc.ConfigureWuxingAffinityMessageId));

            var net = new FakeTransport();
            float clock = 10f;
            var notices = new List<string>();
            var client = new SeasonClient(net, () => net, () => clock, SeasonMessageIds.Generated);
            client.Notice += notices.Add;

            // 1. <30 级新手快照：0 银两全开
            net.Handlers[SceneSeasonClientPlayerRpc.GetSeasonStateMessageId] = _ =>
                new global::GetSeasonStateResponse
                {
                    State = new global::SeasonStateSnapshot
                    {
                        Revision = 1ul,
                        WuxingElement = WuxingExpansionModels.ElementMetal,
                        YinyangStance = WuxingExpansionModels.StanceYang,
                        UnlockedWuxingMask = WuxingExpansionModels.AllElementsMask,
                        WuxingFreeBelowLevel = 30u,
                        WuxingUnlockCostGold = 0ul,
                        GoldWithBindBalance = 500ul,
                    },
                };
            client.RequestState(force: true);
            Assert.IsTrue(client.IsNewbieWuxingFree);
            Assert.AreEqual(0ul, client.WuxingUnlockCostGold);
            Assert.IsTrue(client.IsWuxingElementUnlocked(WuxingExpansionModels.ElementEarth));

            // 2. 非法空请求本地拦截
            Assert.IsFalse(client.ConfigureWuxingAffinity(0u, 0u));
            Assert.IsTrue(client.StatusIsError);

            // 3. >=30 级花 2000 银两一次性参悟水系并切至阴水·澄心
            net.Handlers[SceneSeasonClientPlayerRpc.ConfigureWuxingAffinityMessageId] = req =>
            {
                var r = (global::ConfigureWuxingAffinityRequest)req;
                uint mask = WuxingExpansionModels.ElementBit(WuxingExpansionModels.ElementMetal)
                    | WuxingExpansionModels.ElementBit(r.WuxingElement);
                return new global::ConfigureWuxingAffinityResponse
                {
                    WuxingElement = r.WuxingElement,
                    YinyangStance = r.YinyangStance,
                    UnlockedWuxingMask = mask,
                    GoldSpent = 2000ul,
                    State = new global::SeasonStateSnapshot
                    {
                        Revision = 2ul,
                        WuxingElement = r.WuxingElement,
                        YinyangStance = r.YinyangStance,
                        UnlockedWuxingMask = mask,
                        WuxingFreeBelowLevel = 30u,
                        WuxingUnlockCostGold = 2000ul,
                        GoldWithBindBalance = 3000ul,
                    },
                };
            };
            clock += 2f;
            Assert.IsTrue(client.ConfigureWuxingAffinity(WuxingExpansionModels.ElementWater, WuxingExpansionModels.StanceYin));
            Assert.AreEqual(WuxingExpansionModels.ElementWater, client.WuxingElement);
            Assert.AreEqual(WuxingExpansionModels.StanceYin, client.YinYangStance);
            Assert.IsFalse(client.IsNewbieWuxingFree);
            Assert.IsTrue(client.IsWuxingElementUnlocked(WuxingExpansionModels.ElementWater));
            Assert.IsFalse(client.IsWuxingElementUnlocked(WuxingExpansionModels.ElementFire));
            Assert.AreEqual(1, notices.Count);
            StringAssert.Contains("阴水 · 澄心", notices[0]);
            StringAssert.Contains("2000", notices[0]);

            // 4. 战外 0 银两拨回阳水·寒潮
            net.Handlers[SceneSeasonClientPlayerRpc.ConfigureWuxingAffinityMessageId] = req =>
            {
                var r = (global::ConfigureWuxingAffinityRequest)req;
                return new global::ConfigureWuxingAffinityResponse
                {
                    WuxingElement = r.WuxingElement,
                    YinyangStance = r.YinyangStance,
                    UnlockedWuxingMask = client.UnlockedWuxingMask,
                    GoldSpent = 0ul,
                    State = new global::SeasonStateSnapshot
                    {
                        Revision = 3ul,
                        WuxingElement = r.WuxingElement,
                        YinyangStance = r.YinyangStance,
                        UnlockedWuxingMask = client.UnlockedWuxingMask,
                        WuxingFreeBelowLevel = 30u,
                        WuxingUnlockCostGold = 2000ul,
                    },
                };
            };
            clock += 2f;
            Assert.IsTrue(client.ConfigureWuxingAffinity(WuxingExpansionModels.ElementWater, WuxingExpansionModels.StanceYang));
            Assert.AreEqual(WuxingExpansionModels.StanceYang, client.YinYangStance);
            Assert.AreEqual(2, notices.Count);
            StringAssert.Contains("阳水 · 寒潮", notices[1]);

            // 5. 银两不足返回 KAttributeGoldNotEnough 时，映射友好中文提示
            net.Handlers[SceneSeasonClientPlayerRpc.ConfigureWuxingAffinityMessageId] = _ =>
                new global::ConfigureWuxingAffinityResponse
                {
                    ErrorMessage = new global::TipInfoMessage { Id = (uint)attribute_error.KAttributeGoldNotEnough },
                };
            clock += 2f;
            Assert.IsTrue(client.ConfigureWuxingAffinity(WuxingExpansionModels.ElementFire, WuxingExpansionModels.StanceYang));
            Assert.IsTrue(client.StatusIsError);
            StringAssert.DoesNotContain("tip=", client.Status);
        }

        [Test]
        public void SevenSlotLoadoutCyclingAndSkillDraftSyncUnlockedWuxingAffinities()
        {
            uint maskMetalAndWater = WuxingExpansionModels.ElementBit(WuxingExpansionModels.ElementMetal)
                | WuxingExpansionModels.ElementBit(WuxingExpansionModels.ElementWater);

            var step1 = EquipLoadoutModel.CycleLinkedWuxing(maskMetalAndWater, false, 0u, 0u);
            Assert.AreEqual((1u, 1u), step1);
            var step2 = EquipLoadoutModel.CycleLinkedWuxing(maskMetalAndWater, false, step1.element, step1.stance);
            Assert.AreEqual((1u, 2u), step2);
            var step3 = EquipLoadoutModel.CycleLinkedWuxing(maskMetalAndWater, false, step2.element, step2.stance);
            Assert.AreEqual((3u, 1u), step3);
            var step4 = EquipLoadoutModel.CycleLinkedWuxing(maskMetalAndWater, false, step3.element, step3.stance);
            Assert.AreEqual((3u, 2u), step4);
            var step5 = EquipLoadoutModel.CycleLinkedWuxing(maskMetalAndWater, false, step4.element, step4.stance);
            Assert.AreEqual((0u, 0u), step5);

            // 战前快捷条拨片只循环已参悟姿态，绝不落到 0
            var q1 = EquipLoadoutModel.CycleQuickDialAffinity(maskMetalAndWater, false, 3u, 2u);
            Assert.AreEqual((1u, 1u), q1);

            var resp = new global::ListSkillsResponse
            {
                ClassId = 2u,
                PlayerLevel = 45u,
                Loadout = new global::SkillLoadoutSnapshot
                {
                    StateVersion = 7ul,
                    ActiveSchemeId = 1u,
                    UnlockedSchemes = 3u,
                    MaxSchemes = 7u,
                    FreeSchemes = 2u,
                },
            };
            resp.Loadout.Schemes.Add(new global::SkillLoadoutSchemeInfo
            {
                SchemeId = 1u,
                Name = "破盾爆发",
                WuxingElement = 1u,
                YinyangStance = 1u,
            });
            resp.Loadout.Schemes.Add(new global::SkillLoadoutSchemeInfo
            {
                SchemeId = 2u,
                Name = "水系抗控",
                WuxingElement = 3u,
                YinyangStance = 2u,
            });

            var bookSnap = SkillBookMapper.ToSnapshot(resp, _ => null);
            var draft = new SkillLoadoutDraft();
            draft.Reset(bookSnap.Loadout, 1u);
            Assert.AreEqual(1u, draft.WuxingElement);
            Assert.AreEqual(1u, draft.YinyangStance);
            Assert.IsFalse(draft.IsDirty);

            Assert.IsTrue(draft.CopyFromScheme(bookSnap.Loadout, 2u));
            Assert.AreEqual(3u, draft.WuxingElement);
            Assert.AreEqual(2u, draft.YinyangStance);
            Assert.IsTrue(draft.IsDirty);
        }

        [Test]
        public void Master1to1LayoutManifestAnd29SlicesHaveCompleteFilesAndMeta()
        {
            string assetsRoot = System.IO.Path.Combine(System.Environment.CurrentDirectory, "Assets");
            if (!System.IO.Directory.Exists(assetsRoot))
                assetsRoot = UnityEngine.Application.dataPath;
            string resDir = System.IO.Path.Combine(
                assetsRoot,
                "Resources", "UI", "Ugui", "WuxingAffinityV1", "Master1to1");
            Assert.IsTrue(System.IO.Directory.Exists(resDir), "Missing Master1to1 directory: " + resDir);

            string layoutPath = System.IO.Path.Combine(resDir, "layout.json");
            Assert.IsTrue(System.IO.File.Exists(layoutPath), "Missing layout.json");
            Assert.IsTrue(System.IO.File.Exists(layoutPath + ".meta"), "Missing layout.json.meta");

            string json = System.IO.File.ReadAllText(layoutPath);
            StringAssert.Contains("\"masterWidth\": 1680", json);
            StringAssert.Contains("\"masterHeight\": 944", json);
            StringAssert.Contains("\"outerFrameLanternAndRabbitIngot\": 0", json);

            string[] requiredAssets =
            {
                "wuxing_affinity_shell_empty",
                "tab_selected",
                "tab_normal",
                "badge_elem_active",
                "elem_pedestal_active",
                "icon_silver_ingot_lock",
                "elem_medal_1",
                "elem_medal_2",
                "elem_medal_3",
                "elem_medal_4",
                "elem_medal_5",
                "pill_elem_status",
                "dial_taiji_center",
                "dial_wing_left_active",
                "dial_wing_right_normal",
                "dial_wing_left_normal",
                "dial_wing_right_active",
                "pill_synergy_chip",
                "formation_icon_1",
                "formation_icon_2",
                "formation_icon_3",
                "formation_icon_4",
                "formation_icon_5",
                "badge_form_equipped",
                "btn_form_switch",
                "formation_row_selected",
                "formation_row_normal",
                "btn_bottom_secondary",
                "btn_bottom_primary",
            };
            foreach (string key in requiredAssets)
            {
                string png = System.IO.Path.Combine(resDir, key + ".png");
                Assert.IsTrue(System.IO.File.Exists(png), "Missing slice PNG: " + png);
                Assert.IsTrue(System.IO.File.Exists(png + ".meta"), "Missing slice .meta: " + png + ".meta");
            }
            Assert.AreEqual(1f, MmorpgClient.UI.Ugui.QdaoMaster1to1Fit.ComputeScale(1920f, 1080f, 1680f, 944f), 0.0001f);
            Assert.AreEqual(1f, MmorpgClient.UI.Ugui.QdaoMaster1to1Fit.ComputeScale(2560f, 1080f, 1680f, 944f), 0.0001f);
        }
    }
}
