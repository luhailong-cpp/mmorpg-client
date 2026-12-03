# 《五行奇谈》Unity 2D 骨骼动画（30fps）多角色拆件与自动化装配管线

本工具目录面向全量角色（含历史角色 `01_ice_sword_girl` 与四大名著纯 Q 版新角色如 `01_sun_wukong`），通过 JSON Profile 驱动拆件切分、多层 `.psb` 打包、30fps 平滑关键帧预演、天墉城/战斗台实景贴地叠图质检与 Unity 客户端自动装配。

## 产物与代码结构

1. **角色 Profile 配置**（`tools/unity_2d_rig/profiles/`）：
   - `01_sun_wukong.json`：孙悟空 14 根 2D 骨骼、13 个 2.5D 斜 45°（SE + ~24° 微俯视）部件及 5 套 30fps 关键帧曲线
   - 未传 `--profile` 时默认回退至 `01_ice_sword_girl` 内置配置（保持 100% 向后兼容）
2. **图仓原画分件交付目录**（如 `<image-repo>/designs/four-classics-chibi-2d-rig/<characterId>/`）：
   - `sheets/sheet_a_core_parts.png`、`sheets/sheet_b_limbs_weapons.png`（含 `.generation.json` 来源回执）
   - `parts/*.png`：13 张经全图连通域提取与透明去噪清洗的独立部件 PNG
   - `<characterId>_rig.psb`：标准多图层 Photoshop Large Document（Version 2，兼容 Photoshop 与 Unity 2D PSD Importer）
   - `rig_blueprint.json`：骨骼层级、关节像素坐标、部件 Pivot、SortingOrder 与 5 套 30fps 曲线
   - `previews/{idle,run,attack,cast,hit}_30fps.gif`、`motion_30fps_strip.png`、`assembled_rig_debug.png`、`tianyong_scene_preview.png`、`battle_arena_preview.png`
3. **Unity 客户端同步资产与通用装配器**：
   - `Assets/Art/Characters/2DRig/<characterId>/Parts/*.png` + `rig_blueprint.json`（含完整 `.meta` 与关节 `spritePivot`）
   - `Assets/Editor/Unity2DRig/Qdao2DSkeletalRigBuilder.cs`：通用多角色一键装配器（支持单角与全量批量构建 `Prefab` + `SpriteLibraryAsset` + `30fps AnimationClip` + `AnimatorController`）
   - `Assets/Editor/Unity2DRig/IceSwordGirl2DRigBuilder.cs`：向后兼容入口（委托给 `Qdao2DSkeletalRigBuilder`）
   - `Assets/Scripts/World/Qdao2DSkeletalActorController.cs`：双端（WebGL2 小游戏 + App IL2CPP）运行时控制组件

## 一键运行命令（从 `mmorpg-client` 根目录执行）

```powershell
# 1. 新角色（例：01_sun_wukong）切件、多层 PSB、30fps GIF、实景融合图并同步 Unity 客户端
python tools/unity_2d_rig/build_2d_rig_assets.py `
  --profile tools/unity_2d_rig/profiles/01_sun_wukong.json `
  --sheet-a "<image-repo>/designs/four-classics-chibi-2d-rig/01_sun_wukong/sheets/sheet_a_core_parts.png" `
  --sheet-b "<image-repo>/designs/four-classics-chibi-2d-rig/01_sun_wukong/sheets/sheet_b_limbs_weapons.png" `
  --output-dir "<image-repo>/designs/four-classics-chibi-2d-rig/01_sun_wukong" `
  --sync-unity-root "." `
  --composite-tianyong "Docs/VerificationEvidence/world-hud-20261022/00-closed_1920x1080.png" `
  --composite-battle "../docs/assets/battle-formation-preview.jpg"

# 2. 运行 Python 自动化单元测试（覆盖冰剑少女默认模板 + 孙悟空 Profile + 实景合成）
python -m unittest discover -s tools/tests -p test_unity_2d_rig_assets.py -v
```

3. 在 Unity 编辑器顶部菜单点击 **`Tools → Qdao → 2D Rig → Build All 2D Skeletal Rigs (30fps)`**（或单独点击 **`Build 01_sun_wukong 2D Skeletal Rig (30fps)`**），即可一键生成 `Assets/Prefabs/World/Characters/<characterId>_2DRig.prefab` 及全套 30fps 骨骼动画。
