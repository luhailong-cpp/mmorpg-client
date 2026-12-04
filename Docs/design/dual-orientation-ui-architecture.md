# 全平台横竖双版 UI 架构与竖屏垂直切片技术设计方案（方案 B）

> **日期**：2026-12-03  
> **状态**：待评审（设计落盘，评审确认后按分期垂直切片落地代码与竖版母壳）  
> **适用仓库**：`mmorpg-client`（Unity 7 + uGUI + URP 17.7；同源覆盖 PC / iOS App / Android App / 微信小游戏 / 抖音小游戏）  
> **前置规范**：[AGENTS.md](../../AGENTS.md)、[minigame-and-app-platforms.md](../rules/minigame-and-app-platforms.md)、[engineering-principles.md](../rules/engineering-principles.md)、[ui-1to1-same-source-slicing-pipeline.md](ui-1to1-same-source-slicing-pipeline.md)、[main-city-hud-redesign-v3.md](main-city-hud-redesign-v3.md)、[all-windows-fidelity-upgrade-v3.md](all-windows-fidelity-upgrade-v3.md)

---

## 1. 需求分析

### 1.1 业务背景与产品目标

客户端同时面向 **PC / 平板（iPad、安卓平板）/ 手机原生 App（iOS、Android）/ 微信小游戏 / 抖音小游戏** 发布。不同终端的握持与交互习惯存在天然差异：

- **PC / 平板 / 横屏偏好玩家**：习惯宽视野、双手或键鼠操作、左右双栏信息总览与经典问道式横版战斗舞台。
- **手机原生 App / 竖屏小游戏玩家**：习惯单手竖屏握持、底部大拇指热区操作、上下流式信息浏览与「上敌下我」纵向回合战斗体验。

负责人已确认采用 **方案 B（单工程、单业务逻辑、横/竖两套 UI 表现）**，并锁定以下核心口径：

1. **按平台默认定方向（负责人最终确认：PC / 平板 / 手机 App 默认均走横屏，设置页均可切换）**：
   - PC / 编辑器 / 平板（iPad、Android Tablet）/ **手机原生 App（iOS / Android Phone）**：默认进入 **横屏版 UI（`Landscape`）**，设置页均提供「横屏 / 竖屏」手动切换并持久化到 `ClientSettings`。
   - 微信 / 抖音小游戏：受宿主 `game.json` 单包单方向硬限制，按构建构型锁定（支持同一工程通过构建配置分别产出竖屏小游戏包或横屏小游戏包），设置页自动隐藏切换钮。
2. **设置页支持玩家手动切换方向**：
   - 在支持切换的形态（PC、手机 App、平板）提供「游戏设置 → 屏幕方向（横屏 / 竖屏）」切换入口并持久化到 `ClientSettings`。
   - **不开启局内自动重力旋转**：避免玩家躺玩误触转屏、避免战斗演出播到一半被迫重排，也彻底规避移动端重力传感器抖动导致的 UI 反复销毁重建。
   - 玩家在设置页显式切换方向后，通过**受控轻量重建 UI 壳层**即时生效（或战斗中延迟到本场战斗结束后生效），**绝不断开 Gate / 战斗连接、绝不丢当前角色会话**。
3. **横屏既有资产与 1:1 视觉验收零退化**：
   - 现有全部横屏 UI、`2560×1080` / `1920×1080` 验收基准、`QdaoWindowShellV3` 5 套横版母壳、EditMode 单测与像素验收管线保持 100% 兼容。

### 1.2 现状摸底（基于 `mmorpg-client` 当前代码实查）

| 模块 | 当前实现事实 | 接入双版 UI 时的现状评估 |
|---|---|---|
| **业务逻辑与状态** | 集中在 `Assets/Scripts/Game/*`（`*Client`、`*Model`、`*State`），纯 C# 脱离 `UnityEngine` | **天然 100% 复用**，无需改协议、无需改服务端、无需复制业务代码 |
| **30 个 `*UiRoot` 画布创建** | 各 `*UiRoot`（如 `SpiritShopUiRoot`、`BattleUiRoot`、`WorldHudNavigation`）在 `Awake()` 各自 `new CanvasScaler` 并硬编码 `referenceResolution = (2560, 1080)` + `Expand` + `CreateCenteredRect(2560, 1080)` | **核心改造点 1**：需统一收敛到 `UiViewportHost` / `ViewportProfileService`，消除 30 处分散写死 |
| **主城大世界 HUD** | `WorldHudNavigation` + `WorldHudLayout` 通过 `_proxies` + `CopyBounds` 定位 32 个 `WorldHudEntry`，不夺取源按钮所有权；已内建 `Screen.safeArea` 与小游戏固定 `184f` 右上避让 | **架构红利极大**：抽象 `IWorldHudLayoutStrategy` 后即可零复制按钮实现横/竖两套 HUD |
| **22+ 个系统功能大窗** | 已统一接入 `QdaoWindowShellV3` 5 套横版宣纸母壳（纵横比 `2.08~2.33`）与 `layout.json` 坐标装配 | **降本关键**：新增 **3 套竖版精装无字宣纸母壳** 即可覆盖绝大多数系统窗，无需画 30 张独立竖版母图 |
| **回合制战斗屏** | `BattleStage`、`BattleScreen` 坐标与 `BattleFormationLayout`（`ScriptableObject`）均基于 `2560×1080` 空间，含 `HudTopBand` / `HudBottomBand` / `DepthScaleReferenceY` | **需抽象战斗视口规格**：`BattleStageProfile`（横/竖两套画布尺寸、深度缩放基准、HUD 矩形与 `BattleFormationLayout_Portrait`） |
| **大世界镜头** | `TianyongCameraController` 正交投影 + `FitZoomToPainting` 按 `_bounds.height * 0.5f` 与 `_bounds.width * 0.5f / aspect` 裁剪贴边 | **需补竖屏视野补偿**：竖屏 `aspect ≈ 0.5625` 时横向视野缩窄为横屏 1/3，需按模式补偿 `orthographicSize` 并校验地图纵横比上限 |
| **方向配置与小游戏桥** | `ProjectSettings.asset` 当前 `defaultScreenOrientation = 4` 且 4 个旋转方向全开；`MmorpgMiniGame.jslib` 仅有 WebSocket 与登录桥，尚无宿主胶囊与窗口信息读取 | **必须补齐**：启动期按平台锁 `Screen.orientation`；扩展 `MmorpgMiniGame.jslib` 获取 `wx/tt.getMenuButtonBoundingClientRect()` 与 `getWindowInfo()` |
| **设置入口与持久化** | `ClientSettings` 用 `PlayerPrefs` 存 `mmorpg.*` 键（含 `UiLanguage`）；登录页 `_settingsPanel` 含退出登录/注销账号 | 需在 `ClientSettings` 新增 `UiOrientationPreference`（`Auto` / `Landscape` / `Portrait`），并在登录设置与城内设置接入统一切换开关 |

