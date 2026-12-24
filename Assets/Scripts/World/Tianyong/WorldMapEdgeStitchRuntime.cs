using MmorpgClient.Game.WorldTravel;
using MmorpgClient.World.CurrentMaps;
using UnityEngine;

namespace MmorpgClient.World.Tianyong
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 真正切图瞬间才启用的 3D 世界空间双图边沿过渡层（挂载于 <see cref="TianyongMapRuntime"/>）：
    /// - 平时在当前图内行走（哪怕靠近出口）绝不提前显示另一张地图、也不放开镜头边界；
    /// - 仅在真正触发过门切图、新地图就绪的瞬间，把刚离开的旧地图同步摆放在新地图对应边界外侧，
    ///   以 <c>World/AdjacentMapEdgeStitch</c> 沿两图交界做 13m 清晰边沿羽化（零模糊、零马赛克），
    ///   配合相机 ~0.62s–0.88s 平滑跨界滑入新图；
    /// - 过渡到达 100% 立即销毁旧地图底图，恢复 100% 纯净新图与零额外显存占用。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WorldMapEdgeStitchRuntime : MonoBehaviour
    {
        public const string EdgeStitchShaderResourcePath = "World/Shaders/AdjacentMapEdgeStitch";
        public const string EdgeStitchShaderName = "World/AdjacentMapEdgeStitch";
        private const float TrailingGroundY = -0.028f;

        private static readonly int PropSeamOriginNormal = Shader.PropertyToID("_SeamOriginNormal");
        private static readonly int PropSeamParams = Shader.PropertyToID("_SeamParams");
        private static readonly int PropStitchExtra = Shader.PropertyToID("_StitchExtra");

        private Shader _cachedShader;
        private GameObject _trailingQuad;
        private Material _trailingMaterial;
        private AdjacentMapStitchPlacement _activePlacement;
        private Vector2 _trailingQuadSize;
        private bool _transitionActive;

        public bool IsTransitionActive => _transitionActive;

        public void ClearAll()
        {
            _transitionActive = false;
            if (_trailingQuad != null)
            {
                if (Application.isPlaying) Destroy(_trailingQuad);
                else DestroyImmediate(_trailingQuad);
                _trailingQuad = null;
            }
            if (_trailingMaterial != null)
            {
                if (Application.isPlaying) Destroy(_trailingMaterial);
                else DestroyImmediate(_trailingMaterial);
                _trailingMaterial = null;
            }
        }

        /// <summary>
        /// 切图就绪瞬间同步挂载旧图到新图对应边沿外侧，首帧保持 SeamReveal=0（100% 旧图零跳变）。
        /// </summary>
        public bool BeginCrossingTransition(
            WorldPortalEdge returnPortalOnNewScene,
            WorldPortalEdge? forwardPortalFromOldScene,
            CurrentMapDefinition newMapDefinition,
            CurrentMapDefinition oldMapDefinition,
            string preferredAppearance)
        {
            ClearAll();
            if (newMapDefinition == null || oldMapDefinition == null || returnPortalOnNewScene.PortalId == 0u)
                return false;

            string appearance = string.IsNullOrEmpty(preferredAppearance) ? "spring" : preferredAppearance;
            var oldVariant = oldMapDefinition.ForAppearance(appearance) ?? oldMapDefinition;
            Texture2D tex = Resources.Load<Texture2D>(oldVariant.TexturePath);
            if (tex == null) return false;

            var newRect = newMapDefinition.WorldRect;
            var oldRect = oldVariant.WorldRect;
            var placement = AdjacentMapEdgeStitchModel.ComputePlacement(
                returnPortalOnNewScene,
                forwardPortalFromOldScene,
                new WorldRect2D(newRect.xMin, newRect.yMin, newRect.width, newRect.height),
                new WorldRect2D(oldRect.xMin, oldRect.yMin, oldRect.width, oldRect.height));

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = $"EdgeCrossingTrailing_{returnPortalOnNewScene.PortalId}_Scene{oldVariant.SceneConfigId}";
            quad.transform.SetParent(transform, false);
            quad.transform.localPosition = new Vector3(
                oldRect.center.x + (float)placement.DeltaX,
                TrailingGroundY,
                oldRect.center.y + (float)placement.DeltaZ);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(oldRect.width, oldRect.height, 1f);

            var col = quad.GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }

            var shader = ResolveEdgeStitchShader();
            Material mat;
            if (shader != null)
            {
                mat = new Material(shader)
                {
                    name = "EdgeCrossingTrailing:" + oldVariant.Key,
                    mainTexture = tex,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                CurrentMapSurfaceMaterial.ApplyGroundLayerSeparation(mat, oldVariant.Appearance);
                mat.SetVector(PropSeamOriginNormal, new Vector4(
                    (float)placement.SeamCenterX,
                    (float)placement.SeamCenterZ,
                    (float)placement.SeamNormalX,
                    (float)placement.SeamNormalZ));
            }
            else
            {
                mat = CurrentMapSurfaceMaterial.CreateTransparent(
                    "EdgeCrossingTrailingFallback:" + oldVariant.Key,
                    tex,
                    (int)UnityEngine.Rendering.RenderQueue.Geometry + 5);
                CurrentMapSurfaceMaterial.ApplyGroundLayerSeparation(mat, oldVariant.Appearance);
            }

            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            _trailingQuad = quad;
            _trailingMaterial = mat;
            _activePlacement = placement;
            _trailingQuadSize = new Vector2(oldRect.width, oldRect.height);
            _transitionActive = true;

            ApplyEnvelope(AdjacentMapEdgeStitchModel.EvaluateCrossingSeam(0f));
            return true;
        }

        /// <summary>按过界滑镜进度 p ∈ [0, 1] 同步推进双边羽化与收尾淡出；完成时立即卸载旧图。</summary>
        public void UpdateCrossingProgress(float normalizedProgress)
        {
            if (!_transitionActive) return;
            if (normalizedProgress >= 1f)
            {
                ClearAll();
                return;
            }
            ApplyEnvelope(AdjacentMapEdgeStitchModel.EvaluateCrossingSeam(normalizedProgress));
        }

        private void ApplyEnvelope(CrossingSeamEnvelope env)
        {
            if (_trailingMaterial == null) return;
            if (_trailingMaterial.HasProperty(PropSeamParams))
            {
                _trailingMaterial.SetVector(PropSeamParams, new Vector4(
                    _activePlacement.SeamHalfWidthMeters,
                    _activePlacement.ContourAmplitudeMeters,
                    _activePlacement.ContourSign,
                    env.TrailingOpacity));
                _trailingMaterial.SetVector(PropStitchExtra, new Vector4(
                    _trailingQuadSize.x,
                    _trailingQuadSize.y,
                    env.SeamReveal,
                    0f));
            }
            else
            {
                var c = _trailingMaterial.color;
                c.a = env.TrailingOpacity;
                _trailingMaterial.color = c;
            }
        }

        private Shader ResolveEdgeStitchShader()
        {
            if (_cachedShader != null && _cachedShader.isSupported) return _cachedShader;
            var s = Resources.Load<Shader>(EdgeStitchShaderResourcePath) ?? Shader.Find(EdgeStitchShaderName);
            if (s != null && s.isSupported) _cachedShader = s;
            return _cachedShader;
        }

        private void OnDestroy() => ClearAll();
    }
}
