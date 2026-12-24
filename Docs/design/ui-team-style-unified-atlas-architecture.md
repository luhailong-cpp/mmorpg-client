# 全游 UI 风格统一（对齐 `team-ui-v2` 原画）与商业级 Atlas/Icon 分包架构重构方案

> **日期**：2026-12-23  
> **适用范围**：`mmorpg-client` 全量 73 个 UI 窗口/HUD、`Assets/Resources/UI/`、`Assets/Resources/Fonts/`、WebGL2（微信/抖音小游戏）与 iOS/Android App 双形态交付  
> **唯一视觉标杆**：`designs/team-ui-v2/team-ui-v2.png`（《结伴同游》宋风工笔水彩青玉与暖宣纸体系）  
> **关联规范**：[AGENTS.md](../../AGENTS.md)、[Docs/rules/minigame-and-app-platforms.md](../rules/minigame-and-app-platforms.md)、[Docs/design/ui-1to1-same-source-slicing-pipeline.md](ui-1to1-same-source-slicing-pipeline.md)

---

## 1. 需求分析

全游当前存在两大同步阻塞上线的问题：
1. **全游 UI 风格、字体与像素多轨割裂**：
   - 点开「五行玩法」及子屏、「技能」、「角色属性/灵宠培养/装备」等核心窗口时，与 `team-ui-v2.png` 原画风格明显偏离（粗厚橘黄云块、偏暗墨绿、惨白平框、擦字色块补丁、极小拉伸纯色图混用）；
   - 字体管线存在 3 套中文字库并存、缺预烘焙 `LXGWWenKaiLite SDF.asset`、旧脚本直引 `SimKai`/`QdaoBody`、`TMP Settings` 默认仍为 `LiberationSans SDF`；
   - 全仓仍有 29 处 `2560×1080 Expand` 画布（1080p 下被迫 0.75× 模糊缩图）、`3966×1586` 二次缩放与 `1254×1254` 关 Mipmap 硬缩锯齿。
2. **包体与显存严重超标（WebGL / 微信 / 抖音小游戏必然爆限）**：
   - 必须回答并落地商业游戏标准解法：**用 Atlas + 模块化九宫格 + 破框装饰件 + Icon 图集 + 独有插画走 CDN（Addressables）**，在保证 **95%~99% 还原 `team-ui-v2` 原画品质**的前提下，把 UI 包体与显存压降 95% 以上，守住小游戏首包与运行内存红线。

---

## 2. 漏洞与现状全量审计（2026-12-23 实测数据）

### 2.1 包体与显存炸弹（实测铁证）

| 审计项 | 当前实测数值 | 小游戏/WebGL 红线 | 严重度 |
|---|---|---|---|
| `Assets/Resources/` 总大小（全部强行打入构建） | **11,845.8 MB（11.85 GB，10,965 文件）** | 微信/抖音小游戏本地包 **≤ 20~30 MB**，其余必须走 CDN | **P0 致命** |
| `Assets/Resources/UI/Ugui/` | **356.5 MB 磁盘 / 1,378.6 MB 未压缩 RGBA 显存**（1,855 张 PNG） | iOS 微信小游戏 WebGL 运行总内存 **~512~800 MB 即 OOM 闪退** | **P0 致命** |
| 整屏单窗大图（`>= 1000px`） | **202 张**（258.4 MB 磁盘 / **1,042.6 MB 显存**），含大量重复壳体与禁用目录 `LunjianV1`（9.87 MB） | 仅独有全屏插画可单图且必须放 CDN | **P0 致命** |
| 贴图压缩与图集 | **1,855 / 1,855 全为 `textureCompression: 0`（零压缩）**；**`SpriteAtlas` 数量 = 0**；`EditorSettings.m_SpritePackerMode = 0 (Disabled)`；未安装 `com.unity.addressables` | 必须开 `SpriteAtlas V2` + WebGL ASTC/ETC2/DXT5 压缩 + Addressables 分包 | **P0 致命** |
| 技能图标目录 `Resources/UI/Skills` | **84.83 MB（86 文件，均 ~1 MB/张）** | 离线 Lanczos3 缩至 `128×128` + 图集压缩后应 **≤ 2 MB** | **P0 致命** |
| 字体目录 `Resources/Fonts` | **39.2 MB**（同时塞入 3 套完整 CJK 字体：`LXGWWenKaiLite-Medium.ttf` 13.16 MB、`SimKai.ttf` 11.23 MB、`TeamNotoSansSC.otf` 8.09 MB + `SimKai SDF` 6.01 MB + `QdaoBody SDF` 0.73 MB） | 单字库常用 6500 字子集化 + 预烘焙 SDF 应 **≤ 2.5~3.5 MB** | **P0 致命** |
| 历史重复/巨幅冗余图 | `SocialV1/lotus-healer.png`（4096×4096 = 64 MB 显存）；`CharacterPet/Controls/row_*.png`（多张 1254×1254 = 6 MB/张 只画列表行）；`guild_empty_shell` 3 份、`team_skin` 3 份、`2560×1080` 世界地图 3 份（19 MB）；`World/ShowcasePreview` 占 4.32 GB 留在 `Resources/` | 彻底去重、降尺寸、移出 `Resources/` | **P0** |

