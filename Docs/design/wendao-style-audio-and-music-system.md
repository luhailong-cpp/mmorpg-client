# 五行奇谈 · 问道神韵原创游戏音乐与音效系统设计方案

> 依据已安装技能：`audio-design`、`team-audio`（`Donchitos/Claude-Code-Game-Studios`）、`audio-patterns`（`HermeticOrmus/claude-code-game-development`）、`optimize-audio`（Unity）、`asset-gen` 与客户端规范 `AGENTS.md`（WebGL2 小游戏 + iOS/Android App 双形态约束）。

---

## 1. 需求分析

用户需求：
1. 使用已安装的 Audio/GameDev Skills 设计整套游戏音乐与音效系统；
2. 参照经典回合制道家仙侠端游《问道》的听觉神韵与氛围层次，**严格杜绝任何旋律、编曲、采样或录音侵权**；
3. 完整覆盖**场景音乐（全地图分主题）**、**背景音乐（登录 / 常规战斗 / 首领与论剑高潮战）**、**释放技能音效（起手蓄力 + 弹道飞行 + 五行爆发）**与**受击音效（普通 / 暴击 / 法术 / 格挡 / 闪避 / 阵亡）**；
4. 端到端接入 Unity 客户端（`mmorpg-client`），并通过导入配置、编译体检与 EditMode 自动化测试验真。

### 现有系统现状与痛点诊断

经核查当前客户端代码与资源（`Assets/Resources/Audio/`、`Assets/Scripts/Audio/`）：
1. **音乐素材极度简陋**：仅有 `bgm_tianyong_ambient.wav` 与 `bgm_battle_wuxing.wav` 两条 8.00 秒、22050 Hz 单声道短循环占位音轨，缺乏真实民乐乐器质感、曲式发展和地图区分。
2. **场景音乐未接入换图链路**：`TianyongMapRuntime` 在 48 张正式地图（归元城、月汐湾、青岚镇、沧澜港、山顶雪区、轩辕坟、五龙窟、太玄道观、桃柳林等）间切换时从未通知 `GameAudioService`，所有地图永远播放同一段主城环境音。
3. **战斗进出音乐生命周期缺陷**：
   - `BattleUiRoot.OpenBattle` 未立即切入战斗音乐，而是等到首个特效播到才被动切歌；
   - `BattleUiRoot.CloseBattle` 未调用 `NotifyBattleEnded()`（仅在 `BattleFxPlayer.Dispose()` 销毁战斗屏时调用），导致**打完战斗回到主城后依然循环战斗音乐**；
   - 无法区分普通战斗与 Boss / 排位高潮战，战后也无法切回玩家当前所在的地图音乐。
4. **技能释放与受击音效断层**：
   - 回合战斗 `BattlePresenter` 中：`PlayAttack` / `PlayCast` 缺少清晰分层的「起手施法释放声 → 弹道飞行声 → 五行爆发与目标受击声」；
   - `ApplyOutcomes` 中的 `Damage`（含暴击、多段连击）、`Block`（格挡）、`Miss`（闪避）、`Defend`（防御）、`Death`（阵亡）、`PlayVictory`（胜负）均未完整触发对应音效；
   - 大世界 `GameClient.cs` 收到 `NotifySkillUsed` 时调用 `SkillFx.PlayCast(caster.Go)` 未传 `ev.SkillTableId`，且 `SkillFx.PlayHit` 对非 2DRig 实体未发声。

---

## 2. 版权合规红线与思想分析（如何“有问道神韵且 100% 零侵权”）

1. **借鉴边界（Legal Safe Harbor）**：
   - **允许且提倡**：借鉴中国传统公共领域（Public Domain）音乐语法——五声音阶调式（宫/商/角/徵/羽，辅以清角/变宫游移仙侠色）、民族管弦乐器配器哲学（古筝、竹笛、洞箫、二胡、琵琶、编钟、铜磬、中国堂鼓、梆子、木鱼）、以及“晴日主城清雅温润、田园村镇轻盈明快、水乡港湾流水婉转、道观仙府空灵出尘、古墓地宫幽玄悬疑、回合斗法疾节奏而不刺耳”的情绪结构。
   - **绝对禁止**：严禁抄袭、扒谱、变调复用或采样《问道》及任何第三方商业游戏的具体旋律乐句、固定动机（Motif）、原声带切片或受版权保护的商业音色库（SoundFont/Kontakt 采样）。
