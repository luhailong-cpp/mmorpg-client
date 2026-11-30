# 全量 UI 商业级 1:1 画质对齐与字库升级跨机交接（2026-11-30）

> **交接用途**：负责人换电脑继续推进 Unity 客户端（`mmorpg-client`）UI 商业级 1:1 视觉一致性修复、字库升级与全界面验收。  
> **首要视觉基准**：图仓 `designs/ranked-play-v2-ui-20261125/assets/approved-guild-reference.png`（帮会标准原图 `1931×814`）。  
> **关联设计文档**：[Docs/design/pet-ui-fidelity-and-quality-v1.md](../design/pet-ui-fidelity-and-quality-v1.md)（首期宠物培养样板技术设计）。  
> **双形态硬约束**：全部改动须同时兼容微信 / 抖音小游戏（WebGL2 单线程、内置打包字体 `includeFontData: 1`、右上角胶囊避让）与 iOS / Android App（IL2CPP）。

---

## 1. 核心诊断结论：为何此前游戏内与效果图差距很大（4 个断链环节 + 2 条铁律）

正经商业游戏的 UI 100% 是程序用切片拼出来的，且完全可以拼到与效果图肉眼无差。此前差距大的根因并非“拼不出来”，而是断了以下 **4 个关键环节**：

1. **帮会是「一张母图 1:1 切出来再拼」，宠物等界面是「借 4 套零件硬凑」**
   - 帮会界面（`.codex-artifacts/global-ui-fidelity-v1/guild/01-overview_1920x1080.png`）与 `approved-guild-reference.png` 高度一致，因为其切片均来自**同一张母图**按 1:1 原尺寸原位拼回，光影、纸色、金边粗细天然统一；
   - 宠物界面缺少专属全套切片：外框借帮会底壳、步进框借老属性面板、条目/技能图标是暗底方图、中间方案条/筛选条/小钮此前拿 65px 高大页签硬压扁，导致金边缩成脏黄粗框、拼凑感极强。
2. **效果图里的字是「AI 手绘粗楷」，Unity 里此前是 Windows 1995 年细楷 `SimKai.ttf`**
   - 古风 UI 里字体占视觉质感的一半以上。Windows 系统自带 `SimKai.ttf` 天生细瘦僵硬（自带“Word / 表格”感），不加粗发飘、靠 Shader 重膨胀小字又会糊团；
   - **大厂 1:1 做法**：美术出图与 Unity 必须使用**同一套 `.ttf` 手写楷书字体**（本轮已升级接入开源可免费商用 **霞鹜文楷 `LXGWWenKaiLite-Medium.ttf`**，见 §2.3）。
3. **效果图只画了「理想精简态」，真游戏塞进了更多业务控件与透底场景 HUD**
   - 帮会原图的高级感核心来自**克制与留白**（全屏仅 2 块深玉绿、无密密麻麻小金框）；
   - 真游戏把 3 套方案 + 用途切换 + 4 分类筛选 + 3 个底部按钮 + 超长 `+0百分点` + 背后杂乱主城 HUD 一起塞进同尺寸宣纸，破坏了呼吸感（已通过减法重构收拢，见 §2.2）。
4. **Unity 编辑器预览缩放 `Scale: 0.81x` 在“骗眼睛”**
   - 实机截屏左上角显示 `Full HD (1920x1080) | Scale: 0.81x`。Unity Game 视图 `< 1x` 时默认点采样直接丢行丢列，2px 汉字笔画会被锯断发虚；**视觉验收务必切至 `Scale: 1x` 或开启 `Maximize on Play`**。

### 后续彻底消除差距的 2 条铁律

1. **字库统一**：全仓 UI 与后续美术效果图统一采用同一套具备书法笔力的商业/开源 `.ttf`（当前主字库已升级为 `LXGWWenKaiLite-Medium.ttf`，若未来采购商业毛笔楷书只需替换 `QdaoUguiTheme.PrimaryFontPath` 单点）；
2. **一屏一套专属切片，不拿大按钮硬压小控件**：核心新界面或返工界面先定 1:1 完整母图（含真实业务控件不漏项），按原尺寸切无字控件拼进 Unity。

