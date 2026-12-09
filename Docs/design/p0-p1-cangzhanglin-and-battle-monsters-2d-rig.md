# P0 苍嶂麟独立化与 P1 八只旧战斗怪物 2D 骨骼化设计及作图交接文档

> **日期**：2026-12-09  
> **状态**：OpenAI API 本地密钥库仅配 1 槽位（`Slot 1 / sk-proj-...crkA`），当前 `gpt-image-2.6-sunburst` 生图返回 `insufficient_quota / credit_balance_exhausted`，已按硬规则立刻中止 API 生图并输出 Codex 作图交接正文；若负责人为 Slot 1 充值或补充 Slot 2 新 Key，本仓脚本 `tools/unity_2d_rig/run_p0_p1_cangzhanglin_and_monsters_pipeline.py` 可直接一键续跑。

---

## 一、需求分析

1. **P0（苍嶂麟 `07-cangzhanglin` 独立 2D 骨骼化）**：原版灵宠 `07-cangzhanglin`（苍嶂麟，表 ID 12 / 模型 ID 1012）此前因属非人形四足兽类被临时下线并转指 `27-jade-qilin`。需为其保留原有绘本青麟外观与 2.5D 斜俯视朝右视角，独立产出四足 2D 骨骼拆件并恢复独立映射，不再借用 `27-jade-qilin`。
2. **P1（8 只旧战斗怪物全量 2D 骨骼化与全表去剪影）**：将旧逐帧条怪物 `1..6`（野狼、山鬼、狐妖、石灵、蛇妖、山贼）及 `109`（策应卫·破军）、`110`（策应卫·鼓噪）全部转为 30fps 5 动作（`idle/run/attack/cast/hit`）2D 骨骼资产；随后补齐 `MonsterTableToRigId` 映射，将现有 63 行战斗怪物表 ID 全部接入已有与新建 2D 骨骼资产，彻底消灭战斗色块剪影，且严禁改动永久 `Monster.xlsx` ID。

## 二、设计分析

1. **骨架分型（零新增引擎代码，全复用已验证模板）**：
   - 四足兽型（3 只）：`07-cangzhanglin`、`bm01_wild_wolf`、`bm03_fox_demon`（10 部件四足模板 + 5 套 30fps 动作曲线）。
   - 双足人形/厚重体型（5 只）：`bm02_mountain_imp`、`bm04_stone_golem`、`bm06_mountain_bandit`、`bm109_vanguard_pojun`、`bm110_drummer_guzao`（13 部件双足模板 + 8 相位屈膝摆臂 30fps `run` 与战斗动作）。
   - 盘蛇型（1 只）：`bm05_serpent_demon`（8 部件盘蛇模板 + 游曳行波 30fps `run` 与战斗动作）。
2. **输出规范**：统一 2.5D ~24° 斜俯视 3/4 朝右；每套产出 `master.png`、`portrait_1024.png`、`sheets/sheet_a_core_parts.png`（1536×1024，3×2 格）、`sheets/sheet_b_limbs_weapons.png`（1536×1024，3×2 格），严格透明底 PNG-32、格间宽留白、零碎渣。

## 三、思想分析

- **同源一致与零破坏**：`07-cangzhanglin`、`bm109_vanguard_pojun`、`bm110_drummer_guzao` 已有高品质原图，以原图为唯一身份母本；`bm01..bm06` 旧条为早期几何占位，按原清单题材重绘高品质立绘并拆件。
- **错峰防冲突**：先完备配置、脚本与出图切图，等同伴会话释放编辑器锁后再批量构建并跑完编译与单测，绝不覆盖他人工作。

## 四、漏洞分析与风险防线