---

## 2. 思想分析

### 2.1 架构第一原则：单一事实源 + 实例与布局分层

严格遵守本仓 [engineering-principles.md](../rules/engineering-principles.md) 的「实例与布局分层」和 SRP 原则：

- **业务领域层（What it is）**：`*Client`、`*Model`、`*State`、表管理器、多语言 `UiText`、合规策略（`ClientDistributionPolicy` / 广告/支付/实名/注销门禁）**只存在唯一一份**，完全不感知当前是横屏还是竖屏。
- **视口与布局层（Where & How it looks）**：`UiOrientationMode`（`Landscape` / `Portrait`）、`ViewportMetrics`（屏幕像素、安全区、小游戏胶囊矩形、逻辑画布尺寸）、母壳资源包、布局策略与 View 装配器只负责把同一份 `*Model` 快照渲染到对应方向的人机工程学布局中。
- **反复制红线**：禁止在 `Portrait` 分支里重写 RPC 调用、价格计算、红点判定、冷却倒计时或合规禁用词逻辑；所有交互按钮最终回调到同一个 `*Controller` / `*Client` / `*Model` 方法。

### 2.2 为什么不引入第三方重型 UI 框架（开源库三步选型结论）

遵循 [engineering-principles.md](../rules/engineering-principles.md) §2「第三方开源库选型三步法」：

1. **优先官方核心框架（Unity uGUI）**：本仓已深度落地 Unity 7 uGUI + TMP + 同源 1:1 像素母壳 + 30 个 `*UiRoot` + 自动化像素回归管线。基于官方 `CanvasScaler` + `RectTransform` + 自研轻量 `ViewportProfileService`（核心代码约 400–600 行），零外部依赖，100% 兼容 WebGL2 单线程与 IL2CPP AOT 裁剪。
2. **评估外部替代方案**：
   - **Unity UI Toolkit**：虽内置 Flexbox + USS 样式切换，但与现有 uGUI/TMP/1:1 像素宣纸母壳完全割裂，重写 30 个系统成本极高且 WebGL2 文本/特效兼容风险大，**否决**。
   - **FairyGUI**：内置 Controller 切换横竖状态，但需引入独立编辑器、二进制资源流与整套渲染替代，破坏现有 1:1 原图同源切片管线与自动化截图单测，**否决**。
   - **轻量 SafeArea / ScreenNavigator 插件**：仅解决局部壳层或路由栈，不解决本项目「横/竖双母壳 + `_proxies` 槽位策略 + 回合战斗双阵型」核心问题，且 `WorldHudLayout` 与 `CityPanelRegistry` 已有同类机制，无需新增依赖。
3. **结论**：继续使用 **Unity 官方 uGUI**，用 4 个经典 GoF 设计模式构建自研极简双版适配底座。

### 2.3 核心设计模式与理由（GoF）

| 设计模式 | 落点 | 解决的具体痛点 |
|---|---|---|
| **策略模式（Strategy）** | `IWorldHudLayoutStrategy`（`WorldHudLandscapeLayout` / `WorldHudPortraitLayout`）、`IBattleLayoutStrategy` | 避免在 `WorldHudLayout.Rebuild()` 和 `BattleScreen` 里写满 `if (isPortrait) ... else ...` 巨型分支，保持横屏老代码零污染。 |
| **抽象工厂 / 门面（Factory + Facade）** | `UiViewportCanvasFactory` + `QdaoWindowShellV3`（双形态重载） | 统一全部 30 个 `*UiRoot` 的 Canvas/Scaler/SafeArea/DesignRoot 创建与切换刷新，消除 30 处重复配置。 |
| **观察者 / 不可变消息（Actor 边界）** | `ViewportProfileService` 广播不可变值类型 `ViewportSnapshot` | 遵守跨模块不可变消息红线：所有 UI 根与相机仅订阅只读 `ViewportSnapshot`，绝不互相读写内部可变字段；退订在 `OnDestroy` 对称完成。 |
| **MVP / 视图桥接（Presenter ↔ `I*View`）** | 重度双栏大窗（如帮会、背包、百宝阁、角色属性）将布局壳抽离为 `LandscapeView` / `PortraitView`，共享同一个 Presenter / Model | 切换方向或按方向初始化时，只换外壳装配并重新 `Render(modelSnapshot)`，页签/选中项/倒计时状态 100% 保留。 |

---

