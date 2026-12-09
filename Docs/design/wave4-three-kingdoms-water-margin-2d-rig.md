# 三国演义 × 水浒传 Wave 4（60 席位）2D 骨骼与 2.5D 主城 NPC 交付说明

> **交付日期**：2026-12-07  
> **范围定位**：继 Wave 3 60 席位之后，继续扩展 60 个全新三国/水浒角色席位（与 Wave 1–3 零重复）；暂不占用 `CharacterAppearance.xlsx` / `Pet.xlsx` / `Monster.xlsx` 永久配置表 ID，待目视与实机 Play 验收确认后统一入表。

## 1. 交付总览（60 席位 · 全量通过质检与测试）

| 分组 | 数量 | 动作/形态规范 | 资产目录（相对客户端仓库） | 验收场景 |
|---|---:|---|---|---|
| 可操作主角（4 风格） | 32（8 角 × 4 风格） | 30fps `idle`/`run`/`attack`/`cast`/`hit` 5 动作 + 1024×1024 头像 | `Assets/Art/Characters/2DRig/`、`Assets/Resources/World/Characters/2DRig/` | `Assets/Scenes/World/Qdao2DRigShowcase_Wave4_Heroes.unity` |
| 纯战斗灵宠 | 8（5 四足 + 2 飞翼 + 1 浮空锦鲤） | 30fps `idle`/`attack`/`cast`/`hit` 4 动作（无 `run`、Animator 无 `Run` 状态） | `Assets/Art/Pets/2DRig/`、`Assets/Resources/World/Pets/2DRig/` | `Assets/Scenes/World/Qdao2DRigShowcase_Wave4_Pets.unity` |
| 纯战斗怪物 / Boss | 8（三国 4 + 水浒 4） | 30fps `idle`/`attack`/`cast`/`hit` 4 动作（无 `run`、已接入 `Battle2DRigRenderer`） | `Assets/Art/Monsters/2DRig/`、`Assets/Resources/World/Monsters/2DRig/` | `Assets/Scenes/World/Qdao2DRigShowcase_Wave4_Monsters.unity` |
| 天墉城 2.5D 主城 NPC | 12（三国 6 + 水浒 6） | 透明单张立绘，锁定 2.5D ~24° 俯视斜角（锚定 `01-yang-biaotou.png`） | `Assets/Resources/World/Tianyong/Npcs/Sprites/33-*.png` ~ `44-*.png` | 透视叠加核验图（见美工仓 QA 目录） |

## 2. 完整 60 席位清单

### 2.1 可操作主角（8 位 × 4 风格 = 32 套，均带 30fps 跑步 + 战斗 5 动作）

- **三国（4 位）**：`25_zhou_yu`（周瑜）、`26_ma_chao`（马超）、`27_huang_zhong`（黄忠）、`28_sima_yi`（司马懿）
- **水浒（4 位）**：`29_hua_rong`（花荣）、`30_shi_jin`（史进）、`31_qin_ming`（秦明）、`32_ruan_xiaoqi`（阮小七）
- **四套风格前缀**：Style 1 `D3-CRISP HD`（无前缀）、Style 2 `Jade-Q`（`jq_`）、Style 3 `Classic Guofeng`（`cg_`）、Style 4 `Wuxia Jade`（`wxq_`）

### 2.2 纯战斗灵宠（8 只，4 战斗动作、不含 `run`）

| Rig ID | 名称 | 题材 | 骨骼模板 |
|---|---|---|---|
| `51-fire-phoenix-chick` | 赤壁小火凤 | 三国 | 飞翼模板（`40-zodiac-rooster`） |
| `52-xiliang-lion` | 西凉雪玉狮 | 三国 | 四足模板（`21-chitu-horse`） |
| `53-jiangdong-crane` | 江东小白鹤 | 三国 | 飞翼模板（`40-zodiac-rooster`） |
| `54-wei-wolf-pup` | 冢虎小墨狼 | 三国 | 四足模板（`21-chitu-horse`） |
| `55-liangshan-carp` | 水泊金锦鲤 | 水浒 | 浮空锦鲤模板（`36-zodiac-snake`） |
| `56-qingzhou-bear` | 黑风小萌熊 | 水浒 | 四足模板（`21-chitu-horse`） |
| `57-jiazhou-hound` | 清风细灵犬 | 水浒 | 四足模板（`21-chitu-horse`） |
| `58-taohua-deer` | 桃花小瑞鹿 | 水浒 | 四足模板（`21-chitu-horse`） |