1. **API 额度耗尽静默重试风险**：原管线 `pwsh -Command` 未透传 `$LASTEXITCODE`，导致余额不足时误入重试循环。已修复为透传退出码并遇到 `insufficient_quota` / `credit_balance_exhausted` 秒停报错。
2. **四足/盘蛇部件粘连与穿帮风险**：3×2 拆件须严格要求躯干无腿、头部无浮空徽记、双足武器格左右两件留足透明间距，入库前必须肉眼审 contact sheet 并跑连通域碎渣扫描确保 `SLIVERS=0`。
3. **永久表 ID 污染风险**：全流程严禁修改 `Monster.xlsx`、`Pet.xlsx`、`CharacterAppearance.xlsx` 及服务端生成目录，仅在客户端目录做展示映射。

## 五、步骤分析与执行步骤

1. 已完成：生成 9 份 5 动作 30fps 配置文件（`pet_profiles/07-cangzhanglin.json`、`monster_profiles/bm*.json`）与断点续传流水线脚本 `run_p0_p1_cangzhanglin_and_monsters_pipeline.py`；同步完成 `07-cangzhanglin` 原图归档至图仓。
2. 当前阻塞点：本机 OpenAI API `Slot 1` 余额耗尽（`credit_balance_exhausted`），需要负责人二选一：**（A）充值 Slot 1 或提供 Slot 2 新 Key** 由本会话自动跑完 P0/P1/P2/P3 全量生图；或 **（B）复制下方正文交由 Codex 产图**。
3. 出图就位后：执行切图组装 → 审图验 0 残渣 → 恢复 `07-cangzhanglin` 独立映射并接入 `bm01..bm110` 与全量 63 行表映射 → 批量构建、新增展示场景与 EditMode 测试 → 推进 P2（剩余 8 位历史老角色）与 P3（Style 6 / Style 5 生态）。

---

## 六、可直接复制给 Codex 的纯功能作图正文（P0 苍嶂麟 + P1 八只旧战斗怪物）

> 以下正文不含任何引擎、代码或画风限定词，可直接整段复制发给 Codex 制作。

