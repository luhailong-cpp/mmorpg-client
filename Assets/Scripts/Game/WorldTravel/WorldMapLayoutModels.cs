using System;

namespace MmorpgClient.Game.WorldTravel
{
    /// <summary>纯 C# 不规则多边形命中判定（零 UnityEngine 依赖、零 GC，兼容 WebGL2 / IL2CPP 与 EditMode 单测）。</summary>
    public static class WorldMapIrregularPolygonHitTest
    {
        /// <summary>
        /// 判定左上角原点归一化点 (normX, normY) 是否落在扁平多边形 [x0, y0, x1, y1, ...] 内。
        /// 顶点不足 3 个时回退为 [0, 1] 矩形命中。
        /// </summary>
        public static bool ContainsPoint(float normX, float normY, float[] flatPolygon)
        {
            if (normX < 0f || normX > 1f || normY < 0f || normY > 1f) return false;
            if (flatPolygon == null || flatPolygon.Length < 6) return true;

            int vertexCount = flatPolygon.Length / 2;
            bool inside = false;
            int j = vertexCount - 1;
            for (int i = 0; i < vertexCount; j = i++)
            {
                float xi = flatPolygon[i * 2];
                float yi = flatPolygon[i * 2 + 1];
                float xj = flatPolygon[j * 2];
                float yj = flatPolygon[j * 2 + 1];

                bool crossesY = (yi > normY) != (yj > normY);
                if (!crossesY) continue;
                float denom = yj - yi;
                if (Math.Abs(denom) < 1e-6f) continue;
                float intersectX = (xj - xi) * (normY - yi) / denom + xi;
                if (normX < intersectX) inside = !inside;
            }
            return inside;
        }
    }

    /// <summary>世界总地图 V3 单源布局清单（由切图管线直接导出，左上角为原点 (0,0)）。</summary>
    [Serializable]
    public sealed class WorldMapV3LayoutDoc
    {
        public int schemaVersion;
        public int masterWidth;
        public int masterHeight;
        public string masterSprite;
        public WorldMapCityButtonSpec[] cities;

        public WorldMapCityButtonSpec FindCity(uint sceneConfigId)
        {
            if (cities == null || sceneConfigId == 0u) return null;
            for (int i = 0; i < cities.Length; ++i)
            {
                if (cities[i] != null && cities[i].sceneConfigId == sceneConfigId)
                    return cities[i];
            }
            return null;
        }
    }

    /// <summary>世界总地图上单个小城市的不规则按钮配置（1:1 像素坐标 + 精确多边形命中轮廓）。</summary>
    [Serializable]
    public sealed class WorldMapCityButtonSpec
    {
        public uint sceneConfigId;
        public string key;
        public string displayName;
        public string regionId;
        public float x;
        public float y;
        public float width;
        public float height;
        public float labelOffsetX;
        public float labelOffsetY;
        public string spriteKey;
        public string outlineSpriteKey;
        /// <summary>相对当前按钮 [0,1] 左上角原点的不规则轮廓顶点 [x0, y0, x1, y1, ...]。</summary>
        public float[] polygon;
    }
}