## 3. 设计分析

### 3.1 总体架构分层图

```mermaid
flowchart TD
    Settings["ClientSettings (mmorpg.ui.orientation)<br/>Auto / Landscape / Portrait"] --> Service["ViewportProfileService (权威视口单源)<br/>判断平台默认方向 + 监听像素/安全区/胶囊变化"]
    Jslib["MmorpgMiniGame.jslib<br/>wx/tt.getMenuButtonBoundingClientRect + getWindowInfo"] --> Service
    NativeScreen["Unity Screen.safeArea / Display / Orientation"] --> Service

    Service -->|"不可变快照 ViewportSnapshot"| Host["UiViewportHost (挂载在各 *UiRoot Canvas)"]
    Service -->|"不可变快照 ViewportSnapshot"| Cam["TianyongCameraController<br/>横/竖正交视野补偿"]

    Host --> HudNav["WorldHudNavigation<br/>IWorldHudLayoutStrategy"]
    HudNav --> HudL["WorldHudLandscapeLayout<br/>四象限 1920/2560×1080"]
    HudNav --> HudP["WorldHudPortraitLayout<br/>精简顶栏 + 底部拇指主栏 1080×1920"]

    Host --> Shell["QdaoWindowShellV3 (双形态母壳工厂)"]
    Shell --> ShellL["Landscape 母壳 (5套既有 2.08~2.33:1)"]
    Shell --> ShellP["Portrait 母壳 (3套新增 9:15 竖卷轴)"]

    Host --> Battle["BattleUiRoot / BattleScreen<br/>IBattleLayoutStrategy"]
    Battle --> BattleL["横屏: 2560×1080 左敌右我"]
    Battle --> BattleP["竖屏: 1080×1920 上敌下我 + 底部指令栏"]

    Model["Assets/Scripts/Game/* (纯 C# *Client / *Model)<br/>100% 唯一共享，零方向分支"] -.->|"数据驱动 Render"| HudNav
    Model -.->|"数据驱动 Render"| Shell
    Model -.->|"数据驱动 Render"| Battle
```

### 3.2 方向决策矩阵（平台默认 + 设置切换 + 锁定策略）

新增枚举与持久化（写入 `Assets/Scripts/Core/ClientSettings.cs`）：

```csharp
public enum UiOrientationPreference
{
    Auto = 0,       // 按终端形态自动决定（默认）
    Landscape = 1,  // 玩家手动选择横屏
    Portrait = 2    // 玩家手动选择竖屏
}

public enum UiOrientationMode
{
    Landscape = 0,
    Portrait = 1
}
```

各终端的默认规则、是否允许设置页切换、以及底层方向锁定策略：

| 运行形态 | `Auto` 默认方向 | 设置页可手动切换？ | 底层方向/窗口控制策略 |
|---|---|---|---|
| **PC Standalone（Windows / macOS）** | `Landscape` | **允许**（切竖屏时窗口调整为 9:16 比例并居中，或全屏下左右留暗金/水墨侧边底图） | 不锁系统旋转；由窗口分辨率或 `UiViewportHost` 驱动 |
| **Unity Editor（开发 / 验收）** | 随 Game 窗口当前宽高比自动判定（`w >= h` 横、`w < h` 竖），可被设置/菜单覆盖 | **允许**（另提供 Editor 菜单一键切 `1920×1080` / `2560×1080` / `1080×1920` / `1170×2532` 预览） | 不干扰现有横屏像素回归脚本（回归脚本默认跑 `Landscape`） |
| **手机 App（iOS / Android Phone）** | `Landscape`（负责人 2026-12-03 确认默认横屏） | **允许** | `Landscape` 时开 `AutoRotation` 且**仅允许 `LandscapeLeft + LandscapeRight`**，关闭两个 Portrait；切换 `Portrait` 时仅锁 `Portrait` 正竖（不倒置） |
| **平板 App（iPad / Android Tablet / 折叠屏展开态）** | `Landscape`（物理短边 $\ge 600\text{dp}$ 或对角线 $\ge 7.0\text{ inch}$） | **允许** | 同手机 App，按用户当前模式仅锁定对应轴双方向 |
| **微信 / 抖音小游戏（WebGL2）** | **硬锁构建配置**（`MMORPG_MINIGAME_PORTRAIT` 宏或构建清单决定，手机竖屏小游戏默认 `Portrait`，横屏小游戏默认 `Landscape`） | **隐藏切换开关**（因 `game.json` 单包不可运行期切横竖，杜绝无效果的假按钮违背商店/平台体验） | 严格遵循宿主 `game.json` 的 `deviceOrientation`，运行期只读宿主真实窗口与胶囊矩形 |

### 3.3 统一视口快照 `ViewportSnapshot` 与安全区/胶囊融合

`ViewportProfileService` 为纯主线程单源服务（兼容 WebGL2 单线程），维护不可变结构体：

```csharp
public readonly struct ViewportSnapshot
{
    public readonly UiOrientationMode Mode;       // Landscape / Portrait
    public readonly int ScreenWidthPx;            // 当前物理像素宽
    public readonly int ScreenHeightPx;           // 当前物理像素高
    public readonly Rect SafeAreaPx;              // 融合系统刘海/灵动岛/Home条 + 小游戏胶囊后的安全像素区
    public readonly Rect MinigameCapsulePx;       // 小游戏右上原生胶囊像素矩形（非小游戏为 Rect.zero）
    public readonly float DesignWidth;            // Landscape: 2560f (HUD基准1920×1080); Portrait: 1080f
    public readonly float DesignHeight;           // Landscape: 1080f; Portrait: 1920f
    public readonly float LogicalSafeTopInset;    // 逻辑坐标顶部避让（含刘海 + 小游戏胶囊底边）
    public readonly float LogicalSafeBottomInset; // 逻辑坐标底部避让（含 iOS Home Indicator）
    public readonly int Generation;               // 单调递增版本号，供各 UI 根幂等判重
}
```

