using System;
using MmorpgClient.World;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.Battle
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 5v5 回合战斗台 UGUI 画布内的 30fps Unity 2D 骨骼动画桥接器：
    /// 为 2D 骨骼角色分配独立离屏正交小舞台与 256×256 透明 RenderTexture，
    /// 零画布 Mesh 重建并 100% 兼容 ScreenSpaceOverlay、BattleTempo 倍速与小游戏 WebGL2。
    /// </summary>
    internal sealed class Battle2DRigRenderer : IDisposable
    {
        private const int TextureSize = 256;
        private static int _nextStageSlot;

        public string CharacterId { get; }
        public RawImage DisplayImage { get; }
        public Qdao2DSkeletalActorController Controller { get; }

        private readonly GameObject _stageRoot;
        private readonly RenderTexture _rt;
        private bool _disposed;

        private Battle2DRigRenderer(
            string characterId,
            GameObject stageRoot,
            RenderTexture rt,
            RawImage displayImage,
            Qdao2DSkeletalActorController controller)
        {
            CharacterId = characterId;
            _stageRoot = stageRoot;
            _rt = rt;
            DisplayImage = displayImage;
            Controller = controller;
        }

        public static Battle2DRigRenderer TryCreate(string characterId, RectTransform bodyRect)
            => TryCreateFromPrefab(characterId, Qdao2DSkeletalRigCatalog.TryLoadPrefab(characterId), bodyRect);

        public static Battle2DRigRenderer TryCreatePet(string petArtKey, RectTransform bodyRect)
            => TryCreateFromPrefab(petArtKey, Qdao2DSkeletalRigCatalog.TryLoadPetPrefab(petArtKey), bodyRect);

        public static Battle2DRigRenderer TryCreateMonster(string monsterRigId, RectTransform bodyRect)
            => TryCreateFromPrefab(monsterRigId, Qdao2DSkeletalRigCatalog.TryLoadMonsterPrefab(monsterRigId), bodyRect);

        private static Battle2DRigRenderer TryCreateFromPrefab(string rigId, GameObject prefab, RectTransform bodyRect)
        {
            if (!Application.isPlaying || bodyRect == null || prefab == null) return null;
            var characterId = rigId;

            int slot = (_nextStageSlot++ & 63);
            var stageOrigin = new Vector3(12000f + slot * 24f, -12000f, 0f);
            var stageRoot = new GameObject($"[Battle2DRigStage_{characterId}_{slot}]");
            stageRoot.transform.position = stageOrigin;

            // URP Render Graph 要求挂到 Camera.targetTexture 的 RenderTexture 必须带深度缓冲，depth=0 会每帧报 Fake/uninitialized surface 与 EndRenderPass 错误。
            var rt = new RenderTexture(TextureSize, TextureSize, 24, RenderTextureFormat.ARGB32)
            {
                name = $"Battle2DRigRT_{characterId}_{slot}",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                antiAliasing = 1,
            };
            rt.Create();

            var camGo = new GameObject("RigCamera");
            camGo.transform.SetParent(stageRoot.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 4.4f, -5f);
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5.0f;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 10f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.targetTexture = rt;
            cam.depth = -50;

            var rigGo = UnityEngine.Object.Instantiate(prefab, stageRoot.transform);
            rigGo.transform.localPosition = Vector3.zero;
            rigGo.transform.localRotation = Quaternion.identity;
            rigGo.transform.localScale = Vector3.one;

            var ctrl = rigGo.GetComponent<Qdao2DSkeletalActorController>();
            if (ctrl == null)
            {
                rt.Release();
                UnityEngine.Object.Destroy(rt);
                UnityEngine.Object.Destroy(stageRoot);
                return null;
            }

            var rawGo = new GameObject("SkeletalRigView");
            var rawRect = rawGo.AddComponent<RectTransform>();
            rawRect.SetParent(bodyRect, false);
            rawRect.anchorMin = Vector2.zero;
            rawRect.anchorMax = Vector2.one;
            rawRect.offsetMin = Vector2.zero;
            rawRect.offsetMax = Vector2.zero;
            var rawImg = rawGo.AddComponent<RawImage>();
            rawImg.texture = rt;
            rawImg.color = Color.white;
            rawImg.raycastTarget = false;

            return new Battle2DRigRenderer(characterId, stageRoot, rt, rawImg, ctrl);
        }

        public void SetFacingEast(bool facingEast) => Controller?.SetBattleFacingEast(facingEast);

        public void SetPlaybackSpeed(float multiplier) => Controller?.SetPlaybackSpeed(multiplier);

        public void SetTint(Color color)
        {
            if (DisplayImage != null) DisplayImage.color = color;
        }

        public void PlayIdle() => Controller?.PlayIdle();

        public void SetMoving(bool moving, bool facingEast)
        {
            if (Controller == null) return;
            Controller.SetBattleFacingEast(facingEast);
            Controller.SetMoveSpeed(moving ? 5f : 0f);
        }

        public void PlayAttack(Action onImpact) => Controller?.PlayAttack(onImpact);

        public void PlayCast(Action onRelease) => Controller?.PlayCast(onRelease);

        public void PlayHit() => Controller?.PlayHit();

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (DisplayImage != null)
            {
                DisplayImage.texture = null;
                UnityEngine.Object.Destroy(DisplayImage.gameObject);
            }
            if (_stageRoot != null) UnityEngine.Object.Destroy(_stageRoot);
            if (_rt != null)
            {
                _rt.Release();
                UnityEngine.Object.Destroy(_rt);
            }
        }
    }
}
