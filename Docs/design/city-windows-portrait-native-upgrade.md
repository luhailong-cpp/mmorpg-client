# 非战斗系统弹窗与登录角色流原生竖屏及胶囊安全区根治设计方案（Phase 2）

> **日期**：2026-12-26  
> **状态**：已立项实施（衔接 Phase 1 战斗原生竖屏架构）  
> **适用仓库**：`mmorpg-client`（Unity 7 + uGUI + TextMeshPro；同源覆盖微信/抖音小游戏 WebGL2 与 iOS/Android/PC 原生端）  
> **关联文档**：[dual-orientation-ui-architecture.md](dual-orientation-ui-architecture.md)、[battle-portrait-native-architecture.md](battle-portrait-native-architecture.md)、[minigame-and-app-platforms.md](../rules/minigame-and-app-platforms.md)

---

## 1. 需求分析

### 1.1 背景与剩余痛点

在 Phase 1 完成「视口方向单一事实源（`ViewportProfileService`）+ 大世界 HUD 与战斗全量 `1080×1920` 原生竖屏 + 边缘名牌/飘字硬钳制」后，微信/抖音竖屏小游戏与手机竖屏模式下，**非战斗系统弹窗、登录创角流与部分主城悬浮条**仍存在以下四类体验与合规隐患：

1. **大量核心界面仍依赖 `PortraitFitWrapper` 将 `2560×1080` 横版画布强缩至 `0.41x–0.48x`**：
   - 登录选服（`QdaoServerSelectView`）、选角创角（`RoleFlowUi`）、角色属性（`AttributePanel`）、灵宠面板（`PetPanel`）、交易合同（`CommerceWindow`）、组队邀请（`TeamInvitationWindow`）在竖屏下被整体等比缩小到约 `0.41x–0.48x`；
   - 原 `24px` 正文字号缩成 `10px–11px` 难以辨认，整窗高度仅占竖屏 `1920px` 的约 `24%`，上下留下大片空白暗幕；同时登录账号会话窗内的官方登录按钮等触控热区被同步缩小，存在低于 `44pt`（`1080×1920` 逻辑空间 `88px`）触控规范的风险。
2. **独立 `1920×1080` 窗口画布（`QdaoMaster1to1.CreateWindowCanvas` / `CreateDualWindowCanvas`）缺少小游戏胶囊与异形屏安全区内缩**：
   - `AttachFixedAspectWindowCanvas` 在竖屏仅将 `matchWidthOrHeight` 设为 `0f`（贴宽 `1920px`），未注入 `SafeAreaPx` 与 `MinigameCapsulePx` 安全框；
   - 当破框顶匾（`TitlePlaque` 上凸约 `58px`）或右上关闭圆扣/流苏（`win_close_btn` / `CloseTassel` 右凸约 `32–36px`）贴近边沿，或在矮竖屏/带刘海与右上胶囊机型上打开高弹窗时，存在右缘裁切或与微信/抖音右上角胶囊重叠风险；
   - `EquipmentUiFit.AvailableRect` 仅与 `Screen.safeArea` 求交，未扣除小游戏 WebGL 宿主汇报的 `MinigameCapsulePx` 顶部禁区。
3. **主城常驻轻浮条与跨画布挂载错位**：
   - `RewardedAdUiRoot` 的主城独立悬浮入口 `RewardedAdSlot1HudBtn` 在 `NativeDual` 画布上硬编码横屏坐标 `x = 2010`，竖屏 `1080×1920` 下直接飞出右屏外 `930px`；
   - `CityTravelUiRoot` 的野外灵宠栖息地横条 `WildPetHabitatBar` 与 `TeamFollowUiRoot` 的队长召回横条 `RecallBanner` 挂在 `2560×1080` `PortraitFitWrapper` 下，竖屏跑图时缩成 `0.48x` 悬在屏幕中腰；
   - `AttributeUiRoot` 与 `PetUiRoot` 的 `ToastRoot`（`2560×1080`）未随视口宿主缩放，竖屏下 `1200px` 宽的飘字文本左右超出 `1080px` 屏幕；
   - `GuildUiRoot` 的 `GuildCanvas`（承载 `GuildWarWindow`）与 `JianghuUiRoot` 的 `JianghuCanvas` 漏挂 `UiViewportHost`。
