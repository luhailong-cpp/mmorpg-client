# 2D 纸片骨骼八方向角色制作与防踩坑硬规范（全项目通用）

> **生效日期**：2026-12-18（负责人定版并要求永久固化）  
> **适用范围**：所有 2.5D 国风 RPG / 四大名著（《西游记》《三国演义》《水浒传》《封神演义》）角色、人形灵宠与人形怪物的设计稿生成、8 方向拆件、Unity 2D 骨骼绑定与 30fps 动画管线。  
> **前置参考 Skill**：`create-game-assets`、`sprite-gen`、`spine-animation-ai`（本地均已安装）。

---

## 1. 不可动摇的技术路线与流程铁律

1. **锁死 Unity 2D 纸片骨骼方案（禁止擅自改为整图逐帧序列帧）**：
   - 全量角色统一使用 Unity 原生 `com.unity.2d.animation`（`SpriteSkin` + `SpriteLibrary`/`SpriteResolver` + 30fps Hermite `AnimationClip`），保住微信/抖音小游戏 WebGL2 内存红线与 1024px 高清锐度。
2. **先出设计稿 → 2 人样板实机验收 → 再批量铺开**：
   - 严禁跳过审定设计稿直接盲切骨骼；严禁未经 2 人样板实机验证就直接批量跑 30–50 人消耗额度。
   - 新角色阵容按四大名著扩编（目标 50+ 核心人物，覆及西游/封神/三国/水浒重点神佛将领）。
3. **24° 黄金 2.5D 俯视视角锁死**：
   - 所有角色设计稿与 5 基准方向必须锁定 **`24° 黄金 2.5D 斜俯视`**（对齐大世界主城地面透视与 `GroundDiscAspect = 0.66` 脚底暖褐椭圆投影，详规见 `mmorpg-client/Docs/design/character-3d-to-2d-sprite-pipeline.md`），严禁出现 `0°` 平视横版贴纸感。
4. **大世界 8 方向跑步 vs 战斗严格仅 2 方向**：
   - **大世界跑动**：完整 8 方向（画 `N / NE / E / SE / S` 5 个基准方向，水平镜像得 `SW / W / NW`）。
   - **战斗动作（`attack / cast / hit`）**：严格只做 **2 个方向**——`SE`（敌方左上朝右下）与 `NW`（友方右下朝左上，即 `NE` 水平镜像）；`E / S / N` 仅保留 `idle + run`，省内存零冗余。

---

## 2. 参考图与画风防漂移规则（源自 `create-game-assets` + `sprite-gen`）

1. **画风技法与服化道必须物理隔离**：
   - 参考原版人形宠（`02-jiangling` / `04-guideng` / `12-yuexianshi` / `14-feierling`）时，**只锁技法**（水彩粉彩柔细暖棕线、通透大眼、2.4–2.5 头身比），**严禁把参考图的青白广袖、仙女飘带、白花发饰带到名著角色身上**；历史题材（三国/水浒）严禁出现道家太极符。
2. **始终回锚原始审定种子图（Seed Anchor），严禁拿纯侧身旧模板带偏斜角**：
   - 拆 `SE / NE` 骨骼部件时，**只传该角色自己审定的 `dir_SE.png` / `dir_NE.png`**，**严禁传入 `01_ice_sword_girl/sheet_a_core_parts.png` 等纯 90° 侧身模板**——否则 `SE / NE` 会被拉偏成正侧身，导致 `NE / SE / SW / NW` 看着都像正东/正西。

---

## 3. 转 2D 骨骼 7 大历史血泪坑与强制门禁（严禁再犯）