**小游戏胶囊精确读取（扩展 `Assets/Plugins/WebGL/MmorpgMiniGame.jslib`）**：
- 遵循规范先判 `tt` 再判 `wx`：调用 `host.getMenuButtonBoundingClientRect()` 与 `host.getWindowInfo()`（兼容回退 `getSystemInfoSync()`），乘以 `pixelRatio` 折算为与 Unity `Screen.width/height` 同坐标系（左下原点）的胶囊矩形。
- 竖屏小游戏里，胶囊位于屏幕右上角且离顶边较近；`WorldHudPortraitLayout` 与全屏弹窗右上角关闭钮会自动以 `MinigameCapsulePx` 为硬禁区（**绝不被微信/抖音原生「··· / ◯」胶囊挡住关闭钮或资源条**）。

### 3.4 Canvas 缩放与「3 级 UI 适配体系」

所有 30 个 `*UiRoot` 的画布不再各自写死 `2560×1080`，改为挂载统一组件 `UiViewportHost`：

- **横屏模式（`Landscape`）**：
  - `CanvasScaler.uiScaleMode = ScaleWithScreenSize`
  - `referenceResolution = (2560, 1080)`，`screenMatchMode = Expand`（**与现状 100% 逐像素一致，零破坏既有横屏验收**）。
  - `WorldHudLayout` 继续保持 `ConstantPixelSize` + 动态 `scaleFactor`（1920×1080 下严格 `1.0`）。
- **竖屏模式（`Portrait`）**：
  - `CanvasScaler.uiScaleMode = ScaleWithScreenSize`
  - `referenceResolution = (1080, 1920)`，`screenMatchMode = MatchWidthOrHeight`：
    - 全面屏长竖屏（`aspect <= 9/16`，如 `9:19.5` / `9:20`）：`matchWidthOrHeight = 0f`（贴宽铺满，上下多出高度给地图/列表延展，底部贴安全区）。
    - 宽竖屏 / 折叠屏方屏（`aspect > 9/16`）：`matchWidthOrHeight = 1f`（按高防上下溢出，左右背景外延不露黑边）。
  - 所有全屏暗罩/背景图走 `CreateAspectFillImage`（`EnvelopeParent`），杜绝长屏上下露黑边。

为控死研发与美术成本，全仓 30+ 个界面按复杂度分 **3 级** 做竖屏适配：

#### 一级：大世界主城 HUD（策略模式零复制）
- 依托现有 `WorldHudNavigation` + `_proxies` + `CopyBounds` 机制，把 `WorldHudLayout` 拆为：
  - `WorldHudLandscapeLayout`（原封不动保留现有四象限逻辑）。
  - `WorldHudPortraitLayout`（竖屏专用 `1080×1920` 布局）：
    - **顶栏区（安全区顶部 + 右上胶囊左侧）**：左侧紧凑定位牌（地图名 + 线路），上方紧跟精简道行经验细条；神秘商人出现时改为紧凑可点玉符浮标，绝不压胶囊。
    - **左侧/左上可折叠轻量任务栏**：默认窄卡（宽 `360px`），一键贴左收起，留出屏幕中部 ≥ 65% 纯净大世界跑图视野。
    - **底部常驻主导航栏（拇指黄金热区，贴 `LogicalSafeBottomInset` 上方）**：
      - 底部一排 5 键：`角色 / 背包 / 修行 / 历练 / 社交·交易`（单手大拇指轻松够到，点击热区 $\ge 96\times 96\text{px}$，物理尺寸远超 Apple HIG 44pt 红线）。
      - 主导航上方浮出「战斗 / 观战 / 归元八友 / 轻进度胶囊」快捷带，分类抽屉从底栏上方自下而上展开（3 列网格 + 滚动），不再挤占左右视野。
    - **单手跑图体验**：支持点击大世界地面寻路 + 下半屏虚拟摇杆/长按跟随，不依赖任何鼠标 `Hover`。

#### 二级：22+ 个高频系统功能窗（3 套竖版通用母壳 + 双模板装配）
继续沿用 `QdaoWindowShellV3` 的成功经验，**绝不为每个系统单独画竖版大图**，只新增 **3 套 1:1 透明底精装竖版无字宣纸母壳**（存放在独立目录 `Assets/Resources/UI/Ugui/WindowShellsV3/Portrait/`，横版留在原路径或分目录便于小游戏分包裁剪）：

| 竖版母壳枚举 | 资源名 | 目标尺寸（像素） | 纵横比 | 服务范围 |
|---|---|---|---|---|
| `PortraitCoreTall` | `portrait_core_tall_shell.png` | `1020×1620` | `0.630` | 帮会、队伍、组队、社交、邮件、排行、五行玩法 7 窗、角色属性、技能制书、灵宠、江湖恩怨录等主体大窗 |
| `PortraitShopTreasure` | `portrait_shop_treasure_shell.png` | `1020×1620` | `0.630` | 灵石百宝阁、青云游历手记、聚宝斋、年兽/节庆活动、论剑/群仙问道赛、形象典藏等商业/活动窗 |
| `PortraitDialogCompact` | `portrait_dialog_compact_shell.png` | `960×1080` | `0.889` | 二次确认、奖励领取、激励视频确认窗、战书弹窗、装备操作、临时背包、好友申请、游戏设置、账号注销确认 |

