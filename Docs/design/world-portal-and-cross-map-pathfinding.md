# 大世界地图传送门、跨图分层寻路与拓扑图校验设计

> 创建日期：2026-12-10（2026-12-23 升级：真正切图瞬间才触发的 3D 世界空间双图边沿无缝过渡，平时绝不提前显示邻图、零模糊/零马赛克）  
> 状态：**客户端全链路已落地并验证（当前 9 张正式开放地图真实 walkmask 传送门拓扑 `world_portals.json`、纯 C# 图模型与 BFS/Dijkstra/Tarjan SCC 校验、切图触发瞬间的 3D 世界空间双图边沿无缝过渡 `AdjacentMapEdgeStitch.shader` + `AdjacentMapEdgeStitchModel` + `WorldMapEdgeStitchRuntime` + `TianyongCameraController.BeginEdgeCrossingPan` + 跨图自动寻路、新版世界大地图与全部可点击小地图预览面板、EditMode 单测均已落盘；服务端 `ScenePortal` 表 / `EnterScene` 落点坐标协议为后续双服增强项）**  
> 适用仓库：`mmorpg-client`（客户端实现、EditMode 图校验单测与跨图寻路；依赖权威服务端 `xuanming-server-mmo-cpp` 与 `xuanming-server-mmo` 对齐配表与切图落点契约）  
> 关联规格：服务端 `docs/planning/world-map-play-v2.md`（开服控图与灵潮）、`Docs/rules/proto-and-tables.md`、`Docs/rules/minigame-and-app-platforms.md`

---

## 1. 需求分析

### 1.1 背景与当前现状

1. **地图资产已具备规模**：客户端 `Assets/Resources/World/QdaoMaps20261102/catalog.json`（经 `CurrentMapCatalog` 加载）与服务端 `basescene.json` 已完成 50+ 张双端一致地图的交付，每张图均包含 `walkmask`（客户端由 `TianyongNavigationGrid` 驱动 A* 寻路与连通域标记）与服务端 `scene.bin` 导航数据，部分主城/野外地图的 `navigation.json` 已带有城门、桥梁、码头等地标锚点（如归元城 `north_gate`、`west_bridge`）。
2. **现行跨图方式单一**：目前玩家切图仅支持通过 `CityTravelUiRoot` / `CityTravelWindow` 打开世界地图点选直传（发送 `EnterSceneC2SRequest`，`SceneInfoComp` 不含目标落点坐标），服务端统一把角色放到目标图 `BaseScene.spawn_x / spawn_y`。
3. **目标体验**：
   - **世界物理连通**：玩家在大世界走到地图边界出口（城门、渡口、山道、地宫入口等传送光圈/路牌）时，自然切换到对应相邻地图的**对称入口安全落点**，形成类似经典回合制 MMO 的无缝世界空间感。
   - **跨图自动寻路（核心）**：玩家点击其他地图的 NPC、任务目标、怪物点或世界地图某坐标时，客户端自动规划“先过哪几张图 → 每张图走到哪个出口 → 切图后继续跑到最终目标”的连续自动寻路。
   - **50+ 地图零配错护栏（强烈推荐）**：传送门数量上百条后，人工维护极易出现孤岛图、黑洞图（进得去回不来）、单向漏配或“落地即踩回传送圈”的乒乓死循环，必须用自动化图算法在导表/EditMode 单测阶段拦截。
   - **衍生辅助能力（可选）**：基于世界拓扑图的最短路跳数辅助规划野外难度梯度，以及按拓扑连线辅助世界大地图 UI 排布。

### 1.2 与开服控图策略的边界（强约束）

根据服务端 `docs/planning/world-map-play-v2.md`，开服初期为防止人口分散，只开放有限常驻图（其余地图按赛季/节庆限时开放）。因此传送门拓扑分为两层：
- **静态世界拓扑（全量设计）**：50+ 地图的完整邻接关系提前规划并录入配置表，保证世界观与地理结构自洽；
- **运行期开放态（受控开关）**：每条传送门带 `enabled`（或受服务端 `WorldMapOverview` 已开放地图白名单门控）；指向未开放地图的出口在客户端显示“结界未启 / 暂未开放”提示或隐藏，**绝不放开全部出口把早期玩家打散**，跨图寻路也自动忽略不可通行边。