### 2.2 全游 UI 风格偏离清单（对照 `team-ui-v2.png` 逐组核验）

| 优先级 | 模块/界面组 | 当前资产与缺陷铁证 | 处置策略 |
|---|---|---|---|
| **P0-1** | **公共底座（全游 70 窗共用）** | 无统一 `team-ui-v2` 公共九宫格窗框+破框饰件图集；`WindowShellsV3`（`core_wide_shell`、`arena_scroll_shell`、`shop_treasure_shell`、`festival_spring_shell`）全为粗暗绿+橘黄云块+发光灯笼，与 `team-ui-v2` 割裂 | **先出全游唯一 `TeamStyle` 公共母壳+组件预览图与 `UI_Common_TeamStyle` 图集**，一键替换全部通用壳 |
| **P0-2** | **五行玩法全系（7 屏）**<br>`CoreMainCityHubPanel` / `BossTrialPrepPanel` / `FormalPvpLobbyPanel` / `SeasonRotationPanel` / `SeasonSealPanel` / `WuxingTowerPanel` / `CustomDuelChallengePanel` | 5 张 1920×1080 整屏死图（10.5 MB / 41.5 MB 显存）外框重复绘制；`boss_trials_shell_empty`、`season_seal_shell_empty`、`formal_pvp_shell_empty` 存在大片硬擦字矩形补丁与残余色块；底框厚重暗绿不符合 `team-ui-v2`；仅「轮换娱乐」双主题插画、「五行阵法」八卦盘属于独有插画 | **用公共 `TeamStyle` 母壳+控件图集重拼全部 7 屏**；仅保留/重出精简尺寸的独有主题插画卡片（轮换双插画、首领头像、五行阵盘），砍掉 5 张 1920×1080 死底图 |
| **P0-3** | **技能全系（3 屏）**<br>`SkillPanel` / `SkillLoadoutSubPanel` / `SkillCraftWindow` | `SkillPanel.Fidelity.cs` 使用极简 400B 拉伸块 `SkillsExact20261022`；`SkillCraftWindow` 使用光秃粗黄框 `Equipment20261117/main-panel-nine.png` 且套 `3966×1586` 巨幅缩放；技能图标 84.8 MB 未缩未进图集 | **重出 `team-ui-v2` 风格技能主窗 & 制书预览图** → 复用公共 `TeamStyle` 图集 + `UI_Icons_Skills` 图标图集，1920×1080 1:1 装配 |
| **P0-4** | **培养与角色全系（5 屏）**<br>`AttributePanel` / `CharacterSupportWindow` / `PetCultivationPanel` / `PetPanel` / `EquipmentWindow` / `AppearanceUiRoot` | `AttributePanel` & `PetPanel` 用早期平淡白框 `AttributesPaintedV2` + `RefreshV8` 且卡在 `2560×1080 Expand`（0.75× 发虚）；`CharacterPet/Controls` 存在 1254×1254 巨图行卡；`EquipmentWindow` 用粗黄框 `Equipment20261117` + `3966×1586` 二次缩放；`PetCultivationPanel` 混引 `Guild` 壳与 `SimKai` | **重出 `team-ui-v2` 风格角色属性、灵宠培养、装备打造 3 张核心预览图** → 迁入 `1920×1080 scale=1.000` 画布 + 公共 `TeamStyle` 图集重拼 |
| **P1** | **商店/战令/榜单/剧本/NPC/社交/邮件/聚宝斋等其余窗口** | `SpiritShop` / `TravelPass` / `Rank` / `BattleScript` / `Commerce` / `MysteryMerchant` 挂在旧 `WindowShellsV3` 上；`TeamWindow` / `MailWindow` / `GuildWindow` / `SocialWindow` / `GameplayWindow` / `JubaozhaiWindow` 风格接近但各自独占整屏 1932×814 大图未进公共壳 | 全部切换至共享 `QdaoTeamWindowShell` + `UI_Common_TeamStyle` 图集，彻底消灭 150+ 张重复整屏壳 |