2. **100% 原创波形可溯源**：
   - 所有音乐与音效由仓库内可复现脚本 `tools/generate_wendao_audio.py` 使用纯数学物理建模（Karplus-Strong 拨弦波导、竹笛气鸣+笛膜共振腔、二胡拉弦共振峰与滑音颤音、编钟/铜磬非谐模态共振、堂鼓膜振动）+ 独立原创多乐段曲谱（A-A'-B-A'' 32 小节完整结构）离线合成，波形 100% 原创，零外部版权依赖，可自由商用与全球上架（App Store / Google Play / 微信 / 抖音小游戏）。
   - 同时在本文档 §7 保留基于 `asset-gen`（Google Lyria / Seed Audio）的云端 AI 管弦乐可选升级提示词模板，供后续配置 API Key 后平滑替换高配母带，代码路径与接口零改动。

---

## 3. 设计分析

### 3.1 混音架构与响度标准（依据 `audio-design` & `optimize-audio`）

- **四总线 + 独立 Duck 子总线**：
  `Master` ← `BGM` ← `BGMDuck`（压限/闪避专用，绝不覆写玩家 BGM 滑块值），`SFX`，`UI`。
- **对数滑块映射**：`slider ∈ [0, 1]` → `gain = slider^2` → `dB = 20 * log10(gain)`，`0` 点严格 `-80 dB` 静音。
- **响度与峰值标准（手持/小游戏/移动优先，兼顾 PC）**：
  - BGM 集成响度目标：**-18 ± 2 LUFS**（实际混音时主城/场景轻缓曲 `-19 ~ -17 LUFS`，战斗曲 `-16.5 ~ -15.5 LUFS`，由运行时 `targetGain` 统一对齐，留足 SFX 穿透空间）；
  - 真峰值（True Peak）：严格 **≤ -1.0 dBTP**，杜绝主总线削波失真；
  - SFX 峰值控制在 `-2.0 ~ -1.0 dBFS`，瞬态干脆无前导静音（Leading Silence < 2 ms）。
- **双形态导入与内存预算（WebGL2 + App IL2CPP）**：
  - **BGM（9 首，44100 Hz 立体声声场，无缝整小节循环）**：`forceToMono = false`、`preloadAudioData = true`、`loadInBackground = false`、`AudioClipLoadType.CompressedInMemory`、`Vorbis quality = 0.58`（避免 Unity `preloadAudioData=0 + loadInBackground=1` 导致的首播 `Play()` 静默丢弃，同时 `CompressedInMemory` 保持极低内存占用且零阻塞 WebGL2 主线程）；
  - **战斗 / 节庆 / UI SFX（44100 Hz 单声道）**：`forceToMono = true`、`preloadAudioData = true`、`loadInBackground = false`、`AudioClipLoadType.DecompressOnLoad`、`Vorbis quality = 0.72`，零首帧解码卡顿。

### 3.2 场景音乐与背景音乐总表（9 首原创立体声无缝循环）