```text
请制作以下 9 个角色的全身定稿立绘与 3列×2行 分离部件拆件图（P0 苍嶂麟 1 只 + P1 战斗怪物 8 只）。
全部图片要求：PNG-32 纯透明底（RGBA，四周留足安全透明边距，无地面、无投影、无文字、无边框、无网格线）；视角统一为 2.5D 约 24 度斜俯视、3/4 朝右站姿；拆件图内严禁画全身拼合人物，6 个格位之间保留宽透明间隔，各部位边缘自然收口、不画机械关节环。

【通用规则】
- 画风与细节由你参照各自目录已有的道家 Q 版与同类角色/灵宠标准自行保持一致；有原图参考的 3 个角色（苍嶂麟、策应卫·破军、策应卫·鼓噪）必须严格保持原图角色外形与装备特征。
- 完成后请在对应输出目录生成透明底成品图与来源回执文件。

========================================
一、P0：苍嶂麟（四足灵宠，1 只，已有原图仅需拆件两张）
========================================
输出目录：D:\work\image\designs\legacy-original-2d-rig\07-cangzhanglin\
（图仓相对路径：designs/legacy-original-2d-rig/07-cangzhanglin/）
已有原图参考：designs/legacy-original-2d-rig/07-cangzhanglin/master.png（源档同 designs/creature-combat-20261005/pets/07-cangzhanglin/）
四足 3×2 格位布局参考：
- A 图布局参照：designs/classics-pets-pure-q-2d-rig-20261204/21-chitu-horse/sheets/sheet_a_core_parts.png
- B 图布局参照：designs/classics-pets-pure-q-2d-rig-20261204/21-chitu-horse/sheets/sheet_b_limbs_weapons.png

需输出文件（2 张，均 1536×1024，PNG-32 透明底）：
1. sheets/sheet_a_core_parts.png（1536×1024，3列×2行）：
   - 第1行左：常态头（含双角与耳饰，3/4 朝右，不含躯干与徽记）
   - 第1行中：受击闭眼头（与常态头同外观，挤眼受击表情，不含躯干与徽记）
   - 第1行右：独立尾巴（含尾根饰扣）
   - 第2行左：独立躯干（严禁带四条腿、头与尾巴）
   - 第2行中：颈饰挂坠与飘带
   - 第2行右：独立施法印记徽章
2. sheets/sheet_b_limbs_weapons.png（1536×1024，3列×2行）：
   - 第1行左：近侧前腿（自然收口，无金属关节盖）
   - 第1行中：远侧前腿
   - 第1行右：头饰双角细节件
   - 第2行左：近侧后腿
   - 第2行中：远侧后腿
   - 第2行右：鞍侧/胯部饰件

========================================
二、P1：8 只旧战斗怪物（立绘 + 拆件图）
========================================
统一输出根目录：D:\work\image\designs\battle-legacy-monsters-2d-rig-20261209\
（图仓相对路径：designs/battle-legacy-monsters-2d-rig-20261209/）

各类型 3×2 拆件布局参照（仅参照 6 格摆放位置与朝向）：
- 双足人形 A/B 布局参照：qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_a_core_parts.png 与 sheet_b_limbs_weapons.png
- 四足兽型 A/B 布局参照：designs/classics-pets-pure-q-2d-rig-20261204/21-chitu-horse/sheets/sheet_a_core_parts.png 与 sheet_b_limbs_weapons.png
- 盘蛇型 A/B 布局参照：designs/zodiac-12-pets-pure-q-20261206/rigs/36-zodiac-snake/sheets/sheet_a_core_parts.png 与 sheet_b_limbs_weapons.png

每个怪物子目录 <id>/ 下均需输出 4 个文件（全部 PNG-32 透明底）：
- master.png（1024×1024 全身站姿定稿，2.5D 约 24° 斜俯视 3/4 朝右）
- portrait_1024.png（1024×1024 居中全身立绘，四周留白）
- sheets/sheet_a_core_parts.png（1536×1024，3列×2行拆件 A）
- sheets/sheet_b_limbs_weapons.png（1536×1024，3列×2行拆件 B）

8 只怪物清单与功能特征：
1. bm01_wild_wolf（野狼 · 四足兽型）：
   - 特征：山林野狼，竖耳长吻、单尾、颈带小兽牙皮圈；拆件按【四足兽型】6+6 格（A：常态头/受击头/尾巴/无腿躯干/颈饰/爪印徽记；B：近前腿/远前腿/额毛饰/近后腿/远后腿/肩带饰件）。
2. bm02_mountain_imp（山鬼 · 双足人形）：
   - 特征：山林双角小鬼，尖耳、短衣草叶围裙、手持骨棒；拆件按【双足人形】6+6 格（A：常态头/受击头/后发/肩披/无袖躯干/前裙摆；B：近手空握/远手空握/后摆/近腿/远腿/右下格左右分离放置“竖立骨棒 + 独立法印”）。
3. bm03_fox_demon（狐妖 · 四足多尾兽型）：
   - 特征：山野三尾狐妖，大耳尖吻、颈系丝带项圈、三条蓬松扇形狐尾共用尾根；拆件按【四足兽型】6+6 格（A 图右上为独立三尾整体，B 图右下为腰饰结）。
4. bm04_stone_golem（石灵 · 双足厚重人形）：
   - 特征：棱角岩块堆叠的山石灵，体表附苔藓与石纹，手持石锤岩块；拆件按【双足人形】6+6 格（A：常态石首/受击石首/后岩棱/石肩甲/无臂石躯/前石裙；B：近石臂空拳/远石臂空拳/后石片/近石腿/远石腿/右下格左右分离放置“竖立石锤 + 石纹法印”）。
5. bm05_serpent_demon（蛇妖 · 盘蛇型）：
   - 特征：三段盘身大蛇，昂首吐信、颈侧展鳞领；拆件按【盘蛇型】6+6 格（A：常态蛇头/受击蛇头/蛇尾尖/上段S形蛇身/下段三圈盘身/独立法珠徽记；B：底部雾气托座/颈领鳞饰/额冠鳞饰/左雾气飘带/右雾气飘带/背部环绕灵气环）。
6. bm06_mountain_bandit（山贼 · 双足人形）：
   - 特征：布衣山贼刀客，绑头巾带飘带、粗布短打麻绳腰带、手持单刀；拆件按【双足人形】6+6 格（右下格左右分离放置“竖立单刀 + 山贼令牌徽记”）。
7. bm109_vanguard_pojun（策应卫·破军 · 双足人形，按原图高清重制）：
   - 原图参考：designs/boss-trial-v2-ui-20261125/art/02-guard109-idle-attack.png（务必严格保持原图人物面部、发髻发冠、铁鳞甲、腰裙与长柄关刀特征）。
   - 拆件按【双足人形】6+6 格（右下格左右分离放置“竖立长柄关刀 + 破军战徽”）。
8. bm110_drummer_guzao（策应卫·鼓噪 · 双足人形，按原图高清重制）：
   - 原图参考：designs/boss-trial-v2-ui-20261125/art/04-guard110-idle-attack.png（务必严格保持原图人物小胡子笑脸、发髻、肩甲袍服、背后云纹战旗、腰间战鼓与双鼓槌特征）。
   - 拆件按【双足人形】6+6 格（A 图右下为腰间战鼓与前摆，B 图右上为紧凑的背后云纹战旗，右下格左右分离放置“竖立单支红头鼓槌 + 鼓声战徽”）。
```

