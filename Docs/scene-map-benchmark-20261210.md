# 《五行奇谈》门禁二：场景与高清地图商业级成品标杆对账及验收报告（2026-12-10）

> 对应总控蓝图：`docs/design/wuxingqitan-90pt-production-blueprint-20261210.md`
> 对应质量门禁：`docs/rules/game-production-quality-gates.md`、`docs/rules/2d-map-linear-camera-and-motion-clarity.md`、`F:\work\image\AGENTS.md`（零光污染红线）
> 并行窗口写边界：`Assets/Scripts/World/CurrentMaps/`、`Assets/Scripts/World/Occlusion/`、`Assets/Resources/World/Shaders/`、`Docs/scene-map-benchmark-20261210.md` 及对应地图/渲染单测。

---

## 一、19+ 张高清地图（`MAPS.md` 全量 + 增量 HD 交付）逐图对账

截至本轮核对，客户端 `Assets/Resources/World/QdaoMaps20261102/catalog.json` 共激活 **52 张**正式交付地图（均已通过资源目录对齐；`52/52` 均有 `walkmask.txt` 且双外观掩码哈希一致）。同时，客户端本地 WIP 工作树相比 `HEAD`（`642bf1f70`）存在 **7 张**被移出 `catalog.json` 的历史地图（保留 WIP 未改动：`biyuan-water-palace`、`luting-ferry`、`guideng-market`、`yunxiao-palace`、`yunqi-island`、`map08001`、`map11005`）。

### 1. `F:\work\image\handoffs\map-checkpoints-20261203\MAPS.md` 全量 19 图逐图对账总表

> 说明：默认顶视相机 `ortho=24`、1080p 渲染口径下，Nyquist 缩采率 $F = \frac{\text{PPU} \times 2 \times 24}{1080}$。$F > 1.25$ 由 `ddx/ddy` 分片自适应盒滤（1× / 2×2 / 3×3 / 4×4）自动消除无 Mipmap 下的移动闪烁与欠采样发虚；所有采样均按 `_MainTex_ST` 半纹素内缩防止切片渗边。

