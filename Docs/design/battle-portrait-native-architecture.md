# 微信/抖音小游戏竖屏视口权威单源与回合战斗原生双视图根治设计方案

> **日期**：2026-12-26  
> **状态**：实施中（负责人确认走最根治架构方案）  
> **适用仓库**：`mmorpg-client`（同时覆盖微信/抖音小游戏 WebGL2 与 iOS/Android/PC 原生客户端）  
> **关联规范**：[AGENTS.md](../../AGENTS.md)、[minigame-and-app-platforms.md](../rules/minigame-and-app-platforms.md)、[engineering-principles.md](../rules/engineering-principles.md)、[dual-orientation-ui-architecture.md](dual-orientation-ui-architecture.md)

---

## 1. 需求分析

### 1.1 实际痛点与线上风险
在微信小游戏、抖音小游戏竖屏形态（宿主 `game.json` 为 `portrait`，物理窗口 `windowHeight > windowWidth`）下，客户端存在两类严重影响游玩与平台提审的缺陷：

1. **平常跑图（主城 HUD）与进入战斗的 UI 横竖屏状态劈叉**：
   - 小游戏方向原先在 `MiniGameViewportBridge.MiniGameBuildLockedMode` 中依赖编译宏 `MMORPG_MINIGAME_PORTRAIT`（未配置时恒回退 `Landscape`），而 `tools/build_webgl.ps1` 并未注入该宏，导致竖屏小游戏运行期 `ViewportProfileService.Current.Mode` 被误判为 `Landscape`。
   - 主城 `WorldHudLayout.Rebuild` 私自追加了 `|| pixels.height > pixels.width` 分支，自行切入竖版 HUD；而战斗系统（`BattleUiRoot`、`BattleScreen`、`BattleStage`）严格消费 `ViewportSnapshot.IsPortrait`（为 `false`），继续以 `2560×1080` 横屏布局渲染，直接造成「主城是竖屏、一进战斗变横屏并严重错位」。
2. **即便切入竖屏（`1080×1920`），战斗 UI 仍有多处控件飞出屏幕或压住小游戏胶囊**：
   - **每帧横屏坐标回写**：`BattleScreen.OpenInternal` 与每帧 `Tick()` 调用的 `ApplyTopSafety()` 未区分横竖屏，直接用 `2560` 基准常量（如 `TimerRect.x = 1235`、`_banStripRoot = 1000`、`_spectatorPrepBanner = 920`）覆盖 `ApplyOrientationLayout` 已摆好的竖屏位置，导致倒计时环与顶部横幅当场飞出 `1080` 右边界。
   - **大量战斗控件与子面板未接入竖屏布局**：`BattlePartyCards`（写死 `x = 2190`）、`BattleActionOrderBar`（中心写死 `x = 1280`，满编宽 `1476`）、`_quickParryButton`（`x = 1660`）、`_prepPanel` / `_prepBanPanel`（`300..2260`，宽 `1960`）、`_surrenderConfirmStrip` / `_surrenderVoteStrip`（右端达 `1160/1220`）、战报回放 8 键条（`660..1788`）、`_statusPopup` 详情卡（按 `2560` 居中落到 `x = 900..1660`）、`_skillPanel` 内部关闭钮与滚动视口，以及叠加层 `BattleCoreHudOverlay`（被 `2560×1080` `EquipmentUiFit` 缩成 `0.42x` 悬停在战场正中央），在竖屏下全部失真或越界。
   - **战场边列动态浮层无屏幕边界钳制**：竖屏 10v10 五列阵位左右贴近屏边，单位冲刺、受击震动、头顶血条/Buff 名牌（`BattlePlateFollower`）及群攻错位暴击大字（`DamageNumberPool` / `SpawnFloatText`）未做安全区水平/垂直 Clamp，战斗演出中会半截飞出屏幕外。

