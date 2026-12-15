using System;
using System.Collections.Generic;
using MmorpgClient.World.NavigationAuthoring;
using UnityEngine;

namespace MmorpgClient.World.Occlusion
{
    /// <summary>Source-image pixel point (origin north-west, +X east, +Y south).</summary>
    [Serializable]
    public struct MapOcclusionPoint
    {
        public float x;
        public float y;

        public MapOcclusionPoint(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        public Vector2 ToVector2() => new Vector2(x, y);

        public static MapOcclusionPoint FromVector2(Vector2 value) => new MapOcclusionPoint(value.x, value.y);
    }

    /// <summary>
    /// Static foreground occluder polygon on a flat painted map (roof, canopy, pillar, wall).
    /// Drawn only into the depth buffer using its south ground-contact baseline so actors north
    /// of the baseline render a translucent silhouette while actors south of it stand in front.
    /// </summary>
    [Serializable]
    public sealed class MapOccluderDefinition
    {
        public string id;
        public string name;
        /// <summary>Reserved toggle: true draws translucent silhouette behind this occluder.</summary>
        public bool showSilhouette = true;
        /// <summary>
        /// When true, this polygon covers a structure baked only on the flat base plate that is replaced
        /// by a separate alpha-tested transparent prop in layered/Plan2 views.
        /// </summary>
        public bool bakedPlateOnly;
        /// <summary>
        /// Optional two-point ground-contact baseline in source-image pixels (supports diagonal walls/eaves).
        /// When omitted, defaults to a horizontal baseline at the polygon's southmost Y edge.
        /// </summary>
        public MapOcclusionPoint[] baselinePixels;
        public MapOcclusionPoint[] polygonPixels;

        public void ResolveBaselinePixels(out Vector2 p0, out Vector2 p1)
        {
            if (baselinePixels != null && baselinePixels.Length >= 2)
            {
                p0 = baselinePixels[0].ToVector2();
                p1 = baselinePixels[1].ToVector2();
                return;
            }

            if (baselinePixels != null && baselinePixels.Length == 1)
            {
                var single = baselinePixels[0].ToVector2();
                p0 = single;
                p1 = single;
                return;
            }

            ComputeDefaultBaseline(polygonPixels, out p0, out p1);
        }

        public static void ComputeDefaultBaseline(IReadOnlyList<MapOcclusionPoint> polygon, out Vector2 p0, out Vector2 p1)
        {
            if (polygon == null || polygon.Count == 0)
            {
                p0 = Vector2.zero;
                p1 = Vector2.zero;
                return;
            }

            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float maxY = float.NegativeInfinity;
            for (int i = 0; i < polygon.Count; i++)
            {
                var pt = polygon[i];
                if (pt.x < minX) minX = pt.x;
                if (pt.x > maxX) maxX = pt.x;
                if (pt.y > maxY) maxY = pt.y;
            }

            p0 = new Vector2(minX, maxY);
            p1 = new Vector2(maxX, maxY);
        }

        public static void ComputeDefaultBaseline(IReadOnlyList<Vector2> polygon, out Vector2 p0, out Vector2 p1)
        {
            if (polygon == null || polygon.Count == 0)
            {
                p0 = Vector2.zero;
                p1 = Vector2.zero;
                return;
            }

            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float maxY = float.NegativeInfinity;
            for (int i = 0; i < polygon.Count; i++)
            {
                var pt = polygon[i];
                if (pt.x < minX) minX = pt.x;
                if (pt.x > maxX) maxX = pt.x;
                if (pt.y > maxY) maxY = pt.y;
            }

            p0 = new Vector2(minX, maxY);
            p1 = new Vector2(maxX, maxY);
        }
    }

    /// <summary>
    /// Optional area translucency zone (e.g. tall grass, mist). Actors whose feet enter the polygon
    /// smoothly fade to targetAlpha over fadeDurationSec; overlapping zones take the minimum alpha.
    /// </summary>
    [Serializable]
    public sealed class MapFadeZoneDefinition
    {
        public string id;
        public string name;
        public float targetAlpha = 0.5f;
        public float fadeDurationSec = 0.2f;
        public MapOcclusionPoint[] polygonPixels;
    }

    /// <summary>
    /// Client-only map visual occlusion and fade-zone contract stored in <c>occlusion.json</c>.
    /// Strictly separated from NavMesh walkability and server movement validation.
    /// </summary>
    [Serializable]
    public sealed class MapOcclusionData
    {
        public const int CurrentSchemaVersion = 1;
        public const string ResourceFileName = "occlusion";

        public int schemaVersion = CurrentSchemaVersion;
        public string mapKey = string.Empty;
        public int imageWidth;
        public int imageHeight;
        public MapOccluderDefinition[] occluders = Array.Empty<MapOccluderDefinition>();
        public MapFadeZoneDefinition[] fadeZones = Array.Empty<MapFadeZoneDefinition>();

