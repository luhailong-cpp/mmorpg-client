# 全仓高频 UI 大窗 1:1 精装统一与防重叠改造方案（V3）

> **日期**：2026-12-01  
> **适用范围**：`mmorpg-client` 全仓 17 个仍在使用通用空框（`window_frame` / `main_frame` / `TeamV2/main_frame`）或红云溢字条的高频窗口 + 战斗叠加层防重叠排查  
> **图仓专题目录**：`designs/ui-windows-v3-20261201/`（客户端导入 `Assets/Resources/UI/Ugui/WindowShellsV3/`）  
> **前置规范**：[AGENTS.md](../../AGENTS.md)、[ui-1to1-same-source-slicing-pipeline.md](ui-1to1-same-source-slicing-pipeline.md)、[main-city-hud-redesign-v3.md](main-city-hud-redesign-v3.md)

---

## 1. 需求分析

主城 HUD V3 与《五行奇谈 · 玩法总览》精装窗落地后，全仓审计发现仍有 17 个高频窗口停留在“四角光秃白板空框 + 拼接扁牌匾 + 局部红云条压字”状态，视觉品质与帮会首要标准（`approved-guild-reference.png`）及新主城 HUD 割裂明显。本轮目标：一次性补齐这 17 个窗口的 1:1 无字精装宣纸母壳与同源按钮/卡片皮肤，统一居中翠玉太极顶匾与右上朱砂圆关闭钮，杜绝任何重叠、溢框与非等比拉伸。

## 2. 漏洞与根因分析

1. **`FestivalBeastMainPanel` 与 `TournamentWindow` 借用 `MailV1/window_frame.png` 光秃白板**，缺失顶部太极匾、福灯笼、关闭圆扣与淡墨远山。
2. **`SpiritShopWindow`（灵石百宝阁）与 `TravelPassWindow`（青云游历手记）** 使用光秃 `window_frame` + 左偏扁牌匾，且右上按钮与关闭钮风格不统一。
3. **`CoreLoopUiArt.Frame`** 驱动全部 7 个核心玩法大窗（首领试炼/人宠会武/首季轮换/赛季印/五行幻境/道友切磋坊/首测预览），当前用 9-slice 拉伸旧框且内部条仍调用会压字的 `CoreLoopV1/hud-strip`。
4. **`RankWindow`、`BattleScriptWindow`、`TacticalPuzzleWindow`、`FriendRequestsWindow`、`CharacterSupportWindow`** 沿用旧 `TeamV2/main_frame` 或白板框，缺乏统一视觉语言。

## 3. 思想与设计分析

- **严格按窗口原生纵横比产出 4 套 1:1 专属无字空壳**（全部经 `gpt-image-2.6-sunburst` / `max` / `transparent` 生成，附入帮会与生死擂标准图，再精确裁净透明边并自动测量顶部翠玉匾内区、右上朱砂圆扣圆心与宣纸安全矩形写入 `layout.json`）：
  1. `core_wide_shell.png`（宽幅 ~2.25:1 → `2200×972`，服务 `CoreLoop` 全部 7 窗）；
  2. `shop_treasure_shell.png`（宽幅 ~1.96:1 → `1860×940/960`，服务 `SpiritShopWindow` 与 `TravelPassWindow`）；
  3. `festival_spring_shell.png`（宽幅 ~1.95:1 → `1760×900`，服务 `FestivalBeastMainPanel` 与 `FestivalBeastRulesDialog`）；
  4. `arena_scroll_shell.png`（标准 ~1.80:1 → `1640×900/924` 与 `1800×890`，服务 `TournamentWindow`、`TacticalPuzzleWindow`、`RankWindow`、`BattleScriptWindow`、`FriendRequestsWindow`、`CharacterSupportWindow`）。
- **零丢业务、零破单测**：完整保留全部既有按钮名（`CloseButtonName` / `RefreshButtonName` / `RankRefresh` 等）、回调、双余额隔离口径、反“上班打卡”与合规门禁。

## 4. 步骤分析与执行步骤

1. 并行调用 `gpt-image-2.6-sunburst (max)` 生成 4 套 1:1 透明底无字精装宣纸母壳并落盘 `.generation.json`；
2. Python 脚本自动透明精裁、清洗尘点、测量每个母壳的精确标题匾/关闭圆扣/安全内腔坐标导出 `layout.json` 并同步 Unity `Assets/Resources/UI/Ugui/WindowShellsV3/` 与 `.meta`；
3. 按批次升级 `CoreLoopUiArt`（一键赋能 7 窗）、`SpiritShopWindow`、`TravelPassWindow`、`FestivalBeastMainPanel` / `FestivalBeastRulesDialog`、`TournamentWindow`、`TacticalPuzzleWindow`、`RankWindow`、`BattleScriptWindow`、`FriendRequestsWindow` 与 `CharacterSupportWindow`；
4. 审计战斗屏与全部叠加层防重叠约束；
5. 运行 `tools/client_compile_check.ps1`、相关 EditMode 回归测试与 Unity 7 URP 17.7 批量实机截屏逐张肉眼终验。