### 1.2 根治目标
- **唯一方向真相**：全客户端（主城 HUD、系统窗、战斗屏、战斗叠加层、大世界镜头）100% 消费同一份 `ViewportSnapshot.Mode`，小游戏端直接以宿主真实窗口几何为权威事实源，彻底根除主城与战斗方向不一致。
- **战斗横/竖双视图策略彻底隔离**：废除 `ApplyTopSafety()` 每帧手刷横屏坐标，按策略模式拆分 `BattleLandscapeLayoutStrategy`（100% 保持既有 `2560×1080` 像素零退化）与 `BattlePortraitLayoutStrategy`（100% 原生 `1080×1920` 布局覆盖全部 HUD、战前变阵/禁选、回放、技能、详情卡与首领叠加层）。
- **物理胶囊禁区与动态元素硬钳制**：提供统一的 `UiSafeFrame` / `ScreenBoundsClamper`，确保所有顶栏按钮零压小游戏右上原生胶囊，所有角色名牌、伤害飘字、点击浮卡在任意冲刺/震动帧均 100% 钳制在屏幕安全区内。
- **CI 单测硬门禁**：建立竖屏多视口（标准 `1080×1920`、刘海+小游戏胶囊 `1170×2532`、宽短竖屏 `1080×1620`）全激活控件世界包围盒零出屏、零压胶囊自动化断言。

---

## 2. 思想分析

1. **单一事实源原则（Single Source of Truth）**：
   - 方向裁决权唯一归属 `ViewportProfileService`。任何业务视图（含 `WorldHudLayout`）严禁私自读取 `pixels.height > pixels.width` 另起炉灶，消除跨系统状态撕裂。
2. **策略模式解耦（GoF Strategy Pattern）**：
   - 遵循 `Docs/rules/engineering-principles.md`，不复制 `BattleClient` / `BattleScreen` 的回合状态机、指令提交与协程播片逻辑（保留 `BattleRoot/BattleScreen/World/Stage` 与 `PartyCards/Card_<id>/Portrait` 等权威路径，确保 `DevAutoPilot` 与既有战斗单测 100% 兼容）；
   - 将所有与画布坐标系相关的几何排版抽离为 `IBattleLayoutStrategy`（`BattleLandscapeLayoutStrategy` vs `BattlePortraitLayoutStrategy`），横屏走原装零改动直通路径，竖屏走原生 `1080×1920` 竖向人机工程学排版（战前变阵与禁选重排为 `localScale = 1.0` 的双列竖卡，拒绝 `0.52x` 邮票字缩放）。
3. **容器约束优于逐点补丁（ Safe Frame + Screen-Space Clamping ）**：
   - 静态 HUD 控件由顶栏胶囊安全框与底部安全抬升量统一约束；动态世界投影元素（头顶名牌、飘字）在最终落点统一经过纯函数 `ScreenBoundsClamper`，从数学上保证任意分辨率、任意技能演出均不可能越界。

---

## 3. 设计分析

### 3.1 小游戏真实窗口方向裁决（`ViewportProfileService` + `MiniGameViewportBridge`）
- 在 `ViewportProfileService.BuildSnapshot` 中先通过 `MiniGameViewportBridge.TryGetViewportInsets`（底层 `MmorpgMiniGame.jslib` 先判 `tt` 再判 `wx`，调用 `getWindowInfo()` + `getMenuButtonBoundingClientRect()`）采集真实 `screenW`、`screenH`、`safeArea`、`capsule`。
- 新增 `MiniGameViewportBridge.ResolveRuntimeMiniGameMode(int screenWidthPx, int screenHeightPx)`：
  1. 若单测显式注入 `_testLockedModeOverride`，优先采用单测指定值；
  2. 若编译期显式定义 `MMORPG_MINIGAME_PORTRAIT` 或 `MMORPG_MINIGAME_LANDSCAPE`，采用显式构型；
  3. **默认通用构建**：直接按宿主真实窗口 `screenHeightPx > screenWidthPx ? Portrait : Landscape` 实时判定（普通 WebGL 移动端竖屏浏览器在 `Auto` 偏好下同理）。
- `WorldHudLayout.Rebuild` 改为 `bool portraitMode = viewportSnapshot.IsPortrait;`，彻底对齐全局单源。
- `tools/build_webgl.ps1` 增加可选参数 `-Orientation Auto|Landscape|Portrait`，支持出包时同步生成对应 `deviceOrientation` 清单。

