# 《五行奇谈》90 分商业级成品标杆 · 门禁一 UI 视觉对账与实证验收报告（2026-12-10）

> 基准依据：`docs/design/wuxingqitan-90pt-production-blueprint-20261210.md`、`docs/rules/game-production-quality-gates.md`、`mmorpg-client/AGENTS.md`、`F:\work\image\docs\UI_STANDARD_REFERENCES.json`、`F:\work\image\config\ui-fidelity-progress.json`、`F:\work\image\docs\UI_FUNCTION_BRIEF_CONTRACT.md`。
> 严格遵守文件写边界：仅改动 `Assets/Scripts/UI/`（未触碰 `BattleFx.cs` 与 `BattleScreenFx.cs`）、`Assets/Tests/EditMode/` 与本文档；严禁触碰 `World/`、`Audio/`、`Localization/`、`Editor/`、`ProjectSettings/` 与服务端。

---

## 1. 标准视觉契约与红线核查结论

### 1.1 7 张唯一标准参照图契约（`F:\work\image\docs\UI_STANDARD_REFERENCES.json`）

| 序号 | 参照文件（相对 `F:\work\image\`） | 分辨率 | 角色定位 | 核查注意点 |
|---|---|---|---|---|
| 1 | `designs/ranked-play-v2-ui-20261125/assets/approved-guild-reference.png` | `1931×814` | **首要母图标准**（SHA-256 `2caa42c7...`） | 仅取框体比例/排版质感/控件工艺；原图上含历史“帮会捐献”旧词，**严禁抄旧词条** |
| 2 | `designs/mail-ui-v1/01-mail-event.png` | `1931×814` | 邮件/信笺交互样板 | 左右双栏、活动配图、底部操作栏比例对齐 |
| 3 | `designs/team-ui-v2/team-ui-v2.png` | `1931×814` | 队伍列表与头像框样板 | `TeamV2/portrait_frame` 与队伍状态排布基准 |
| 4 | `designs/ui-standard-references/jianghu-duel/01-challenge-approved.png` | `1672×941` | 生死擂挑帖全屏标准 | 对战卡结构与牌匾层级 |
| 5 | `designs/ui-standard-references/jianghu-duel/02-grudges-approved.png` | `1672×941` | 江湖恩怨榜全屏标准 | 列表分隔与状态徽标密度 |
| 6 | `designs/ui-standard-references/jianghu-duel/03-guild-wall-approved.png` | `1672×941` | 仙盟墙全屏标准 | 双栏留白与印章装饰密度 |
| 7 | `designs/ui-standard-references/jianghu-duel/04-popups-approved.png` | `1672×941` | 轻弹窗标准 | 确认对话框内层纸卡与单钮居中落位 |

### 1.2 永久禁用素材清查（`lunjian-ui-v1` & `07-components.png`）

- `designs/season-team-tournament-v2/previews/07-components.png`：代码零引用，仅停留在历史原图仓。
- `Assets/Resources/UI/Ugui/LunjianV1/`：盘上仍保留 **44 个 PNG 文件**，需后续集中清理：
  - **已确认零代码调用（可直接清理）**：`ui-window-clean`、`avatar-*`、`role-*-full` 等人物/窗框废片。
  - **仍有代码绑定（阻塞直接删目录）**：`FormalPvpLobbyPanel.cs:171`（`RankBadge(tier)` 读取 `rank-1..5`）与 `RankedSharedDrawer.cs:570`（季末荣誉三卡 `SeasonHonorIcon_0..2` 读取 `rank-3..5`）。需待新切段位徽标落地替换后整目录清退。

### 1.3 “像上班”旧文案与玩法红线清查

| 检查项 | 检索结论 | 当前处理边界 |
|---|---|---|
| `每日签到` | 运行时 UI 文案 **0 处残留**（仅 `TravelPassWindow.cs:17` 注释提及 `"零日常签到"`） | 已过关 |
| `帮会捐献` / 日限打卡文案 | **仍存在未迁走**：`GuildWindow.cs`（`GuildPage.Donate`、`UI_GUILD_0189`、`UI_GUILD_0282..0301`）、`UiTextIds.cs`（行 `5894 / 20375 / 20657 / 20660` 含 `"今日该项捐献次数已用完，明日 05:00 重置。"`）及 `GuildUiTests.cs` | 因关联服务端 `GuildClient`、本地化表与既有测试，且不在门禁一 UI 单仓可改范围内，**列入 P0 待联调清理项** |

### 1.4 图仓进度与 `qdao_ui_redesign_v5` 基线核查

- `F:\work\image\config\ui-fidelity-progress.json`（`updatedAtUtc = 2026-10-17T12:52:07Z`）记录：`roundValidationStatus = "reopened-for-full-preview-fidelity"`、`allUiComplete = false`、`strictPreviewMatchComplete = false`；`city-hud` 标注历史遗留局限：`"City HUD is TianyongSandbox with TILES0 debug ground: four real HUD buttons geometry/skin only."`。
- 实看 `F:\work\image\qdao_ui_redesign_v5\` 对应页面：
  - `01_login_2560x1080.png`：完整卷轴窗框 + 右侧立绘 + 区服选择 + 进入游戏，客户端已有 `ScreenArt` 1:1 承接。
  - `03_character_select_2560x1080.png`：左侧角色槽 + 中间站立像 + 右侧属性卡 + 进入仙境，客户端已有 `role_shell` + `QdaoCharacterCatalog` 承接。
  - `04_main_city_hud_2560x1080.png`：**整张画布仅右上角漂浮 3 枚绿色按钮（`战斗`/`观战`/`角色`），左上角色信息、右上小地图/折叠、左下聊天区、右下功能停靠区全部缺失**，无法作为商业级主城 HUD 1:1 母图使用，必须依赖客户端重组 + 重新派发 Codex 商业主城 HUD 母图。

---

## 2. 全页面 UI 视觉与工程差距逐页对账表

> 对账维度：**壳体保真度（1:1 原图 / V3 统一卷轴 / V10 旧框 / 局部散件）**、**内部控件与字体规范**、**安全区与缓动反馈**、**关键缺陷与定级**。

| 模块/页面 | 主要源码目录/文件 | 资源目录 | 当前状态 | 关键差距与“仅换壳”抓包 | 优先级 |
|---|---|---|---|---|---|
| **登录 / 选服** | `Ugui/Login*`, `ServerSelect*` | `RefreshV8`, `Native`, `qdao_ui_redesign_v5` | 较高保真 | 依赖运行时 `LXGWWenKaiLite` 72pt 动态字图，暂无预烘焙 SDF | P2 |
| **选角 / 创角** | `Ugui/Role*`, `QdaoCharacterCatalog.cs` | `RoleExact20261017`, `QdaoOriginalRosterV13` | 较高保真 | 与 `03_character_select_2560x1080.png` 对齐较好 | P2 |
| **主城四象限 HUD** | `WorldHudNavigation.cs`, `WorldHudLayout.cs`, `CoreGameplayUiRoot.cs`, `WorldSideHudRoot.cs` | `WorldHudV3`, `WorldHud20261022` | **本轮已升级补齐四象限骨架** | `04_main_city_hud_2560x1080.png` 仅有 3 钮；客户端已用 `WorldHudV3` 实装左上 `440×104` 头像/血蓝/道行牌匾、右上缩略小地图+折叠钮、左下可收起传音预览+轻进度胶囊、右下停靠列；缺单张全要素 4 角 1:1 商用母图 | **P0** |
| **世界大地图 / 传驿** | `Gameplay/CityTravelWindow.cs`, `CityTravelWindow.WorldMapV2.cs` | `WorldMapV2`, `WorldMapOriginal` | 较高保真 | `WorldMapV2` 地标+潮汐条完整，**本轮补齐窗体打开微缓动**；与 Parallel Gate 2 新增的跨图自动寻路入口并发共存 | P2 |
| **主城 NPC 对话** | `Gameplay/CityNpcWindow.cs` | `GuiyuanNpcV1` | 1:1 原图皮肤 | 字体统一接入 `QdaoUguiTheme` | P2 |
| **战斗主界面 / 结算** | `Battle/BattleScreen.cs`, `BattleResultPanel.cs` | `Battle`, `BattleArenaV2V3` | 高保真 | `BattleFx.cs` 与 `BattleScreenFx.cs` 归属门禁三窗口，本窗口未触碰 | — |
| **仙笺（邮件）** | `Mail/MailWindow.cs` | `MailV1Fidelity`, `MailV1` | **高保真（本轮修复）** | 修复前 `ShowDialog`（活动/详情二级弹窗）仍使用旧 `window_frame`；**本轮改为 `QdaoWindowShellV3.CreatePaperCard`（`Cream`）+ 金分割线 + `UiPopupRevealFeedback`，实拍对比已无缝融入** | P2 |
| **结伴（队伍）** | `Team/TeamWindow.cs`, `TeamFollowUiRoot.cs` | `TeamV2`, `TeamExact20261017` | 高保真 | 对齐 `team-ui-v2.png`；**本轮补充窗体打开微缓动** | P2 |
| **仙盟（帮会）与帮战** | `Guild/GuildWindow.cs`, `GuildWarWindow.cs` | `GuildFidelity20261016`, `GuildExact20261017`, `GuildV2`, `GuildWarV2` | **存在文案红线残留** | 外壳使用 `1932×814` `guild_empty_shell`，**本轮替换 `ShowModal` 旧 `window_frame` 为 `CreatePaperCard` + 缓动**；**残留 `GuildPage.Donate`“帮会捐献”及每日限制文案需跨服务端摘除** | **P0** |
| **仙友 / 传音社交** | `Social/SocialWindow.cs`, `SocialWindow.Fidelity.cs`, `SocialUiRoot.cs` | `SocialV1` | 高保真 | 对齐 1931×814 原图；**本轮开放 `OpenWorldChat()` 供主城左下传音条直达** | P2 |
| **行囊 / 装备与方案** | `Gameplay/GameplayWindow.cs`, `EquipmentWindow.cs` | `GameplayV1`, `GameplayFidelity20261016`, `Equipment20261117`, `EquipLoadoutV1` | 高保真 | 1932×814 专属原图框；**本轮补齐弹出缓动** | P2 |
| **论剑排位大厅 / 档案抽屉** | `Ranked/FormalPvpLobbyPanel.cs`, `RankedSharedDrawer.cs` | `RankedPlayV2`, `RankedPlayV4/6/7`, `RankedV3GuildFidelity`, `LunjianV1` | **混用旧切图（本轮部分加固）** | `RankedSharedDrawer` 原使用纯色扁平矩形与 `talisman`/`namecard`；**本轮改为 `CreatePaperCard` + `guild_row_normal` + 高对比度 V3/TeamV2/MailV1 图标**；**仍依赖 `LunjianV1/rank-1..5`（禁用目录剩余唯一引用）**，需重切段位徽标 | **P1** |
| **生死擂（江湖对决）** | `Jianghu/*` | `JianghuDuelV1` | **高保真** | 直接使用 `shell_master_1672x941` 及 4 张江湖标准参照切件 | P2 |
| **角色属性 / 功法 / 灵宠 / 挂机卡 / 灵宠培育** | `Attribute/AttributePanel.cs`, `Skills/SkillPanel.cs`, `Pet/PetPanel.cs`, `Gameplay/AfkPassUiRoot.cs` | `AttributesPaintedV2`, `Skills`, `CharacterPet`, `AfkPassTeamV1`, `AfkPassV2` | **“外框升级但内卡偏旧”典型项** | 仍部分沿用早于 7 张标准图批次的 V10/旧 `window_frame` 与扁平条卡，虽已接入 `LXGWWenKaiLite` 与打开微缓动，内层纸卡纹理和按钮体系与 `approved-guild-reference.png` 仍有代差 | **P1** |
| **V3 壳体系系统弹窗（排行榜、群仙问道赛、聚宝斋、灵石百宝阁、游历战令、五行试炼/阵图、神兽讨伐、游历手札、城内设置、激励广告、五行枢纽）** | `RankWindow`, `TournamentWindow`, `CommerceWindow`, `SpiritShopWindow`, `TravelPassWindow`, `TacticalPuzzleWindow`, `FestivalBeastMainPanel`, `TrialJournalWindow`, `CitySettingsUiRoot`, `RewardedAdUiRoot`, `CoreMainCityHubPanel` 等 | `WindowShellsV3`, `SeasonEconomyV1`, `TournamentV2/3`, `JubaozhaiExact20261017`, `SpiritShopV1`, `TravelPassV1/2`, `TacticalPuzzleV1`, `FestivalBeastV1`, `TrialJournalV2/3` | V3 统一卷轴壳体 | 外框与内卡由 `QdaoWindowShellV3`（`CreatePaperCard`）承载，字体与安全区统一。其中 `CitySettingsUiRoot` 原滑条轨道为纯色色块（**本轮已换装 `WorldHudV3/exp_strip + pill_btn_jade + icon_level_taiji`**），`CoreLoopUiArt.Card/Badge` 原 fallback 为纯色矩形（**本轮已改为 `LoadPaperCard()`**）；`TravelPassWindow` 档位底框与 `SpiritShop` 配额条仍可进一步精细化切图 | P2 |

---

## 3. 本窗口已落地的商业级客户端改进（均在 UI 写边界内）

1. **全 UI 微缓动反馈组件（新增 `Assets/Scripts/UI/Ugui/Tween/UiInteractiveFeedback.cs`）**：
   - `UiButtonPressFeedback`：基于非缩放时间 `RealtimeTween` 实现按钮按下 `0.96×`（`0.06s QuadOut`）与抬起回弹 `1.00×`（`0.10s BackOut`），仅 PlayMode 生效，`OnDisable` 安全还原基准缩放（不影响有自带初始缩放的 Frame）；通过 `QdaoUguiFactory.CreateArtButton` 与 `WorldHudNavigation.ConfigureFeedback` 全量挂载。
   - `UiPopupRevealFeedback`：面板 `OnEnable` 播放 `0.96× → 1.00×` 弹性入场与 `CanvasGroup` 渐显（`0.14s CubicOut`），挂载至 `QdaoWindowShellV3.Mount`（覆盖全部 V3 壳弹窗）以及 `MailWindow`（含 `ShowDialog` 二级弹窗）、`SocialWindow`（含 `Fidelity`）、`TeamWindow`、`GuildWindow`（含 `ShowModal`）、`PetPanel`、`SkillPanel`、`AttributePanel`、`GameplayWindow`、`EquipmentWindow`、`CityTravelWindow`、`TrialJournalWindow`、`RankedSharedDrawer` 与 `CoreGameplayUiRoot.ShowToast`。
2. **完整商业级主城四象限 HUD 重组**：
   - **左上角色信息牌匾**（`CoreGameplayUiRoot.BuildPersistentHudWidgets`，`440×104`）：`PaperCard` + `TeamV2/portrait_frame` + `QdaoCharacterCatalog.LoadPortrait` 真人头像（支持点击直达角色面板）+ 角色名/Lv/经验文本 + 气血/灵力双条 + 道行经验条 + 可点加点钮；经截屏自检微调 `ExpLevelText`/`HpValueText`/`MpValueText` 右边距至 `x+w <= 416`，避让纸卡金角。
   - **左下可折叠实时传音预览 + 轻进度胶囊**（`CoreGameplayUiRoot`，`540×102` 展开 / `540×58` 收起）：绑定 `SocialUiRoot.Instance.State` 实时展示最新一条世界/仙盟消息，支持点击直开 `SocialUiRoot.OpenWorldChat()` 及收起/展开切换；**截屏验收定位并修复了 `SyncChatPreviewLayout()` 在全拉伸锚点下修改 `sizeDelta.y` 导致容器被双倍拉高到 `204px`（传音条与进度胶囊出现垂直裂缝）的真实布局 BUG**。
   - **右上整合定位牌 + 缩略小地图 + 分类折叠总开关**（`WorldHudNavigation.cs` + `WorldHudLayout.cs`）：`LocationPaper` 加宽至 `486px`（左留 `132px`），右移 `MinimapThumbFrame` 至 `(84, 21, 42×42)` 使用 `map_pin_base_normal` 地标图钉，彻底避开红绸中国结、金色太极印与 `icon_map`；新增 `TopCategoryCollapseBtn`（`收/展`）与 `Categories` 同行排布且在窄屏下与 `WorldHudLayout` 数学零重叠。
3. **安全区 / 小游戏胶囊与字体回退兜底加固**：
   - `UiViewportHost.cs`：修正 `ApplyPortraitFitDesignRoot`，使横屏下存在 `SafeAreaPx` 刘海或 `MinigameCapsulePx` 时同样按需收窄安全根区，无异形遮挡的桌面端（`1920×1080` / `2560×1080`）严格保持 `anchoredPosition = (0,0)` 与 `scale = 1.0`。
   - `QdaoUguiTheme.cs`：在 `AttachFontFallbacks` 补充 `SimKai` 动态运行期 `TMP_FontAsset` 兜底，防止 `SimKai SDF.asset` 缺失时中文生僻字缺字。
   - `RankedSharedDrawer.cs`、`MailWindow.cs`、`GuildWindow.cs`、`CitySettingsUiRoot.cs`、`CoreLoopUiArt.cs`：清零实测可见的纯色扁平框/旧 `window_frame`，统一换成 `QdaoWindowShellV3.CreatePaperCard`、行纹底板与高对比度同源图标。
4. **专项 UI 门禁单元测试（新增 `Assets/Tests/EditMode/Tianyong/UiBenchmarkQualityTests.cs`）**：
   - 覆盖 `LXGWWenKaiLite` 字体族绑定、桌面 `1920×1080` `UiViewportHost` 零缩放误差、横屏安全区避让、主城 `LocationWidth >= 450f` 顶栏不溢出与 0 重叠、以及 `RankedSharedDrawer` 与 `MailWindow.ShowDialog` 不退化为纯白无精灵矩形。

---

## 4. 专项渲染与图集工程债核查

- **TMP CJK 字体阶梯现状**：
  - `Assets/Resources/Fonts/`：`LXGWWenKaiLite-Medium.ttf`（`13477.9 KB`）、`SimKai.ttf`（`11503.6 KB`）、`SimKai SDF.asset`（`6153.3 KB`）、`TeamNotoSansSC.otf`（`8283.2 KB`）、`QdaoBody SDF.asset`（`751.4 KB`）。
  - `TMP Settings.asset` 默认字体为 `LiberationSans` 且 `m_fallbackFontAssets: []`；UI 组件能够正常显示楷体是因为 `QdaoUguiFactory` 与业务窗口调用 `QdaoUguiTheme.ApplyTypography*` 主动覆盖字体。
  - **隐患**：`Prebaked LXGWWenKaiLite SDF exists: False`，目前运行期从 `13.5 MB` TTF 动态创建 72pt Atlas（约占用额外 运行时字体内存；且若场景/第三方插件未经过 `QdaoUguiTheme` 直接挂原生 `TMP_Text` 仍会落回 `LiberationSans`）。建议后续由专用窗口统一生成预烘焙静态 `LXGWWenKaiLite SDF.asset`（含常用汉字 + 标点）并在 `TMP Settings.asset` 挂接 `SimKai SDF` 回退。
- **SpriteAtlas 图集现状**：
  - 全仓 `SpriteAtlas` 资产数量为 **`0`**，`ProjectSettings/EditorSettings.asset` 中 `m_SpritePackerMode: 0`（已关闭）。`Resources/UI/Ugui/` 下各散图直接按单贴图提交 DrawCall，在微信/抖音小游戏端存在明显包体与批次优化空间（需改 `ProjectSettings` 与打包配置，超出本窗口写边界）。

---

## 5. 实证编译、EditMode 测试与截屏验收记录

> 以下结果均在最后一次代码改动（`CoreGameplayUiRoot.cs` / `WorldHudNavigation.cs` / `WorldHudLayout.cs` / `RankedSharedDrawer.cs`）完成之后重新运行实得。

### 5.1 实仓离线 Roslyn 全量编译

- 命令：`pwsh -NoProfile -File mmorpg-client/tools/client_compile_check.ps1 -ShowErrors 20`
- 输出结果：**`exit=0 files=889 errors=0 refs=csproj (MmorpgClient.csproj, 330 refs) unity=E:\u3d\7000.0.0a22`**
- 备注：并行门禁二窗口曾于联编期间在 `World/Tianyong/ScenePortalRuntimePresenter.cs` 与 `CityTravelWindow` 短暂出现 `CS1737/CS0103` 中途未完稿错误，其后并行窗口收尾完成，最终全仓 `889` 个 `.cs` 文件 **0 报错通过**。

### 5.2 Unity `7000.0.0a22` 真实 Batchmode EditMode 测试与渲染截屏

- 执行脚手架：`brain/.../scratch/verify_ui_benchmark.ps1`（完整复制实仓 `Assets/Scripts`、`Assets/Settings` URP 资产、`ProjectSettings`、`StreamingAssets` 本地化包、`Resources/Fonts` 与全量 UI 贴图及缓存包；**注意：不传 `-nographics`**，使 URP 与 Canvas Raycaster 正常初始化）。
- 测试汇总：**`Unity exited with code 0`｜`TOTAL=56 PASSED=56 FAILED=0 SKIPPED=0 RESULT=Passed`**
  - 覆盖用例：`UiBenchmarkQualityTests`（6 项）、`DualOrientationUiTests`、`WorldSideHudTests`、`WorldHudNavigationLifecycleTests`、`MailWindowTests`、`WorldHudCaptureRunnerTest`（含 `WorldHudVerification.CaptureAll()` 11 组分辨率矩阵 `640×480` ～ `3840×2160` 碰撞与原生 GraphicRaycaster 验收）。
- 视觉人工（`read_file` 读图）实拍验收结论：
  - `world-hud/00-closed_1920x1080.png`、`00-closed_2560x1080.png`、`00-closed_720x1280.png`、`00-closed_640x480.png`、`01-cultivation_1920x1080.png`：横竖屏 0 重叠、汉字渲染锐利；右上 `LocationPaper` 完整展示中国结、太极印记、`MinimapThumbFrame` 缩略地图针与 `地图 | 1线 [L]`，紧邻 `收` 折叠按钮与四大分类；竖屏 `720×1280` 右侧保留宿主胶囊安全空间且底部五入口玉座居中稳固。
  - `ui-popups/mail-dialog-1920x1080.png`：活动二级弹窗与主窗视觉完全统一，标题、活动横图、正文与底部按钮间距充裕，无截断与纯色矩形。
  - `ui-popups/ranked-drawer-1920x1080.png`：`玉符与称号` 页签全部采用暖纸底板与行条纹理，更换 `icon_role` 与 `icon_cat_cultivation` 后四行图标清晰可辨；右下三枚 `rank-3..5` 荣誉图标待后续新图替换。
  - `ui-popups/commercial-hud-1920x1080.png`：修复 `SyncChatPreviewLayout()` 后，左下 `CoreHudChatBar` 紧贴 `CoreProgressRow` 顶部（`40 + 4 + 58 = 102` 复合高度严丝合缝），左上 `440×104` 角色信息牌匾内文字右距安全留白正常。（注：该单张抓图因在 EditMode 非 GameView 上先建 Overlay 画布，布局尺度按默认 `640×480` 缩入左上区域；实机全屏尺度由 `00-closed_1920x1080.png` 等 11 张 `WorldHudVerification` 全分辨率抓图实证无误。）

---

## 6. 给 Codex 作图窗的可直接复制纯功能需求清单

> 严格遵循 `F:\work\image\docs\UI_FUNCTION_BRIEF_CONTRACT.md`：零画风/颜色/材质/光效/字体词，零程序/引擎术语；要求同批先查看 7 张唯一标准参照图并严禁参考 `lunjian-ui-v1` 与 `07-components.png`。

### 任务 A：商业级主城 HUD 整页与散件重制（替代不完整的 `04_main_city_hud_2560x1080.png`）

```text
请先打开并仔细对照项目文档中规定的 7 张唯一标准参照图（以 approved-guild-reference.png 为首要视觉标准），严禁参考或模仿 lunjian-ui-v1 与 season-team-tournament-v2/previews/07-components.png。严禁在任何文字槽位出现“每日签到”“帮会捐献”“今日必做”“日限购”“活跃度”等日常打卡字样。

本次需要完成一套完整的主城常驻界面母图与精准切件，输出目录为：
D:\work\image\designs\main-city-hud-v6-commercial\

一、画布与成品交付物清单
1. master_approved.png（2560×1080，透明背景整页标注/预览图：展示全部四角常驻功能区与真实占位字样、数字、头像框、条状进度与功能入口，中间战斗与角色通行大视野保持完全透明通透，占比不少于画面中央 72%）
2. shell_empty.png（2560×1080，透明背景无字底壳图：所有可变文本、可变数字、可变头像均已清空并按同一画布坐标精准对齐，供客户端 1:1 套用；所有框线与底板必须自带真实表面工艺，禁止出现无纹理纯色块）
3. slices\ 目录独立透明切件 PNG 与 layout.json 像素坐标清单（要求切件回贴至 shell_empty.png 对应坐标像素偏差为 0，且不可存在背景透穿或边缘锯齿外溢）：

二、四大角落与中心避让功能区定义（2560×1080，四角外侧留足安全边距）
1. 【左上角 · 角色信息与成长摘要区】（预留总尺寸 440×104）：
   - 左侧正方形角色头像容器（64×64，中心需保留完整透明洞以嵌入动态角色头像）
   - 右上方并列：角色昵称文本区（左对齐，占位示例“青云道友”）、等级与经验摘要文本区（右对齐，占位示例“Lv.28 · 经验 360/500”）、可点击属性加点小按钮（94×26，状态：默认/按下/禁用，按钮文案示例“加点+2”）
   - 右中部两条横向数值条容器与右侧数值区：气血条（左 202×12）与“气血 1280/1280”（右 126×20）；灵力条（左 202×12）与“灵力 640/640”（右 126×20）
   - 右底部一条横向道行经验进度条底座（334×10）及进度填充条切件
2. 【右上角 · 定位小地图、分线与功能总收起区】（右上方需预留右顶角 184px 外部系统胶囊避让区，整组位于避让区左侧，单行高度 82px）：
   - 整合定位横牌（486×86）：左侧为小型圆形/圆角地图缩略窗口框架（42×42，内留透明窗口供动态地图与坐标标点嵌入）、中部为当前区域名称交互区（212×76，占位示例“归元城 · 广场”）、垂直分隔线、右侧为分线切换交互区（122×76，占位示例“1线 [流畅]”）
   - 紧邻定位牌左侧的功能收起/展开小按钮（54×82，两态底板与“收”/“展”标识）
   - 再左侧横向排列 4 个主分类入口标签（每枚 134×82，带默认态与选中态切件，内嵌功能图标槽与两字短标签：“修行”“历练”“仙友”“交易”）
3. 【左下角 · 可收起传音预览条 + 轻进度与总览胶囊】（最大宽度 540，展开总高 102，收起单行高 58）：
   - 上行 · 可收起传音预览条（540×40）：左侧单行消息预览区（占位示例“【仙友】微风拂袖：组队前往青岚古镇”）、右侧“收起”交互钮（70×30）
   - 下行 · 轻进度胶囊行（540×58）：左端探索徽记图标（36×36）、中部进度摘要文本区（占位示例“探索材料 240/660 · 锐印 3/12”）、右侧备用“传音”重展开小按钮（66×38）与“总览”独立按钮（92×40，默认/按下态）
4. 【右下角 · 快捷功能停靠区】：
   - 右侧竖列常驻快捷按钮切件（264×76，自带图标区 48×48 与文字区；需配合右下方独立“行囊”主包囊入口图标按钮 196×148），中间区域不得有任何额外横向条幅遮挡画面。
5. 【切件最小独立列表（slices\）】：
   - plaque_player_hud.png / bar_track_hp.png / bar_fill_hp.png / bar_track_mp.png / bar_fill_mp.png / bar_track_exp.png / bar_fill_exp.png
   - panel_location_map.png / frame_minimap_thumb.png / btn_collapse_square_normal.png / btn_collapse_square_pressed.png
   - bar_chat_preview.png / pill_progress_base.png / btn_pill_small_normal.png / btn_pill_small_pressed.png / btn_right_quick_normal.png / btn_right_quick_pressed.png / btn_bag_entry.png
   - 以及配套 100% 实测校验：`layout.json` 记录全部坐标宽高，且提供合成图与 `master_approved.png` 逐像素校验零偏差说明。
```

### 任务 B：取代 `LunjianV1/rank-1..5` 的段位徽标切件（彻底清空禁用目录）

```text
请先查看 7 张唯一标准参照图（严禁打开或参考 lunjian-ui-v1 与 07-components.png），为论剑匹配大厅与荣誉档案卡片产出 5 枚独立无字段位徽标切件，输出目录为：
D:\work\image\designs\lunjian-rank-badges-v2\

交付物清单（全部透明背景、无任何内嵌文字或数字、轮廓饱满对称、边沿净切无白边）：
1. badges_overview_sheet.png（1280×360，5 枚按阶梯从左到右等距并排展示校验图）
2. tier_1_badge.png（128×128，初阶第一段位徽标）
3. tier_2_badge.png（128×128，二阶进阶段位徽标）
4. tier_3_badge.png（128×128，云章段位徽标）
5. tier_4_badge.png（128×128，天枢段位徽标）
6. tier_5_badge.png（128×128，无双最高段位徽标）
7. layout.json（记录 5 枚切件尺寸及与 badges_overview_sheet.png 的零差值校验）。
```

---

## 7. 仍留存的跨边界 / 下阶段清单（不越权直接汇报）

1. **P0 · `GuildPage.Donate`“帮会捐献”反上班旧文案清理**：需联动 `GuildClient`、`Localization` 配表、`GuildUiTests` 与服务端协议一同摘除并替换为非打卡共建逻辑，当前由 UI/服务端协同窗口统筹。
2. **P0 · 主城 HUD 1:1 商业母图重制**：按第 6 节任务 A 交由 Codex 生成 `main-city-hud-v6-commercial`，再由客户端按 `layout.json` 进行 `scale = 1.000` 替换升级。
3. **P1 · 清退 `Assets/Resources/UI/Ugui/LunjianV1/`（44 张历史 PNG）**：待第 6 节任务 B 产出 `tier_1..5` 后替换 `FormalPvpLobbyPanel.cs` 与 `RankedSharedDrawer.cs` 对应引用并删除整个 `LunjianV1/` 目录。
4. **P1 · V10 遗留弹窗（`AttributePanel` / `PetPanel` / `SkillPanel` / `AfkPassUiRoot`）内层卡片同步**：继续淘汰内部旧框体纹理，按 7 张标准图内卡规格重整或接入 `QdaoWindowShellV3`。
5. **P2 · `ProjectSettings` 图集开关与预烘焙 `LXGWWenKaiLite SDF.asset`**：待开图集打包权后统一开启 `SpritePackerMode`、归拢高频 UI 到 `.spriteatlasv2`，并在 `TMP Settings.asset` 挂接预烘焙楷体 SDF 与 `SimKai SDF` 回退。
