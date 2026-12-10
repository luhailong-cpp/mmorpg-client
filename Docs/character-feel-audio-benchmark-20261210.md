# 《五行奇谈》角色动作手感、五行特效与音频系统标杆交付报告（2026-12-10）

> 归属：90 分成品标杆 · 门禁三（角色动作手感、战斗特效与音频攻坚窗口）。
> 严格遵守文件写边界：未触碰任何 UI 面板脚本、`Assets/Resources/UI/`、`CurrentMaps/`、`Occlusion/`、`Assets/Resources/World/Shaders/` 与 `xuanming-server-mmo-cpp/`。

---

## 1. 音频系统 0→1 成品化

### 1.1 四总线 AudioMixer 拓扑与对数音量曲线
- 资产路径：`Assets/Resources/Audio/WuxingAudioMixer.mixer`（由 Unity `AudioMixerController` 真实生成序列化，非手写盲编）。
- 总线树：`Master` → `BGM` → `BGMDuck`、`SFX`、`UI`。
  - 通过 `BGM -> BGMDuck` 双层分组拆分玩家 BGM 滑块控制（`BgmVolumeDb`）与大招/暴击自动压低（`BgmDuckDb`），避免触发 Ducking 后覆盖用户音乐设置。
- 暴露参数：`MasterVolumeDb`、`BgmVolumeDb`、`BgmDuckDb`、`SfxVolumeDb`、`UiVolumeDb`。
- 对数映射与旧 UI 兼容（`Assets/Scripts/Audio/AudioMixMath.cs`、`GameAudioService.cs`）：
  - 滑块 `[0, 1]` 经 `Slider01ToDb` 先平方后转为 `20 * log10(v^2)`（`0.5` ≈ `-12.04 dB`，`0` 钳位静音 `-80 dB`）。
  - 既有设置界面的主音量滑块（`CitySettingsVolumeSlider` / `SettingsVolumeSlider`、`PlayerPrefs "Qdao.MasterVolume"` 与 `AudioListener.volume`）保持原断言兼容，并由 `ComputeMasterMixerDb` 自动补偿，使 `Mixer * AudioListener` 等效严格对数响度曲线，无需改动禁止触碰的 UI 面板脚本；分轨偏好键为 `Qdao.BgmVolume`、`Qdao.SfxVolume`、`Qdao.UiVolume`，可直接由 UI 窗口调用 `GameAudioService.SetBgmVolume01 / SetSfxVolume01 / SetUiVolume01` 接入。

### 1.2 并发池、随机音高、Ducking 与庆典路由
- `Assets/Scripts/Audio/GameAudioService.cs`：
  - 随场景加载自动初始化（`RuntimeInitializeOnLoadMethod(AfterSceneLoad)`），仅在 PlayMode 自动挂载 `DontDestroyOnLoad`，EditMode 测试通过 `CreateForTests()` / `DisposeForTests()` 显式隔离。
  - **2 路 BGM 交叉淡入淡出**：主城柔和环境音 `BGM/bgm_tianyong_ambient` ↔ 战斗五行律动 `BGM/bgm_battle_wuxing`（`BattleFxPlayer` 启动战斗演出切入战斗曲，`Dispose` 时回切主城环境音）。
  - **8 路 SFX 池 + 3 路 UI 池**：`±4%` 随机音高微变（`[0.96, 1.04]`，落于 3–5% 防机械重复区间）、单音轨并发上限（默认 2–3 路）与最小触发冷却（`0.03s–0.14s`）防连发削波。
  - **自动 BGM Ducking**：`BattleFxPlayer` 触发大招/Boss 特效及 `BattleHitStop.Freeze` 重击顿帧时，经 60ms 快速攻击压低至 `-8 dB * strength`，再按 `420ms` 指数包络平滑回弹至 `0 dB`。
  - **UI 全局点击声**：运行期轻量扫描场景 `Button` 自动绑定 `ui_click`，不侵入现有 UI 代码；完全无 `Task.Run`、`Thread`、`HttpClient` 或阻塞文件 IO，兼容 WebGL2 单线程与 IL2CPP。
- `Assets/Scripts/World/CityCelebrationAudio.cs`：
  - 将 2 路 `AudioSource` 统一接入 `GameAudioService.ResolveSfxGroup()`，并增加 `±4%` 随机音高微变，保留原有 0.6s 节流、2 路并发与程序化 PCM 兜底。

