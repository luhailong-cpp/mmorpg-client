using System;
using UnityEngine;

namespace MmorpgClient.Audio
{
    /// <summary>五行战斗属性分类，用于统一路由 VFX 与音效。</summary>
    public enum WuxingElement
    {
        None = 0,
        Jin = 1,
        Mu = 2,
        Shui = 3,
        Huo = 4,
        Tu = 5,
        Lei = 6,
    }

    /// <summary>
    /// 音频混音纯数学与路由规则（零 Unity 场景依赖，EditMode 全量可测，100% 兼容 WebGL2 / IL2CPP）。
    /// </summary>
    public static class AudioMixMath
    {
        public const float MuteThreshold = 0.0001f;
        public const float MinDb = -80f;
        public const float MaxDb = 0f;
        public const float DefaultDuckDb = -8f;
        public const float DefaultPitchJitter = 0.04f; // ±4%，落在 3–5% 区间内防机械重复

        public const string MixerResourcePath = "Audio/WuxingAudioMixer";
        public const string PrefMasterVolume = "Qdao.MasterVolume";
        public const string PrefBgmVolume = "Qdao.BgmVolume";
        public const string PrefSfxVolume = "Qdao.SfxVolume";
        public const string PrefUiVolume = "Qdao.UiVolume";

        public const string GroupMaster = "Master";
        public const string GroupBgm = "BGM";
        public const string GroupBgmDuck = "BGMDuck";
        public const string GroupSfx = "SFX";
        public const string GroupUi = "UI";

        public const string ParamMasterDb = "MasterVolumeDb";
        public const string ParamBgmDb = "BgmVolumeDb";
        public const string ParamBgmDuckDb = "BgmDuckDb";
        public const string ParamSfxDb = "SfxVolumeDb";
        public const string ParamUiDb = "UiVolumeDb";

        // ── 场景与战斗 BGM 曲目契约（100% 原创五声国风立体声无缝循环） ──
        public const string BgmLogin = "BGM/bgm_login_xianxia";
        public const string BgmCityMain = "BGM/bgm_tianyong_ambient";
        public const string BgmVillagePastoral = "BGM/bgm_village_pastoral";
        public const string BgmHarborWater = "BGM/bgm_harbor_water";
        public const string BgmSectImmortal = "BGM/bgm_sect_immortal";
        public const string BgmMountainMajestic = "BGM/bgm_mountain_majestic";
        public const string BgmDungeonMystery = "BGM/bgm_dungeon_mystery";
        public const string BgmBattleNormal = "BGM/bgm_battle_wuxing";
        public const string BgmBattleBoss = "BGM/bgm_battle_boss";

        /// <summary>
        /// 人耳响度感知呈对数：将 [0, 1] 线性滑块先平方再转 dB，0 点严格静音(-80 dB)。
        /// gain = v^2 => dB = 20 * log10(gain) = 40 * log10(v)。
        /// </summary>
        public static float Slider01ToDb(float value01)
        {
            if (float.IsNaN(value01) || float.IsInfinity(value01)) return MaxDb;
            float clamped = Mathf.Clamp01(value01);
            if (clamped <= MuteThreshold) return MinDb;
            float gain = Mathf.Max(clamped * clamped, 0.0001f);
            return Mathf.Clamp(20f * Mathf.Log10(gain), MinDb, MaxDb);
        }

        /// <summary>从 dB 反算 [0, 1] 滑块值。</summary>
        public static float DbToSlider01(float db)
        {
            if (float.IsNaN(db) || float.IsInfinity(db)) return 1f;
            if (db <= MinDb + 0.05f) return 0f;
            float gain = Mathf.Pow(10f, Mathf.Clamp(db, MinDb, MaxDb) / 20f);
            return Mathf.Clamp01(Mathf.Sqrt(Mathf.Max(0f, gain)));
        }

