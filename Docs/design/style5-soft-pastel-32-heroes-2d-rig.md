# 风格线 5 · 温润古彩手绘 Q 版（`Style 5 · Soft Pastel / sp_`）32 主角 2D 骨骼交付说明

> **交付日期**：2026-12-07  
> **覆盖范围**：在现有 4 条主角风格线（`D3-CRISP HD` / `Jade-Q` / `Classic Guofeng` / `Wuxia Jade`）之外，新增**风格线 5 · 温润古彩手绘 Q 版（`sp_`）**，一次性覆盖 Wave 1–4 全部 **32 位名著主角**（`sp_01_sun_wukong`–`sp_32_ruan_xiaoqi`）；暂不占用永久 `CharacterAppearance.xlsx` 表 ID，待编辑器实机 Play 终审后统一入表。

## 1. 风格特征与原型锚点

- **视觉定位**：2.2–2.4 头身圆脸治愈比例、暖棕柔和手绘描边、水粉淡彩哑光着装（奶白/桃粉/浅青瓷/赭红/哑金），零霓虹与零塑料高光。
- **四类原型锚点**（均从用户提供的 5 套参考原画提取单人干净透明立绘，归档于配套美术仓 `designs/four-classics-soft-pastel-2d-rig/_style_anchor/`）：
  - `sp_anchor_female.png`（粉荷团扇少女，锚定全部女角）
  - `sp_anchor_male_cute.png`（仁德双剑刘备，锚定须髯/敦厚男角）
  - `sp_anchor_male_hero.png`（锦袍佩剑周瑜，锚定俊朗青年武将）
  - `sp_anchor_scholar.png`（羽扇星盘诸葛亮，锚定清雅文士/谋士）

## 2. 全部 32 位主角清单（均含 30fps `idle`/`run`/`attack`/`cast`/`hit` 5 动作 + 1024 头像）

- **Wave 1/2 四大名著 16 角**：`sp_01_sun_wukong`（孙悟空）、`sp_02_zhao_yun`（赵云）、`sp_03_wu_song`（武松）、`sp_04_nezha`（哪吒）、`sp_05_tieshan_gongzhu`（铁扇公主）、`sp_06_diao_chan`（貂蝉）、`sp_07_hu_sanniang`（扈三娘）、`sp_08_daji`（苏妲己）、`sp_09_lv_bu`（吕布）、`sp_10_guan_yu`（关羽）、`sp_11_zhuge_liang`（诸葛亮）、`sp_12_lin_chong`（林冲）、`sp_13_lu_zhishen`（鲁智深）、`sp_14_li_kui`（李逵）、`sp_15_erlangshen`（二郎神）、`sp_16_sha_wujing`（沙悟净）
- **Wave 3 三国水浒 8 角**：`sp_17_liu_bei`（刘备）、`sp_18_zhang_fei`（张飞）、`sp_19_cao_cao`（曹操）、`sp_20_sun_shangxiang`（孙尚香）、`sp_21_song_jiang`（宋江）、`sp_22_wu_yong`（吴用）、`sp_23_lu_junyi`（卢俊义）、`sp_24_yan_qing`（燕青）
- **Wave 4 三国水浒 8 角**：`sp_25_zhou_yu`（周瑜）、`sp_26_ma_chao`（马超）、`sp_27_huang_zhong`（黄忠）、`sp_28_sima_yi`（司马懿）、`sp_29_hua_rong`（花荣）、`sp_30_shi_jin`（史进）、`sp_31_qin_ming`（秦明）、`sp_32_ruan_xiaoqi`（阮小七）

## 3. 代码与展示场景接入

- `tools/unity_2d_rig/generate_style5_profiles.py`：复用已校准的 `wxq_01..32` 骨骼布局，生成 32 份 `sp_01..32.json` 配置。
- `tools/unity_2d_rig/run_style5_art_pipeline.py`：断点续传式 Style 5 原画、四格拆件与打包同步管线。
- `Assets/Scripts/World/Qdao2DSkeletalRigCatalog.cs`：新增 `Style5SoftPastelCharacterIds`（32 角）、`IsSoftPastelCharacter()` 及全部 32 个 `古彩·*` 展示名，并自动并入 `AllPureSkeletalCharacterIds`（全量 176 套纯 2D 骨骼主角外观）与 `QdaoCharacterCatalog`。
- `Assets/Editor/Unity2DRig/Qdao2DSkeletalRigBuilder.cs`：新增两套验收场景与批处理入口 `BuildStyle5FromCommandLine()`：
  - `Tools → Qdao → 2D Rig → Showcase → 12` → `Assets/Scenes/World/Qdao2DRigShowcase_Style5_SoftPastel.unity`（Style 5 全员 32 角同屏 8×4）
  - `Tools → Qdao → 2D Rig → Showcase → 13` → `Assets/Scenes/World/Qdao2DRigShowcase_FiveStyleCompare.unity`（**五风格同屏对照 5×5**：貂蝉 / 赵云 / 诸葛亮 / 刘备 / 周瑜 每行横排对比 5 套风格）
- `Assets/Tests/EditMode/Tianyong/QdaoClassicsPureQIntegrationTests.cs`：新增 `Style5SoftPastelGuofeng_All32HeroesWithRunAnd1024Portraits_AreReady`。

## 4. 验收记录

- **全量 416 张部件碎块扫描**：`416/416, SLIVERS=0`
- **客户端 C# 编译检查**：`exit=0, files=869, errors=0`
- **Unity 7000 BatchMode 构建**：`BuildStyle5FromCommandLine` → `ExitCode=0`，32/32 Prefab + 2 套 Showcase 场景保存成功
- **Unity EditMode 测试**：`QdaoClassicsPureQIntegrationTests` → **`5/5 Passed, 0 Failed`**（含 Wave 1/2/3/4 与 Style 5 全回归）
- **OpenAI API 80 项来源台账**：配套美术仓库 `docs/STYLE5_SOFT_PASTEL_32_HEROES_HANDOFF_20261207.md`