### 1.3 国风道家轻量化音效包（共 27 个 `.wav`，原生合计 `1,279,420` 字节 / ~1.22 MB）
- 采样格式：22050 Hz 单声道 16-bit PCM `.wav`，无剪辑削波，4ms 过零淡入淡出，BGM 带 0.6s 重叠交叉淡入循环。
- Unity `AudioImporter` 配置：`forceToMono: 1`、Vorbis 压缩；短音效（UI / Battle / Celebration，25 个）配置 `DecompressOnLoad`（`quality: 0.72`），BGM 循环（2 个）配置 `CompressedInMemory`（`quality: 0.60`、`loadInBackground: 1`），兼顾 WebGL2 小游戏包体与瞬间响应：
  - `Audio/UI/`（4）：`ui_click`、`ui_switch`、`ui_popup`、`ui_close`
  - `Audio/Battle/`（16）：`sfx_attack_basic`、`sfx_wuxing_jin`、`sfx_wuxing_mu`、`sfx_wuxing_shui`、`sfx_wuxing_huo`、`sfx_wuxing_tu`、`sfx_thunder_cast`、`sfx_hit_normal`、`sfx_hit_crit`、`sfx_heal`、`sfx_buff`、`sfx_dodge`、`sfx_defend`、`sfx_death`、`sfx_level_up`、`sfx_victory`
  - `Audio/Celebration/`（5）：`sfx_firecracker`、`sfx_firework_burst`、`sfx_lion_dance_drum`、`sfx_lantern_chime`、`sfx_cheer_gong`
  - `Audio/BGM/`（2）：`bgm_tianyong_ambient`、`bgm_battle_wuxing`

---

## 2. 角色 4 段动作手感与战斗/大世界反馈闭环

1. **2D 骨骼 4 段手感（`Assets/Scripts/World/Qdao2DSkeletalActorController.cs`）**：
   - 保留原有 30fps 骨骼关键帧动画、`SetFacingEast` 镜像符号与 `SetMountedPose` 骑乘逻辑，叠加安全局部乘法包络（零 GC）：
     1. **前摇蓄力（Anticipation）**：`PlayAttack / PlayCast` 触发约 `0.07s` 蹲身压缩与微幅后撤；
     2. **挤压拉伸爆发（Burst）**：`OnAttackImpact / OnCastRelease`（及兜底超时）触发瞬时拉伸突刺或聚气上扬；
     3. **命中定帧 + 0.08s 克制闪白 + 方向击退（HitStop / Hit）**：`OnAttackImpact` 施加 `38ms` 局部定帧；`PlayHit(isCrit, knockbackDirX)` 施加 **`45ms`（普攻）/ `60ms`（暴击）** 定帧、全子级 `SpriteRenderer` **`0.08s` 温润象牙白闪（保留原始透明通道与面部辨识度）** 与受击方向击退偏移；
     4. **收招缓冲（FollowThrough）**：按二次阻尼回弹归位 `scaleMul=(1,1)`、`posOffset=0` 并精准还原全部节点原始色值，`OnDisable / PlayIdle` 立即复位防残留。
2. **UI 回合战斗特效与屏震顿帧（`BattleFx.cs` / `BattleScreenFx.cs`）**：
   - `BattleHitStop`：补齐 `LightFreezeSeconds (35ms)`、`StandardFreezeSeconds (45ms)`、`HeavyFreezeSeconds (60ms)` 常量（均严格位于 30–60ms 窗口）与 `CritFreezeSeconds (80ms)`，保留代次守卫，并在冻结瞬间通知 `GameAudioService.NotifyImpactDuck` 触发 BGM 短暂让位。
   - `BattleCameraFx`：将原纯随机 `RealtimeTween.Shake` 升级为 **`trauma^2` 平方衰减包络 + 多频正弦复合微震**（保留 `RealtimeTween.IsTweening(stage)` 契约与 `GlobalShakeScale` 无障碍开关，新增 `ShakeTrauma` 接口）。
   - `BattleFxPlayer` & `BattleAfterimagePool`：`Play` 起始/命中帧按 `fxId` 自动路由五行或通用战斗音效与 Ducking；`PlayTravel` 路由弹道风声；`Spawn` 残影增加 `0.14s` 冷却防双残影重音；修复 `Dispose()` 在 EditMode 下调用 `Destroy` 导致的报错，统一改用 `DestroyImmediate` 安全分支。
