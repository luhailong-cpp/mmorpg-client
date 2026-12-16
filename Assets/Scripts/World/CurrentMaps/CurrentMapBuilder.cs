using System;
using MmorpgClient.World.Occlusion;
using MmorpgClient.World.Tianyong;
using UnityEngine;

namespace MmorpgClient.World.CurrentMaps
{
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>Builds the current layout and mask without legacy art, foregrounds or NPC placements.</summary>
    public static class CurrentMapBuilder
    {
        public const string GroundName = "CurrentMapGround";

        public static TianyongMapInstance Build(Transform parent, CurrentMapDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            // Validate all delivered data before adding any world object.
            var texture = definition.LoadTexture();
            var navigation = definition.CreateNavigation();
            if (!navigation.IsWalkable(definition.Spawn))
                throw new InvalidOperationException($"Spawn of the current map is not on the navigation mesh: {definition.Key}");
            var root = new GameObject($"[CurrentMap:{definition.Key}]");
            var instance = new TianyongMapInstance(root, TianyongTheme.City, navigation);
            try
            {
                root.transform.SetParent(parent, false);
                var floor = new GameObject(TianyongMapBuilder.GroundColliderName);
                floor.transform.SetParent(root.transform, false);
                var collider = floor.AddComponent<BoxCollider>();
                var navigationBounds = definition.NavigationWorldRect;
                collider.center = new Vector3(navigationBounds.center.x, -.55f, navigationBounds.center.y);
                collider.size = new Vector3(navigationBounds.width, 1f, navigationBounds.height);

                var rect = definition.WorldRect;
                var ground = GameObject.CreatePrimitive(PrimitiveType.Quad);
                ground.name = GroundName;
                ground.transform.SetParent(root.transform, false);
                ground.transform.localPosition = new Vector3(rect.center.x, -.045f, rect.center.y);
                ground.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                ground.transform.localScale = new Vector3(rect.width, rect.height, 1f);
                var meshCollider = ground.GetComponent<Collider>();
                meshCollider.enabled = false;
                if (Application.isPlaying) UnityEngine.Object.Destroy(meshCollider);
                else UnityEngine.Object.DestroyImmediate(meshCollider);
                var material = CurrentMapSurfaceMaterial.Create(
                    "CurrentMap:" + definition.Key,
                    texture,
                    texture.format == TextureFormat.RGBA32,
                    (int)UnityEngine.Rendering.RenderQueue.Geometry);
                CurrentMapSurfaceMaterial.ApplyGroundLayerSeparation(material, definition.Appearance);
                instance._materials.Add(material);
                var renderer = ground.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                instance.ConfigureCurrentMapTiles(definition);
                var plan2Scene = CurrentMapPlan2Scene.TryAttach(root, instance, definition);
                var modularScene = plan2Scene == null ? CurrentMapModularScene.TryAttach(root, instance, definition) : null;
                instance.SetOcclusion(plan2Scene != null || modularScene != null
                    ? MapOcclusionRenderer.AttachPropDepthOnly(root, definition.WorldRect)
                    : MapOcclusionRenderer.TryAttachFromResources(root, definition.ResourceFolder, definition.WorldRect, definition.Key));
                CurrentMapAtmosphere.Attach(root, instance, definition);
                return instance;
            }
            catch
            {
                root.SetActive(false);
                instance.Dispose();
                throw;
            }
        }
    }
}
