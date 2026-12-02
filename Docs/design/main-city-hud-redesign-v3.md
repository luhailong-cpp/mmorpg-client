# 主城 HUD 全面重构与防重叠统一整理方案（V3）

> **日期**：2026-12-01  
> **适用范围**：`mmorpg-client` 主城大世界常驻 HUD（`WorldHudNavigation` / `WorldHudLayout` / `WorldSideHudRoot` / `CoreMainCityHubPanel` / `CityNpcUiRoot` / `MysteryMerchantUiRoot`）及图仓专题 `designs/main-city-hud-v3-20261201/`  
> **前置规范**：[AGENTS.md](../../AGENTS.md)、[ui-1to1-same-source-slicing-pipeline.md](ui-1to1-same-source-slicing-pipeline.md)、[WorldHudNavigation.md](../WorldHudNavigation.md)  
> **双形态硬约束**：同时满足「微信 / 抖音小游戏（WebGL2 单线程、内置霞鹜文楷字库、右上角 `176×72` 宿主胶囊避让）」与「iOS / Android App（IL2CPP / AOT、异形屏 `Screen.safeArea` 避让、触控优先）」。

---

## 1. 需求分析

当前主城界面（`1920×1080` 及各类分辨率实机截图）存在严重视觉重叠与信息过载：
1. **右侧双套按钮直接叠死**：`WorldHudNavigation` 的常驻快捷竖栏（`战斗` / `观战` / `角色`）与 `CoreMainCityHubPanel` 右侧 5 张大入口卡（`首领试炼` / `人宠会武` / `首季轮换` / `装备／灵宠` / `五行幻境`）在同一右侧区域叠加，`首领试炼` 完全被遮死，`人宠会武` 被截断。
2. **右下角三方混战**：`CityNpcUiRoot` 硬编码绝对坐标的 `归元八友` 按钮直接压在 `CoreMainCityHubPanel` 右下第 4 张说明卡的 `查看` 按钮上方，又紧贴 `WorldHudNavigation` 的 `背包` 图标。
3. **屏幕中上部孤立浮钮**：`WorldSideHudRoot` 挂在右侧快捷栏左侧，收起时仅剩一个孤零零的 `展开` 按钮悬在场景中上部；展开时又遮挡主城视觉中心。
4. **顶部与底边信息爆炸、侵占大世界视野**：`CoreMainCityHubPanel` 在主城常驻平铺 3 张超宽红金云纹进度卡（且文字压出红云花边、盖住地图地标文字）与底部 4 张密密麻麻的小字宣传说明卡，导致主城水榭亭台与 Q 版主角被严重挤压。
5. **多套缩放坐标系混战**：`WorldHudLayout` 使用 `ConstantPixelSize` 自适应缩放（1920×1080 下为 `1.0x`），而 `CoreMainCityHubPanel` 使用 `2560×1080` + `EquipmentUiFit`（1920×1080 下缩为 `0.75x` 且上下留黑带 135px 偏置），导致跨 Canvas 对齐必然错位。

**重设计硬目标**：
- **数学级零重叠**：所有常驻主城 HUD 元素全部纳入单一布局权威 `WorldHudLayout`，在 `640×480` 至 `3840×2160`、16:9 / 21:9 / 竖屏与 `Screen.safeArea` 下全部自动避让、零重叠、零文字溢框；
- **视野通透留白 ≥ 75%**：主城中央完全让给 Q 版主角、归元八友街坊与亭台水榭，绝不常驻大块说明卡与文字墙；
- **零功能丢失**：`CoreMainCityHubPanel` 的 3 项权威进度、5 大核心玩法入口、阵法/切磋快捷按钮及 4 项零战力预览全部完整保留，升级为点击右侧 `五行玩法`（或左下迷你进度玉带）一键开启的精装宣纸模态总览窗；
- **商业级视觉升级**：采用 `gpt-image-2.6-sunburst` (`quality: "max"`) 参照图仓既定道家 Q 版首要标准（帮会原图 + 天墉生死擂标准图），自然融入克制的春节招财与福灯笼点缀，产成同源无字透明底控件套板、新增图标与大窗空底壳并 1:1 实装。

