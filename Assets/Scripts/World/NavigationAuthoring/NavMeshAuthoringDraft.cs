using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using MmorpgClient.Localization;

namespace MmorpgClient.World.NavigationAuthoring
{
    [Serializable]
    public sealed class NavMeshAreaPolygon
    {
        public string name;
        public bool blocked;
        // Source-image pixels: origin at north-west, X east, Y south.
        public List<Vector2> points = new List<Vector2>();
    }

    [Serializable]
    public sealed class NavMeshBackgroundTile
    {
        public Texture2D texture;
        public int row = 1, column = 1;
        public int pixelWidth, pixelHeight;
        public string assetPath, sha256;
    }

    /// <summary>Hand-authored polygons for future image maps, independent of the formal map catalog.</summary>
    public sealed class NavMeshAuthoringDraft : ScriptableObject
    {
        // 图片地图使用显式烘焙合同；升级使旧结果失效，不重写作者的草稿内容。
        public const string BakeContractRevision = "authored-flat-v2";
        public const int TileSize = 256;
        public const float MinRegionArea = 0f;
        public const float GroundPointTolerance = .02f;
        // 仅服务端使用：Unity未公开可对应配置的垂直体素高度。
        public const float ServerCellHeight = .2f;

        public string mapKey = "new-map", displayName = UiText.Get(UiTextIds.WORLD_NAVIGATIONAUTHORING_0001);
        public Rect worldRect = new Rect(0, 0, 300, 300);
        public bool boundsConfirmed;
        public int imageWidth, imageHeight;
        public NavMeshBackgroundTile[] backgroundTiles = Array.Empty<NavMeshBackgroundTile>();
        public List<NavMeshAreaPolygon> polygons = new List<NavMeshAreaPolygon>();
        public bool spawnSet;
        public Vector2 spawn;
        public int agentTypeId;
        public float agentRadius = .4f, agentHeight = 1.8f, agentClimb = .3f, agentSlope = 45f, voxelSize = .1f;
        public NavMeshData bakedData;
        public string bakedGeometrySha256;

        public Vector2 PixelToWorld(Vector2 pixel) => new Vector2(
            worldRect.xMin + pixel.x / imageWidth * worldRect.width,
            worldRect.yMax - pixel.y / imageHeight * worldRect.height);

        public Vector2 WorldToPixel(Vector2 world) => new Vector2(
            (world.x - worldRect.xMin) / worldRect.width * imageWidth,
            (worldRect.yMax - world.y) / worldRect.height * imageHeight);

        // 与服务端原脚点探针按每轴比较，不能因体素变粗而扩大水平吸附范围。
        public static bool MatchesGroundPoint(UnityEngine.Vector3 requested, UnityEngine.Vector3 sampled) =>
            Mathf.Abs(sampled.x - requested.x) <= GroundPointTolerance &&
            Mathf.Abs(sampled.y - requested.y) <= GroundPointTolerance &&
            Mathf.Abs(sampled.z - requested.z) <= GroundPointTolerance;

        public void Validate(bool requireSpawn = false)
        {
            if (string.IsNullOrWhiteSpace(mapKey)) throw new InvalidOperationException("Map key is required.");
            if (imageWidth < 1 || imageHeight < 1 || backgroundTiles == null || backgroundTiles.Length == 0)
                throw new InvalidOperationException("Select the whole image or a complete tile directory first.");
            if (!Finite(worldRect.x) || !Finite(worldRect.y) || !Finite(worldRect.width) || !Finite(worldRect.height) ||
                worldRect.width <= 0 || worldRect.height <= 0 || worldRect.width > 100000 || worldRect.height > 100000)
                throw new InvalidOperationException("World bounds must have finite positive dimensions, at most 100000 units per side.");
            if (Math.Abs((double)worldRect.width * imageHeight - (double)worldRect.height * imageWidth) >
                Math.Max(imageWidth, imageHeight) * .001)
                throw new InvalidOperationException("World bounds must keep the aspect ratio of the base image; compute the height from the image ratio.");
            if (!Finite(agentRadius) || !Finite(agentHeight) || !Finite(agentClimb) || !Finite(agentSlope) || !Finite(voxelSize) ||
                agentRadius <= 0 || agentHeight <= 0 || agentClimb < 0 || agentClimb >= agentHeight ||
                agentSlope < 0 || agentSlope > 60 || voxelSize < .01f || voxelSize > agentRadius)
                throw new InvalidOperationException("Agent parameters are invalid: radius/height must be > 0, climb < height, slope 0-60, voxel size from 0.01 to the agent radius.");
            var cells = new HashSet<string>();
            foreach (var tile in backgroundTiles)
                if (tile == null || tile.row < 1 || tile.column < 1 || tile.pixelWidth < 1 || tile.pixelHeight < 1 ||
                    !cells.Add(tile.row + ":" + tile.column))
                    throw new InvalidOperationException("Base image tile coordinates or dimensions are invalid.");
            if (polygons == null) throw new InvalidOperationException("Polygon list is null.");
            foreach (var polygon in polygons)
            {
                if (polygon?.points == null || polygon.points.Count < 3)
                    throw new InvalidOperationException("Each area needs at least three vertices.");
                foreach (var point in polygon.points)
                    if (!Finite(point.x) || !Finite(point.y) || point.x < 0 || point.y < 0 || point.x > imageWidth || point.y > imageHeight)
                        throw new InvalidOperationException("Area vertex is outside the base image.");
            }
            if (spawnSet && (!Finite(spawn.x) || !Finite(spawn.y) || !worldRect.Contains(spawn)))
                throw new InvalidOperationException("Spawn is outside the map bounds.");
            if (requireSpawn && !spawnSet) throw new InvalidOperationException("Set the spawn point first.");
        }

        public NavMeshBuildSettings BuildSettings()
        {
            Validate();
            var settings = NavMesh.GetSettingsByID(agentTypeId);
            if (settings.agentTypeID == -1) throw new InvalidOperationException("The selected Unity NavMesh agent type does not exist.");
            settings.agentRadius = agentRadius;
            settings.agentHeight = agentHeight;
            settings.agentClimb = agentClimb;
            settings.agentSlope = agentSlope;
            settings.overrideVoxelSize = true;
            settings.voxelSize = voxelSize;
            settings.overrideTileSize = true;
            settings.tileSize = TileSize;
            settings.minRegionArea = MinRegionArea;
            // 高度网格保留源平面的脚点高度，避免普通近似网格上浮半个水平体素。
            settings.buildHeightMesh = true;
            // 不继承全局角色类型的自动跨越设置，断开的作者区域须保持断开。
            settings.ledgeDropHeight = 0;
            settings.maxJumpAcrossDistance = 0;
            return settings;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