### 3.2 安全框与屏幕边界钳制器（`Assets/Scripts/UI/Viewport/UiSafeFrame.cs`）
新增纯 C# + `RectTransform` 轻量工具类 `UiSafeFrame` 与 `ScreenBoundsClamper`：
- **安全区计算**：
  - `ComputeTopHeaderSafeBand(ViewportSnapshot snapshot, float minPaddingPx = 12f)`：给出顶栏左起安全 X、避开右上小游戏胶囊的右侧截止 X（`DesignWidthPx - LogicalCapsuleWidthFromRightPx - 16f`），以及胶囊底边之下的全宽起始 Y（`max(LogicalSafeTopInsetPx, LogicalCapsuleBottomFromTopPx + 8f)`）。
- **硬边界钳制纯函数**：
  - `ClampTopLeftRect(Rect rect, Rect bounds, float paddingPx = 16f)`：钳制左上原点设计矩形（若控件宽于可用区则居中）。
  - `ClampCenterTopDown(Vector2 centerTopDown, Vector2 visualSize, Rect bounds, float paddingPx = 16f)`：用于中心锚点/轴心的伤害数字、TMP 飘字与单位头顶名牌，保证含放大峰值（如 `PopScaleFrom = 1.4`）与上飘位移（`RiseDistance = 60`）后全程不越过屏幕四边及顶栏安全线。

### 3.3 回合战斗横/竖双布局策略（`IBattleLayoutStrategy`）
新建 `Assets/Scripts/UI/Ugui/Battle/BattleLayoutStrategy.cs`：
- **`BattleLandscapeLayoutStrategy`**：
  - 完整保留 `2560×1080` 所有既有常量（`RoundCounterX=40`、`LogButtonRect`、`TimerRect`、`BattleActionOrderBar` `FullWidth=1476`、`BattlePartyCards` 右上纵列 `x=2190`、`PrepPanelRect` `[300,680,1960,370]` 等）与既有顶部刘海/胶囊下移逻辑，保证 `BattleUiLayoutTests` 全部既有横屏几何断言逐像素不变。
- **`BattlePortraitLayoutStrategy`（原生 `1080×1920` 布局）**：
  1. **顶栏胶囊安全区（`y = SafeTop .. DynamicTopBottom`）**：
     - 第一行（胶囊左侧与正中）：左上回合框 `(24, topY+12, 226, 58)` + 战报按钮 `(260, topY+14, 148, 54)`（右端 `408 < 495`，彻底消除与中央计时环重叠）+ 中央倒计时环 `(495, topY+10, 90, 90)`；右侧严禁放控件，彻底让开微信/抖音右上原生胶囊。
     - 第二行（`belowCapsuleY`，全宽可用 `24..1056`）：`BattleActionOrderBar` 切换为竖屏紧凑模式（居中于 `540`，满 20 单位时自动按可用宽 `1024px` 紧凑排布，绝不溢出 `1080`）。
     - 第三行（紧凑小队横条）：`BattlePartyCards` 在竖屏下切换为 **5 人横排紧凑状态卡**（单卡 `198×64`，总宽 `5×198 + 4×10 = 1030px`，位于 `x = 25..1055`），完整保留 `PartyCards/Card_<id>/Portrait` 层级路径与血蓝动态刷新。
     - 状态提示与横幅：`_phaseText` / `_pendingText` / `_spectateText` / `_tacticalPuzzleBadgeRoot` / `_winStreakBanner` / `_channelBanner` + `_reconnectButton` / `_banStripRoot` / `_banStripDetailRoot` / `_banRevealRoot` / `_spectatorPrepBanner` / `_showcaseBannerRoot` 全部按 `1080` 宽度居中或左右分列在 `x ∈ [24, 1056]` 内。
  2. **中部 10v10 纵向对称舞台（`BattlePortraitProfile`）**：
     - 5 列 X 坐标对称居中于 `540`（`156 + col * 192` → `156, 348, 540, 732, 924`），左右各留 `156px` 充足边距，彻底消除旧版左右不对称导致的边列贴边。
     - 敌方两排（`y ≈ 460, 650`）与我方两排（`y ≈ 1010, 1210`）落在顶栏底与底操作区之间，并按可用舞台净高自动计算安全缩放（Stage Framing）。
  3. **底部单手拇指操作区（自动叠加 `bottomLift = LogicalSafeBottomInsetPx`）**：
     - `BattleCommandRing`（手动 4+3 大键 + 自动 3 键）同步接入 `bottomLift` 抬升，避开全面屏底部 Home 条；
     - 舞台下沿辅助带（`y = 1368 - bottomLift`）：左投降钮 `28..214`、中化劲钮 `390..640`、右人物详情 `654..840` 与灵宠详情 `854..1046`，四键同排零重叠；上方左侧放置战术标点条 `_pingBarRoot`（`28..448`）与观战交流钮。
     - 战报回放模式：8 个回放键 + 退出回放钮在竖屏下重排为底部**双排大拇指回放控制台**（第一排 5 键：上一回合/暂停/下一回合/倍速/跳至结算；第二排 4 项：回合输入框/跳转/数据复盘/退出回放），全部落在 `34..1046`。
  4. **战斗内全量子弹层原生竖版重排（`localScale = 1.0` 清晰可读）**：
     - **技能面板 `_skillPanel`**：外框 `(40, 740 - bottomLift, 1000, 680)`，同步更新 `SkillClose` 至 `x = 926`、`SkillEmpty`/`PetSkillLimit` 宽 `952`、`SkillViewport`/`SkillContent` 至 `952×580`。
     - **单位状态详情卡 `_statusPopup`**：遮罩铺满 `1080×1920`，`StatusCard`（`760×540`）精确居中于 `(160, 690)`。
     - **战斗记录 `_logPanel` & 观战聊天抽屉 `_spectateChatPanel`**：面板左上置于 `(28, belowCapsuleY + 80)`，宽 `720` / `680`，完全处于 `1080` 内。
     - **投降确认与投票条**：`880×92` / `940×92` 居中置于 `x = 100` / `x = 70`，`y = 860`。
     - **战前 15 秒明牌变阵 `_prepPanel` 与 3 禁 1 保 `_prepBanPanel`**：在竖屏下重排为 `1016` 宽原生竖版卡片（`x = 32`，变阵面板 4 枚赛季印排 `2×2`、6 只首发宠排 `2×3`、底部锁定大钮；禁选面板顶排槽位 + 页签 + `968` 宽技能滚动网格），切回横屏时无损还原 `1960` 原坐标。
  5. **首领试炼/五行战斗叠加层（`CoreGameplayUiRoot` + `BattleCoreHudOverlay`）**：
     - 竖屏下 `CoreBattleHudDesign` 停用 `2560×1080` 缩图 `EquipmentUiFit`，直接铺满 `1080×1920`（`scale = 1.0`），`BattleCoreHudOverlay` 在竖屏下以 `1080` 居中排版顶部词缀/阶段/预告横幅，并将 `PetActionHintBack` 置于底部指令栏上方安全位置。

