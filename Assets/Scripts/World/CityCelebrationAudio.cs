using System;
using System.Collections.Generic;
using MmorpgClient.Audio;
using MmorpgClient.Game.Appearance;
using MmorpgClient.Game.SpiritShop;
using UnityEngine;

namespace MmorpgClient.World
{
    /// <summary>
    /// 主城庆典「烟花与醒狮」音效播放器（最多 2 路并发、0.6s 节流、±4% 随机音高微变、
    /// 统一路由至 AudioMixer/SFX 总线，并保留无音频文件时的轻量 PCM 回退）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CityCelebrationAudio : MonoBehaviour
    {
        private const int MaxConcurrentTracks = 2;
        private const float MinTriggerIntervalSec = 0.6f;
        private const float PitchJitter = 0.04f;
        private const int SampleRate = 22050;
        private const string AudioResourceRoot = "Audio/Celebration/";

        private readonly AudioSource[] _sources = new AudioSource[MaxConcurrentTracks];
        private readonly Dictionary<string, AudioClip> _clipCache = new(StringComparer.Ordinal);
        private readonly List<AudioClip> _proceduralClips = new();
        private int _nextSourceIndex;
        private float _lastTriggerAt = float.NegativeInfinity;
        private bool _muted;
        private uint _pitchSeed = 0x51A92F13u;

        public bool Muted
        {
            get => _muted;
            set
            {
                if (_muted == value) return;
                _muted = value;
                if (_muted) StopAll();
            }
        }

        private void Awake() => EnsureSources();

        private void EnsureSources()
        {
            var sfxGroup = GameAudioService.ResolveSfxGroup();
            for (int i = 0; i < _sources.Length; i++)
            {
                if (_sources[i] == null)
                {
                    var src = gameObject.AddComponent<AudioSource>();
                    src.playOnAwake = false;
                    src.loop = false;
                    src.spatialBlend = 0f;
                    src.volume = 0.42f;
                    _sources[i] = src;
                }
                if (sfxGroup != null && _sources[i].outputAudioMixerGroup != sfxGroup)
                    _sources[i].outputAudioMixerGroup = sfxGroup;
            }
        }

        private void OnDisable() => StopAll();

        private void OnDestroy()
        {
            StopAll();
            for (int i = 0; i < _proceduralClips.Count; i++)
            {
                if (_proceduralClips[i] != null)
                    Destroy(_proceduralClips[i]);
            }
            _proceduralClips.Clear();
            _clipCache.Clear();
        }

        public void StopAll()
        {
            for (int i = 0; i < _sources.Length; i++)
            {
                if (_sources[i] != null && _sources[i].isPlaying)
                    _sources[i].Stop();
            }
        }

        public void PlayForCelebration(uint celebrationKind, uint itemConfigId, bool bypassCooldown = false)
        {
            if (_muted) return;
            string cueKey;
            float volume;
            if (itemConfigId == SpiritShopModels.ItemSpringFirecracker)
            {
                cueKey = "sfx_firecracker";
                volume = 0.36f;
            }
            else if (celebrationKind == CityCelebrationKind.LionDance)
            {
                cueKey = "sfx_lion_dance_drum";
                volume = 0.44f;
            }
            else if (celebrationKind == CityCelebrationKind.GrandFireworks
                     || celebrationKind == CityCelebrationKind.Fireworks)
            {
                cueKey = "sfx_firework_burst";
                volume = celebrationKind == CityCelebrationKind.GrandFireworks ? 0.48f : 0.40f;
            }
            else
            {
                cueKey = "sfx_lantern_chime";
                volume = 0.34f;
            }
            PlayCue(cueKey, volume, bypassCooldown);
        }

        public void PlayCheerSfx()
        {
            if (_muted) return;
            PlayCue("sfx_cheer_gong", 0.38f, bypassCooldown: true);
        }

        private void PlayCue(string cueKey, float volume, bool bypassCooldown)
        {
            if (_muted || string.IsNullOrEmpty(cueKey)) return;
            EnsureSources();
            float now = Time.realtimeSinceStartup;
            if (!bypassCooldown && now - _lastTriggerAt < MinTriggerIntervalSec) return;
            var clip = ResolveClip(cueKey);
            if (clip == null) return;

            AudioSource chosen = null;
            for (int i = 0; i < _sources.Length; i++)
            {
                int idx = (_nextSourceIndex + i) % _sources.Length;
                if (_sources[idx] != null && !_sources[idx].isPlaying)
                {
                    chosen = _sources[idx];
                    _nextSourceIndex = (idx + 1) % _sources.Length;
                    break;
                }
            }
            if (chosen == null)
            {
                if (!bypassCooldown) return;
                chosen = _sources[_nextSourceIndex];
                _nextSourceIndex = (_nextSourceIndex + 1) % _sources.Length;
            }
            if (chosen == null) return;
            var sfxGroup = GameAudioService.ResolveSfxGroup();
            if (sfxGroup != null && chosen.outputAudioMixerGroup != sfxGroup)
                chosen.outputAudioMixerGroup = sfxGroup;
            _pitchSeed = _pitchSeed * 1664525u + 1013904223u;
            float unitRand = (_pitchSeed >> 8) / 16777215f;
            chosen.Stop();
            chosen.clip = clip;
            chosen.pitch = AudioMixMath.ResolvePitchMultiplier(unitRand, PitchJitter);
            chosen.volume = Mathf.Clamp01(volume);
            chosen.Play();
            _lastTriggerAt = now;
        }

        private AudioClip ResolveClip(string cueKey)
        {
            if (_clipCache.TryGetValue(cueKey, out var cached))
                return cached;

            var loaded = Resources.Load<AudioClip>(AudioResourceRoot + cueKey);
            if (loaded != null)
            {
                _clipCache[cueKey] = loaded;
                return loaded;
            }

            var generated = BuildProceduralClip(cueKey);
            if (generated != null)
            {
                _proceduralClips.Add(generated);
                _clipCache[cueKey] = generated;
            }
            return generated;
        }

        private static AudioClip BuildProceduralClip(string cueKey)
        {
            try
            {
                return cueKey switch
                {
                    "sfx_firecracker" => CreateFirecrackerClip(),
                    "sfx_lion_dance_drum" => CreateLionDanceDrumClip(),
                    "sfx_lantern_chime" => CreatePentatonicChimeClip(false),
                    "sfx_cheer_gong" => CreatePentatonicChimeClip(true),
                    _ => CreateFireworkBurstClip(),
                };
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static AudioClip CreateFirecrackerClip()
        {
            int samples = (int)(SampleRate * 0.55f);
            var data = new float[samples];
            uint seed = 0x51A92F13u;
            int[] popStarts = { 0, 1800, 3900, 5600, 7400, 9600 };
            for (int p = 0; p < popStarts.Length; p++)
            {
                int start = popStarts[p];
                int len = Math.Min(1300, samples - start);
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)SampleRate;
                    float env = Mathf.Exp(-t * 48f);
                    seed = seed * 1664525u + 1013904223u;
                    float noise = ((seed >> 9) & 0xFFFF) / 32768f - 1f;
                    float snap = Mathf.Sin(2f * Mathf.PI * (920f - p * 40f) * t);
                    data[start + i] += (noise * 0.72f + snap * 0.28f) * env * 0.65f;
                }
            }
            return BakeClip("proc_sfx_firecracker", data);
        }

        private static AudioClip CreateFireworkBurstClip()
        {
            int samples = (int)(SampleRate * 0.90f);
            var data = new float[samples];
            uint seed = 0x9C3E7B41u;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float boomEnv = Mathf.Exp(-t * 9.5f);
                float boom = Mathf.Sin(2f * Mathf.PI * (125f * Mathf.Exp(-t * 2.2f) + 46f) * t) * boomEnv;
                float shimmerEnv = t < 0.05f ? t / 0.05f : Mathf.Exp(-(t - 0.05f) * 3.8f);
                seed = seed * 1664525u + 1013904223u;
                float noise = ((seed >> 9) & 0xFFFF) / 32768f - 1f;
                float sparkle = Mathf.Sin(2f * Mathf.PI * 1320f * t) * 0.14f + noise * 0.36f;
                data[i] = Mathf.Clamp((boom * 0.62f + sparkle * shimmerEnv * 0.45f), -0.95f, 0.95f);
            }
            return BakeClip("proc_sfx_firework_burst", data);
        }

