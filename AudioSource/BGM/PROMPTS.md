# 方案 2：商业级原创国风 AI 音乐提示词与一键接入说明（100% 零侵权）

## 一、版权合规必读（上架 App Store / 微信 / 抖音小游戏红线）

1. **严禁出现任何版权词**：下方全部提示词均**不包含**“问道”“天墉城”“揽仙镇”“光宇”或任何游戏名/曲名/作曲家名，仅使用公共领域的中国传统民乐配器、五声音阶与情绪描述，确保 100% 原创。
2. **务必勾选「纯音乐 / Instrumental」**：游戏 BGM 绝不带人声演唱。
3. **正式商业上架前务必确认商用授权档位**：
   - **Suno**：免费版（Free）**无商用版权**，正式上线前请用 **Pro / Premier 付费订阅期** 生成的曲目（付费期生成曲目的商业版权永久归你）；
   - **海绵音乐 / MiniMax / 天工音乐 / Udio**：同理，上线前核对平台商用条款并留存订单/生成记录。

---

## 二、3 步一键接入游戏

1. 在 Suno / 海绵音乐 / MiniMax 生成并试听，挑你最满意的一首下载（`.mp3` / `.wav` / `.flac` / `.m4a` 均可）。
2. 把文件放进本目录 **`mmorpg-client/AudioSource/BGM/`**，改名为下表对应的文件名（如 `bgm_tianyong_ambient.mp3`、`bgm_battle_wuxing.mp3`）。
3. 在终端执行一行命令（会自动跳过前奏渐入与尾声淡出、智能寻找最自然循环点做 3.5 秒无缝交叉淡接、对齐 `-18 LUFS` 响度、直接覆盖进 Unity 并保留 `.meta`）：

```powershell
python tools/import_ai_bgm.py
```

如果某首你想自己指定截取区间（比如从第 8 秒起裁 48 秒做无缝循环）：
```powershell
python tools/import_ai_bgm.py --only bgm_tianyong_ambient --start 8 --duration 48
```

完成后切回 Unity（必要时 `Ctrl+R` 刷新）直接点 Play 试听！

---

## 三、9 首对照经典道家仙侠风味的原创提示词（直接复制使用）

### 1. 归元城主城 — `bgm_tianyong_ambient.mp3`（仙凡盛景、晴日繁华、轻快温润）
- **Suno / 英文 Style Prompt（勾选 Instrumental）**：
  `Traditional Chinese xianxia MMORPG capital city BGM, 92 BPM, G major pentatonic, sparkling pipa and flowing guzheng arpeggios, bright joyful bamboo dizi flute melody, warm silky erhu harmony, light wooden clappers and soft shaker groove, sunlit bustling ancient Daoist town, melodic, nostalgic, clean studio mix, seamless loopable phrasing, instrumental only, no vocals`
- **海绵音乐 / MiniMax 中文提示词（纯音乐）**：
  `国风道家仙侠网游主城背景纯音乐，92 BPM，明快温暖，琵琶与古筝清脆灵动弹拨铺底，曲笛吹奏悠扬流畅的主旋律，二胡柔和应和，辅以轻巧的板鼓与沙锤律动，既有修仙盛世的仙气又充满晴日集市的人间烟火气，旋律悦耳有记忆点，无任何歌词人声`

### 2. 常规回合战斗 — `bgm_battle_wuxing.mp3`（紧凑带感、斗法节奏、久听不腻）
- **Suno / 英文 Style Prompt（勾选 Instrumental）**：
  `Traditional Chinese xianxia turn-based RPG battle theme, 130 BPM, E minor pentatonic, tight driving Chinese tanggu drums, crisp bangu and small cymbals rhythm, rapid virtuosic pipa strumming, agile heroic high bamboo dizi flute and bright suona accents, energetic martial arts duel, catchy memorable motif, clean punchy game mix, instrumental only, no vocals`
- **海绵音乐 / MiniMax 中文提示词（纯音乐）**：
  `国风仙侠回合制网游战斗背景纯音乐，130 BPM，紧凑热血、斗法博弈感强，中国堂鼓、板鼓与小铙钹打底推进节奏，琵琶疾弹扫弦交织高亢灵动的竹笛主旋律，点缀利落唢呐高光，明快带感不吵耳，适合反复循环，无任何歌词人声`

### 3. 桃源新手村 / 村镇花林 — `bgm_village_pastoral.mp3`（月汐湾、青岚镇、听竹里、桃柳林等 14 图）
- **Suno / 英文 Style Prompt（勾选 Instrumental）**：
  `Peaceful traditional Chinese coastal village RPG BGM, 88 BPM, C major pentatonic, pure crystal-clear bamboo dizi flute lead, gentle airy orchestral string pad like morning mist, delicate guzheng and yangqin plucks, nostalgic, serene, idyllic springtime fishing town, minimalist Eastern aesthetic, warm acoustic recording, instrumental only, no vocals`
- **海绵音乐 / MiniMax 中文提示词（纯音乐）**：
  `古风仙侠新手村与滨海小镇背景纯音乐，88 BPM，宁静清澈、质朴治愈，悠远空灵的竹笛独奏领衔，背景配极轻柔的晨雾感弦乐铺底，穿插清亮古筝与扬琴点缀，如世外桃源般舒适悠闲，极简东方留白美学，无任何歌词人声`