| 编号 | 历史踩坑现象 | 实测根因 | 强制防错门禁（下次必须遵守） |
|---|---|---|---|
| **P1** | **全方向身体不协调（头大身短、腿短脚细、披风拖到脚踝、人物偏离脚底阴影）** | ① 硬套 `01_ice_sword_girl` 固定尺寸表，把躯干砍短 40%、双腿砍短 32%、双臂砍短 42%；② 宽披风把整体图像质心拉偏，导致躯干偏离 `x=512` 阴影中心 70–118px | **强制启用 `spine-animation-ai` 的 SIFT + FLANN + RANSAC 相似变换（`cv2.estimateAffinePartial2D`）**（已内置于 `tools/unity_2d_rig/run_style7_8dir_skeletal_pipeline.py` 的 `_sift_align_layout_to_design`），将每个拆件反向锁回各自 `dir_{N,NE,E,SE,S}.png` 真实像素尺寸与关节位置；解算后按 `512 - torso_cx` 全局居中对齐脚底投影（`S/N` 锁死 `Bone_Head.x = 512` 且双靴平齐着地）。 |
| **P2** | **头部分离 / 长马尾拉偏 42px / 高发冠压胸 / 肩甲悬空** | ① 仅用轮廓最大内切圆求 `cx` 会被单侧长发/马尾拉偏 40+ px（导致脸偏离衣领中线）；② 仅用内切圆底算下巴会被高冠拉高 65px 压胸；③ `Bone_Head` 高于 `torso_top` 会露白色颈缝 | **强制三步精准锚定（`_analyze_head_chin_and_skull`）**：① 正面/正斜角（`S / SE`）用**下半区肤色质心（`skin_cx`）**锁死鼻梁与下巴正中（零马尾偏心，背面回落最大内切圆）；② 沿 `cx ± 14% r` 窄竖带扫描真正下巴底沿；③ **强制 `Bone_Head.y >= torso_top + 26px` 硬叠合领口**，双肩收紧至 `0.24–0.34 * torso_w`。 |
| **P3** | **NE / SE / SW / NW 像东西跑、正背面像木偶踢正步或腿被压扁失真** | ① 共用横版曲线；② `boneScale` 压扁靴子失真；③ 躯干摆幅过大、双臂笔直下垂贴腿、长枪藏在肩后 | **严禁 `boneScale` 缩放压缩（全件 1.0× 刚性清晰原画）**，全面对齐本项目原版 `QdaoOriginalRosterV13/01_ice_sword_girl/walk/{N,NE,E,SE,S}` 步态规律：上身与头部沉稳端正（`S/N` 躯干 `±1.6°`、头 `∓0.8°`；`E/SE/NE` 前倾 `-3.5°~-5.5°`），正背面双臂微外展 `±14°` 上下自然泵摆、主武器清晰持于手侧外展、前脚落 `-8px`/后脚利落收抬 `+36px`（零折膝、零压扁）。 |
| **P4** | **侧跑大腿脱离骨盆悬空、步态生硬像摆棍** | 跑步曲线给 `Bone_LegFront / Bone_LegBack` 写了 `±58px` 超大水平髋部偏移，直接把大腿拉出腰胯外 | 侧跑 `E` 的髋部水平位移严格限制在 **`±12px` 以内**，依靠 8 相位标准蹬地/缓冲/推进/腾空角度 + 2 骨 `SpriteSkin` 屈膝表现跨步。 |
| **P5** | **多余悬浮勋章 & 武器放大斜切截断** | 旧 `sheet_b` 右下格硬塞了法印勋章；单武器时 AI 易斜画撑满格子导致枪头/棍尾被裁且按高度等比放大 2 倍 | 删掉武将无关 `prop_*` 悬浮勋章；Prompt 明确要求武器**垂直完整居中留白**；打包器内置宽高比护栏（`width > height * 0.55` 自动复用该角色最完整竖直 `weapon_main.png`）。 |
| **P6** | **Unity 重建后腿部拉变形 / Showcase 点 Play 跳登录页 / WebGL 编译红** | ① 腿部 PNG 变尺寸后旧 `SpriteSkin` 仅判 `bones.Length == 2` 跳过网格重建；② `AppBootstrap` 未跳过 Showcase；③ `NpcArtShowroom` 为 Editor 类型未包 `#if UNITY_EDITOR` | ① `Qdao2DSkeletalRigBuilder.ConfigurePartSpriteImporter` 必须校验 `importerUpToDate` 与髋骨坐标容差 `1.5px`，尺寸变化强制重建 `SpriteSkin`；② `AppBootstrap.IsOfflinePreviewOrShowcaseScene()` 必须用 `#if UNITY_EDITOR` 隔离编辑器类型；③ 每次改 C# 必须跑通 `tools/client_compile_check.ps1 -Platform Editor` **与** `-Platform WebGL` 双端 0 errors。 |
| **P7** | **只看单张静图就宣称完成，进真地图才露馅** | 未做「原设计稿 vs SIFT 骨骼 vs 跑步」同屏对照，未进真地图检查 24° 俯视与投影 | 每次样板交付**必交三行 1:1 对照图（`DESIGN` / `SIFT-RIG` / `RUN#0`）并逐格目检**，并通过 `Tools → Qdao → 2D Rig → Play Style 7 8-Dir ... in Tianyong City` 进天墉城真地图实机跑图确认。 |

