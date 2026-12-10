using System.Collections;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.Tweening;
using NUnit.Framework;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Battle
{
    public sealed class BattleScreenFxTests
    {
        private GameObject _host;
        private TestRunner _runner;
        private GameObject _stageGo;
        private float _savedShakeScale;

        private sealed class TestRunner : MonoBehaviour { }

        [SetUp]
        public void SetUp()
        {
            _savedShakeScale = BattleCameraFx.GlobalShakeScale;
            BattleCameraFx.GlobalShakeScale = 1f;
            BattleHitStop.Reset();
            _host = new GameObject("BattleScreenFxTests_Host");
            _runner = _host.AddComponent<TestRunner>();
            _stageGo = new GameObject("BattleScreenFxTests_Stage", typeof(RectTransform));
        }

        [TearDown]
        public void TearDown()
        {
            BattleHitStop.Reset();
            BattleCameraFx.GlobalShakeScale = _savedShakeScale;
            RealtimeTween.Kill(_stageGo?.GetComponent<RectTransform>());
            if (_stageGo != null) Object.DestroyImmediate(_stageGo);
            if (_host != null) Object.DestroyImmediate(_host);
        }

        [Test]
        public void HitStop_FreezeAndReset_ImmediatelyResumesPausedTweensAndGuardsStaleInputs()
        {
            var token = new object();
            var tweener = RealtimeTween.To(0f, 10f, 1f).SetTarget(token);
            try
            {
                Assert.That(BattleHitStop.Freeze(_runner, float.NaN), Is.False);
                Assert.That(BattleHitStop.Freeze(_runner, 0f), Is.False);
                Assert.That(BattleHitStop.Freeze(null, 0.08f), Is.False);
                Assert.That(tweener.IsPaused, Is.False);

                Assert.That(BattleHitStop.Freeze(_runner, 0.08f), Is.True);
                Assert.That(BattleHitStop.ActiveFreezeCount, Is.EqualTo(1));
                Assert.That(tweener.IsPaused, Is.True);

                BattleHitStop.Reset();
                Assert.That(BattleHitStop.ActiveFreezeCount, Is.Zero);
                Assert.That(tweener.IsPaused, Is.False);
            }
            finally
            {
                RealtimeTween.Kill(token);
            }
        }

        [Test]
        public void CameraFx_GlobalShakeScaleZero_SuppressesShakeAndRestoresBasePosition()
        {
            var stage = _stageGo.GetComponent<RectTransform>();
            stage.anchoredPosition = new Vector2(12f, -8f);
            var fx = new BattleCameraFx(stage);

            BattleCameraFx.GlobalShakeScale = -0.5f; // 钳制为 0
            Assert.That(BattleCameraFx.GlobalShakeScale, Is.Zero);

            fx.Shake(BattleCameraFx.CritShakePixels, BattleCameraFx.CritShakeSeconds);
            Assert.That(RealtimeTween.IsTweening(stage), Is.False);
            Assert.That(stage.anchoredPosition, Is.EqualTo(new Vector2(12f, -8f)));

            BattleCameraFx.GlobalShakeScale = 0.5f;
            fx.Shake(float.NaN, BattleCameraFx.CritShakeSeconds);
            Assert.That(RealtimeTween.IsTweening(stage), Is.False);

            fx.Shake(BattleCameraFx.CritShakePixels, BattleCameraFx.CritShakeSeconds);
            Assert.That(RealtimeTween.IsTweening(stage), Is.True);
            fx.Reset();
            Assert.That(RealtimeTween.IsTweening(stage), Is.False);
        }
    }
}
