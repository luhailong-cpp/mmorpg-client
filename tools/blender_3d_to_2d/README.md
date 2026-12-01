# 《五行奇谈》Blender 3D→2D 角色序列帧标准生产管线

本目录承载 2.5D Q 版角色从 3D 模型到客户端 2D 序列帧的全自动构建、渲染、后处理与验收脚本，完整设计规范见 [Docs/design/character-3d-to-2d-sprite-pipeline.md](../../Docs/design/character-3d-to-2d-sprite-pipeline.md)。

## 快速命令（均使用仓库相对路径，从 `mmorpg-client` 根目录执行）

### 0. 一键全流程入口（推荐，自动探测本机 Blender）

```powershell
# 方式 A：使用内置标定素体完整跑通母版构建 + 18°/24°/30° 俯角对比 + 渲染 + 打包 + 地图叠图验收
pwsh -File tools/blender_3d_to_2d/run_pipeline.ps1 `
  -CharacterId 01_ice_sword_girl -WithCalibrationHero -Pitch 24 -PitchCompare "18,24,30"

# 方式 B：将 Tripo / Meshy / 混元 3D 导出的 .glb/.fbx 模型一键出图打包
pwsh -File tools/blender_3d_to_2d/run_pipeline.ps1 `
  -CharacterId 01_ice_sword_girl `
  -ModelPath "tools/blender_3d_to_2d/poc_01_ice_sword_girl/01_ice_sword_girl.glb"
```

### 0.5 切分正/侧/背三视图（供多视图 AI-3D 工具分别上传）

```powershell
python tools/blender_3d_to_2d/split_turnaround.py `
  --input tools/blender_3d_to_2d/poc_01_ice_sword_girl/01_ice_sword_girl_apose_turnaround.png `
  --output-dir tools/blender_3d_to_2d/poc_01_ice_sword_girl/views
```

### 1. 分步命令：生成母版（导入外部 `.glb`/`.fbx` 或生成内置标定素体）

```powershell
# 方式 A：导入 Tripo / Meshy / 混元 3D 导出的 .glb / .fbx，自动归一化至 1.80m 并套用国风 NPR 材质 + 深棕细描边
blender -b --python tools/blender_3d_to_2d/build_master_stage.py -- `
  --output tools/blender_3d_to_2d/poc_01_ice_sword_girl/01_ice_sword_girl_stage.blend `
  --import-model path/to/01_ice_sword_girl.glb `
  --pitch 38

# 方式 B：零模型快速验证整条渲染与打包管线（内置 2.3 头身道家标定素体 + 5 段动作）
blender -b --python tools/blender_3d_to_2d/build_master_stage.py -- `
  --output tools/blender_3d_to_2d/poc_01_ice_sword_girl/qdao_master_stage.blend `
  --with-calibration-hero --pitch 38
```

### 2. 无头一键渲染 8 方向与战斗斜角（SE / NW）序列帧

```powershell
blender -b tools/blender_3d_to_2d/poc_01_ice_sword_girl/qdao_master_stage.blend `
  --python tools/blender_3d_to_2d/render_qdao_character.py -- `
  --character-id 01_ice_sword_girl `
  --output-dir tools/blender_3d_to_2d/poc_01_ice_sword_girl/raw_renders `
  --pitch-compare 35,38,42
```

### 3. 后处理清洗、脚底对齐与验收拼图/叠图打包

```powershell
python tools/blender_3d_to_2d/pack_qdao_delivery.py `
  --raw-dir tools/blender_3d_to_2d/poc_01_ice_sword_girl/raw_renders `
  --output-dir tools/blender_3d_to_2d/poc_01_ice_sword_girl/packed_512 `
  --size 512 `
  --composite-bg Docs/VerificationEvidence/world-hud-20261022/00-closed_1920x1080.png
```

### 4. 运行打包脚本单元测试

```powershell
python -m unittest discover -s tools/tests -p test_blender_3d_to_2d_pack.py -v
```
