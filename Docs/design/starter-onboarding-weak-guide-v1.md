# 客户端新手四步非阻塞情景弱引导与路牌一键直达设计（V1）

> **日期**：2026-12-25  
> **权威配对设计**：同级服务端仓 `docs/design/starter-onboarding-weak-guide-v1.md`  
> **遵守规范**：[Docs/rules/minigame-and-app-platforms.md](../rules/minigame-and-app-platforms.md) · [Docs/rules/engineering-principles.md](../rules/engineering-principles.md) · [Docs/rules/proto-and-tables.md](../rules/proto-and-tables.md)

---

## 一、需求分析

在不引入全屏黑遮罩锁死、不破坏已锁定 1:1 母图窗口排版、不阻塞微信/抖音小游戏 DeepLink 分享直达、且 C# 源码零硬编码中文字面量（全走 `UiTextIds` 中英双语表）的前提下，为《五行奇谈》客户端补齐冷启动前 5～10 分钟的 **4 步非阻塞弱引导**与 **8 条路牌任务一键直达**：

1. **进城零空窗（自动接首环 + 路牌一键前往）**：新号进城自动接取并追踪 `Mission 18（初试身手）`，右侧任务栏与顶部轻指引条支持一键打开「首领试炼 · 破阵首领（普通）」；`Mission 18..25` 全部支持一键直达对应目标面板。
2. **首战第 1 回合「人宠双指令」气泡**：生涯首战第 1 回合等待指令时，非阻塞提示「先给角色选 1 招 → 再给灵宠选 1 招」，双指令提交即消。
3. **首次首领重劈预告「一键化劲防御」气泡**：生涯首次触发 `QuickParryBtn` 可见时，在其正上方非阻塞提示点击化劲防御减伤反制，点击或完成出招即消。
4. **首胜领料 → 打造并穿戴首把 1 级武器毕业**：
   - 结算页在新手有待领额度时将「自选领取」提升为主高亮按钮；
   - 阶段一材料自选弹窗在 `(2520, 1074, 620)` 快捷位提供「全选打造材料」一键填充；
   - 材料攒够 1 级武器后一键打开打造页并预选武器部位与 1 级武器配方；造出后支持一键穿戴，权威装备栏检测到已穿正式装备即毕业收起。

---

## 二、设计分析

### 2.1 模块分层（SRP + 状态/规格模式 + Actor 不可变快照隔离）

| 层级 | 新增 / 修改文件 | 职责边界 |
|---|---|---|
| **纯 C# 推导模型（零 `UnityEngine`）** | `Assets/Scripts/Game/Onboarding/StarterOnboardingModels.cs` | **规格 + 状态模式（Specification & State Pattern）**：输入权威 `Missions`、`Equipment`、`CharacterBag`、`EquipmentMaterialReward`、只读 `StarterBattleContext` 与本地已读掩码，纯函数输出不可变 `StarterOnboardingDecision` 与 `MissionNavigationTarget` |
| **UI 引导协调与轻量浮层** | `Assets/Scripts/UI/Ugui/Onboarding/StarterOnboardingUiRoot.cs`、`Assets/Scripts/UI/AppBootstrap.cs` | 订阅会话与快照变更，执行幂等首环自动接取与追踪，渲染主城顶中轻指引条（`sortingOrder=142`）与战斗非阻塞气泡（`sortingOrder=206`），处理一键跳转与毕业提示 |
| **既有面板最小无损接缝** | `MiniGameDeepLinkCoordinator.cs`、`QuestHudContent.cs`、`QuestHudRoot.cs`、`BossTrialPrepPanel.cs`、`CoreGameplayUiRoot.cs`、`BattleScreen.cs`、`CoreSettlementRewardSection.cs`、`GameplayUiRoot.cs`、`EquipmentWindow.cs`、`EquipmentWindow.Materials.cs`、`EquipmentWindow.Crafting.cs` | 仅暴露只读状态或聚焦打开入口（如 `OpenBossTrials(preferredBossTrialKind)`、`OpenEquipmentCraftForStarterWeapon()`、`FillAllCraftingMaterial()`、`TryBuildOnboardingBattleContext()`），不破坏既有控件名与单测契约 |

### 2.2 生命周期与安全区约束

- **对称订阅与换角清理**：`StarterOnboardingUiRoot` 严格按 `(PlayerId, GateConnectionIdentity)` 绑定会话；断线、换连接或换角时立即重置在途标记与 UI 状态。
- **小游戏胶囊与刘海避让**：主城指引条位于顶部居中 `x = 740..1820`（严格 `< CoreGameplayUiRoot.TopSafeRightX = 2200` 且受 `Screen.safeArea` 约束）；战斗气泡位于 `(1510, 846, 510, 70)`（远离顶部胶囊区、中央舞台、技能弹窗、`QuickParryBtn`、底部确认条与右下命令环）。

---

## 三、思想分析

- **为什么用状态推导而不是线性引导步骤表**：回合制联网游戏中玩家可能中途掉线重连、被好友 `#DUEL:` 切磋拉走、或先去野外打了灵宠完成 `Mission 18`。纯函数从服务端权威快照实时推导“当前缺什么就指什么”，天然免疫一切跳步与乱序卡死。
- **严守既有单测不变量**：`QuestHudRoot` 保持纯只读轮询职责（不混入自动接任务写操作，确保 `QuestHudRootSessionTests` 100% 绿灯）；`QuestHudContent` 保留 `QuestAutoTrackingUnavailable` 与 `QuestDetails_`/`QuestTrack_`/`QuestExpand_` 既有契约（确保 `QuestHudContentTests` 100% 绿灯）。

---

## 四、漏洞分析与防线

1. **老号跨机零误扰**：在 `Equipment`、`Missions`、`EquipmentMaterialReward` 三份权威快照到齐前返回 `StarterStage.None`；任一快照表明已穿正式装备、`LifetimeEarned >= 40`、`WeeklyPhaseActive` 或进阶任务已完成时直接 `IsGraduated = true`。
2. **小游戏 DeepLink 绝对优先**：检测到 `MiniGameDeepLinkCoordinator.HasPendingIntent`、最近刚派发分享意图或存在切磋弹窗时，主城指引条自动隐藏、不抢焦点。
3. **打开其他大窗时不遮挡顶匾**：当任意主城二级大窗（背包、装备、帮会、试炼、设置等）打开时，主城顶中轻指引条自动收起避让。
4. **WebGL2 / IL2CPP 与多语言合规**：零多线程/阻塞/反射代码生成；全部文案入 `UiText_Game.xlsx` 并补齐 `.meta`。

---

## 五、步骤分析与执行步骤

1. 运行服务端 `starter_onboarding_v1_text_xlsx_patch.py` 与导表器，并在本仓运行 `tools/sync_tables.ps1` 同步 `UiTextIds.cs` 与中英语言包。
2. 新增 `StarterOnboardingModels.cs`（及 `.meta`）实现纯 C# 引导推导与 8 任务路牌跳转解析。
3. 新增 `StarterOnboardingUiRoot.cs`（及 `.meta`）并完成 `AppBootstrap`、任务栏、首领备战、战斗屏、结算块与装备材料/打造窗口的轻量接线。
4. 新增 `Assets/Tests/EditMode/Battle/StarterOnboardingTests.cs`（及 `.meta`），运行多平台 `tools/client_compile_check.ps1` 与 EditMode 自动化测试验真。