4. **单面板与双栏城市高频窗竖屏空间利用率低**：
   - 论剑榜（`RankWindow`）、分线切换（`SceneChannelWindow`）、神秘商人（`MysteryMerchantWindow`）、战斗剧本（`BattleScriptWindow`）、仙途轻享卡（`AfkPassUiRoot`）、游历手记（`TravelPassWindow`）、组队（`TeamWindow`）、好友与仙友会（`FriendWindow` / `SocialWindow`）在竖屏下按 `1920` 宽度缩至 `0.56x`，未能利用 `1080×1920` 纵向空间与已入库的竖版母壳（`PortraitCoreTall` / `PortraitShopTreasure` / `PortraitDialogCompact`）。

### 1.2 根治目标

1. **全画布胶囊与安全区数学兜底**：所有独立弹窗画布（`CreateWindowCanvas`、`CreateDualWindowCanvas`、`QdaoMaster1to1Fit`、`GameplayDesignFit`、`EquipmentUiFit`）统一接入 `UiSafeFrame` 弹窗安全框，确保**任何弹窗标题、右上关闭钮与边缘装饰在任意竖屏比例下 100% 处于屏幕内且与微信/抖音胶囊零重叠**；桌面纯横屏（无刘海/无胶囊）保持 `scale = 1.000`、`offset = (0, 0)` 零像素变化。
2. **核心流程与高频系统窗升级 `1080×1920` 原生竖屏布局**：
   - 登录选服、选角创角、角色属性、灵宠与培养、分线、神秘商人、论剑榜、战斗剧本、仙途轻享卡、游历手记、世界地图传送、组队与组队邀请、好友与仙友会、交易合同（`CommerceWindow`）全部支持原生 `1080×1920` 纵向版式（`1.0x` 清晰字体 + `≥ 80–88px` 拇指热区）。
3. **主城悬浮控件与漏挂画布全面清零**：修正 `RewardedAdSlot1HudBtn`、`WildPetHabitatBar`、`TeamFollowRecallBanner`、`ToastRoot` 竖屏坐标及 `GuildCanvas` / `JianghuCanvas` 宿主挂载。

---

## 2. 思想分析

### 2.1 非破坏式同树重排模式（In-Place Orientation Relayout）

针对本仓已有大量业务窗口绑定了精确事件、虚拟列表（`VirtualFixedList`）、输入框与自动化测试层级路径的工程事实，Phase 2 严格遵循以下两条架构准则：

1. **单一实例树 + 方向布局策略（Partial Class Relayout）**：
   - 保持各 `*Window` / `*Panel` 原有构造函数创建的控件实例、节点名称、事件委托与 `*Client` / `*Model` 数据绑定**唯一且不变**；
   - 通过独立的 `*.PortraitLayout.cs` 分部类记录横屏原始几何快照（或执行横屏原函数），在竖屏（`1080×1920`）下将「左右双栏 / 三栏」无损重排为「上下分段 / 双列卡片 / 顶页签 + 纵向滚动区 + 底部拇指栏」；
   - 运行期切换 `Landscape ↔ Portrait` 时**不丢失已填输入草稿、当前选中项、分页状态与网络连接代次**，且彻底杜绝双份控件树带来的幽灵回调泄漏。
2. **尊重 1:1 同源镂空位图母壳红线**：
   - 对使用 `QdaoWindowShellV3` / `TeamStyleCommon` 九宫格或通用底板的界面，竖屏直接切换为竖版比例或 `PortraitCoreTall` / `PortraitShopTreasure` / `PortraitDialogCompact`；
   - 对绑定了固定像素镂空底图（`Master1to1` `shell_empty.png` + `layout.json` 整数孔位，如帮会主窗、江湖生死擂、信笺双栏框、背包打造框、五行四窗）的界面，严禁非等比拉扯镂空原图，统一由升级后的 `CanvasModalSafeFrame` + `QdaoMaster1to1Fit` / `GameplayDesignFit` / `EquipmentUiFit` 提供精确避让胶囊与异形屏的等比安全居中呈现。