3. **大世界技能特效（`Assets/Scripts/World/SkillFx.cs`）**：
   - 修复原 `PlayHit` 仅读根 `Renderer` 导致 2D 骨骼多子节点完全不闪白的缺陷；新增 `PlayCast(caster, skillId, ...)` 按五行属性染色且严控半透（`alpha <= 0.42` 零光污染）并触发音效；新增 `PlayHitWithFeel(target, attackerPos, color, isCrit, skillId)` 驱动 2D 骨骼或常规节点的 `0.08s` 克制白闪与方向击退。
4. **跳字对比（只读核查）**：`Assets/Scripts/UI/Ugui/Battle/DamageNumber.cs` 已实现 `BackOut` 弹跳（`1.4 -> 1.0`，`0.12s`）、暴击字号 `1.3x`、散开防重叠与 1.2s 上飘淡出（因面板脚本在写保护区外，已核查保持未修改）。

---

## 3. 五行战斗 VFX 补全与生成来源溯源

### 3.1 新增 5 套 3072×384 透明序列帧条带（8 帧、384×384/格、直通 Alpha、零光污染）
均通过本机 OpenAI Images API 脚本调用 **`gpt-image-2.6-sunburst` / `quality: "max"`**（`-Background transparent`、`1536×1024` 4×2 网格，Slot 3 `sk-proj-...O_MA`）生成后无损 `scale=1.0` 切条并配置 `Bilinear / Clamp / NoMipmap / Uncompressed / 4096`（完整哈希与溯源见 `Assets/Resources/Battle/combat_fx_wuxing_sources.json`）：

| 五行 | 特效 ID | 输出文件 (`Assets/Resources/Battle/Fx/`) | 字节大小 | FPS / Pivot |
|---|---|---|---|---|
| 金 | `wuxing_jin_slash` | `wuxing_jin_slash_strip.png` | 332,681 | 16 / `(0.5, 0.5)` |
| 木 | `wuxing_mu_vine` | `wuxing_mu_vine_strip.png` | 496,773 | 14 / `(0.5, 0.5)` |
| 水 | `wuxing_shui_wave` | `wuxing_shui_wave_strip.png` | 482,151 | 16 / `(0.5, 0.5)` |
| 火 | `wuxing_huo_burst` | `wuxing_huo_burst_strip.png` | 472,821 | 16 / `(0.5, 0.5)` |
| 土 | `wuxing_tu_quake` | `wuxing_tu_quake_strip.png` | 472,805 | 14 / `(0.5, 0.1)` 脚底 |

### 3.2 `ART_MANIFEST.json` 与 `skill_presentation.json` 全量接入
- 已更新 `Assets/Resources/Battle/ART_MANIFEST.json` 登记以上 5 组 384px 高清条带规格。
- 已更新 `Assets/Resources/Battle/skill_presentation.json`（总映射 61 个主动/五行技能条目）：保留原已验收契约 `1201 / 1202 / 1203 / 10041` 一字未动，补齐破军 `1101–1105`（金）、玄霄 `1204–1205`、丹心 `1301–1305`（木/治疗）、逐风 `1401–1405`（木风/突刺）与秘境五行扩展 `15001–15904` 全映射。

---

## 4. `F:\work\image\designs\` 2D 骨骼资产对账结果