---

## 4. 一键复用命令（仓库相对路径）

```powershell
# 1. 生成设计稿（SE 主图 + 5 基准方向 + 8 方向图，全部走 OpenAI API Key / gpt-image-2.6-sunburst max）
python tools/unity_2d_rig/run_style7_xianling_8dir_pipeline.py --stage masters_se --workers 3 --only <ids>
python tools/unity_2d_rig/run_style7_xianling_8dir_pipeline.py --stage dirs8 --workers 3 --only <ids>

# 2. 拆件 + SIFT 1:1 反推装配 + 5 套独立 30fps 方向曲线打包并同步至 Unity
python tools/unity_2d_rig/run_style7_8dir_skeletal_pipeline.py --stage all --workers 2 --only <ids>

# 3. 双端编译门禁（Editor + WebGL 必须均 0 errors）
pwsh -NoProfile -ExecutionPolicy Bypass -File tools/client_compile_check.ps1 -Platform Editor
pwsh -NoProfile -ExecutionPolicy Bypass -File tools/client_compile_check.ps1 -Platform WebGL
```

---

## 5. Plan A 商用级 2D 纸片骨骼定版门禁（2026-12-18 赵云实机验收通过）

1. **三态手绘步态 `SpriteSwap` + 零双脚平站停顿**：
   - `S / N / E` 各自出 2 张 `3×2` Plan A 拆件表：分离上胸 `torso` 与独立下摆 `skirt_front`、弯肘跑步双臂（~75°–85°）、以及手绘三态腿部槽位（`S` 前迈/屈膝抬腿，`N` 迈步/勾脚露鞋底，`E` 伸展/65° 屈膝收腿），由 Unity 原生 `AnimationClip` `PPtrCurve("m_Sprite")` 驱动（零运行时开销、零 `boneScale` 压扁）。
   - `S / N` 严禁出现“双脚同时平站”的走路停顿帧；全 8 方向统一冲刺步频 **`0.467s`**，360° 转向保留 `Animator` `normalizedTime`（零断步）。
2. **全 8 方向统一尺寸 + 物理接地锁（零分方向缩放）**：
   - 严禁对任何方向施加 `localScale` / `boneScale` 或单独放大头部；打包器通过 `_normalize_rig_height_and_ground` 将全 5 基础朝向（8 方向）按等比对齐至统一 **`845 px`（±6 px）** 与静息 **`0.0 px`** 影心落点（`feetGroundY = 945`），再经 `_ground_run_clip_to_shadow` 确保每步支撑帧靴底 **`0.0 px`** 踩实影心、仅 2 帧短暂腾空 **`9.0 px`**（杜绝 `69–86 px` 浮空）。
3. **全向手部与低位持枪护栏**：
   - `S / N` 肩位移严格 `≤ 8 px` 锁紧胸甲（不脱肩、手不抬过耳）；`E / SE` 摆臂控制在胸腰自然位并反向稳枪；`NE / NW` 压低持枪臂基础角 `-42°`、握点中置 `pivot.y = 0.42`、枪角 `-58°` 防止跑图高举过头；同时内置**脏臂去武器护栏**与 **`SE/NE` 重复马尾 `cape_scarf` 自动剔除护栏**。
4. **单角色端到端一键 Plan A 入口（全 200 位名著角色通用，每角 1 个独立 Agent 并发分波次）**：
   ```powershell
   python tools/unity_2d_rig/run_style7_plan_a_pro_rig.py --stage full --only <cid> --qa-out <qa_dir>
   ```