所有竖版系统窗遵守统一的**竖屏三段式版式法则**（单手可操作）：
1. **顶段（Top 14%）**：居中翠玉太极顶匾标题 + 右上朱砂圆扣关闭钮（位于安全区与胶囊下方）+ 顶部横向滑动页签条（替代横屏左侧竖排页签）。
2. **中段（Middle 70%）**：竖向 `ScrollRect` 主内容区（原本横屏的「左列表 + 右详情」改为「**列表卡片 + 点击弹二级详情抽屉**」或「**上方紧凑摘要卡 + 下方滚动明细**」）。
3. **底段（Bottom 16%）**：固定底部操作栏（货币余额 + 主行动按钮，处于拇指自然落点）。

#### 三级：特殊全屏界面（双布局独立适配）
1. **登录 / 选服 / 创角（`QdaoServerSelectView` / `RoleFlowUi`）**：
   - 竖屏保留国风道家山水主视觉（`AspectRatioFitter.EnvelopeParent` 上下构图），将 Logo 顶置、区服选择与「进入江湖」主按钮下沉到底部 35% 拇指区；Apple Sign-In / Google Sign-In 按钮严守官方高度（$\ge 44\text{pt}$）与品牌规范。
2. **回合制战斗屏（`BattleUiRoot` / `BattleScreen` / `BattleStage`）**：
   - 抽象 `BattleStageProfile`（`Landscape` `2560×1080` vs `Portrait` `1080×1920`）：
     - **舞台区（竖屏 Y = 220..1460）**：启用独立资产 `BattleFormationLayout_Portrait.asset`：
       - **敌方（上方两排交错）**：后排 Y ≈ 470、前排 Y ≈ 620，5 列均匀分布在 X ∈ `[150, 930]`；
       - **我方（下方两排交错）**：前排 Y ≈ 1080、后排 Y ≈ 1260，5 列均匀分布在 X ∈ `[150, 930]`；
       - `DepthScaleReferenceY` 与 `UnitWidth/UnitHeight` 按 `BattleStageProfile` 读取，确保 10v10 满编时**名牌/血条/Buff 行零重叠、角色不互相遮挡**。
     - **顶部战斗 HUD（Y = SafeTop..220）**：左回合数 + 战报钮、中倒计时环 + 精简行动条、右逃跑/设置/观战人数。
     - **底部指令操作区（Y = 1480..SafeBottom）**：把横屏右下角环形命令按钮改为竖屏**底部两排 4+3 拇指技能指令栏**（攻击/法术/防御/道具/捕捉/召宠/自动）+ 紧贴其上的「目标确认 / 取消」操作条 + 我方人物/宠物状态简卡；战报回放条同带互斥显示。

### 3.5 大世界相机竖屏视野补偿（`TianyongCameraController`）

针对实查发现的 `TianyongCameraController.FitZoomToPainting` 竖屏缩窄问题，设计如下数学补偿：

- 引入只读属性 `LandscapeBaselineAspect = 16f / 9f`（`1.7778f`）。
- 在横屏模式（`aspect >= 1.2f`）：行为与现行代码 **100% 一致**。
- 在竖屏模式（`aspect < 1.0f`，如 `0.5625`）：
  - 若保持原 `orthographicSize`，水平可见宽度仅剩横屏的 `0.5625 / 1.7778 ≈ 31.6%`，玩家几乎看不到左右 NPC 和路口。
  - 引入可配置竖屏视野补偿系数 `PortraitHorizontalRetention = 0.62f`（保留横屏约 62% 的水平可见宽度，兼顾角色清晰度与周围视野）：
    $$\text{effectiveZoom} = \text{Clamp}\left(\text{requestedZoom} \times \frac{\text{LandscapeBaselineAspect} \times 0.62}{\text{Max}(0.42, \text{aspect})},\; \text{MinimumZoom},\; \text{FitZoomToPaintingLimit}\right)$$
  - 经过 `FitZoomToPainting` 严格裁剪：始终不超过 `_bounds.height * 0.5f`，**确保绘景地图上下/左右边缘永不穿帮露白**；同时对宽扁型地图，将 `WorldLabelBillboard` 的 `CloseUpFramingWeight` 保持与实际渲染 `orthographicSize` 联动，头顶名字与血条不失真。

### 3.6 设置页切换横/竖屏的受控轻量重建流程

当玩家在「游戏设置」点击切换 `横屏 ↔ 竖屏` 时，执行确定性 6 步状态机（全程不断网、不重载 Unity Scene、不丢角色状态）：

1. **前置守卫**：
   - 若处于小游戏单方向硬锁形态：不展示切换选项（从源头避免无效交互）。
   - 若正在回合制战斗演出播放中（`BattleUiRoot.IsPlaying`）或支付/实名/账号注销模态流进行中：保存新偏好到 `ClientSettings`，提示「已保存，将在当前战斗/流程结束后自动切换」，待回到空闲态自动触发，**绝不中断支付或战斗播片**。
2. **持久化写入**：写入 `ClientSettings.UiOrientationPreference` 并立即 `PlayerPrefs.Save()`。
3. **关闭非必要弹层 & 记录恢复栈**：记录当前主场景状态（选服页 / 城内 / 战斗待机），调用 `CityPanelRegistry.HideAll()` 收起所有城内子窗（确保不留半成品悬浮窗）。
4. **应用平台方向**：
   - 移动端 App：调用 `Screen.orientation` / `allowedAutorotateTo*` 切换物理方向，并等待最多 `1000ms`（基于 `Time.unscaledTime` 单调时钟，不用 `Task.Delay`）直到 `Screen.width / Screen.height` 符合目标朝向。
   - PC 桌面端：按当前屏幕工作区高度自动调整窗口到目标纵横比（如竖屏 `540×960` 或 `608×1080`，横屏恢复上次横屏尺寸）。