| # | 图仓原名 / 交付目录 | 客户端 `key` / `sceneId` | 客户端版本 `revision` | 外观 | 图仓 / 客户端有效分辨率 | 分片网格 / 总览尺寸 | Alpha / 格式 | PPU ($u^{-1}$) | $F@24$ | 接入状态、规范匹配与缺口分析 |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | `01000` 揽仙镇（`pc01000-lowland-hd16x-20261202`） | `map01000` / `1000` | `pc01000-lowland-near-detail-v2-20261204` | `spring`, `mid-autumn` | `40000×24652` / `40000×24652` | `20×13@2048` (260) / `5120×3328` | `RGB24` (`hasAlpha=false`) | `129.87` | `5.77` | **已接入并匹配 HD16x**。触发 3×3/4×4 `ddx/ddy` 盒滤；缺口：图仓 `overlay/index.json` 中秋摊位叠加层 `[8268,12776,4136,2556]` 及 `occlusion.json` 尚未挂接。 |
| 2 | `04000` 官道南（`pc-04000-festivals-hd4x-20261202`） | `map04000` / `4000` | `pc04000-hd4x-20261202-v001` | `spring`, `mid-autumn` | `14336×16384` / `14336×16384` | `7×8@2048` (56) / `3584×4096` | `RGB24` (`hasAlpha=false`) | `64.00` | `2.84` | **已接入并匹配 HD4x**（已兼容 `renderFullCanvas`）；缺 `occlusion.json`。 |
| 3 | `07000` 风月谷（`pc-07000-windmoon-hd-20261202`） | `map07000` / `7000` | `pc07000-hd4x-20261202` | `spring`, `mid-autumn` | `16980×14065` / `16980×14065` | `9×7@2048` (63) / `2304×1792` | `RGB24` (`hasAlpha=false`) | `64.00` | `2.84` | **已接入并匹配 HD4x**（另春 #255 花坛已独立接入为 `windmoon-garden` `sceneId=35`）；缺 `occlusion.json`。 |
| 4 | `08000` 太极平台（`pc08000-taiji-hd4x-20261202`） | `map08000` / `8000` | `pc08000-taiji-hd4x-20261202` | `spring`, `mid-autumn` | `8192×6144` / `8192×6144` | `8×6@1024` (48) / `2048×1536` | `RGB24` (`hasAlpha=false`) | `42.67` | `1.90` | **已接入并匹配 HD4x**。图仓另有中秋 #264 备选外观，现行 `catalog` 仅绑定单一 `mid-autumn`；缺 `occlusion.json`。 |
| 5 | `19000` 雪景宫门（`pc-19000-festivals-hd4x-20261202-v001`） | `map19000` / `19000` | `pc19000-hd4x-20261202-v001` | `spring`, `mid-autumn` | `7094×7094` / `7094×7094` | `7×7@1024` (49) / `2048×2048` | `RGB24` (`hasAlpha=false`) | `44.34` | `1.97` | **已接入并匹配 HD4x**；缺 `occlusion.json`。 |
| 6 | `23000` 水港古城（`pc-23000-hd-v003`） | `map23000` / `23000` | `pc23000-hd-20261202-v003` | `spring`, `mid-autumn` | `22640×28300` / `22640×28300` | `12×14@2048` (168) / `3072×3584` | `RGB24` (`hasAlpha=false`) | `128.00` | `5.69` | **已接入并匹配**（客户端已将流送预算扩至桌面 36/移动 12，上限扩至 288 格）；缺 `occlusion.json`。 |
| 7 | `23007` 海岸阶地（`pc-23007-hd4x-20261202-v003`） | `map23007` / `23007` | `pc23007-hd4x-v003-495-492` | `spring`, `mid-autumn` | `16000×20000` / `16000×20000` | `8×10@2048` (80) / `1024×1280` | `RGB24` (`hasAlpha=false`) | `64.00` | `2.84` | **已接入并匹配 HD4x**（#495/#492；图仓备选 #493 未并入同槽位）；缺 `occlusion.json`。 |
| 8 | `24000` 水田土路（`pc24000-rice-trail-hd4x-20261202`） | `map24000` / `24000` | `festival24000hd4xnf1s499m496` | `spring`, `mid-autumn` | `14336×12720` / `14336×12720` | `7×7@2048` (49) / `2048×2048` | `RGB24` (`hasAlpha=false`) | `93.09` | `4.14` | **已接入并匹配 HD4x**（#499/#496；#497 为图仓备选）；触发 4×4 `ddx/ddy` 盒滤；缺 `occlusion.json`。 |
| 9 | `40140` 太极殿群（`pc40140-selected-hd4x-20261202`） | `map40140` / `40140` | `pc40140-hd4x-20261202` | `spring`, `mid-autumn` | `8622×5838` / `8622×5838` | `9×6@1024` (54) / `1536×1024` | `RGB24` (`hasAlpha=false`) | `64.00` | `2.84` | **已接入并匹配 HD4x**（#643/#639）；缺 `occlusion.json`。 |
| 10 | `50001` 苍梧林径（`pc50001-spring-668-20261202-10400x7776-v003`） | `map50001` / `50001` | `pc50001-spring-hd4x-20261204-v004` | `spring`（单外观） | `10400×7776` / `10400×7776` | `12×8@1024` (96) / `1536×1024` | `RGB24` (`hasAlpha=false`) | `64.00` | `2.84` | **已接入并匹配 HD4x**；缺口：按原选图仅含 `spring` #668，**缺少 `mid-autumn` 外观**，且无 `occlusion.json`。 |
| 11 | `60000` 双殿（`pc60000-double-halls-hd4x-20261202`） | `map60000` / `60000` | `pc60000-double-halls-hd4x-close-detail-20261204` | `spring`, `mid-autumn` | `8192×6144` / `8192×6144` | `8×6@1024` (48) / `2048×1536` | `RGB24` (`hasAlpha=false`) | `51.20` | `2.28` | **已接入并升级至 12/04 近景修补版**；缺 `occlusion.json`。 |
| 12 | `赤陶集`（`original-chitao-market-20261203`） | `chitao-market` / `33` | `chitao-market-hd4x-20261204` | `spring`, `mid-autumn` | `9600×7200` / `9600×7200` | `10×8@1024` (80) / `2560×2048` | `RGBA32` (`hasAlpha=true`) | `64.00` | `2.84` | **已接入并匹配 HD4x**（由 12/03 暂停稿补全成图后于 12/04 接入，走 `CurrentMapUnlitTransparent` 透明流送）；缺 `occlusion.json`。 |
| 13 | `叠云关`（`original-dieyun-pass-20261203`） | `dieyun-pass` / `31` | `dieyun-pass-hd4x-20261203` | `spring`, `mid-autumn` | `9192×7400` / `9192×7400` | `9×8@1024` (72) / `2304×2048` | `RGBA32` (`hasAlpha=true`) | `64.00` | `2.84` | **已接入底图并匹配**；缺口：图仓 `foreground/` 存在 4 张双节山门前景切图（`spring/midautumn-lower/upper-gate.png` + `gate-traces.json`），客户端**尚未转化为 `occlusion.json` 或前景精灵**。 |
| 14 | `归元城`（`current-main-city` 重建纯 Q 版） | `main` / `1` | `rebuild-20261204-hd4x-pure-q` | `spring`, `mid-autumn` | `40960×20480`（纯 Q 重建） | `20×10@2048` (200) / `8192×4096` | `RGB24` (`hasAlpha=false`) | `128.00` | `5.69` | **已接入纯 Q HD 版**（替代旧暂停 `0/200` 版）；PPU 128 依赖 3×3/4×4 盒滤；缺口：暂缺 `occlusion.json`；本轮已接入运河微光水波、飘散微尘与 NPC 投影。 |
| 15 | `鹭汀渡`（`MAPS.md` 标记缺 `designs/original-luting-ferry-20261203`，卷在 `local-volumes/luting-ferry`） | `luting-ferry` / `32`（`HEAD` 曾接入，**WIP 已移除**） | `HEAD`: `luting-ferry-v003-20261204` | `HEAD`: `spring`, `mid-autumn` | `HEAD`: `7680×4320` | `HEAD`: `8×5@1024` / `2048×1280` | `RGB24` (`hasAlpha=false`) | `64.00` | `2.84` | **关键缺口（WIP 删除待确认）**：`HEAD` 已接入 `sceneId=32`，但客户端当前 WIP 从 `catalog.json` 移出了 `luting-ferry`（及另 6 张图），图仓 `designs/` 亦缺独立接续目录。 |
| 16 | `map13` 桃柳林（`named-map13-hd4x-20261202`） | `taoliu-forest` / `25` | `taoliu-forest-hd4x-20261202` | `spring`, `mid-autumn` | `8968×5612` / `8968×5612` | `9×6@1024` (54) / `4608×3072` | `RGB24` (`hasAlpha=false`) | `64.00` | `2.84` | **已接入并匹配 HD4x**；缺 `occlusion.json`。 |
| 17 | `map15` 轩辕坟一层（`named-map15/...hd4x-20261202-v001`） | `xuanyuan-tomb-f1` / `10` | `xuanyuan-tomb-f1-hd4x-20261202-v001` | `spring`, `mid-autumn` | `8854×5686` / `8854×5686` | `10×6@1024` (60) / `3840×2304` | `RGBA32` (`hasAlpha=true`) | `51.20` | `2.28` | **已接入并匹配 HD4x**；缺 `occlusion.json`。 |
| 18 | `map16` 轩辕坟二层（`pc-selected-map16-xuanyuan-tomb2-hd4x-20261202-v002`） | `xuanyuan-tomb-f2` / `11` | `xuanyuan-tomb-f2-hd4x-20261202-v002` | `spring`, `mid-autumn` | `9064×5556` / `9064×5556` | `9×6@1024` (54) / `3072×2048` | `RGB24` (`hasAlpha=false`) | `51.20` | `2.28` | **已接入并匹配 HD4x**；缺 `occlusion.json`。 |
| 19 | `map17` 轩辕坟三层（`named-map17/detail-2x-20261202-v004`） | `xuanyuan-tomb-f3` / `22` | `xuanyuan-tomb-f3-hd4x-20261202-v004` | `spring`, `mid-autumn` | `8814×5714` / `8814×5714` | `10×6@1024` (60) / `4095×2457` | `RGBA32` (`hasAlpha=true`) | `51.20` | `2.28` | **已接入并匹配 HD4x**（10 列规整对齐满足方形格契约）；缺 `occlusion.json`。 |