---

## 3. 设计分析

### 3.1 任意画布坐标系的弹窗安全框 `CanvasModalSafeFrame`

由于 `CanvasScaler` 在 `MatchWidthOrHeight = 0`（如 `1170×2532` 全面屏竖屏）下实际画布高度会延展至 `2337.2px`（而非固定 `1920px`），直接使用基于 `1920` 归一化的 `LogicalSafeTopInsetPx` 会产生纵向比例误差。

因此在 `Assets/Scripts/UI/Viewport/UiSafeFrame.cs` 新增直接面向目标画布真实宽高 `(canvasWidth, canvasHeight)` 的纯函数：

```csharp
public readonly struct CanvasModalSafeFrame
{
    public readonly Rect SafeTopLeftRect;   // 左上原点可用安全矩形 (x, y, width, height)
    public readonly Vector2 CenterOffset;   // 相对画布中心的 RectTransform.anchoredPosition 偏移 (x 右+, y 上+)
    public readonly bool HasActiveInsets;   // 是否存在竖屏边距、刘海/Home条或小游戏胶囊内缩
}
```

换算规则：
- 当 `!snapshot.IsPortrait` 且无系统 `SafeArea` 内缩、无 `MinigameCapsulePx` 时：`HasActiveInsets = false`，返回完整 `(0, 0, canvasWidth, canvasHeight)`，`CenterOffset = Vector2.zero`，**确保桌面 `1920×1080` 与 `2560×1080` 横屏 1:1 像素零偏移**；
- 其余情况按 `sx = canvasWidth / snapshot.ScreenWidthPx`、`sy = canvasHeight / snapshot.ScreenHeightPx` 将物理 `SafeAreaPx` 与 `MinigameCapsulePx` 精确映射至当前画布局部空间：
  - `topInset = max(safeTop, capsuleBottom + capsuleGapY) + marginY`
  - `bottomInset = safeBottom + marginY`
  - `leftInset = safeLeft + marginX`，`rightInset = safeRight + marginX`
  - `CenterOffset = (safeCenter.x - canvasWidth * 0.5f, canvasHeight * 0.5f - safeCenter.y)`。

### 3.2 三大缩放护栏统一接入胶囊与安全区

1. **`QdaoMaster1to1Fit`**：
   - 增加破框装饰外延估算（未显式传 `visibleWidth/Height` 时，在竖屏/小游戏胶囊态自动预留顶匾上凸与右上关闭扣外延），以 `CanvasModalSafeFrame.SafeTopLeftRect` 的宽高计算缩放系数，并在 `HasActiveInsets` 为真时同步更新 `_rect.anchoredPosition = safeFrame.CenterOffset`。
2. **`GameplayDesignFit`**：
   - 与 `QdaoMaster1to1Fit` 共用同一套 `CanvasModalSafeFrame` 计算：桌面纯横屏保持 `scale = 1.000`、`anchoredPosition = (0, 0)`；竖屏与小游戏态自动内缩避开胶囊与左右边沿。
3. **`EquipmentUiFit`**：
   - 在 `AvailableRect` 中除 `Screen.safeArea` 外，当 `ViewportProfileService.Current.HasMinigameCapsule` 为真时同步裁去物理像素顶部胶囊禁区 `pixels.yMax = min(pixels.yMax, capsulePx.yMin - padPx)`，一次性覆盖装备、论剑排位、群仙问道赛、五行试炼志、万象残局坊与年兽窗口。