        public bool HasOccluders => occluders != null && occluders.Length > 0;
        public bool HasFadeZones => fadeZones != null && fadeZones.Length > 0;
        public bool IsEmpty => !HasOccluders && !HasFadeZones;

        public static MapOcclusionData Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidOperationException("Occlusion config JSON is empty.");

            var data = JsonUtility.FromJson<MapOcclusionData>(json);
            if (data == null)
                throw new InvalidOperationException("Occlusion config JSON parsed to null.");

            if (data.occluders == null) data.occluders = Array.Empty<MapOccluderDefinition>();
            if (data.fadeZones == null) data.fadeZones = Array.Empty<MapFadeZoneDefinition>();
            data.Validate();
            return data;
        }

        public string ToJson(bool prettyPrint = true)
        {
            if (occluders == null) occluders = Array.Empty<MapOccluderDefinition>();
            if (fadeZones == null) fadeZones = Array.Empty<MapFadeZoneDefinition>();
            return JsonUtility.ToJson(this, prettyPrint);
        }

        public bool TryValidate(out string error)
        {
            try
            {
                Validate();
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public void Validate()
        {
            if (schemaVersion != CurrentSchemaVersion)
                throw new InvalidOperationException($"Unsupported occlusion config version: {schemaVersion} (expected {CurrentSchemaVersion}).");
            if (imageWidth < 1 || imageHeight < 1)
                throw new InvalidOperationException("Occlusion config has no valid base image dimensions.");

            var occluderIds = new HashSet<string>(StringComparer.Ordinal);
            if (occluders != null)
            {
                for (int i = 0; i < occluders.Length; i++)
                {
                    var item = occluders[i];
                    if (item == null)
                        throw new InvalidOperationException($"Occluder #{i + 1} is null.");
                    if (string.IsNullOrWhiteSpace(item.id) || !occluderIds.Add(item.id))
                        throw new InvalidOperationException($"Occluder id is missing or duplicated: {item.id ?? $"#{i + 1}"}");

                    ValidatePixelPolygon($"Occluder {item.id}", item.polygonPixels, imageWidth, imageHeight);

                    if (item.baselinePixels != null && item.baselinePixels.Length > 0)
                    {
                        if (item.baselinePixels.Length != 2)
                            throw new InvalidOperationException($"Baseline of occluder {item.id} must have exactly 2 endpoints.");
                        for (int b = 0; b < item.baselinePixels.Length; b++)
                            ValidatePixelPoint($"Baseline endpoint of occluder {item.id}", item.baselinePixels[b], imageWidth, imageHeight);
                    }
                }
            }

            var fadeZoneIds = new HashSet<string>(StringComparer.Ordinal);
            if (fadeZones != null)
            {
                for (int i = 0; i < fadeZones.Length; i++)
                {
                    var zone = fadeZones[i];
                    if (zone == null)
                        throw new InvalidOperationException($"Fade zone #{i + 1} is null.");
                    if (string.IsNullOrWhiteSpace(zone.id) || !fadeZoneIds.Add(zone.id))
                        throw new InvalidOperationException($"Fade zone id is missing or duplicated: {zone.id ?? $"#{i + 1}"}");
                    if (!IsFinite(zone.targetAlpha) || zone.targetAlpha < 0f || zone.targetAlpha > 1f)
                        throw new InvalidOperationException($"Target alpha of fade zone {zone.id} must be between 0 and 1.");
                    if (!IsFinite(zone.fadeDurationSec) || zone.fadeDurationSec < 0f || zone.fadeDurationSec > 30f)
                        throw new InvalidOperationException($"Fade duration of fade zone {zone.id} must be between 0 and 30 seconds.");

                    ValidatePixelPolygon($"Fade zone {zone.id}", zone.polygonPixels, imageWidth, imageHeight);
                }
            }
        }

        private static void ValidatePixelPolygon(string label, MapOcclusionPoint[] points, int width, int height)
        {
            if (points == null || points.Length < 3)
                throw new InvalidOperationException($"{label} needs at least 3 vertices.");

            var vectors = new Vector2[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                ValidatePixelPoint(label, points[i], width, height);
                vectors[i] = points[i].ToVector2();
            }

            NavigationPolygonGeometry.ValidatePolygon(vectors);
        }

        private static void ValidatePixelPoint(string label, MapOcclusionPoint point, int width, int height)
        {
            if (!IsFinite(point.x) || !IsFinite(point.y))
                throw new InvalidOperationException($"{label} has a non-finite coordinate.");
            if (point.x < 0f || point.y < 0f || point.x > width || point.y > height)
                throw new InvalidOperationException($"{label} has a vertex outside the base image ({width}x{height}).");
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