---

## 2. 漏洞与根因分析

| 编号 | 缺陷根因 | 对应源码 | 影响 |
|---|---|---|---|
| **G1** | **多套独立 HUD Root 各自硬写绝对坐标，缺乏单一布局权威** | `CoreMainCityHubPanel.cs`、`CityNpcUiRoot.cs`、`WorldHudNavigation.cs` | 4 个独立 Canvas（SortingOrder 137 / 138 / 139 / 140 / 182）在同一屏幕边缘各自抢位，必发重叠。 |
| **G2** | **信息层级倒挂：低频重文本总览常驻覆盖大世界** | `CoreGameplayUiRoot.cs` + `CoreMainCityHubPanel.cs` | 首领试炼、4 张商业化/预览大卡与 3 张长进度卡本属“玩法总览面板”内容，却常驻铺满主城四边。 |
| **G3** | **跨 Canvas 异构缩放系数冲突** | `WorldHudLayout.cs` (`ConstantPixelSize`) vs `CoreGameplayUiRoot.cs` (`2560×1080` + `EquipmentUiFit`) | 16:9 屏下二者坐标系原点与比例不同，任何手写避让坐标在非 21:9 屏上都会立刻失灵。 |
| **G4** | **侧栏挂载在右侧中空位导致折叠漂浮** | `WorldHudLayout.cs` (`Place(Side, width - 336 - 24 - 440, 0, ...)`) | 收起后按钮孤零零悬于屏幕右中偏上，破坏构图且与右侧主功能视觉打架。 |
| **G5** | **非九宫格宽图强塞多行文本导致压边** | `CoreLoopV1/hud-strip.png` | 两端红金云纹过宽且未预留文本安全内边距，导致动态文本直接压到红云边框。 |

---

## 3. 思想分析

1. **单一布局权威原则（Single Layout Authority）**：
   - 大世界主城所有常驻屏幕控件，无论其业务会话归属哪个 `*UiRoot`，在屏幕上的**占位坐标与可见裁剪矩形全部且唯一由 `WorldHudLayout` 分配**，通过 `WorldHudNavigation.Register(...)` + `CopyBounds` 保留各模块原本的会话祖先与生命周期（严格符合 SRP 与模块隔离，不夺取业务所有权）。
2. **四象限呼吸留白原则（Four-Quadrant Clarity）**：
   - **左上（身份与地理）**：地图/线路整合横牌 + 紧随其下的超薄道行经验/一键加点玉带（同列自动排布）；
   - **左中（追踪与组队）**：`WorldSideHudRoot`（任务/组队切换栏）自然归位左侧，收起时左贴边成一枚雅致小签，不再悬空挡视野；
   - **左下（轻进度胶囊）**：仅 1 条单行精简进度胶囊（显示待领材料数 / 赛季锐印数，点击直开总览窗），无待办时亦可一键收折；
   - **顶中（全服动态）**：`神秘商人` 翠玉状态匾居中于天际线；
   - **右上（系统归口）**：`修行` / `历练` / `仙友` / `交易` 四枚分类页签（预留小游戏右上胶囊安全区）；
   - **右列（高频直达）**：`战斗` / `观战` / `角色` / `五行玩法`（带真实待领角标）/ `归元八友`（归元城专属）/（队伍时 `暂离`）+ 右下独立 `背包` 招财福袋。