### 2. 补充 HD 交付与遗留地图对账摘要

除上述 `MAPS.md` 19 图外，客户端已同步接入 11 张额外 HD4x/8x/16x 地图并保留旧 `Tianyong` 前景 NPC 静态资产：
- **额外高精度地图（均已在线启用，均缺 `occlusion.json`）**：
  - `map01007`（`28288×17434`, `14×9@2048`, `PPU=126.29`, $F@24=5.61$）
  - `map03000`（`12445×12445`, `7×7@2048`, `PPU=90.51`, $F@24=4.02$）
  - `map06000`（`8968×5612`, `10×6@1024`, `PPU=64.00`, $F@24=2.84$）
  - `map08100`（`8866×5690`, `10×6@1024`, `RGBA32`, `PPU=51.20`, $F@24=2.28$）
  - `map08200`（`9058×5556`, `10×6@1024`, `RGBA32`, `PPU=51.20`, $F@24=2.28$）
  - `map09000`（`11320×10188`, `6×5@2048`, `PPU=28.30`, $F@24=1.26$）
  - `map15000`（`7680×9192`, `8×10@1024`, `RGBA32`, `PPU=64.00`, 仅 `spring`）
  - `map14-courtyard`（`8192×6144`, `8×6@1024`, `PPU=42.67`, $F@24=1.90$）
  - `windmoon-garden`（`16980×14065`, `9×7@2048`, `PPU=64.00`, 仅 `spring`）
  - `waterfall-town`（`10000×6163`, `10×7@1024`, `PPU=32.00`, $F@24=1.42$）