5. **广播新 `ViewportSnapshot`**：`ViewportProfileService` 递增 `Generation` 并通知所有已注册 `UiViewportHost`、`WorldHudNavigation`、`BattleUiRoot`、`TianyongCameraController`：
   - HUD 切 `IWorldHudLayoutStrategy` 并 `Rebuild`；
   - 各 `*UiRoot` 销毁旧方向的延迟创建 `*Window` 壳（下次打开按新方向即时创建；或若当前位于选服页/设置页，则当场重建对应方向 View 并用现有 `*Model` 重绘）。
6. **切屏淡入遮罩（200ms）**：切换瞬间铺一层 200ms 暗宣纸过渡幕布，避免玩家肉眼看到 1~2 帧旋转拉伸闪烁。

---

## 4. 漏洞与风险分析（逐项闭环对策）

| 编号 | 潜在漏洞 / 工程坑 | 触发场景与危害 | 闭环防范方案 |
|---|---|---|---|
| **V1** | **`ProjectSettings.asset` 四向全开导致上线首日暴雷** | 当前 `defaultScreenOrientation = 4` 且 4 个旋转位全为 `1`；手机端进入后随手一歪就会触发系统旋转，导致未适配界面压缩变形 | 启动器 `AppBootstrap` 初始化阶段第一时间按 `ViewportProfileService` 锁定 `Screen.orientation` 与 `allowedAutorotateTo*`；同时修正 `ProjectSettings.asset` 默认启动配置 |
| **V2** | **微信/抖音小游戏右上胶囊坐标写死 `184f` 在竖屏下失效** | 竖屏逻辑宽为 `1080`，高分屏（如 iPhone 15 Pro `dpr=3`）右上胶囊折算宽度常超过 `260px` 且顶距变化大，固定 `184f` 会导致关闭钮或右上角图标被胶囊遮死（直接触发小游戏审核拒审） | 扩展 `MmorpgMiniGame.jslib` 真实读取 `getMenuButtonBoundingClientRect()` + `getWindowInfo()`；竖屏所有右上控件与顶栏强制消费 `ViewportSnapshot.MinigameCapsulePx` |
| **V3** | **横竖两套母壳都塞 `Assets/Resources/` 爆小游戏首包与 WebGL2 内存** | `WindowShellsV3` 若横竖两套高分辨率 PNG 同时打进首包，会挤占微信/抖音 4MB/20MB 首包限额并拉高 WASM 纹理内存 | 严格分目录：`WindowShellsV3/Landscape/` 与 `WindowShellsV3/Portrait/`；通过单一资源加载入口 `QdaoWindowShellV3` 按当前方向按需加载，不预加载另一方向贴图；后续转小游戏包由构建脚本裁剪非目标方向目录或走 CDN 分包 |
| **V4** | **30 个 `*UiRoot` 仍直接引用 `QdaoUguiTheme.DesignWidth/DesignHeight`** | 目前几乎全部窗口假设画布是 `2560×1080`，如果只改 `CanvasScaler` 不改窗口内部布局，竖屏下控件坐标会飞出屏幕外 | 建立「显式支持名单」机制：未迁移到竖屏布局的次级窗口，在竖屏模式下**不硬塞进竖壳**，而是自动触发安全降级包装器（`PortraitFallbackModalContainer`：内部等比居中或提供横向安全滚动提示，开发期打告警日志），并由自动化测试拦截任何未迁移窗口出正式包 |
| **V5** | **切屏期间状态丢失或事件泄漏（幽灵回调）** | 销毁旧方向 View 壳重建新壳时，若旧 View 未在 `Dispose()` 对称退订 `*Client` / `Button.onClick` / `ViewportProfileService` 事件，会导致内存泄漏与 `MissingReferenceException` | 强制所有双版 View 实现 `IDisposable`，重建前必走 `oldView.Dispose()`，所有异步回调继续遵守「先判 `UnityEngine.Object` 存活 + 会话代次」红线 |
| **V6** | **大世界竖屏镜头过窄或小地图穿帮露白** | 竖屏 `aspect = 0.5625` 水平视野仅横屏 1/3；若强行拉远 `orthographicSize` 又可能超过矮宽型地图的 `_bounds.height * 0.5f` 导致上下露黑边 | `TianyongCameraController` 补偿公式与 `FitZoomToPainting` 耦合计算；编辑期新增自动化检测脚本扫描所有已上线地图的竖屏最小可见宽度，对极扁地图单独记录地图级 `PortraitZoomOverride` |
| **V7** | **战斗切屏破坏播片/Ack 契约** | `BattleUiRoot` 依赖 `CoPlayTurn` 播完后发 `AckTurnPlayed`；播片中途销毁 `BattleScreen` 会导致协程中断、回合卡死 | 战斗中禁止立即重建 `BattleScreen`（进入 `PendingOrientationSwitch` 队列，待 `BattlePhase.None` 退出战斗或战果确认后再自动执行切屏） |
| **V8** | **移动端软键盘弹起遮挡输入框（竖屏尤为严重）** | 聊天、改名、帮会公告、实名认证输入框位于竖屏下半屏时，系统软键盘会直接盖住输入行与发送钮 | 竖屏输入弹窗统一挂 `MobileKeyboardLiftAdapter`，监听 `TouchScreenKeyboard.area`（小游戏走宿主键盘回调）将输入栏自动顶升至键盘上方 |
| **V9** | **合规按钮在竖屏变形或露出空按钮（拒审红线）** | Apple 登录按钮高度不足 44pt、激励视频二次确认窗两按钮不等宽、或竖屏切换开关在小游戏里点不动 | 竖屏自动化 EditMode 测试同步校验：① 全部合规门禁测试（`RewardedAdModelAndComplianceTests`）；② 关键按钮最小触控尺寸 $\ge 88\text{px}$（在 `1080×1920` 逻辑空间对应 $\ge 44\text{pt}$）；③ 零重叠与零出屏边界断言 |
| **V10** | **误伤现有横屏 1:1 原图还原验收** | 改动公共类（`WorldHudLayout`、`QdaoWindowShellV3`、`BattleStage`）若引入哪怕 1px 舍入误差，会导致横屏逐像素对比失败 | 横屏分支走**零算法改动直通路径**（`Landscape` 常量与旧值完全同位），每完成一个阶段必跑全套横屏 EditMode 测试与横屏截图对比门禁 |

