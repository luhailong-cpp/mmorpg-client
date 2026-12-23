# 风格线 7 · 仙灵人形宠画风三大名著全量 36 主角完整八方向（`Style 7 · Xianling 8-Dir / xl_`）交付说明

> **交付日期**：2026-12-18  
> **覆盖范围**：新建独立隔离风格线 **Style 7（前缀 `xl_`）**，在严格锁定原版人形宠物（`02-jiangling` / `04-guideng` / `12-yuexianshi` / `14-feierling` / `15-landuoxian` / `16-luhualing`）水彩粉彩柔细暖棕线画风的同时，彻底解耦服化道并强化名著角色一眼辨识度，完整交付 **三大名著 36 位主角 × 完整八方向（`N / NE / E / SE / S / SW / W / NW` = 288 张 `1024×1024` 透明底方向图 + 36 张 `1024×1024` 立绘）** 及 Unity 8 方向运行时与 30fps Showcase 构建管线；不修改任何永久配表 ID。

---

## 1. 全量 36 位角色名单（全员具备完整 8 方向）

- **西游记（10 位，含新增 5 位）**：
  - 既有 5 位：`xl_01_sun_wukong`（孙悟空）、`xl_04_nezha`（哪吒）、`xl_05_tieshan_gongzhu`（铁扇公主）、`xl_15_erlangshen`（二郎神）、`xl_16_sha_wujing`（沙悟净）
  - 新增 5 位：`xl_33_tang_seng`（唐僧）、`xl_34_zhu_bajie`（猪八戒）、`xl_35_baigujing`（白骨精）、`xl_36_yutu_jing`（玉兔精）、`xl_37_hong_haier`（红孩儿）
- **三国演义（13 位）**：
  - `xl_02_zhao_yun`（赵云）、`xl_06_diao_chan`（貂蝉）、`xl_09_lv_bu`（吕布）、`xl_10_guan_yu`（关羽）、`xl_11_zhuge_liang`（诸葛亮）、`xl_17_liu_bei`（刘备）、`xl_18_zhang_fei`（张飞）、`xl_19_cao_cao`（曹操）、`xl_20_sun_shangxiang`（孙尚香）、`xl_25_zhou_yu`（周瑜）、`xl_26_ma_chao`（马超）、`xl_27_huang_zhong`（黄忠）、`xl_28_sima_yi`（司马懿）
- **水浒传（13 位）**：
  - `xl_03_wu_song`（武松）、`xl_07_hu_sanniang`（扈三娘）、`xl_12_lin_chong`（林冲）、`xl_13_lu_zhishen`（鲁智深）、`xl_14_li_kui`（李逵）、`xl_21_song_jiang`（宋江）、`xl_22_wu_yong`（吴用）、`xl_23_lu_junyi`（卢俊义）、`xl_24_yan_qing`（燕青）、`xl_29_hua_rong`（花荣）、`xl_30_shi_jin`（史进）、`xl_31_qin_ming`（秦明）、`xl_32_ruan_xiaoqi`（阮小七）

---

## 2. 八方向架构与客户端改动清单

- **5 基础视角 + 3 水平镜像 = 完整 8 方向（零闪烁、小游戏 WebGL2 轻量内存）**：
  - `0=N`（北纯背）、`1=NE`（东北右后 3/4）、`2=E`（东 90° 右侧）、`3=SE`（东南右前 3/4 主母图）、`4=S`（南纯正面）独立绘制并按脚底基线与角色身高统一对齐至 `1024×1024`；
  - `5=SW`（西南）、`6=W`（西）、`7=NW`（西北）由 `SE / E / NE` 水平镜像驱动，全员 36 位完整 8 方向图均已归档于图仓 `designs/three-classics-xianling-2d-rig/xl_*/directions/`，5 基础视角与 1024 立绘已同步至 `Assets/Art/Characters/2DRig/xl_*/directions/` 与 `Assets/Resources/World/Characters/2DRig/xl_*_portrait.png`。
