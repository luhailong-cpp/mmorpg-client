using System.Collections.Generic;
using MmorpgClient.Audio;
using MmorpgClient.World;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace MmorpgClient.Tests.EditMode.Audio
{
    /// <summary>音频总线、对数分贝映射、随机音高、并发限流与 BGM Ducking EditMode 验证。</summary>
    public sealed class WuxingAudioTests
    {
        private GameAudioService _service;

        [SetUp]
        public void SetUp()
        {
            GameAudioService.DisposeForTests();
        }

        [TearDown]
        public void TearDown()
        {
            GameAudioService.DisposeForTests();
        }

        [Test]
        public void Slider01ToDb_UsesLogarithmicCurveWithCleanMuteFloor()
        {
            Assert.That(AudioMixMath.Slider01ToDb(0f), Is.EqualTo(-80f));
            Assert.That(AudioMixMath.Slider01ToDb(-0.2f), Is.EqualTo(-80f));
            Assert.That(AudioMixMath.Slider01ToDb(1f), Is.EqualTo(0f).Within(0.001f));
            // 0.5 滑块 -> 0.25 能量 -> ~-12.04 dB
            Assert.That(AudioMixMath.Slider01ToDb(0.5f), Is.EqualTo(-12.0412f).Within(0.05f));

            float roundTrip = AudioMixMath.DbToSlider01(AudioMixMath.Slider01ToDb(0.37f));
            Assert.That(roundTrip, Is.EqualTo(0.37f).Within(0.002f));
            Assert.That(AudioMixMath.DbToSlider01(-80f), Is.Zero);
        }

        [Test]
        public void ComputeMasterMixerDb_CompensatesLinearAudioListenerWithoutDoubleAttenuation()
        {
            // 若旧设置界面将 AudioListener.volume 设为 0.37，Mixer 补偿至 0.37 使总乘积等于 0.37^2
            float db = AudioMixMath.ComputeMasterMixerDb(0.37f, 0.37f);
            float mixerLin = Mathf.Pow(10f, db / 20f);
            Assert.That(mixerLin * 0.37f, Is.EqualTo(0.37f * 0.37f).Within(0.001f));
            Assert.That(AudioMixMath.ComputeMasterMixerDb(0f, 1f), Is.EqualTo(-80f));
        }

        [Test]
        public void PitchJitterAndConcurrencyGuardsStayWithinConfiguredBounds()
        {
            Assert.That(AudioMixMath.ResolvePitchMultiplier(0f, 0.04f), Is.EqualTo(0.96f).Within(0.0001f));
            Assert.That(AudioMixMath.ResolvePitchMultiplier(1f, 0.04f), Is.EqualTo(1.04f).Within(0.0001f));
            Assert.That(AudioMixMath.ResolvePitchMultiplier(0.5f, 0.04f), Is.EqualTo(1f).Within(0.0001f));

            Assert.That(AudioMixMath.CanTriggerCue(10f, 10.02f, 0.05f, 0, 3), Is.False, "冷却内禁止连发");
            Assert.That(AudioMixMath.CanTriggerCue(10f, 10.06f, 0.05f, 3, 3), Is.False, "达到同音轨并发上限禁止新增");
            Assert.That(AudioMixMath.CanTriggerCue(10f, 10.06f, 0.05f, 2, 3), Is.True);
        }

        [Test]
        public void DuckEnvelope_AttacksQuicklyAndReleasesSmoothly()
        {
            float db = 0f;
            for (int i = 0; i < 10; i++)
                db = AudioMixMath.StepDuckDb(db, -8f, 0.02f);
            Assert.That(db, Is.LessThan(-7f), "大招命中应迅速压低 BGM");

            for (int i = 0; i < 80; i++)
                db = AudioMixMath.StepDuckDb(db, 0f, 0.025f);
            Assert.That(db, Is.GreaterThan(-0.3f), "1.6-2s 内 BGM 应平滑恢复至 0 dB");
        }

        [Test]
        public void AudioMixerAsset_HasFourRequiredBusesAndExposedParameters()
        {
            var mixer = Resources.Load<AudioMixer>(AudioMixMath.MixerResourcePath);
            Assert.That(mixer, Is.Not.Null, "缺少 Resources/Audio/WuxingAudioMixer.mixer");
            Assert.That(mixer.FindMatchingGroups(AudioMixMath.GroupMaster).Length, Is.GreaterThan(0));
            Assert.That(mixer.FindMatchingGroups(AudioMixMath.GroupBgm).Length, Is.GreaterThan(0));
            Assert.That(mixer.FindMatchingGroups(AudioMixMath.GroupBgmDuck).Length, Is.GreaterThan(0));
            Assert.That(mixer.FindMatchingGroups(AudioMixMath.GroupSfx).Length, Is.GreaterThan(0));
            Assert.That(mixer.FindMatchingGroups(AudioMixMath.GroupUi).Length, Is.GreaterThan(0));

            Assert.That(mixer.GetFloat(AudioMixMath.ParamMasterDb, out _), Is.True);
            Assert.That(mixer.GetFloat(AudioMixMath.ParamBgmDb, out _), Is.True);
            Assert.That(mixer.GetFloat(AudioMixMath.ParamBgmDuckDb, out _), Is.True);
            Assert.That(mixer.GetFloat(AudioMixMath.ParamSfxDb, out _), Is.True);
            Assert.That(mixer.GetFloat(AudioMixMath.ParamUiDb, out _), Is.True);
        }

        [Test]
        public void AllRequiredAudioClips_ExistLoadCleanlyAndUseValidImportSettings()
        {
            string[] requiredClips =
            {
                "Audio/UI/ui_click",
                "Audio/UI/ui_switch",
                "Audio/UI/ui_popup",
                "Audio/UI/ui_close",
                "Audio/Battle/sfx_attack_basic",
                "Audio/Battle/sfx_projectile_whoosh",
                "Audio/Battle/sfx_cast_charge",
                "Audio/Battle/sfx_cast_jin",
                "Audio/Battle/sfx_cast_mu",
                "Audio/Battle/sfx_cast_shui",
                "Audio/Battle/sfx_cast_huo",
                "Audio/Battle/sfx_cast_tu",
                "Audio/Battle/sfx_cast_lei",
                "Audio/Battle/sfx_wuxing_jin",
                "Audio/Battle/sfx_wuxing_mu",
                "Audio/Battle/sfx_wuxing_shui",
                "Audio/Battle/sfx_wuxing_huo",
                "Audio/Battle/sfx_wuxing_tu",
                "Audio/Battle/sfx_thunder_cast",
                "Audio/Battle/sfx_hit_normal",
                "Audio/Battle/sfx_hit_normal_v2",
                "Audio/Battle/sfx_hit_crit",
                "Audio/Battle/sfx_hit_magic",
                "Audio/Battle/sfx_hit_magic_v2",
                "Audio/Battle/sfx_hit_block",
                "Audio/Battle/sfx_heal",
                "Audio/Battle/sfx_buff",
                "Audio/Battle/sfx_dodge",
                "Audio/Battle/sfx_defend",
                "Audio/Battle/sfx_death",
                "Audio/Battle/sfx_level_up",
                "Audio/Battle/sfx_victory",
                "Audio/Battle/sfx_defeat",
                "Audio/Celebration/sfx_firecracker",
                "Audio/Celebration/sfx_firework_burst",
                "Audio/Celebration/sfx_lion_dance_drum",
                "Audio/Celebration/sfx_lantern_chime",
                "Audio/Celebration/sfx_cheer_gong",
                "Audio/BGM/bgm_login_xianxia",
                "Audio/BGM/bgm_tianyong_ambient",
                "Audio/BGM/bgm_village_pastoral",
                "Audio/BGM/bgm_harbor_water",
                "Audio/BGM/bgm_sect_immortal",
                "Audio/BGM/bgm_mountain_majestic",
                "Audio/BGM/bgm_dungeon_mystery",
                "Audio/BGM/bgm_battle_wuxing",
                "Audio/BGM/bgm_battle_boss",
            };

            foreach (string resPath in requiredClips)
            {
                var clip = Resources.Load<AudioClip>(resPath);
                Assert.That(clip, Is.Not.Null, "缺失音效: " + resPath);
                bool isBgm = resPath.Contains("/BGM/");
                Assert.That(clip.length, Is.GreaterThan(isBgm ? 20f : 0.05f), resPath);

                string assetPath = "Assets/Resources/" + resPath + ".wav";
                var importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
                Assert.That(importer, Is.Not.Null, assetPath);
                Assert.That(importer.forceToMono, Is.EqualTo(!isBgm), assetPath);
                Assert.That(importer.loadInBackground, Is.False, assetPath);
                Assert.That(importer.defaultSampleSettings.preloadAudioData, Is.True, assetPath);
                Assert.That(importer.defaultSampleSettings.loadType,
                    Is.EqualTo(isBgm ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad),
                    assetPath);
            }
        }

        [Test]
        public void GameAudioService_RoutesMixerBusesStepsDuckingAndEnforcesCooldown()
        {
            _service = GameAudioService.CreateForTests();
            Assert.That(_service.Mixer, Is.Not.Null);
            Assert.That(_service.SfxGroup, Is.Not.Null);
            Assert.That(_service.UiGroup, Is.Not.Null);
            Assert.That(_service.BgmDuckGroup, Is.Not.Null);

            _service.SetMasterVolume01(0.6f, persist: false);
            _service.SetBgmVolume01(0.5f, persist: false);
            _service.SetSfxVolume01(0.8f, persist: false);
            _service.SetUiVolume01(0.75f, persist: false);
            Assert.That(_service.BgmVolume01, Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(_service.LastAppliedBgmDb, Is.EqualTo(AudioMixMath.Slider01ToDb(0.5f)).Within(0.05f));
            Assert.That(_service.LastAppliedSfxDb, Is.EqualTo(AudioMixMath.Slider01ToDb(0.8f)).Within(0.05f));
            Assert.That(_service.LastAppliedUiDb, Is.EqualTo(AudioMixMath.Slider01ToDb(0.75f)).Within(0.05f));
            Assert.That(_service.Mixer.GetFloat(AudioMixMath.ParamBgmDb, out _), Is.True);

            _service.EnterCityAmbient();
            Assert.That(_service.CurrentBgmCue, Is.EqualTo("BGM/bgm_tianyong_ambient"));
            _service.EnterBattleMusic();
            Assert.That(_service.CurrentBgmCue, Is.EqualTo("BGM/bgm_battle_wuxing"));
            _service.StepSimulationForTests(1f);

            _service.TriggerDuck(1f, 0.25f);
            for (int i = 0; i < 6; i++) _service.StepSimulationForTests(0.03f);
            Assert.That(_service.CurrentDuckDb, Is.LessThan(-5f));

            Assert.That(_service.PlayUiClick(), Is.True);
            Assert.That(_service.PlaySfxCue("Battle/sfx_wuxing_jin"), Is.True);
            Assert.That(_service.PlaySfxCue("Battle/sfx_wuxing_jin"), Is.False, "同帧连续触发应被防刷限流拦截");
        }

        [Test]
        public void WuxingSkillAudioRouter_CoversAllFiveElements()
        {
            Assert.That(AudioMixMath.ResolveSkillElement(1101u), Is.EqualTo(WuxingElement.Jin));
            Assert.That(AudioMixMath.ResolveSkillElement(15201u), Is.EqualTo(WuxingElement.Huo));
            Assert.That(AudioMixMath.ResolveSkillElement(15301u), Is.EqualTo(WuxingElement.Mu));
            Assert.That(AudioMixMath.ResolveSkillElement(15401u), Is.EqualTo(WuxingElement.Shui));
            Assert.That(AudioMixMath.ResolveSkillElement(15501u), Is.EqualTo(WuxingElement.Tu));
            Assert.That(AudioMixMath.ResolveSkillElement(15601u), Is.EqualTo(WuxingElement.Jin));
            Assert.That(AudioMixMath.ResolveSkillElement(1202u), Is.EqualTo(WuxingElement.Lei));

            Assert.That(AudioMixMath.ResolveBattleFxAudioCue("wuxing_jin_slash", out bool duckJin, out _, out _),
                Is.EqualTo("Battle/sfx_wuxing_jin"));
            Assert.That(duckJin, Is.True);
            Assert.That(AudioMixMath.ResolveBattleFxAudioCue("wuxing_mu_vine", out _, out _, out _),
                Is.EqualTo("Battle/sfx_wuxing_mu"));
            Assert.That(AudioMixMath.ResolveBattleFxAudioCue("wuxing_shui_wave", out _, out _, out _),
                Is.EqualTo("Battle/sfx_wuxing_shui"));
            Assert.That(AudioMixMath.ResolveBattleFxAudioCue("wuxing_huo_burst", out _, out _, out _),
                Is.EqualTo("Battle/sfx_wuxing_huo"));
            Assert.That(AudioMixMath.ResolveBattleFxAudioCue("wuxing_tu_quake", out bool duckTu, out _, out _),
                Is.EqualTo("Battle/sfx_wuxing_tu"));
            Assert.That(duckTu, Is.True);
        }

        [Test]
        public void SceneBgmRouter_CoversAllWendaoStyleBiomesAndBattleReturn()
        {
            Assert.That(AudioMixMath.ResolveSceneBgmCue(0u), Is.EqualTo(AudioMixMath.BgmLogin));
            Assert.That(AudioMixMath.ResolveSceneBgmCue(1u, "main"), Is.EqualTo(AudioMixMath.BgmCityMain));
            Assert.That(AudioMixMath.ResolveSceneBgmCue(3u, "village"), Is.EqualTo(AudioMixMath.BgmVillagePastoral));
            Assert.That(AudioMixMath.ResolveSceneBgmCue(34u, "waterfall-town"), Is.EqualTo(AudioMixMath.BgmVillagePastoral));
            Assert.That(AudioMixMath.ResolveSceneBgmCue(6u, "canglan-harbor"), Is.EqualTo(AudioMixMath.BgmHarborWater));
            Assert.That(AudioMixMath.ResolveSceneBgmCue(15u, "yunyin-estate"), Is.EqualTo(AudioMixMath.BgmSectImmortal));
            Assert.That(AudioMixMath.ResolveSceneBgmCue(30u, "map14-courtyard"), Is.EqualTo(AudioMixMath.BgmSectImmortal));
            Assert.That(AudioMixMath.ResolveSceneBgmCue(18000u, "summit-snow"), Is.EqualTo(AudioMixMath.BgmMountainMajestic));
            Assert.That(AudioMixMath.ResolveSceneBgmCue(40140u, "map40140"), Is.EqualTo(AudioMixMath.BgmDungeonMystery));
            Assert.That(AudioMixMath.ResolveSceneBgmCue(50001u, "map50001"), Is.EqualTo(AudioMixMath.BgmDungeonMystery));
            Assert.That(AudioMixMath.ResolveSceneBgmCue(0u, "DungeonCrypt"), Is.EqualTo(AudioMixMath.BgmDungeonMystery));
            Assert.That(AudioMixMath.ResolveBattleBgmCue(false), Is.EqualTo(AudioMixMath.BgmBattleNormal));
            Assert.That(AudioMixMath.ResolveBattleBgmCue(true), Is.EqualTo(AudioMixMath.BgmBattleBoss));

            _service = GameAudioService.CreateForTests();
            _service.EnterSceneMusic(40140u, "map40140");
            Assert.That(_service.CurrentBgmCue, Is.EqualTo(AudioMixMath.BgmDungeonMystery));
            _service.EnterBattleMusic(isBossOrRanked: true);
            Assert.That(_service.CurrentBgmCue, Is.EqualTo(AudioMixMath.BgmBattleBoss));
            _service.ExitBattleToSceneMusic();
            Assert.That(_service.CurrentBgmCue, Is.EqualTo(AudioMixMath.BgmDungeonMystery),
                "战斗结束后应精准切回玩家所在地图的场景音乐，而非硬切回主城");
        }

        [Test]
        public void SkillCastAndHitImpactRouter_SeparatesCastVsHitAndRotatesVariants()
        {
            Assert.That(AudioMixMath.ResolveSkillCastCue(1101u), Is.EqualTo("Battle/sfx_cast_jin"));
            Assert.That(AudioMixMath.ResolveSkillCastCue(1202u), Is.EqualTo("Battle/sfx_cast_lei"));
            Assert.That(AudioMixMath.ResolveSkillCastCue(1303u), Is.EqualTo("Battle/sfx_cast_mu"));
            Assert.That(AudioMixMath.ResolveSkillCastCue(15401u), Is.EqualTo("Battle/sfx_cast_shui"));
            Assert.That(AudioMixMath.ResolveSkillCastCue(15201u), Is.EqualTo("Battle/sfx_cast_huo"));
            Assert.That(AudioMixMath.ResolveSkillCastCue(15501u), Is.EqualTo("Battle/sfx_cast_tu"));
            Assert.That(AudioMixMath.ResolveSkillCastCue(0u, "heal_ring"), Is.EqualTo("Battle/sfx_cast_charge"));

            Assert.That(AudioMixMath.ResolveHitImpactCue(false, false, false, 0u), Is.EqualTo("Battle/sfx_hit_normal"));
            Assert.That(AudioMixMath.ResolveHitImpactCue(false, false, false, 1u), Is.EqualTo("Battle/sfx_hit_normal_v2"));
            Assert.That(AudioMixMath.ResolveHitImpactCue(false, false, true, 0u), Is.EqualTo("Battle/sfx_hit_magic"));
            Assert.That(AudioMixMath.ResolveHitImpactCue(false, false, true, 1u), Is.EqualTo("Battle/sfx_hit_magic_v2"));
            Assert.That(AudioMixMath.ResolveHitImpactCue(true, false, false, 0u), Is.EqualTo("Battle/sfx_hit_crit"));
            Assert.That(AudioMixMath.ResolveHitImpactCue(false, true, false, 0u), Is.EqualTo("Battle/sfx_hit_block"));
        }

        [Test]
        public void CityCelebrationAudio_RoutesSfxGroupWithPitchVariation()
        {
            _service = GameAudioService.CreateForTests();
            var host = new GameObject("CelebrationAudioTestHost");
            try
            {
                var comp = host.AddComponent<CityCelebrationAudio>();
                comp.PlayForCelebration(0u, 0u, bypassCooldown: true);
                var sources = host.GetComponents<AudioSource>();
                Assert.That(sources.Length, Is.EqualTo(2));
                Assert.That(sources[0].outputAudioMixerGroup, Is.EqualTo(_service.SfxGroup));
                Assert.That(sources[0].pitch, Is.InRange(0.959f, 1.041f));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }
    }
}