3. **常驻极简 + 按需精装弹窗原则**：
   - 把原本压垮屏幕的 `CoreMainCityHubPanel` 拆分为：
     - **常驻轻触点**：左上「道行经验条」、右侧「五行玩法」入口按钮、左下「单行进度胶囊」——三者全部注册进 `WorldHudNavigation` 参与统一防重叠布局；
     - **精装总览大窗**：点击「五行玩法」或「左下进度胶囊」时在 `CoreGameplayUiRoot._windowCanvas`（SortingOrder 188，含柔和暗幕与 `CityPanelRegistry` 互斥）内打开《五行奇谈 · 玩法总览》精装宣纸窗，完整承载全部进度、5 大玩法直达、五行阵法、道友切磋坊与 4 项零战力说明位。
4. **反“上班打卡”与商业合规红线**：
   - 主城常驻界面绝不塞入每日打卡条、倒逼红点焦虑或商业化促销横幅；4 项零战力说明位退居总览窗底部轻展示，严格保留「首测预览 · 未开直充」与零战力声明。

---

## 4. 设计分析

### 4.1 统一布局几何（基准 `1920×1080`，`WorldHudLayout` 自动适配所有纵横比）

| 象限 | 控件 ID | 基准尺寸 (px) | 所属权威宿主 | 交互与防重叠策略 |
|---|---|---|---|---|
| 顶左 | `Location` (`Map` + `Channel`) | `414 × 84` | `CityTravelUiRoot` + `SceneChannelUiRoot` | 顶部行左端，宣纸金纹横牌 + 迷你福结微饰 |
| 顶中 | `MysteryMerchant` | `460 × 74` | `MysteryMerchantUiRoot` | 顶行弹性居中，深翠翡翠鎏金玉匾 |
| 顶右 | `CategoryTabs` (`修行/历练/仙友/交易`) | `576 × 84` (4×`138`) | `WorldHudNavigation` | 顶行右端（窄屏自动折至第二行，小游戏预留胶囊区） |
| 左列上 | `PlayerExp` (道行经验 + 一键加点) | `414 × 58` | `CoreGameplayUiRoot` | `WorldHudLayout` 左列第一项，紧跟顶行下方 `12px`，0 重叠 |
| 左列中 | `WorldSideHudRoot` (任务/组队) | `440 × ≤560` (收起 `148 × 52` 左对齐) | `WorldSideHudRoot` | `WorldHudLayout` 左列第二项，短屏自动缩高并开启内滚动 |
| 左下 | `CoreProgressPill` (轻进度胶囊) | `414 × 56` | `CoreGameplayUiRoot` | `WorldHudLayout` 左列底端，单行摘要 + 待领亮标，点击开总览窗 |
| 右列上 | `Battle` / `Spectate` / `Role` / `CoreHub` / `CityNpc` / `TeamFollow` | 宽 `264 × 68`（`TeamFollow` `196 × 64`） | 各原属 Root | `WorldHudLayout._actions` 竖排 `VerticalLayoutGroup`，间距 `10px`，永不重叠 |
| 右下 | `Bag` | `164 × 136` | `GameplayUiRoot` | `_actions` 弹性撑底，道家招财福袋 + 暖玉名签 |
| 居中弹窗 | `CoreMainCityHubModal` | `1536 × 900`（等比适配安全区） | `CoreGameplayUiRoot._windowCanvas` (188) | 同源无字精装宣纸底壳 `core_hub_shell.png`，顶部太极翠玉匾 + 福灯笼 + 玉兔花灯 |

### 4.2 美术视觉套件清单（`gpt-image-2.6-sunburst` · `quality: "max"`）

图仓专题目录：`designs/main-city-hud-v3-20261201/`（客户端导入目录：`Assets/Resources/UI/Ugui/WorldHudV3/`，附 `layout.json` 与全套 `.meta`）：