        /// <summary>
        /// 当既有设置 UI 直接修改 AudioListener.volume 线性值时，补偿计算 Master 总线分贝，
        /// 保证「Mixer * AudioListener == slider^2」严格呈现对数手感且不破坏旧 UI 断言。
        /// </summary>
        public static float ComputeMasterMixerDb(float target01, float audioListenerVolume)
        {
            if (float.IsNaN(target01) || float.IsInfinity(target01)) return MaxDb;
            float clamped = Mathf.Clamp01(target01);
            if (clamped <= MuteThreshold || audioListenerVolume <= MuteThreshold) return MinDb;
            float listener = Mathf.Clamp(audioListenerVolume, MuteThreshold, 1f);
            float neededMixerGain = Mathf.Clamp((clamped * clamped) / listener, 0.0001f, 1f);
            return Mathf.Clamp(20f * Mathf.Log10(neededMixerGain), MinDb, MaxDb);
        }

        /// <summary>在 1 ± jitterFraction 范围内计算防机械感随机音高（unitRandom01 ∈ [0, 1]）。</summary>
        public static float ResolvePitchMultiplier(float unitRandom01, float jitterFraction = DefaultPitchJitter)
        {
            float j = float.IsNaN(jitterFraction) ? DefaultPitchJitter : Mathf.Clamp(jitterFraction, 0f, 0.25f);
            float r = float.IsNaN(unitRandom01) ? 0.5f : Mathf.Clamp01(unitRandom01);
            return 1f + (r * 2f - 1f) * j;
        }

        /// <summary>计算平滑 Ducking 包络当前衰减 dB（快速压低、柔和回弹）。</summary>
        public static float StepDuckDb(
            float currentDuckDb,
            float targetDuckDb,
            float deltaSeconds,
            float attackSeconds = 0.06f,
            float releaseSeconds = 0.42f)
        {
            float clampedTarget = Mathf.Clamp(targetDuckDb, -24f, 0f);
            float dt = Mathf.Max(0f, deltaSeconds);
            if (dt <= 0f) return currentDuckDb;
            float tau = clampedTarget < currentDuckDb
                ? Mathf.Max(0.01f, attackSeconds)
                : Mathf.Max(0.02f, releaseSeconds);
            float alpha = 1f - Mathf.Exp(-dt / tau);
            float next = Mathf.Lerp(currentDuckDb, clampedTarget, alpha);
            return Mathf.Abs(next - clampedTarget) < 0.02f ? clampedTarget : next;
        }

        /// <summary>并发与最小触发间隔校验。</summary>
        public static bool CanTriggerCue(
            float lastTriggeredRealtime,
            float nowRealtime,
            float minCooldownSeconds,
            int activeSameCueCount,
            int maxConcurrentPerCue)
        {
            if (maxConcurrentPerCue > 0 && activeSameCueCount >= maxConcurrentPerCue) return false;
            if (minCooldownSeconds > 0f && !float.IsNegativeInfinity(lastTriggeredRealtime))
            {
                if (nowRealtime - lastTriggeredRealtime < minCooldownSeconds) return false;
            }
            return true;
        }

        /// <summary>根据技能 ID 推导五行属性。</summary>
        public static WuxingElement ResolveSkillElement(uint skillId)
        {
            if (skillId >= 1101u && skillId <= 1108u) return WuxingElement.Jin;
            if (skillId == 1203u || skillId == 1204u) return WuxingElement.Shui;
            if (skillId >= 1201u && skillId <= 1208u) return WuxingElement.Lei;
            if (skillId >= 1301u && skillId <= 1408u) return WuxingElement.Mu;
            if (skillId >= 15201u && skillId <= 15299u) return WuxingElement.Huo;
            if (skillId >= 15301u && skillId <= 15399u) return WuxingElement.Mu;
            if (skillId >= 15401u && skillId <= 15499u) return WuxingElement.Shui;
            if (skillId >= 15501u && skillId <= 15599u) return WuxingElement.Tu;
            if (skillId >= 15601u && skillId <= 15699u) return WuxingElement.Jin;
            if (skillId >= 15701u && skillId <= 15899u) return WuxingElement.Lei;
            if (skillId >= 15001u && skillId <= 15199u) return WuxingElement.Jin;
            if (skillId >= 15901u && skillId <= 15999u) return WuxingElement.Tu;
            if (skillId == 10041u) return WuxingElement.Lei;
            if (skillId >= 10002u && skillId <= 10040u)
            {
                return (skillId % 5u) switch
                {
                    0u => WuxingElement.Tu,
                    1u => WuxingElement.Jin,
                    2u => WuxingElement.Mu,
                    3u => WuxingElement.Shui,
                    _ => WuxingElement.Huo,
                };
            }
            return WuxingElement.None;
        }