---

## 5. 步骤分析（分期垂直切片路线，严控风险与返工）

拒绝“一次性改完 30 个窗口再联调”的高风险大爆炸方式，划分为 **4 个可独立编译、可独立截图验收的里程碑**：

### Phase 0：视口底座与方向治理（无美术阻塞，100% 代码底座）
- 落地 `UiOrientationPreference` / `UiOrientationMode`、`ClientSettings` 持久化、`ViewportSnapshot`、`ViewportProfileService`、`UiViewportHost`。
- 扩展 `MmorpgMiniGame.jslib` 增加小游戏胶囊与窗口尺寸桥（先判 `tt` 再判 `wx`）。
- 接入 `AppBootstrap` 启动方向锁定，修正 `ProjectSettings.asset`，在设置页接入横/竖切换开关与 200ms 过渡幕布。
- 落地 `TianyongCameraController` 竖屏视野补偿与地图边界自检单测。
- **验收标准**：现有全部横屏测试 100% 绿；新增 `ViewportProfileService` 与 `TianyongCameraController` 竖屏单测全绿；编辑器可一键切换横/竖状态且不断连。

### Phase 1：竖屏垂直切片（跑通「进游戏 → 主城跑图 → 开高频大窗 → 打完一局战斗」核心闭环）
- **主城 HUD**：重构 `WorldHudLayout` 抽出 `IWorldHudLayoutStrategy`，新增 `WorldHudPortraitLayout`（顶栏避让胶囊 + 可折叠任务栏 + 底部 5 键拇指导航栏 + 底抽屉）。
- **竖版母壳生成与 1:1 装配**：按全局生图规范通过本机 `gpt-image-2.6-sunburst (max)` 生成并裁净 3 套竖版无字宣纸母壳（`portrait_core_tall_shell`、`portrait_shop_treasure_shell`、`portrait_dialog_compact_shell`），自动量测标题匾/关闭钮/宣纸安全腔导出 `portrait_layout.json` 接入 `QdaoWindowShellV3`。
- **首批 3 个样板竖屏界面**：
  1. `QdaoServerSelectView`（登录/选服/设置竖屏）；
  2. `SpiritShopWindow`（百宝阁 —— 验证 `PortraitShopTreasure` 商业单列/双列卡片 + 底部余额栏）；
  3. `GuildWindow` 或 `MailWindow`（验证 `PortraitCoreTall` 顶部横页签 + 滚动列表 + 详情抽屉模式）。
- **回合制战斗竖屏**：抽出 `BattleStageProfile` + `BattleFormationLayout_Portrait.asset` + 竖屏底部 4+3 技能指令栏。
- **验收标准**：在 `1080×1920` 与 `1170×2532`（刘海 + Home 条 + 模拟小游戏胶囊）下自动截屏，零重叠、零被胶囊遮挡、核心闭环全程可单手畅玩；同时横屏 `1920×1080` / `2560×1080` 回归零退化。

### Phase 2：按优先级分批迁移剩余 20+ 系统窗口（全部复用 3 套竖版母壳）
- **批次 2A（核心养成与社交互动，8 窗）**：角色属性、背包与装备操作、灵宠、技能与制书、队伍与组队邀请、社交与好友申请、帮会/邮件（视 Phase 1 余项）。
- **批次 2B（核心玩法与商业化，10 窗）**：五行玩法 7 窗（`CoreLoop` 公共基类改完可一键带动全部 7 窗！）、青云游历手记、挂机月卡、聚宝斋、激励视频确认窗、外观/形象典藏。
- **批次 2C（赛事、排行与休闲，8 窗）**：论剑排位、群仙问道赛、天墉生死擂与江湖恩怨录、排行榜、灵宠翻牌、战斗脚本、战术残局、年兽/节庆活动、主城传送与归元八友。
- **收口**：全仓扫描移除 `PortraitFallbackModalContainer` 兜底依赖，所有窗口 100% 原生竖屏。

### Phase 3：全端真机适配、包体分包与自动化 QA 门禁
- 微信/抖音小游戏构建脚本支持 `-Orientation Portrait|Landscape` 自动写入 `game.json` 的 `deviceOrientation` 并裁剪非目标方向母壳资产。
- 批量自动化截屏门禁同时覆盖 4 组关键分辨率：
  1. `2560×1080`（超宽横屏）
  2. `1920×1080`（标准横屏）
  3. `1080×1920`（标准竖屏 9:16）
  4. `1170×2532`（iPhone 全面屏安全区 + 模拟小游戏胶囊竖屏）

---

## 6. 执行步骤（Phase 0 + Phase 1 详细实施清单）

评审通过后，严格按以下顺序执行，每一步完成后跑编译与自动化测试验真：

