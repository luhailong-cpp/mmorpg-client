# 客户端拉新与防流失三大产品小闭环设计（V1）：以弱胜强 · 小游戏分享直达 · 冷启动防鬼服

> **日期**：2026-12-25  
> **权威服务端配对设计**：同级服务端仓 `docs/design/growth-underdog-deeplink-and-coldstart-v1.md`  
> **平台与合规基线**：[Docs/rules/minigame-and-app-platforms.md](../rules/minigame-and-app-platforms.md) · [Docs/rules/engineering-principles.md](../rules/engineering-principles.md)

---

## 一、需求分析

在不引入任何硬编码中文字面量（全量走 `UiTextIds` 中英双语表）、不阻塞 WebGL2 单线程、不引入违规诱导分享词的前提下，客户端需完成三项闭环：

1. **「以弱胜强」方案 A + C 客户端闭环**：
   - **PVE 战败破招诊断书**：在 `CoreGameplayLoopModels.BuildTacticalReview` 与 `BattleResultPanel` 中结合权威 `BattleTrialJournalFacts`（重劈未防倒地、回春抬血 `≥ 15%` 未断疗、灵障未破重击、被控回合过多零净化）给出明确破招解法，并提供一键跳转对应关卡查看《全服最低修为破关录像榜》与直接看本局回放按钮。
   - **束修破境与《最低修为解法录》**：`TrialJournalWindow` 关卡展开区新增 3 档「束修印（85% / 70% / 55%）」开关芯片与 Top 5 最低修为破关列表（显示修为对比、一键播放录像、一键套用已拥有阵法/赛季印/灵宠）。
   - **PVP 逆鳞反杀金印与神局榜**：`RankedSettlementPanel` 与 `BattleResultPanel` 支持渲染 `BattleHighlightKind.BattleHighlightUnderdogReversal = 6`（「以弱胜强 · 跨 XX% 修为反杀」）及一键看回放/分享战报按钮；`RankedSharedDrawer`「问道名局」页签新增「高段热门 / 以弱胜强神局」双榜切换。
2. **微信 / 抖音小游戏分享直达（DeepLink Query）与跨端剪贴板口令**：
   - 扩展 `Assets/Plugins/WebGL/MmorpgMiniGame.jslib`（先判 `tt` 再判 `wx`）：桥接启动参数 `getLaunchOptionsSync().query`、前台唤醒 `onShow(res.query)`、原生主动转发 `shareAppMessage({ title, query })` 与剪贴板 `setClipboardData`。
   - 建立纯 C# `MiniGameDeepLinkModels` 与 `MiniGameDeepLinkCoordinator`：统一解析 URL/小游戏 `query`（`share=tjc|br|duel&id=<id>`）及聊天/剪贴板口令（`#TJC:<id>#`、`#BR:<id>#`、`#DUEL:<id>#`），未进城前挂起、收到 `GameClient.OnSceneEntered` 后自动直达试炼约战页、战报回放播放器或 1V1 切磋应战弹窗。
3. **冷启动防鬼服客户端收口**：
   - 收口 `RankedLobbyPanel` 与 `BattleQueuePanel` 使之严格遵守 `AllowedTeamSizes`（冷启动默认仅 `1V1` / `3V3` 可点）并共享 120 秒「继续等待 / 取消并去单人试炼」回退能力；
   - `TrialJournalUiRoot` 跨图前往三境明雷（`9000 / 34 / 30`）时记住待挑战关卡、誓约掩码与束修档位，抵达目标野外图后由 `CityTravelUiRoot` 衔接展示并支持一键按原配置开打。

---

## 二、设计分析

### 2.1 模块分层（SRP + Actor/事件隔离）

| 层级 | 新增 / 修改文件 | 职责边界 |
|---|---|---|
| **WebGL 宿主桥（Adapter 模式）** | `Assets/Plugins/WebGL/MmorpgMiniGame.jslib`、`Assets/Scripts/Core/MiniGameShareBridge.cs` | 屏蔽抖音 `tt`、微信 `wx`、浏览器 `location.search` 与原生 App `GUIUtility.systemCopyBuffer` 差异；`[MonoPInvokeCallback]` + `[Preserve]` 防 IL2CPP/WebGL 裁剪 |
| **纯 C# 推导模型（零 `UnityEngine`）** | `Assets/Scripts/Game/Share/MiniGameDeepLinkModels.cs`、`CoreGameplayLoopModels.cs`、`TrialJournalModels.cs`、`RankedModels.cs` | 口令/Query 双向编解码、破招诊断决策树、修为差距百分比计算、配招套用差异规划（可直接跑离线/EditMode 单测） |
| **通信协调层（`*Client`）** | `BattleReportClient.cs`、`BattleClient.cs`、`BattleMatchEntryClient.cs`、`RankedClient.cs` | 新增 `CreateBattleShareCard`、`GetBattleShareCard`、`GetSharedBattleReplay`、`ListTrialUnderdogSolutions`、`GetChallengeInvite`、开放切磋与 `trialRestraintTier` 参数透传 |
| **UI 与进城路由层** | `MiniGameDeepLinkCoordinator.cs`、`AppBootstrap.cs`、`BattleResultPanel.cs`、`TrialJournalWindow.cs`、`TrialJournalUiRoot.cs`、`RankedSettlementPanel.cs`、`RankedSharedDrawer.cs`、`CustomDuelChallengePanel.cs`、`SocialWindow.cs`、`CityTravelUiRoot.cs` | 订阅不可变快照与事件驱动渲染；所有 `OnEnable`/`OnDisable` 对称订阅退订，异步 RPC 回调先验对象存活与连接代次 |