        /// <summary>将 BattleFxPlayer 播放的 fxId 映射为 Audio Resource 路径，并返回是否需要触发 BGM Ducking。</summary>
        public static string ResolveBattleFxAudioCue(string fxId, out bool triggerDuck, out float duckStrength, out float pitchJitter)
        {
            triggerDuck = false;
            duckStrength = 0f;
            pitchJitter = DefaultPitchJitter;
            if (string.IsNullOrEmpty(fxId)) return null;

            if (fxId.StartsWith("boss_", StringComparison.Ordinal))
            {
                triggerDuck = true;
                duckStrength = 1f;
                return fxId == "boss_phase2_enrage" ? "Battle/sfx_wuxing_huo" : "Battle/sfx_hit_crit";
            }

            if (fxId.StartsWith("wuxing_jin", StringComparison.Ordinal))
            {
                triggerDuck = true;
                duckStrength = 0.55f;
                return "Battle/sfx_wuxing_jin";
            }
            if (fxId.StartsWith("wuxing_mu", StringComparison.Ordinal))
            {
                triggerDuck = false;
                return "Battle/sfx_wuxing_mu";
            }
            if (fxId.StartsWith("wuxing_shui", StringComparison.Ordinal) ||
                fxId.StartsWith("hanxing_", StringComparison.Ordinal) ||
                fxId.StartsWith("vfx_hanxing", StringComparison.Ordinal) ||
                fxId == "ice_shard")
            {
                triggerDuck = fxId.Contains("impact");
                duckStrength = 0.45f;
                return "Battle/sfx_wuxing_shui";
            }
            if (fxId.StartsWith("wuxing_huo", StringComparison.Ordinal) || fxId == "fire_burst")
            {
                triggerDuck = true;
                duckStrength = 0.65f;
                return "Battle/sfx_wuxing_huo";
            }
            if (fxId.StartsWith("wuxing_tu", StringComparison.Ordinal))
            {
                triggerDuck = true;
                duckStrength = 0.70f;
                return "Battle/sfx_wuxing_tu";
            }
            if (fxId.StartsWith("zixiao_", StringComparison.Ordinal) ||
                fxId.StartsWith("vfx_zixiao", StringComparison.Ordinal) ||
                fxId == "lightning_strike")
            {
                if (fxId.Contains("telegraph")) return "Battle/sfx_buff";
                triggerDuck = true;
                duckStrength = 0.85f;
                return "Battle/sfx_thunder_cast";
            }
            if (fxId.StartsWith("xuanfu_", StringComparison.Ordinal) || fxId.StartsWith("vfx_xuanfu", StringComparison.Ordinal))
            {
                triggerDuck = fxId.Contains("impact");
                duckStrength = 0.60f;
                return fxId.Contains("projectile") ? "Battle/sfx_dodge" : "Battle/sfx_wuxing_jin";
            }
            if (fxId == "slash_arc" || fxId == "thrust_line") return "Battle/sfx_attack_basic";
            if (fxId == "hit_star") return "Battle/sfx_hit_normal";
            if (fxId == "heal_ring") return "Battle/sfx_heal";
            if (fxId == "buff_rise" || fxId == "cast_charge" || fxId.StartsWith("mirror_", StringComparison.Ordinal))
                return "Battle/sfx_buff";
            if (fxId == "death_dissolve")
            {
                triggerDuck = true;
                duckStrength = 0.50f;
                return "Battle/sfx_death";
            }
            return "Battle/sfx_hit_normal";
        }