### 2.3 纯战斗怪物 / Boss（8 只，4 战斗动作、不含 `run`）

- **三国**：`m09_yuan_shao`（河北盟主·袁绍）、`m10_yan_liang`（河北猛将·颜良）、`m11_meng_huo`（南蛮王·孟获）、`m12_zhu_rong`（火神后裔·祝融）
- **水浒**：`m13_gao_qiu`（殿帅太尉·高俅）、`m14_xi_menqing`（阳谷恶少·西门庆）、`m15_zhu_biao`（祝家庄悍将·祝彪）、`m16_shi_wengong`（曾头市教头·史文恭）

### 2.4 天墉城 2.5D 主城 NPC（12 位，2.5D ~24° 俯视站姿）

- **三国**：`33-tk-sunquan`（孙权）、`34-tk-guojia`（郭嘉）、`35-tk-xunyu`（荀彧）、`36-tk-luxun`（陆逊）、`37-tk-dianwei`（典韦）、`38-tk-zhenji`（甄姬）
- **水浒**：`39-wm-gudasao`（顾大嫂）、`40-wm-huyanzhuo`（呼延灼）、`41-wm-xiaorang`（萧让）、`42-wm-jindajian`（金大坚）、`43-wm-lingzhen`（凌振）、`44-wm-lizhong`（李忠）

## 3. 代码与管线改动清单

- `tools/unity_2d_rig/generate_wave4_profiles.py`：生成 48 份 Wave 4 骨骼配置 JSON（32 主角含 `run` + 8 灵宠/8 怪物仅 4 战斗动作）。
- `tools/unity_2d_rig/run_wave4_art_pipeline.py`：断点续传式生图、切图、组装与 NPC 同步管线（复用 Wave 3 稳定并发与容错机制）。
- `tools/unity_2d_rig/build_2d_rig_assets.py`：修复两处切图根因——跨格谷线切分仅在两侧均具备 `>= 0.28` 格宽且谷底 `<= 0.45 * min(left_peak, right_peak)` 时生效（杜绝误切宽单件披风）；武器格辅助特效碎块改按包围盒边缘最近距离归属（杜绝水滴错归武器）。
- `tools/tests/test_unity_2d_rig_assets.py`：新增宽披风不误切与水滴按包围盒边缘归属的回归单元测试。
- `Assets/Scripts/World/Qdao2DSkeletalRigCatalog.cs`：注册 `Wave4*` 主角/灵宠/怪物数组、集合映射与全部 48 个中文展示名（保持 Wave 1/2/3 原数组长度不变量不变）。
- `Assets/Editor/Unity2DRig/Qdao2DSkeletalRigBuilder.cs`：新增菜单 `Showcase/9..11` 与 `BuildWave4FromCommandLine()` 批处理入口。
- `Assets/Tests/EditMode/Tianyong/QdaoClassicsPureQIntegrationTests.cs`：新增 `Wave4ThreeKingdomsWaterMargin_32HeroesWithRun_8BattlePets_8BattleMonsters_And12CityNpcs_AreReady` 全链路校验。

## 4. 验收结果与复现命令

- **Python 切图单测**：`python -m unittest discover -s tools/tests -p test_unity_2d_rig_assets.py -v` → **5/5 OK**
- **客户端 C# 编译检查**：`pwsh -NoProfile -ExecutionPolicy Bypass -File tools/client_compile_check.ps1` → **`exit=0, files=869, errors=0`**
- **Unity 7000 BatchMode 构建**：`BuildWave4FromCommandLine` → **`ExitCode=0`，48/48 Prefabs + 3 套 Showcase 场景保存成功**
- **Unity EditMode 测试**：`QdaoClassicsPureQIntegrationTests` → **`4/4 Passed, 0 Failed`**（含 Wave 1/2/3/4 完整回归）
- **Unity 编辑器实机查看路径**：菜单 `Tools → Qdao → 2D Rig → Showcase → 9 / 10 / 11` 打开对应场景，点击 `▶ Play` 即可实时核验 30fps 骨骼动画与受击换脸。
- **美术原图与 127 次 OpenAI API 来源台账**：详见配套美术仓库文档 `docs/THREE_KINGDOMS_WATER_MARGIN_WAVE4_HANDOFF_20261207.md`。