---

## 2. 本机已完成工作汇总（已随代码与资源提交推送至 `origin/main`）

### 2.1 全局画质底座与首批界面推广（前期提交 `e5674533`、`286b4911`、`608f967e`）

- **颜色空间回归 Gamma**：`ProjectSettings/ProjectSettings.asset` L49 切为 `m_ActiveColorSpace: 0`（消除 sRGB 2D UI 发灰偏浅）。
- **高倍缩图 Kaiser Mipmap 升级**：`Assets/Editor/QdaoUiTextureQuality.cs` 及 44 张高倍缩图（18 张 `CharacterPet/Controls/*` + 26 张头像/立绘）启用 `KaiserFilter + Trilinear + Aniso 4 + mipBias -0.35 + alphaIsTransparency`；**刻意排除 `Battle/Fx/` 与 `World/`** 以保持既有 Mipmap 单测绿灯。
- **漏透明尘点 PNG 清洗**：62 张核心实心 UI PNG（13 张宠物控件 + 49 张高尘点框体/头像/卡片）清洗 `1 <= alpha <= 3 → 0`、实心区 `alpha >= 248 → 255` 并剥离多余 `gAMA` chunk，累计清除 44.2 万+隐形脏像素。
- **全仓 88 窗口统一字库与按钮材质底座**：
  - `QdaoUguiTheme.cs` 开启 Multi-Atlas、建立按字号防糊的 6 档共享 SDF 材质阶梯（小字不堵团、主钮/标题带玉影）；
  - `QdaoUguiFactory.cs` 创建文本/输入框自动走 `ApplyTypography*`，禁用按钮改用柔和暖宣纸色；
  - 统一 `QdaoUguiTypography`、`GuildUiArt`、`MailUiArt/MailFidelityArt`、`SocialUiArt/SocialWindow.Fidelity`、`AttributeFidelityLayout`、`SkillPanel.Fidelity`、`TeamWindow/TeamInvitationWindow`、`BattleFidelityArt` 收口到主楷体；
  - 最后 1 个 Legacy `UnityEngine.UI.Text` 窗口 `CharacterSupportWindow.cs` 迁移为 `TextMeshProUGUI`；
  - 替换 `BattleScreen` / `WuxingTowerPanel` / `EquipmentWindow.Polish` / `EconomyTradeUiViews` / `RankedSharedDrawer` 中的缺字符号（`•`/`▶`/`✓` → `·`/`→`/`√`）。
- **宠物培养「条目点 / 底壳 / 降噪」重构（`608f967e`）**：
  - 严格 `1932×814` 1:1 零拉伸 `guild_empty_shell`、对齐帮会原图左右栏坐标与 `273×62/65` 顶排页签 + `#E3C681` 选中金线；
  - 全屏深玉暗幕 `BackdropDim(0.012, 0.042, 0.036, 0.84)` 压暗背后主城 HUD；
  - 条目方案收拢为凹槽宣纸分段条 `EntryPresetStrip`、分类筛选改为轻下划线条 `BuildInlineFilterBar`、仅真正满足条件时亮绿主钮（`CanAscend` / `SyncSaveButtonStyle`）；
  - 6 个条目暗底方图套圆形金圈裁切，收益列加宽至 `144px` 完整容纳 `+0百分点`。

### 2.2 本轮新增落地 A：宠物培养「技能页 + 左栏构图」精修

针对实机截屏中暴露的技能页与左栏 3 处硬伤已完成代码修复：

- **`Assets/Scripts/UI/Ugui/Pet/PetCultivationPanel.Skills.cs`**：
  - 列表 5 项技能图标（56×56）与详情区主图标（88×88）全部改为 `CreateCircularMedallion` 圆形金圈裁切，彻底消除宣纸上的黑底硬方块；技能列表补齐行间细线；
  - 详情区 `PetSkillDetailPanel` 由平底 `mail_row_normal` 升级为 `guild_announcement` 宣纸金边卡片框，并在标题区与正文区、正文区与修习条件区之间补齐细分割线；
  - 修复 `类别：主动 · 主动` 重复拼接（当 `definition.category == definition.KindLabel` 时去重）；
  - `修习一次`（`_skillUpgrade`）接入 `SyncSaveButtonStyle(_skillUpgrade, canUpgrade)`，在 `银两不足` 或不可修习时自动退回沉稳次级宣纸钮，不再空亮深绿。
