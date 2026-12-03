# `01_ice_sword_girl` Unity 2D 骨骼动画（30fps 流畅关键帧）拆件与接入规范

> **日期**：2026-12-01  
> **目标角色**：`01_ice_sword_girl`（冰剑少女，源目录为图仓 `qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl`）  
> **运行依赖**：客户端已原生安装 `com.unity.2d.animation: 18.0.1`、`com.unity.2d.sprite: 1.0.0`（零新增第三方插件，100% 兼容微信/抖音小游戏 WebGL2 单线程与 iOS/Android IL2CPP）。

---

## 1. 需求与问题分析

原序列帧目录（196 张 1024×1024 扁平 PNG：`run` 8×16 帧、`attack` 2×12 帧、`cast` 2×16 帧、`hit` 2×6 帧）无法直接用于 Unity 2D 骨骼动画，且在 30fps 运行时存在逐帧切换生硬、帧间武器/服饰细节漂移、包体/显存偏大的问题。

本次改造目标：
1. **标准 2D 骨骼拆件与遮挡补全**：将角色完整拆分为 **13 个独立透明部位**（含常态/受击双表情头、独立后长发、独立发冠蓝珠流苏、独立冰剑与独立道家蓝符），所有关节处（颈、肩、髋、腰）圆滑补全遮挡区，大角度旋转零露缝；
2. **双形态资源交付**：同时产出 **13 张独立清洗 PNG + 精确关节 Pivot `.meta`** 与 **标准多图层 Photoshop `.psb`（Version 2 RGBA）**，支持直接导入 Unity 2D Animation 皮肤/骨骼工具链；
3. **30fps 流畅关键帧动作体系**：依据原 `animation-timing.json`（奔跑周期 960ms、施法 720ms、受击 240ms）与 `anchor.json` 接地基准，构建 5 套 `frameRate = 30f`、全曲线采用 `ClampedAuto` C1 连续 Hermite 切线的骨骼动画（`idle` / `run` / `attack` / `cast` / `hit`）与平滑过渡融合 `AnimatorController`（过渡时长 `0.06s–0.10s`），彻底告别低帧率抽帧顿挫。

---

## 2. 骨骼层级、排序与拆件契约（14 根骨骼 + 13 个部件）

角色根节点 `Root` 锚定在脚底世界原点 `(0, 0, 0)`，外层挂 `SortingGroup` 保证 20 单位同屏战斗/大世界原子排序零穿插：

| 渲染次序 (`sortingOrder`) | 部件 ID | 挂接骨骼 | 关节 Pivot（Unity 归一化） | 用途与二级运动 |
|---:|---|---|---|---|
| 10 | `hair_back` | `Bone_HairBack` | `(0.74, 0.84)` | 后披波浪长发（奔跑/挥剑/受击延迟飘动） |
| 20 | `skirt_back` | `Bone_SkirtBack` | `(0.52, 0.90)` | 后层宽摆裙尾（增强跑步层次） |
| 30 | `arm_back` | `Bone_ArmBack` | `(0.18, 0.70)` | 远侧左臂与广袖（剑指空手） |
| 35 | `prop_talisman` | `Bone_Talisman` | `(0.50, 0.22)` | 独立道家蓝符（施法高举聚力） |
| 40 | `leg_back` | `Bone_LegBack` | `(0.36, 0.88)` | 远侧后腿与白蓝晶石靴 |
| 45 | `leg_front` | `Bone_LegFront` | `(0.46, 0.88)` | 近侧前腿与白蓝晶石靴 |
| 50 | `torso` | `Bone_Spine` | `(0.50, 0.18)` | 蓝白道袍躯干、肩甲与晶石腰带 |
| 60 | `skirt_front` | `Bone_SkirtFront` | `(0.52, 0.91)` | 前裙摆与双条蓝玉珠流苏 |
| 70 | `head_normal` / `head_hit` | `Bone_Head` | `(0.50, 0.08)` | 头部主体；挂 `SpriteLibrary` + `SpriteResolver`（`Face/Normal` ↔ `Face/Hit` 无缝切脸） |
| 75 | `hair_tassel` | `Bone_HairTassel` | `(0.62, 0.80)` | 发冠垂坠蓝珠双流苏（钟摆二级滞后） |
| 85 | `weapon_ice_sword` | `Bone_WeaponSword` | `(0.50, 0.17)` | 独立冰晶长剑（永不变形、永不换手） |
| 90 | `arm_front` | `Bone_ArmFront` | `(0.39, 0.85)` | 近侧右臂与广袖（握持手） |

---

## 3. 30fps 关键帧动画规格

全部 `AnimationClip` 锁定 `frameRate = 30f`，关键帧切线统一 `ClampedAuto` 平滑 Hermite 插值，并注入运行时 `AnimationEvent`：

| 动作 | 帧率 | 时长（30fps 帧数） | 循环 | 关键事件 / 表现 |
|---|---:|---|---|---|
| `idle` | 30 fps | `1.20s`（36 帧） | 是 | 柔和呼吸起伏 + 长发与发冠蓝珠流苏相位延迟轻摆 + 剑尖微晃 |
| `run` | 30 fps | `0.96s`（29 帧，严合原 960ms） | 是 | 双峰重心弹跳 + 躯干前倾 + 四肢大跨步反摆 + 长发/流苏/裙摆跟风拖尾 |
| `attack` | 30 fps | `0.50s`（15 帧） | 否 | 后拉蓄力 → 前冲挥剑劈斩（`0.233s` 触发 `OnAttackImpact`）→ 缓冲回正 |
| `cast` | 30 fps | `0.733s`（22 帧，严合原 720ms） | 否 | 收剑护身 → 左手高举蓝符聚力（`0.40s` 触发 `OnCastRelease`）→ 收势 |
| `hit` | 30 fps | `0.30s`（9 帧） | 否 | 首帧触发 `SetExpressionHit` 切闭眼受击脸 + 猛烈后仰 → 末帧恢复 `SetExpressionNormal` |

---

## 4. 工程脚本与 Unity 一键装配入口

- **离线拆件/PSB/30fps 预演与客户端同步脚本**：`tools/unity_2d_rig/build_2d_rig_assets.py`（单元测试：`tools/tests/test_unity_2d_rig_assets.py`）
- **Unity 客户端同步资源目录**：`Assets/Art/Characters/2DRig/01_ice_sword_girl/`（含 13 张 `.png` + `.meta` 与 `rig_blueprint.json`）
- **Unity 编辑器一键构建器**：`Assets/Editor/Unity2DRig/IceSwordGirl2DRigBuilder.cs`
  - 菜单入口：`Tools → Qdao → 2D Rig → Build 01_ice_sword_girl 2D Skeletal Rig (30fps)`
  - 自动输出：`Assets/Prefabs/World/Characters/01_ice_sword_girl_2DRig.prefab`、`01_ice_sword_girl_SpriteLibrary.asset`、`Animations30fps/*.anim` 与 `01_ice_sword_girl_2DRig.controller`
- **双端运行时控制脚本**：`Assets/Scripts/World/Qdao2DSkeletalActorController.cs`（零托管线程、零反射 Emit，提供 `SetMoveSpeed` / `SetFacingEast` / `PlayAttack` / `PlayCast` / `PlayHit` / `SetPlaybackSpeed`）。
- **插件版本锁定、换机零重做复原与 `SpriteSkin` / 切脸收口评估**：详见 [unity-2d-animation-plugin-and-rig-handoff.md](unity-2d-animation-plugin-and-rig-handoff.md)。
