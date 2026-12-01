# 战斗退出回场景与结算 UI 彻底解耦设计（方式 A）

> 确认日期：2026-12-01  
> 适用仓库：`mmorpg-client`（共享客户端，C++/Go 与 Java 服务端均无需协议或逻辑变更）  
> 关联规格：`xuanming-server-mmo-cpp/docs/planning/turn-battle-presentation.md` §4、`docs/design/battle-result-recovery.md` §7

## 1. 需求分析

1. **现场问题**：回合制战斗打完后，角色一直停留在战斗屏与结算弹窗上，没有按预期自动退出回到大世界场景。
2. **直接诱因**：2026-11-25/27 接入核心循环材料拆解/升级/赛季印、试炼志与残局坊嵌入条时，`BattleResultPanel.Show` 将 `coreSettlementVisible || hintVisible || puzzleHintVisible` 统一改成 `autoConfirmSeconds = 0`；而 `CoreGameplayUiRoot.ShowBattleSettlement` 在正常在线会话中恒返回 `true`，导致所有非排位现场战斗的 3 秒自动返回全部失效。
3. **根因需求**：负责人明确指出**「返回场景」本身就不应依赖任何结算 UI**。服务端在发出 `NotifyBattleEnd` 时角色已回到场景，客户端网络层 `BattleClient` 也已回到 `BattlePhase.None`；客户端必须把「退出战斗屏回到场景」与「战后战果提示/详情查看」彻底解耦。
4. **选定体验（方式 A）**：
   - 最后一回合演出播完且收到 `NotifyBattleEnd`（或超时/直连终局收敛回 `BattlePhase.None`）时，**立刻无条件关闭战斗屏回到场景**，主角、大世界地图与主城 HUD 立即恢复且可自由移动交互；
   - 回到场景后，非排位现场战果通过**不挡走路、不盖全屏暗罩、不挂 `GameplayInputBlocker`** 的轻量场景战果浮条（`BattleResultBanner`）展示，**3 秒自动淡出**；
   - 玩家在 3 秒内可以完全无视它直接走路操作场景，也可以点快捷按钮（如升级「前往加点」、试炼志「看试炼志」、残局/瑞兽「残局操作/领奖详情」）或点「详情」展开完整 `BattleResultPanel` 细看；
   - 离线/重登补弹战果（`ShowRecovered`）与论剑排位专属结算（`RankedSettlementPanel`）保持原有在场景上展示的交互，同时修复 `BattleUgui._modalDim(sortingOrder=200)` 遮挡 `RankedUiRoot(sortingOrder=188)` 的层级缺陷。

## 2. 思想分析

- **关注点分离（SRP）**：
  - **战斗态退出**是战斗生命周期状态机的确定性收尾（数据/演出驱动：`NotifyBattleEnd` + 末回合播完 → `CloseBattle()`），绝不能被任何业务 UI 弹窗“劫持”；
  - **战果反馈**是回到场景后的表现层信息通知，默认非阻塞轻量提示，按需展开详情模态窗。
- **数据模型与视图分离**：
  - 纯 C# `BattleResultBannerModel`（脱离 `UnityEngine`）负责将 `BattleEndS2C` 投影为不可变只读摘要 `BattleResultBannerSummary`（胜负口径、回合数、核心收益拼接、单上下文快捷入口判定）；
  - `BattleResultBanner` 只负责 UGUI 渲染、3 秒无缩放单调计时淡出与按钮回调，不持有任何业务状态。
- **双形态硬约束（WebGL2 小游戏 + iOS/Android App）**：
  - 倒计时全部基于 `RealtimeTween`（`SetIgnoreEngineTimeScale(true)`，主线程驱动），严禁 `Task.Delay` / 线程池 / `Timer`；
  - 不依赖鼠标 `Hover` 暂停，统一采用点击「详情」展开并暂停自动收起、点击「关闭」立刻收起、不操作 3 秒自动淡出；
  - 浮条锚定在 2560×1080 设计区中上部空域 `Rect(700, 326, 980, 96)`，避开 `ToastRect(y=150..206)`、`CoreMainCityHubPanel(y=138..312)`、`WorldSideHudPanel(x>=1704)`、微信/抖音右上胶囊（`x>=2200`）与屏幕正中主角位置（`y=540`）。

## 3. 设计分析

### 3.1 生命周期与状态边界

| 阶段 | 战斗屏 `_battleLayerGo` | 全屏遮罩 `_modalDim` | 战果 UI | 场景操作与移动 |
|---|---|---|---|---|
| 战斗进行中 / 末回合播放 | 开（`IsBattleLayerVisible=true`） | 关 | 无 | 战斗屏接管 |
| 非排位终局（播完末回合） | **立刻关闭**（`IsBattleLayerVisible=false`） | **关** | 轻量场景浮条 `BattleResultBanner`（3 秒自动淡出） | **立刻恢复，完全不阻断** |
| 玩家点击浮条「详情」 | 已关闭 | 开（仅服务 `BattleResultPanel`） | 完整 `BattleResultPanel.ShowDetail`（按钮文案「关闭」，不自动倒计时） | 详情窗期间模态拦截，关闭即恢复 |
| 论剑排位终局 | **立刻关闭** | **BattleUgui 遮罩关**（由 `RankedUiRoot` 自身背景负责） | `RankedSettlementPanel`（order 188 不再被 order 200 遮罩盖住） | 排位结算页交互，点返回/Esc 关闭 |
| 离线重登补弹战果 | 已关闭 | 开（仅服务 `BattleResultPanel`） | `BattleResultPanel.ShowRecovered`（「知道了」，不倒计时） | 点「知道了」关闭 |

