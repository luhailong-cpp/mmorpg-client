using System.Collections.Generic;
using MmorpgClient.Audio;
using MmorpgClient.World.CurrentMaps;
using UnityEngine;

namespace MmorpgClient.World
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 轻量级世界技能视觉与打击感反馈（零光污染、克制半透明色调、支持 2D 骨骼子层级精灵闪白、
    /// 0.08s 受击白闪、方向击退、35–55ms 局部顿帧及五行音效路由）。
    /// 所有临时创建物体与材质在生命周期结束后自动清理。
    /// </summary>
    public static class SkillFx
    {
        public const float DefaultHitFlashSeconds = 0.08f;

        public static void PlayCast(GameObject caster, float radius = 2f, float ttl = 0.6f)
            => PlayCast(caster, 0u, radius, ttl);

        public static void PlayCast(GameObject caster, uint skillId, float radius = 2f, float ttl = 0.6f)
        {
            if (caster == null) return;
            caster.GetComponent<QdaoBoySpriteAnimator>()?.PlayAction("cast");
            caster.GetComponentInChildren<Qdao2DSkeletalActorController>()?.PlayCast();
            GameAudioService.NotifyWorldSkillCast(skillId);

            Color ringColor = ResolveElementTint(AudioMixMath.ResolveSkillElement(skillId));
            var ring = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            DestroySafe(ring.GetComponent<Collider>());
            ring.name = "CastRing";
            ring.transform.SetParent(caster.transform, false);
            ring.transform.localPosition = Vector3.zero;
            var r = ring.GetComponent<Renderer>();
            var mat = CurrentMapSurfaceMaterial.CreateTransparent(
                "SkillCastRing",
                null,
                ringColor,
                (int)UnityEngine.Rendering.RenderQueue.Transparent);
            r.sharedMaterial = mat;
            var driver = ring.AddComponent<RingDriver>();
            driver.maxRadius = radius;
            driver.ttl = Mathf.Max(0.05f, ttl);
            driver.baseAlpha = ringColor.a;
            driver.Init(mat);
        }

        public static void PlayHit(GameObject target, Color color, float ttl = DefaultHitFlashSeconds)
        {
            if (target == null) return;
            target.GetComponent<QdaoBoySpriteAnimator>()?.PlayAction("hit");
            var skeletal = target.GetComponentInChildren<Qdao2DSkeletalActorController>();
            skeletal?.PlayHit();

            float flashTtl = Mathf.Clamp(ttl, 0.04f, 0.16f);
            if (skeletal == null)
            {
                var flasher = target.GetComponent<Flasher>() ?? target.AddComponent<Flasher>();
                flasher.Init(target, color, flashTtl);
                GameAudioService.NotifyWorldHit(isCrit: false);
            }
        }

        public static void PlayHitWithFeel(
            GameObject target,
            Vector3 attackerWorldPos,
            Color color,
            bool isCrit = false,
            uint skillId = 0u)
        {
            if (target == null) return;
            float knockDirX = Mathf.Abs(target.transform.position.x - attackerWorldPos.x) > 0.01f
                ? Mathf.Sign(target.transform.position.x - attackerWorldPos.x)
                : 1f;
            target.GetComponent<QdaoBoySpriteAnimator>()?.PlayAction("hit");
            var skeletal = target.GetComponentInChildren<Qdao2DSkeletalActorController>();
            if (skeletal != null)
            {
                skeletal.PlayHit(isCrit, knockDirX);
            }
            else
            {
                var flasher = target.GetComponent<Flasher>() ?? target.AddComponent<Flasher>();
                flasher.Init(target, color, DefaultHitFlashSeconds);
                var knock = target.GetComponent<KnockbackDriver>() ?? target.AddComponent<KnockbackDriver>();
                knock.Trigger(knockDirX * (isCrit ? 0.22f : 0.12f), 0.14f);
            }
            GameAudioService.NotifyWorldHit(isCrit, skillId);
        }

        public static void PlayBeam(Vector3 from, Vector3 to, Color color, float ttl = 0.3f)
        {
            var go = new GameObject("Beam");
            var lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.SetPosition(0, from);
            lr.SetPosition(1, to);
            lr.startWidth = 0.06f;
            lr.endWidth = 0.03f;
            var restrained = new Color(color.r, color.g, color.b, Mathf.Clamp(color.a, 0.18f, 0.42f));
            var mat = CurrentMapSurfaceMaterial.CreateTransparent(
                "SkillBeam",
                null,
                restrained,
                (int)UnityEngine.Rendering.RenderQueue.Transparent);
            lr.sharedMaterial = mat;
            go.AddComponent<MaterialCleaner>().OwnedMaterial = mat;
            Object.Destroy(go, ttl);
        }

        private static Color ResolveElementTint(WuxingElement elem)
        {
            return elem switch
            {
                WuxingElement.Jin => new Color(0.95f, 0.80f, 0.35f, 0.36f),
                WuxingElement.Mu => new Color(0.32f, 0.82f, 0.56f, 0.36f),
                WuxingElement.Shui => new Color(0.34f, 0.72f, 0.94f, 0.36f),
                WuxingElement.Huo => new Color(0.94f, 0.42f, 0.26f, 0.36f),
                WuxingElement.Tu => new Color(0.84f, 0.64f, 0.34f, 0.36f),
                WuxingElement.Lei => new Color(0.62f, 0.54f, 0.96f, 0.36f),
                _ => new Color(0.92f, 0.88f, 0.42f, 0.34f),
            };
        }

        private static void DestroySafe(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }

        private sealed class MaterialCleaner : MonoBehaviour
        {
            public Material OwnedMaterial;

            private void OnDestroy()
            {
                if (OwnedMaterial != null)
                {
                    DestroySafe(OwnedMaterial);
                    OwnedMaterial = null;
                }
            }
        }

        private sealed class RingDriver : MonoBehaviour
        {
            public float maxRadius = 2f;
            public float ttl = 0.6f;
            public float baseAlpha = 0.36f;
            private float _t;
            private Material _mat;

            public void Init(Material mat) => _mat = mat;

            private void Update()
            {
                _t += Time.deltaTime;
                float k = ttl > 0f ? Mathf.Clamp01(_t / ttl) : 1f;
                float ease = k * (2f - k);
                transform.localScale = Vector3.one * Mathf.Lerp(0.25f, maxRadius, ease);
                if (_mat != null)
                {
                    var c = _mat.color;
                    c.a = baseAlpha * (1f - k);
                    _mat.color = c;
                }
                if (_t >= ttl) Destroy(gameObject);
            }

            private void OnDestroy()
            {
                if (_mat != null)
                {
                    DestroySafe(_mat);
                    _mat = null;
                }
            }
        }

        private sealed class Flasher : MonoBehaviour
        {
            private readonly List<SpriteRenderer> _sprites = new();
            private readonly List<Color> _spriteOrig = new();
            private Renderer _meshRend;
            private Color _meshOrig;
            private Color _flash;
            private float _ttl;
            private float _t;

            public void Init(GameObject root, Color flash, float ttl)
            {
                Restore();
                _sprites.Clear();
                _spriteOrig.Clear();
                var srs = root.GetComponentsInChildren<SpriteRenderer>(true);
                for (int i = 0; i < srs.Length; i++)
                {
                    if (srs[i] == null) continue;
                    _sprites.Add(srs[i]);
                    _spriteOrig.Add(srs[i].color);
                }
                _meshRend = _sprites.Count == 0 ? root.GetComponent<Renderer>() : null;
                if (_meshRend != null) _meshOrig = _meshRend.material.color;
                _flash = new Color(
                    Mathf.Lerp(1f, flash.r, 0.25f),
                    Mathf.Lerp(0.97f, flash.g, 0.25f),
                    Mathf.Lerp(0.91f, flash.b, 0.25f),
                    1f);
                _ttl = Mathf.Max(0.02f, ttl);
                _t = 0f;
            }

            private void Update()
            {
                _t += Time.unscaledDeltaTime;
                float k = _ttl > 0f ? Mathf.Clamp01(_t / _ttl) : 1f;
                for (int i = 0; i < _sprites.Count; i++)
                {
                    if (_sprites[i] == null) continue;
                    var o = _spriteOrig[i];
                    var f = new Color(_flash.r, _flash.g, _flash.b, o.a);
                    _sprites[i].color = Color.Lerp(f, o, k);
                }
                if (_meshRend != null)
                    _meshRend.material.color = Color.Lerp(_flash, _meshOrig, k);
                if (_t >= _ttl)
                {
                    Restore();
                    Destroy(this);
                }
            }

            private void OnDisable() => Restore();

            private void Restore()
            {
                for (int i = 0; i < _sprites.Count; i++)
                {
                    if (_sprites[i] != null && i < _spriteOrig.Count)
                        _sprites[i].color = _spriteOrig[i];
                }
                if (_meshRend != null) _meshRend.material.color = _meshOrig;
            }
        }

        private sealed class KnockbackDriver : MonoBehaviour
        {
            private Vector3 _applied;
            private float _impulseX;
            private float _ttl;
            private float _t;

            public void Trigger(float impulseX, float ttl)
            {
                transform.localPosition -= _applied;
                _applied = Vector3.zero;
                _impulseX = impulseX;
                _ttl = Mathf.Max(0.05f, ttl);
                _t = 0f;
            }

            private void Update()
            {
                _t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(_t / _ttl);
                float wave = Mathf.Sin(u * Mathf.PI) * (1f - u * 0.35f);
                var next = new Vector3(_impulseX * wave, 0f, 0f);
                transform.localPosition = transform.localPosition - _applied + next;
                _applied = next;
                if (u >= 1f)
                {
                    transform.localPosition -= _applied;
                    _applied = Vector3.zero;
                    Destroy(this);
                }
            }

            private void OnDisable()
            {
                if (_applied != Vector3.zero)
                {
                    transform.localPosition -= _applied;
                    _applied = Vector3.zero;
                }
            }
        }
    }
}