        /// <summary>
        /// 按场景配置 ID 与地图/Unity 场景名解析对应国风场景音乐（覆盖全 48 张正式地图与登录界面）。
        /// </summary>
        public static string ResolveSceneBgmCue(uint sceneConfigId, string mapKeyOrSceneName = null)
        {
            if (sceneConfigId != 0u)
            {
                switch (sceneConfigId)
                {
                    // 主城 · 归元城
                    case 1u:
                        return BgmCityMain;

                    // 田园村镇与花林（月汐湾、青岚镇、听竹里、无名小镇、桃柳林、赤陶集、瀑布镇、风月谷、水车庭院及平原城郊）
                    case 3u:
                    case 4u:
                    case 14u:
                    case 24u:
                    case 25u:
                    case 33u:
                    case 34u:
                    case 35u:
                    case 1000u:
                    case 1007u:
                    case 2000u:
                    case 3000u:
                    case 4000u:
                    case 20000u:
                        return BgmVillagePastoral;

                    // 水乡港湾（沧澜港、荷风水榭、北海沙滩及水泽海域）
                    case 6u:
                    case 12u:
                    case 23u:
                    case 6000u:
                    case 7000u:
                    case 7001u:
                    case 23000u:
                    case 23007u:
                        return BgmHarborWater;

                    // 仙府道观与宫观（云隐仙府、宫观阶台、太玄道观、古庙庭院及宗门圣地）
                    case 15u:
                    case 16u:
                    case 27u:
                    case 30u:
                    case 8000u:
                    case 8100u:
                    case 8200u:
                    case 9000u:
                    case 10100u:
                    case 11000u:
                        return BgmSectImmortal;

                    // 高山雪峰与雄关（山顶雪区、凤凰山、叠云关及山岳险道）
                    case 29u:
                    case 31u:
                    case 15000u:
                    case 18000u:
                    case 19000u:
                    case 19002u:
                    case 24000u:
                        return BgmMountainMajestic;

                    // 古墓地宫与秘境深层（轩辕坟一至三层、五龙窟及高阶地宫）
                    case 10u:
                    case 11u:
                    case 22u:
                    case 28u:
                    case 40140u:
                    case 41081u:
                    case 50001u:
                    case 60000u:
                        return BgmDungeonMystery;
                }
            }

            if (!string.IsNullOrWhiteSpace(mapKeyOrSceneName))
            {
                string key = mapKeyOrSceneName.Trim().ToLowerInvariant();
                if (key.Contains("login") || key.Contains("bootstrap"))
                    return BgmLogin;
                if (key == "main" || key.Contains("guiyuan") || key.Contains("tianyong"))
                    return BgmCityMain;
                if (key.Contains("tomb") || key.Contains("xuanyuan") || key.Contains("wulong") ||
                    key.Contains("cavern") || key.Contains("dungeon") || key.Contains("crypt"))
                    return BgmDungeonMystery;
                if (key.Contains("summit") || key.Contains("snow") || key.Contains("fenghuang") ||
                    key.Contains("mountain") || key.Contains("dieyun") || key.Contains("pass"))
                    return BgmMountainMajestic;
                if (key.Contains("yunyin") || key.Contains("taixuan") || key.Contains("temple") ||
                    key.Contains("palace") || key.Contains("courtyard"))
                    return BgmSectImmortal;
                if (key.Contains("harbor") || key.Contains("canglan") || key.Contains("hefeng") ||
                    key.Contains("pavilion") || key.Contains("beihai") || key.Contains("beach"))
                    return BgmHarborWater;
                if (key.Contains("village") || key.Contains("yuexi") || key.Contains("qinglan") ||
                    key.Contains("tingzhu") || key.Contains("wuming") || key.Contains("taoliu") ||
                    key.Contains("forest") || key.Contains("chitao") || key.Contains("waterfall") ||
                    key.Contains("windmoon") || key.Contains("garden") || key.Contains("waterwheel"))
                    return BgmVillagePastoral;
            }

            return sceneConfigId == 0u ? BgmLogin : BgmCityMain;
        }

