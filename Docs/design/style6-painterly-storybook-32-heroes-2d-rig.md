# 风格线 6 · 精致厚涂绘本国风 Q 版（`Style 6 · Painterly Storybook / pb_`）33 主角（含青衣画师）2D 骨骼交付说明

> **交付日期**：2026-12-08  
> **覆盖范围**：在现有 5 条主角风格线之外，新增**风格线 6 · 精致厚涂绘本国风 Q 版（`pb_`）**，完整覆盖 Wave 1–4 全部 **32 位名著主角**（`pb_01_sun_wukong`–`pb_32_ruan_xiaoqi`）+ **用户参考原图中的原创执笔青衣少女本人（`pb_33_qingyi_huashi` · 绘本·青衣画师）**，客户端纯 2D 骨骼主角外观库总计达 **209 套**（全员自动兼容通用 2D 骨骼坐骑系统一键骑乘，`pb_33_qingyi_huashi` 默认骑乘 `mt01_jade_pony` 青云奶白玉驹 1:1 还原原图）；暂不占用永久 `CharacterAppearance.xlsx` 表 ID。

## 1. 风格锚点与画风特征

- **视觉定位**：2.2 头身精致绘本娃娃比例、柔化暖棕轮廓、细腻暖光厚涂发丝笔触、宝石通透感眼眸、哑光厚涂丝绸/锦绣/铠甲质感，零平涂赛璐珞、零霓虹光污染。
- **纯净角色锚点**：从用户上传的青衣执笔少女原图精准裁取人物半身（剔除下方坐骑避免串图），归档于配套美术仓 `designs/four-classics-painterly-storybook-2d-rig/_style_anchor/pb_style_anchor_girl.png`。

## 2. 全部 32 位主角清单（均含 30fps `idle`/`run`/`attack`/`cast`/`hit` 5 动作 + 1024 头像）

- **Wave 1/2 四大名著 16 角**：`pb_01_sun_wukong`（孙悟空）至 `pb_16_sha_wujing`（沙悟净）
- **Wave 3 三国水浒 8 角**：`pb_17_liu_bei`（刘备）至 `pb_24_yan_qing`（燕青）
- **Wave 4 三国水浒 8 角**：`pb_25_zhou_yu`（周瑜）至 `pb_32_ruan_xiaoqi`（阮小七）
- **原图原创角色 1 角**：`pb_33_qingyi_huashi`（绘本·青衣画师，执玉穗毛笔、青衣云纹袍、双髻珠钗、橄榄绿绘本眼眸；设为 `Showcase → 14` 与天墉城 `F7`/`F8` 默认骑手，骑乘 `mt01_jade_pony` 1:1 还原原图）

## 3. 代码、管线与展示场景接入

- `tools/unity_2d_rig/generate_style6_profiles.py`：复用已校准的 `wxq_01..32` 骨骼几何与 30fps 曲线，生成 32 份 `pb_01..32.json`。
- `tools/unity_2d_rig/run_style6_art_pipeline.py`：断点续传式 Style 6 生图、切图组装与 Unity 同步脚本，内置 `HEAD_TRAIT_LOCKS` 须髯/光头头部硬锁（彻底杜绝关羽、鲁智深、刘备、黄忠等男将拆件面部漂移）。
- `Assets/Scripts/World/Qdao2DSkeletalRigCatalog.cs`：新增 `Style6PainterlyStorybookCharacterIds`（32 角）、`IsPainterlyStorybookCharacter()` 与全部 32 个 `绘本·*` 展示名，并入 `AllPureSkeletalCharacterIds`（208 套）与 `QdaoCharacterCatalog`。
- `Assets/Editor/Unity2DRig/Qdao2DSkeletalRigBuilder.cs`：新增两套验收场景与批处理构建入口 `BuildStyle6FromCommandLine()`：
  - `Tools → Qdao → 2D Rig → Showcase → 15` → `Assets/Scenes/World/Qdao2DRigShowcase_Style6_PainterlyStorybook.unity`（Style 6 全员 32 角同屏 8×4）
  - `Tools → Qdao → 2D Rig → Showcase → 16` → `Assets/Scenes/World/Qdao2DRigShowcase_SixStyleCompare.unity`（**六风格同屏横向对照 5×6**：貂蝉 / 赵云 / 诸葛亮 / 刘备 / 周瑜 每行同屏对比全部 6 套风格）
- `Assets/Tests/EditMode/Tianyong/QdaoClassicsPureQIntegrationTests.cs`：新增 `Style6PainterlyStorybook_All32HeroesWithRunAnd1024Portraits_AreReady`。

## 4. 实测验证结果

- **实盘 429 张部件碎块扫描**：`429/429, SLIVERS=0`
- **客户端 C# 编译检查**：`exit=0, files=874, errors=0`
- **Unity 7000 BatchMode 构建**：`pb_01`–`pb_32`（32/32 Prefab + `Showcase → 15/16`）已构建并通过 `7/7` EditMode 集成测试；`pb_33_qingyi_huashi` 13 张拆件、`rig_blueprint.json` 与 `1024×1024` 头像已就位，因本机 Unity 编辑器正处于打开状态，可在编辑器直接点击菜单 `Tools → Qdao → 2D Rig → Build pb_33_qingyi_huashi (青衣画师 · 30fps + 刷新场景)` 1 秒生成其 Prefab 并刷新场景，或关闭 Unity 后交由 BatchMode 自动构建与重跑测试。
- **OpenAI API 83 项来源台账**：配套美术仓库 `docs/STYLE6_PAINTERLY_STORYBOOK_32_HEROES_HANDOFF_20261208.md`