- **贴图导入规范抽样审计（208 份 `.png.meta` 抽检）**：
  - `mipmapEnabled`: **0/208** 开启（100% 遵循无 mipmap 契约，避免接缝渗色）。
  - `filterMode`: **208/208** 均为 Bilinear（0 个 Point）；`wrapMode`: **208/208** 均为 Clamp。
  - **发现异常（2/208）**：`wuming-town/.../tiles/r01_c02.png.meta` 与 `waterfall-town/.../tiles/r01_c01.png.meta` 中 `textureCompression != 0`（属于只读地图目录内历史 `.meta`，未越权修改，记录待导入器重扫全目录修复）。
- **低 PPU 地图风险记录**：`canglan-harbor`（`PPU=11.08`, $F@24=0.49$）、`qinglan-town`（`PPU=13.30`, $F@24=0.59$）、`xuanchao-marsh`（`PPU=13.65`, $F@24=0.61$）、`yunyin-estate`（`PPU=16.00`, $F@24=0.71$）、`linghe-ferry`（`PPU=17.65`, $F@24=0.78$）、`island`（`PPU=19.20`, $F@24=0.85$）在默认近镜下低于 1:1 纹素密度，放大采样清晰度偏软，需后续立项 HD4x 翻新。
- **WIP 移除清单（保留现场未改动）**：`biyuan-water-palace` (`sid=5`)、`yunxiao-palace` (`8`)、`guideng-market` (`9`)、`yunqi-island` (`26`)、`map11005` (`11005`)、`luting-ferry` (`32`)、`map08001` (`8001`) 已被前置 WIP 从 `catalog.json` 移除，本窗口严守 WIP 红线未恢复/回退。
- **旧版 `Tianyong` 目录**：`Assets/Resources/World/Tianyong/Npcs/`（23 位静态 NPC 贴图 + `placements.json`）仅服务于离线旧版 `TianyongPaintedCity`，`TianyongMapConfig` 已退役且不注入 `QdaoMaps20261102` 地图。

---

## 二、线性跟镜、`ddx/ddy` 防发虚与三层明暗分离改造清单

