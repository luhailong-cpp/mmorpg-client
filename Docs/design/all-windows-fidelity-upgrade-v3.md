# 全仓高频 UI 大窗原画级精装还原与三大病根根治方案（V4，废止 V3 空壳套代码表格模式）

> **日期**：2026-12-25（正式废止 2026-12-01 V3「4 套 `WindowShellsV3` 通用空壳 + 内腔 C# 平涂色块拼表」旧规）  
> **适用范围**：`mmorpg-client` 全量 uGUI 业务窗口、主城/战斗弹窗、`Assets/Resources/UI/Ugui/` 与 `Assets/Resources/Fonts/`（同时满足微信/抖音小游戏 WebGL2 首包/显存红线与 iOS/Android App 双形态交付）  
> **唯一视觉事实源**：图仓 `designs/team-ui-v2/team-ui-v2.png`、帮会首要标准 `approved-guild-reference.png` 及同系 12 张 `1680×944` 原画母图（`designs/ui-team-style-overhaul-20261224/previews/01~12`）  
> **关联上位规范**：[AGENTS.md](../../AGENTS.md)、[ui-1to1-same-source-slicing-pipeline.md](ui-1to1-same-source-slicing-pipeline.md)、[ui-team-style-unified-atlas-architecture.md](ui-team-style-unified-atlas-architecture.md)

---

## 1. 需求分析（为什么必须废止 V3 旧规）

2026-12-01 的 V3 方案为了快速统一 17 个旧白板窗，采用了“外部套 4 张 `WindowShellsV3` 通用无字空壳、内部维持 C# 手写 `RectTransform` 平涂卡片”的折中做法。实机对比 `team-ui-v2` 与 `previews/01~12` 定稿原画后确认，V3 旧规直接导致实机 UI 与原画产生肉眼可见的巨大落差，集中体现为**三大病根**：

1. **病根 ①（外框空壳 + 内腔代码平涂表格）**：只保留最外圈九宫格边框，丢掉了原画内腔 80% 的高级感（深浅内凹分区底槽、水墨竹影/远山氛围底纹、卡片与按钮的柔和接触暗影、每项业务的手绘彩绘圆徽/小图标），同色浅米白卡片平贴在同色浅底纸上，充斥“程序员 OA 表单味”。
2. **病根 ②（字体裸奔与伪粗体糊边）**：原画上的字自带温润楷书笔锋、深墨翠微描边与底阴影；进引擎后浅色标题/绿钮文字未开启 TMP `Mobile/Distance Field` 必需的 `OUTLINE_ON` 描边关键字，宣纸深墨字笔画偏瘦且无纸面衬底，部分脚本还叠用 `FontStyles.Bold` 伪粗体拉出重影或裸写 `.font =` 破坏材质。
3. **病根 ③（非整数缩放发糊与大图关 Mipmap 硬缩锯齿）**：部分弹窗画布仍停留在 `2560×1080 + Expand`（在 `1920×1080` 标准屏被迫 `0.75×` 非整数缩图发虚）或 `3966×1586`（`0.44×` 缩图发虚）；同时 `MailV1`、`SocialV1`、`GuildV2`、`EquipmentV1`、`EquipLoadoutV1`、`SeasonEconomy/Icons` 等目录仍存留 `512×512 ~ 1024×1024` 且 `enableMipMap: 0` 的大图标，在 48~80px 槽位内硬缩产生明显锯齿。

**V4 强制目标**：在严守小游戏 WebGL2 共享 `SpriteAtlas V2` 低显存架构（不退回“每窗一张 4 MB 整屏死图撑爆内存”）的前提下，从公共底座、SDF 字体材质、整数像素画布、离线 Lanczos3 图标预缩与逐窗原画构图五个维度彻底根治三大病根。

---

## 2. 漏洞与根因分析（全仓实测铁证）