        /// <summary>战斗背景音乐路由（常规回合战 vs Boss/论剑高潮战）。</summary>
        public static string ResolveBattleBgmCue(bool isBossOrRanked)
            => isBossOrRanked ? BgmBattleBoss : BgmBattleNormal;

        /// <summary>根据 BGM 曲目类型返回建议基准增益（母带已按 -18 LUFS 标准化，避免二次过度衰减）。</summary>
        public static float ResolveBgmTargetGain(string bgmCue)
        {
            if (string.Equals(bgmCue, BgmBattleNormal, StringComparison.Ordinal) ||
                string.Equals(bgmCue, BgmBattleBoss, StringComparison.Ordinal))
                return 0.95f;
            if (string.Equals(bgmCue, BgmDungeonMystery, StringComparison.Ordinal) ||
                string.Equals(bgmCue, BgmSectImmortal, StringComparison.Ordinal))
                return 0.88f;
            return 0.85f;
        }

        /// <summary>
        /// 技能释放起手音效路由（与命中爆发音效严格分层，体现五行施法辨识度）。
        /// </summary>
        public static string ResolveSkillCastCue(uint skillId, string fxId = null)
        {
            if (!string.IsNullOrEmpty(fxId))
            {
                if (fxId == "heal_ring" || fxId == "buff_rise" || fxId == "cast_charge" ||
                    fxId.StartsWith("mirror_", StringComparison.Ordinal))
                    return "Battle/sfx_cast_charge";
                if (fxId.StartsWith("wuxing_jin", StringComparison.Ordinal) ||
                    fxId.StartsWith("xuanfu_", StringComparison.Ordinal) ||
                    fxId.StartsWith("vfx_xuanfu", StringComparison.Ordinal))
                    return "Battle/sfx_cast_jin";
                if (fxId.StartsWith("wuxing_mu", StringComparison.Ordinal))
                    return "Battle/sfx_cast_mu";
                if (fxId.StartsWith("wuxing_shui", StringComparison.Ordinal) ||
                    fxId.StartsWith("hanxing_", StringComparison.Ordinal) ||
                    fxId.StartsWith("vfx_hanxing", StringComparison.Ordinal) ||
                    fxId == "ice_shard")
                    return "Battle/sfx_cast_shui";
                if (fxId.StartsWith("wuxing_huo", StringComparison.Ordinal) || fxId == "fire_burst")
                    return "Battle/sfx_cast_huo";
                if (fxId.StartsWith("wuxing_tu", StringComparison.Ordinal))
                    return "Battle/sfx_cast_tu";
                if (fxId.StartsWith("zixiao_", StringComparison.Ordinal) ||
                    fxId.StartsWith("vfx_zixiao", StringComparison.Ordinal) ||
                    fxId == "lightning_strike")
                    return "Battle/sfx_cast_lei";
            }

            return ResolveSkillElement(skillId) switch
            {
                WuxingElement.Jin => "Battle/sfx_cast_jin",
                WuxingElement.Mu => "Battle/sfx_cast_mu",
                WuxingElement.Shui => "Battle/sfx_cast_shui",
                WuxingElement.Huo => "Battle/sfx_cast_huo",
                WuxingElement.Tu => "Battle/sfx_cast_tu",
                WuxingElement.Lei => "Battle/sfx_cast_lei",
                _ => "Battle/sfx_cast_charge",
            };
        }

        /// <summary>
        /// 受击音效分层与变体轮换路由（格挡 / 暴击 / 法术受击双变体 / 物理受击双变体）。
        /// </summary>
        public static string ResolveHitImpactCue(bool isCrit, bool isBlock, bool isMagic, uint variantIndex)
        {
            if (isBlock) return "Battle/sfx_hit_block";
            if (isCrit) return "Battle/sfx_hit_crit";
            if (isMagic) return (variantIndex & 1u) == 0u ? "Battle/sfx_hit_magic" : "Battle/sfx_hit_magic_v2";
            return (variantIndex & 1u) == 0u ? "Battle/sfx_hit_normal" : "Battle/sfx_hit_normal_v2";
        }
    }
}