1. `designs/main-city-hud-v3-20261201/previews/01-main-city-hud-redesign-preview.png`（`1536×1024` 整屏重设计效果图，参考归元城荷塘亭台实景 + 帮会标准图 + 生死擂标准图）
2. `designs/main-city-hud-v3-20261201/masters/02-hud-chrome-kit-transparent.png`（`1536×1024` PNG-32 透明底同源控件母板 → 原位精切为 `location_plate.png`、`exp_strip.png`、`merchant_pill.png`、`tab_normal.png`、`tab_selected.png`、`action_card.png`、`side_frame.png`、`progress_pill.png`、`bag_plaque.png`、`pill_btn_jade.png` 并写入精确九宫格 `spriteBorder`）
3. `designs/main-city-hud-v3-20261201/masters/03-hud-icons-sheet-transparent.png`（`1536×1024` PNG-32 透明底核心图标母板 → 原位精切 + Lanczos3 预缩至 `256×256`：`icon_core_hub.png`、`icon_city_npc.png`、`icon_bag_festival.png`、`icon_side_bookmark.png`、`icon_progress_treasure.png`、`icon_level_taiji.png`）
4. `designs/main-city-hud-v3-20261201/masters/04-core-hub-window-shell-transparent.png`（`1536×1024` PNG-32 透明底同源空底壳 → 直接作为《五行奇谈 · 玩法总览》模态大窗 1:1 空壳 `core_hub_shell.png`）

---

## 5. 步骤分析与执行步骤

1. **步骤 1（方案落盘）**：创建本文档，锁定四象限布局架构、全部入口归口与同源切图规范。
2. **步骤 2（`gpt-image-2.6-sunburst / max` 生图）**：调用本机多 Key 加密脚本 `%LOCALAPPDATA%\DaoGameImageApi\Invoke-ImageApi.ps1`，显式附入图仓既定道家 Q 版标准参照原图（`approved-guild-reference.png`、`01-challenge-approved.png`）与现状主城实景参考，产出 4 张高精度母图及 `.generation.json` 回执。
3. **步骤 3（同源精切与清洗）**：用 Python 脚本执行连通域/精确网格切分、漏透明尘点清洗（`alpha <= 3 → 0`）、Lanczos3 高质量预缩、生成 `layout.json`，拷贝至 `Assets/Resources/UI/Ugui/WorldHudV3/` 并创建完整带九宫格 `spriteBorder` 的 Unity `.meta` 文件。
4. **步骤 4（客户端四象限重构）**：
   - 扩展 `WorldHudEntry`（末尾追加 `PlayerExp`、`CoreHub`、`CoreProgressPill`、`CityNpc`，不挪动已有枚举值）；
   - 重构 `WorldHudLayout` 为四象限防重叠网格（顶栏 + 左栏「经验 / 侧栏 / 轻进度胶囊」+ 右栏「战斗 / 观战 / 角色 / 五行玩法 / 归元八友 / 暂离 + 背包」+ 分类展开抽屉避让）；
   - 升级 `WorldHudNavigation` 接入 `WorldHudV3` 新皮肤与新图标、支持真实待领角标与统一紧凑右侧卡片尺寸；
   - 优化 `WorldSideHudRoot` 收起态左对齐为精致书签条（保持全部现有公开常量、滚动与单测契约兼容）；
   - 重构 `CoreMainCityHubPanel` + `CoreGameplayUiRoot`：常驻 HUD 仅暴露 3 个精巧注册控件（左上经验条、右侧五行玩法钮、左下轻进度胶囊），主总览面板迁入 `_windowCanvas` 成为 1:1 精装宣纸模态窗，支持一键打开/关闭与 `Esc` 退出；
   - 改造 `CityNpcUiRoot`：将 `归元八友` 按钮正式注册进 `WorldHudNavigation`（`WorldHudEntry.CityNpc`），彻底移除写死右下角坐标导致的重叠。
5. **步骤 5（编译、单测与实机截图验真）**：
   - 运行 `tools/client_compile_check.ps1` 确认全工程 0 编译错误；
   - 运行主城 HUD 相关 EditMode 自动化测试（含新增的四象限全控件零重叠单测）；
   - 通过 Unity BatchMode 执行 `WorldHudVerification` 多分辨率原生渲染截图与防重叠断言，逐张肉眼核查实机截图与重设计效果图一致且零重叠。
