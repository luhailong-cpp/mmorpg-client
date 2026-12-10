using System;
using System.Collections.Generic;
using System.Reflection;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.Tweening;
using MmorpgClient.World;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Battle
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>角色 4 段动作打击感、0.08s 克制受击闪白、trauma^2 震屏与五行战斗特效闭环验证。</summary>
    public sealed class BattleFeelAndWuxingVfxTests
    {
        private readonly List<UnityEngine.Object> _createdObjects = new();

        [TearDown]
        public void TearDown()
        {
            BattleHitStop.Reset();
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null) UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
            }
            _createdObjects.Clear();
        }

        [Test]
        public void SkeletalActorController_ExecutesFourStageAttackAndPreservesFacingSign()
        {
            var root = new GameObject("FeelActorHost");
            _createdObjects.Add(root);

            var flip = new GameObject("RigFlipRoot").transform;
            flip.SetParent(root.transform, false);
            flip.localScale = new Vector3(-2f, 2f, 1f);

            var bodyGo = new GameObject("BodySprite", typeof(SpriteRenderer));
            bodyGo.transform.SetParent(flip, false);
            var sr = bodyGo.GetComponent<SpriteRenderer>();
            sr.color = new Color(0.85f, 0.9f, 0.95f, 0.9f);

            var ctrl = root.AddComponent<Qdao2DSkeletalActorController>();
            ctrl.ConfigureBindings(null, flip, null, null, null);
            ctrl.SetFacingEast(false);

            bool impacted = false;
            ctrl.PlayAttack(() => impacted = true);
            Assert.That(ctrl.CurrentFeelStage, Is.EqualTo(QdaoFeelStage.Anticipation), "Stage 1: 起手蓄力前摇");
            ctrl.StepFeelForTests(0.05f);
            Assert.That(flip.localScale.x, Is.LessThan(0f), "蓄力阶段必须保持面朝左侧的负 X 镜像符号");
            Assert.That(Mathf.Abs(flip.localScale.x), Is.GreaterThan(2.0f), "前摇压缩阶段应有微幅拉宽 squash");

            ctrl.OnAttackImpact();
            Assert.That(impacted, Is.True);
            Assert.That(ctrl.CurrentFeelStage, Is.EqualTo(QdaoFeelStage.Burst), "Stage 2: 爆发瞬间 stretch");
            ctrl.StepFeelForTests(0.03f);
            Assert.That(flip.localScale.x, Is.LessThan(0f));

            ctrl.StepFeelForTests(0.05f);
            Assert.That(ctrl.CurrentFeelStage, Is.EqualTo(QdaoFeelStage.FollowThrough), "Stage 4: 收招缓冲");

            ctrl.StepFeelForTests(0.20f);
            Assert.That(ctrl.CurrentFeelStage, Is.EqualTo(QdaoFeelStage.None));
            Assert.That(flip.localScale, Is.EqualTo(new Vector3(-2f, 2f, 1f)));
            Assert.That(flip.localPosition, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void SkeletalActorController_HitFlashLasts80msRestoresBaseColorAndRecoilSettles()
        {
            var root = new GameObject("HitFeelActor");
            _createdObjects.Add(root);

            var flip = new GameObject("RigFlipRoot").transform;
            flip.SetParent(root.transform, false);
            var sr = new GameObject("Torso", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            sr.transform.SetParent(flip, false);
            var origColor = new Color(0.45f, 0.72f, 0.65f, 0.88f);
            sr.color = origColor;

            var ctrl = root.AddComponent<Qdao2DSkeletalActorController>();
            ctrl.ConfigureBindings(null, flip, null, null, null);

            ctrl.PlayHit(isCrit: true, knockbackDirX: 1f);
            Assert.That(ctrl.CurrentFeelStage, Is.EqualTo(QdaoFeelStage.HitStop));
            Assert.That(ctrl.IsHitFlashActive, Is.True);
            Assert.That(ctrl.IsHitStopActive, Is.True);
            Assert.That(sr.color.r, Is.GreaterThan(origColor.r), "命中瞬间应触发克制高明度白闪");
            Assert.That(sr.color.a, Is.EqualTo(origColor.a).Within(0.001f), "白闪不得破坏原本半透明通道");

            // 推过 60ms HitStop 与 80ms 白闪窗
            ctrl.StepFeelForTests(0.04f);
            Assert.That(ctrl.IsHitFlashActive, Is.True);
            Assert.That(ctrl.IsHitStopActive, Is.True);

            ctrl.StepFeelForTests(0.05f);
            Assert.That(ctrl.IsHitFlashActive, Is.False, "0.08s 后白闪必须结束并精准恢复原色");
            Assert.That(ctrl.IsHitStopActive, Is.False, "暴击 60ms 定帧应在 90ms 时完全恢复");
            Assert.That(sr.color.r, Is.EqualTo(origColor.r).Within(0.002f));
            Assert.That(sr.color.g, Is.EqualTo(origColor.g).Within(0.002f));
            Assert.That(sr.color.b, Is.EqualTo(origColor.b).Within(0.002f));

            ctrl.StepFeelForTests(0.25f);
            Assert.That(ctrl.CurrentFeelStage, Is.EqualTo(QdaoFeelStage.None));
            Assert.That(flip.localPosition, Is.EqualTo(Vector3.zero));
            Assert.That(flip.localScale, Is.EqualTo(Vector3.one));
        }

        [Test]
        public void BattleHitStop_StandardFreezeIsWithin30To60msWindow()
        {
            Assert.That(BattleHitStop.StandardFreezeSeconds, Is.InRange(0.03f, 0.06f));
            Assert.That(BattleHitStop.CritFreezeSeconds, Is.EqualTo(0.08f).Within(0.001f));
        }

        [Test]
        public void BattleCameraFx_TraumaSquaredScalesAmplitudeAndResetsCleanly()
        {
            float saved = BattleCameraFx.GlobalShakeScale;
            var stageGo = new GameObject("TraumaStage", typeof(RectTransform));
            _createdObjects.Add(stageGo);
            try
            {
                BattleCameraFx.GlobalShakeScale = 1f;
                var stage = stageGo.GetComponent<RectTransform>();
                var fx = new BattleCameraFx(stage);

                fx.ShakeTrauma(0.5f, BattleCameraFx.HeavyShakePixels, 0.25f);
                Assert.That(fx.CurrentTrauma01, Is.EqualTo(0.5f).Within(0.001f));
                Assert.That(RealtimeTween.IsTweening(stage), Is.True);

                fx.Reset();
                Assert.That(fx.CurrentTrauma01, Is.Zero);
                Assert.That(RealtimeTween.IsTweening(stage), Is.False);
            }
            finally
            {
                BattleCameraFx.GlobalShakeScale = saved;
            }
        }

        [Test]
        public void SkillFx_PlayCastAndPlayHitWorkSafelyOnSkeletalRigWithoutLeakedComponents()
        {
            var caster = new GameObject("SkillFxCaster");
            var target = new GameObject("SkillFxTarget");
            _createdObjects.Add(caster);
            _createdObjects.Add(target);

            var sr = new GameObject("ChildSprite", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            sr.transform.SetParent(target.transform, false);
            sr.color = new Color(0.5f, 0.6f, 0.7f, 1f);
            var ctrl = target.AddComponent<Qdao2DSkeletalActorController>();
            ctrl.ConfigureBindings(null, target.transform, null, null, null);

            SkillFx.PlayCast(caster, 15201u, 1.5f, 0.4f);
            var castRing = caster.transform.Find("CastRing");
            Assert.That(castRing, Is.Not.Null);
            _createdObjects.Add(castRing.gameObject);

            SkillFx.PlayHitWithFeel(target, caster.transform.position, Color.white, isCrit: true, skillId: 15201u);
            Assert.That(ctrl.IsHitFlashActive, Is.True);
            ctrl.StepFeelForTests(0.10f);
            Assert.That(ctrl.IsHitFlashActive, Is.False);
            Assert.That(sr.color.r, Is.EqualTo(0.5f).Within(0.002f));
        }

        [Test]
        public void WuxingVfxStrips_LoadCleanlyWithValidContractAndMappings()
        {
            BattleArtCatalog.ResetCaches();
            var expected = new[]
            {
                ("wuxing_jin_slash", 1101u, 16f, new Vector2(0.5f, 0.5f), "attack", false),
                ("wuxing_mu_vine", 15301u, 14f, new Vector2(0.5f, 0.5f), "cast", false),
                ("wuxing_shui_wave", 15401u, 16f, new Vector2(0.5f, 0.5f), "cast", false),
                ("wuxing_huo_burst", 15201u, 16f, new Vector2(0.5f, 0.5f), "cast", false),
                ("wuxing_tu_quake", 15501u, 14f, new Vector2(0.5f, 0.1f), "cast", true),
            };

            foreach (var (fxId, skillId, fps, pivot, action, atFeet) in expected)
            {
                var strip = BattleArtCatalog.LoadFx(fxId);
                Assert.That(strip, Is.Not.Null, fxId);
                Assert.That(strip.Count, Is.EqualTo(8), fxId);
                Assert.That(strip.Fps, Is.EqualTo(fps).Within(0.01f), fxId);
                Assert.That(strip.Pivot, Is.EqualTo(pivot), fxId);
                Assert.That(strip.Frames[0].rect.size, Is.EqualTo(new Vector2(384f, 384f)), fxId);

                var importer = AssetImporter.GetAtPath("Assets/Resources/Battle/Fx/" + fxId + "_strip.png") as TextureImporter;
                Assert.That(importer, Is.Not.Null, fxId);
                Assert.That(importer.filterMode, Is.EqualTo(FilterMode.Bilinear), fxId);
                Assert.That(importer.wrapMode, Is.EqualTo(TextureWrapMode.Clamp), fxId);
                Assert.That(importer.mipmapEnabled, Is.False, fxId);
                Assert.That(importer.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed), fxId);
                Assert.That(importer.maxTextureSize, Is.EqualTo(4096), fxId);

                var pres = BattleArtCatalog.ResolveSkillFx(skillId, false);
                Assert.That(pres.FxId, Is.EqualTo(fxId));
                Assert.That(pres.Action, Is.EqualTo(action));
                Assert.That(pres.TargetAtFeet, Is.EqualTo(atFeet));
            }
        }

        [Test]
        public void BattleFxPlayer_PlaysAllFiveWuxingStripsAndTriggersHitFrameOnce()
        {
            BattleArtCatalog.ResetCaches();
            var tick = typeof(RealtimeTween).GetMethod("UpdateAll", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(tick, Is.Not.Null);

            var canvas = new GameObject("WuxingFxCanvas", typeof(RectTransform), typeof(Canvas));
            var layer = new GameObject("FxLayer", typeof(RectTransform));
            layer.transform.SetParent(canvas.transform, false);
            _createdObjects.Add(canvas);

            var player = new BattleFxPlayer(layer.GetComponent<RectTransform>());
            try
            {
                string[] ids = { "wuxing_jin_slash", "wuxing_mu_vine", "wuxing_shui_wave", "wuxing_huo_burst", "wuxing_tu_quake" };
                foreach (string fxId in ids)
                {
                    int hitCount = 0;
                    int doneCount = 0;
                    float dur = player.Play(fxId, new Vector2(600f, 400f), 256f, 0f, () => hitCount++, 3, false, 0f, () => doneCount++);
                    Assert.That(dur, Is.GreaterThan(0.3f), fxId);
                    Assert.That(player.ActiveCount, Is.EqualTo(1), fxId);

                    float elapsed = 0f;
                    while (elapsed < dur + 0.1f)
                    {
                        tick.Invoke(null, new object[] { 0.02f, 0.02f });
                        elapsed += 0.02f;
                    }
                    Assert.That(hitCount, Is.EqualTo(1), fxId);
                    Assert.That(doneCount, Is.EqualTo(1), fxId);
                    Assert.That(player.ActiveCount, Is.Zero, fxId);
                }
            }
            finally
            {
                player.Dispose();
            }
        }

        [Test]
        public void SkillPresentation_ResolvesEveryActiveClassAndWuxingSkillId()
        {
            BattleArtCatalog.ResetCaches();
            uint[] skillIds =
            {
                1101u, 1102u, 1103u, 1104u, 1105u,
                1201u, 1202u, 1203u, 1204u, 1205u,
                1301u, 1302u, 1303u, 1304u, 1305u,
                1401u, 1402u, 1403u, 1404u, 1405u,
                10041u,
                15201u, 15301u, 15401u, 15501u, 15601u, 15701u, 15801u, 15901u,
            };
            foreach (uint id in skillIds)
            {
                var p = BattleArtCatalog.ResolveSkillFx(id, false);
                Assert.That(string.IsNullOrEmpty(p.FxId), Is.False, "skill=" + id);
                Assert.That(BattleArtCatalog.LoadFx(p.FxId), Is.Not.Null, "strip missing for skill=" + id + " fx=" + p.FxId);
            }
        }
    }
}
