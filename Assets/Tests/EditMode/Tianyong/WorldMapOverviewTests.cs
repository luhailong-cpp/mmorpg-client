using System.Linq;
using System.Reflection;
using Google.Protobuf.WellKnownTypes;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.MysteryMerchant;
using MmorpgClient.Game.Team;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.Net;
using MmorpgClient.UI.Ugui;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.World.CurrentMaps;
using NUnit.Framework;
using Teampb;
using TMPro;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    public sealed class WorldMapOverviewTests
    {
        [Test]
        public void FromProtoAndFormatting_MapsHeatTideHotspotAndMerchant()
        {
            var proto = new global::WorldMapOverview
            {
                ZoneId = 1,
                UpdatedAtMs = 3_900_000,
                ServerTimeMs = 3_900_000,
                DailyHotspotSceneConfigId = 5,
                Tide = new global::WorldTideSnapshot
                {
                    Active = true,
                    RoundId = 3600,
                    SceneConfigId = 5,
                    RecommendedSceneId = 50001,
                    RecommendedChannelNo = 1,
                    StartsAtMs = 3_600_000,
                    EndsAtMs = 6_000_000,
                    NextStartsAtMs = 7_200_000,
                },
            };
            proto.Maps.Add(new global::WorldMapOverviewEntry
            {
                SceneConfigId = 1,
                TotalPlayerCount = 12,
                ChannelCount = 1,
                HeatLevel = global::WorldMapHeatLevel.Crowded,
                RecommendedSceneId = 10001,
                RecommendedChannelNo = 1,
            });
            proto.Maps.Add(new global::WorldMapOverviewEntry
            {
                SceneConfigId = 5,
                TotalPlayerCount = 3,
                ChannelCount = 1,
                HeatLevel = global::WorldMapHeatLevel.Active,
                RecommendedSceneId = 50001,
                RecommendedChannelNo = 1,
                IsTideMap = true,
                HasMysteryMerchant = true,
            });

            var snapshot = WorldMapOverviewModels.FromProto(proto);
            Assert.That(snapshot, Is.Not.Null);
            Assert.That(snapshot.ZoneId, Is.EqualTo(1u));
            Assert.That(snapshot.DailyHotspotSceneConfigId, Is.EqualTo(5u));
            Assert.That(WorldMapOverviewModels.FormatDestinationBadges(snapshot, 1), Is.EqualTo("热闹"));
            Assert.That(WorldMapOverviewModels.FormatDestinationBadges(snapshot, 5), Is.EqualTo("有人 · 灵潮中 · 今日旺地 · 神秘商人"));
            Assert.That(WorldMapOverviewModels.FormatDestinationHint(snapshot, 5), Does.Contain("推荐落脚 1线"));
            Assert.That(WorldMapOverviewModels.FormatDestinationHint(snapshot, 5), Does.Contain("灵潮余约 35 分"));
            Assert.That(WorldMapOverviewModels.FormatDestinationHint(snapshot, 5), Does.Contain("神秘商人"));
        }

        [Test]
        public void SceneChannelClient_RequestOverviewSendsFlagAndCachesOverviewUntilDisconnect()
        {
            float now = 0f;
            ulong sceneId = 100;
            uint sceneConfId = 1;
            var net = new SceneChannelFakeTransport();
            using var client = new SceneChannelClient(net, () => net.Identity, () => sceneId, () => sceneConfId, () => now);

            Assert.That(client.RequestOverview(), Is.True);
            Assert.That(net.OneWays.Count, Is.EqualTo(1));
            Assert.That(net.OneWays[0].Id, Is.EqualTo(MessageIds.SceneInfoC2S));
            var req = (SceneInfoRequest)net.OneWays[0].Request;
            Assert.That(req.WithChannelDirectory, Is.True);
            Assert.That(req.WithWorldMapOverview, Is.True);

            var push = new SceneInfoS2C
            {
                WorldMapOverview = new global::WorldMapOverview
                {
                    ZoneId = 1,
                    DailyHotspotSceneConfigId = 2,
                },
            };
            push.SceneInfo.Add(new SceneInfoComp { SceneId = sceneId, SceneConfigId = sceneConfId });
            push.WorldMapOverview.Maps.Add(new global::WorldMapOverviewEntry
            {
                SceneConfigId = 2,
                TotalPlayerCount = 0,
                ChannelCount = 1,
                HeatLevel = global::WorldMapHeatLevel.Quiet,
                RecommendedSceneId = 200,
                RecommendedChannelNo = 1,
            });
            net.Push(MessageIds.NotifySceneInfo, push);

            Assert.That(client.HasOverview, Is.True);
            Assert.That(client.OverviewReceivedAt, Is.EqualTo(0f));
            Assert.That(client.Overview.FindMap(2)?.HeatLevel, Is.EqualTo(global::WorldMapHeatLevel.Quiet));

            // 后续普通仅目录请求不携带 WithWorldMapOverview，且不抹除已有总览缓存。
            now += SceneChannelClient.MinListIntervalSeconds + 0.1f;
            Assert.That(client.OverviewAgeSeconds, Is.EqualTo(now).Within(0.001f));
            Assert.That(client.RequestList(), Is.True);
            var listReq = (SceneInfoRequest)net.OneWays[1].Request;
            Assert.That(listReq.WithWorldMapOverview, Is.False);
            net.Push(MessageIds.NotifySceneInfo, new SceneInfoS2C());
            Assert.That(client.HasOverview, Is.True);

            // 断线复位清掉旧会话总览。
            net.Disconnect();
            Assert.That(client.HasOverview, Is.False);
            Assert.That(client.OverviewReceivedAt, Is.EqualTo(0f));
            Assert.That(client.OverviewAgeSeconds, Is.EqualTo(0f));
        }

        [Test]
        public void TideBannerPinViewAndHudBadge_CoverActiveRestingDismissalAndCountdown()
        {
            var snapshot = new WorldMapOverviewSnapshot(
                1,
                3_900_000UL,
                3_900_000UL,
                new[]
                {
                    new WorldMapOverviewItem(1, 12, 1, global::WorldMapHeatLevel.Crowded, 10001, 1, false, false),
                    new WorldMapOverviewItem(4, 3, 1, global::WorldMapHeatLevel.Active, 40001, 1, true, true),
                },
                new WorldTideSnapshotModel(true, 3600UL, 4u, 40001UL, 1u, 3_600_000UL, 6_000_000UL, 7_200_000UL),
                4u);

            ulong nowMs = WorldMapOverviewModels.EstimateServerNowMs(snapshot, 10.5f);
            Assert.That(nowMs, Is.EqualTo(3_910_500UL));

            var banner = WorldMapOverviewModels.BuildTideBanner(snapshot, 1u, id => id == 4u ? "青岚镇" : "", nowMs, true);
            Assert.That(banner.Visible, Is.True);
            Assert.That(banner.Active, Is.True);
            Assert.That(banner.Headline, Is.EqualTo("灵潮涌动 · 青岚镇"));
            Assert.That(banner.CountdownText, Is.EqualTo("剩余 34:50"));
            Assert.That(banner.CanQuickTravel, Is.True);
            Assert.That(banner.ActionLabel, Is.EqualTo("立即前往"));

            var onTargetBanner = WorldMapOverviewModels.BuildTideBanner(snapshot, 4u, id => "青岚镇", nowMs, true);
            Assert.That(onTargetBanner.IsOnTargetMap, Is.True);
            Assert.That(onTargetBanner.CanQuickTravel, Is.False);
            Assert.That(onTargetBanner.ActionLabel, Is.EqualTo("已在此地"));

            var resting = new WorldMapOverviewSnapshot(
                1, 6_100_000UL, 6_100_000UL, snapshot.Maps,
                new WorldTideSnapshotModel(false, 3600UL, 4u, 0UL, 0u, 3_600_000UL, 6_000_000UL, 7_200_000UL), 4u);
            var restingBanner = WorldMapOverviewModels.BuildTideBanner(resting, 1u, id => "青岚镇", 6_100_000UL, true);
            Assert.That(restingBanner.Visible, Is.True);
            Assert.That(restingBanner.Active, Is.False);
            Assert.That(restingBanner.Headline, Is.EqualTo("灵潮休歇"));
            Assert.That(restingBanner.CountdownText, Is.EqualTo("下轮倒计时 18:20"));
            Assert.That(restingBanner.CanQuickTravel, Is.False);

            var hiddenBanner = WorldMapOverviewModels.BuildTideBanner(null, 1u, null, 0UL, true);
            Assert.That(hiddenBanner.Visible, Is.False);

            var pin = WorldMapOverviewModels.BuildPinView(snapshot, 4u, 1u, true);
            Assert.That(pin.HasOverviewEntry, Is.True);
            Assert.That(pin.HeatLevel, Is.EqualTo(global::WorldMapHeatLevel.Active));
            Assert.That(pin.HeatLabel, Is.EqualTo("有人"));
            Assert.That(pin.IsTideMap, Is.True);
            Assert.That(pin.IsDailyHotspot, Is.True);
            Assert.That(pin.HasMysteryMerchant, Is.True);
            Assert.That(pin.IsCurrentScene, Is.False);
            Assert.That(pin.RecommendedSceneId, Is.EqualTo(40001UL));

            // HUD 入口角标：在非灵潮图显示，本轮看过后消失，身处灵潮图不显示，换轮重亮。
            Assert.That(WorldMapOverviewModels.ShouldShowMapEntryTideBadge(snapshot, 1u, 0UL), Is.True);
            Assert.That(WorldMapOverviewModels.ShouldShowMapEntryTideBadge(snapshot, 1u, 3600UL), Is.False);
            Assert.That(WorldMapOverviewModels.ShouldShowMapEntryTideBadge(snapshot, 4u, 0UL), Is.False);
            Assert.That(WorldMapOverviewModels.ShouldShowMapEntryTideBadge(resting, 1u, 0UL), Is.False);

            // 游历目的地过滤不丢失正式图也不把 clientOnly 混入联机列表。
            CurrentMapCatalog.ReloadDeliveries();
            try
            {
                var all = CityTravelUiRoot.CreateDestinations();
                var online = CityTravelUiRoot.FilterOnlineDestinations(all);
                Assert.That(online.Length, Is.GreaterThanOrEqualTo(3));
                foreach (var d in online) Assert.That(d.OnlineAvailable && d.Available, Is.True);
            }
            finally
            {
                CurrentMapCatalog.ReloadDeliveries();
            }
        }

        [Test]
        public void CityTravelHudBadge_DismissesCurrentRoundAndReturnsNextRound()
        {
            var previousHudNavigation = WorldHudNavigation.Instance;
            var host = new GameObject("CityTravelHudBadgeTest");
            var transport = new SceneChannelFakeTransport();
            using var client = new SceneChannelClient(transport, () => transport.Identity, () => 100, () => 1);
            try
            {
                var root = host.AddComponent<CityTravelUiRoot>();
                const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
                if (root.Window == null) typeof(CityTravelUiRoot).GetMethod("Awake", privateInstance).Invoke(root, null);
                typeof(CityTravelUiRoot).GetMethod("BindChannelClient", privateInstance).Invoke(root, new object[] { client });
                var badge = host.GetComponentsInChildren<UnityEngine.UI.Image>(true)
                    .Single(image => image.name == "WorldMapEntryTideBadge");
                Assert.That(badge.transform.parent.name, Is.EqualTo("CityTravelEntry"));
                Assert.That(badge.sprite.name, Is.EqualTo("hud_tide_dot"));
                Assert.That(badge.raycastTarget, Is.False);
                Assert.That(badge.gameObject.activeSelf, Is.False);

                var habitatBg = host.GetComponentsInChildren<UnityEngine.UI.Image>(true)
                    .Single(image => image.name == "WildPetHabitatBg");
                var habitatIcon = host.GetComponentsInChildren<UnityEngine.UI.Image>(true)
                    .Single(image => image.name == "WildPetHabitatIcon");
                var habitatBtn = host.GetComponentsInChildren<UnityEngine.UI.Image>(true)
                    .Single(image => image.name == "WildPetHabitatEncounterBtn");
                Assert.That(habitatBg.sprite.name, Is.EqualTo("wild_habitat_bar"));
                Assert.That(habitatIcon.sprite.name, Is.EqualTo("wild_habitat_icon"));
                Assert.That(habitatBtn.sprite.name, Is.EqualTo("wild_habitat_btn"));
                Assert.That(habitatBg.transform.parent.gameObject.activeSelf, Is.False);
                Assert.That(Resources.Load<Sprite>("UI/Ugui/WorldMapV2/wild_habitat_bar_tide"), Is.Not.Null);
                Assert.That(Resources.Load<Sprite>("UI/Ugui/WorldMapV2/wild_habitat_btn_tide"), Is.Not.Null);
                Assert.That(Resources.Load<Sprite>("UI/Ugui/WorldMapV2/wild_habitat_icon_tide"), Is.Not.Null);

                PushTide(3600, true);
                Assert.That(badge.gameObject.activeSelf, Is.True);
                root.MarkCurrentTideSeen();
                Assert.That(badge.gameObject.activeSelf, Is.False);
                PushTide(3600, true);
                Assert.That(badge.gameObject.activeSelf, Is.False);
                PushTide(7200, true);
                Assert.That(badge.gameObject.activeSelf, Is.True);
                PushTide(7200, false);
                Assert.That(badge.gameObject.activeSelf, Is.False);
                PushTide(10800, true);
                transport.Disconnect();
                Assert.That(badge.gameObject.activeSelf, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(host);
                if (previousHudNavigation == null && WorldHudNavigation.Instance != null)
                    Object.DestroyImmediate(WorldHudNavigation.Instance.gameObject);
            }

            void PushTide(ulong roundId, bool active)
            {
                var message = new SceneInfoS2C
                {
                    WorldMapOverview = new global::WorldMapOverview
                    {
                        ZoneId = 1,
                        Tide = new global::WorldTideSnapshot { RoundId = roundId, SceneConfigId = 4, Active = active },
                    },
                };
                message.SceneInfo.Add(new SceneInfoComp { SceneId = 100, SceneConfigId = 1 });
                transport.Push(MessageIds.NotifySceneInfo, message);
            }
        }

        [Test]
        public void CityTravelWindowAndMerchantWindow_RenderOverviewBadgesAndCrossMapTravelLabel()
        {
            CurrentMapCatalog.ReloadDeliveries();
            var root = new GameObject("WorldMapOverviewUiTest", typeof(RectTransform));
            try
            {
                var design = QdaoUguiFactory.CreateCenteredRect("Design", root.transform, 2560, 1080);
                var travelWindow = new CityTravelWindow(design);
                travelWindow.SetDestinations(CityTravelUiRoot.CreateDestinations());
                travelWindow.Show(1, false);
                travelWindow.SetOverview(new WorldMapOverviewSnapshot(
                    1, 1000, 1000,
                    new[]
                    {
                        new WorldMapOverviewItem(1, 10, 1, global::WorldMapHeatLevel.Crowded, 101, 1, false, true),
                    },
                    null,
                    1));
                var nameText = travelWindow.Root.GetComponentsInChildren<TMP_Text>(true);
                string selectedName = "";
                foreach (var t in nameText)
                {
                    if (t.name == "SelectedDestinationName") { selectedName = t.text; break; }
                }
                Assert.That(selectedName, Does.Contain("热闹"));
                Assert.That(selectedName, Does.Contain("今日旺地"));
                Assert.That(selectedName, Does.Contain("神秘商人"));

                var merchantWindow = new MysteryMerchantWindow(design);
                var crossMapView = new MysteryMerchantShopView
                {
                    Presence = MysteryMerchantPresence.Elsewhere,
                    ChannelNo = 2,
                    TargetMapName = "青岚镇",
                    RemainingMs = 754_000,
                    CanTravel = true,
                    Ready = true,
                };
                merchantWindow.SetView(crossMapView);
                merchantWindow.Show();
                Assert.That(MysteryMerchantWindow.DescribeHeadline(crossMapView), Is.EqualTo("正在 青岚镇 · 2线 · 12:34 后离开"));
                Assert.That(MysteryMerchantWindow.DescribeEmpty(crossMapView), Does.Contain("青岚镇 · 2线"));
                var sameMapView = crossMapView;
                sameMapView.TargetMapName = "";
                Assert.That(MysteryMerchantWindow.DescribeHeadline(sameMapView), Is.EqualTo("正在 2线 · 12:34 后离开"));
                Assert.That(MysteryMerchantWindow.DescribeEmpty(sameMapView), Is.EqualTo("神秘商人正在 2线，到那条线才能看到货架。"));
                string travelText = "";
                foreach (var t in merchantWindow.Root.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (t.transform.parent != null && t.transform.parent.name == MysteryMerchantWindow.TravelButtonName)
                    {
                        travelText = t.text;
                        break;
                    }
                }
                Assert.That(travelText, Is.EqualTo("前往 青岚镇 · 2线"));
            }
            finally
            {
                Object.DestroyImmediate(root);
                CurrentMapCatalog.ReloadDeliveries();
            }
        }

        [Test]
        public void WildPetHabitatModels_CoversWildScenesAndFormatsDrawerAndHud()
        {
            Assert.That(WorldMapOverviewModels.FindHabitat(1u), Is.Null);
            Assert.That(WorldMapOverviewModels.FormatHabitatSummary(1u), Is.EqualTo(""));

            var causeway = WorldMapOverviewModels.FindHabitat(9000u);
            var hamlet = WorldMapOverviewModels.FindHabitat(23007u);
            var waterfall = WorldMapOverviewModels.FindHabitat(34u);
            Assert.That(WorldMapOverviewModels.FindHabitat(2u), Is.Null);
            Assert.That(WorldMapOverviewModels.FindHabitat(3u), Is.Null);
            Assert.That(WorldMapOverviewModels.FindHabitat(5u), Is.Null);
            Assert.That(WorldMapOverviewModels.FindHabitat(6u), Is.Null);
            Assert.That(causeway.HasValue && causeway.Value.DungeonConfigId == 202u && causeway.Value.TideDungeonConfigId == 212u, Is.True);
            Assert.That(hamlet.HasValue && hamlet.Value.DungeonConfigId == 203u && hamlet.Value.TideDungeonConfigId == 213u, Is.True);
            Assert.That(waterfall.HasValue && waterfall.Value.DungeonConfigId == 205u && waterfall.Value.TideDungeonConfigId == 215u, Is.True);
            Assert.That(WorldMapOverviewModels.FormatHabitatSummary(9000u), Does.Contain("桂灯童"));
            Assert.That(WorldMapOverviewModels.FormatHabitatSummary(23007u), Does.Contain("绯耳灵"));
            Assert.That(WorldMapOverviewModels.FormatHabitatSummary(34u), Does.Contain("露华灵"));

            var tideOverview = new WorldMapOverviewSnapshot(
                1u, 1000UL, 1000UL, System.Array.Empty<WorldMapOverviewItem>(),
                new WorldTideSnapshotModel(true, 3600UL, 23007u, 30001UL, 1u, 0UL, 2_400_000UL, 3_600_000UL), 23007u);
            Assert.That(WorldMapOverviewModels.IsTideActiveOnScene(tideOverview, 23007u, 1000UL), Is.True);
            Assert.That(WorldMapOverviewModels.IsTideActiveOnScene(tideOverview, 23007u, 2_400_000UL), Is.False);
            Assert.That(WorldMapOverviewModels.IsTideActiveOnScene(tideOverview, 9000u, 1000UL), Is.False);
            Assert.That(WorldMapOverviewModels.ResolveActiveHabitatDungeonId(tideOverview, 23007u, 1000UL), Is.EqualTo(213u));
            Assert.That(WorldMapOverviewModels.ResolveActiveHabitatDungeonId(tideOverview, 23007u, 2_400_000UL), Is.EqualTo(203u));
            Assert.That(WorldMapOverviewModels.ResolveActiveHabitatDungeonId(tideOverview, 9000u, 1000UL), Is.EqualTo(202u));
            Assert.That(WorldMapOverviewModels.FormatWildHabitatHeadline(tideOverview, 23007u, 1000UL), Does.Contain("灵潮珍兽现身"));
            Assert.That(WorldMapOverviewModels.FormatWildHabitatActionLabel(tideOverview, 23007u, 1000UL), Is.EqualTo("寻潮遇兽"));
            Assert.That(WorldMapOverviewModels.FormatWildHabitatActionLabel(tideOverview, 9000u, 1000UL), Is.EqualTo("寻宠遇敌"));
            Assert.That(WorldMapOverviewModels.FormatHabitatSummary(23007u, tideOverview, 1000UL), Does.Contain("苍嶂麟"));
            Assert.That(WorldMapOverviewModels.FormatDrawerHabitatSummary(tideOverview, 9000u, 1000UL), Does.Contain("岚铎仙"));
            Assert.That(WorldMapOverviewModels.FormatWildHabitatHeadline(tideOverview, 9000u, 1000UL), Does.Not.Contain("灵潮"));

            // 抽屉在选中野外开放图（观海长堤 9000）时应展示可捕灵宠摘要。
            CurrentMapCatalog.ReloadDeliveries();
            var root = new GameObject("WildHabitatDrawerTest", typeof(RectTransform));
            try
            {
                var design = QdaoUguiFactory.CreateCenteredRect("Design", root.transform, 2560, 1080);
                var travelWindow = new CityTravelWindow(design);
                travelWindow.SetDestinations(CityTravelUiRoot.CreateDestinations());
                travelWindow.Show(9000u, false);
                var desc = travelWindow.Root.GetComponentsInChildren<TMP_Text>(true)
                    .Single(t => t.name == "SelectedDestinationDescription");
                Assert.That(desc.text, Does.Contain("可捕灵宠："));
                Assert.That(desc.text, Does.Contain("桂灯童"));
            }
            finally
            {
                Object.DestroyImmediate(root);
                CurrentMapCatalog.ReloadDeliveries();
            }
        }

        [Test]
        public void BattleMatchEntryClient_StartWildPetHabitatEnforcesSoloAndQueuesHabitatDungeon()
        {
            float now = 100f;
            var teamNet = new TeamFakeTransport();
            var battleNet = new TeamFakeTransport();
            using var team = new TeamClient(teamNet, () => teamNet.Identity, _ => { }, _ => { }, () => now);
            var battle = new BattleClient(battleNet);
            var entry = new BattleMatchEntryClient(team, battle, 1u, 5u, () => now);

            // 初始化无队状态。
            team.DrainQueued(false);
            teamNet.Reply(new TeamResponse { Team = new TeamView { TeamId = 0, Version = 1, MembershipEpoch = 1 } });
            now += 1f;

            // 单人请求沧澜港栖息地(202) -> 发送 PVE_SOLO + BattleConfigId=202。
            Assert.That(entry.StartWildPetHabitat(202u), Is.True);
            Assert.That(battleNet.Calls.Count, Is.EqualTo(1));
            var joinReq = (Match.JoinQueueRequest)battleNet.Calls[0].Request;
            Assert.That(joinReq.Mode, Is.EqualTo(Match.MatchMode.PveSolo));
            Assert.That(joinReq.BattleConfigId, Is.EqualTo(202u));

            // 取消队列后模拟入队，再请求野外寻宠 -> 必须拒绝并提示离队。
            battleNet.Reply(new Match.JoinQueueResponse { QueueTicket = "habitat-1" });
            Assert.That(entry.Cancel(), Is.True);
            battleNet.Reply(new Empty());
            now += 2f;

            var teamedView = new TeamView { TeamId = 77, LeaderId = 1, Version = 2, MembershipEpoch = 2 };
            teamedView.Members.Add(new TeamMemberView { PlayerId = 1, Name = "队长" });
            teamedView.Members.Add(new TeamMemberView { PlayerId = 2, Name = "队员" });
            team.RequestRefresh();
            team.DrainQueued(false);
            teamNet.Reply(new TeamResponse { Team = teamedView });
            now += 1f;

            Assert.That(entry.StartWildPetHabitat(203u), Is.False);
            Assert.That(entry.Status, Does.Contain("单人"));
            Assert.That(battleNet.Calls.Count, Is.EqualTo(2));
        }
    }
}
