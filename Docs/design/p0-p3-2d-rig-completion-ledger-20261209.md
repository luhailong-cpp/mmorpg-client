# P0–P3 遗漏 2D 骨骼资产（宠物/怪物/角色/坐骑/NPC）全量完工与验收台账（2026-12-09）

> 全仓路径均采用仓库相对路径，兼容换机无缝接续、WebGL2 小游戏与 App IL2CPP；永久配表 `Monster.xlsx` / `Pet.xlsx` / `CharacterAppearance.xlsx` 零改动。

## 一、交付汇总（新增 60 套 30fps 2D 骨骼 + 16 位 2.5D NPC = 76 项资产）

| 阶段 | 交付内容 | 数量 | 动作与规格 | Unity Prefab / 资源路径 | Showcase 验收场景 |
|---|---|---:|---|---|---|
| **P0** | 原版四足灵宠 `07-cangzhanglin`（苍嶂麟）独立化 + `catalog.json` 恢复 `petTableId=12 / modelId=1012` | 1 | 30fps 5 动作（idle/run/attack/cast/hit），`SLIVERS=0`，1024 立绘 | `Assets/Resources/World/Pets/2DRig/07-cangzhanglin_2DRig.prefab` | `Assets/Scenes/World/Qdao2DRigShowcase_LegacyOriginal_HumanoidPets.unity` |
| **P1** | 8 只旧战斗怪物全量转 2D 骨骼（`bm01..bm06, bm109, bm110`）+ `MonsterTableToRigId` 补齐 `monster.json` 全量 **63 行**映射 | 8 (+63表映射) | 30fps 5 动作，`SLIVERS=0`，1024 立绘，彻底消灭战斗色块剪影 | `Assets/Resources/World/Monsters/2DRig/bm*_2DRig.prefab` | `Assets/Scenes/World/Qdao2DRigShowcase_P1_BattleLegacyMonsters.unity` |
| **P2** | 剩余 13 位历史老角色转 2D 骨骼（8 位 `OriginalEntries` + 5 位有源图 `SocialV1 Entries`；另 3 位 `23/26/28` 全仓无源图已记录） | 13 | 30fps 5 动作（8 相位双骨屈膝跑步），`SLIVERS=0`，1024 立绘 | `Assets/Resources/World/Characters/2DRig/{11..30}_*_2DRig.prefab` | `Assets/Scenes/World/Qdao2DRigShowcase_P2_LegacyRemaining13.unity` |
| **P3-Style6** | 精致厚涂绘本生态：8 灵宠（`pb_pet_01..08`）+ 8 怪物/Boss（`pb_m01..08`）+ 6 空鞍坐骑（`pb_mt01..06`）+ 8 天墉城 2.5D NPC（`pb_npc_01..08`） | 30 | 宠/怪 30fps 5 动作，坐骑 30fps `idle/run` + `Bone_Seat` 动态骑乘，`SLIVERS=0` | `Assets/Resources/World/{Pets,Monsters,Mounts}/2DRig/pb_*` & `Assets/Resources/World/Tianyong/Npcs/Sprites/pb_npc_*` | `Qdao2DRigShowcase_Style6_{Pets,Monsters,Mounts}.unity` |
| **P3-Style5** | 温润古彩生态：8 灵宠（`sp_pet_01..08`）+ 8 怪物/Boss（`sp_m01..08`）+ 8 天墉城 2.5D NPC（`sp_npc_01..08`） | 24 | 宠/怪 30fps 5 动作，`SLIVERS=0`，1024 立绘，NPC 2.5D ~24° 斜俯视 | `Assets/Resources/World/{Pets,Monsters}/2DRig/sp_*` & `Assets/Resources/World/Tianyong/Npcs/Sprites/sp_npc_*` | `Qdao2DRigShowcase_Style5_{Pets,Monsters}.unity` |

## 二、生图来源与回执核验（四要素总账）

- 共核验 **152** 张原图与 `.generation.json` 回执（完整逐张 SHA-256 列表见 `image` 仓 `docs/p0-p3-2d-rig-provenance-ledger-20261209.md`）：
  - `API Slot 2 (sk-proj-...pQEA)`：**128** 张
  - `API Slot 3 (sk-proj-...O_MA)`：**1** 张
  - `codex-cli (ChatGPT-SignIn)`：**23** 张
- **模型与画质**：OpenAI API 批次统一使用 `gpt-image-2.6-sunburst / max / transparent`；P0+P1 在 Slot 1 余额耗尽、Slot 2 尚未配置期间自动走本机 `codex-cli`（`tools.image_gen__imagegen`，`1536x1024 / transparent`），已如实记录 `used_openai_api_key: false`。
- **脚本与构建复现命令**（仓库相对路径）：
  - P0+P1：`python tools/unity_2d_rig/run_p0_p1_cangzhanglin_and_monsters_pipeline.py --stage all --workers 3`
  - P2：`python tools/unity_2d_rig/run_p2_legacy_remaining13_pipeline.py --stage all --workers 3`
  - P3：`python tools/unity_2d_rig/run_p3_style5_style6_ecosystem_pipeline.py --stage all --workers 3`
  - C# 编译检查：`pwsh -NoProfile -ExecutionPolicy Bypass -File tools/client_compile_check.ps1`
  - Python 单测：`python -m unittest discover -s tools/tests -p test_unity_2d_rig_assets.py -v`
  - Unity BatchMode 构建入口：`Qdao2DSkeletalRigBuilder.BuildP0P1FromCommandLine` / `BuildP2FromCommandLine` / `BuildP3Style6FromCommandLine` / `BuildP3Style5FromCommandLine`
  - Unity EditMode 验收：`QdaoClassicsPureQIntegrationTests`（12/12）

## 三、盘点说明（无源图旧条目）

- `QdaoCharacterCatalog.Entries` 中 `23_lantern_courier`、`26_osmanthus_healer`、`28_moon_rabbit_artificer` 3 位角色在 `mmorpg-client` 与 `image` 仓均无历史原图 PNG（仅存在旧 v12 文本提示词），按“有源图则补齐”原则暂未凭空编造，待补齐原画概念图后可直接复用 `run_p2_legacy_remaining13_pipeline.py` 转制。