### 2.3 字体与像素偏离根因

1. **字体 4 处根因**：
   - `QdaoUguiTheme.PrimarySdfPath = "Fonts/LXGWWenKaiLite SDF"` 资产缺失，运行时动态建图集导致加载抖动与多图集显存膨胀；
   - `TMP Settings.asset` 默认字体仍是 `LiberationSans SDF`；
   - `CharacterPetArt`、`PetCultivationPanel`、`BattleUiWidgets`、`GuildWindow` 等仍硬编码或注释指向 `SimKai` / `QdaoBody`；
   - `QdaoUguiTheme.cs` 对浅色/标题字叠加过厚 `_FaceDilate` + `UNDERLAY` 阴影，在 `2560×1080 Expand` 0.75× 缩放下糊成一团。
2. **像素偏离 3 处根因**：
   - 29 处 `CanvasScaler` 仍用 `2560×1080 Expand`（1080p 屏产生 0.75× 非整数模糊）；
   - `EquipmentWindow` / `SkillCraftWindow` 使用 `3966×1586` 逻辑坐标再缩放；
   - `CharacterPet`（1254px）与 `UI/Skills`（~1024px）大图关 Mipmap 直接硬缩至 48~80px 起锯齿。

---

## 3. 思想分析：商业游戏为什么用 Atlas 拼图还能做到和原画 99% 一致？

### 3.1 破除误区：“整屏死图 1:1” vs “商业级模块化图集 1:1”

- **旧做法为什么“拼图不像原画”？** 不是因为用了 Atlas/九宫格，而是因为：**① 用了 6 套互不兼容的旧散件拼凑**（粗黄管框、400B 拉伸块、暗绿厚云混在一起）；**② 丢掉了原画的破框灵魂件**（顶部青玉云纹匾、左侧纤细朱红流苏、四角桃花枝叶、底部淡墨远山）；**③ 纯代码手写坐标未以预览图为基准对齐**。
- **真正一线商业游戏（问道/梦幻/阴阳师/微信小游戏爆款）的标准四层解法**：
  1. **先画整屏高完成度预览图（视觉定稿唯一事实源）**：每个核心模块仍先用 `gpt-image-2.6-sunburst (max)` 以 `team-ui-v2.png` 为唯一参考画出完整预览效果图，锁定构图、留白、色彩、层次与交互排布；
  2. **拆成「公共 `TeamStyle` 主图集」拼装，绝不整窗存 1920×1080 死图**：
     - **9-slice 窗框**（`256×256`，仅保纤细香槟金+青玉外框与四角留位，中心透明或平铺细宣纸纹理）；
     - **可无缝平铺宣纸底纹**（`256×256` 细宣纸纹理 + 淡墨云纹角花贴片，替代整屏宣纸像素！）；
     - **独立破框装饰贴片**（顶部青玉云纹标题匾、右上圆形玉关闭钮、左上朱红流苏、左下/右下桃花枝叶、底部淡墨远山条、金线云纹分隔符）——全部从 `team-ui-v2` 同源风格生成并打进同一张图集，通过一个共享组件 `QdaoTeamWindowShell` 在任意尺寸窗口四角/顶中精确挂接！
     - **全套交互控件**（已在本轮 HUD V5 验证 100% 还原 `team-ui-v2` 的 `action_card_primary`、`action_card`、`tab_normal`、`tab_selected`、`quest_card_normal`、`quest_card_tracked`、`side_collapse_btn`、`pill_btn_jade`、`bar_track/hp/mp/exp` + 补充输入框、复选框、滚动条、品质框、表头条）。
  3. **图标独立进业务 Icon 图集（离线 2× Lanczos3 预缩）**：技能/道具/装备/印章图标全部预缩至 `128×128`（或 `96×96`），按模块打进 `1024×1024` `SpriteAtlas V2` + ASTC 6×6 / ETC2 压缩。
  4. **仅“独一无二的主题插画/立绘/大地图”单图存放，且移出 `Resources/` 走 Addressables CDN**：打开界面按需异步加载，关闭即卸载引用，首包 **0 MB** 占用。