4. **`QdaoMaster1to1.CreateDualWindowCanvas`**：
   - 新增 `ApplyDualWindowSafeRoot(RectTransform designRoot, ViewportSnapshot snapshot)`：横屏无内缩时铺满全画布；竖屏或存在小游戏胶囊时将 `WindowDesignRoot` 锚定到安全可用区（暗色遮罩仍铺满整屏），使所有 `NativeDual` 弹窗天然处于胶囊底边与底部 Home 条之间。

### 3.3 各业务界面原生竖屏（`1080×1920`）版式规格

| 模块 | 宿主变更 | 竖屏主体尺寸与结构（`1080×1920` 逻辑空间） |
|---|---|---|
| **登录与选服** `QdaoServerSelectView` | `[QdaoUgui]` 切 `NativeDual` | 背景图等比铺满全屏；右上公告/设置移至胶囊下方；首页选服条（`900×108`）、进入游戏（`740×162`）、切换账号（`420×88`）沉入底部拇指区；选服页 `996×1500` 纵向排布搜索、3×2 分类芯片、2×4 区服大卡与底栏操作；所有合规子面板居中安全适配且官方按钮 `≥ 88px` |
| **选角与创角** `RoleFlowUi` | `[RoleUgui]` 切 `NativeDual` | 背景等比铺满；上部立绘展示区（`500×520` + 左右换装钮 + 门派徽章）；中部选角滚动卡列或创角 `2×2` 门派 + 性别 + 角色名输入；底部返回与进入/创建双拇指大钮（高 `104px`） |
| **主城轻浮条与广告入口** | `CityTravel` / `TeamFollow` 切 `NativeDual`；补挂 `Guild` / `Jianghu` | `RewardedAdSlot1HudBtn` 竖屏落于右上胶囊与小地图下方（`x = 756`）；`WildPetHabitatBar`（`960×80`）沉入竖屏底导上方；`TeamFollowRecallBanner`（`720×88`）置于顶部安全带下方居中；`Attribute/Pet` `Toast` 宽度收敛至 `920px` 居中 |
| **世界地图传送** `CityTravelWindow` | 迁入 `CreateDualWindowCanvas` | `1000×1560` 上下双层：上半幅缩放展示九州绘景总览图与灵潮状态，下半幅常驻 `940×920` 目的地网格（3 列分页）、地图预览、节庆景色芯片与底部前往/寻路大钮，右上关闭钮严格低于胶囊 |
| **分线切换** `SceneChannelWindow` | 迁入 `CreateDualWindowCanvas` | `980×1500` 九宫格/竖壳：顶部当前线路提示，中部 **2 列 × 12 行**（保持每页 24 线契约不变，单钮 `416×64`），底部翻页、刷新与确认切换钮 |
| **神秘商人** `MysteryMerchantWindow` | 迁入 `CreateDualWindowCanvas` | `1000×1560` `PortraitShopTreasure`：顶部倒计时与货币栏，中部 **2 列 × 3 行**（保持每页 6 件商品契约不变，单卡 `424×340`），底部状态、广告刷新、前往线路与翻页 |
| **论剑榜** `RankWindow` | 迁入 `CreateDualWindowCanvas` | `980×1460` `PortraitCoreTall`：顶部 3 模式横页签，中部 5 行高清榜单卡 + 本人名次卡，底部两排状态与刷新/我的附近/翻页拇指键 |
| **战斗剧本** `BattleScriptWindow` | 迁入 `CreateDualWindowCanvas` | `1000×1560` `PortraitCoreTall`：上段「我的剧本」列表卡（`904×620`），下段「玩法模式芯片 + 官方剧本 + JSON 导入框 + 提交/刷新底栏」 |
| **仙途轻享卡 & 游历手记** `AfkPassUiRoot` / `TravelPassWindow` | 迁入 `CreateDualWindowCanvas` | `AfkPass` `960×1480` 纵向堆叠权益卡、托管策略开关与购买底栏，战果回顾窗改用 `860×940` 竖弹窗；`TravelPass` `1000×1560` 双余额顶栏 + 进度横幅 + 纵向奖励档位列表 + 底部一键领取/解锁栏 |
| **角色属性** `AttributePanel` | `[AttributeUgui]` 切 `NativeDual` | `1000×1580` 纵向三段：顶段角色身份 + `2×3` 六维属性速览网格；中段方案下拉与加点滚动区（`904px` 全宽滑块行）/ 总览页 / 战斗属性页；底段重置/自动/确认三大拇指按钮（高 `84px`） |
| **灵宠与培养** `PetPanel` / `PetCultivationPanel` | `[PetUgui]` & `[PetCultivationUgui]` 切 `NativeDual` | `PetPanel` `1000×1600`：顶段灵宠横向/双列滚动名册（`904×248`）+ 选中灵宠头像与 `2×3` 六维网格；下段潜力点分配滚动区 + 底部洗点/出战/放弃/自动/确认操作区；`PetCultivationPanel` `1000×1580` 上名册 + 下培养子页 |
| **组队与组队邀请** `TeamWindow` / `TeamInvitationWindow` | `TeamInvitationWindow` 迁入双模窗口画布 | `TeamWindow` `1000×1580`：顶部队伍编号与语音条，上段队员列表卡，下段申请/受邀列表卡，底部创建/匹配/邀请/离队操作栏；`TeamInvitationWindow` `1000×1540`：`2×2` 来源页签 + 搜索栏 + 6 行候选列表 + ID 直邀与翻页底栏 |
| **仙友会与好友** `SocialWindow` / `FriendWindow` | `SocialWindowCanvas` 切 `CreateDualWindowCanvas` | `FriendWindow` `980×1480`：4 页签 + 编号加友栏 + 5 行大字好友卡 + 翻页底栏；`SocialWindow` `1000×1580`：顶页签 + 纵向高聊天/群组/传闻视口 + 底部输入发送栏 |
| **交易合同** `CommerceWindow` | 迁入 `JubaozhaiWindowCanvas` 双模画布 | 脱离 `2560×1080` `PortraitFitWrapper`，在竖屏下重排为 `1000×1580`：`2×3` 折行顶页签 + `904×1120` 自适应内容区 + 底部状态与重试按钮 |