---

## 2. 思想分析

1. **图论只用在真正需要图的地方（KISS / YAGNI）**：
   - **踩传送门切图**：不跑任何图算法，只是对当前图 1–6 条出口配置做距离判定（O(k) 查单条有向边）后发服务端权威校验。
   - **跨图自动寻路**：采用经典**两层分层寻路（Hierarchical Pathfinding）**——高层在“地图-传送门有向图”上跑最短路（BFS / Dijkstra / A*），底层复用现有 `IMapNavigation`（`TianyongNavigationGrid.FindPath` / `FindApproachPath`）做图内寻路，完全不把 50 张图的网格拼成一张巨型网格。
   - **拓扑防错**：把图连通性、强连通分量（SCC）、对称性与落点安全性固化进确定性纯 C# 模型和 EditMode 单测，把人工排错成本降为零。
2. **SRP 三层解耦与可单测性**：
   - **纯 C# 图与寻路模型**（不依赖 `UnityEngine`，放在 `Assets/Scripts/Game/WorldTravel/`）：`WorldPortalGraph`、`CrossMapRoutePlanner`、`WorldTopologyValidator`、`WorldGraphLayoutHint`（可选）。可直接在 EditMode 无场景快速单测。
   - **流程协调层**（`*Controller` / `*Navigator`）：管理跨图自动寻路状态机，订阅 `GameClient.OnSceneEntered`、`GameClient.OnDisconnected`、`TianyongPlayerController` 状态与战斗/组队拦截事件，通过只读状态快照向外通知，不直接操纵 UI 控件。
   - **表现层**（`MonoBehaviour`）：渲染当前图的传送门光圈/地标路牌，响应点击或接近触发，并在 `OnDisable`/`OnDestroy` 对称退订。
3. **服务端权威 + 客户端不越权**：
   - 客户端只做视觉提示、接近触发请求与跨图寻路编排；**能否过门、距离是否合法、目标图是否开放、最终落地坐标**一律由服务端按 `portal_id` 权威裁决，客户端绝不上传任意目标 `(x, y)` 绕过防作弊检查。
4. **双形态硬约束（WebGL2 小游戏 + App IL2CPP）**：
   - 50–100 个节点、200–400 条边的图上跑 BFS / Dijkstra / Tarjan SCC 耗时在**亚毫秒级（< 0.1 ms）**，直接在 Unity 主线程同步执行，**严禁 `Task.Run` / `Thread` / 线程池**；
   - 严禁缓存 `ScenePortalTableManager` 行对象引用（遵守 `Docs/rules/proto-and-tables.md`），模型只存不可变 `uint portalId` / `uint sceneConfigId` 或在表热更版本号变化时重建图索引。

---

## 3. 设计分析

### 3.1 跨端数据契约（`ScenePortal` 表与协议扩展草案）

> 说明：最终表结构与 `.proto` 以权威服务端仓落地为准，本节固定客户端所需的最小字段集合。

#### 1) 配置表 `ScenePortal.xlsx`（客户端导出 `ScenePortalTableManager`）

| 字段 | 类型 | 单位 / 坐标系 | 说明 |
|---|---|---|---|
| `id` | `uint32` | 永久 ID（禁复用） | 传送门唯一 ID |
| `from_scene_id` | `uint32` | `BaseScene.id` | 所在源地图 ID |
| `from_x`, `from_y`, `from_z` | `double` | 服务端 Z-up | 源地图出口中心点；客户端经 `WorldCoordinateConverter.ServerToUnity` 转为 Unity Y-up |
| `trigger_radius_m` | `float` | 米（世界单位） | 踩踏触发半径（建议 `2.0–3.5`） |
| `to_scene_id` | `uint32` | `BaseScene.id` | 目标地图 ID |
| `to_x`, `to_y`, `to_z` | `double` | 服务端 Z-up | 目标地图**安全落点**（必须位于返回门触发半径之外） |
| `pair_portal_id` | `uint32` | `ScenePortal.id` | 对应返程传送门 ID（0 表示合法单向门，如秘境单向跳崖/出口） |
| `portal_kind` | `uint32` | 枚举 | `1=常驻陆路出口 / 2=渡口船夫 / 3=地宫层间口 / 4=限时活动口` |
| `display_name_key` | `string` | 多语言 Key | 路牌显示名（如“通往青岚镇”） |
| `min_level` | `uint32` | 等级 | 进入门槛（0 表示无限制） |
| `enabled` | `uint32` | `0/1` | 静态配置开关（默认仅对已开放地图置 1） |

