using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MmorpgClient.Audio
{
    /// <summary>
    /// 统一音频路由中心：
    ///  - 挂载四总线 AudioMixer（Master / BGM->BGMDuck / SFX / UI）与对数分贝音量持久化；
    ///  - BGM 双声道无缝交叉淡入淡出（主城轻柔环境音 ↔ 战斗五行律动），支持大招/重击自动 Ducking；
    ///  - 8 路 SFX 池 + 3 路 UI 池：3–5% 随机音高微变、单音轨并发限流与防连发冷却；
    ///  - 零外部 UI 脚本入侵：运行期同步 Qdao.MasterVolume / AudioListener.volume，并轻扫场景 UI Button 绑定清脆竹玉点击声；
    ///  - 100% 兼容 WebGL2 单线程与 IL2CPP（零 Thread / Task / 阻塞 IO）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameAudioService : MonoBehaviour
    {
        public const int SfxPoolSize = 12;
        public const int UiPoolSize = 3;
        public const float DefaultBgmVolume = 0.80f;
        public const float DefaultSfxVolume = 0.88f;
        public const float DefaultUiVolume = 0.85f;

        private struct VoiceSlot
        {
            public AudioSource Source;
            public string CueKey;
            public float StartedAtRealtime;
        }

        private static GameAudioService _instance;
        private static bool _quitting;

        private AudioMixer _mixer;
        private AudioMixerGroup _masterGroup;
        private AudioMixerGroup _bgmGroup;
        private AudioMixerGroup _bgmDuckGroup;
        private AudioMixerGroup _sfxGroup;
        private AudioMixerGroup _uiGroup;

        private readonly AudioSource[] _bgmSources = new AudioSource[2];
        private readonly VoiceSlot[] _sfxPool = new VoiceSlot[SfxPoolSize];
        private readonly VoiceSlot[] _uiPool = new VoiceSlot[UiPoolSize];
        private readonly Dictionary<string, AudioClip> _clipCache = new(StringComparer.Ordinal);
        private readonly Dictionary<string, float> _lastCueRealtime = new(StringComparer.Ordinal);
        private readonly HashSet<Button> _boundButtons = new();
        private readonly HashSet<Slider> _boundVolumeSliders = new();

        private int _activeBgmIndex;
        private int _pendingBgmPlayIndex = -1;
        private string _currentBgmCue;
        private string _lastSceneBgmCue = AudioMixMath.BgmCityMain;
        private uint _lastSceneConfigId;
        private uint _hitVariantCounter;
        private float _bgmFadeProgress = 1f;
        private float _bgmFadeDuration = 0.8f;
        private float _bgmFromGain;
        private float _bgmToGain = 0.85f;
        private bool _inBattleMusic;
        private AudioListener _fallbackListener;

        private float _masterVol01 = 1f;
        private float _bgmVol01 = DefaultBgmVolume;
        private float _sfxVol01 = DefaultSfxVolume;
        private float _uiVol01 = DefaultUiVolume;
        private float _lastObservedListenerVol = -1f;
        private float _lastObservedMasterPref = -1f;

        private float _currentDuckDb;
        private float _duckHoldUntilRealtime;
        private float _duckTargetDb;
        private float _nextButtonScanRealtime;
        private bool _allowEditModePlaybackForTests;
        private uint _pitchRngState = 0x9E3779B9u;

        public static GameAudioService Instance => _instance;
        public AudioMixer Mixer => _mixer;
        public AudioMixerGroup MasterGroup => _masterGroup;
        public AudioMixerGroup BgmGroup => _bgmGroup;
        public AudioMixerGroup BgmDuckGroup => _bgmDuckGroup;
        public AudioMixerGroup SfxGroup => _sfxGroup;
        public AudioMixerGroup UiGroup => _uiGroup;

        public float MasterVolume01 => _masterVol01;
        public float BgmVolume01 => _bgmVol01;
        public float SfxVolume01 => _sfxVol01;
        public float UiVolume01 => _uiVol01;
        public float LastAppliedMasterDb { get; private set; }
        public float LastAppliedBgmDb { get; private set; }
        public float LastAppliedSfxDb { get; private set; }
        public float LastAppliedUiDb { get; private set; }
        public float CurrentDuckDb => _currentDuckDb;
        public string CurrentBgmCue => _currentBgmCue;
        public string LastSceneBgmCue => _lastSceneBgmCue;
        public uint LastSceneConfigId => _lastSceneConfigId;
        public bool IsInBattleMusic => _inBattleMusic;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootstrapOnLoad()
        {
            if (_quitting || !Application.isPlaying) return;
            EnsureInstance(startAmbientBgm: true);
        }

        /// <summary>安全获取或创建服务实例（PlayMode 自动调用，EditMode 仅由测试显式唤醒）。</summary>
        public static GameAudioService EnsureInstance(bool startAmbientBgm = false)
        {
            if (_instance != null) return _instance;
            if (!Application.isPlaying) return null;
            var go = new GameObject("GameAudioService");
            DontDestroyOnLoad(go);
            var svc = go.AddComponent<GameAudioService>();
            if (startAmbientBgm) svc.EnterCityAmbient();
            return svc;
        }

        /// <summary>仅供 EditMode 自动化测试使用，测试完毕需调用 DisposeForTests()。</summary>
        public static GameAudioService CreateForTests()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("GameAudioService_TestHost");
            var svc = go.AddComponent<GameAudioService>();
            svc._allowEditModePlaybackForTests = true;
            svc.InitializeIfNeeded();
            _instance = svc;
            return svc;
        }

        public static void DisposeForTests()
        {
            if (_instance == null) return;
            var go = _instance.gameObject;
            _instance = null;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        public static AudioMixerGroup ResolveSfxGroup()
        {
            if (_instance != null) return _instance._sfxGroup;
            if (Application.isPlaying)
            {
                var svc = EnsureInstance(false);
                return svc != null ? svc._sfxGroup : null;
            }
            var mixer = Resources.Load<AudioMixer>(AudioMixMath.MixerResourcePath);
            if (mixer == null) return null;
            var groups = mixer.FindMatchingGroups(AudioMixMath.GroupSfx);
            return groups != null && groups.Length > 0 ? groups[0] : null;
        }

        /// <summary>由 TianyongMapRuntime / 场景加载器调用：进入对应地图并平滑切换场景音乐。</summary>
        public static void NotifySceneEntered(uint sceneConfigId, string mapKeyOrSceneName = null)
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            svc?.EnterSceneMusic(sceneConfigId, mapKeyOrSceneName);
        }

        /// <summary>退回登录/选角大厅时切回问仙登录音乐。</summary>
        public static void NotifyReturnToLogin()
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            svc?.EnterLoginMusic();
        }

        /// <summary>由 BattleUiRoot.OpenBattle 调用：立即切入常规战斗或首领/论剑战斗音乐。</summary>
        public static void NotifyBattleStarted(bool isBossOrRanked = false)
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            svc?.EnterBattleMusic(isBossOrRanked);
        }

        /// <summary>由 BattleFxPlayer / BattleHitStop 调用：战斗表现启动（仅在 PlayMode 生效）。</summary>
        public static void NotifyBattleFx(string fxId, bool onImpact = true)
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            if (svc == null) return;
            if (!svc._inBattleMusic) svc.EnterBattleMusic(false);
            string cue = AudioMixMath.ResolveBattleFxAudioCue(fxId, out bool duck, out float duckStrength, out float jitter);
            if (!string.IsNullOrEmpty(cue))
            {
                float cooldown = onImpact ? 0.045f : 0.08f;
                int maxConcurrent = onImpact ? 3 : 2;
                float vol = onImpact ? 0.86f : 0.62f;
                svc.PlaySfxCue(cue, vol, jitter, cooldown, maxConcurrent);
            }
            if (onImpact && duck) svc.TriggerDuck(duckStrength, 0.24f);
        }

        /// <summary>由 BattlePresenter.PlayAttack 调用：近战出手挥砍破空声。</summary>
        public static void NotifyBattleAttackSwing(uint skillId = 0u)
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            if (svc == null) return;
            if (!svc._inBattleMusic) svc.EnterBattleMusic(false);
            string cue = skillId != 0u && AudioMixMath.ResolveSkillElement(skillId) != WuxingElement.None
                ? AudioMixMath.ResolveSkillCastCue(skillId)
                : "Battle/sfx_attack_basic";
            svc.PlaySfxCue(cue, 0.72f, 0.05f, 0.05f, 3);
        }

        /// <summary>由 BattlePresenter.PlayCast 调用：技能释放起手音效（与命中爆发分层）。</summary>
        public static void NotifyBattleCast(uint skillId, string fxId = null)
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            if (svc == null) return;
            if (!svc._inBattleMusic) svc.EnterBattleMusic(false);
            string cue = AudioMixMath.ResolveSkillCastCue(skillId, fxId);
            svc.PlaySfxCue(cue, 0.76f, 0.04f, 0.06f, 3);
        }

        /// <summary>由 BattleFxPlayer.PlayTravel 调用：弹道出手破空风声。</summary>
        public static void NotifyBattleProjectile(string fxId)
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            if (svc == null) return;
            if (!svc._inBattleMusic) svc.EnterBattleMusic(false);
            svc.PlaySfxCue("Battle/sfx_projectile_whoosh", 0.64f, 0.05f, 0.06f, 3);
        }

        /// <summary>由 BattlePresenter.ApplyOutcomes 调用：受击音效（普通/暴击/法术/格挡，双变体轮播防机枪感）。</summary>
        public static void NotifyBattleHit(bool isCrit, bool isBlock = false, bool isMagic = false, uint skillId = 0u)
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            if (svc == null) return;
            string cue = AudioMixMath.ResolveHitImpactCue(isCrit, isBlock, isMagic, svc._hitVariantCounter++);
            float vol = isCrit ? 0.92f : (isBlock ? 0.80f : 0.76f);
            svc.PlaySfxCue(cue, vol, 0.045f, 0.04f, 4);
            if (isCrit) svc.TriggerDuck(0.80f, 0.24f);
        }

        /// <summary>由 BattlePresenter 调用：身法闪避。</summary>
        public static void NotifyBattleDodge()
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            svc?.PlaySfxCue("Battle/sfx_dodge", 0.66f, 0.05f, 0.05f, 3);
        }

        /// <summary>由 BattlePresenter 调用：防御/护盾聚气。</summary>
        public static void NotifyBattleDefend()
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            svc?.PlaySfxCue("Battle/sfx_defend", 0.72f, 0.04f, 0.06f, 2);
        }

        /// <summary>由 BattlePresenter 调用：治疗回春。</summary>
        public static void NotifyBattleHeal()
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            svc?.PlaySfxCue("Battle/sfx_heal", 0.76f, 0.03f, 0.07f, 2);
        }

        /// <summary>由 BattlePresenter 调用：单位阵亡。</summary>
        public static void NotifyBattleDeath()
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            if (svc == null) return;
            svc.PlaySfxCue("Battle/sfx_death", 0.82f, 0.04f, 0.08f, 2);
            svc.TriggerDuck(0.45f, 0.20f);
        }

        /// <summary>由 BattlePresenter.PlayVictory 调用：战斗胜负提示音。</summary>
        public static void NotifyBattleOutcome(bool playerWon)
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            if (svc == null) return;
            svc.TriggerDuck(0.65f, 0.45f);
            svc.PlaySfxCue(playerWon ? "Battle/sfx_victory" : "Battle/sfx_defeat", 0.86f, 0.01f, 0.25f, 1);
        }

        /// <summary>由 BattleAfterimagePool.Spawn 调用：冲刺/闪现残影风声（节流防连发）。</summary>
        public static void NotifyAfterimageWhoosh()
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            svc?.PlaySfxCue("Battle/sfx_dodge", 0.44f, 0.05f, 0.14f, 2);
        }

        /// <summary>由 BattleHitStop.Freeze / BattleCameraFx 调用：重击定帧触发短暂压低背景音乐。</summary>
        public static void NotifyImpactDuck(float freezeSeconds)
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            if (svc == null) return;
            float strength = Mathf.Clamp01(freezeSeconds / 0.08f);
            if (strength >= 0.4f) svc.TriggerDuck(strength, Mathf.Max(0.18f, freezeSeconds * 2.5f));
        }

        /// <summary>由 BattleUiRoot.CloseBattle / BattleFxPlayer.Dispose 调用：退出战斗切回当前地图场景音乐。</summary>
        public static void NotifyBattleEnded()
        {
            if (_quitting || !Application.isPlaying || _instance == null) return;
            _instance.ExitBattleToSceneMusic();
        }

        /// <summary>外部场景或世界技能系统快捷播五行/基础技能释放音效。</summary>
        public static void NotifyWorldSkillCast(uint skillId)
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            if (svc == null) return;
            string castCue = AudioMixMath.ResolveSkillCastCue(skillId);
            svc.PlaySfxCue(castCue, 0.74f, 0.04f, 0.06f, 3);
        }

        public static void NotifyWorldHit(bool isCrit, uint skillId = 0u)
        {
            if (_quitting || !Application.isPlaying) return;
            var svc = _instance ?? EnsureInstance(false);
            if (svc == null) return;
            bool isMagic = skillId != 0u && AudioMixMath.ResolveSkillElement(skillId) != WuxingElement.None;
            string hitCue = AudioMixMath.ResolveHitImpactCue(isCrit, isBlock: false, isMagic: isMagic, svc._hitVariantCounter++);
            svc.PlaySfxCue(hitCue, isCrit ? 0.90f : 0.74f, 0.04f, 0.05f, 4);
            if (isCrit) svc.TriggerDuck(0.75f, 0.22f);
            if (skillId != 0u)
            {
                string elemCue = ElementToCue(AudioMixMath.ResolveSkillElement(skillId));
                svc.PlaySfxCue(elemCue, 0.58f, 0.04f, 0.06f, 2);
            }
        }

        private static string ElementToCue(WuxingElement element)
        {
            return element switch
            {
                WuxingElement.Jin => "Battle/sfx_wuxing_jin",
                WuxingElement.Mu => "Battle/sfx_wuxing_mu",
                WuxingElement.Shui => "Battle/sfx_wuxing_shui",
                WuxingElement.Huo => "Battle/sfx_wuxing_huo",
                WuxingElement.Tu => "Battle/sfx_wuxing_tu",
                WuxingElement.Lei => "Battle/sfx_thunder_cast",
                _ => "Battle/sfx_attack_basic",
            };
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            InitializeIfNeeded();
            if (Application.isPlaying) SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            if (!Application.isPlaying) return;
            // AudioMixer.SetFloat() calls inside Awake() can be ignored before DSP init; re-apply in Start().
            ApplyAllMixerVolumes();
            EnsureActiveAudioListener();
            TryStartPendingBgm();
        }

        private void OnApplicationQuit() => _quitting = true;

        private void OnDestroy()
        {
            if (Application.isPlaying) SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_instance == this) _instance = null;
        }

        private void InitializeIfNeeded()
        {
            if (_bgmSources[0] != null) return;
            LoadMixer();
            for (int i = 0; i < _bgmSources.Length; i++)
            {
                var src = CreateChildSource($"BGM_{i}", _bgmDuckGroup ?? _bgmGroup, loop: true);
                src.volume = 0f;
                src.priority = 16;
                _bgmSources[i] = src;
            }
            for (int i = 0; i < _sfxPool.Length; i++)
            {
                var src = CreateChildSource($"SFX_{i}", _sfxGroup, loop: false);
                src.priority = 96;
                _sfxPool[i] = new VoiceSlot { Source = src, CueKey = null, StartedAtRealtime = float.NegativeInfinity };
            }
            for (int i = 0; i < _uiPool.Length; i++)
            {
                var src = CreateChildSource($"UI_{i}", _uiGroup ?? _sfxGroup, loop: false);
                src.priority = 64;
                _uiPool[i] = new VoiceSlot { Source = src, CueKey = null, StartedAtRealtime = float.NegativeInfinity };
            }
            LoadSavedVolumesAndApply();
        }

        private AudioSource CreateChildSource(string childName, AudioMixerGroup group, bool loop)
        {
            var child = new GameObject(childName);
            child.transform.SetParent(transform, false);
            var src = child.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            if (group != null) src.outputAudioMixerGroup = group;
            return src;
        }

        private void LoadMixer()
        {
            _mixer = Resources.Load<AudioMixer>(AudioMixMath.MixerResourcePath);
            if (_mixer == null) return;
            _masterGroup = FindGroup(AudioMixMath.GroupMaster);
            _bgmGroup = FindGroup(AudioMixMath.GroupBgm);
            _bgmDuckGroup = FindGroup(AudioMixMath.GroupBgmDuck) ?? _bgmGroup;
            _sfxGroup = FindGroup(AudioMixMath.GroupSfx);
            _uiGroup = FindGroup(AudioMixMath.GroupUi);
        }

        private AudioMixerGroup FindGroup(string groupName)
        {
            if (_mixer == null || string.IsNullOrEmpty(groupName)) return null;
            var matches = _mixer.FindMatchingGroups(groupName);
            return matches != null && matches.Length > 0 ? matches[0] : null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _boundButtons.RemoveWhere(b => b == null);
            _boundVolumeSliders.RemoveWhere(s => s == null);
            _nextButtonScanRealtime = 0f;
            EnsureActiveAudioListener();
            ScanAndBindUiButtons();
            if (!_inBattleMusic && !string.IsNullOrEmpty(scene.name))
            {
                string sceneCue = AudioMixMath.ResolveSceneBgmCue(0u, scene.name);
                if (!string.Equals(sceneCue, AudioMixMath.BgmLogin, StringComparison.Ordinal))
                    EnterSceneMusic(0u, scene.name);
            }
        }

        private void Update()
        {
            if (!Application.isPlaying && !_allowEditModePlaybackForTests) return;
            float dt = Time.unscaledDeltaTime;
            SyncExternalMasterVolume();
            TryStartPendingBgm();
            StepBgmCrossfade(dt);
            StepDuckEnvelope(dt);

            if (Application.isPlaying && Time.unscaledTime >= _nextButtonScanRealtime)
            {
                _nextButtonScanRealtime = Time.unscaledTime + 0.75f;
                EnsureActiveAudioListener();
                ScanAndBindUiButtons();
            }
        }

        private void LoadSavedVolumesAndApply()
        {
            float listener = Mathf.Clamp01(AudioListener.volume);
            _masterVol01 = Mathf.Clamp01(PlayerPrefs.GetFloat(AudioMixMath.PrefMasterVolume, listener));
            _bgmVol01 = Mathf.Clamp01(PlayerPrefs.GetFloat(AudioMixMath.PrefBgmVolume, DefaultBgmVolume));
            _sfxVol01 = Mathf.Clamp01(PlayerPrefs.GetFloat(AudioMixMath.PrefSfxVolume, DefaultSfxVolume));
            _uiVol01 = Mathf.Clamp01(PlayerPrefs.GetFloat(AudioMixMath.PrefUiVolume, DefaultUiVolume));
            _lastObservedMasterPref = _masterVol01;
            _lastObservedListenerVol = listener;
            ApplyAllMixerVolumes();
        }

        private void SyncExternalMasterVolume()
        {
            float listenerNow = Mathf.Clamp01(AudioListener.volume);
            if (!Mathf.Approximately(listenerNow, _lastObservedListenerVol))
            {
                _lastObservedListenerVol = listenerNow;
                float prefNow = Mathf.Clamp01(PlayerPrefs.GetFloat(AudioMixMath.PrefMasterVolume, listenerNow));
                _masterVol01 = prefNow;
                _lastObservedMasterPref = prefNow;
                ApplyMasterVolumeToMixer();
            }
        }

        public void SetMasterVolume01(float value01, bool persist = true)
        {
            _masterVol01 = Mathf.Clamp01(value01);
            if (persist) PlayerPrefs.SetFloat(AudioMixMath.PrefMasterVolume, _masterVol01);
            _lastObservedMasterPref = _masterVol01;
            ApplyMasterVolumeToMixer();
        }

        public void SetBgmVolume01(float value01, bool persist = true)
        {
            _bgmVol01 = Mathf.Clamp01(value01);
            if (persist) PlayerPrefs.SetFloat(AudioMixMath.PrefBgmVolume, _bgmVol01);
            LastAppliedBgmDb = AudioMixMath.Slider01ToDb(_bgmVol01);
            if (_mixer != null) _mixer.SetFloat(AudioMixMath.ParamBgmDb, LastAppliedBgmDb);
        }

        public void SetSfxVolume01(float value01, bool persist = true)
        {
            _sfxVol01 = Mathf.Clamp01(value01);
            if (persist) PlayerPrefs.SetFloat(AudioMixMath.PrefSfxVolume, _sfxVol01);
            LastAppliedSfxDb = AudioMixMath.Slider01ToDb(_sfxVol01);
            if (_mixer != null) _mixer.SetFloat(AudioMixMath.ParamSfxDb, LastAppliedSfxDb);
        }

        public void SetUiVolume01(float value01, bool persist = true)
        {
            _uiVol01 = Mathf.Clamp01(value01);
            if (persist) PlayerPrefs.SetFloat(AudioMixMath.PrefUiVolume, _uiVol01);
            LastAppliedUiDb = AudioMixMath.Slider01ToDb(_uiVol01);
            if (_mixer != null) _mixer.SetFloat(AudioMixMath.ParamUiDb, LastAppliedUiDb);
        }

        private void ApplyAllMixerVolumes()
        {
            ApplyMasterVolumeToMixer();
            LastAppliedBgmDb = AudioMixMath.Slider01ToDb(_bgmVol01);
            LastAppliedSfxDb = AudioMixMath.Slider01ToDb(_sfxVol01);
            LastAppliedUiDb = AudioMixMath.Slider01ToDb(_uiVol01);
            if (_mixer == null) return;
            _mixer.SetFloat(AudioMixMath.ParamBgmDb, LastAppliedBgmDb);
            _mixer.SetFloat(AudioMixMath.ParamSfxDb, LastAppliedSfxDb);
            _mixer.SetFloat(AudioMixMath.ParamUiDb, LastAppliedUiDb);
            _mixer.SetFloat(AudioMixMath.ParamBgmDuckDb, _currentDuckDb);
        }

        private void ApplyMasterVolumeToMixer()
        {
            LastAppliedMasterDb = AudioMixMath.ComputeMasterMixerDb(_masterVol01, AudioListener.volume);
            if (_mixer == null) return;
            _mixer.SetFloat(AudioMixMath.ParamMasterDb, LastAppliedMasterDb);
        }

        public void EnterLoginMusic()
        {
            _inBattleMusic = false;
            _lastSceneConfigId = 0u;
            _lastSceneBgmCue = AudioMixMath.BgmLogin;
            PlayBgm(AudioMixMath.BgmLogin, targetGain: AudioMixMath.ResolveBgmTargetGain(AudioMixMath.BgmLogin), fadeSeconds: 1.0f);
        }

        public void EnterCityAmbient()
        {
            EnterSceneMusic(1u, "main");
        }

        public void EnterSceneMusic(uint sceneConfigId, string mapKeyOrSceneName = null)
        {
            _lastSceneConfigId = sceneConfigId;
            string cue = AudioMixMath.ResolveSceneBgmCue(sceneConfigId, mapKeyOrSceneName);
            _lastSceneBgmCue = cue;
            if (_inBattleMusic) return;
            PlayBgm(cue, targetGain: AudioMixMath.ResolveBgmTargetGain(cue), fadeSeconds: 1.0f);
        }

        public void EnterBattleMusic(bool isBossOrRanked = false)
        {
            _inBattleMusic = true;
            string cue = AudioMixMath.ResolveBattleBgmCue(isBossOrRanked);
            PlayBgm(cue, targetGain: AudioMixMath.ResolveBgmTargetGain(cue), fadeSeconds: 0.55f);
        }

        public void ExitBattleToSceneMusic()
        {
            _inBattleMusic = false;
            string cue = string.IsNullOrEmpty(_lastSceneBgmCue) ? AudioMixMath.BgmCityMain : _lastSceneBgmCue;
            PlayBgm(cue, targetGain: AudioMixMath.ResolveBgmTargetGain(cue), fadeSeconds: 0.9f);
        }

        public void PlayBgm(string resourceRelativePath, float targetGain = 0.85f, float fadeSeconds = 0.8f)
        {
            InitializeIfNeeded();
            if (string.IsNullOrEmpty(resourceRelativePath)) return;
            if (string.Equals(_currentBgmCue, resourceRelativePath, StringComparison.Ordinal) &&
                _bgmSources[_activeBgmIndex] != null &&
                (_bgmSources[_activeBgmIndex].isPlaying || _pendingBgmPlayIndex == _activeBgmIndex))
                return;

            var clip = LoadClip(resourceRelativePath);
            if (clip == null)
            {
                Debug.LogWarning($"[GameAudio] BGM clip not found: Audio/{resourceRelativePath}");
                return;
            }

            if (clip.loadState == AudioDataLoadState.Unloaded)
                clip.LoadAudioData();

            int nextIdx = (_activeBgmIndex + 1) % _bgmSources.Length;
            var oldSrc = _bgmSources[_activeBgmIndex];
            var nextSrc = _bgmSources[nextIdx];
            if (nextSrc == null) return;

            _currentBgmCue = resourceRelativePath;
            _activeBgmIndex = nextIdx;
            _bgmFromGain = oldSrc != null ? oldSrc.volume : 0f;
            _bgmToGain = Mathf.Clamp01(targetGain);
            _bgmFadeDuration = Mathf.Max(0.05f, fadeSeconds);
            _bgmFadeProgress = 0f;

            nextSrc.clip = clip;
            nextSrc.loop = true;
            // Start slightly above silence so AudioMixer Auto-Suspend never suspends on frame 0.
            nextSrc.volume = Mathf.Min(_bgmToGain, 0.02f);

            if (Application.isPlaying || _allowEditModePlaybackForTests)
            {
                EnsureActiveAudioListener();
                if (clip.loadState == AudioDataLoadState.Loaded)
                {
                    _pendingBgmPlayIndex = -1;
                    nextSrc.Play();
                }
                else
                {
                    // Defer Play() until background/async clip decode finishes so Unity never drops the play call.
                    _pendingBgmPlayIndex = nextIdx;
                }
                if (Application.isPlaying)
                {
                    Debug.Log($"[GameAudio] BGM cue={resourceRelativePath} loadState={clip.loadState} playing={nextSrc.isPlaying} targetGain={_bgmToGain:F2} bgmVol={_bgmVol01:F2} masterVol={_masterVol01:F2}");
                }
            }
        }

        private void TryStartPendingBgm()
        {
            if (_pendingBgmPlayIndex < 0 || _pendingBgmPlayIndex >= _bgmSources.Length) return;
            var src = _bgmSources[_pendingBgmPlayIndex];
            if (src == null || src.clip == null)
            {
                _pendingBgmPlayIndex = -1;
                return;
            }
            if (src.clip.loadState == AudioDataLoadState.Unloaded)
            {
                src.clip.LoadAudioData();
                return;
            }
            if (src.clip.loadState == AudioDataLoadState.Failed)
            {
                Debug.LogWarning($"[GameAudio] BGM clip failed to load: {_currentBgmCue}");
                _pendingBgmPlayIndex = -1;
                return;
            }
            if (src.clip.loadState == AudioDataLoadState.Loaded)
            {
                _pendingBgmPlayIndex = -1;
                if (!src.isPlaying)
                {
                    src.volume = Mathf.Max(src.volume, Mathf.Min(_bgmToGain, 0.02f));
                    src.Play();
                    if (Application.isPlaying)
                        Debug.Log($"[GameAudio] BGM deferred play started cue={_currentBgmCue} playing={src.isPlaying}");
                }
            }
        }

        private void EnsureActiveAudioListener()
        {
            if (!Application.isPlaying) return;
            var listeners = FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            int externalEnabled = 0;
            for (int i = 0; i < listeners.Length; i++)
            {
                var l = listeners[i];
                if (l == null || !l.enabled || !l.gameObject.activeInHierarchy) continue;
                if (l != _fallbackListener) externalEnabled++;
            }
            if (externalEnabled > 0)
            {
                if (_fallbackListener != null && _fallbackListener.enabled)
                    _fallbackListener.enabled = false;
                return;
            }
            if (_fallbackListener == null)
            {
                _fallbackListener = gameObject.GetComponent<AudioListener>() ?? gameObject.AddComponent<AudioListener>();
            }
            if (!_fallbackListener.enabled)
                _fallbackListener.enabled = true;
        }

        public void TriggerDuck(float strength01 = 1f, float holdSeconds = 0.24f)
        {
            float strength = Mathf.Clamp01(strength01);
            _duckTargetDb = Mathf.Lerp(0f, AudioMixMath.DefaultDuckDb, strength);
            _duckHoldUntilRealtime = Mathf.Max(_duckHoldUntilRealtime, Time.realtimeSinceStartup + Mathf.Max(0.05f, holdSeconds));
        }

        /// <summary>供 EditMode/单元测试直接按给定步长推进 Duck 包络，不依赖真实帧率等待。</summary>
        public void StepSimulationForTests(float deltaSeconds)
        {
            StepBgmCrossfade(deltaSeconds);
            StepDuckEnvelope(deltaSeconds);
        }

        private void StepBgmCrossfade(float dt)
        {
            if (_bgmFadeProgress >= 1f) return;
            _bgmFadeProgress = Mathf.Clamp01(_bgmFadeProgress + dt / Mathf.Max(0.05f, _bgmFadeDuration));
            int prevIdx = (_activeBgmIndex + 1) % _bgmSources.Length;
            var active = _bgmSources[_activeBgmIndex];
            var prev = _bgmSources[prevIdx];
            if (active != null) active.volume = Mathf.Lerp(0f, _bgmToGain, _bgmFadeProgress);
            if (prev != null)
            {
                prev.volume = Mathf.Lerp(_bgmFromGain, 0f, _bgmFadeProgress);
                if (_bgmFadeProgress >= 1f && prev.isPlaying) prev.Stop();
            }
        }

        private void StepDuckEnvelope(float dt)
        {
            float target = Time.realtimeSinceStartup <= _duckHoldUntilRealtime ? _duckTargetDb : 0f;
            float next = AudioMixMath.StepDuckDb(_currentDuckDb, target, dt);
            if (!Mathf.Approximately(next, _currentDuckDb))
            {
                _currentDuckDb = next;
                if (_mixer != null) _mixer.SetFloat(AudioMixMath.ParamBgmDuckDb, _currentDuckDb);
            }
        }

        public bool PlayUiClick() => PlayUiCue("UI/ui_click", 0.68f, 0.04f, 0.03f, 2);
        public bool PlayUiSwitch() => PlayUiCue("UI/ui_switch", 0.72f, 0.03f, 0.04f, 2);
        public bool PlayUiPopup() => PlayUiCue("UI/ui_popup", 0.76f, 0.03f, 0.06f, 2);
        public bool PlayUiClose() => PlayUiCue("UI/ui_close", 0.68f, 0.03f, 0.05f, 2);

        public bool PlayUiCue(
            string cueRelativePath,
            float volume = 0.75f,
            float pitchJitter = 0.035f,
            float minCooldownSeconds = 0.03f,
            int maxConcurrent = 2)
        {
            return PlayPooledCue(_uiPool, cueRelativePath, volume, pitchJitter, minCooldownSeconds, maxConcurrent);
        }

        public bool PlaySfxCue(
            string cueRelativePath,
            float volume = 0.85f,
            float pitchJitter = AudioMixMath.DefaultPitchJitter,
            float minCooldownSeconds = 0.045f,
            int maxConcurrent = 3)
        {
            return PlayPooledCue(_sfxPool, cueRelativePath, volume, pitchJitter, minCooldownSeconds, maxConcurrent);
        }

        private bool PlayPooledCue(
            VoiceSlot[] pool,
            string cueRelativePath,
            float volume,
            float pitchJitter,
            float minCooldownSeconds,
            int maxConcurrent)
        {
            if (string.IsNullOrEmpty(cueRelativePath)) return false;
            if (!Application.isPlaying && !_allowEditModePlaybackForTests) return false;
            InitializeIfNeeded();

            float now = Time.realtimeSinceStartup;
            float lastTime = _lastCueRealtime.TryGetValue(cueRelativePath, out var t) ? t : float.NegativeInfinity;
            int sameCueActive = 0;
            int freeSlot = -1;
            int oldestSlot = 0;
            float oldestStart = float.PositiveInfinity;

            for (int i = 0; i < pool.Length; i++)
            {
                var src = pool[i].Source;
                if (src == null) continue;
                bool playing = src.isPlaying;
                if (!playing && freeSlot < 0) freeSlot = i;
                if (playing && string.Equals(pool[i].CueKey, cueRelativePath, StringComparison.Ordinal))
                    sameCueActive++;
                if (pool[i].StartedAtRealtime < oldestStart)
                {
                    oldestStart = pool[i].StartedAtRealtime;
                    oldestSlot = i;
                }
            }

            if (!AudioMixMath.CanTriggerCue(lastTime, now, minCooldownSeconds, sameCueActive, maxConcurrent))
                return false;

            var clip = LoadClip(cueRelativePath);
            if (clip == null) return false;
            if (clip.loadState == AudioDataLoadState.Unloaded)
                clip.LoadAudioData();

            int chosenIdx = freeSlot >= 0 ? freeSlot : oldestSlot;
            var chosen = pool[chosenIdx].Source;
            if (chosen == null) return false;

            chosen.Stop();
            chosen.clip = clip;
            chosen.volume = Mathf.Clamp01(volume);
            chosen.pitch = AudioMixMath.ResolvePitchMultiplier(NextUnitRandom(), pitchJitter);
            chosen.Play();

            pool[chosenIdx].CueKey = cueRelativePath;
            pool[chosenIdx].StartedAtRealtime = now;
            _lastCueRealtime[cueRelativePath] = now;
            return true;
        }

        private AudioClip LoadClip(string cueRelativePath)
        {
            if (_clipCache.TryGetValue(cueRelativePath, out var cached) && cached != null)
                return cached;
            string fullPath = cueRelativePath.StartsWith("Audio/", StringComparison.Ordinal)
                ? cueRelativePath
                : "Audio/" + cueRelativePath;
            var clip = Resources.Load<AudioClip>(fullPath);
            if (clip != null) _clipCache[cueRelativePath] = clip;
            return clip;
        }

        private float NextUnitRandom()
        {
            _pitchRngState = _pitchRngState * 1664525u + 1013904223u;
            return (_pitchRngState >> 8) / 16777215f;
        }

        private void ScanAndBindUiButtons()
        {
            var buttons = FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < buttons.Length; i++)
            {
                var btn = buttons[i];
                if (btn == null) continue;
                if (_boundButtons.Add(btn))
                    btn.onClick.AddListener(HandleBoundButtonClick);
            }

            var sliders = FindObjectsByType<Slider>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < sliders.Length; i++)
            {
                var sl = sliders[i];
                if (sl == null) continue;
                if (string.Equals(sl.name, "CitySettingsVolumeSlider", StringComparison.Ordinal) ||
                    string.Equals(sl.name, "SettingsVolumeSlider", StringComparison.Ordinal))
                {
                    if (_boundVolumeSliders.Add(sl))
                        sl.onValueChanged.AddListener(HandleBoundMasterSliderChanged);
                }
                else if (string.Equals(sl.name, "SettingsBgmVolumeSlider", StringComparison.Ordinal))
                {
                    if (_boundVolumeSliders.Add(sl))
                        sl.onValueChanged.AddListener(HandleBoundBgmSliderChanged);
                }
                else if (string.Equals(sl.name, "SettingsSfxVolumeSlider", StringComparison.Ordinal))
                {
                    if (_boundVolumeSliders.Add(sl))
                        sl.onValueChanged.AddListener(HandleBoundSfxSliderChanged);
                }
            }
        }

        private void HandleBoundButtonClick() => PlayUiClick();

        private void HandleBoundMasterSliderChanged(float value)
        {
            SetMasterVolume01(value, persist: false);
        }

        private void HandleBoundBgmSliderChanged(float value)
        {
            SetBgmVolume01(value, persist: true);
        }

        private void HandleBoundSfxSliderChanged(float value)
        {
            SetSfxVolume01(value, persist: true);
        }
    }
}