### Step 1：核心视口与设置底座（Phase 0）
1. 修改 `Assets/Scripts/Core/ClientSettings.cs`：新增 `UiOrientationPreference` 枚举与持久化属性（键名 `"mmorpg.ui.orientation"`，默认 `Auto`）。
2. 新建 `Assets/Scripts/UI/Viewport/UiOrientationMode.cs`、`ViewportSnapshot.cs`、`ViewportProfileService.cs`、`UiViewportHost.cs`（同步生成 `.meta`）。
3. 扩展 `Assets/Plugins/WebGL/MmorpgMiniGame.jslib`：新增 `MmorpgMiniGameGetViewportInsets`（先判 `tt` 再判 `wx`，返回窗口宽高、安全区与右上胶囊矩形），并在 C# 侧加 `#if UNITY_WEBGL && !UNITY_EDITOR` 封装与 `[Preserve]` / `[MonoPInvokeCallback]` 防裁剪保护。
4. 改造 `Assets/Scripts/World/Tianyong/TianyongCameraController.cs`：接入竖屏正交视野补偿（横屏分支完全等价原公式）并补充 `EditMode` 相机视野边界测试。
5. 修改 `Assets/Scripts/UI/AppBootstrap.cs` 与 `ProjectSettings/ProjectSettings.asset`：启动时按 `ViewportProfileService` 锁定当前方向，杜绝非授权自动旋转。
6. 在设置面板（登录设置 + 城内设置入口）挂载「屏幕方向：自动 / 横屏 / 竖屏」切换器与 200ms 过渡幕布，小游戏硬锁形态自动隐藏该项。
7. 运行 `tools/client_compile_check.ps1` 及既有 EditMode 测试套件确认全绿。

### Step 2：主城大世界 HUD 双策略（Phase 1A）
1. 拆解 `Assets/Scripts/UI/Ugui/WorldHudLayout.cs`：抽出 `IWorldHudLayoutStrategy` 接口，原实现迁入 `WorldHudLandscapeLayout.cs`（逐行等价，零视觉变动）。
2. 新建 `Assets/Scripts/UI/Ugui/WorldHudPortraitLayout.cs`：实现 `1080×1920` 顶栏避让胶囊 + 左侧可折叠任务栏 + 底部 5 键大拇指主导航栏 + 底向上分类抽屉。
3. 在 `WorldHudNavigation.cs` 订阅 `ViewportProfileService`，切换方向时无损切换布局策略并同步全部 32 个 `WorldHudEntry` 代理包围盒与红点。
4. 新增 EditMode 布局零重叠测试（覆盖 `1080×1920`、`1170×2532` 含刘海与小游戏胶囊、以及 `1920×1080` 回归）。

### Step 3：3 套竖版通用母壳制作与 `QdaoWindowShellV3` 升级（Phase 1B）
1. 依照全局生图规范，通过本机 `%LOCALAPPDATA%\DaoGameImageApi\Invoke-ImageApi.ps1`（`gpt-image-2.6-sunburst` / `quality: max` / `transparent`，附入图仓帮会与生死擂长期标准原图）生成 3 套竖版无字精装宣纸母壳并落盘 `.generation.json` 来源回执。
2. Python 精裁脚本去尘点、测量顶部翠玉顶匾内区、右上朱砂圆扣圆心与宣纸安全矩形，输出 `portrait_layout.json` 并导入 `Assets/Resources/UI/Ugui/WindowShellsV3/Portrait/`（含 `.meta`）。
3. 升级 `QdaoWindowShellV3.cs`：支持按 `UiOrientationMode` 自动或显式挂载横/竖对应母壳与精确坐标指标。

### Step 4：首批竖屏样板窗 + 回合制战斗竖屏闭环（Phase 1C）
1. 改造 `QdaoServerSelectView`（选服登录竖屏版式 + 合规按钮尺寸验证）。
2. 改造 `SpiritShopUiRoot` / `SpiritShopWindow`（接入 `UiViewportHost` + `PortraitShopTreasure` 竖屏三段式版式），形成标准范式文档供 Phase 2 批量复用。
3. 改造 `BattleStage.cs`、`BattleFormationLayout.cs`、`BattleScreen.cs`、`BattleUiRoot.cs`：
   - 抽出 `BattleStageProfile`（`Landscape` `2560×1080` / `Portrait` `1080×1920`）；
   - 生成 `Assets/Resources/Battle/BattleFormationLayout_Portrait.asset`（上敌下我 10v10 交错阵型）；
   - 实现竖屏顶部精简信息带 + 底部 4+3 拇指指令栏；
   - 战斗中锁定立即切屏，支持战后自动延迟切换。
4. 运行 `tools/client_compile_check.ps1`、全部受影响 EditMode 测试，并在 Unity 中分别以 `1920×1080`、`2560×1080`、`1080×1920`、`1170×2532`（含模拟刘海与胶囊）实机截屏逐张核验，留存验证证据到 `Docs/VerificationEvidence/`。

---

## 7. 待负责人评审确认点

1. **竖屏小游戏与手机 App 默认值**：确认手机 App 默认竖屏、PC/平板默认横屏；微信/抖音小游戏按构建构型锁定方向且隐藏设置页切屏开关，是否符合你的预期？
2. **Phase 1 首批样板窗选择**：当前计划先做「选服登录 + 主城大世界 HUD + 百宝阁（商城样板）+ 邮件或帮会（双栏转竖页签样板）+ 回合制战斗」跑通完整垂直切片，是否需要调整首批样板窗名单？
3. **竖版通用母壳数量**：先制作 3 套竖版无字精装宣纸母壳（主体大窗 / 商城活动 / 轻量弹窗）复用覆盖 22+ 个窗口，后续仅对极少数顶级核心界面按需定制，是否同意该成本控制策略？
