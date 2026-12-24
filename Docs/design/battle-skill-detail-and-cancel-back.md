# 战斗内取消施法返回上一层与技能详细介绍卡设计方案

> **日期**：2026-12-23  
> **涉及仓库**：`mmorpg-client`（逻辑与 1:1 美术装配）、图仓专题 `designs/battle-skill-detail-v1/`  
> **双形态适配**：横屏（`2560×1080` Expand）+ 竖屏（`1080×1920`），兼容抖音/微信小游戏（WebGL2 单线程、零系统字体、胶囊避让）与 iOS/Android App（零鼠标悬停依赖）

---

## 一、需求分析

1. **取消施法应返回上一层**：
   - 现状问题：玩家点击命令环「法术」打开技能列表（Layer 1）→ 点击技能进入选目标态（Layer 2）→ 点击底部「取消」时，直接调用 `ExitTargetMode()` 退回命令环（Layer 0），若只是想换一招必须重新点「法术」。
   - 目标行为：选目标态主动点击「返回列表 / 取消」时，按当前待施放动作来源精确回退一层：
     - 施法（`PendingKind.Skill`）→ 退回技能选择列表（`_skillPanel`），并保留刚查看的技能详情卡停靠在列表旁；
     - 道具（`PendingKind.Item`）→ 退回道具面板（`_itemPanel`）；
     - 普攻 / 捕捉 / 召回灵宠 → 退回命令环（无中间子面板）。
   - 系统级硬退出（提交行动、相位切换、人物阵亡/逃跑/切换宠物、切换命令环其他命令）仍走 `ExitTargetMode()` 彻底清场，不误弹窗。
2. **点击技能应展示完整技能详细介绍**：
   - 现状问题：技能列表里的技能卡只显示一行短摘要（如 `主动 · 敌方 · 3%法力`），无技能正文描述、无冷却/目标数/副目标策略；且冷却中/法力不足/被禁用技能按钮 `interactable = false` 根本无法点击查看，被动行也不可点击。
   - 目标行为：
     - 点击可施放主动技能：立即进入选目标态（保持 25 秒回合倒计时下的高操作效率，不增加多余确认步数），同时在安全区域展开同源 1:1「技能详情」浮卡，展示完整介绍、法力消耗（含按最大法力估算的实耗）、冷却与剩余冷却、目标范围与数量、副目标策略、特判说明及「返回列表」直达按钮；
     - 点击冷却/缺蓝/被封/禁用主动技能或被动/追击/开场技能：不离开技能列表，直接在列表旁展示同一张「技能详情」浮卡及服务端禁用原因。
3. **技能详细介绍卡视觉规格**：
   - 使用统一两级生图脚本请求 `gpt-image-2.6-sunburst` / `max` / `transparent` 生成 `1536×896` 原生透明母图，并按同源 1:1 切图流水线产出 `768×448` 客户端资源与 `layout.json`。

---

## 二、设计分析与架构分层

严格遵循客户端 SRP 三层解耦与小游戏/App 双形态规范：

1. **纯 C# 推导层（`Assets/Scripts/UI/Ugui/Battle/BattleSkillPanelLogic.cs`）**：
   - 新增 `BattleCancelActionOrigin` / `BattleCancelReturnLayer` 与 `ResolveCancelReturnLayer(...)`，纯枚举映射，零 `UnityEngine` 依赖；
   - 新增不可变快照 `BattleSkillDetailSnapshot` 与 `BuildSkillDetail(...)`，将权威 `BattleActorState`、`SkillDefinition`、`SkillTable`、服务端 `skill_block_reasons` / `skill_cooldown_rounds` 投影为完整展示文本（全部通过 `UiText.Get/Format`，零中文硬编码字面量，天然支持中英切换）。
2. **1:1 独立表现组件（`Assets/Scripts/UI/Ugui/Battle/BattleSkillDetailCard.cs`）**：
   - 资源目录：`Assets/Resources/UI/Ugui/Battle/SkillDetail/`（10 张同源切片 + `layout.json`）；
   - 由 `QdaoMaster1to1.TryGetLayoutRect` 读取 `layout.json` 左上角坐标驱动布局，文字统一走 `QdaoUguiTheme.ApplyTypography`（0 处 `.font =` 覆盖）；
   - 在 `BattleScreen` 中于 `BattleFidelityArt.ApplyHud(_hudRoot)` **之后**构造，避免通用 HUD 换皮覆盖同源 1:1 贴图。
3. **协调接入层（`Assets/Scripts/UI/Ugui/Battle/BattleScreen.cs`、`BattlePortraitProfile.cs`）**：
   - 将 `_cancelButton` 绑定至 `OnCancelActionClicked()`，并将按钮文案按来源切换为「返回列表」（技能/道具）或「取消」（普攻/捕捉/召回）；
   - 不可施放技能按钮保持可点击（视觉置灰/标色提示不可放），被动行加 `Button`，点击均打开 `BattleSkillDetailCard`；
   - 完整接入 `ApplyOrientationLayout`（横竖屏自动换位与安全区偏移）、`CloseSubPanels`、`OnSummonButtonClicked`、`EnsureSkillCatalog` 异步回包刷新及临时断线自动收起/恢复。