| 资源路径 (`Resources/Audio/`) | 适用场景 / 地图覆盖 | 调式与速度 | 主奏配器与情绪 | 时长（无缝循环） |
|---|---|---|---|---|
| `BGM/bgm_login_xianxia` | 登录界面 / 选角 / 断线回大厅 | D 徵调式 · 74 BPM | 古筝泛音 + 洞箫舒缓长吟 + 编钟玉磬，云海问仙仪式感 | ~38.9s（12 小节） |
| `BGM/bgm_tianyong_ambient` | `1 归元城`（主城默认） | G 宫调式 · 86 BPM | 竹笛清朗领奏 + 古筝琶音 + 二胡温润对位 + 玉磬，仙凡盛景 | ~44.7s（16 小节） |
| `BGM/bgm_village_pastoral` | `3 月汐湾`、`4 青岚镇`、`14 听竹里`、`24 无名小镇`、`25 桃柳林`、`33 赤陶集`、`34 瀑布镇`、`35 风月谷花坛`、`20000 水车庭院` | C 宫调式 · 96 BPM | 竹笛轻快跳跃 + 琵琶清脆弹拨 + 古筝伴奏 + 轻木鱼，田园春意 | ~40.0s（16 小节） |
| `BGM/bgm_harbor_water` | `6 沧澜港`、`12 荷风水榭`、`23 北海沙滩` | F 宫调式 · 82 BPM | 古筝流水刮奏与摇指 + 洞箫悠扬 + 铃磬水波，烟波浩渺 | ~46.8s（16 小节） |
| `BGM/bgm_sect_immortal` | `15 云隐仙府`、`16 宫观阶台`、`27 太玄道观`、`30 古庙庭院` | A 羽调式 · 72 BPM | 道观铜磬编钟 + 古琴清雅慢韵 + 空灵洞箫，超脱出尘 | ~40.0s（12 小节） |
| `BGM/bgm_mountain_majestic` | `18000 山顶雪区`、`29 凤凰山`、`31 叠云关` | E 商/羽调式 · 88 BPM | 高亢竹笛长空 + 苍劲琵琶 + 远山大鼓沉稳行进，辽阔壮美 | ~43.6s（16 小节） |
| `BGM/bgm_dungeon_mystery` | `10/11/22 轩辕坟 1-3 层`、`28 五龙窟` 及未命名秘境深层 | D 羽调式 · 76 BPM | 低沉古琴脉冲 + 幽远洞箫颤音 + 诡秘铜磬与沉鼓，神秘悬疑 | ~37.9s（12 小节） |
| `BGM/bgm_battle_wuxing` | 常规回合战斗（野外遇敌 / 切磋 / 任务战） | E 羽调式 · 128 BPM | 中国堂鼓+梆子推进 + 琵琶疾弹扫弦 + 竹笛凌厉主旋律，紧凑耐听 | ~30.0s（16 小节） |
| `BGM/bgm_battle_boss` | Boss 首领战 / 排位论剑 / 节庆年兽战 | A 羽调式 · 138 BPM | 双层战鼓+铜锣重音 + 疾驰琵琶 + 高张力二胡竹笛对峙，高燃史诗 | ~27.8s（16 小节） |

> 其余数字编号地图（`map01000`–`map60000` 等）按 `sceneConfigId` 确定性归类至上述 6 大场景主题（如城郊/村落、山水、仙观、秘境），确保全 48 张地图 100% 有契合的场景音乐，无漏网。

### 3.3 技能释放与受击音效矩阵（起手 / 弹道 / 爆发 / 受击分层）