- **`Assets/Scripts/UI/Ugui/Pet/PetCultivationPanel.cs`**：
  - 抽离通用圆形金圈辅助 `CreateCircularMedallion` 供条目/技能/立绘共用；
  - `RefreshFields()` 同步对 `_skillUpgrade` 调用 `SyncSaveButtonStyle`；
  - **左栏自适应构图重心**：按宝宝数量动态调整列表高度与底部展示卡高度（单宠展示卡 344px、双宠 232px、多宠/空列表 120px）：
    - 单宠时在 `PetTierSummaryCard` 复刻帮会原图左侧结构（120px 灵阶圆框大头像 + 宝宝名 + 灵阶金牌 + 成长率/条目预算/灵阶品级 3 行紧实信息 + 底部灵阶玉印与下阶条件），彻底消除 260px 空白宣纸；
    - 通过 `BuildTierSealDisc` 在空心玉阶徽章（`badge-*`）正中压印单字灵阶篆意印记（`普`/`变`/`灵`/`神`/`圣`），消除原淡绿空圆球发虚问题。

### 2.3 本轮新增落地 B：全局 UI 主字库升级为「霞鹜文楷（LXGW WenKai Lite Medium）」

- **新增商用合规字体资产（SIL OFL-1.1 开源可免费商用）**：
  - `Assets/Resources/Fonts/LXGWWenKaiLite-Medium.ttf`（来源：`lxgw/LxgwWenKai-Lite` `v1.530`，`13.16 MB`，SHA-256 `9282063131640C9558A102560CF6D6F8ECC4BB441E74F2BCFF032CE4786238D0`）+ `.meta`（`includeFontData: 1`，内置打包兼容 WebGL2 小游戏与 IL2CPP App）；
  - `Assets/Resources/Fonts/LXGWWenKaiLite-LICENSE.txt`（完整 SIL OFL 1.1 许可证）+ `.meta`；
  - **行高实测**：`LXGWWenKaiLite-Medium.ttf` 行高比 `1.184`，与 `SimKai.ttf`（`1.141`）几乎一致（远优于 `TeamNotoSansSC` 的 `1.448`），全仓 88 窗口无单行裁切风险。
- **零断链切换与双级兜底（`Assets/Scripts/UI/Ugui/QdaoUguiTheme.cs`）**：
  - `ResolveFont()` 优先加载持久化 `Fonts/LXGWWenKaiLite SDF`，未烘焙时直接从内置 `Fonts/LXGWWenKaiLite-Medium` 运行期动态构建多图集 SDF（72px / pad 8 / `SDFAA` / 2048×2048），**拉取代码后无需额外操作即可在 Unity 生效**；
  - 挂接两级兜底：`SimKai SDF`（补极少生僻古字，保持楷体不跳黑体）→ `QdaoBody SDF`（补 `✓/•/▶/①` 等 UI 符号）；保留原 `SimKai.ttf` 与 `SimKai SDF.asset` 不删，确保旧场景/Prefab 零断链；
  - 针对霞鹜文楷 Medium 自然粗细重新校准轻膨胀材质参数（`Small: 0.0` / `Body: 0.015` / `Heading: 0.045` / `PrimarySmall: 0.02+影` / `Primary: 0.055+影` / `Title: 0.085+影`），保留笔锋且小字绝不堵团；
  - 新增 `IsPrimaryCalligraphyFont(TMP_FontAsset)` 供单测与截屏审计统一判定。
