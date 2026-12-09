# 通用 2D 骨骼坐骑骑乘系统 & Style 5 首批 6 只古彩坐骑交付说明

> **交付日期**：2026-12-08  
> **架构目标**：在不重画任何“英雄 × 坐骑”组合图的前提下，让现有全部 **176 套 2D 骨骼主角**（5 条风格线全覆盖）均可动态骑乘任意坐骑，并随坐骑 30fps 待机呼吸与奔跑/展翅/游动步态自然起伏、自动收腿入镫。

## 1. 通用骑乘分层与联动原理

- **骨骼挂点**：每只坐骑在 `rig_blueprint.json` 内声明 `Bone_Seat`（挂在 `Bone_Body` 或 `Bone_CoilUpper` 下）与 `layout.mountSeat` 参数（`riderScale`、`riderSortingOrder=70`、`riderOffset`、`riderLegFrontAngle`、`riderLegBackAngle`），由构建器自动装配 `Qdao2DMountController`。
- **2.5D 真实跨骑遮挡（Unity 原生嵌套 `SortingGroup`）**：
  1. 坐骑底层部件（远侧四肢/翅膀、身躯、马鞍垫、马头、近侧腿）：`sortingOrder = 10..65`；
  2. 骑手根节点挂载至 `Bone_Seat`，其嵌套 `SortingGroup.sortingOrder = 70`；
  3. 坐骑前景遮挡层（四足马的近侧金色马镫 `saddle_charm` / 仙鹤近侧翅膀 `wing_near` / 锦鲤近侧金鳍 `spirit_ribbon_left`）：`sortingOrder = 85`；
  4. 大世界 Y-Sort 仅需更新坐骑根 `SortingGroup.sortingOrder`，整组“坐骑 + 骑手”作为一个原子层级与天墉城建筑、桥梁、NPC 精确排序，并同步复用 `MapOcclusionRenderer` 遮挡半透。
- **骑乘收腿坐姿**：上马时 `Qdao2DSkeletalActorController.SetMountedPose(true)` 在 `LateUpdate` 中使骑手 `Bone_LegFront`/`Bone_LegBack` 保持自然前收入镫角度，同时骑手动画保持 `Idle` 轻微上身/发丝/披风呼吸，坐骑驱动 30fps `Idle <-> Run` 跑图步态；支持骑乘中通过 `F6` 换角无缝留在马背。

## 2. Style 5 首批 6 只古彩坐骑清单（均含 30fps `idle` + `run` + 1024×1024 头像）

| Mount ID | 名称 | 骨骼原型 | 前景遮挡件 (`order=85`) | Prefab 资源路径（相对 `Resources/`） |
|---|---|---|---|---|
| `mt01_jade_pony` | 青云奶白玉驹 | 四足（`21-chitu-horse`） | 近侧青瓷金马镫 (`saddle_charm`) | `World/Mounts/2DRig/mt01_jade_pony_2DRig` |
| `mt02_chitu_steed` | 古彩赤兔宝驹 | 四足（`21-chitu-horse`） | 近侧赭红金马镫 (`saddle_charm`) | `World/Mounts/2DRig/mt02_chitu_steed_2DRig` |
| `mt03_dilu_steed` | 古彩的卢祥驹 | 四足（`21-chitu-horse`） | 近侧青瓷银金马镫 (`saddle_charm`) | `World/Mounts/2DRig/mt03_dilu_steed_2DRig` |
| `mt04_yushizi_steed` | 照夜玉狮子 | 四足（`21-chitu-horse`） | 近侧霜青银马镫 (`saddle_charm`) | `World/Mounts/2DRig/mt04_yushizi_steed_2DRig` |
| `mt05_auspicious_crane` | 古彩祥瑞仙鹤 | 飞翼（`40-zodiac-rooster`） | 近侧展翼 (`wing_near`) | `World/Mounts/2DRig/mt05_auspicious_crane_2DRig` |
| `mt06_golden_koi` | 古彩祥瑞金锦鲤 | 浮空锦鲤（`36-zodiac-snake`） | 近侧丝绸金鳍 (`spirit_ribbon_left`) | `World/Mounts/2DRig/mt06_golden_koi_2DRig` |

## 3. 代码改动与验收入口

- **运行时组件**：
  - `Assets/Scripts/World/Qdao2DMountController.cs`：通用坐骑挂点与上/下马排序恢复控制器；
  - `Assets/Scripts/World/Qdao2DSkeletalActorController.cs`：新增 `SetMountedPose()` 骑乘收腿坐姿；
  - `Assets/Scripts/World/Qdao2DSkeletalRigCatalog.cs`：新增 `MountResourceFolder`、`Style5MountRigIds`、`HasMountRig()`、`TryLoadMountPrefab()` 及 6 只坐骑中文名；
  - `Assets/Scripts/World/QdaoBoySpriteAnimator.cs`：新增 `TryMount()` / `Dismount()`、`IsMounted`、骑乘中换角自动保骑、宽化地面接触影与建筑半透同步；
  - `Assets/Scripts/World/Tianyong/TianyongSandboxBootstrap.cs`：新增天墉城实机快捷键 **`F7`（一键上/下马）** 与 **`F8`（6 坐骑顺序轮切→下马）**；
  - `Assets/Scripts/World/Qdao2DMountShowcaseDriver.cs`：坐骑验收台交互驱动（`1` 待机 / `2` 奔跑 / `F` 转向 / `M` 全体上下马 / `C` 轮换 Style 5 主角骑手 / 0.5x 慢放）。
- **构建器与导入器**：
  - `Assets/Editor/Unity2DRig/Qdao2DSkeletalRigBuilder.cs`：支持 `layout.mountSeat` 自动装配、纯净 2 态 `Idle <-> Run` AnimatorController、菜单 `Tools → Qdao → 2D Rig → Showcase → 14`（生成 `Assets/Scenes/World/Qdao2DRigShowcase_Style5_Mounts.unity`）及 `BuildStyle5MountsFromCommandLine()`；
  - `Assets/Editor/Tianyong/TianyongNpcTextureImporter.cs`：新增 `Assets/Resources/World/Mounts/2DRig/*_portrait.png` 无损透明导入。
- **美术与打包工具**：
  - `tools/unity_2d_rig/generate_style5_mount_profiles.py`、`tools/unity_2d_rig/run_style5_mounts_pipeline.py`。

## 4. 实测验证结果

- **72 张坐骑拆件边界碎块扫描**：`72/72, SLIVERS=0`
- **客户端 C# 编译检查**：`exit=0, files=871, errors=0`
- **Unity 7000 BatchMode 构建**：`BuildStyle5MountsFromCommandLine` → `ExitCode=0`，6/6 坐骑 Prefab（2 动作 @ 30fps）+ `Qdao2DRigShowcase_Style5_Mounts.unity` 保存成功
- **Unity EditMode 测试**：`QdaoClassicsPureQIntegrationTests` → **`6/6 Passed, 0 Failed`**（含动态上马、骑乘中换角保骑、嵌套 `SortingGroup=70`、收腿姿态与下马还原全链路断言）
- **OpenAI API 15 项来源台账**：配套美术仓库 `docs/STYLE5_MOUNTS_6_HANDOFF_20261208.md`