### 3.2 连续战斗（`ContinuousBattle`）与 `AckBattleEnd` 契约

- `BattleClient.HandleBattleEnd` 在 `OnBattleEnd` 回调结束后置 `_endAckPending = true`。
- 非排位战后：
  - 浮条自动淡出（3 秒）或玩家主动点关闭 → 调用 `OnBannerDismissed()` → `_client?.AckBattleEnd()` → 若开着连续战斗则自动续排，同时尝试弹出排队的离线补弹结果；
  - 玩家点击「详情」→ 停止浮条自动倒计时并展开 `BattleResultPanel.ShowDetail`，直到玩家点「关闭」才调 `AckBattleEnd()`，防止看详情时被连续战斗强行拉进下一局；
  - 玩家点击上下文快捷跳转（「前往加点」「看试炼志」）→ 主动关闭 `ContinuousBattle` 并调 `OnBannerDismissed()`，再打开对应功能面板；
  - 玩家在 3 秒浮条期间提前手动开始新战斗 → `HandleBattleStart` / `OpenBattle` 静默隐藏浮条并清状态；`JoinQueue` 本身会清 `_endAckPending`，不会重复排队。

## 4. 漏洞分析与防御对策

1. **漏洞 1：异步补间在画布销毁 / 开新局 / 断线后迟到回调误触发 `AckBattleEnd`**
   - 对策：所有补间绑定 `BattleResultBanner._token`，在 `Hide()`、`OpenBattle()`、`HandleBattleStart()`、`HandleDisconnected()`、`OnDisable()` 时无条件 `Kill()` 并清空 `_lastBannerEnd`；`OnComplete` 先验 `IsVisible` 再回调。
2. **漏洞 2：`BattleUiRoot.HandlePhaseChanged(BattlePhase.None)` 与 `CoPlayTurn` 残留 `!_resultShowing` 门禁**
   - 对策：彻底移除 `CloseBattle()` 对 `!_resultShowing` 的判断；只要 `!_playing && _pendingEnd == null` 或进入 `CompleteBattleAndShowResult`，**第一步即无条件 `CloseBattle()`**。
3. **漏洞 3：`BattleUiRoot.RefreshModalDim()` 在排位接管结算时打开 order 200 遮罩盖死 order 188 的 `RankedSettlementPanel`**
   - 对策：`RefreshModalDim()` 改为严格按 `(_challengePopup?.IsVisible == true) || (_resultPanel?.IsVisible == true)` 控制，既不阻挡场景轻量浮条，也绝不再盖住 `RankedUiRoot`。
4. **漏洞 4：直接调用 `BattleResultPanel.Show(..., coreSettlementVisible: true)` 时仍误禁倒计时**
   - 对策：`BattleResultPanel.Show` 显式接收可选参数 `bool autoConfirm = true, string confirmText = null`，去掉 `coreSettlementVisible` 隐式归零倒计时的错误耦合；新增 `ShowDetail(...)` 明确以 `autoConfirm: false, confirmText: "关闭"` 供用户点「详情」展开。
5. **漏洞 5：在线 `CharacterPetRuntimeVerification` 与 EditMode 测试契约兼容**
   - `CharacterPetRuntimeVerification.ReturnToScene` 在 `IsBattleLayerVisible == false` 且无 `BattleResultPanel` 活跃时自动静默 2 秒通过，无需改动；
   - `BattleUiLayoutTests.LiveResult_ReturnsToSceneByItself_RecoveredResultWaitsForPlayer` 与 `ClientBattleUiQaCapture` 直接调用 `BattleResultPanel.Show(end, 0)`，保持默认签名与行为完全向后兼容。

## 5. 步骤分析与执行步骤

1. 落盘本技术设计文档并同步 `xuanming-server-mmo-cpp/docs/planning/turn-battle-presentation.md` §4。
2. 新增纯 C# 领域模型 `Assets/Scripts/Game/Battle/BattleResultBannerModel.cs`（含 `.meta`）。
3. 新增非阻断场景浮条 `Assets/Scripts/UI/Ugui/Battle/BattleResultBanner.cs`（含 `.meta`）。
4. 重构 `Assets/Scripts/UI/Ugui/Battle/BattleResultPanel.cs` 与 `Assets/Scripts/UI/Ugui/Battle/BattleUiRoot.cs`：
   - 战斗结束/末回合播完无条件先 `CloseBattle()` 回场景；
   - 非排位现场结算走 `BattleResultBanner`（3 秒自动淡出、不遮场景、按需点「详情」进 `BattleResultPanel.ShowDetail`）；
   - 修复 `RefreshModalDim()` 误盖场景与 `RankedSettlementPanel` 的缺陷。
5. 在 `Assets/Tests/EditMode/Battle/BattleUiLayoutTests.cs` 补充模型单测、浮条生命周期单测、`BattleUiRoot` 回场景与 UI 解耦单测及 `BattleResultPanel` 回归测试。
6. 执行 `tools/client_compile_check.ps1` 与 EditMode 测试程序集编译验证，并汇报实测结果。