### 3.4 动态浮层硬钳制接线
- `BattlePlateFollower.Sync()`：读取父层 `_plateLayer.rect` 尺寸，将跟随后的名牌根坐标钳制在水平 `[76, layerW - 76]` 内，防止边列角色受击震动或斜向冲刺时头顶血条/Buff 图标出屏。
- `DamageNumberPool.Show()` 与 `BattleUiWidgets.SpawnFloatText()`：读取父层 `rect` 宽高与峰值视觉半宽，将飘字中心 X 钳制在 `[halfW + 16, layerW - halfW - 16]`、Y 钳制在 `[topHudBand + RiseDistance + halfH, layerH - 24]`。

---

## 4. 漏洞分析

| 编号 | 潜在漏洞 | 触发条件与后果 | 根治防范措施 |
|---|---|---|---|
| **L1** | `Tick()` 每帧覆盖竖屏顶部坐标 | `_safeTopOffsetDesign` 变化或首帧打开时 `ApplyTopSafety()` 写死横屏 X | 彻底移除独立横屏写死逻辑，顶部安全偏移统一收敛至当前 `IBattleLayoutStrategy`，横竖各自幂等计算 |
| **L2** | 横屏→竖屏→横屏往返切换后子控件尺寸残留 | `_skillPanel`、`_prepPanel`、`_prepBanPanel`、`BattlePartyCards` 切竖屏改了子项大小，切回横屏未还原 | 双策略对称显式设置所有被修改子节点的 `anchoredPosition` 与 `sizeDelta`，并在单测中做 `Landscape -> Portrait -> Landscape` 往返几何一致性断言 |
| **L3** | 小游戏胶囊遮挡顶栏右侧控件 | 抖音/微信高 DPR 机型右上胶囊逻辑宽可达 `260~300px`、底边可达 `130~165px` | 顶栏第一行严格限制在 `xMax <= 585`（远小于胶囊左缘 `~760`），全宽条（出手序、小队卡、重连钮）强制落在 `belowCapsuleY` 下方，并用碰撞单测校验 |
| **L4** | 破坏 `DevAutoPilot` 或既有横屏单测路径 | 拆分视图若改变 `BattleRoot/BattleScreen/World/Stage` 或 `PartyCards/Card_<id>/Portrait` 名字会导致自动化验收失败 | 保持全部核心节点层级路径与控件命名 100% 不变，仅由策略类驱动布局几何 |
| **L5** | WebGL / Android / iOS 条件编译分支漏编 | 修改 `#if UNITY_WEBGL && !UNITY_EDITOR` 代码在默认编辑器编译下不报错但出包报错 | 执行 `tools/client_compile_check.ps1` 默认档 + `-Platform WebGL` / `Android` / `iOS` 多平台编译门禁 |