### 1. 线性相机跟随与无 Mipmap `ddx/ddy` 防发虚复核
- **线性跟随**：`TianyongCameraController` 已严格执行 `_focus = TargetFocus(_camera.orthographicSize)`（零 `SmoothDamp` 指数阻尼拖尾与滞后）；`TianyongCameraControllerTests.Follow_AtRunSpeed_TracksLinearlyWithoutLagOrPostStopDrift` 已提供定量护栏。
- **防移动闪烁发虚 Shader 与流送预算**：
  - `CurrentMapUnlitOpaque.shader` 与 `CurrentMapUnlitTransparent.shader`（均为单变体 URP HLSL、`#pragma target 3.0`、`CBUFFER_START(UnityPerMaterial)`）已落实基于 `ddx(uv)/ddy(uv)` 的 **1× ($\le1.25$) / 2×2 ($\le3.6$) / 3×3 ($\le6.2$) / 4×4 ($>6.2$) 自适应双线性盒滤**，并将采样严格钳制至 `[uvMin, uvMax]`（`_MainTex_ST` 与半纹素内缩），透明版采用预乘权重累加后还原，避免边缘黑边。
  - `CurrentMapTileStreaming` 采用桌面 36 / 紧凑端 12 驻留上限、`MaxConcurrentLoads = 4`、运动方向 Lead 预取与六边形网格零 GC 视野查询，配合全图唯一 `MaterialPropertyBlock` / 复用池。

### 2. 场景三层明暗分离、投影补齐与克制动态氛围（零光污染）

> 全程恪守 `F:\work\image\AGENTS.md`：柔和明亮日景、零 Bloom/全屏光雾/过曝，不破坏地图碑文路牌与人物面部清晰度。