| 病根编号 | 实测代码/资产根因 | 实机劣化表现 | V4 强制禁令 |
|---|---|---|---|
| **病根 ①：空壳套平涂表** | ① `QdaoTeamWindowShell` 与 `QdaoWindowShellV3` 仅在 `win_frame_9slice` 上平铺浅色宣纸，未构建**内腔微沉分区凹槽（Inner Chamber Well）**，也未给 `win_card_9slice` / `win_btn_*` 施加**接触投影（Contact Shadow）**；<br>② `AttributePanel`、`SkillPanel`、`EquipmentWindow` 等仅将旧贴图名映射为 `win_card_9slice`，尚未按 `03~06-*-preview.png` 落地水墨人物氛围卡、彩绘属性圆徽与双层分区构图。 | 浅卡贴浅纸毫无空间层次，大面积留白惨白空洞，一眼看出是代码拼的表格。 | **严禁**新建或保留“单层外框 + 纯色/无阴影平卡硬排”界面；公共壳必须自带四层立体肌理，核心大窗必须 1:1 对齐定稿预览母图构图与主题插画贴片。 |
| **病根 ②：字体裸奔** | ① `QdaoUguiTheme.ResolveTypographyMaterial` 中 `_matTitle` / `_matPrimary` / `_matPrimarySmall` 仅开 `UNDERLAY_ON`，**漏开 `OUTLINE_ON`（`_OutlineWidth` + `_OutlineColor`）**，导致 `Mobile/Distance Field` 着色器完全不绘制深翠字缘描边；<br>② `_matHeading` / `_matBody` 在霞鹜文楷上 `_FaceDilate` 过薄（`0.016f`）且无暖宣纸微衬底；<br>③ `CitySettingsUiRoot`、`QdaoWindowShellV3` 回退分支等使用 `FontStyles.Bold` 伪粗体造成楷书水平重影；`GuiyuanCityNpcActor` / `ScenePortalRuntimePresenter` 写 `outlineWidth` 却未开 `OUTLINE_ON`。 | 顶匾与绿钮白字发飘发散、宣纸黑字干瘪细瘦、粗体字笔画粘连发糊。 | **严禁**业务层裸设 `.font =` 或对楷书设 `FontStyles.Bold`；全游统一经 `QdaoUguiTheme.ApplyTypography*` 走带 `OUTLINE_ON + UNDERLAY_ON` 的共享 SDF 材质。 |
| **病根 ③：非整数缩放与硬缩狗牙** | ① `CitySettingsUiRoot`、`RewardedAdUiRoot` 弹窗层等仍绑在 `2560×1080` 逻辑面上，1080p 下缩放 `0.75×`；`CoreGameplayUiRoot.IsFormalPvpVisible` 在迁入 `1920×1080` Master 画布后漏判 `_masterWindowLayer`；<br>② 多处单图 UI 图标/头像为 `512×512`、`600×600`、`1024×1024` 且 `enableMipMap: 0`，未预缩也未全部纳入 `UI_Icons_Items` 图集。 | 1080p 全屏细金线双线性发虚，小图标边缘闪烁起狗牙锯齿，白占数十 MB 未压缩显存。 | **严禁**新业务弹窗挂入 `2560×1080 Expand` 或 `3966×1586` 二次缩放层；所有弹窗统一锁死 `1920×1080`（`scale = 1.000`），小图标必须离线 **Lanczos3** 预缩至 `128/256px` 并清零 `alpha <= 3` 脏尘。 |

---

## 3. 思想分析（如何兼顾「小游戏低显存图集」与「98% 原画艺术质感」）

传统做法常陷入两个极端：要么每窗塞一张 `1920×1080` 未压缩整屏大图（73 窗吃掉 >1 GB 显存，微信 iOS 小游戏直接闪退），要么极端省图只剩一个九宫格白框加代码表格（丑如 OA 表单）。

V4 采用一线商业手游验证的 **「四层共享肌理底座 + 局部轻量主题贴片 + 同轨立体 SDF 字 + `1.000` 像素锁」** 架构：
1. **第一层（外框建筑与破框礼仪层，共享图集 650 KB）**：`win_frame_9slice` 15px 青玉香槟金边 + `win_paper_grain_tile` 1:1 平铺真宣纸纤维 + 顶中太极青玉云纹匾 + 右上圆玉关闭钮 + 左右垂珠红流苏 + 底角桃花枝叶。
2. **第二层（内腔微沉分区凹槽与山水氛围层，0 额外贴图）**：在窗体内腔自动铺设比外框宣纸微沉半度的暖宣内凹底槽（`InnerChamberWell`）与 `0.62` 墨韵浓度的底部远山云雾带，形成「外框亮宣 → 内腔微沉凹槽 → 浮起亮白金边卡片」的三级明度纵深。
3. **第三层（同批渲染的柔和接触投影层，0 额外 DrawCall）**：通过 uGUI 网格级微偏移 `Shadow` 为所有卡片（`-2.5px` 暖褐墨影）、分栏云头标与翠玉主钮（`-3px` 深翠玉影）注入原画同款手绘接触暗影，不增加任何子 GameObject、不打断 `SpriteAtlas` 合批。
4. **第四层（模块专属轻量主题插画与 `128px` 彩绘圆徽）**：人物属性页的水墨竹影立绘底卡、五行总览的 122px 宋画圆徽、轮换双主题插画等“点睛灵魂件”单独保留高精局部切片（单件仅 20~80 KB），配合 `1680×944` 母图 `layout.json` 坐标 1:1 落位。

