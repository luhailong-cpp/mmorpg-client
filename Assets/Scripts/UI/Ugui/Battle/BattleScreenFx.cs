using System.Collections;
using System.Collections.Generic;
using MmorpgClient.Audio;
using MmorpgClient.Game.Battle.Presentation;
using MmorpgClient.UI.Ugui.Tweening;
using UnityEngine;

namespace MmorpgClient.UI.Ugui.Battle
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 暴击与标准命中顿帧(turn-battle-presentation.md §3 Camera/Screen FX):
    /// 战斗表现全部走 realtime tween 且忽略 Time.timeScale,所以顿帧不能用 timeScale;
    /// 这里通过原生调度器的暂停快照冻结当前活跃 tween,再按 realtime 恢复。
    /// 标准命中 45ms(30-60ms)、暴击/大招 80ms; 顿帧期间新建的 tween 不受影响(飘字弹出等照常)。
    /// 支持单调代次守卫与 Reset(),防止 Abort/切战或宿主销毁后永久遗留冻结状态。
    /// </summary>
    public static class BattleHitStop
    {
        public const float LightFreezeSeconds = 0.035f;
        public const float StandardFreezeSeconds = 0.045f;
        public const float HeavyFreezeSeconds = 0.06f;
        public const float CritFreezeSeconds = 0.08f;
        public const float MaxFreezeSeconds = 0.5f;

        private static readonly List<(int generation, RealtimeTweenPauseSnapshot snapshot)> ActiveSnapshots = new();
        private static int _generation;

        /// <summary>原生 tween 调度器始终支持顿帧。</summary>
        public static bool IsAvailable => true;
        public static int ActiveFreezeCount => ActiveSnapshots.Count;

        /// <summary>冻结当前所有 tween seconds 秒(realtime)。返回是否真的冻结了。</summary>
        public static bool Freeze(MonoBehaviour runner, float seconds)
        {
            if (runner == null || float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds <= 0f) return false;
            float clampedSeconds = Mathf.Min(seconds, MaxFreezeSeconds);
            var snapshot = RealtimeTween.PauseSnapshot();
            int generation = _generation;
            ActiveSnapshots.Add((generation, snapshot));
            GameAudioService.NotifyImpactDuck(clampedSeconds);
            runner.StartCoroutine(CoResume(snapshot, generation, clampedSeconds));
            return true;
        }

        /// <summary>立即恢复所有因 BattleHitStop 挂起的快照，并令未唤醒的旧协程失效。</summary>
        public static void Reset()
        {
            _generation++;
            if (ActiveSnapshots.Count == 0) return;
            for (int i = 0; i < ActiveSnapshots.Count; i++)
                ActiveSnapshots[i].snapshot?.Resume();
            ActiveSnapshots.Clear();
        }

        private static IEnumerator CoResume(RealtimeTweenPauseSnapshot snapshot, int generation, float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            if (generation != _generation) yield break;
            for (int i = ActiveSnapshots.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(ActiveSnapshots[i].snapshot, snapshot))
                {
                    ActiveSnapshots.RemoveAt(i);
                    break;
                }
            }
            snapshot.Resume();
        }
    }

    /// <summary>
    /// 舞台级屏幕表现:采用 trauma^2 创伤平方衰减与多频复合微震模型(暴击 6px、0.25s)后回中,
    /// 使用 IgnoreEngineTimeScale 实时推进并保持与 RealtimeTween.IsTweening(_stage) 的兼容性,
    /// 并受无障碍 <see cref="GlobalShakeScale"/> 统一缩放。Reset() 在 Abort 时把舞台根节点复位。
    /// </summary>
    public sealed class BattleCameraFx
    {
        public const float LightShakePixels = 3.5f;
        public const float CritShakePixels = 6f;
        public const float HeavyShakePixels = 9f;
        public const float CritShakeSeconds = 0.25f;

        private static float _globalShakeScale = 1f;
        /// <summary>全局震屏强度缩放 [0, 1]（0 表示无障碍减弱震屏关闭）。</summary>
        public static float GlobalShakeScale
        {
            get => _globalShakeScale;
            set => _globalShakeScale = float.IsNaN(value) ? 1f : Mathf.Clamp01(value);
        }

        private readonly RectTransform _stage;
        private readonly Vector2 _basePos;
        private float _trauma01;

        public float CurrentTrauma01 => _trauma01;

        public BattleCameraFx(RectTransform stage)
        {
            _stage = stage;
            _basePos = stage != null ? stage.anchoredPosition : Vector2.zero;
        }

        /// <summary>按 trauma ∈ [0, 1] 叠加创伤，应用 trauma^2 平方包络微震屏。</summary>
        public void ShakeTrauma(float addTrauma01, float maxPixels = HeavyShakePixels, float seconds = CritShakeSeconds)
        {
            if (float.IsNaN(addTrauma01) || float.IsInfinity(addTrauma01) || addTrauma01 <= 0f) return;
            _trauma01 = Mathf.Clamp01(_trauma01 + addTrauma01);
            Shake(maxPixels * (_trauma01 * _trauma01), seconds);
        }

        /// <summary>震屏:amplitude 像素、seconds 秒,按二次包络衰减到 0 后回中。</summary>
        public void Shake(float amplitude = CritShakePixels, float seconds = CritShakeSeconds)
        {
            if (_stage == null) return;
            if (float.IsNaN(amplitude) || float.IsInfinity(amplitude) || float.IsNaN(seconds) || float.IsInfinity(seconds))
                return;
            float scaledAmplitude = Mathf.Max(0f, amplitude) * _globalShakeScale;
            RealtimeTween.Kill(_stage);
            var stage = _stage;
            var basePos = _basePos;
            if (scaledAmplitude <= 0f || seconds <= 0f)
            {
                _trauma01 = 0f;
                stage.anchoredPosition = basePos;
                return;
            }
            float duration = BattleTempo.Scale(seconds);
            float phase = (Time.realtimeSinceStartup * 13.37f) % 6.283185f;
            if (float.IsNaN(phase) || float.IsInfinity(phase)) phase = 0f;
            RealtimeTween.To(0f, 1f, duration).SetEase(RealtimeEase.Linear)
                .SetIgnoreEngineTimeScale(true).SetTarget(stage)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (stage == null) return;
                    float u = Mathf.Clamp01(t.Value.x);
                    float decay = (1f - u) * (1f - u);
                    float wave = u * 28f + phase;
                    float ox = (Mathf.Sin(wave * 1.07f) * 0.65f + Mathf.Sin(wave * 1.91f + 1.1f) * 0.35f) * scaledAmplitude * decay;
                    float oy = (Mathf.Cos(wave * 1.29f + 0.5f) * 0.60f + Mathf.Sin(wave * 2.13f + 2.0f) * 0.40f) * scaledAmplitude * decay;
                    stage.anchoredPosition = basePos + new Vector2(ox, oy);
                }))
                .OnComplete((RealtimeTweenCallback)(() =>
                {
                    _trauma01 = 0f;
                    if (stage != null) stage.anchoredPosition = basePos;
                }));
        }

        public void Reset()
        {
            _trauma01 = 0f;
            if (_stage == null) return;
            RealtimeTween.Kill(_stage);
            _stage.anchoredPosition = _basePos;
        }
    }
}
