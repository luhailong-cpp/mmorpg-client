using MmorpgClient.World.Occlusion;
using UnityEngine;
using UnityEngine.Rendering;

namespace MmorpgClient.World
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// Pet companion visual animator: prefers 30fps Unity 2D Skeletal Rig prefabs when registered
    /// in <see cref="Qdao2DSkeletalRigCatalog"/> during PlayMode, and falls back seamlessly to
    /// delivered directional E/W action clips for legacy pets or EditMode tests.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class QdaoPetSpriteAnimator : MonoBehaviour
    {
        private SpriteRenderer _renderer;
        private Material _defaultSpriteMaterial;
        private readonly ActorTranslucencyModel _translucency = new();
        private QdaoActionResources.Lease _clip;
        private Qdao2DSkeletalActorController _skeletalRig;
        private SortingGroup _skeletalSortingGroup;
        private SpriteRenderer[] _skeletalPartRenderers;
        private Material[] _skeletalDefaultMaterials;
        private string _skeletalRigId;
        private string _id, _action, _direction = "E";
        private float _elapsed;
        public string PetIdentity => _id;
        public string ActiveAction => _action;
        public Sprite CurrentSprite => _renderer != null ? _renderer.sprite : null;
        public bool UsesSkeletalRig => _skeletalRig != null;

        public void SetIdentity(string id)
        {
            if (_id == id && (_skeletalRig != null || _clip != null)) return;
            _id = id;
            Clear();
            Play("idle", _direction);
        }

        private bool TryAttachSkeletalPetRig(string id)
        {
            if (!Application.isPlaying || string.IsNullOrWhiteSpace(id)) return false;
            if (_skeletalRig != null && _skeletalRigId == id) return true;
            DetachSkeletalPetRig();
            var prefab = Qdao2DSkeletalRigCatalog.TryLoadPetPrefab(id);
            if (prefab == null) return false;
            var inst = Instantiate(prefab, transform);
            inst.name = $"{id}_2DRigInstance";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            var ctrl = inst.GetComponent<Qdao2DSkeletalActorController>();
            if (ctrl == null)
            {
                Destroy(inst);
                return false;
            }
            _skeletalRig = ctrl;
            _skeletalRigId = id;
            _skeletalSortingGroup = inst.GetComponent<SortingGroup>();
            _skeletalPartRenderers = inst.GetComponentsInChildren<SpriteRenderer>(true);
            _skeletalDefaultMaterials = new Material[_skeletalPartRenderers.Length];
            if (_renderer != null) _renderer.enabled = false;
            return true;
        }

        private void DetachSkeletalPetRig()
        {
            if (_skeletalRig != null)
            {
                if (Application.isPlaying) Destroy(_skeletalRig.gameObject);
                else DestroyImmediate(_skeletalRig.gameObject);
            }
            _skeletalRig = null;
            _skeletalSortingGroup = null;
            _skeletalPartRenderers = null;
            _skeletalDefaultMaterials = null;
            _skeletalRigId = null;
            if (_renderer != null) _renderer.enabled = true;
        }

        private static bool IsEastFacing(string direction)
            => direction != "W" && direction != "NW" && direction != "SW";

        public bool Play(string action, string direction)
        {
            if (TryAttachSkeletalPetRig(_id))
            {
                bool facingEast = IsEastFacing(direction);
                _skeletalRig.SetFacingEast(facingEast);
                if (action == "run") _skeletalRig.SetMoveSpeed(5f);
                else if (action == "attack") _skeletalRig.PlayAttack();
                else if (action == "cast") _skeletalRig.PlayCast();
                else if (action == "hit") _skeletalRig.PlayHit();
                else _skeletalRig.PlayIdle();
                _action = action;
                _direction = direction;
                _elapsed = 0f;
                return true;
            }

            // Unity 缺失组件的假 null 不受 ?? 检查，必须用组件查询结果判断。
            if (_renderer == null && !gameObject.TryGetComponent(out _renderer))
                _renderer = gameObject.AddComponent<SpriteRenderer>();
            _renderer.enabled = true;
            if (action == _action && direction == _direction && _clip != null) return true;
            var next = QdaoPetCatalog.Acquire(_id, action, direction);
            if (next == null)
            {
                // Switching direction must use its own idle, never mirror the opposite delivery.
                if (action != "idle") Play("idle", IsEastFacing(direction) ? "E" : "W");
                else Clear();
                return false;
            }
            var previous = _clip;
            _clip = next;
            _action = action;
            _direction = direction;
            _elapsed = 0f;
            _renderer.sprite = next.Frames[0];
            previous?.Dispose();
            return true;
        }

        private void LateUpdate()
        {
            var camera = Camera.main;
            if (_skeletalRig != null)
            {
                if (camera != null)
                {
                    var pos = transform.position;
                    if (MapOcclusionRenderer.TryResolveTopDownDepthY(pos, camera, out float depthY))
                        transform.position = new Vector3(pos.x, depthY, pos.z);
                    transform.rotation = camera.transform.rotation;
                    int order = QdaoBoySpriteAnimator.WorldSortingOrder(pos, camera);
                    if (_skeletalSortingGroup != null) _skeletalSortingGroup.sortingOrder = order;

                    bool insideFade = MapOcclusionRenderer.EvaluateFadeZone(pos, out float fadeTarget, out float fadeDuration);
                    float nextAlpha = _translucency.Step(insideFade, fadeTarget, fadeDuration, Time.unscaledDeltaTime);
                    if (_skeletalPartRenderers != null)
                    {
                        if (_skeletalDefaultMaterials == null || _skeletalDefaultMaterials.Length != _skeletalPartRenderers.Length)
                            _skeletalDefaultMaterials = new Material[_skeletalPartRenderers.Length];
                        for (int i = 0; i < _skeletalPartRenderers.Length; i++)
                        {
                            var sr = _skeletalPartRenderers[i];
                            if (sr == null) continue;
                            MapOcclusionRenderer.SyncSpriteMaterial(sr, camera, ref _skeletalDefaultMaterials[i]);
                            var tint = sr.color;
                            if (Mathf.Abs(tint.a - nextAlpha) > 1e-4f)
                            {
                                tint.a = nextAlpha;
                                sr.color = tint;
                            }
                        }
                    }
                }
                return;
            }

            if (_clip == null) return;
            _elapsed += Time.deltaTime;
            if (_action != "idle" && _action != "run" && _elapsed >= _clip.DurationSeconds)
                Play("idle", _direction);
            if (_clip == null) return;
            _renderer.sprite = _clip.FrameAt(_elapsed, _action == "idle" || _action == "run");
            if (camera != null)
            {
                var pos = transform.position;
                MapOcclusionRenderer.SyncSpriteMaterial(_renderer, camera, ref _defaultSpriteMaterial);
                if (MapOcclusionRenderer.TryResolveTopDownDepthY(pos, camera, out float depthY))
                    transform.position = new Vector3(pos.x, depthY, pos.z);
                transform.rotation = camera.transform.rotation;
                _renderer.sortingOrder = QdaoBoySpriteAnimator.WorldSortingOrder(pos, camera);

                bool insideFade = MapOcclusionRenderer.EvaluateFadeZone(pos, out float fadeTarget, out float fadeDuration);
                float nextAlpha = _translucency.Step(insideFade, fadeTarget, fadeDuration, Time.unscaledDeltaTime);
                var tint = _renderer.color;
                if (Mathf.Abs(tint.a - nextAlpha) > 1e-4f)
                {
                    tint.a = nextAlpha;
                    _renderer.color = tint;
                }
            }
        }

        public void Clear()
        {
            DetachSkeletalPetRig();
            if (_renderer != null)
            {
                _renderer.sprite = null;
                var tint = _renderer.color;
                if (tint.a < 1f) { tint.a = 1f; _renderer.color = tint; }
            }
            _translucency.Reset();
            var previous = _clip;
            _clip = null;
            _action = null;
            previous?.Dispose();
        }
        private void OnDisable() => Clear();
        private void OnEnable() { if (_id != null) Play("idle", _direction); }
        private void OnDestroy() => Clear();
    }
}