---

## 4. 设计分析（四大技术底座改造细则）

### 4.1 底座一：`QdaoTeamWindowShell` & `QdaoWindowShellV3` 四层立体化升级
- 在 `QdaoTeamWindowShell.CreateWindow` 与 `QdaoWindowShellV3.Mount`（`TeamStyleCommon` 主路径）内：
  - 新增 `InnerChamberWell`（内缩 `22px / 30px` 的暖宣微沉内衬框，`color = rgba(242, 233, 214, 0.56)`，`raycastTarget = false`），置于宣纸肌理之上、远山与业务内容之下，自然托起前景卡片；
  - 将 `BottomMountain` 远山墨韵透明度由过淡的 `0.45` 校准至原画实测值 `0.62`；
  - 新增统一无 GC 网格接触投影助手 `AttachContactShadow(Graphic, offsetY, color)`，自动作用于 `CreateCard`、`CreateSectionHeader`、`CreateButton`、`CreateSlot` 及 `QdaoWindowShellV3.CreatePaperCard`。

### 4.2 底座二：`QdaoUguiTheme` 原画级 SDF 描边+底影六档字体材质
- 基于工程 `TextMeshPro/Mobile/Distance Field` 着色器特性（必须显式 `EnableKeyword("OUTLINE_ON")` 方可激活描边）：
  - **`QdaoKaiTitle`（`>= 34px` 顶匾浅色大字）**：`_FaceDilate = 0.082` + `OUTLINE_ON`（`_OutlineWidth = 0.082`、深墨翠 `#07281A`）+ `UNDERLAY_ON`（向下 `-0.36` 柔和玉影）；
  - **`QdaoKaiPrimary` / `QdaoKaiPrimarySmall`（翠玉主钮、选中页签、云头节标题浅色字）**：`_FaceDilate = 0.058 / 0.032` + `OUTLINE_ON`（`_OutlineWidth = 0.068 / 0.050`、深墨翠 `#07281A`）+ `UNDERLAY_ON`（向下 `-0.30 / -0.24` 玉影）；
  - **`QdaoKaiHeading`（`>= 27px` 宣纸深墨栏标题与大数值）**：`_FaceDilate = 0.074` 饱满宋楷笔锋 + `UNDERLAY_ON`（向下 `-0.18` 极柔暖褐纸面衬影 `rgba(105, 76, 38, 0.20)`）；
  - **`QdaoKaiBody` / `QdaoKaiSmall`（宣纸深墨正文与小字）**：`_FaceDilate = 0.032 / 0.012`，笔画温润清晰、绝不糊团；
- `QdaoUguiTheme.ApplyTypography` 自动剥离主楷体上的 `FontStyles.Bold` 伪粗体位（防止顶点双影拉糊），并提供 `ApplyWorldTextOutline(TMP_Text, width, color)` 统一修复大世界 3D 路牌与 NPC 气泡描边失效。

### 4.3 底座三：全游模态窗 `1920×1080`（`scale = 1.000`）整数像素清零
- 模态业务弹窗统一锁死 `1920×1080` 高度匹配基准（横屏 `1920×1080` 与 `2560×1080` 下 `localScale = 1.000`，仅窄屏/竖屏由 `QdaoMaster1to1Fit` 或 `NativeDual` 安全适配）：
  - 本轮直接将 `CitySettingsUiRoot` 与 `RewardedAdUiRoot`（激励确认弹窗独立画布）从 `2560×1080`（`0.75×` 缩图）切换至 `1920×1080` `scale = 1.000`；
  - 修复 `CoreGameplayUiRoot.IsFormalPvpVisible` 在迁入 `_masterWindowLayer`（`1920×1080`）后的可见性漏判；
  - 后续按批次将仍带 `2560` / `3966` 内部硬编码坐标的 `AttributePanel`、`EquipmentWindow`、`SkillCraftWindow`、`AppearanceUiRoot`、`CityTravelWindow` 连同 `previews/03~08` 新构图一并迁入 `1680×944`（`1920×1080` `scale = 1.000`）。