| 模块 / 文件路径 | 改动内容 | 核心视觉与工程设计 |
|---|---|---|
| `Assets/Resources/World/Shaders/CurrentMapUnlitOpaque.shader` | 在 `UnityPerMaterial` CBUFFER 中新增地面分级调色参量（`_GroundSaturation` / `_GroundContrast` / `_GroundBrightness` / `_GroundTint`），默认值保持中性 `1.0` | 通过 Rec.709 亮度计算仅对显式调用分级的地面 Quad 与 Tile 适度收敛对比度与饱和度（`spring`: 饱和 `0.88` / 对比 `0.94` / 亮度 `0.96` 暖纸白；`mid-autumn`: `0.86` / `0.94` / `0.945` 清朗冷青），保留 `ddx/ddy` 清晰度且绝不软化地面字牌 |
| `Assets/Resources/World/Shaders/CurrentMapUnlitTransparent.shader` | 同步新增完全中性默认值的 `_Ground*` 分级属性并在 `frag` 中按直线 RGB 应用 | 确保 `dieyun-pass` / `chitao-market` / `xuanyuan-tomb-f1` 等透明高清地面获得与不透明地图一致的明暗压稳效果，同时**保持 `SkillFx` 与 `TianyongPaintedForeground` 调色完全不受影响** |
| `Assets/Scripts/World/CurrentMaps/CurrentMapSurfaceMaterial.cs` | 新增 `ApplyGroundLayerSeparation(Material, string appearance)`；并在 `CurrentMapBuilder.Build` 与 `CurrentMapTileStreaming.CreateQuad` 对底图与流式分片启用 | 复用现有材质构建与缓存池路径，不引入多余 DrawCall |
| `Assets/Resources/World/Shaders/ActorOcclusionSprite.shader` & `.mat`、`ActorForegroundSprite.shader`（新增） | 为前景角色/NPC/宠物补充克制前景锐度/鲜明度提升（`Saturation=1.07, Contrast=1.06, Brightness=1.02`）；提供单图整立绘专属 `_ContourStrength=0.24` 安全内缘墨线轮廓 | **细节防护**：1) 无遮挡的 52 张现行地图采用单 Pass `ActorForegroundSprite`，节省移动/WebGL2 一半片元开销；2) **多部件 2D 骨骼角色（`QdaoBoySpriteAnimator` / 骨骼宠物）禁用内部轮廓线**（`_ContourStrength=0`），防止四肢接缝出现黑线；3) 内缘轮廓不向 Quad 外扩，零贴图截断黑边 |
| `Assets/Scripts/World/Occlusion/MapOcclusionRenderer.cs` | 在 `SyncSpriteMaterial` 新增解耦静态委托 `ForegroundMaterialResolver`（仅当不存在深度遮挡且挂载活跃 `CurrentMapAtmosphere` 时启用） | 彻底避免与 `GuiyuanCityNpcActor` / `QdaoBoySpriteAnimator` 每帧 `LateUpdate` 抢夺切换材质导致的 SRP Batcher 抖动 |
| `Assets/Scripts/World/CurrentMaps/CurrentMapAtmosphere.cs`（新增） | 挂接至每张通过 `CurrentMapBuilder.Build` 构建的地图根节点：1）延迟挂载云影层（保证 `Build` 后立即 `childCount == 2`）；2）经像素坐标核实的水波微光层；3）单网格零 GC 飘尘/花瓣微粒；4）为缺失脚底投影的 `GuiyuanCityNpcActor`（专属立绘）与 `QdaoPetSpriteAnimator`（静态/骨骼宠物）按合围 `Bounds`（`center.x`, `min.z + 0.16f`, `minOrder - 2`）自动补齐柔和暖褐椭圆投影 | **严格工程约束**：1) 云影使用世界坐标噪声 `posWS.xz` 漂移，相机移动时不粘屏幕，80%+ 晴朗透光（`spring alpha=0.082` / `mid-autumn alpha=0.090`）；2) 水波仅投放至像素坐标实测验证的 `main` 运河 / `hefeng-water-pavilion` / `map01000` / `village` 开放水域并带椭圆软羽化（`alpha <= 0.14`），绝不误闪屋顶；3) 微粒使用普通透明混合（非 Additive，桌端 22 颗 / 移动与 WebGL2 12 颗，尺寸 `0.36–0.85`，`alpha=0.42–0.44`），完全避免光污染；4) 绝不给已有 `"shadow"` 的主角重复加阴影，投影色 `Color(0.15, 0.11, 0.08, 0.62)`；5) `[ExecuteAlways]` 保障编辑与运行态 `Dispose()` / `OnDestroy()` 完整恢复原材质并释放所有自有纹理/网格/材质 |
| `Assets/Resources/World/Shaders/BattleArenaAtmosphere.shader`（新增，交接清单） | 为 `BattleUiRoot` 背景图预留单变体 UI 氛围 Shader（低饱和/低对比背景压稳 + 下方溪流区域颜色门控微动波光 + 稀疏斜向日光微粒） | 因窗口写边界严禁修改 `Assets/Scripts/UI/Ugui/Battle/`，已将 WebGL2 兼容 Shader 就位于 `Resources/World/Shaders/BattleArenaAtmosphere`，供战斗窗口按需挂载至 `BattleArenaArt` `Image.material` |

---

## 三、实测编译、单测、真机 GPU 截图与 `visual-scorecard` 验收结果

### 1. 编译、单测与 GPU 实帧核验明细（全部在最终代码后实跑）

