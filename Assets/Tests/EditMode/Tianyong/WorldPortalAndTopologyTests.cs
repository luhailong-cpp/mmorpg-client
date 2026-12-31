using System;
using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.UI.Ugui;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.World.CurrentMaps;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    public sealed class WorldPortalAndTopologyTests
    {
        [SetUp]
        public void SetUp()
        {
            CurrentMapCatalog.ReloadDeliveries();
            WorldPortalCatalog.Reload();
        }

        [TearDown]
        public void TearDown()
        {
            CurrentMapCatalog.ReloadDeliveries();
            WorldPortalCatalog.Reload();
        }

        [Test]
        public void RealCatalog_AllInstalledMaps_PassGraphWalkmaskAndTarjanSccChecks()
        {
            var graph = WorldPortalCatalog.Graph;
            Assert.That(graph, Is.Not.Null);
            Assert.That(graph.Regions.Select(r => r.Id), Is.EquivalentTo(new[]
                { "central", "east_sea", "riverlands", "woods", "west_peaks", "north_snow", "underworld" }));

            var catalogIds = CurrentMapCatalog.All.Where(m => m.CanTravelOnline).Select(m => m.SceneConfigId).ToArray();
            Assert.That(graph.AllSceneIds, Is.EquivalentTo(catalogIds));

            // 各地理模块应无遗漏、无重复地覆盖联网地图。
            var covered = new HashSet<uint>();
            foreach (var region in graph.Regions)
            {
                Assert.That(region.SceneIds.Count, Is.GreaterThan(0), region.Id);
                foreach (uint sid in region.SceneIds)
                    Assert.That(covered.Add(sid), Is.True, "地图重复出现在多个模块：" + sid);
            }
            Assert.That(covered, Is.EquivalentTo(catalogIds));

            // 校验全图可达性（BFS）、强连通分量（Tarjan SCC=1）、对称配对、真实 walkmask 可行走与防乒乓间距
            var issues = WorldTopologyValidator.Validate(
                graph,
                catalogIds,
                (sceneId, unityX, unityZ) =>
                {
                    var map = CurrentMapCatalog.Find(sceneId);
                    return map != null && map.IsWalkable(new UnityEngine.Vector3((float)unityX, 0f, (float)unityZ));
                },
                pingPongBufferMeters: 1.5f,
                enabledOnly: true);

            Assert.That(issues, Is.Empty, string.Join("\n", issues.Select(x => x.ToString())));

            var sccs = WorldTopologyValidator.ComputeTarjanSccs(catalogIds, graph, enabledOnly: true);
            Assert.That(sccs.Count, Is.EqualTo(1), "全部已接入地图应处于同一个强连通分量内");
            Assert.That(sccs[0].Count, Is.EqualTo(catalogIds.Length));

            var hops = CrossMapRoutePlanner.ComputeHopsFromRoot(graph, 1u);
            Assert.That(hops.Count, Is.EqualTo(catalogIds.Length));
            Assert.That(hops[1u], Is.EqualTo(0));
            Assert.That(hops[34u], Is.EqualTo(1));
            foreach (uint id in catalogIds)
            {
                var map = CurrentMapCatalog.FindForOnline(id);
                var meta = graph.FindSceneMeta(id);
                Assert.That(meta.Key, Is.EqualTo(map.Key), id.ToString());
                Assert.That(meta.HopsFromMainCity, Is.EqualTo(hops[id]), map.Key);
                if (id != 1u)
                {
                    Assert.That(CrossMapRoutePlanner.PlanMinHops(graph, 1u, id).Reachable, Is.True, map.Key);
                    Assert.That(CrossMapRoutePlanner.PlanMinHops(graph, id, 1u).Reachable, Is.True, map.Key);
                }
                var nav = map.CreateNavigation();
                var incoming = graph.GetIncomingPortals(id);
                foreach (var exit in graph.GetOutgoingPortals(id))
                {
                    var target = new UnityEngine.Vector3((float)exit.FromUnityX, 0, (float)exit.FromUnityZ);
                    Assert.That(nav.FindPath(map.Spawn, target), Is.Not.Empty, $"Exit {exit.PortalId} on {map.Key}");
                    foreach (uint from in incoming.Select(p => p.PortalId).Prepend(0u))
                    {
                        Assert.That(graph.TryGetInnerWalkDistance(id, from, exit.PortalId, out var distance), Is.True,
                            $"Missing distance {id}/{from} -> {exit.PortalId}");
                        Assert.That(distance, Is.InRange(0.01f, float.MaxValue));
                    }
                }
                foreach (var entry in incoming)
                {
                    var landing = new UnityEngine.Vector3((float)entry.ToLandingUnityX, 0, (float)entry.ToLandingUnityZ);
                    Assert.That(nav.FindPath(landing, map.Spawn), Is.Not.Empty, $"Landing {entry.PortalId} on {map.Key}");
                }
            }
        }

        [Test]
        public void Validator_DetectsIslandBlackHoleAsymmetricAndPingPong()
        {
            var edges = new[]
            {
                // 1 -> 2 正常，但缺少 2 -> 1（使 2 成为黑洞）
                MakeEdge(1, 2, 1, 2, 10, 10, 50, 50),
                // 2 -> 3 落点直接落在 3->2 出口旁 0.5m（触发防乒乓告警）
                MakeEdge(3, 4, 2, 3, 20, 20, 30.5, 30),
                MakeEdge(4, 3, 3, 2, 30, 30, 80, 80),
            };
            // 99 为孤岛地图
            var graph = new WorldPortalGraph(1u, edges);
            var issues = WorldTopologyValidator.Validate(graph, new uint[] { 1u, 2u, 3u, 99u });

            Assert.That(issues.Any(i => i.RuleCode == "V2_UNREACHABLE_ISLAND" && i.SceneId == 99u), Is.True);
            Assert.That(issues.Any(i => i.RuleCode == "V3_NOT_STRONGLY_CONNECTED" && i.SceneId == 2u), Is.True);
            Assert.That(issues.Any(i => i.RuleCode == "V4_MISSING_PAIR" && i.PortalId == 1u), Is.True);
            Assert.That(issues.Any(i => i.RuleCode == "V6_PINGPONG_LANDING" && i.PortalId == 3u), Is.True);
        }

        [Test]
        public void RoutePlanner_BfsMinHops_And_DijkstraShortestTime_WorkCorrectly()
        {
            // 合成图测试：路线 A (1 -> 2 -> 4) 仅 2 跳但 2 号图内需走 600 米；路线 B (1 -> 3 -> 4) 同为 2 跳且图内仅走 15 米
            var edges = new[]
            {
                MakeEdge(10, 11, 1, 2, 0, 0, 0, 0),
                MakeEdge(11, 10, 2, 1, 0, 0, 0, 0),
                MakeEdge(12, 13, 2, 4, 600, 0, 0, 0),
                MakeEdge(13, 12, 4, 2, 0, 0, 600, 0),
                MakeEdge(20, 21, 1, 3, 10, 0, 0, 0),
                MakeEdge(21, 20, 3, 1, 0, 0, 10, 0),
                MakeEdge(22, 23, 3, 4, 15, 0, 0, 0),
                MakeEdge(23, 22, 4, 3, 0, 0, 15, 0),
            };
            var inner = new[]
            {
                new MapPortalInnerDistance(2, 10, 12, 600f),
                new MapPortalInnerDistance(3, 20, 22, 15f),
            };
            var synthetic = new WorldPortalGraph(1u, edges, inner);

            var fast = CrossMapRoutePlanner.PlanShortestTime(synthetic, 1u, 0, 0, 4u);
            Assert.That(fast.Reachable, Is.True);
            Assert.That(fast.HopCount, Is.EqualTo(2));
            Assert.That(fast.Steps[0].ToSceneId, Is.EqualTo(3u), "Dijkstra 应避开 600m 长步行中转图而选择总耗时更短路线");

            // 实际传送表上的归元城与云隐仙府。
            var realGraph = WorldPortalCatalog.Graph;
            var toPeak = CrossMapRoutePlanner.PlanMinHops(realGraph, 1u, 15u);
            Assert.That(toPeak.Reachable, Is.True);
            Assert.That(toPeak.Steps[0].FromSceneId, Is.EqualTo(1u));
            Assert.That(toPeak.Steps[^1].ToSceneId, Is.EqualTo(15u));
            for (int i = 1; i < toPeak.Steps.Count; ++i)
                Assert.That(toPeak.Steps[i].FromSceneId, Is.EqualTo(toPeak.Steps[i - 1].ToSceneId));

            // 封印某边后自动绕行其他路径
            uint blockedPortal = toPeak.Steps[0].PortalId;
            var rerouted = CrossMapRoutePlanner.PlanShortestTime(
                realGraph, 1u, 150.0, 64.0, 15u, edgeFilter: e => e.PortalId != blockedPortal);
            Assert.That(rerouted.Reachable, Is.True);
            Assert.That(rerouted.Steps.Any(s => s.PortalId == blockedPortal), Is.False);
        }

        [Test]
        public void SeamlessTriggerModel_PrefetchesBeforeExit_TriggersOnEntry_AndSuppressesPingPong()
        {
            var portal = MakeEdge(101, 102, 1, 4, 100, 100, 10, 10, triggerRadius: 3.2f, prefetchRadius: 20f);
            var model = new SeamlessPortalTriggerModel();

            // 刚落地在出口 1.0m 处 -> 自动进入滞回锁定与冷却期
            model.OnSceneEntered(1u, 101.0, 100.0, nowSeconds: 10.0, new[] { portal }, arrivedFromPairPortalId: 101u);
            var blocked = model.Evaluate(101.0, 100.0, nowSeconds: 15.0, canTriggerTransition: true);
            Assert.That(blocked.ShouldTrigger, Is.False, "未出圈离开滞回半径前绝不重复触发回传");
            Assert.That(blocked.SuppressedByHysteresis, Is.True);

            // 走出 3.2 + 1.5 = 4.7m 外（如 112.0，距出口 12m）-> 滞回解锁且进入 20m 预热区
            var prefetch = model.Evaluate(112.0, 100.0, nowSeconds: 15.2, canTriggerTransition: true);
            Assert.That(prefetch.ShouldTrigger, Is.False);
            Assert.That(prefetch.ShouldPrefetch, Is.True);
            Assert.That(prefetch.PrefetchPortalId, Is.EqualTo(101u));

            // 再次走回出口 2.0m 内 -> 顺利触发无缝切图
            var trigger = model.Evaluate(102.0, 100.0, nowSeconds: 15.5, canTriggerTransition: true);
            Assert.That(trigger.ShouldTrigger, Is.True);
            Assert.That(trigger.TriggerPortalId, Is.EqualTo(101u));
        }

        [Test]
        public void SeamlessTriggerModel_AfterARefusedTravel_WaitsUntilThePlayerWalksOutAndBack()
        {
            var portal = MakeEdge(101, 102, 1, 4, 100, 100, 10, 10);
            var model = new SeamlessPortalTriggerModel();
            model.OnSceneEntered(1u, 0.0, 0.0, nowSeconds: 0.0, new[] { portal });
            Assert.That(model.Evaluate(100.0, 100.0, 5.0, true).TriggerPortalId, Is.EqualTo(101u));

            // 被拒后人还站在圈里：不能每一帧再发一次请求。
            model.SuppressUntilExit(101u);
            Assert.That(model.Evaluate(100.0, 100.0, 5.1, true).ShouldTrigger, Is.False);
            // 3.2m 圈外、4.7m 缓冲以内还不算走开。
            Assert.That(model.Evaluate(104.0, 100.0, 5.2, true).ShouldTrigger, Is.False);
            Assert.That(model.Evaluate(100.0, 100.0, 5.3, true).ShouldTrigger, Is.False);

            // 走出缓冲距离再回来，才重新触发。
            Assert.That(model.Evaluate(105.0, 100.0, 6.0, true).ShouldTrigger, Is.False);
            Assert.That(model.Evaluate(100.0, 100.0, 6.1, true).TriggerPortalId, Is.EqualTo(101u));

            // 没有在途出口（编号 0）时什么都不锁。
            model.SuppressUntilExit(0u);
            Assert.That(model.SuppressedPortalCount, Is.Zero);
        }

        [Test]
        public void AutoNavigator_EndsOnce_WithTheReasonTheJourneyStopped()
        {
            var graph = TwoHopGraph();
            var nav = new CrossMapAutoNavigator();
            var ended = new List<(CrossMapNavEndReason reason, uint target)>();
            nav.JourneyEnded += (reason, target) => ended.Add((reason, target));

            // 主动取消：只通知一次，已经空闲时再取消不重复通知。
            Assert.That(nav.StartJourney(graph, 777UL, 1, 1u, 0, 0, 10100u), Is.True);
            nav.Cancel(CrossMapNavEndReason.ManualOverride);
            nav.Cancel(CrossMapNavEndReason.BattleStarted);
            Assert.That(ended, Is.EqualTo(new[] { (CrossMapNavEndReason.ManualOverride, 10100u) }));
            Assert.That(nav.IsActive, Is.False);
            Assert.That(nav.CurrentPlan, Is.Null);

            // 换了角色或换了连接：旧行程既不能接着走，也不能在新会话里发起切图。
            var portals = new List<uint>();
            nav.PortalTransitionRequested += edge => portals.Add(edge.PortalId);
            ended.Clear();
            Assert.That(nav.StartJourney(graph, 777UL, 1, 1u, 0, 0, 10100u), Is.True);
            nav.Tick(778UL, 1, 1u, 50.0, 0.0);
            Assert.That(nav.StartJourney(graph, 777UL, 1, 1u, 0, 0, 10100u), Is.True);
            nav.OnSceneEntered(777UL, 2, 4u, 10.0, 0.0);
            Assert.That(ended.Select(e => e.reason),
                Is.EqualTo(new[] { CrossMapNavEndReason.Disconnected, CrossMapNavEndReason.Disconnected }));
            Assert.That(portals, Is.Empty);

            // 切图失败只在等切图那一段才算数，走路途中收到不相干的失败不打断行程。
            ended.Clear();
            Assert.That(nav.StartJourney(graph, 777UL, 1, 1u, 0, 0, 10100u), Is.True);
            nav.OnTransitionFailed();
            Assert.That(nav.State, Is.EqualTo(CrossMapNavState.WalkingToPortal));
            nav.Tick(777UL, 1, 1u, 50.0, 0.0);
            nav.OnTransitionFailed();
            Assert.That(ended, Is.EqualTo(new[] { (CrossMapNavEndReason.TransitionFailed, 10100u) }));
        }

        [Test]
        public void AutoNavigator_RefusesImpossibleJourneys_AndHandlesATargetInTheCurrentMap()
        {
            var graph = TwoHopGraph();
            var nav = new CrossMapAutoNavigator();
            var ended = new List<CrossMapNavEndReason>();
            var walks = new List<(uint scene, double x, double z)>();
            nav.JourneyEnded += (reason, _) => ended.Add(reason);
            nav.WalkDestinationRequested += (scene, x, z) => walks.Add((scene, x, z));

            Assert.That(nav.StartJourney(null, 777UL, 1, 1u, 0, 0, 4u), Is.False);
            Assert.That(nav.StartJourney(graph, 777UL, 1, 0u, 0, 0, 4u), Is.False);
            Assert.That(nav.StartJourney(graph, 777UL, 1, 1u, 0, 0, 0u), Is.False);
            Assert.That(nav.StartJourney(graph, 777UL, 1, 1u, 0, 0, 999u), Is.False);
            Assert.That(nav.StartJourney(graph, 777UL, 1, 1u, 0, 0, 4u, edgeFilter: _ => false), Is.False);
            Assert.That(ended, Is.EqualTo(Enumerable.Repeat(CrossMapNavEndReason.Unreachable, 5)));
            Assert.That(walks, Is.Empty);
            Assert.That(nav.IsActive, Is.False);

            // 目标就是当前图：没给坐标算已经到了；给了坐标只在图内走，不过任何门。
            ended.Clear();
            Assert.That(nav.StartJourney(graph, 777UL, 1, 4u, 0, 0, 4u), Is.True);
            Assert.That(ended, Is.EqualTo(new[] { CrossMapNavEndReason.Arrived }));
            Assert.That(walks, Is.Empty);

            Assert.That(nav.StartJourney(graph, 777UL, 1, 4u, 0, 0, 4u, 30, 5), Is.True);
            Assert.That(nav.State, Is.EqualTo(CrossMapNavState.WalkingToFinalTarget));
            Assert.That(walks, Is.EqualTo(new[] { (4u, 30.0, 5.0) }));
        }

        [Test]
        public void AutoNavigator_ChainsMultiHopJourney_CancelsCleanly_AndCapsReplans()
        {
            var graph = TwoHopGraph();
            var nav = new CrossMapAutoNavigator();
            var walkTargets = new List<(uint scene, double x, double z)>();
            var triggeredPortals = new List<uint>();
            CrossMapNavEndReason ended = CrossMapNavEndReason.None;

            nav.WalkDestinationRequested += (s, x, z) => walkTargets.Add((s, x, z));
            nav.PortalTransitionRequested += e => triggeredPortals.Add(e.PortalId);
            nav.JourneyEnded += (r, _) => ended = r;

            Assert.That(nav.StartJourney(graph, 777UL, 1, 1u, 0, 0, 10100u, 30, 0), Is.True);
            Assert.That(nav.State, Is.EqualTo(CrossMapNavState.WalkingToPortal));
            Assert.That(walkTargets[^1], Is.EqualTo((1u, 50.0, 0.0)));

            // 抵达图 1 出口 -> 触发门 1
            nav.Tick(777UL, 1, 1u, 49.0, 0.0);
            Assert.That(nav.State, Is.EqualTo(CrossMapNavState.WaitingSceneTransition));
            Assert.That(triggeredPortals, Is.EqualTo(new uint[] { 1u }));

            // 落地 4 -> 自动走向门 3
            nav.OnSceneEntered(777UL, 1, 4u, 10.0, 0.0);
            Assert.That(nav.State, Is.EqualTo(CrossMapNavState.WalkingToPortal));
            Assert.That(walkTargets[^1], Is.EqualTo((4u, 90.0, 0.0)));

            // 抵达图 4 出口 -> 触发门 3
            nav.Tick(777UL, 1, 4u, 89.5, 0.0);
            Assert.That(triggeredPortals, Is.EqualTo(new uint[] { 1u, 3u }));

            // 落地目标图 10100 -> 走向最终坐标 (30, 0) 并抵达
            nav.OnSceneEntered(777UL, 1, 10100u, 15.0, 0.0);
            Assert.That(nav.State, Is.EqualTo(CrossMapNavState.WalkingToFinalTarget));
            nav.Tick(777UL, 1, 10100u, 29.5, 0.0);
            Assert.That(nav.IsActive, Is.False);
            Assert.That(ended, Is.EqualTo(CrossMapNavEndReason.Arrived));

            // 偏离预期落地防死循环：最多重规划 1 次，第 2 次偏离直接终止
            ended = CrossMapNavEndReason.None;
            Assert.That(nav.StartJourney(graph, 777UL, 2, 1u, 0, 0, 10100u), Is.True);
            nav.OnSceneEntered(777UL, 2, 1u, 0, 0); // 第 1 次偏离 -> 重规划
            Assert.That(nav.IsActive, Is.True);
            nav.OnSceneEntered(777UL, 2, 1u, 0, 0); // 第 2 次偏离 -> 终止
            Assert.That(nav.IsActive, Is.False);
            Assert.That(ended, Is.EqualTo(CrossMapNavEndReason.MaxReplansExceeded));
        }

        [Test]
        public void WorldMapV3_IrregularButtonsOpenMapPreview_AndSupportTravelNeighborAndAutoWalk()
        {
            var root = new GameObject("WorldMapNineCitiesUiTest", typeof(RectTransform));
            try
            {
                var design = QdaoUguiFactory.CreateCenteredRect("Design", root.transform, 2560, 1080);
                var window = new CityTravelWindow(design);
                window.SetDestinations(CityTravelUiRoot.CreateDestinations());
                window.Show(1u, "spring");

                // 画面热点只对应 V3 的七处地标，全部目的地另由游历抽屉覆盖。
                foreach (uint sid in CityTravelWindowTests.V3Hotspots())
                {
                    var cityBtn = FindButton(root.transform, "WorldMapPin_" + sid);
                    Assert.That(cityBtn.gameObject.activeInHierarchy, Is.True, "小城市不规则按钮应可见：" + sid);
                    var poly = cityBtn.GetComponent<IrregularPolygonImage>();
                    Assert.That(poly, Is.Not.Null);
                    Assert.That(poly.NormalizedPolygon, Is.Not.Null.And.Length.GreaterThanOrEqualTo(6));

                    cityBtn.onClick.Invoke();
                    Assert.That(window.IsCityPreviewVisible, Is.True);
                    Assert.That(window.PreviewSceneConfigId, Is.EqualTo(sid));
                    var previewImg = root.GetComponentsInChildren<RawImage>(true).Single(r => r.name == "CityPreviewImage");
                    Assert.That(previewImg.texture, Is.Not.Null, "城市地图预览图不应为空：" + sid);
                    window.CloseCityPreview();
                    Assert.That(window.IsCityPreviewVisible, Is.False);
                }

                // 在地图预览图内点击邻城按钮可直接切换预览，点击前往触发正式传送
                uint directScene = 0u;
                string directAppearance = null;
                window.AppearanceTravelRequested += (s, a) => { directScene = s; directAppearance = a; };
                FindButton(root.transform, "WorldMapPin_9000").onClick.Invoke();
                Assert.That(window.PreviewSceneConfigId, Is.EqualTo(9000u));
                FindButton(root.transform, "CityPreviewNeighbor_34").onClick.Invoke();
                Assert.That(window.PreviewSceneConfigId, Is.EqualTo(34u));
                FindButton(root.transform, "CityPreviewTravelBtn").onClick.Invoke();
                Assert.That(directScene, Is.EqualTo(34u));
                Assert.That(directAppearance, Is.EqualTo(CurrentMapCatalog.FindForOnline(34u).Appearance));

                // 点击地图预览图内「自动寻路前往」触发无缝跨图寻路事件并关闭预览
                uint navScene = 0u;
                window.CrossMapAutoNavigateRequested += s => navScene = s;
                FindButton(root.transform, "WorldMapPin_18000").onClick.Invoke();
                FindButton(root.transform, "CityPreviewAutoWalkBtn").onClick.Invoke();
                Assert.That(navScene, Is.EqualTo(18000u));
                Assert.That(window.IsCityPreviewVisible, Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void DouyinTransitionCurve_ContinuousHandoff_BellBlur_AndPredictivePrewarm()
        {
            // 等待期微推进 -> 落地无缝承接，验证零跳变连续性与收尾严格归位
            var waitEnd = DouyinTransitionCurveModel.EvaluateWaitingDrift(0.35f, DouyinTransitionStyle.DirectionalFlow);
            Assert.That(waitEnd.SlideAmount, Is.GreaterThan(0f).And.LessThan(0.1f));
            Assert.That(waitEnd.OutgoingZoomScale, Is.GreaterThan(1f).And.LessThan(1.04f));

            var start = DouyinTransitionCurveModel.EvaluateMorph(
                0f, DouyinTransitionStyle.DirectionalFlow, waitEnd.SlideAmount, waitEnd.OutgoingZoomScale);
            var mid = DouyinTransitionCurveModel.EvaluateMorph(
                0.5f, DouyinTransitionStyle.DirectionalFlow, waitEnd.SlideAmount, waitEnd.OutgoingZoomScale);
            var end = DouyinTransitionCurveModel.EvaluateMorph(
                1f, DouyinTransitionStyle.DirectionalFlow, waitEnd.SlideAmount, waitEnd.OutgoingZoomScale);

            Assert.That(start.SlideAmount, Is.EqualTo(waitEnd.SlideAmount).Within(1e-5f), "等待期切入主过渡应零跳变");
            Assert.That(start.OutgoingZoomScale, Is.EqualTo(waitEnd.OutgoingZoomScale).Within(1e-5f));
            Assert.That(start.MotionBlurStrength, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(mid.MotionBlurStrength, Is.GreaterThan(0.6f), "中段速度钟形曲线应驱动显著动态模糊");
            Assert.That(end.MotionBlurStrength, Is.EqualTo(0f).Within(1e-5f), "收尾动态模糊必须严格归零");
            Assert.That(end.SlideAmount, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(end.IncomingCameraGlideRemaining, Is.EqualTo(0f).Within(1e-5f), "收尾镜头惯性必须归零回 1:1 线性跟镜");
            Assert.That(end.IncomingCameraZoomBoost, Is.EqualTo(0f).Within(1e-5f));

            // 风格分派：陆路/渡口用方向流转，地宫/云坛用中心推镜穿越
            Assert.That(DouyinTransitionCurveModel.ResolveStyleForPortalKind(1), Is.EqualTo(DouyinTransitionStyle.DirectionalFlow));
            Assert.That(DouyinTransitionCurveModel.ResolveStyleForPortalKind(3), Is.EqualTo(DouyinTransitionStyle.RadialZoomThrough));

            // 速度方向预测预热：玩家在 (0,0) 向东高速奔跑，提前 25m 预测东门(101)而非同距身后的西门(102)
            var eastPortal = MakeEdge(101, 201, 1, 14, 25, 0, 5, 0, prefetchRadius: 15f);
            var westPortal = MakeEdge(102, 202, 1, 40140, -25, 0, 5, 0, prefetchRadius: 15f);
            uint predictedEast = DouyinTransitionCurveModel.EvaluatePredictivePrewarm(
                0, 0, 9.0, 0.0, new[] { eastPortal, westPortal });
            uint predictedWest = DouyinTransitionCurveModel.EvaluatePredictivePrewarm(
                0, 0, -9.0, 0.0, new[] { eastPortal, westPortal });
            Assert.That(predictedEast, Is.EqualTo(101u), "向东跑动应提前 25m 预测预热东门目标图");
            Assert.That(predictedWest, Is.EqualTo(102u), "向西跑动应提前 25m 预测预热西门目标图");
        }

        [Test]
        public void AdjacentMapEdgeStitch_AllRealPortals_AntisymmetryZeroHardEdgeAndAlphaComplementarity()
        {
            var graph = WorldPortalCatalog.Graph;
            Assert.That(graph, Is.Not.Null);
            int checkedPairs = 0;

            foreach (uint sceneId in graph.AllSceneIds)
            {
                var mapA = CurrentMapCatalog.Find(sceneId);
                Assert.That(mapA, Is.Not.Null);
                var rectA = new WorldRect2D(mapA.WorldRect.xMin, mapA.WorldRect.yMin, mapA.WorldRect.width, mapA.WorldRect.height);

                foreach (var forward in graph.GetOutgoingPortals(sceneId))
                {
                    Assert.That(graph.TryGetPortal(forward.PairPortalId, out var reverse), Is.True,
                        "缺少成对返程门：" + forward.PortalId);
                    var mapB = CurrentMapCatalog.Find(forward.ToSceneId);
                    Assert.That(mapB, Is.Not.Null);
                    var rectB = new WorldRect2D(mapB.WorldRect.xMin, mapB.WorldRect.yMin, mapB.WorldRect.width, mapB.WorldRect.height);

                    var pAB = AdjacentMapEdgeStitchModel.ComputePlacement(forward, reverse, rectA, rectB);
                    var pBA = AdjacentMapEdgeStitchModel.ComputePlacement(reverse, forward, rectB, rectA);

                    // 1. 严格反对称：主/邻互换后世界偏移、交界法线、波形符号均互为相反数
                    Assert.That(pAB.DeltaX + pBA.DeltaX, Is.EqualTo(0d).Within(1e-9), "DeltaX 不反对称：" + forward.PortalId);
                    Assert.That(pAB.DeltaZ + pBA.DeltaZ, Is.EqualTo(0d).Within(1e-9), "DeltaZ 不反对称：" + forward.PortalId);
                    Assert.That(pAB.SeamNormalX + pBA.SeamNormalX, Is.EqualTo(0d).Within(1e-9));
                    Assert.That(pAB.SeamNormalZ + pBA.SeamNormalZ, Is.EqualTo(0d).Within(1e-9));
                    Assert.That(pAB.ContourSign + pBA.ContourSign, Is.EqualTo(0f).Within(1e-6f));

                    // 2. 零硬边/零露黑缝：A 图在 +N 侧、B 图在 -N 侧都完整覆盖羽化半宽 + 地形起伏振幅
                    double minSupport = pAB.SeamHalfWidthMeters + pAB.ContourAmplitudeMeters;
                    double marginA = AdjacentMapEdgeStitchModel.ComputeRayMarginToRect(
                        pAB.SeamCenterX, pAB.SeamCenterZ, pAB.SeamNormalX, pAB.SeamNormalZ, rectA);
                    double marginB = AdjacentMapEdgeStitchModel.ComputeRayMarginToRect(
                        pBA.SeamCenterX, pBA.SeamCenterZ, pBA.SeamNormalX, pBA.SeamNormalZ, rectB);
                    Assert.That(marginA, Is.GreaterThanOrEqualTo(minSupport - 1e-6),
                        $"主图 A 边沿余量不足（会露黑缝）：portal={forward.PortalId}, marginA={marginA:F2}");
                    Assert.That(marginB, Is.GreaterThanOrEqualTo(minSupport - 1e-6),
                        $"邻图 B 边沿余量不足（会出现硬切线）：portal={forward.PortalId}, marginB={marginB:F2}");

                    // 3. 逐像素互补恒等：alpha(A->B, wA) + alpha(B->A, wA - delta) == 1.0（过界瞬间 0 像素跳变）
                    double tanX = -pAB.SeamNormalZ;
                    double tanZ = pAB.SeamNormalX;
                    for (int di = -8; di <= 8; di += 2)
                    {
                        for (int ti = -12; ti <= 12; ti += 6)
                        {
                            double wAx = pAB.SeamCenterX + pAB.SeamNormalX * di + tanX * ti;
                            double wAz = pAB.SeamCenterZ + pAB.SeamNormalZ * di + tanZ * ti;
                            var (wBx, wBz) = AdjacentMapEdgeStitchModel.RebaseWorldPosition(wAx, wAz, pAB.DeltaX, pAB.DeltaZ);
                            double aAB = AdjacentMapEdgeStitchModel.EvaluateSeamAlpha(pAB, wAx, wAz);
                            double aBA = AdjacentMapEdgeStitchModel.EvaluateSeamAlpha(pBA, wBx, wBz);
                            Assert.That(aAB + aBA, Is.EqualTo(1.0d).Within(1e-6),
                                $"交界带像素互补不成立：portal={forward.PortalId} offset=({di},{ti})");

                            // 浮点原点重基准往返精确还原
                            var (backX, backZ) = AdjacentMapEdgeStitchModel.RebaseWorldPosition(wBx, wBz, pBA.DeltaX, pBA.DeltaZ);
                            Assert.That(backX, Is.EqualTo(wAx).Within(1e-9));
                            Assert.That(backZ, Is.EqualTo(wAz).Within(1e-9));
                        }
                    }

                    // 4. 镜头联合安全边界：远离时保持原边界，接近时仅沿出口法线侧向邻图内柔和放开
                    var noRelax = AdjacentMapEdgeStitchModel.ComputeExpandedCameraBounds(rectA, rectB, pAB, 0f);
                    Assert.That(noRelax.XMin, Is.EqualTo(rectA.XMin).Within(1e-9));
                    Assert.That(noRelax.XMax, Is.EqualTo(rectA.XMax).Within(1e-9));
                    Assert.That(noRelax.ZMin, Is.EqualTo(rectA.ZMin).Within(1e-9));
                    Assert.That(noRelax.ZMax, Is.EqualTo(rectA.ZMax).Within(1e-9));

                    var fullRelax = AdjacentMapEdgeStitchModel.ComputeExpandedCameraBounds(rectA, rectB, pAB, 1f);
                    Assert.That(fullRelax.Width, Is.GreaterThanOrEqualTo(rectA.Width - 1e-6));
                    Assert.That(fullRelax.Height, Is.GreaterThanOrEqualTo(rectA.Height - 1e-6));
                    checkedPairs++;
                }
            }

            // 任意两图都能往返，成对的门至少连成一棵树；按已接入的地图数算，增删地图不用回来改这个数。
            Assert.That(checkedPairs, Is.GreaterThanOrEqualTo(2 * (CurrentMapCatalog.All.Count - 1)));

            // 5. 真正切图才过渡的包络检查：首帧 100% 旧图零跳变，中段完全展开双边融合，收尾归零卸载零弹出
            var env0 = AdjacentMapEdgeStitchModel.EvaluateCrossingSeam(0f);
            var envMid = AdjacentMapEdgeStitchModel.EvaluateCrossingSeam(0.5f);
            var env1 = AdjacentMapEdgeStitchModel.EvaluateCrossingSeam(1f);
            Assert.That(env0.SeamReveal, Is.EqualTo(0f).Within(1e-6f));
            Assert.That(env0.TrailingOpacity, Is.EqualTo(1f).Within(1e-6f));
            Assert.That(env0.CameraPanAlpha, Is.EqualTo(0f).Within(1e-6f));
            Assert.That(envMid.SeamReveal, Is.EqualTo(1f).Within(1e-6f));
            Assert.That(envMid.TrailingOpacity, Is.EqualTo(1f).Within(1e-6f));
            Assert.That(env1.TrailingOpacity, Is.EqualTo(0f).Within(1e-6f));
            Assert.That(env1.CameraPanAlpha, Is.EqualTo(1f).Within(1e-6f));
            Assert.That(AdjacentMapEdgeStitchModel.ComputeCrossingDurationSeconds(10d),
                Is.InRange(AdjacentMapEdgeStitchModel.MinCrossingPanDurationSeconds, AdjacentMapEdgeStitchModel.MaxCrossingPanDurationSeconds));
            Assert.That(AdjacentMapEdgeStitchModel.ComputeCrossingDurationSeconds(60d),
                Is.InRange(AdjacentMapEdgeStitchModel.MinCrossingPanDurationSeconds, AdjacentMapEdgeStitchModel.MaxCrossingPanDurationSeconds));
        }

        [Test]
        public void EveryMapAndRegionInTheTopologyHasATranslatedName()
        {
            string enPack = System.IO.Path.Combine(Application.dataPath, "StreamingAssets", "Localization",
                MmorpgClient.Localization.UiLanguageCatalog.BinaryFileName(MmorpgClient.Localization.UiLanguageCatalog.En));
            MmorpgClient.Localization.UiText.LoadPackBytes(System.IO.File.ReadAllBytes(enPack));
            try
            {
                // 没在 WorldPortalCatalog 的 SceneNameTextIds / RegionTextIds 登记的，退回拓扑里的中文名。
                var graph = WorldPortalCatalog.Graph;
                var chinese = new System.Text.RegularExpressions.Regex("[\u3400-\u9fff]");
                string[] untranslated = graph.AllSceneIds
                    .Select(sceneId => (Id: sceneId.ToString(), Name: WorldPortalCatalog.ResolveFriendlyName(sceneId, null)))
                    .Concat(graph.Regions.Select(region => (Id: region.Id, Name: WorldPortalCatalog.ResolveRegionName(region))))
                    .Where(entry => string.IsNullOrEmpty(entry.Name) || chinese.IsMatch(entry.Name))
                    .Select(entry => $"{entry.Id}: {entry.Name}").ToArray();
                Assert.That(untranslated, Is.Empty, "Register a UiText id for these maps or regions in WorldPortalCatalog");
            }
            finally
            {
                MmorpgClient.Localization.UiText.ResetForTests(disableAutoProbe: false);
            }
        }

        // 1 —门1/2— 4 —门3/4— 10100
        private static WorldPortalGraph TwoHopGraph() => new(1u, new[]
        {
            MakeEdge(1, 2, 1, 4, 50, 0, 10, 0),
            MakeEdge(2, 1, 4, 1, 0, 0, 40, 0),
            MakeEdge(3, 4, 4, 10100, 90, 0, 15, 0),
            MakeEdge(4, 3, 10100, 4, 0, 0, 80, 0),
        });

        private static WorldPortalEdge MakeEdge(
            uint id,
            uint pairId,
            uint from,
            uint to,
            double fx,
            double fz,
            double tx,
            double tz,
            float triggerRadius = 3.2f,
            float prefetchRadius = 20f)
            => new(
                id, pairId, from, to,
                fx, fz, tx, tz,
                fz, fx, 0.0, tz, tx, 0.0,
                triggerRadius, prefetchRadius,
                "East", "West", 1, "测试出口", true);

        private static Button FindButton(UnityEngine.Transform root, string name)
        {
            foreach (var button in root.GetComponentsInChildren<Button>(true))
                if (button.name == name) return button;
            Assert.Fail("未找到按钮：" + name);
            return null;
        }
    }
}