### 4.4 底座四：高倍缩小图标离线 Lanczos3 预缩与图集收口
- 对 `Assets/Resources/UI/Ugui/` 下无 Mipmap（`enableMipMap: 0`）、无九宫格切边（`spriteBorder == 0`）、实际显示在 `32~128px` 却以 `512×512 ~ 1024×1024` 原尺寸硬缩的图标与头像（`MailV1/icon-*`、`SocialV1/icon-*`、`GuildV2/pill` & `avatar-1..5`、`EquipmentV1/icon_*`、`EquipLoadoutV1/icon_*`、`SeasonEconomy/Icons/boss_avatar_*`），统一执行离线 **Lanczos3** 超采样预缩（小图标 `128×128`、头像 `256×256`）+ Alpha 脏尘清零（`alpha <= 3 -> 0`），同步更新 `.meta` 内 `spriteSheet` 矩形与 `maxTextureSize`（100% 保持原 GUID 不变），并将遗漏图标目录纳入 `UiSpriteAtlasPrebuildGenerator` 的 `UI_Icons_Items.spriteatlasv2`。

---

## 5. 步骤分析与分批执行步骤

### 第一批（本轮立即落地：全游公共底座一次性根治病根 ①②③ 共性劣化）
1. **修订本规范至 V4**，废止 V3 空壳拼表路线；
2. **升级 `QdaoTeamWindowShell` 与 `QdaoWindowShellV3`**：实装内腔微沉分区凹槽、远山墨韵校准与卡片/主次按钮/云头标零 DrawCall 柔和接触投影（全游 70+ 窗口即刻生效）；
3. **升级 `QdaoUguiTheme` 六档立体 SDF 字体材质**：激活 `OUTLINE_ON + UNDERLAY_ON` 双层描边玉影、剥离 `FontStyles.Bold` 伪粗体，修复 `QdaoWindowShellV3`、`CitySettingsUiRoot`、`GuiyuanCityNpcActor`、`ScenePortalRuntimePresenter` 的字体/描边断链；
4. **画布 `1.000` 整数锁与大图标离线 Lanczos3 预缩**：将 `CitySettingsUiRoot`、`RewardedAdUiRoot` 弹窗层切至 `1920×1080` `scale = 1.000`，修复 `CoreGameplayUiRoot.IsFormalPvpVisible`，离线 Lanczos3 预缩残余 `512~1024px` 锯齿图标并纳入 `UiSpriteAtlasPrebuildGenerator`；
5. **补齐自动化回归单测**（`UiBenchmarkQualityTests`），跑通 `tools/client_compile_check.ps1` 与 EditMode 测试全绿。

### 第二批（逐窗对照 `previews/02~11` 替换旧代码表格构图，彻底拔除重灾区表单味）
按玩家前 30 分钟打开频次逐窗重排内部构图（每改完 1 窗必交 Unity 实机 1:1 截图与 `previews/*.png` 并排叠图验收）：
1. **人物属性与加点（`AttributeUiRoot` + `AttributePanel`）**：对照 `04-attribute-panel-preview.png`（`1680×944`），迁入 `1920×1080 scale=1.000`，补齐左侧水墨竹影人物立绘卡、三色圆润血蓝道行条、2×3 六维彩绘小图标卡与右侧纹章属性加点条（同步更新 `AttributePanelDisplayTests` 几何断言）；
2. **职业技能与典籍制书（`SkillPanel` + `SkillCraftWindow`）**：对照 `03-skill-panel-preview.png`，废除 `3966×1586`（`0.44×`）缩放；
3. **灵宠培养与装备打造（`PetPanel` / `PetCultivationPanel` + `EquipmentWindow`）**：对照 `05`、`06` 预览母图，废除 `EquipmentUiArt` 的 `3966×1586` 二次缩放与 `CharacterPet/Controls` 巨图行卡；
4. **五行子屏、地图线路、NPC 对话与任务背包（`BossTrialPrepPanel` 等 + `CityTravelWindow` + `CityNpc` + `GameplayWindow`）**：对照 `02`、`07~11` 预览母图逐一完成 `1:1` 实机叠图闭环。