### 3.2 改造前后量级对比（实测估算）

| 指标 | 当前现状 | 改造后（Atlas + 模块壳 + 单字库 + CDN） | 收益 |
|---|---|---|---|
| UI 贴图总磁盘体积 | **356.5 MB**（含 202 张整屏大图） | **公共 UI 图集 ~4 MB + Icon 图集 ~6 MB**（压缩后） | **↓ 97%** |
| UI 贴图总 VRAM | **1,378.6 MB**（全未压缩 RGBA） | **常驻 ~8~16 MB + 当前单窗插画 ~2 MB** | **↓ 98%** |
| 字体体积 | **39.2 MB**（3 套完整 CJK 字体） | **~2.5 MB**（单套 `LXGWWenKaiLite` 常用字子集 + 预烘焙 SDF） | **↓ 93%** |
| 单屏 UI DrawCall | 40~100+（散图打断合批） | **2~6**（公共图集 + 主字库 2 材质合批） | **↓ 90%** |
| `Assets/Resources/` 首包 | **11.85 GB**（无法过小游戏提审） | 仅留启动/登录/公共 UI + 字库（**≤ 15~20 MB**），其余迁 Addressables CDN | **满足微信/抖音小游戏硬上限** |

---

## 4. 设计分析（四大工程支柱）

1. **支柱 A：唯一视觉母套件 `UI_Common_TeamStyle` + `QdaoTeamWindowShell`**
   - 统一封装 `QdaoTeamWindowShell`（支持大窗 `1680×900` / 中窗 `1280×800` / 弹窗 `860×540` / 竖屏窗 `960×1520`），内部由 9-slice 边框 + 平铺宣纸底 + 独立破框顶匾/流苏/桃花/远山/关闭钮拼装，**彻底替代 `WindowShellsV3`、5 张 `CoreLoopV2` 整屏死图、`Equipment20261117`、`AttributesPaintedV2` 等旧壳**；
   - `EditorSettings.spritePackerMode` 升级为 `SpritePackerMode.SpriteAtlasV2`，通过 `IPreprocessBuildWithReport` 自动维护按域分组的 `.spriteatlasv2`（CoreHUD、CommonWindow、IconsSkills、IconsItems、BattleUI），开启平台纹理压缩（WebGL/Mobile ASTC 6×6，PC DXT5）。
2. **支柱 B：统一单字库与防糊排版底座**
   - 离线裁剪 `LXGWWenKaiLite-Medium.ttf`（保留全部国标常用汉字 + 本地化表 `UiTextIds` 100% 用字 + 标点/数字/UI 符号）并预烘焙静态 `LXGWWenKaiLite SDF.asset`；
   - 绑定至 `TMP Settings.asset` 默认字体；删除全仓对 `SimKai` / `TeamNotoSansSC` 的冗余依赖并移出 `Resources/Fonts/`；
   - 校准 `QdaoUguiTheme` 4 档材质参数（轻度润笔，不再过厚堵团）。