### 2.2 小游戏 DeepLink 状态机

1. **采集**：`AppBootstrap.InitializeUiRuntime` 初始化 `MiniGameDeepLinkCoordinator`，立即读取一次 `MiniGameShareBridge.GetInitialQuery()` 并注册 `OnHostShowQuery` 回调。
2. **排队与去重**：解析出合法 `DeepLinkIntent(Kind, TargetId)` 后写入单槽 `_pendingIntent`；若当前已处于 `GameClient.InGame && GameClient.CurrentSceneId != 0 && BattleClient.Phase == BattlePhase.None`，下一帧主线程直接派发；否则等待 `GameClient.OnSceneEntered` 或战斗退出后派发。
3. **执行**：
   - `TrialChallengeCard (tjc)` → `BattleReportClient.GetTrialChallengeCard(id)` → `TrialJournalUiRoot.OpenForChallengeCard(card)`；
   - `BattleReplay (br)` → `BattleReportClient.FetchSharedBattleReplay(id)` → `BattleUiRoot.StartReplay`；
   - `OpenDuel (duel)` → `BattleClient.FetchChallengeInvite(id)` → `BattleChallengePopup` 展示发起者与规则，玩家点接受即调 `RespondChallenge(id, true)` 开打。

---

## 三、思想分析

- **适配器模式 + 纯模型先行**：小游戏宿主 API 在 Unity Editor 下不存在，将 URL/Query 解析与分享文案拼装抽成 100% 纯 C# 的 `MiniGameDeepLinkModels`，既能在 EditMode 完整覆盖边界单测，又避免 UI 层散落 `#if UNITY_WEBGL`。
- **零新美术切片阻塞**：全部新增交互芯片、子榜切换按钮与分享按钮均复用既有 `QdaoUguiTheme`、`TrialJournalWindow` 誓约芯片、`RankedSharedDrawer` 名局卡片与 `SocialWindow` 约战帖内嵌按钮，保持视觉统一且不破坏既有锁定界面还原度。

---

## 四、漏洞分析与防线

1. **WebGL 单线程与 IL2CPP 裁剪**：全链路仅用 `UnityWebRequest` / `GameClient` 主线程 RPC 回调与协程，零 `Task.Run` / 线程阻塞；`.jslib` 回调静态方法标注 `[MonoPInvokeCallback(typeof(...))]` 与 `[Preserve]`。
2. **抖音宿主误判为微信**：`.jslib` 所有入口严格先判 `typeof tt !== 'undefined'` 再判 `typeof wx !== 'undefined'`。
3. **多语言与合规门禁**：新增客户端可见文案全部写入 `UiText_Game.xlsx` 生成 `UiTextIds`（中英双语齐全），保证 `PlayerTextLiteralTests` 与 `RewardedAdModelAndComplianceTests` 100% 绿灯。
4. **自己点自己分享的切磋卡 / 战斗中误跳**：客户端派发前若正在战斗则暂存待战后提示，若识别到 `ChallengerPlayerId == SelfPlayerId` 则友好提示该切磋卡由本人发起并支持一键复制再分享。

---

## 五、步骤分析与执行步骤

1. 在服务端运行配表文案补丁与 `dev_tools.ps1 -Command proto-gen-run`，随后在本仓执行 `sync_tables.ps1`、`gen_proto.ps1`、`gen_messageids.ps1` 同步新 RPC 与 `UiTextIds`。
2. 实现 `MmorpgMiniGame.jslib` 分享/启动参数/剪贴板扩展、`MiniGameShareBridge.cs`、`MiniGameDeepLinkModels.cs` 与 `MiniGameDeepLinkCoordinator.cs` 并接入 `AppBootstrap.cs`。
3. 扩展 `BattleReportClient`、`BattleClient`、`BattleMatchEntryClient`、`TrialJournalModels`、`CoreGameplayLoopModels`、`RankedModels` 及对应 UI 面板（破招诊断、束修与最低修为解法榜、逆鳞反杀徽记与神局榜、一键分享直达、冷启动队列收口与三境明雷跳图续战）。
4. 新增覆盖三大闭环的 EditMode 单元测试，运行 `tools/client_compile_check.ps1`（含 WebGL / Android / iOS 平台宏核验）与自动化测试验真。