---

## 5. 步骤分析

1. **Step 1（视口单源与安全钳制底座）**：新增 `UiSafeFrame.cs`（含 `ScreenBoundsClamper`），升级 `MiniGameViewportBridge.cs`、`ViewportProfileService.cs`、`WorldHudLayout.cs` 与 `tools/build_webgl.ps1`。
2. **Step 2（战斗双策略与 HUD/全子弹层原生竖版化）**：升级 `BattlePortraitProfile.cs`、`BattleHud.cs`（`BattleActionOrderBar`、`BattlePartyCards`、`BattleLogPanel`）、`BattleCommandRing.cs`、`BattleSpectateChatPanel.cs`、`BattleReplayOverlay.cs`，新建 `BattleLayoutStrategy.cs` 并接入 `BattleScreen.cs`，同步修复 `CoreGameplayUiRoot.cs` + `BattleCoreHudOverlay.cs` 竖屏叠加层。
3. **Step 3（战场动态名牌与伤害数字硬钳制）**：升级 `BattlePlateFollower.cs`、`DamageNumber.cs`、`BattleUiWidgets.cs` 接入 `ScreenBoundsClamper`。
4. **Step 4（自动化越界与胶囊碰撞门禁 + 多平台编译验真）**：在 `DualOrientationUiTests.cs` 新增小游戏真实窗口自动竖屏判定单测、战斗全模式/全弹层/满编 10v10/飘字在 3 种竖屏视口下的包围盒零越界与零胶囊碰撞单测，以及横竖往返无损还原单测；跑通全平台编译与 EditMode 测试集。

---

## 6. 执行步骤

1. 创建 `Assets/Scripts/UI/Viewport/UiSafeFrame.cs`（同步配套 `.meta`）。
2. 修改 `Assets/Scripts/UI/Viewport/MiniGameViewportBridge.cs`、`Assets/Scripts/UI/Viewport/ViewportProfileService.cs`、`Assets/Scripts/UI/Ugui/WorldHudLayout.cs`、`tools/build_webgl.ps1`，打通小游戏真实窗口方向自动判定与全局唯一方向源。
3. 修改 `Assets/Scripts/UI/Ugui/Battle/BattlePortraitProfile.cs`、`BattleHud.cs`、`BattleCommandRing.cs`、`BattleSpectateChatPanel.cs`、`BattleReplayOverlay.cs`，新建 `Assets/Scripts/UI/Ugui/Battle/BattleLayoutStrategy.cs`（配套 `.meta`），重构 `BattleScreen.cs` 移除 `ApplyTopSafety()` 硬编码覆盖并接入双策略与战前变阵/禁选/技能/详情卡/回放竖版原生重排。
4. 修改 `Assets/Scripts/UI/Ugui/CoreLoop/CoreGameplayUiRoot.cs` 与 `BattleCoreHudOverlay.cs`，使首领/五行战斗叠加层在竖屏下原生 `1080×1920` `1.0x` 居中排布。
5. 修改 `Assets/Scripts/UI/Ugui/Battle/BattlePlateFollower.cs`、`DamageNumber.cs`、`BattleUiWidgets.cs`，接入 `ScreenBoundsClamper`。
6. 扩展 `Assets/Tests/EditMode/Tianyong/DualOrientationUiTests.cs`，运行 `tools/client_compile_check.ps1`（含 `-Platform WebGL`）及 EditMode 自动化测试验真。