#### 2) 切图协议扩展（服务端落地时同步）

- 优先在现有 `EnterSceneC2SRequest` 追加可选字段 `uint32 via_portal_id = 2`（不传或为 `0` 时维持现有大地图直传落到 `BaseScene.spawn_x/y` 语义，完全向后兼容）；
- 服务端收到 `via_portal_id > 0` 时：
  1. 校验玩家当前 `scene_config_id == portal.from_scene_id`；
  2. 校验玩家权威坐标到 `(portal.from_x, portal.from_y)` 的距离 `<= portal.trigger_radius_m + kNetworkToleranceM`；
  3. 校验 `portal.enabled == 1`、目标图开放白名单、等级门槛、非战斗/非冻结/非组队队员越权；
  4. 校验通过后按 `(portal.to_x, portal.to_y, portal.to_z)` 落地目标场景（同区复用现有 `EnterScene` + `CityTravelRequest` 75 秒交接预算）。

---

### 3.2 模块一：单图出口触发切图（不需图算法）

1. **触发方式**：支持**自动踩圈触发**（角色脚底 `TianyongPlayerController.FeetPosition` 进入 `trigger_radius_m` 且本地未在传送中）与**点击路牌触发**（自动调用 `SetDestination` 走到出口前触发）。
2. **防抖与防乒乓保护（客户端侧）**：
   - 切图刚落地目标图后，维护一个 `arrivalPortalSuppressRadius`（或落地冷却 `1.0s` + **“必须先离开返程门触发圈至少 1 次（滞回出圈 `trigger_radius_m + 1.5m`）”**），彻底杜绝因网络拉扯或微移引发的二次回传。
   - 复用 `CityTravelRequest` 管理在途唯一请求与 75 秒交接超时，禁止同一帧连发多次过门请求。
3. **状态拦截**：以下状态静默不触发自动踩圈——战斗中（`BattleUiRoot.IsBattleLayerVisible`）、组队跟随服务器驱动（`TianyongPlayerController.ServerDriven == true`，队员由队长切图带动）、跨区重定向中、已存在在途换图请求。

---

### 3.3 模块二：跨图自动寻路（核心 · 分层寻路）

#### 1) 图模型定义（`WorldPortalGraph`）

- **顶点（Vertex）**：每张可用大世界地图 `scene_config_id`（精确模式下细化为“传送点/入口锚点”，见下方 Dijkstra 权重说明）。
- **有向边（Directed Edge）**：每条同时满足以下条件的 `ScenePortal`：
  - `enabled == 1`；
  - `from_scene_id` 与 `to_scene_id` 均在当前可用在线地图集合内（`CurrentMapCatalog.FindForOnline(id) != null`，且若服务端已下发 `WorldMapOverview` 白名单，则须在开放集合中）；
  - 满足玩家当前 `min_level`（或由调用方传入 `Func<uint, bool> portalFilter` 过滤）。

#### 2) 算法选型与两档策略（`CrossMapRoutePlanner`）