### 4. 首领战 / 论剑排位高潮 — `bgm_battle_boss.mp3`（Boss 战、排位赛、年兽战）
- **Suno / 英文 Style Prompt（勾选 Instrumental）**：
  `Epic traditional Chinese xianxia boss battle soundtrack, 138 BPM, A minor pentatonic, thunderous layered taiko war drums and bronze gong impacts, blistering fast pipa tremolo, dramatic soaring erhu and high dizi flute duel, grand cinematic Chinese orchestral strings, intense heroic climax, clean game mix, instrumental only, no vocals`
- **海绵音乐 / MiniMax 中文提示词（纯音乐）**：
  `国风仙侠史诗首领战与论剑决战纯音乐，138 BPM，气势磅礴、高燃紧迫，多层中国大鼓与铜锣重音震撼开场，琵琶极速轮指配合激昂二胡与高音竹笛凌厉交锋，辅以宏大弦乐推高张力，无任何歌词人声`

### 5. 登录界面 / 问仙开屏 — `bgm_login_xianxia.mp3`（云海仙山、道心初启）
- **Suno / 英文 Style Prompt（勾选 Instrumental）**：
  `Majestic serene traditional Chinese Daoist fantasy title screen theme, 76 BPM, D major pentatonic, shimmering guzheng harmonics and ancient bronze chime bells, soulful expressive xiao flute and warm cello-erhu swell, drifting clouds over immortal mountain peaks, grand yet peaceful, studio acoustic mix, instrumental only, no vocals`
- **海绵音乐 / MiniMax 中文提示词（纯音乐）**：
  `道家仙侠网游登录界面纯音乐，76 BPM，空灵宏阔、云海仙山仪式感，清越编钟与古筝泛音开篇，洞箫舒缓长吟接二胡温暖弦乐渐起，如踏云问道、初入仙途般令人向往，无任何歌词人声`

### 6. 水乡港湾 — `bgm_harbor_water.mp3`（沧澜港、荷风水榭、北海沙滩等 8 图）
- **Suno / 英文 Style Prompt（勾选 Instrumental）**：
  `Flowing traditional Chinese waterside harbor and lotus pavilion BGM, 84 BPM, F major pentatonic, rippling guzheng glissandos and gentle yangqin waves, mellow bamboo xiao flute melody, soft warm strings, sparkling wind chimes, tranquil sunlit riverside breeze, nostalgic MMORPG town mood, instrumental only, no vocals`
- **海绵音乐 / MiniMax 中文提示词（纯音乐）**：
  `国风水乡港湾与荷风水榭纯音乐，84 BPM，温婉灵动、烟波浩渺，古筝流水刮奏与清甜扬琴勾勒水波荡漾，洞箫与竹笛悠然抒情，轻微风铃与柔和弦乐烘托水畔晴日微风，无任何歌词人声`

### 7. 仙府道观 — `bgm_sect_immortal.mp3`（云隐仙府、太玄道观、宫观阶台等 10 图）
- **Suno / 英文 Style Prompt（勾选 Instrumental）**：
  `Ethereal traditional Chinese immortal Daoist temple BGM, 72 BPM, A minor pentatonic, resonant temple bell and jade qing chimes, meditative guqin and guzheng harmonics, floating bamboo xiao flute, serene cloud-shrouded mountain sanctuary, timeless spiritual elegance, clean acoustic mix, instrumental only, no vocals`
- **海绵音乐 / MiniMax 中文提示词（纯音乐）**：
  `道家仙府与云中道观纯音乐，72 BPM，清幽出尘、仙气缥缈，古琴散音与古筝泛音疏朗留白，空灵洞箫悠长吹奏，穿插清越道观钟磬回响，超脱尘俗静谧祥和，无任何歌词人声`

### 8. 高山雪峰 / 雄关 — `bgm_mountain_majestic.mp3`（山顶雪区、凤凰山、叠云关等 7 图）
- **Suno / 英文 Style Prompt（勾选 Instrumental）**：
  `Vast majestic traditional Chinese snowy mountain pass RPG theme, 88 BPM, E minor pentatonic, soaring resonant bamboo dizi flute over wide horizons, noble erhu melody, crisp rhythmic pipa, deep steady Chinese frame drums, windswept highland grandeur, adventurous and poetic, instrumental only, no vocals`
- **海绵音乐 / MiniMax 中文提示词（纯音乐）**：
  `国风高山雪峰与雄关险道纯音乐，88 BPM，苍茫辽阔、豪情悠远，高亢竹笛划破长空，二胡苍劲抒怀，琵琶清脆伴奏配沉稳远山大鼓行进，充满江湖历练与登高望远之气概，无任何歌词人声`

### 9. 古墓地宫 / 秘境 — `bgm_dungeon_mystery.mp3`（轩辕坟 1-3 层、五龙窟等 8 图）
- **Suno / 英文 Style Prompt（勾选 Instrumental）**：
  `Mysterious atmospheric traditional Chinese ancient tomb and dragon cavern RPG BGM, 78 BPM, D minor pentatonic with eerie modal tension, low resonant guqin ostinato, haunting breathy xiao flute, subtle muted taiko pulse, distant bronze temple chime, suspenseful exploration without harsh distortion, instrumental only, no vocals`
- **海绵音乐 / MiniMax 中文提示词（纯音乐）**：
  `国风古墓地宫与五龙秘境探索纯音乐，78 BPM，幽深神秘、步步玄机，低沉古琴固定音型营造暗流涌动，幽远洞箫配稀疏铜磬与沉闷低鼓，悬疑感足但不惊悚刺耳，适合地宫长时探索循环，无任何歌词人声`