---

## 三、思想分析

- **快慢兼顾的回合制交互哲学**：回合制战斗存在 25 秒行动倒计时。点击可施放技能一步进入选目标态并同步呈现详情卡，熟练玩家零额外点击成本；新手或需要细看效果的玩家既能当场阅读详情，又能一键「返回列表」无损换招；冷却/禁用/被动技能也能随时点看，彻底消除“灰了不知道为什么灰、也不知道技能干嘛用”的盲区。
- **不自裁决施放资格**：是否可施放仍 100% 采信服务端 `BattleActorState.skill_block_reasons`，客户端仅做展示投影，杜绝双端口径分叉。
- **同源 1:1 零走样**：所有卡片底壳、胶囊、参数槽、滚动条与按钮均直接由同一张 `master_battle_skill_detail.png` 确定性剥离（静态装饰区 `static_lock_diff_max == 0`，0 隐形透明尘），经精确 2:1 Lanczos3 预缩至 `768×448` 后 1:1 装配。

---

## 四、漏洞分析与边界防护

| 潜在风险 | 防护设计 |
|---|---|
| `CancelAction` 误在回合结算/人物阵亡/断线时把技能列表弹出来 | `OnCancelActionClicked()` 先调用 `ExitTargetMode()` 清状态，再严格校验 `CanAct()` 才重开上一层面板 |
| 临时战斗直连抖动时详情卡残留可交互 | `RefreshTargetSelection()` 监听 `IsChannelReady()`，断线暂隐并置 `_skillDetailSuspendedByChannel`，重连就绪且未手动关闭时自动恢复 |
| `BattleFidelityArt.ApplyHud` 误改技能详情卡同源按钮/字色 | `BattleSkillDetailCard` 在 `BattleFidelityArt.ApplyHud(_hudRoot)` 之后构造，且不进入 `ApplyHud` 遍历 |
| 不可施放技能保持 `interactable=true` 可能导致玩家误以为能放 | 图标置灰、底板柔和降明、冷却标琥珀/禁用标朱红，点击时在底部提示并展示状态胶囊明确的禁用原因，绝不进入选目标态或发送行动 |
| 横屏或竖屏遮挡敌我阵位、确认/取消条或命令环 | 按技能目标阵营（`BattleSkillPanelLogic.ResolveTargetSide`）动态停靠至非目标侧：横屏敌方目标停靠右中 `(1284, 472, 768, 448)`（敌方 10 槽+宠物位全在左半，同时让开命令环/角色卡/化劲防御/底栏）、友方/自身目标停靠左中 `(280, 412, 768, 448)`（我方 10 槽+宠物位全在右半，同时让开投降/召唤/标点条/底栏）、未知双侧目标选目标态隐藏大卡；竖屏敌方目标停靠下半 `(156, 880, 768, 448)`（敌方下方）、友方/自身目标停靠上半 `(156, 236, 768, 448)`（我方上方），并由 `BattleSkillPanelLogicTests` 解析真实 `BattleFormationLayout.asset` 对全部 20 槽+10 宠物位做零重叠回归校验 |
| 中文硬编码破坏多语言守卫 `PlayerTextLiteralTests` | 全部文案通过既有 `UiTextIds` 读取，`run_localization_tests.ps1` 零违规 |

---

## 五、步骤分析与执行记录

1. **生成同源母图（`designs/battle-skill-detail-v1/master_battle_skill_detail.png`）**：
   - 通道：本机两级生图脚本 `Invoke-ImageApi.ps1` 自动轮换（OpenAI API Key 3 槽均 429/401 不可用 → 自动由本地已登录 Codex `local_codex_cli` 接管），请求 `gpt-image-2.6-sunburst` / `max` / `transparent` / `1536×896`，传入 3 张已确认标准参照原图；
   - 母图 SHA-256：`8e329d57b2a70d2b2c9c019e4c11ddc3fe086116d09d54a037e6b9af181adbbc`。
2. **同源 1:1 切图与离线 QA**：
   - 运行 `designs/battle-skill-detail-v1/slice_battle_skill_detail.py`，断言 `static_lock_diff_max == 0`、0 透明脏尘，完成 `qa/qa_composite.png` 与 `qa/slices_contact_sheet.png` 目视复核，并导入 `Assets/Resources/UI/Ugui/Battle/SkillDetail/`（10 张切片 + `layout.json` + 完整 `.meta`）。
3. **纯 C# 模型与客户端装配**：
   - 扩展 `BattleSkillPanelLogic.cs`，新增 `BattleSkillDetailCard.cs`，接入 `BattleScreen.cs` 与 `BattlePortraitProfile.cs`。
4. **单测与验真**：
   - 扩充 `BattleSkillPanelLogicTests.cs`（取消回退层级、技能详情格式化、宠物目标数、被动/冷却态、资源清单与布局边界断言）及 `BattleSkillTargetSelectionTests.cs`（真实 `BattleScreen` 取消返回列表、详情卡展示、禁用/被动点击看详情）。
   - 执行 `tools/client_compile_check.ps1`（0 Error）、`tools/run_localization_tests.ps1`（全绿）、Battle 测试程序集编译及纯 C# 用例运行验证。