| 策略 | 算法 | 适用场景 | 边权设计 | 复杂度（V≤100, E≤400） |
|---|---|---|---|---|
| **最少过图次数（默认首期）** | **BFS（广度优先搜索）** | 地图数 ≤ 80、玩家更在意“少读几次切图条” | 每条传送门边权 = 1 | O(V + E)，< 0.05 ms |
| **最短总耗时（进阶推荐）** | **Dijkstra / A\*** | 同两张图存在多出口、或大地图（如 320×160 归元城）横穿耗时显著 | 见下方精确代价模型 | O((V' + E') log V')，< 0.2 ms |

**Dijkstra / A\* 精确代价模型（把图内步行距离算进权重）**：
- 在“锚点级图（Portal-Anchor Graph）”上建图，节点不再只是整张地图，而是：
  - 起点 `S_start = (startScene, playerFeetPos)`；
  - 每个传送门的入口落点 `A_in(p) = (p.to_scene_id, p.to_pos)` 与出口触发点 `A_out(p) = (p.from_scene_id, p.from_pos)`；
  - 终点 `S_goal = (targetScene, targetPos)`。
- **两类有向边**：
  1. **跨图边** `A_out(p) → A_in(p)`：代价 = `PortalTransitionPenaltySec`（固定过图切场景折算耗时，如 `3.0s`，避免为了省 5 米走路多过一次图）；
  2. **图内步行边** `u → v`（同一张图内的两个锚点）：代价 = `InnerWalkDistance(u, v) / PlayerMoveSpeed`：
     - **当前已加载地图**：直接用 `IMapNavigation.FindPath`（或缓存直线下界）算起点到各出口真实距离；
     - **未加载的中间地图**：**不在运行期加载其 `walkmask` 纹理**（避免小游戏内存暴涨与 IO 卡顿），而是读取离线构建阶段预烘焙的轻量静态表 `MapPortalInnerDistance`（每张图仅存 `K × K` 对“入口落点 → 出口触发点”的真实 A* 路径长度，`K ≤ 6`，全服 50 张图总大小 < 20 KB）；若缺失则退化为欧氏距离估算。
- **A\* 启发函数 `h(node)`**：若仅按过图耗时与图内步行，若无全局统一 2D 大地图坐标，可直接令 `h = 0`（等价于精确 Dijkstra，在 400 条边规模下已亚毫秒级，零过度设计）；若后续大地图提供一致的世界平面坐标且满足下界约束，可接入可采纳启发式加速。

#### 3) 分层寻路执行状态机（`CrossMapAutoNavigator`）

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Planning : "RequestNavigate(targetScene, targetPos, onArrived)"
    Planning --> WalkingToPortal : "多图路径：取队首 portalId"
    Planning --> WalkingToFinalTarget : "同图目标：直接本图寻路"
    Planning --> Failed : "图不可达 / 目标门封印 / 被拦截"
    WalkingToPortal --> WaitingSceneTransition : "进入出口触发半径 → 发 EnterScene(via_portal_id)"
    WaitingSceneTransition --> ReconcilingAfterSceneEnter : "收到 GameClient.OnSceneEntered 且地图安装完成"
    ReconcilingAfterSceneEnter --> WalkingToPortal : "还有下一跳 portal"
    ReconcilingAfterSceneEnter --> WalkingToFinalTarget : "已到达 targetScene"
    ReconcilingAfterSceneEnter --> Planning : "实际落地地图与预期不一致 → 仅允许重规划 1 次"
    WalkingToFinalTarget --> Arrived : "距离 targetPos <= arrivalTolerance"
    WalkingToPortal --> Cancelled : "玩家手动点地/按方向键 / 进战斗 / 进组队跟随 / 断线"
    WalkingToFinalTarget --> Cancelled : "玩家手动打断 / 进战斗 / 断线"
    WaitingSceneTransition --> Cancelled : "切图失败 Tip / 75s 超时 / 断线"
    Arrived --> Idle
    Failed --> Idle
    Cancelled --> Idle
```

**关键状态约束**：
1. **单线连续跑图与切图交接**：`TianyongMapRuntime` 在 `HandleSceneEntered` 装完新地图并重建 `TianyongNavigationGrid` 与 `TianyongPlayerController` 后，发出只读事件通知 `CrossMapAutoNavigator`；后者核对 `(PlayerId, SessionGeneration)` 与新场景 ID 一致后，自动驱动 `TianyongPlayerController.SetDestination(...)` 跑向下一跳出口或最终坐标。
2. **明确打断规则**：
   - 玩家主动点击地面 / 按移动键 / 手动打开大地图直传其他图 → 立刻 `Cancel(ManualOverride)`；
   - 进入回合制战斗或切换为组队跟随 `ServerDriven == true` → 立刻 `Cancel`（或可选“战斗结束不自动续跑，避免误跑进危险区”，首期统一按**遇战即停**最安全）；
   - 断线 / 重定向 / 切图返回拒绝 Tip → 立刻 `Cancel` 并把可读原因反馈给调用方/Toast。
3. **防死循环上限**：整次跨图任务设置最大跳数护栏（如 `MaxHops = 20`）与“落地偏离预期时最多重规划 1 次”，防止配置异常或服务端把人强制回城时无限循环跑图。

---

### 3.4 模块三：导表 / EditMode 单测图算法防配错（强烈推荐）

把所有防错检查写成纯 C# `WorldTopologyValidator`（脱离运行时场景，可在客户端 `Assets/Tests/EditMode/WorldTravel/WorldTopologyValidationTests.cs` 一键跑通，且可复用于导表 CI 门禁）：

| 编号 | 校验项 | 所用算法 / 数据源 | 拦截的真实事故 |
|---|---|---|---|
| **V1** | **基础引用与 ID 合法性** | 线性扫描 + `HashSet` | `portal_id` 重复、`from_scene_id` / `to_scene_id` 不在 `BaseScene`/`catalog.json`、自环边（`from == to` 且未显式标为同图内传送）、触发半径 `<= 0` |
| **V2** | **全图可达性（防孤岛图）** | 从主城 `归元城(1)` 出发跑 **BFS**（分别对“全量静态拓扑”和“当前 `enabled=1` 开放子图”各跑一次） | 某张已开放野外图从主城怎么走都到不了 |
| **V3** | **强连通性（防黑洞图 / 死胡同）** | **Tarjan 强连通分量（SCC）算法** | 玩家走进某个山谷/地宫后没有返回边（或只形成局部环回不了主城），被迫卡死 |
| **V4** | **双向对称性检查** | 边表配对检查（`pair_portal_id`） | 配了 `A → B` 忘了配 `B → A`；或 `pair_portal_id` 指向的门不是 `B → A`（显式标记 `is_one_way = true` 的特殊单向秘境门除外） |
| **V5** | **坐标可行走与连通域一致** | 加载对应地图 `walkmask` 构建 `TianyongNavigationGrid`（利用其既有的 `IsWalkable` 与 `LabelConnectedDomains()`） | 出口点或落点配在墙里/水里/越界；或落点虽可走但落在孤立小岛上、与本图 `Spawn` 和其他出口不在同一连通域 |
| **V6** | **防乒乓死循环间距校验** | 目标图上计算 `Distance(portal.to_pos, anyOutboundPortalOnToScene.from_pos)` | 传进 B 图后直接落在 B→A（或 B 图任一出口）的 `trigger_radius_m + 1.5m` 缓冲圈内，导致落地即被传回去 |
| **V7** | **图内预烘焙距离一致性（启用 Dijkstra 时）** | 对每张图任意 `(入口落点, 出口触发点)` 跑 `TianyongNavigationGrid.FindPath` | 预烘焙 `MapPortalInnerDistance` 过期或图内实际被建筑阻断不可达 |

> **Tarjan SCC 判断标准**：
> 设 $G_{\text{open}}$ 为所有“当前开放常驻图”及其 `enabled == 1` 且非单向秘境边构成的有向图。验收硬条件：**主城 `归元城(1)` 所在的强连通分量必须覆盖 $G_{\text{open}}$ 的 100% 顶点**（即任意开放图既能从主城走到，也能靠步行走回主城）。

---

### 3.5 模块四：难度梯度与大地图连线排布（可选 · 辅助工具）

本模块严格定位为**离线辅助工具 / 只读元数据**，不强耦合运行期核心主链路：

1. **主城最短路跳数 → 野外难度梯度校验（可选）**：
   - 以主城 `归元城(1)` 为源点在全量无权图上跑一次 **BFS**，给每张地图产出 `hopsFromMainCity`（0 跳 = 主城，1 跳 = 近郊村镇/渡口，2 跳 = 野外山林/海岛，3+ 跳 = 深层地宫/雪峰秘境）；
   - 策划在填野外明雷/怪物等级表或宠物栖息池时，可对照跳数做单调性参考（避免出现“刚出主城 1 跳门口就是满级怪把新手堵门”的断层）。
2. **大地图连线排布辅助（可选）**：
   - 现有 `CityTravelWindow.WorldMapV2.cs` 的 4 个首发图钉（`1 / 2 / 3 / 4`）直接锚定在原图坐标上，**继续保留人工原图精确锚点，不破坏 UI 1:1 原图还原红线**；
   - 若未来开放 20–50+ 张图的“多区域缩放世界图 / 探索连通总览”，可在 Editor 工具中基于 `WorldPortalGraph` 跑一次**分层树形/力导向布局（Fruchterman-Reingold）**生成初始二维节点坐标草稿与连线边清单，再导出给美术/策划手工微调定稿，**严禁运行期随机抖动排版**。

---

## 4. 漏洞分析与防御对策

| 漏洞 / 风险 | 触发场景 | 防御对策 |
|---|---|---|
| **L1：落地乒乓传送死循环** | 玩家通过 `A→B` 落到 B 图，落点离 `B→A` 触发圈太近，下一帧直接又传回 A | ① 离线校验 **V6** 强制 `落点到任一出口距离 >= trigger_radius_m + 1.5m`；② 客户端落地后增加“须先出圈一次再允许踩圈”滞回锁 + 1 秒冷却 |
| **L2：坐标轴换轴错误导致传送点飞到地图外** | 服务端表存 Z-up `(x, y, z)`，Unity 场景是 Y-up `(x, 0, z)`，直接拿 `from_x, from_y` 当 Unity `(x, z)` 会转置镜像 | 客户端一切涉及配表坐标的转换**强制只经 `WorldCoordinateConverter.ServerToUnity` / `UnityToServer`**，单测覆盖主城已知地标互转 |
| **L3：切图交接期间重复发包或旧会话回调污染** | 踩进传送圈后等待跨节点交接（最坏 75s）期间，自动寻路定时器或重连触发二次发包；或退登换号后上一账号的跨图任务继续跑 | ① 统一复用 `CityTravelRequest` 唯一在途闸门；② `CrossMapAutoNavigator` 绑定 `(PlayerId, ConnectionGeneration)`，在 `OnDisconnected` / 换角 / 进战时无条件清空任务并退订 |
| **L4：组队跟随中队员本地自动踩门 / 跨图寻路冲突** | 队员处于服务器驱动跟随（`ServerDriven == true`）时经过传送门，客户端本地又发 `EnterScene` 抢队长控制权 | `ServerDriven == true` 时彻底屏蔽本地踩门触发与 `CrossMapAutoNavigator` 启动，完全服从服务端跟随与队长切图推送 |
| **L5：未开放地图的传送门把早期玩家导空或报错** | 50+ 张图全配了静态拓扑，但开服按 V2 方案仅开放 3–4 张图；寻路把玩家导到封印门前卡住 | 图构建时同时检查 `portal.enabled == 1`、`CurrentMapCatalog.FindForOnline` 与服务端 `WorldMapOverview` 开放集；封印边不进寻路图，踩到封印门只弹清晰 Toast 提示 |
| **L6：小游戏 WebGL2 内存/线程踩红线** | 跨图寻路在运行期批量加载 50 张地图的 `walkmask` 算距离，或用 `Task.Run` 在后台线程跑 Dijkstra | ① 寻路与校验全部主线程同步执行（< 0.2 ms，零线程）；② 未加载地图绝不加载 `walkmask`，只读轻量预烘焙距离表或纯拓扑 BFS |
| **L7：配置表热更后图缓存引用悬空或陈旧** | 长期缓存 `ScenePortal` 表行对象，热更关闭某传送门后寻路仍把人导过去 | `WorldPortalGraph` 只存不可变值结构体快照（`uint` ID + `double` 坐标），并按表版本号/热更事件惰性重建，严禁缓存表行引用 |
| **L8：外挂伪造传送门原地瞬移** | 修改客户端直接发任意目标图 `via_portal_id` 跳过跑图 | 服务端 `EnterScene` 权威校验当前图 ID、玩家权威位置到源出口距离、开放状态与等级；客户端校验仅作体验前置 |

---

## 5. 步骤分析

按“**先定拓扑与契约 → 再落纯 C# 图模型与单测护栏 → 再接单图踩门 → 最后闭环跨图自动寻路与可选工具**”拆分为 5 个可独立验收的阶段：

| 阶段 | 核心产出 | 依赖前置 | 验收重点 |
|---|---|---|---|
| **P0 · 世界拓扑草图与配表定稿** | 50+ 地图分组与邻接拓扑表、出口/落点坐标采集（基于各图 `navigation.json` 与预览图）、`ScenePortal.xlsx` 与 `EnterScene` `via_portal_id` 契约 | 负责人拍板拓扑分组与开服首批开放边 | 纸面/CSV 拓扑确认无地理违和，与 V2 开服控图一致 |
| **P1 · 纯 C# 图模型与 EditMode 防错单测** | `WorldPortalGraph`、`CrossMapRoutePlanner`（BFS + Dijkstra）、`WorldTopologyValidator`（V1–V7 含 Tarjan SCC）、EditMode 单元测试集 | P0 配表/契约落盘并同步客户端 | 全量 EditMode 单测绿灯，故意注入孤岛/黑洞/乒乓坐标能精准报错 |
| **P2 · 单图传送门表现与权威切图** | 场景传送门光圈/路牌挂载（随 `TianyongMapRuntime` 装卸载）、踩圈滞回防抖、点路牌走过去触发、对接 `EnterScene(via_portal_id)` | P1 + 服务端（C++/Go & Java）支持 `via_portal_id` 落点 | 实机从主城出口走到相邻图对称入口落地、走回头路不乒乓、封印门给清晰提示 |
| **P3 · 跨图分层自动寻路闭环** | `CrossMapAutoNavigator` 状态机（接 `GameClient.OnSceneEntered` + `TianyongMapRuntime` + `TianyongPlayerController`）、打断与异常收敛、任务/NPC/地图点跨图入口接入 | P2 完成 | 跨 3–4 张图一键自动跑图到底；中途点地、进战、断线、组队跟随均干净中断不卡死 |
| **P4 · 可选增强（按需）** | 离线烘焙 `MapPortalInnerDistance` 升级精确 Dijkstra；Editor 拓扑跳数报表（难度梯度参考）与大地图连线草图导出器 | P1/P3 稳定后按需求开启 | 不影响首期交付，开启时保持主包零膨胀、UI 原图零破坏 |

---

## 6. 执行步骤（客户端研发落地清单）

### 6.1 P1：纯 C# 图模型与单测（优先可独立开工，不阻塞服务端）

1. 在 `Assets/Scripts/Game/WorldTravel/` 新增纯 C# 模块（零 `UnityEngine` 依赖，补齐 `.meta`）：
   - `WorldPortalModels.cs`：不可变值类型 `WorldPortalEdge`、`CrossMapRoutePlan`、`CrossMapRouteStep`、`TopologyValidationIssue`；
   - `WorldPortalGraph.cs`：从只读传送门快照构建邻接表与反向边索引，支持按 `enabled` / 在线目录 / 开放白名单 / 等级过滤；
   - `CrossMapRoutePlanner.cs`：
     - `PlanMinHops(graph, fromSceneId, toSceneId)`（BFS，最少过图次数）；
     - `PlanShortestTime(graph, startSceneId, startPos, targetSceneId, targetPos, innerDistanceProvider, portalPenaltySec)`（Dijkstra，含图内步行与过图权重）；
   - `WorldTopologyValidator.cs`：实现 V1–V7 校验，包含从主城出发的 **BFS 可达性** 与 **Tarjan SCC 强连通分量** 算法，以及基于 `IMapNavigation` / `TianyongNavigationGrid` 的可行走域与防乒乓间距检查。
2. 在 `Assets/Tests/EditMode/WorldTravel/` 新增 `WorldTopologyValidationTests.cs` 与 `CrossMapRoutePlannerTests.cs`（补齐 `.meta`）：
   - 覆盖正常连通图、孤岛图、单向黑洞图、非对称返程门、落点踩入返回触发圈、落点在不可走障碍/孤立连通块、多路径选最短总耗时、跨封印门自动绕路或报不可达；
   - 接入真实 `CurrentMapCatalog` + `ScenePortal` 表快照，作为后续每次改地图/改传送门的回归门禁。

### 6.2 P2：单图传送门渲染与踩圈切图

1. 在 `Assets/Scripts/World/Tianyong/`（或 `Assets/Scripts/World/CurrentMaps/`）新增 `ScenePortalRuntimePresenter`（由 `TianyongMapRuntime` 在 `TryInstallMap` / `UnloadMap` 生命周期内统一装卸，不单独常驻单例）：
   - 读取当前 `ActiveSceneConfigId` 的全部可见传送门，经 `WorldCoordinateConverter.ServerToUnity` 放置地面光圈与路牌；
   - 维护落地滞回锁（落地后记录初始所在触发圈，直到玩家走出 `trigger_radius_m + 1.5m` 才重新武装该门）；
   - 踩圈或点击路牌时检查 `ServerDriven` / 战斗态 / `CityTravelRequest.IsPending`，通过后经 `CityTravelUiRoot` 统一入口发起 `EnterScene(targetSceneConfigId, viaPortalId)`。
2. 服务端同步改动完成并通过 `.\gen.bat` 生成协议与表后，解除客户端门控桩并跑通实机往返过图。

### 6.3 P3：跨图分层自动寻路闭环

1. 新增 `CrossMapAutoNavigator`（挂接在 `GameClient` / `TianyongMapRuntime` 协作边界，对外仅暴露只读 `IsNavigating`、`CurrentPlan`、`OnStateChanged`）：
   - 启动时调用 `CrossMapRoutePlanner` 生成 `CrossMapRoutePlan`；
   - 当前图与目标图不同 → 驱动 `TianyongPlayerController.SetDestination` 走向当前跳的出口中心点；
   - 收到 `GameClient.OnSceneEntered` 且新地图 `TianyongMapRuntime` 完成安装与玩家控制器绑定 → 校验 `(PlayerId, SessionGeneration)` 后推进到下一跳或最终目标坐标；
   - 监听玩家手动点地/键盘输入、进入战斗、`ServerDriven` 变化、切图失败 Tip 与 `OnDisconnected`，任一触发即干净取消并释放引用。
2. 在 `Assets/Tests/EditMode/WorldTravel/` 补充状态机单测：覆盖 3 跳连续跑图、中途手动打断、切图拒绝收敛、落地偏离重规划 1 次后防死循环、换号后旧事件丢弃。

### 6.4 P4：可选离线工具（按需启用）

1. 新增 Editor 工具（`#if UNITY_EDITOR`，不打进运行包）：
   - **拓扑检查与跳数报表**：菜单一键跑 `WorldTopologyValidator`，输出每张图距主城 `hopsFromMainCity` 与问题清单；
   - **图内传送点距离预烘焙**：遍历每张图的 `TianyongNavigationGrid`，预计算各入口到各出口的 A* 步行距离并导出轻量 JSON/表供 Dijkstra 读取；
   - **世界大地图连线排布草图**：基于力导向/分层布局输出草图 JSON 供美术/策划参考（不修改现有 `WorldMapV2` 1:1 原图定位）。

### 6.5 编译与验收门禁

- 每次代码变更后必须执行 `pwsh -File tools/client_compile_check.ps1` 并确认主程序集与 EditMode 测试程序集零报错；
- 协议/配表变更严格走 `.\gen.bat`（或 `sync_tables.ps1` → `gen_proto.ps1` → `gen_messageids.ps1` → `client_compile_check.ps1`），禁止手改生成目录；
- 实机验收覆盖：同图往返不乒乓、跨 3 图自动寻路到底、中途打断/进战/断线不卡死、WebGL2 静态审查零线程/零异步文件 IO。
