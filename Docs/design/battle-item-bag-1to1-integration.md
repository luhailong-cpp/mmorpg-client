# 战斗道具背包 1:1 客户端接入设计方案

> **日期**：2026-12-25  
> **涉及仓库**：`mmorpg-client`、`xuanming-server-mmo-cpp`（`UiText_Ui.xlsx` 双语文案同步）、图仓 `designs/battle-item-bag-v2/`（Azure `image/main` 提交 `e1422b4636b9533d578cad303accf293a79c242b`，OpenAI API Key 直出 `gpt-image-2.6-sunburst / max`，承接 `v1` `8962993c` 全面升级至 `team-ui-v2` V4 标准）  
> **双形态适配**：独立 `1920×1080` 窗口画布（横屏 `2560×1080` / `1920×1080` 严格 `scale = 1.000` 整数 1:1 显示，杜绝 `2560` HUD `0.75×` 缩图发虚）+ 竖屏（`1080×1920` 安全等比缩放零裁切），兼容抖音/微信小游戏（WebGL2 单线程、内置字库）与 iOS/Android App（零 Hover 依赖）  
> **V4 Atlas/Icon 原画精装状态（2026-12-25 已完成）**：已按 [ui-team-style-unified-atlas-architecture.md](ui-team-style-unified-atlas-architecture.md#7-增量新增窗口-atlasicon-收口交接清单跨窗口同步) §7.1 与 [all-windows-fidelity-upgrade-v3.md](all-windows-fidelity-upgrade-v3.md) 完成 V4 原画级精装升级——`BattleItemBagPanel.cs` 依托 `QdaoTeamWindowShell.CreateWindow(...)` 四层立体窗壳 + `UI_Common_TeamStyle` / `WorldHudV3` 共享图集拼装，并以 OpenAI API Key 直出的 `master_battle_item_bag_v2.png`（`1680×944`）与 `master_battle_elixir_icons_v2.png`（`1536×1024` 纯透明）离线 Lanczos3 预缩更新 `Icons/` 下 8 枚 `128×128` 零脏尘切片（6 枚宋画丹药保持原 `.meta` GUID + `icon_detail_pedestal` 圆玉祥云丹托 + `icon_detail_cloud_motif` 祥云暗纹），统一由 `UiSpriteAtlasPrebuildGenerator` 打入 `UI_Icons_Items.spriteatlasv2`。

---

## 一、需求分析

1. **现状问题**：战斗中点击命令环「道具」按钮，弹出的是早期临时占位框「使用道具：战斗道具列表暂未接入，请输入道具表ID:」，且 `BattleScreen.IsTargetable` 对 `PendingKind.Item` 传入 `targetTeam = null`，导致进入战场点选时会误高亮敌方单位。
2. **目标行为**：
   - 将战斗内「道具」入口正式升级为**战斗可用道具背包**：仅展示服务端通过 `BattleStateS2C.SelfItems` 权威下发且 `ItemTable.BattleUsable != 0 && (BattleHealHp > 0 || BattleHealMp > 0)` 的本场可用道具及其实时余量；
   - 支持按 `全部 / 回血 / 回蓝 / 双补` 4 页签筛选，12+ 格可滚动背包网格；
   - 明确支持**对友方角色与友方灵宠（包含自己、队友角色、自己与队友灵宠）使用**：右侧同列展示友方存活单位头像、角色/灵宠/队友身份胶囊与实时气血/法力进度条；
   - 提供双操作路径：**「确认使用」**（在背包内直接对选中的友方角色或灵宠提交 `BATTLE_ACTION_ITEM`）与 **「战场点选」**（收起背包进入战场点选态，仅高亮友方存活角色与灵宠，点「返回列表」可无损回到道具背包）。

---

## 二、设计分析与架构分层

1. **纯 C# 推导模型（`Assets/Scripts/UI/Ugui/Battle/BattleItemBagModel.cs`）**：
   - 零 `UnityEngine` 依赖，可直接离线单测；
   - `BuildUsableItems(...)` 严格按服务端 `TurnBattleEngine::CheckItemUse` 同口径筛选 `BattleUsable != 0 && (BattleHealHp > 0 || BattleHealMp > 0)`、`Count > 0`（全程 `ulong` 不窄化），按 `ItemTableId` 合并升序；
   - `BuildAllyTargets(...)` 严格过滤 `TeamIndex == myTeam && !IsDead && !Fled`，排序固定为「本人角色 → 本人灵宠 → 队友角色 → 队友灵宠」；
   - 表行严格按 `ItemTableManager.Instance.FindById` 现查现用，绝不缓存行引用；当现有 `Item.xlsx` 中 `id=10/11` 尚未补填 `name`/`description`/`icon_key` 时，优雅兜底到本地化道家丹药名称、说明与同源 128×128 透明丹药图标（且不改动 `Item.xlsx`，避免破坏现有战斗表指纹 `BattleTableFingerprint`）。
2. **1:1 同源表现层（`Assets/Scripts/UI/Ugui/Battle/BattleItemBagPanel.cs`）**：
   - 资源目录：`Assets/Resources/UI/Ugui/Battle/ItemBag/`（31 张同源无损 Sprite + `layout.json` + 完整 `.meta`）；
   - 由 `QdaoMaster1to1.TryGetLayoutRect` 读取 `layout.json` 整数像素坐标 1:1 装配，挂载 `QdaoMaster1to1Fit` 缩放护栏；
   - 全部文本统一经 `UiTextIds`（`UI_BATTLE_0542..0575` 中英双语）与 `QdaoMaster1to1.CreateStyledText` / `QdaoUguiTheme.ApplyTypography` 渲染，零中文硬编码、零 `.font =` 材质覆盖。
3. **协调接入层（`BattleScreen.cs`、`BattleFidelityArt.cs`）**：
   - 移除旧占坑 `ItemPanel` / `ItemInput` 与 `BattleFidelityArt.ApplyHud` 中的 `"ItemPanel"`；
   - 在 `BattleFidelityArt.ApplyHud(_hudRoot)` 之后实例化 `BattleItemBagPanel`，杜绝通用 HUD 换皮覆盖；
   - 修复 `BattleScreen.IsTargetable`：`_pending == PendingKind.Item` 强制使用 `BattleItemBagModel.TargetTeamAlly`（`"ally"`）；
   - 在 `ApplyState` 中实时同步可见背包、`PlayTurn` 统计本局本人 `BattleEventItem` 次数展示 PVP 余次（`kMaxItemUsesPerBattlePvp = 5`）、`OnCancelActionClicked` 取消战场点选自动回开道具背包、`ApplyOrientationLayout` 联动横竖屏适配。

---

## 三、思想分析

- **快慢兼顾的战斗用药体验**：老玩家在背包内选中丹药和目标角色/灵宠一步点「确认使用」直接出手，减少一次战场切屏；习惯看战场站位的玩家点「战场点选」直切战场且仅高亮友方角色与灵宠，点「返回列表」即可回到背包重选。
- **双端一致与零破坏接入**：不改服务端战斗协议、不改 `Item.xlsx`（零 `BattleTableFingerprint` 漂移），服务端已有的 `BattleStateS2C.self_items` 与 `BATTLE_ACTION_ITEM` 零改动即刻跑通。

---

## 四、漏洞分析与边界防护

| 潜在风险 | 防护设计 |
|---|---|
| 战场点选道具时误高亮敌方或阵亡/逃跑单位 | `BattleScreen.IsTargetable` 对 `PendingKind.Item` 强制 `"ally"`，与服务端 `CheckItemUse` 完全一致 |
| 64 位道具堆叠数 `BattleItemEntry.Count` 窄化溢出 | `BattleItemViewEntry.Count` 全程使用 `ulong` |
| 宝宝回合误开道具背包 | `BattleCommand.Item` 仍先校验 `ActorType == BattleActorTypePet` 拦截并提示 |
| `Item.xlsx` 中 `id=10/11` 当前名称/图标为空导致空白 | `BattleItemBagModel` 优先读表行非空字段，空字段自动按回血/回蓝/双补回落双语 `UiTextIds` 与同源 `Icons/icon_item_*.png` |
| 回合结算或重连补拉导致背包内数量/血量过期 | `ApplyState` 中调用 `_itemBagPanel.RefreshIfVisible(...)` 实时刷新；新开局 `OpenInternal` 清零本局 PVP 已用计数 |
| `BattleFidelityArt.ApplyHud` 覆盖 1:1 切图与字色 | 从 `ApplyHud` 移除 `"ItemPanel"`，并在 `ApplyHud` 之后构造 `BattleItemBagPanel` |

---

## 五、步骤分析与验证证据

1. 图仓 `designs/battle-item-bag-v1/` 交付母图、31 张同源切片与 6 枚 128×128 透明丹药图标、`layout.json` 与离线真字体 QA 图，已推送至 Azure `image/main`（`8962993c085fd9e3a677f1ba91c4ba73d7198e38`）；
2. 导入全部 31 张 Sprite + `layout.json` + `.meta` 至 `Assets/Resources/UI/Ugui/Battle/ItemBag/`；
3. 服务端 `tools/scripts/battle_item_bag_text_xlsx_patch.py` 追加 `UiText_Ui.xlsx` `UI_BATTLE_0542..0575`（`405464..405497`）并执行官方导表与 `tools/sync_tables.ps1`（84 张玩法表 0 改动，双语包全量同步）；
4. 实现 `BattleItemBagModel.cs`、`BattleItemBagPanel.cs`，接入 `BattleScreen.cs`、`BattleFidelityArt.cs`，新增 `BattleItemBagTests.cs`；
5. 运行 `tools/client_compile_check.ps1`（Editor + WebGL 均 0 Error）、`tools/run_localization_tests.ps1`（本次改动 0 违规）、全部 84 个 Battle EditMode 测试文件 0 Error 编译与 35/35 纯 C# 战斗单测全绿。