| 核验项 | 执行命令 / 工件路径 | 实测结果 | 范围与外部异常说明 |
|---|---|---|---|
| 基线 Unity 批处理单测（改前） | `Unity.exe -batchmode -nographics -runTests`（9 组地图/相机/遮挡套件 -> `Logs/scene_baseline_suite.xml`） | **232 / 234 通过**：仅 2 项既有 WIP 移除旧图基线失败（`CurrentMapTileStreamingTests.FestivalVisibleEvidenceRequiresActualActiveLoadedTileQuads`；`TianyongPaintedCityTests.AllCurrentLayoutsAndMatchingNavigation_AreDeliveredRuntimeResources`） | 修改本窗口任何文件前采集的干净基线 |
| 全量运行时脚本编译（最终改后） | `pwsh -File tools/client_compile_check.ps1` | **`exit=0`，889 个 `.cs` 文件，0 错误** | 覆盖本窗口全部 `CurrentMaps/` 与 `Occlusion/` 改动 |
| World Shaders 合规静态审计 | Python 静态扫描 `Assets/Resources/World/Shaders/*.shader` | **8/8 新增与改造 Shader 全部通过**：`Core.hlsl`、`#pragma target 3.0`、括号配平、`CBUFFER_START/END(UnityPerMaterial)` 对齐、`variants=0`、`additive=False`、配套 `.meta` 完整 | 完全兼容 WebGL2 (GLES3.0) 与 IL2CPP 单变体构建 |
| 最终 Unity 7000.0.0a22 EditMode 单测（10 套件） | `Unity.exe -batchmode -nographics -runTests` -> `Logs/scene_after_suite_v4.xml`（耗时 `32.34s`） | **234 / 238 通过（0 本窗口失败/回归）**：<br>• `CurrentMapAtmosphereTests`: **4/4**<br>• `CurrentMapHexGridTests`: **17/17**<br>• `MapOcclusionTests`: **11/11**<br>• `TianyongCameraControllerTests`: **29/29**<br>• `TianyongCityNpcTests`: **5/5**<br>• `TianyongPaintedForegroundTests`: **8/8**<br>• `CurrentMapTests`: **67/68**（全部 4 项 `DeliveredMapBuilds...` 通过）<br>• `FestivalRegionMapTests`: **52/53**<br>• `CurrentMapTileStreamingTests`: **31/32**<br>• `TianyongPaintedCityTests`: **10/11** | 剩余 4 项失败均在本窗口写边界外：<br>1）2 项为并行传送门窗口在 `939c83eb8` 引入的 `ScenePortalRuntimePresenter.cs:451`（EditMode 下 `TMP_Text.set_outlineWidth` 触发 `renderer.material` 泄漏断言：`CurrentMapTests.RuntimeSceneRoundTripRebindsNavigationAndCannotRestoreOldArt`、`FestivalRegionMapTests.SceneRoundTrip_RebindsActorNavigationAndDisconnectClearsMap`）；<br>2）2 项为既有 WIP 移除旧图基线失败。 |
| 真实 Unity 7000.0.0a22 GPU 离屏对比截图（含低档画质一致性） | `Unity.exe -batchmode -quit -executeMethod MmorpgClient.Tests.EditMode.Tianyong.SceneBenchmarkCapture.CaptureBeforeAndAfterFromCommandLine` -> `Logs/scene_gpu_capture_v2.log` 与 `.codex-artifacts/scene-benchmark/*.png` | **`exit=0`，0 Shader 错误，9/9 张 `1920×1080` 实图均 `0` 品红像素**：<br>• `main` `ortho=24`：`luma 0.672 -> 0.631`、`p95 0.892 -> 0.831`、`sat 0.203 -> 0.174`、`whiteClip 0.21% -> 0.00%`<br>• `main` `ortho=12`：`luma 0.644 -> 0.607`、`p95 0.917 -> 0.856`、`sat 0.237 -> 0.217`、`whiteClip 0.19% -> 0.02%`<br>• `main` 运河 `ortho=16`：`luma 0.585 -> 0.553`、`p95 0.927 -> 0.859`、`sat 0.481 -> 0.408`、`whiteClip 1.11% -> 0.00%`<br>• `dieyun-pass` `ortho=24`：`luma 0.586 -> 0.549`、`p95 0.874 -> 0.813`、`sat 0.255 -> 0.247`、`whiteClip 0.01%`<br>• **移动端低档校验 `after_main_24_medium.png`（`QualitySettings` index 2 `Medium` / `Mobile_RPAsset`）**：`luma=0.631, p95=0.831, sat=0.174, whiteClip=0.00%, magenta=0`，与 `Ultra`（`PC_RPAsset`）像素指标 100% 一致 | 诚实说明：EditMode `-executeMethod` 离线抓帧中 `Resources.LoadAsync` 未跑 Unity 帧循环，故日志显示 `tiles=0`，地面渲染为 `8192×4096` `layout.png` 总览纹理（完整实测了 `CurrentMapUnlitOpaque`/`Transparent` 分级调色、云影、运河水波、飘尘微粒、主角/NPC/宠物前景材质与合围脚底投影；PlayMode/实机动态走图分片流送视觉抽检待整体联调阶段补测）。 |

### 2. Fix Pass 目检闭环（v1 -> v2 GPU 实帧对比）