| 阶段 | 资源路径 (`Resources/Audio/`) | 触发节点与听觉特征 |
|---|---|---|
| 通用蓄力起手 | `Battle/sfx_cast_charge` | `PlayCast` 通用聚气，灵气汇流上行风鸣 + 轻玉磬 |
| 金系起手/爆发 | `Battle/sfx_cast_jin` / `Battle/sfx_wuxing_jin` | 剑诀破空清鸣 → 金属锋锐剑气穿刺（`Duck 0.55`） |
| 木系起手/爆发 | `Battle/sfx_cast_mu` / `Battle/sfx_wuxing_mu` | 翠竹灵风轻旋 → 藤蔓抽裂 + 盎然木韵 |
| 水系起手/爆发 | `Battle/sfx_cast_shui` / `Battle/sfx_wuxing_shui` | 寒泉凝冰晶声 → 浪涌冰锥碎裂（命中 `Duck 0.45`） |
| 火系起手/爆发 | `Battle/sfx_cast_huo` / `Battle/sfx_wuxing_huo` | 灵符燃起呼啸 → 烈焰爆燃低频轰鸣（`Duck 0.65`） |
| 土系起手/爆发 | `Battle/sfx_cast_tu` / `Battle/sfx_wuxing_tu` | 符印沉降地鸣 → 岩崩地裂重震（`Duck 0.70`） |
| 雷系起手/爆发 | `Battle/sfx_cast_lei` / `Battle/sfx_thunder_cast` | 电弧蓄能噼啪 → 九霄紫雷劈落轰鸣（`Duck 0.85`） |
| 物理挥砍/弹道 | `Battle/sfx_attack_basic` / `Battle/sfx_projectile_whoosh` | 近战冲刺挥斩劲风 / 远程法符剑光飞行破空 |
| 普通受击（2 变体） | `Battle/sfx_hit_normal` / `Battle/sfx_hit_normal_v2` | 交替轮播+±4% 音高微变，杜绝连击“机枪感”；干脆钝击瞬态+胸腔低频 |
| 暴击重创受击 | `Battle/sfx_hit_crit` | 厚重 sub-bass + 金属破甲脆响 + 瞬时压低 BGM（`Duck 0.80`） |
| 法术受击（2 变体） | `Battle/sfx_hit_magic` / `Battle/sfx_hit_magic_v2` | 法力冲击波散射 + 晶莹爆裂瞬态，与物理拳脚受击清晰区分 |
| 格挡 / 护盾受击 | `Battle/sfx_hit_block` | 玉盾金钟格挡铿锵闷响，与直接掉血受击听感明显不同 |
| 防御 / 闪避 / 治疗 / 增益 | `Battle/sfx_defend` / `sfx_dodge` / `sfx_heal` / `sfx_buff` | 聚盾金钟 / 身法掠风 / 古筝上行五声回春 / 编钟增益 |
| 阵亡 / 胜利 / 惜败 / 升级 | `Battle/sfx_death` / `sfx_victory` / `sfx_defeat` / `sfx_level_up` | 倒地散灵 / 五声凯旋号角编钟 / 柔和洞箫余韵 / 破境升阶玉磬 |

### 3.4 可访问性与体验防踩坑（依据 `team-audio`）

- 所有战斗关键信息（暴击、格挡、闪避、治疗、阵亡、Boss 阶段）均已具备飘字/白闪/震屏/横幅等视觉表达，音效作为高光强化层，不出现纯靠听觉传达的阻断信息。
- SFX 池扩至 12 路，保留同音轨冷却（`40–80 ms`）与最大并发（`2–4` 路）限流，避免 5 目标群攻或高倍速（`1.5x/2x`）战斗时爆音刺耳。
- 全部音频加载与播放严格运行在 Unity 主线程，零 `Thread` / `Task.Run` / 异步文件 IO，100% 兼容微信/抖音小游戏 WebGL2 与 iOS/Android IL2CPP。

---

## 4. 漏洞与风险分析

1. **战后 BGM 滞留风险**：原有代码只在 `BattleFxPlayer.Dispose()` 恢复主城音乐，`CloseBattle()` 后战斗音乐不切回。**方案**：在 `BattleUiRoot.CloseBattle()` 显式调用 `GameAudioService.NotifyBattleEnded()`，并由 `GameAudioService` 维护 `_lastSceneBgmCue`，确保返回玩家当前所在地图的场景音乐而非硬编码回天墉城。
2. **无缝循环爆音（Click/Pop）风险**：若循环首尾波形不连续或混响尾音被硬截断，循环接缝处会出现明显咔哒声。**方案**：离线合成器采用“预热循环两遍取第二遍 + 尾部混响折返叠回头部（Wrap-around Reverb Tail）”+ 边界零交叉校验，数学保证接缝完全平滑无咔哒声。
3. **测试兼容性风险**：既有 `WuxingAudioTests` 断言了全部音频 `forceToMono == true`。**方案**：同步升级 `WuxingAudioSetup.cs` 与 `WuxingAudioTests.cs`——明确区分 BGM（2D 立体声 `forceToMono == false` + `CompressedInMemory`）与 SFX/UI（单声道 `forceToMono == true` + `DecompressOnLoad`），并新增全地图/施法/受击/Boss 战回归单测。
4. **双重触发噪音风险**：`BattlePresenter.PlayCast` 和 `BattleFxPlayer.Play` 若同时触发相同元素音会叠加过响。**方案**：职责严格分离——起手阶段播 `sfx_cast_*`（短促蓄力/出手），飞行阶段播 `sfx_projectile_whoosh`，命中帧由 `BattleFxPlayer` 播五行爆发 `sfx_wuxing_*`，目标受击由 `ApplyOutcomes` 播 `sfx_hit_*`（物理/法术/暴击/格挡），彼此错拍且频段互补。