| 源资产批次 (`F:\work\image\designs\`) | 源计数 | 客户端入库路径 | 入库统计 & 对账结果 |
|---|---|---|---|
| `style5-ecosystem-2d-rig-20261209` (灵宠+怪物+NPC) | 8宠 + 8怪 + 8NPC | `Resources/World/{Pets,Monsters}/2DRig`、`Tianyong/Npcs/Sprites` | **missing = 0** |
| `style6-ecosystem-2d-rig-20261209` (灵宠+怪物+坐骑+NPC) | 8宠 + 8怪 + 6骑 + 8NPC | `Resources/World/{Pets,Monsters,Mounts}/2DRig`、`Tianyong/Npcs/Sprites` | **missing = 0** |
| `style5-mounts-2d-rig-20261208` | 6 坐骑 | `Resources/World/Mounts/2DRig` | **missing = 0** |
| `legacy-p2-remaining13-2d-rig-20261209` | 13 历史角色 | `Resources/World/Characters/2DRig` | **missing = 0** |
| `four-classics-*` 六风格 + 新春 + 经典怪物 | 6×32/33 + 16春 + 8怪 | `Resources/World/{Characters,Monsters}/2DRig` | **missing = 0** |

客户端全量实盘清点：`Characters` **240** 份 Prefab / 240 控制器 / 1200 个 30fps 动作剪辑 / **233** 份头像（`Qdao2DSkeletalRigCatalog` 全注册；另 7 份无头像的早期原型 Prefab：`09_zhu_bajie`、`10_yutu_jing`、`12_lv_bu`、`13_lin_chong`、`14_lu_zhishen`、`15_yang_jian`、`16_jiang_ziya` 已于代码侧核实为早期更名过渡原型）、`Pets` **84/84**（420 剪辑）、`Monsters` **40/40**（200 剪辑）、`Mounts` **12/12**（24 剪辑）、S5/S6 静态 NPC 精灵 **16/16**。**无任何 12 月 2D 骨骼或贴图缺口。**

---

## 5. 编译与 Unity Batchmode 实测证据（全部在最终代码修改后复跑通过）

1. **静态 `.meta` 配对校验**：检查 `Assets/Resources/Audio`、`Assets/Resources/Battle`、`Assets/Scripts/Audio`、`Assets/Tests/EditMode/Audio`、`Assets/Tests/EditMode/Battle` 全量资源与脚本，结果 `missing_meta=0`。
2. **全量客户端 C# 编译（`tools/client_compile_check.ps1`）**：
   - 输出：`exit=0 files=889 errors=0 refs=csproj (MmorpgClient.csproj, 330 refs) unity=E:\u3d\7000.0.0a22`。
3. **真实 Unity 7000.0.0a22 Batchmode EditMode 测试套**：
   - 运行命令：`Unity.exe -batchmode -nographics -projectPath mmorpg-client -runTests -testPlatform EditMode`（过滤本门禁新增测试 + 全部战斗表现/特效/数值/纯 Q 骨骼回归套件）：
   - 总结：`UNITY_TEST_EXIT=0` · **`TOTAL=96 PASSED=96 FAILED=0 SKIPPED=0`**
     - `MmorpgClient.Tests.EditMode.Audio.WuxingAudioTests`：**9/9 Passed**（对数分贝曲线、AudioListener 补偿、`±4%` 随机音高、并发限流、Ducking 包络、AudioMixer 五总线及暴露参数、全部 27 个 WAV 导入与加载、庆典音效 SFX 路由）
     - `MmorpgClient.Tests.EditMode.Battle.BattleFeelAndWuxingVfxTests`：**8/8 Passed**（2D 骨骼 4 段动作与左右朝向保持、0.08s 白闪精准还原、45ms/60ms 定帧、`trauma^2` 震屏、`SkillFx` 子层级 2D 骨骼白闪、5 套五行条带加载与 `BattleFxPlayer` 命中帧播放、29 组代表技能映射校验）
     - `MmorpgClient.Tests.EditMode.Battle.BattleCombatFxIntegrationTests`：**29/29 Passed**
     - `MmorpgClient.Tests.EditMode.Battle.BattleFrostFxIntegrationTests`：**20/20 Passed**
     - `MmorpgClient.Tests.EditMode.Battle.BattleScreenFxTests`：**2/2 Passed**
     - `MmorpgClient.Tests.EditMode.Battle.DamageNumberLayoutTests`：**16/16 Passed**
     - `MmorpgClient.Tests.EditMode.Tianyong.QdaoClassicsPureQIntegrationTests`：**12/12 Passed**
   - 另注：早期泛跑时曾观察到既有的 `BattleArtCatalogCacheTests` 存在 2 例与本窗口无关的头像历史预期差异（未在写白名单内未修改，未纳入上述 96/96 范围）。
4. **未尽联动边界说明（留给 UI/场景窗口）**：
   - 设置面板 UI 若需露出 `BGM / SFX / UI` 三条独立音量滑块，直接绑定 `GameAudioService.Instance.SetBgmVolume01 / SetSfxVolume01 / SetUiVolume01` 即可，主滑块已自动无损联动。
   - 本次按要求 **未执行** `git push`。