- **客户端运行时与编辑器升级**：
  - `Assets/Scripts/World/Qdao2DSkeletalActorController.cs`：新增 5 视角 8 方向驱动（`ConfigureEightDirectionViews` / `ResolveCanonicalDirectionView` / `SetDirection8`），完全兼容旧 2 方向骨骼零破坏；
  - `Assets/Scripts/World/QdaoBoySpriteAnimator.cs`：大世界跑图实时将 `_lastDirection`（0..7）同步至 `Qdao2DSkeletalActorController.SetDirection8`；
  - `Assets/Scripts/World/Qdao2DRigShowcaseDriver.cs`：Showcase 新增 `N/NE/E/SE/S/SW/W/NW` 罗盘切换按钮、`Q/E` 逐向旋转与 `R` 键 360° 自动旋转展示；
  - `Assets/Scripts/World/Qdao2DSkeletalRigCatalog.cs`：注册 `Style7XianlingCharacterIds`（36 角）、`IsStyle7XianlingCharacter` 与中文展示名（`仙灵·*`）；
  - `Assets/Editor/Unity2DRig/Qdao2DSkeletalRigBuilder.cs`：新增 `BuildStyle7FromCommandLine()`（菜单 `Tools/Qdao/2D Rig/Build Style 7 Xianling 36 Heroes (8 Directions @ 30fps)`）与 `OpenStyle7Xianling8DirShowcaseMenu()`（菜单 `Showcase/21` → `Assets/Scenes/World/Qdao2DRigShowcase_Style7_Xianling8Dir.unity`）；
  - `Assets/Tests/EditMode/Tianyong/QdaoClassicsPureQIntegrationTests.cs`：新增 8 方向映射与镜像切换单测 `SkeletalActorController_EightDirectionMapping_CoversAll8DirectionsAndMirrorsWestViews`。

---

## 3. 生图来源总账（108 张原图 100% 核验通过）

- **总生成数**：108 张原生透明底 PNG（36 张 `1024×1024` `SE` 主母图 + 36 张 `1536×1024` `[S+N]` + 36 张 `1536×1024` `[E+NE]`），全部附 `.generation.json` 回执；切分并补齐 3 镜像后共 **288 张 `1024×1024` 八方向成品图** + **36 张 `qa/xl_*_8dir_turnaround.png` 验收拼图** + **3 张题材总览图**。
- **实际生成通道**：108 / 108 全部为 **`OpenAI API Key（Slot 3 / sk-proj-...O_MA）`** 直连生成（`openai_images_api`，零降级）。
- **实际调用模型与画质**：`gpt-image-2.6-sunburst / max`，`background: transparent`。
- **复现命令（仓库相对路径）**：
  ```powershell
  python tools/unity_2d_rig/run_style7_xianling_8dir_pipeline.py --stage all --workers 3
  pwsh -NoProfile -ExecutionPolicy Bypass -File tools/client_compile_check.ps1
  ```
- **Unity 实测验真记录（2026-12-18）**：
  - `tools/client_compile_check.ps1`（Editor + WebGL）：`exit=0, files=914, errors=0`
  - `Unity 7000.0.0a22 -batchmode ... BuildStyle7FromCommandLine`：`ExitCode=0`，**36/36 八方向 Prefab + `Assets/Scenes/World/Qdao2DRigShowcase_Style7_Xianling8Dir.unity` 验收场景与全量 `.meta` 构建落盘**
  - `Unity EditMode (QdaoClassicsPureQIntegrationTests)`：**14/14 Passed, 0 Failed, 0 Skipped**（含 `SkeletalActorController_EightDirectionMapping_CoversAll8DirectionsAndMirrorsWestViews` 与 `Style7XianlingThreeClassics_All36HeroesHaveEightDirectionsAnd1024Portraits_AreReady`）
- **Unity 打开验收场景**：直接打开 `Assets/Scenes/World/Qdao2DRigShowcase_Style7_Xianling8Dir.unity` 点 `▶ Play`，按 `1–5` 测待机/跑/攻/施法/受击，按 `Q / E` 逐向旋转、按 `R` 键 360° 自动旋转，或直接点顶部 `N / NE / E / SE / S / SW / W / NW` 罗盘按钮验收全部 8 方向。