---

## 5. 步骤分析与执行步骤

1. **落盘设计文档**：保存本文件至 `Docs/design/wendao-style-audio-and-music-system.md`。
2. **构建离线原创中国民乐与音效合成管线**：编写 `tools/generate_wendao_audio.py`（纯 Python + `numpy` + `scipy`），生成 9 首 44100 Hz 立体声无缝循环 BGM 及全套 44100 Hz 单声道战斗/节庆/UI 音效（含新施法、受击、格挡、弹道、惜败等 WAV），并自动输出响度（LUFS 近似/RMS）、真峰值（dBTP）与循环接缝连续性检测报告。
3. **补齐 Unity `.meta` 与导入设置**：更新 `WuxingAudioSetup.cs`，为新增 WAV 生成规范 `.meta` 并统一 BGM 立体声压缩 / SFX 单声道预解压参数。
4. **代码全链路接入**：
   - 升级 `AudioMixMath.cs`（48 图场景 BGM 映射、Boss 战音乐路由、施法起手/受击分级/变体路由）；
   - 升级 `GameAudioService.cs`（场景音乐记忆与切换、登录/常规战/Boss 战淡入淡出、12 路 SFX 池、变体防连播、独立地图场景名识别）；
   - 接入 `TianyongMapRuntime.cs`（换图自动切场景音乐、退登回登录音乐）；
   - 接入 `BattleUiRoot.cs`（开战即切战斗/Boss 音乐、关战立即切回当前场景音乐）；
   - 接入 `BattlePresenter.cs`（挥砍、施法起手、普通/暴击/法术/格挡受击、闪避、防御、治疗、护盾、阵亡、胜负）；
   - 接入 `GameClient.cs` & `SkillFx.cs`（大世界技能传入 `SkillTableId` 及补齐非骨骼实体受击音效）。
5. **编译体检与自动化测试**：运行 `tools/client_compile_check.ps1`（含 EditMode 测试程序集及 WebGL/Android 平台宏检查）与音频专项校验，确认零错误、全绿通过。

---

## 6. 可选云端 AI 高阶母带升级指南（`asset-gen` / Lyria 提示词预留）

若后续在环境变量配置了 `GEMINI_API_KEY`（Google Lyria）或 `SEED_AUDIO_API_KEY`，可直接复用现有资源路径无痛替换更高阶管弦乐实录风格母带，示例提示词（严格原创风格、禁用受版权保护作品名）：

- **主城 (`bgm_tianyong_ambient`)**：`"Traditional Chinese Daoist fantasy town theme, 86 BPM, G major pentatonic, bright bamboo dizi flute melody, flowing guzheng arpeggios, warm erhu countermelody, subtle jade chimes, sunlit serene bustling ancient capital, seamless loopable phrasing, instrumental only, no vocals."`
- **常规战斗 (`bgm_battle_wuxing`)**：`"Energetic traditional Chinese xianxia turn-based battle theme, 128 BPM, E minor pentatonic, driving Chinese tanggu war drums, fast pipa tremolo and strumming, agile heroic dizi flute lead, crisp woodblock accents, clean punchy mix, instrumental only, no vocals."`
- **首领战 (`bgm_battle_boss`)**：`"Epic traditional Chinese xianxia boss battle theme, 138 BPM, A minor pentatonic, thunderous layered taiko and bronze gong accents, urgent virtuoso erhu and pipa duel, soaring high dizi climax, heroic and intense, instrumental only, no vocals."`