---

## 4. 漏洞分析与防范对策

| 编号 | 风险点 | 触发机理 | 防范方案 |
|---|---|---|---|
| **V1** | **横屏 1:1 像素基准回退** | 修改 `QdaoMaster1to1Fit` / `GameplayDesignFit` / `EquipmentUiFit` 若影响纯横屏缩放或中心点，会导致 `UiBenchmarkQualityTests` 失败 | `CanvasModalSafeFrame` 在 `!IsPortrait && !HasInsets && !HasCapsule` 时走早退直通分支，保证 `scale = 1.000`、`anchoredPosition = (0, 0)` |
| **V2** | **横竖屏往返切换坐标漂移** | 同树重排若在竖屏覆盖了子控件 `anchoredPosition / sizeDelta`，切回横屏时未完整还原 | 每个 `*.PortraitLayout.cs` 在首次横屏构建完成时快照记录原始 `RectTransformState` 字典（或重跑幂等 `ApplyFidelityLayout()`），切回横屏逐节点精确复原 |
| **V3** | **遮罩暗幕未铺满全面屏顶部/底部** | 若把弹窗根容器缩小到安全区内，刘海与底部 Home 条区域会漏出未变暗的主城画面 | 保持弹窗外层全屏遮罩（`_root` `Image`）铺满整个 Canvas（`-500..+500` 外延或全画布 Stretch），仅对内层弹窗 `Frame` 施加安全区居中与限幅 |
| **V4** | **既有业务单测按控件名/页容量断言失败** | `SceneChannelTests`、`MysteryMerchant`、`FriendTests`、`MailClientTests`、`AttributePanelDisplayTests`、`PetPanelInteractionTests` 依赖固定控件名与每页条数 | 严禁更改任何控件 `name`、分页常量（`LinesPerPage = 24`、`GoodsPerPage = 6`、`PageSize`）与按钮事件绑定；仅改变行列几何排布（如 `3×8 → 2×12`、`3×2 → 2×3`） |
| **V5** | **合规红线与官方按钮高度缩水** | 登录页 Apple/Google 按钮、激励视频等权双按钮在竖屏若被父容器缩放低于 `44pt` 会触发拒审 | 登录页切 `NativeDual` 后合规弹窗保持 `1.0x` 原生字号与 `≥ 88px` 按钮高度；回归必跑 `RewardedAdModelAndComplianceTests` |
| **V6** | **工作树既有未提交改动冲突** | 当前工作树在 `AttributePanel*`、`PetPanel*`、`GameplayWindow*`、`EquipmentWindow*`、`CommerceWindow.cs` 等文件存在并行开发未提交改动 | 严禁回退任何既有改动；新竖屏布局逻辑拆分为独立 `*.PortraitLayout.cs`（配齐 `.meta`），原文件仅做最小钩子接入 |