3. **支柱 C：全游 `1920×1080 scale=1.000` 像素清零**
   - 将剩余 29 处业务弹窗画布（`AttributeUiRoot`、`AppearanceUiRoot`、`PetUiRoot`、`CommerceWindow`、`GuildWarWindow`、`TeamInvitationWindow` 等）统一迁至 `QdaoMaster1to1.CreateWindowCanvas`（`1920×1080` 高度锁定 `scale=1.000` + `SafeFit`）；
   - 消除 `EquipmentWindow` / `SkillCraftWindow` 的 `3966×1586` 巨幅坐标缩放；
   - 所有 48~128px 显示的小图标全部离线 Lanczos3 预缩至目标显示 1×/2×。
4. **支柱 D：小游戏首包瘦身与 Addressables 分包**
   - 安装 `com.unity.addressables`，先清除 `Resources/` 下确认废弃/重复的死图（`LunjianV1`、重复 `guild_empty_shell`/`team_skin`/`world_skin`、`World/ShowcasePreview` 4.32 GB 预览图等）；
   - 建立分阶段迁移：热启动/主城 HUD/公共窗口图集留在首包（Built-in），大地图瓦片、200 角色骨骼/立绘、BGM、玩法独有插画走 Addressables 远程 CDN 分组，打开按需加载、关闭释放。

---

## 5. 步骤分析与分阶段执行步骤

### Phase 0：公共视觉与字体/图集底座（1 次出图，惠及全游 73 窗）
1. 以 `team-ui-v2.png` 为唯一参照，用 `gpt-image-2.6-sunburst (max)` 补全 **1 张全游公共窗壳+破框饰件+表单控件母图**（9-slice 窗框、可平铺宣纸底、通用顶部青玉云匾、圆关闭钮、红流苏、四角桃花、底部淡墨山纹、输入框、品质格子、表头条、滚动条），切片合并到 `TeamStyleCommon`；
2. 落地 `QdaoTeamWindowShell` 通用拼装底座；
3. 预烘焙并裁剪单字库 `LXGWWenKaiLite SDF.asset`，统一 `TMP Settings` 与全仓字体引用，清理冗余 36 MB 字体；
4. 开启 `SpritePackerMode.SpriteAtlasV2` 并接入 `IPreprocessBuildWithReport` 自动图集管线与压缩导入配置。

### Phase 1：五行玩法全系重做（你点名的第一重灾区，7 屏）
1. 为 **五行玩法总览 + 首领试炼 + 赛季印 + 人宠会武 + 轮换娱乐 + 五行幻境 + 阵法切磋** 输出 `team-ui-v2` 统一风格的预览图供验收；
2. 用 `QdaoTeamWindowShell` + `UI_Common_TeamStyle` 图集按预览图 1:1 坐标重拼全部 7 屏，移除 5 张带擦字补丁的 1920×1080 整屏死图（仅保留精简独有插画）。

### Phase 2：技能全系重做（`SkillPanel` + `SkillLoadoutSubPanel` + `SkillCraftWindow`）
1. 输出 `team-ui-v2` 风格的技能装配与典籍制书预览图；
2. 彻底替换 `SkillsExact20261022` 与 `Equipment20261117` 旧壳、去除 `3966×1586` 缩放；
3. 将 `Resources/UI/Skills` 86 张图标离线 Lanczos3 预缩至 `128×128` 打入 `UI_Icons_Skills` 图集（84.8 MB → ~2 MB）。

### Phase 3：培养与角色全系重做（`AttributePanel` + `CharacterSupportWindow` + `PetCultivationPanel` + `EquipmentWindow` + `AppearanceUiRoot`）
1. 输出 `team-ui-v2` 风格的角色属性、灵宠培养、装备打造预览图；
2. 全部迁入 `1920×1080 scale=1.000` 画布，改用 `QdaoTeamWindowShell` + 公共图集重拼，清理 `CharacterPet/Controls` 1254px 巨图行卡与 `AttributesPaintedV2`。

### Phase 4：全游长尾窗口收口 + `Resources/` 瘦身与 Addressables 分包
1. 其余 `WindowShellsV3` / 整屏壳窗口全部切到 `QdaoTeamWindowShell` + 公共图集；
2. 清理 `LunjianV1`、重复壳体与 `World/ShowcasePreview` 等非运行期巨图；
3. 接入 `com.unity.addressables` 将大地图/角色立绘/BGM/玩法插画迁出 `Resources/`，跑 WebGL 构建体积报告校验首包达标。