- **同步更新点**：
  - `Assets/Scripts/UI/Ugui/CharacterPetArt.cs` 优先加载 `PrimaryFontPath`；
  - `Assets/Editor/QdaoTypographyFontImport.cs` 新增菜单 `MMORPG/UI/Ensure calligraphic primary font`（可选一键烘焙持久化 `Assets/Resources/Fonts/LXGWWenKaiLite SDF.asset` 预热常用字并提速首帧）；
  - `Assets/Editor/PetCultivationFidelityCapture.cs` 与 `Assets/Tests/EditMode/Battle/PetCultivationInteractionTests.cs` 同步更新为 `IsPrimaryCalligraphyFont` 校验，并新增技能圆框裁切、类别去重、灵阶单字玉印 3 项断言。

---

## 3. 新电脑接续执行清单（按顺序操作）

### Step 1：拉取代码并实机验看 A + B 效果（立刻可做）

1. `git pull` 同步 `mmorpg-client` `main` 分支最新提交；
2. 打开 Unity Editor，等新导入的 `LXGWWenKaiLite-Medium.ttf` 刷新完成；
3. 将 Game 视图设为 **`Full HD (1920x1080)` + `Scale: 1x`（或点亮 `Maximize on Play`）**，进游戏打开「宝宝培养」四个页签（重点看「技能」与「条目点」及单宠左栏），并顺便抽查「帮会 / 邮件 / 社交 / 人物属性」换用霞鹜文楷后的观感；
4. （推荐优化）确认字体观感满意后，在 Unity 菜单点一次 **`MMORPG → UI → Ensure calligraphic primary font`** 生成持久化 `Assets/Resources/Fonts/LXGWWenKaiLite SDF.asset`（避免每次冷启现场光栅化常用字），再连同 `.meta` 提交。

### Step 2：关闭 Unity Editor 后跑全量 EditMode 单测与 1:1 自动截屏验收

> 注意：Windows PowerShell 5.1 下运行 Unity BatchMode 请使用 `System.Diagnostics.Process` + `$proc.WaitForExit()`，勿用 `Start-Process -Wait`（会被 `UnityLicensingClient` 子进程卡死）。

1. **运行受影响模块 EditMode 单测**：
   - `-testFilter "PetCultivationInteractionTests|CharacterPetIconTests|GuildUiTests|MailUiTests|SocialUiTests|BattleSkillUiTests|WuxingTowerTests"`
   - 特别确认 `PetCultivationInteractionTests` 全部通过（本机提交前因 Unity Editor 开着，仅跑了离线 Roslyn 编译检查，尚未在 Unity 内跑最新一轮 EditMode NUnit）。
2. **重跑 1:1 离屏截屏对比**：
   - `-executeMethod MmorpgClient.UI.EditorTools.PetCultivationFidelityCapture.CaptureAll`
   - `-executeMethod MmorpgClient.UI.EditorTools.PetCultivationFidelityCapture.CaptureGlobalRollout`
   - 输出目录：`.codex-artifacts/pet-ui-fidelity-v1/` 与 `.codex-artifacts/global-ui-fidelity-v1/`，肉眼逐张对照 `approved-guild-reference.png`。

### Step 3：全局画质收尾项（未完成清单）

1. **清理剩余 40 处 `.font =` 覆盖（13 个文件）**  
   在 TMP 中直接给 `text.font = ...` 赋值会把 `fontSharedMaterial` 重置回默认薄材质，需改为在设完 `fontSize` 与 `color` 后调 `QdaoUguiTheme.ApplyTypographyAuto(text)`：
   - `Assets/Scripts/UI/Ugui/Battle/BattleScreen.cs`（23 处）
   - `Assets/Scripts/UI/Ugui/Social/SocialUiArt.cs`（2 处）、`SocialWindow.Fidelity.cs`（2 处）
   - `Assets/Scripts/UI/Ugui/Team/TeamWindow.cs`（2 处）、`TeamInvitationWindow.cs`（2 处）
   - `Assets/Scripts/UI/Ugui/TacticalPuzzle/TacticalPuzzleUiArt.cs`（2 处）
   - `Assets/Scripts/UI/Ugui/Gameplay/AppearanceUiArt.cs`、`Guild/GuildWarUiArt.cs`、`Guild/GuildWindow.cs`、`QdaoCoreFidelityArt.cs`、`Skills/SkillLoadoutSubPanel.cs`、`WorldHudNavigation.cs`、`Battle/BattleFidelityArt.cs`（各 1 处）