首轮 GPU 出图目检发现两处细节不足并已立改重测：
1. **宠物脚底投影居中偏移**：中心轴心宠物（静态坐骑与 2D 骨骼灵宠）的投影最初落在角色枢轴处被身体遮挡；改按实体全部 `SpriteRenderer` 合并世界包围盒（`combined.center.x`, `combined.min.z + 0.16f`, `minOrder - 2`）动态贴地后，v2 实帧（`after_main_12.png`、`after_dieyun_24.png`）目检确认**主角（`24_lu_dongbin`）、专属立绘 NPC（`guiyuan_elder`）、静态赤兔马（`21-chitu-horse`）与悬空 2D 骨骼仙子宠（`02-jiangling`）四类实体脚底均清晰落有柔和暖褐椭圆投影**。
2. **微粒与云影在日景中偏弱**：调优微粒尺寸至 `0.36–0.85`（`alpha=0.42–0.44`）、云影透明度至 `0.082–0.090`；v2 实帧呈现柔和漂浮微粒与清朗层次，同时高光过曝裁切率压至 `0.00%–0.02%`，零 Bloom / 零光污染。

### 3. `craft-game-floors` · `visual-scorecard`（基于 v2 真实 Unity GPU 实帧与 `Medium` 档目检）

> 依据 `ProjectSettings/QualitySettings.asset` 核实：`Android`/`iPhone` 默认 `Medium`（index 2，`Mobile_RPAsset`），`WebGL` 默认 `High`（index 3，`PC_RPAsset`），均关闭 HDR 与 Bloom；本窗口全部材质/Shader 零依赖 Post-Processing 与 MSAA，`Medium` 与 `Ultra` 实帧像素一致。

- `palette_discipline`: `4.5/5` — v2 实帧对比（`baseline` -> `after`）确认地面高光裁切从 `0.21%`/`1.11%` 压降至 `0.00%`、`main` 亮度由 `0.672` 压稳至 `0.631`、饱和度由 `0.203` 收敛至 `0.174`，前景 4 类实体色彩清亮不脏，无 Additive 光污染。
- `style_uniformity`: `4/5` — `MAPS.md` 19 图中 18 图已接入 HD4x/16x 资产且 208/208 抽检无 mipmap，`main` 与 `dieyun-pass`（透明边界）实帧风格统一、零品红/裁边瑕疵；扣分项为历史只读资产缺口（`luting-ferry` WIP 移出、6 张低 PPU 老图与 2 份 `.meta` 压缩残留）。
- `lighting_depth`: `4.5/5` — 按 2D 锚点对照实帧评估：主角、专属立绘 NPC、静态马宠与骨骼仙子宠四类实体在 `after_main_12.png` 与 `after_dieyun_24.png` 中均具备柔和贴地暖褐椭圆投影与前景层次区分，`after_main_canal_16.png` 运河水波微光严格限定于荷塘水域且零屋顶误闪，云影克制不洗白画面；扣分项为 52 图 `occlusion.json` 前景遮挡尚未批量生产。
- `silhouette`: `4.5/5` — `ortho=12` 近景与 `ortho=24` 默认视距下，压稳的暖灰石板与崖壁平台令四类前景角色/NPC/宠物 0.5 秒剪影可读，骨骼角色无内部黑线接缝，整立绘 NPC 具备克制内缘暖墨轮廓。
- `ui_intentionality`: `N/A（本窗口写边界外）` — UI/HUD 归属并行窗口一与窗口三，已在 `Resources/World/Shaders/BattleArenaAtmosphere.shader` 交付战斗底图低噪氛围着色器交接件。
- `feedback_visibility`: `4.5/5（仅评估场景镜头与环境层）` — `TianyongCameraController` 1:1 线性跟随 29/29 单测通过无滞后拖尾，`CurrentMapAmbientMotes` 严格约束 `sortingOrder=7800` 不遮挡 `WorldLabelBillboard`（8000+），移动端 `Medium` 档实帧一致无退化。

> 注：初版门禁二落地已随大提交 `939c83eb8` 合入，本轮实帧 Fix Pass（`CurrentMapAtmosphere.cs`、`CurrentMapAtmosphereTests.cs`、`SceneBenchmarkCapture.cs` 与本验收报告）保留于本地工作树，按规则未擅自 `git push`。