---

## 5. 步骤分析

1. **阶段一（安全区与窗口画布底座）**：扩展 `UiSafeFrame.ComputeCanvasModalSafeFrame`，升级 `QdaoMaster1to1`（`QdaoMaster1to1Fit`、`CreateWindowCanvas`、`CreateDualWindowCanvas`）、`GameplayDesignFit`、`EquipmentUiFit`。
2. **阶段二（登录创角、主城悬浮条与单面板城市窗原生竖屏）**：完成 `QdaoServerSelectView`、`RoleFlowUi`、`RewardedAdUiRoot`、`CityTravelUiRoot/Window`、`TeamFollowUiRoot`、`GuildUiRoot`、`JianghuUiRoot`、`RankWindow`、`SceneChannelWindow`、`MysteryMerchantWindow`、`BattleScriptWindow`、`AfkPassUiRoot`、`TravelPassWindow` 原生竖屏改造。
3. **阶段三（多栏养成、社交组队与商贸窗原生竖屏）**：完成 `AttributePanel`（含 `CharacterSupportWindow`）、`PetPanel` + `PetCultivationPanel`、`TeamWindow` + `TeamInvitationWindow`、`FriendWindow` + `SocialWindow`、`CommerceWindow` 原生竖屏重排。
4. **阶段四（全系统竖屏边界/胶囊零重叠自动化单测与四端门禁）**：扩展 `DualOrientationUiTests` 覆盖上述窗口在 `1080×1920`、`1170×2532`（含刘海 + Home 条 + 微信/抖音胶囊）及 `Portrait ↔ Landscape` 往返断言，通过 `Editor / WebGL / Android / iOS` 四端编译体检与 Unity EditMode 回归测试。

---

## 6. 执行步骤

1. 编辑 `Assets/Scripts/UI/Viewport/UiSafeFrame.cs`、`Assets/Scripts/UI/Ugui/QdaoMaster1to1.cs`、`Assets/Scripts/UI/Ugui/Gameplay/GameplayDesignFit.cs`、`Assets/Scripts/UI/Ugui/Gameplay/EquipmentUiFit.cs`，跑 `tools/client_compile_check.ps1` 验证底座零报错。
2. 实施阶段二（登录/选角/主城悬浮条/6 个单面板系统窗原生竖屏及对应 `.meta`），运行四端编译检查确认无语法及平台宏问题。
3. 实施阶段三（属性/灵宠/灵宠培养/组队/组队邀请/好友/仙友会/交易合同原生竖屏分部类及 `.meta`），运行四端编译检查。
4. 在 `Assets/Tests/EditMode/Tianyong/DualOrientationUiTests.cs` 增加非战斗全窗口竖屏边界、右上关闭钮避让胶囊及横竖屏无损往返自动化测试。
5. 运行 `tools/client_compile_check.ps1`（`Editor` / `WebGL` / `Android` / `iOS`）与 Unity 批处理 `EditMode` 测试集（`DualOrientationUiTests`、`UiBenchmarkQualityTests`、`RewardedAdModelAndComplianceTests` 及受影响业务模块单测），全部绿灯后交付。