---

## 6. 细化执行步骤清单（按此逐步落地，每步带硬验收门禁）

### Step 1｜集中产出 6 张统一 `team-ui-v2` 风格的整屏预览图（先验收，后切图改码）
- **设计目录**：`F:\work\image\designs\ui-team-style-overhaul-20261224\previews\`
- **统一硬约束**：唯一风格锚点 `team-ui-v2.png`；分辨率 `1680×944`（透明 PNG-32，1920×1080 画布下 `scale=1.000`）；全部 6 张强制共用同一 `QdaoTeamWindowShell` 骨架（纤细香槟金+青玉外框、顶中青玉云纹匾、圆玉关闭钮、两侧细红流苏、底角桃花枝叶、底部淡墨山纹），确保后续 100% 可用公共图集拼装。
- **6 张清单**：
  1. `01-wuxing-hub-preview.png`（五行奇谈 · 玩法总览）
  2. `02-boss-trials-preview.png`（首领试炼 · 备战）
  3. `03-skill-panel-preview.png`（职业技能与流派装配）
  4. `04-attribute-panel-preview.png`（人物属性与加点）
  5. `05-pet-cultivation-preview.png`（宝宝培养）
  6. `06-equipment-window-preview.png`（装备总览与打造）
- **门禁**：逐张肉眼检查 0 错别字、0 粗黄云块/绿圆珠、0 擦字色块，并合成 `qa_6in1_parity_board.png` 与 `team-ui-v2.png` 同屏对比交负责人验收。

### Step 2｜生成公共 `TeamStyle` 窗壳与控件补全母图 + 切入公共图集源目录
- 在已完成的主城 HUD V5 22 件套基础上，再出 1 张 `00-team-style-common-window-kit-master.png`（`1680×944` 透明底）切出全游 70 窗共用的 12 件标准模块：`win_frame_9slice`、`win_paper_tile`、`win_title_plaque`、`win_close_btn`、`win_tassel_left`、`win_blossom_bl/br`、`win_mountain_strip`、`win_section_header`、`win_input_field`、`win_slot_frame/selected`、`win_divider_cloud`、`win_table_header`、`win_scroll_track/thumb`。
- **门禁**：全部切片 Alpha 脏尘清零（`<=3 -> 0`）、9-slice 边界数学无压扁、零文字零残留。

### Step 3｜落地 `QdaoTeamWindowShell` 公共底座 + `SpriteAtlas V2` 自动构建管线
- 实现 `QdaoTeamWindowShell`（数据驱动拼装任意尺寸 `team-ui-v2` 窗口，在 `1920×1080` 下 `scale=1.000` 渲染）；
- 开启 `EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2`（并读回验证非 `Disabled`），新增 `IPreprocessBuildWithReport` 脚本自动打包 `UI_Common_TeamStyle`、`UI_Hud_TeamStyle`、`UI_Icons_Core` 并配置 ASTC/ETC2/DXT5 压缩。
- **门禁**：图集实际打包 `spriteCount > 0`、`CanBindTo == true`，客户端主程序集与 Editor 编译 0 错误。

### Step 4｜单字库收口与字体材质校准
- 离线生成覆盖全部本地化 `UiTextIds` + 6,500 常用汉字的单套 `LXGWWenKaiLite` 字库方案并预烘焙 `LXGWWenKaiLite SDF.asset`，绑定 `TMP Settings.asset` 默认字体；
- 清理全仓对 `SimKai` / `QdaoBody` / `.font =` 的碎片直引；校准 `QdaoUguiTheme` 4 档材质 `_FaceDilate` 避免小字糊团。
- **门禁**：全仓 0 处业务 `.font =` 覆盖、0 处 `SimKai`/`QdaoBody` 硬编码、字体体积由 39.2 MB 压降至 ≤ 3.5 MB 档位。

### Step 5｜五行玩法样板 1:1 拼装验证（`CoreMainCityHubPanel` + `BossTrialPrepPanel`）
- 按 Step 1 验收通过的预览图坐标，用 `QdaoTeamWindowShell` + `UI_Common_TeamStyle` 图集重拼「五行玩法总览」与「首领试炼」，下线带硬擦字补丁的 1920×1080 整屏死图 `boss_trials_shell_empty.png`；
- **门禁**：客户端编译 0 错 + 样板前后对比（视觉一致性 + 显存/包体/DrawCall 实测降幅）交付复核，满意后再按批推进技能、培养及全游其余窗口与 Addressables CDN 分包。

---

## 7. 增量新增窗口 Atlas/Icon 收口交接清单（跨窗口同步）

### 7.1 战斗道具背包（`BattleItemBagPanel`，2026-12-24 接入，✅ 已完成 Atlas + Icon 收口）

- **收口后位置**：
  - 纯 C# 业务模型：`Assets/Scripts/UI/Ugui/Battle/BattleItemBagModel.cs`（**逻辑保持不变**）
  - 界面装配脚本：`Assets/Scripts/UI/Ugui/Battle/BattleItemBagPanel.cs`（已改为 `QdaoTeamWindowShell.CreateWindow(...)` + `TeamStyleCommon` / `WorldHudV3` 共享图集拼装）
  - 战斗丹药图标目录：`Assets/Resources/UI/Ugui/Battle/ItemBag/Icons/`（仅保留 6 枚 `128×128` 透明丹药图标，已物理删除 1.84 MB `shell_empty.png`、24 张重复控件散图及 `layout.json`，释放 2.23 MB 冗余散图）
  - 图集构建入口：`Assets/Editor/SpriteAtlas/UiSpriteAtlasPrebuildGenerator.cs`（已将 `Assets/Resources/UI/Ugui/Battle/ItemBag/Icons` 打入 `UI_Icons_Items.spriteatlasv2`）
  - 关联单测：`Assets/Tests/EditMode/Battle/BattleItemBagTests.cs`（4/4 单测全绿）
  - 设计文档：`Docs/design/battle-item-bag-1to1-integration.md`
- **Atlas + Icon 模式收口要求（纳入 Phase 4 统一收口）**：
  1. **窗壳与通用控件切入 `QdaoTeamWindowShell` + `UI_Common_TeamStyle` 图集**：将 `BattleItemBagPanel.cs` 改为 `QdaoTeamWindowShell.CreateWindow(...)` 拼装外框/顶匾/关闭钮/远山/流苏/桃花，卡片/道具格/页签/主次按钮/血蓝条/滚动条全部复用 `TeamStyleCommon` + `WorldHudV3` 共享图集资产，删除 `Assets/Resources/UI/Ugui/Battle/ItemBag/shell_empty.png`（1.84 MB 整屏底壳）、其余 24 张重复控件散图及 `layout.json`（连带对应 `.meta`）。
  2. **6 枚 `128×128` 透明战斗丹药图标收口进物品 Icon 图集**：保留 `Assets/Resources/UI/Ugui/Battle/ItemBag/Icons/icon_item_*.png`（已 Lanczos3 预缩 `128×128`、0 透明脏尘：`icon_item_10_jinchuangdan`、`icon_item_11_ningqilu`、`icon_item_huoxuedan`、`icon_item_qingxinlu`、`icon_item_peiyuandan`、`icon_item_huichunwan`），在 `UiSpriteAtlasPrebuildGenerator` 中统一打入物品 Icon `SpriteAtlas V2`（如 `UI_Icons_Items.spriteatlasv2`，ASTC 6×6 / DXT5）；若迁至公共物品图标目录，同步更新 `BattleItemBagModel.Default*IconPath`。
  3. **严守功能与契约零回退**：保留 `BattleStateS2C.SelfItems` 过滤、`全部/回血/回蓝/双补` 4 页签、右侧友方存活角色与灵宠列表（本人角色 → 本人灵宠 → 队友角色 → 队友灵宠）直点「确认使用」与「战场点选」（`"ally"` 限制）、全部双语文案走 `UiTextIds.UI_BATTLE_0542..0575`（0 硬编码中文），并将 `BattleItemBagTests.ImportedMaster1to1AssetsAndLayoutManifest_AreCompleteWithMeta` 同步改写为断言 `TeamStyle` 图集资源与 6 枚 Icon 完整，确保编译与单测全绿。