        private static AudioClip CreateLionDanceDrumClip()
        {
            // 咚-咚-锵 经典喜庆醒狮三拍节奏
            int samples = (int)(SampleRate * 0.88f);
            var data = new float[samples];
            uint seed = 0x3D4A8825u;
            int beat1 = 0;
            int beat2 = (int)(SampleRate * 0.24f);
            int gong = (int)(SampleRate * 0.46f);
            for (int i = 0; i < samples; i++)
            {
                float v = 0f;
                if (i >= beat1 && i < beat1 + 5500)
                {
                    float t = (i - beat1) / (float)SampleRate;
                    v += Mathf.Sin(2f * Mathf.PI * (112f * Mathf.Exp(-t * 4f) + 58f) * t) * Mathf.Exp(-t * 14f) * 0.65f;
                }
                if (i >= beat2 && i < beat2 + 5500)
                {
                    float t = (i - beat2) / (float)SampleRate;
                    v += Mathf.Sin(2f * Mathf.PI * (124f * Mathf.Exp(-t * 4f) + 62f) * t) * Mathf.Exp(-t * 14f) * 0.62f;
                }
                if (i >= gong)
                {
                    float t = (i - gong) / (float)SampleRate;
                    float env = Mathf.Exp(-t * 6.5f);
                    seed = seed * 1664525u + 1013904223u;
                    float noise = ((seed >> 9) & 0xFFFF) / 32768f - 1f;
                    float metal = Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.38f
                        + Mathf.Sin(2f * Mathf.PI * 786f * t) * 0.28f
                        + Mathf.Sin(2f * Mathf.PI * 1190f * t) * 0.16f
                        + noise * 0.25f;
                    v += metal * env * 0.58f;
                }
                data[i] = Mathf.Clamp(v, -0.95f, 0.95f);
            }
            return BakeClip("proc_sfx_lion_dance_drum", data);
        }

        private static AudioClip CreatePentatonicChimeClip(bool festiveGong)
        {
            int samples = (int)(SampleRate * 0.62f);
            var data = new float[samples];
            float f1 = festiveGong ? 587.33f : 523.25f; // D5 / C5
            float f2 = festiveGong ? 880.00f : 659.25f; // A5 / E5
            float f3 = festiveGong ? 1174.66f : 783.99f; // D6 / G5
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float env1 = Mathf.Exp(-t * 6.0f);
                float env2 = t > 0.08f ? Mathf.Exp(-(t - 0.08f) * 6.5f) : 0f;
                float env3 = t > 0.16f ? Mathf.Exp(-(t - 0.16f) * 7.2f) : 0f;
                float s = Mathf.Sin(2f * Mathf.PI * f1 * t) * env1 * 0.38f
                    + Mathf.Sin(2f * Mathf.PI * f2 * t) * env2 * 0.32f
                    + Mathf.Sin(2f * Mathf.PI * f3 * t) * env3 * 0.26f;
                data[i] = Mathf.Clamp(s, -0.9f, 0.9f);
            }
            return BakeClip(festiveGong ? "proc_sfx_cheer_gong" : "proc_sfx_lantern_chime", data);
        }

        private static AudioClip BakeClip(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