---

## 本机研发导入备忘（不发给 Codex）

1. **OpenAI API 恢复一键续跑**：若负责人补充额度或通过 `%LOCALAPPDATA%\DaoGameImageApi\Manage-Keys.ps1 -Action Set -Slot 2 -Label "account-2"` 添加新 Key，直接执行：
   ```powershell
   python mmorpg-client/tools/unity_2d_rig/run_p0_p1_cangzhanglin_and_monsters_pipeline.py --stage all --workers 3
   ```
   若改由 Codex 产图落盘后接手，直接跑 `--stage pack` 完成切片、PSB、`rig_blueprint.json`、`SLIVERS=0` 扫描与 Unity 目录同步。
2. **客户端代码接入点**：
   - `Assets/Resources/World/Pets/QdaoPets20261005/catalog.json`：恢复 `07-cangzhanglin`（`petTableIds: [12]`, `modelIds: [1012]`），同步从 `QdaoPureQPets20261203/catalog.json` 的 `27-jade-qilin` 中移回表 ID 12（避免 `QdaoPetCatalog.Resolve` 报歧义）。
   - `Assets/Scripts/World/Qdao2DSkeletalRigCatalog.cs`：注册 `07-cangzhanglin` 到独立宠物骨骼数组，注册 `bm01_wild_wolf..bm110_drummer_guzao` 到 `BattleLegacyMonsterRigIds`，补齐 63 行 `MonsterTableToRigId`（1..6/109/110 精确绑定新 `bm*`，7..16、101..108、111..116、201..219、301..323 按题材映射至 `m01..m16` 与 `bm01..bm110`）。
   - `Assets/Editor/Unity2DRig/Qdao2DSkeletalRigBuilder.cs`：新增 `BuildP0P1FromCommandLine()` 及新 Showcase 场景。
   - `Assets/Tests/EditMode/Tianyong/QdaoClassicsPureQIntegrationTests.cs`：新增 `07-cangzhanglin` 独立映射断言、8 只新怪 5 动作 30fps 断言及 63 行 `monster.json` 零剪影覆盖率断言。
3. **验证门禁**：`tools/client_compile_check.ps1` + Python `test_unity_2d_rig_assets.py` + Unity 7000 BatchMode Build + EditMode `QdaoClassicsPureQIntegrationTests` 全绿。
