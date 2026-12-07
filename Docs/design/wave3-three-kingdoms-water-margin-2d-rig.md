# Wave 3 三国演义 & 水浒传 2D 骨骼角色、纯战斗灵宠/怪物与主城 NPC 接入规范

> **日期**：2026-12-06 / 2026-12-07  
> **适用仓库**：`mmorpg-client`（全部路径均为仓库相对路径）  
> **配套图仓交接总单与 126 项 OpenAI API 来源回执**：`<IMAGE_REPO>/docs/THREE_KINGDOMS_WATER_MARGIN_WAVE3_HANDOFF_20261206.md`  
> **配表策略**：严格遵守永久表主键只增不删红线，本轮先落地全套 60 席美术资产、48 套 Unity 2D 骨骼 Prefab、3 张专属验收场景与运行期怪物分支；待目视/实机确认后再统一写入 `CharacterAppearance.xlsx` / `Pet.xlsx` / `Monster.xlsx` 并导表。

---

## 1. 交付范围（共 60 席新资产）

| 分类 | 数量 | 动画规格 | 客户端资源落点 |
|---|---:|---|---|
| **可玩主角（三国 4 + 水浒 4 × 四风格）** | **32 套** | **5 动作 @ 30fps（含 `run` 跑步）**：`idle`/`run`/`attack`/`cast`/`hit` | `Assets/Art/Characters/2DRig/<id>/`、`Assets/Resources/World/Characters/2DRig/<id>_{2DRig.prefab,portrait.png}` |
| **纯战斗灵宠（三国 4 + 水浒 4）** | **8 套** | **4 动作 @ 30fps（纯战斗，不含 `run`）**：`idle`/`attack`/`cast`/`hit` | `Assets/Art/Pets/2DRig/<id>/`、`Assets/Resources/World/Pets/2DRig/<id>_{2DRig.prefab,portrait.png}` |
| **纯战斗怪物 / Boss（三国 4 + 水浒 4）** | **8 套** | **4 动作 @ 30fps（纯战斗，不含 `run`）**：`idle`/`attack`/`cast`/`hit` | `Assets/Art/Monsters/2DRig/<id>/`、`Assets/Resources/World/Monsters/2DRig/<id>_{2DRig.prefab,portrait.png}` |
| **主城功能 NPC（三国 6 + 水浒 6）** | **12 位** | **2.5D ~24° 斜俯视单张透明站姿精灵**（锚定 `01-yang-biaotou.png`） | `Assets/Resources/World/Tianyong/Npcs/Sprites/{21..32}-*.png` |

---

## 2. 客户端核心架构升级

1. **纯战斗 4 态 AnimatorController（`Assets/Editor/Unity2DRig/Qdao2DSkeletalRigBuilder.cs`）**：
   - 仅当蓝图包含 `run` 曲线时才建立 `Run` 状态与 `Idle ↔ Run` 过渡；纯战斗灵宠与怪物保持干净的 4 态控制器（`Idle`/`Attack`/`Cast`/`Hit`），零空状态。
   - 新增怪物构建管线 `BuildAllMonsterRigs()` / `BuildMonsterRig(id)` 与 Wave 3 精准批量入口 `BuildWave3FromCommandLine()`。
2. **战斗台怪物 2D 骨骼接入（`Battle2DRigRenderer.cs` + `BattleUnitView.cs` + `Qdao2DSkeletalRigCatalog.cs`）**：
   - `Qdao2DSkeletalRigCatalog` 新增 `Wave3D3CharacterIds` / `Wave3JadeQCharacterIds` / `Wave3ClassicGuofengCharacterIds` / `Wave3WuxiaJadeCharacterIds`、`Wave3BattlePetRigIds`、`RegisteredMonsterRigIds` 与 `TryLoadMonsterPrefab` / `TryResolveMonsterRigId`（预留 `MonsterTableId` 映射字典，且保持 Wave 1/2 原有 32/44 常量零破坏）。
   - `Battle2DRigRenderer.TryCreateMonster()` 与 `BattleUnitView.ResolveAppearance()` 完整接入怪物离屏正交小舞台（`256×256` 透明 `RenderTexture`，兼容小游戏 WebGL2 与 App IL2CPP）。
3. **切图防底雾与跨格防粘连根治（`tools/unity_2d_rig/build_2d_rig_assets.py`）**：
   - 边界底雾阈值升级为按边界 `p95` 自适应计算，彻底解决半透明白雾把多部件粘成整块的问题；
   - 对跨格宽度/高度超过 `1.15×` 单格尺寸的轻触连通域，在格缝 ±16% 区间沿最小不透明度谷线切开，杜绝双头粘连。

---

## 3. Unity 实机验收与复现命令

- **直接打开已预生成的 3 张 Wave 3 验收场景点 ▶ Play**：
  1. `Assets/Scenes/World/Qdao2DRigShowcase_Wave3_Heroes.unity`（32 套四风格主角，按 `1–5` 测含跑步在内的 5 动作，`F` 镜像，`0.5x` 慢放查关节无缝）
  2. `Assets/Scenes/World/Qdao2DRigShowcase_Wave3_Pets.unity`（8 只纯战斗灵宠）
  3. `Assets/Scenes/World/Qdao2DRigShowcase_Wave3_Monsters.unity`（8 只纯战斗怪物/Boss）
  4. `Assets/Scenes/World/TianyongSandbox.unity`（天墉城大世界实机跑图，按 `F6` 轮切全部注册主角含 Wave 3 四风格 32 套）
- **自动化脚本与单测复现**：
  ```powershell
  python tools/unity_2d_rig/generate_wave3_profiles.py
  python tools/unity_2d_rig/run_wave3_art_pipeline.py --stage masters --workers 3
  python tools/unity_2d_rig/run_wave3_art_pipeline.py --stage npcs --workers 3
  python tools/unity_2d_rig/run_wave3_art_pipeline.py --stage sheets --workers 3
  python tools/unity_2d_rig/run_wave3_art_pipeline.py --stage pack
  python -m unittest discover -s tools/tests -p test_unity_2d_rig_assets.py -v
  pwsh -NoProfile -ExecutionPolicy Bypass -File tools/client_compile_check.ps1
  ```

---

## 4. 实测验真记录（2026-12-07）

- `Unity 7000.0.0a22 -batchmode ... BuildWave3FromCommandLine`：`ExitCode = 0`（48/48 Prefab + 3 张验收场景全部生成落盘）
- `Unity EditMode (QdaoClassicsPureQIntegrationTests)`：**3/3 Passed, 0 Failed**
- `tools/client_compile_check.ps1`：`exit=0, files=862, errors=0`
- `tools/tests/test_unity_2d_rig_assets.py`：**4/4 OK**