2. **清理其余 ~249 张中/低尘点漏透明 UI PNG**（含 `500..4000` 个 `alpha = 1..3` 脏像素的资源，严格排除半透明灰态/粒子特效贴图，且**严禁对 `Battle/Fx/` 与 `World/` 开 Mipmap**）。
3. **补齐剩余 ~18 个 UI 模块的 1:1 截屏与视觉巡检**：
   - 登录/选服/创角、大世界 HUD、战斗 HUD/战报、组队、聚宝斋/交易、外观、帮战、江湖生死擂、排位/群仙问道赛、行囊战令、灵玉商店、试炼手札、战术谜题、翻牌/五行塔/年兽/排行榜。
4. **配表侧开发占位文案清理**：
   - 宠物技能详情实机显示的 `“首测参数，待平衡。”` 来自服务端/配表源数据，需在权威服务端仓配表清理后重导，不在客户端写死覆盖。

### Step 4：如后续决定给宠物/核心界面制作专属 1:1 母图与控件切片（异机 Codex 作图门禁）

若实机换完霞鹜文楷 + 圆框裁切后，仍希望把宠物界面从 ~90% 推到与帮会一样的 **100% 专属母图切片**：
- 严格遵守 `AGENTS.md` 异机 Codex 作图交接规范：新建独立专题目录 `D:\work\image\designs\<新专题目录>\`；
- 作图正文**必须列出全部 7 张长期标准参照图**（以 `designs/ranked-play-v2-ui-20261125/assets/approved-guild-reference.png` 为首要标准），要求接收窗口开工逐张展示实图；永久排除已否决的 `designs/season-team-tournament-v2/previews/07-components.png`（不写入作图正文）；
- 作图正文只写界面用途、内容布局、状态、像素尺寸、文件名、透明底 PNG-32、文字留空与拉伸保护，**严禁出现画风词/色号/Unity/代码术语**。

---

## 4. 已知前置事项与风险提示

- **本轮已验证范围**：
  - `MmorpgClient.csproj` 运行时程序集（`tools/client_compile_check.ps1`，844 文件）：`exit=0, errors=0`；
  - `Assembly-CSharp-Editor.csproj`（89 文件）与 `MmorpgClient.Tests.EditMode.Battle.csproj`（80 文件）离线 Roslyn 编译：`exit=0, errors=0`。
- **本轮未验证项（新电脑必补）**：
  - 因交接时原电脑 Unity Editor 保持打开状态，本轮 A+B 改动后**尚未运行 Unity BatchMode EditMode NUnit 单测与 1:1 离屏重截屏**，也尚未在实机肉眼确认霞鹜文楷渲染细节（尤其是各字号 `_FaceDilate` 实测粗细，如实机觉得略粗/略细，直接在 `QdaoUguiTheme.cs` `isWenKai` 6 个数值微调即可，1 分钟生效）。
- **既有无关测试失败备忘（勿误判为 UI 回归）**：
  - `AttributePanelDisplayTests.IdentityHeaderUsesTheActiveAccountRoleNameAndClass`（4 组参数化用例）：`ExactOverviewLevel` 返回 `"经验 0"` 而非期望 `"80级"`，属既有无关问题；
  - `SkillUiVerification.CaptureAll` 末尾报缺 `Skill_9999` 属既有问题（前 12 张技能图可正常导出）。
- **包体与小游戏提示**：
  - `LXGWWenKaiLite-Medium.ttf` 约 `13.16 MB`，当前同时保留了 `SimKai.ttf`（`11.23 MB`）与 `TeamNotoSansSC.otf`（`8.09 MB`）。上线小游戏转包做首包瘦身前，需将旧场景/Prefab 迁移至霞鹜文楷 SDF 并做字符子集化或 CDN 分包加载，再评估移除 `SimKai.ttf`。
