using System;
using System.Collections.Generic;
using System.Text.Json;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MmorpgClient.World.CurrentMaps;

internal static class Program
{
    private static readonly List<string> Passed = new();
    private static readonly string Sha = new('a', 64);
    private static void Check(string name, Action action)
    {
        action(); Passed.Add(name);
    }
    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Assertion failed.");
    }
    private static void Reject(Action action)
    {
        try { action(); } catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Invalid delivery was accepted.");
    }
    private static MapDeliveryRegistration Map(uint scene = 21, string key = "test-map")
    {
        var value = new MapDeliveryRegistration { key = key, name = "Test", sceneId = scene, revision = "v001",
            appearances = new[] { Appearance(key, "v001", "normal", Sha) } };
        return value;
    }
    private static MapAppearanceDelivery Appearance(string key, string revision, string id, string sha)
        => new() { id = id, artStatus = "formal_art_delivery", layoutSha256 = sha,
            resourceRoot = MapDeliveryContract.ResourceRoot + key + "/" + revision + "/" + id + "/" + sha + "/" };
    private static string Geometry(int columns = 16, int rows = 8, int pixels = 1024,
        MapDeliveryRect? world = null, MapDeliveryRect? effective = null, MapDeliveryRect? image = null,
        int referenceWidth = 2, int referenceHeight = 1)
        => MapDeliveryContract.ValidateGeometry(columns, rows, pixels,
            world ?? new MapDeliveryRect { width = 160, height = 80 },
            effective ?? new MapDeliveryRect { width = 160, height = 80 },
            image ?? new MapDeliveryRect { width = 16384, height = 8192 }, referenceWidth, referenceHeight);

#if UNITY_MANAGED_CHECKS
    private static CurrentMapTilesManifest ModernManifest()
    {
        var value = new CurrentMapTilesManifest { schemaVersion = 2, deliveryStatus = "formal_runtime_tiles", key = "test-map",
            sceneId = 21, revision = "v001", appearance = "normal", resourceRoot = Map().appearances[0].resourceRoot,
            layoutSha256 = Sha, tilePixels = 1024, columns = 16, rows = 8,
            worldRect = new UnityEngine.Rect(50, -20, 160, 80),
            effectiveWorldRect = new MapDeliveryRect { x = 50, y = -20, width = 160, height = 80 },
            imageRect = new MapDeliveryRect { width = 16384, height = 8192 }, referenceWidth = 2, referenceHeight = 1,
            tiles = new CurrentMapTilesManifest.Entry[128] };
        for (int i = 0; i < value.tiles.Length; i++)
        {
            int row = i / 16 + 1, col = i % 16 + 1;
            value.tiles[i] = new CurrentMapTilesManifest.Entry { row = row, column = col,
                resourcePath = value.resourceRoot + $"tiles/r{row:00}_c{col:00}", sha256 = Sha, nativeSha256 = Sha,
                nativePixels = 1254, bytes = 1024 };
        }
        return value;
    }
    private static bool Valid(CurrentMapTilesManifest value)
        => value.Validate("test-map", 21, Sha, out _);
#endif

    public static int Main()
    {
        try
        {
            Check("128 total accepted", () => Require(Geometry() == null));
            Check("12 by 12 (144) accepted", () => Require(Geometry(12, 12,
                world: new MapDeliveryRect { width = 120, height = 120 },
                effective: new MapDeliveryRect { width = 120, height = 120 },
                image: new MapDeliveryRect { width = 12288, height = 12288 }, referenceWidth: 1, referenceHeight: 1) == null));
            Check("144 by 1 not limited to 8 or 16 axes", () => Require(Geometry(144, 1,
                world: new MapDeliveryRect { width = 1440, height = 10 },
                effective: new MapDeliveryRect { width = 1440, height = 10 },
                image: new MapDeliveryRect { width = 147456, height = 1024 }, referenceWidth: 144, referenceHeight: 1) == null));
            Check("1 by 144 portrait accepted", () => Require(Geometry(1, 144,
                world: new MapDeliveryRect { width = 10, height = 1440 },
                effective: new MapDeliveryRect { width = 10, height = 1440 },
                image: new MapDeliveryRect { width = 1024, height = 147456 }, referenceWidth: 1, referenceHeight: 144) == null));
            Check("12 by 14 (168) 2048 HD grid accepted", () => Require(Geometry(12, 14, pixels: 2048,
                world: new MapDeliveryRect { width = 192, height = 224 },
                effective: new MapDeliveryRect { y = 2.90625f, width = 176.875f, height = 221.09375f },
                image: new MapDeliveryRect { width = 22640, height = 28300 }, referenceWidth: 11320, referenceHeight: 14150) == null));
            Check("20 by 13 (260) 2048 HD16x grid with sub-pixel rounding accepted", () => Require(Geometry(20, 13, pixels: 2048,
                world: new MapDeliveryRect { x = -154f, y = -110f, width = 315.392f, height = 205.0048f },
                effective: new MapDeliveryRect { x = -154f, y = -94.896484375f, width = 308f, height = 189.814453125f },
                image: new MapDeliveryRect { x = 0, y = 11, width = 40000, height = 24652 }, referenceWidth: 10000, referenceHeight: 6163) == null));
            Check("289 total rejected", () => Require(Geometry(289, 1) != null));
            Check("21 by 14 over cap rejected", () => Require(Geometry(21, 14) != null));
            Check("zero grid rejected", () => Require(Geometry(0, 8) != null));
            Check("negative grid rejected", () => Require(Geometry(-1, 8) != null));
            Check("multiplication overflow rejected", () => Require(Geometry(int.MaxValue, int.MaxValue) != null));
            Check("2048 square HD runtime tiles accepted", () => Require(Geometry(9, 8, pixels: 2048,
                world: new MapDeliveryRect { width = 288, height = 256 },
                effective: new MapDeliveryRect { y = 29.671875f, width = 271.59375f, height = 226.328125f },
                image: new MapDeliveryRect { width = 17382, height = 14485 }, referenceWidth: 17382, referenceHeight: 14485) == null));
            Check("old4096 not mislabeled as new runtime", () => Require(Geometry(pixels: 4096) != null));
            Check("world stretching rejected", () => Require(Geometry(world: new MapDeliveryRect { width = 80, height = 80 }) != null));
            Check("full reference ratio preserved through padding", () => Require(Geometry(8, 8,
                world: new MapDeliveryRect { x = 50, y = -20, width = 80, height = 80 },
                effective: new MapDeliveryRect { x = 50, y = 0, width = 80, height = 40 },
                image: new MapDeliveryRect { y = 2048, width = 8192, height = 4096 }) == null));
            Check("northwest image origin maps south edge correctly", () => Require(Geometry(8, 8,
                world: new MapDeliveryRect { width = 80, height = 80 },
                effective: new MapDeliveryRect { y = 40, width = 80, height = 40 },
                image: new MapDeliveryRect { width = 8192, height = 4096 }) == null));
            Check("wrong image/world crop binding rejected", () => Require(Geometry(effective: new MapDeliveryRect { x = 1, width = 159, height = 80 }) != null));
            Check("missing reference dimensions rejected", () => Require(Geometry(referenceWidth: 0) != null));
            Check("changed aspect rejected", () => Require(Geometry(referenceWidth: 3) != null));
            Check("one-edge-pixel rounding allowed", () => Require(Geometry(referenceWidth: 16383, referenceHeight: 8192) == null));
            Check("nonfinite world rejected", () => Require(Geometry(world: new MapDeliveryRect { width = float.NaN, height = 80 }) != null));
            Check("infinite image rejected", () => Require(Geometry(image: new MapDeliveryRect { width = float.PositiveInfinity, height = 8192 }) != null));
            Check("image outside canvas rejected", () => Require(Geometry(image: new MapDeliveryRect { x = 1, width = 16384, height = 8192 }) != null));
            Check("formal normal registration accepted", () =>
            {
                var m = Map(); m.Validate(); Require(m.DefaultAppearance == "normal");
            });
            Check("dedicated Plan 2 scene retains its checksum and rejects invalid bindings", () =>
            {
                var m = Map(); m.plan2SceneSha256 = Sha; m.Validate();
                Require(m.Snapshot().plan2SceneSha256 == Sha);
                m.plan2SceneSha256 = "invalid"; Reject(m.Validate);
                m.plan2SceneSha256 = Sha; m.assetKey = "shared"; m.assetSceneId = 2; Reject(m.Validate);
                m.assetKey = null; m.assetSceneId = 0;
                m.appearances = new[] { m.appearances[0], Appearance(m.key, m.revision, "spring", Sha) };
                Reject(m.Validate);
            });
            Check("empty default preserves earlier normal catalogs", () =>
            {
                var m = Map(); m.defaultAppearance = ""; m.Validate(); Require(m.DefaultAppearance == "normal");
            });
            Check("explicit spring default accepts only delivered holiday art", () =>
            {
                var m = Map(21003, "map-21003"); m.defaultAppearance = "spring";
                m.appearances = new[] { Appearance(m.key, m.revision, "spring", Sha),
                    Appearance(m.key, m.revision, "mid-autumn", new string('b', 64)) };
                m.Validate(); Require(m.DefaultAppearance == "spring" && m.Find("normal") == null);
            });
            Check("explicit mid-autumn default accepts its delivered art", () =>
            {
                var m = Map(); m.defaultAppearance = "mid-autumn";
                m.appearances = new[] { Appearance(m.key, m.revision, "mid-autumn", Sha) }; m.Validate();
            });
            Check("undelivered explicit default rejected", () =>
            {
                var m = Map(); m.defaultAppearance = "spring"; Reject(m.Validate);
            });
            Check("undefined explicit default rejected", () =>
            {
                var m = Map(); m.defaultAppearance = "night"; Reject(m.Validate);
            });
            Check("whitespace default does not silently select normal", () =>
            {
                var m = Map(); m.defaultAppearance = " "; Reject(m.Validate);
            });
            Check("all four independent source selections accepted", () =>
            {
                var m = Map(); m.appearances = new[] { Appearance(m.key, m.revision, "normal", Sha),
                    Appearance(m.key, m.revision, "spring", new string('b', 64)),
                    Appearance(m.key, m.revision, "lantern", new string('c', 64)),
                    Appearance(m.key, m.revision, "mid-autumn", new string('d', 64)) }; m.Validate();
                Require(m.Find("spring").layoutSha256 != m.Find("normal").layoutSha256);
            });
            Check("preview cannot register as game map", () => { var m = Map(); m.appearances[0].artStatus = "preview"; Reject(m.Validate); });
            Check("implicit normal missing is rejected", () => { var m = Map(); m.appearances = new[] { Appearance(m.key, m.revision, "spring", Sha) }; Reject(m.Validate); });
            Check("duplicate appearance rejected", () => { var m = Map(); m.appearances = new[] { m.appearances[0], m.appearances[0] }; Reject(m.Validate); });
            Check("undefined appearance rejected", () => { var m = Map(); m.appearances[0].id = "night"; Reject(m.Validate); });
            Check("zero server sceneId rejected", () => Reject(Map(0).Validate));
            Check("unsafe map key rejected", () => Reject(Map(key: "../test").Validate));
            Check("versioned source path mismatch rejected", () => { var m = Map(); m.appearances[0].layoutSha256 = new string('b',64); Reject(m.Validate); });
            Check("path traversal rejected", () => Require(!MapDeliveryContract.IsResourcePath(MapDeliveryContract.ResourceRoot + "../other/tiles/r01_c01")));
            Check("absolute path rejected", () => Require(!MapDeliveryContract.IsResourcePath("D:/work/image/native.png")));
            Check("duplicate scene identities rejected", () => Reject(new MapDeliveryCatalog { schemaVersion = 2, maps = new[] { Map(), Map(key: "other") } }.Validate));
            Check("duplicate keys rejected", () => Reject(new MapDeliveryCatalog { schemaVersion = 2, maps = new[] { Map(), Map(22) } }.Validate));
            Check("unknown catalog schema rejected", () => Reject(new MapDeliveryCatalog { schemaVersion = 1, maps = Array.Empty<MapDeliveryRegistration>() }.Validate));
            Check("valid empty catalog preserves old runtime option", () => new MapDeliveryCatalog { schemaVersion = 2, maps = Array.Empty<MapDeliveryRegistration>() }.Validate());
            Check("registration snapshot cannot mutate active source identity", () =>
            {
                var m = Map(); var snapshot = m.Snapshot(); m.revision = "v002"; m.appearances[0].layoutSha256 = new string('e',64);
                Require(snapshot.revision == "v001" && snapshot.appearances[0].layoutSha256 == Sha);
            });
            Check("snapshot preserves an explicit holiday default", () =>
            {
                var m = Map(); m.defaultAppearance = "spring";
                m.appearances = new[] { Appearance(m.key, m.revision, "spring", Sha) }; m.Validate();
                var snapshot = m.Snapshot(); m.defaultAppearance = "mid-autumn";
                snapshot.Validate(); Require(snapshot.DefaultAppearance == "spring" && snapshot.Find("normal") == null);
            });
            Check("client-only identity stays explicit through registration snapshot", () =>
            {
                var m = Map(21003, "map-21003"); m.clientOnly = true;
                m.Validate(); var snapshot = m.Snapshot(); m.clientOnly = false;
                snapshot.Validate(); Require(snapshot.clientOnly && !Map().clientOnly);
            });
            Check("multi-source derived canvas source and padded/interior tiles validate", () =>
            {
                var imgRect = new MapDeliveryRect { x = 0, y = 404, width = 7168, height = 6360 };
                var canvas = new MapDerivedCanvasSource
                {
                    artMasterPath = "masters/spring-499.png",
                    artMasterSha256 = new string('b', 64),
                    artMasterWidth = 4950,
                    artMasterHeight = 4392,
                    scaledMasterPath = "max-pixel/spring-499.png",
                    scaledMasterSha256 = new string('c', 64),
                    scaledMasterWidth = 7168,
                    scaledMasterHeight = 6360,
                    generationRecords = new[]
                    {
                        new MapGenerationRecord { recordPath = "records/generation/r1c1.generation.json", nativeSha256 = new string('d', 64), nativeWidth = 1332, nativeHeight = 1181 },
                        new MapGenerationRecord { recordPath = "records/generation/mid497-table.generation.json", nativeSha256 = new string('e', 64), nativeWidth = 1647, nativeHeight = 955 }
                    }
                };
                Require(MapDeliveryContract.ValidateDerivedCanvasSource(canvas, 1024, imgRect, 4950, 4392) == null);
                var topPadded = new MapTileDerivedSource
                {
                    masterSha256 = canvas.scaledMasterSha256,
                    operation = "lossless-crop-of-edge-extended-master",
                    sourcePixelRect = new MapPixelRect { x = 0, y = 0, width = 1024, height = 620 },
                    effectivePixels = 1024L * 620L,
                    paddingPixels = 1024L * 404L
                };
                Require(MapDeliveryContract.ValidateDerivedTileSource(topPadded, canvas, 1, 1, 1024, imgRect, Sha) == null);
                var interior = new MapTileDerivedSource
                {
                    masterSha256 = canvas.scaledMasterSha256,
                    operation = "lossless-crop-of-edge-extended-master",
                    sourcePixelRect = new MapPixelRect { x = 1024, y = 620, width = 1024, height = 1024 },
                    effectivePixels = 1024L * 1024L,
                    paddingPixels = 0L
                };
                Require(MapDeliveryContract.ValidateDerivedTileSource(interior, canvas, 2, 2, 1024, imgRect, Sha) == null);
            });
            Check("multi-source derived rejects forged scaled master as native receipt or tile sha", () =>
            {
                var imgRect = new MapDeliveryRect { x = 0, y = 404, width = 7168, height = 6360 };
                var forged = new MapDerivedCanvasSource
                {
                    artMasterPath = "masters/spring-499.png",
                    artMasterSha256 = new string('b', 64),
                    artMasterWidth = 4950,
                    artMasterHeight = 4392,
                    scaledMasterPath = "max-pixel/spring-499.png",
                    scaledMasterSha256 = new string('c', 64),
                    scaledMasterWidth = 7168,
                    scaledMasterHeight = 6360,
                    generationRecords = new[]
                    {
                        new MapGenerationRecord { recordPath = "records/generation/r1c1.generation.json", nativeSha256 = new string('c', 64), nativeWidth = 7168, nativeHeight = 6360 }
                    }
                };
                Require(MapDeliveryContract.ValidateDerivedCanvasSource(forged, 1024, imgRect, 4950, 4392) != null);
                forged.generationRecords[0].nativeSha256 = new string('d', 64);
                Require(MapDeliveryContract.ValidateDerivedCanvasSource(forged, 1024, imgRect, 4950, 4392) == null);
                var badTile = new MapTileDerivedSource
                {
                    masterSha256 = forged.scaledMasterSha256,
                    operation = "lossless-crop-of-edge-extended-master",
                    sourcePixelRect = new MapPixelRect { x = 0, y = 0, width = 1024, height = 620 },
                    effectivePixels = 1024L * 620L,
                    paddingPixels = 1024L * 404L
                };
                Require(MapDeliveryContract.ValidateDerivedTileSource(badTile, forged, 1, 1, 1024, imgRect, forged.scaledMasterSha256) != null);
                badTile.sourcePixelRect.height = 621;
                Require(MapDeliveryContract.ValidateDerivedTileSource(badTile, forged, 1, 1, 1024, imgRect, Sha) != null);
            });
            Check("multi-source 2048 derived canvas accepts real >=1024 regional native receipts and rejects <1024 previews", () =>
            {
                var imgRect = new MapDeliveryRect { x = 0, y = 0, width = 16000, height = 20000 };
                var canvas = new MapDerivedCanvasSource
                {
                    artMasterPath = "art/master-495.png",
                    artMasterSha256 = new string('b', 64),
                    artMasterWidth = 16000,
                    artMasterHeight = 20000,
                    scaledMasterPath = "art/master-495.png",
                    scaledMasterSha256 = new string('c', 64),
                    scaledMasterWidth = 16000,
                    scaledMasterHeight = 20000,
                    generationRecords = new[]
                    {
                        new MapGenerationRecord { recordPath = "source/generation.json", nativeSha256 = new string('d', 64), nativeWidth = 1254, nativeHeight = 1254 }
                    }
                };
                Require(MapDeliveryContract.ValidateDerivedCanvasSource(canvas, 2048, imgRect, 8000, 10000) == null);
                canvas.generationRecords[0].nativeWidth = 512;
                canvas.generationRecords[0].nativeHeight = 512;
                Require(MapDeliveryContract.ValidateDerivedCanvasSource(canvas, 2048, imgRect, 8000, 10000) != null);
            });
            foreach (var file in new[] { "Assets/Scripts/World/CurrentMaps/MapDeliveryContract.cs",
                "Assets/Scripts/World/CurrentMaps/CurrentMapCatalog.cs", "Assets/Scripts/World/CurrentMaps/CurrentMapTilesManifest.cs",
                "Assets/Scripts/World/CurrentMaps/CurrentMapTileStreaming.cs", "Assets/Scripts/World/CurrentMaps/CurrentMapBuilder.cs",
                "Assets/Scripts/World/Tianyong/TianyongMapRuntime.cs", "Assets/Scripts/World/Tianyong/TianyongNavigationGrid.cs",
                "Assets/Scripts/World/Tianyong/TianyongPlayerController.cs", "Assets/Scripts/World/Tianyong/TianyongCameraController.cs",
                "Assets/Scripts/World/Tianyong/TianyongMapBuilder.cs", "Assets/Editor/CurrentMapTileImporter.cs" })
                Check("CSharp9 syntax " + Path.GetFileName(file), () => Require(!CSharpSyntaxTree.ParseText(File.ReadAllText(file),
                    new CSharpParseOptions(LanguageVersion.CSharp9)).GetDiagnostics().Any(x => x.Severity == DiagnosticSeverity.Error)));
#if UNITY_MANAGED_CHECKS
            Check("actual runtime128 manifest accepted", () => Require(Valid(ModernManifest())));
            Check("incomplete new formal set rejected", () => { var m = ModernManifest(); m.tiles = m.tiles.Take(127).ToArray(); Require(!Valid(m)); });
            Check("source layout SHA mismatch rejected", () => { var m = ModernManifest(); m.layoutSha256 = new string('b',64); Require(!Valid(m)); });
            Check("native linkage required", () => { var m = ModernManifest(); m.tiles[0].nativeSha256 = null; Require(!Valid(m)); });
            Check("native cannot be smaller than runtime", () => { var m = ModernManifest(); m.tiles[0].nativePixels = 512; Require(!Valid(m)); });
            Check("duplicate runtime coordinates rejected", () => { var m = ModernManifest(); m.tiles[1] = m.tiles[0]; Require(!Valid(m)); });
            Check("wrong runtime artifact dimensions rejected", () => { var m = ModernManifest(); m.tilePixels = 1254; Require(!Valid(m)); });
            Check("preview-like delivery gate rejected", () => { var m = ModernManifest(); m.deliveryStatus = "partial_native_tiles"; Require(!Valid(m)); });
            Check("multi-source derived manifest accepted and rejects fake native fields", () =>
            {
                var m = new CurrentMapTilesManifest
                {
                    schemaVersion = 2, deliveryStatus = "formal_runtime_tiles", key = "test-map",
                    sceneId = 21, revision = "v001", appearance = "normal", resourceRoot = Map().appearances[0].resourceRoot,
                    layoutSha256 = Sha, tilePixels = 1024, columns = 7, rows = 7,
                    worldRect = new UnityEngine.Rect(-77, -77, 154, 154),
                    effectiveWorldRect = new MapDeliveryRect { x = -77, y = -68.3203125f, width = 154, height = 136.640625f },
                    imageRect = new MapDeliveryRect { x = 0, y = 404, width = 7168, height = 6360 },
                    referenceWidth = 4950, referenceHeight = 4392,
                    sourceKind = MapDeliveryContract.MultiSourceDerivedCanvasKind,
                    derivedCanvasSource = new MapDerivedCanvasSource
                    {
                        artMasterPath = "masters/spring-499.png", artMasterSha256 = new string('b', 64), artMasterWidth = 4950, artMasterHeight = 4392,
                        scaledMasterPath = "max-pixel/spring-499.png", scaledMasterSha256 = new string('c', 64), scaledMasterWidth = 7168, scaledMasterHeight = 6360,
                        generationRecords = new[] { new MapGenerationRecord { recordPath = "records/generation/r1c1.generation.json", nativeSha256 = new string('d', 64), nativeWidth = 1332, nativeHeight = 1181 } }
                    },
                    tiles = new CurrentMapTilesManifest.Entry[49]
                };
                for (int i = 0; i < 49; i++)
                {
                    int row = i / 7 + 1, col = i % 7 + 1;
                    int y0 = Math.Max((row - 1) * 1024, 404), y1 = Math.Min(row * 1024, 404 + 6360);
                    int h = Math.Max(0, y1 - y0);
                    m.tiles[i] = new CurrentMapTilesManifest.Entry
                    {
                        row = row, column = col, resourcePath = m.resourceRoot + $"tiles/r{row:00}_c{col:00}",
                        sha256 = Sha, bytes = 1024,
                        derivedFrom = new MapTileDerivedSource
                        {
                            masterSha256 = m.derivedCanvasSource.scaledMasterSha256,
                            operation = "lossless-crop-of-edge-extended-master",
                            sourcePixelRect = new MapPixelRect { x = (col - 1) * 1024, y = y0 - 404, width = 1024, height = h },
                            effectivePixels = 1024L * h,
                            paddingPixels = 1024L * (1024 - h)
                        }
                    };
                }
                Require(Valid(m));
                m.tiles[0].nativeSha256 = Sha;
                Require(!Valid(m));
                m.tiles[0].nativeSha256 = null;
                m.sourceKind = "unknown_source_kind";
                Require(!Valid(m));
            });
            Check("renderFullCanvas accepts full-raster art covering effective gameplay bounds", () =>
            {
                var m = new CurrentMapTilesManifest
                {
                    schemaVersion = 2, deliveryStatus = "formal_runtime_tiles", key = "test-map",
                    sceneId = 21, revision = "v001", appearance = "normal", resourceRoot = Map().appearances[0].resourceRoot,
                    layoutSha256 = Sha, tilePixels = 2048, columns = 7, rows = 8, renderFullCanvas = true,
                    worldRect = new UnityEngine.Rect(0, 0, 224, 256),
                    effectiveWorldRect = new MapDeliveryRect { x = 0.09375f, y = 0f, width = 223.8125f, height = 256f },
                    imageRect = new MapDeliveryRect { x = 0, y = 0, width = 14336, height = 16384 },
                    referenceWidth = 4950, referenceHeight = 5662,
                    tiles = new CurrentMapTilesManifest.Entry[56]
                };
                for (int i = 0; i < 56; i++)
                {
                    int row = i / 7 + 1, col = i % 7 + 1;
                    m.tiles[i] = new CurrentMapTilesManifest.Entry { row = row, column = col,
                        resourcePath = m.resourceRoot + $"tiles/r{row:00}_c{col:00}", sha256 = Sha, nativeSha256 = Sha,
                        nativePixels = 2048, bytes = 1024 };
                }
                Require(Valid(m) && m.RenderWorldRect == m.WorldRect);
                m.artImageRect = new MapDeliveryRect { x = 0, y = 0, width = 14336, height = 16384 };
                Require(!Valid(m));
            });
            Check("artImageRect separates per-appearance art bounds from shared effectiveWorldRect", () =>
            {
                var m = new CurrentMapTilesManifest
                {
                    schemaVersion = 2, deliveryStatus = "formal_runtime_tiles", key = "test-map",
                    sceneId = 21, revision = "v001", appearance = "normal", resourceRoot = Map().appearances[0].resourceRoot,
                    layoutSha256 = Sha, tilePixels = 1024, columns = 10, rows = 6,
                    worldRect = new UnityEngine.Rect(0, 0, 200, 120),
                    effectiveWorldRect = new MapDeliveryRect { x = 0, y = 8.28125f, width = 171.875f, height = 111.71875f },
                    imageRect = new MapDeliveryRect { x = 0, y = 0, width = 8800, height = 5720 },
                    artImageRect = new MapDeliveryRect { x = 0, y = 0, width = 8804, height = 5720 },
                    referenceWidth = 4400, referenceHeight = 2860,
                    tiles = new CurrentMapTilesManifest.Entry[60]
                };
                for (int i = 0; i < 60; i++)
                {
                    int row = i / 10 + 1, col = i % 10 + 1;
                    m.tiles[i] = new CurrentMapTilesManifest.Entry { row = row, column = col,
                        resourcePath = m.resourceRoot + $"tiles/r{row:00}_c{col:00}", sha256 = Sha, nativeSha256 = Sha,
                        nativePixels = 1024, bytes = 1024 };
                }
                Require(Valid(m) && Math.Abs(m.RenderWorldRect.width - 171.953125f) < 0.001f);
                m.artImageRect.width = 10241;
                Require(!Valid(m));
            });
            Check("retired schemaVersion 1 rejected", () =>
            {
                var m = new CurrentMapTilesManifest { schemaVersion = 1, key = "main", sceneId = 1u,
                    layoutSha256 = Sha, columns = 16, rows = 16, tilePixels = 4096, deliveryStatus = "partial_native_tiles",
                    worldRect = new UnityEngine.Rect(50,0,300,300), tiles = Array.Empty<CurrentMapTilesManifest.Entry>() };
                Require(!m.Validate("main", 1u, Sha, out _));
            });
            Check("actual new tile shared borders stay exact", () =>
            {
                var m = ModernManifest();
                for (int row = 1; row <= m.rows; row++) for (int col = 1; col <= m.columns; col++)
                {
                    var rect = m.TileWorldRect(row,col);
                    if (col < m.columns) Require(rect.xMax == m.TileWorldRect(row,col+1).xMin);
                    if (row < m.rows) Require(rect.yMin == m.TileWorldRect(row+1,col).yMax);
                }
                Require(m.TileWorldRect(8,16).xMax == 210 && m.TileWorldRect(8,16).yMin == -20);
            });
            Check("actual navigation uses offset rectangular bounds", () =>
            {
                var n = new MmorpgClient.World.Tianyong.TianyongNavigationGrid(2, _ => true,
                    new UnityEngine.Rect(500,700,64,32));
                Require(n.Width == 32 && n.Depth == 16 && n.IsWalkable(new UnityEngine.Vector3(501,0,701)));
                Require(!n.IsWalkable(new UnityEngine.Vector3(499,0,701)) && !n.IsWalkable(new UnityEngine.Vector3(564,0,701)));
                var clamped = n.ClampXZ(new UnityEngine.Vector3(0,0,0)); Require(clamped.x == 502 && clamped.z == 702);
                var path = n.FindPath(new UnityEngine.Vector3(504,0,704),new UnityEngine.Vector3(554,0,724));
                Require(path.Count > 0 && path.All(n.IsWalkable));
            });
            Check("effective bounds reject padding inside a sampled walkable cell", () =>
            {
                var n = new MmorpgClient.World.Tianyong.TianyongNavigationGrid(2, _ => true,
                    new UnityEngine.Rect(100,200,100,100), new UnityEngine.Rect(111,211,88,88));
                Require(n.IsWalkable(new UnityEngine.Vector3(111,0,213)));
                Require(!n.IsWalkable(new UnityEngine.Vector3(110.5f,0,213)) &&
                    !n.IsWalkable(new UnityEngine.Vector3(111,0,210.5f)) &&
                    !n.IsWalkable(new UnityEngine.Vector3(199,0,213)));
                var clamped = n.ClampXZ(new UnityEngine.Vector3(100,0,200));
                Require(clamped.x == 113 && clamped.z == 213);
            });
            Check("ceil edge cell samples its actual clipped centre", () =>
            {
                var bounds = new UnityEngine.Rect(100,200,100,100);
                var sampled = new List<UnityEngine.Vector3>();
                var n = new MmorpgClient.World.Tianyong.TianyongNavigationGrid(3, p =>
                { sampled.Add(p); return bounds.Contains(new UnityEngine.Vector2(p.x,p.z)); }, bounds);
                Require(n.Width == 34 && n.Depth == 34 && sampled.Count == 34*34);
                Require(sampled.All(p => p.x >= 100 && p.x < 200 && p.z >= 200 && p.z < 300));
                Require(n.IsWalkable(new UnityEngine.Vector3(199,0,250)) &&
                    n.IsWalkable(new UnityEngine.Vector3(199.9f,0,299.9f)));
                Require(n.FindPath(new UnityEngine.Vector3(150,0,250),new UnityEngine.Vector3(199,0,250)).Count > 0);
            });
            Check("partly covered boundary cell uses effective intersection centre", () =>
            {
                var effective = new UnityEngine.Rect(111.75f,211.75f,87.25f,87.25f);
                var n = new MmorpgClient.World.Tianyong.TianyongNavigationGrid(2,
                    p => effective.Contains(new UnityEngine.Vector2(p.x,p.z)),
                    new UnityEngine.Rect(100,200,100,100), effective);
                Require(n.IsWalkable(new UnityEngine.Vector3(111.8f,0,213)) &&
                    !n.IsWalkable(new UnityEngine.Vector3(111.7f,0,213)));
            });
            Check("reviewR2 valid edge spawn can fail margin recovery before actor mutation", () =>
            {
                var n = new MmorpgClient.World.Tianyong.TianyongNavigationGrid(2,
                    p => (p.x < 102 && p.z >= 210 && p.z < 212) ||
                         (p.x >= 146 && p.x < 154 && p.z >= 246 && p.z < 254),
                    new UnityEngine.Rect(100,200,100,100));
                var edge = new UnityEngine.Vector3(101,0,211);
                var interior = new UnityEngine.Vector3(150,0,250);
                Require(n.IsWalkable(edge) && n.IsWalkable(interior));
                Reject(() => n.ResolveFallbackSpawn(interior,edge));
                Require(n.IsWalkable(n.ResolveFallbackSpawn(interior,interior)));
            });
            Check("empty modern registry has no retired legacy fallback", () =>
            {
                CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2, maps = Array.Empty<MapDeliveryRegistration>() });
                Require(CurrentMapCatalog.All.Count == 0 && CurrentMapCatalog.Find(1u) == null &&
                    CurrentMapCatalog.Find(2u) == null && CurrentMapCatalog.Find(3u) == null);
            });
            Check("extensible registry has no16-map whitelist", () =>
            {
                var maps = Enumerable.Range(100,40).Select(i => Map((uint)i,"map-"+i)).ToArray();
                CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2, maps = maps });
                Require(CurrentMapCatalog.All.Count == 40 && CurrentMapCatalog.Find(139u).Key == "map-139");
            });
            Check("catalog snapshots source identity for revision detection", () =>
            {
                var m = Map(); CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2, maps = new[] { m } });
                var selected = CurrentMapCatalog.Find(21u); string identity = selected.ContentIdentity;
                m.revision = "v002"; Require(selected.ContentIdentity == identity && selected.Revision == "v001");
            });
            Check("changed source hash creates new selected content identity", () =>
            {
                string before = CurrentMapCatalog.Find(21u).ContentIdentity; var m = Map();
                m.appearances[0] = Appearance(m.key,m.revision,"normal",new string('b',64));
                CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2, maps = new[] { m } });
                Require(CurrentMapCatalog.Find(21u).ContentIdentity != before);
            });
            Check("actual appearance definition selects its independent resource folder", () =>
            {
                var m = Map(); m.appearances = new[] { m.appearances[0], Appearance(m.key,m.revision,"spring",new string('b',64)) };
                CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2, maps = new[] { m } });
                var normal = CurrentMapCatalog.Find(21u); var spring = normal.ForAppearance("spring");
                Require(spring != null && spring.Appearance == "spring" && spring.TexturePath != normal.TexturePath &&
                    spring.ContentIdentity != normal.ContentIdentity && normal.ForAppearance("lantern") == null);
            });
            Check("holiday-only catalog selects the explicit default without normal fallback", () =>
            {
                var m = Map(21003, "map-21003"); m.defaultAppearance = "spring";
                m.appearances = new[] { Appearance(m.key, m.revision, "spring", Sha),
                    Appearance(m.key, m.revision, "mid-autumn", new string('b',64)) };
                CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2, maps = new[] { m } });
                var selected = CurrentMapCatalog.Find(21003u);
                Require(selected.Appearance == "spring" && selected.ResourceFolder == m.appearances[0].resourceRoot &&
                    selected.ForAppearance("normal") == null && selected.ForAppearance("mid-autumn") != null);
                m.defaultAppearance = "mid-autumn";
                Require(selected.Appearance == "spring");
                CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2, maps = new[] { Map() } });
            });
            Check("client-only maps cannot become online destinations through appearance selection", () =>
            {
                var maps = new[] { Map(21003, "map-21003"), Map(28007, "map-28007"), Map(35004, "map-35004") };
                foreach (var m in maps)
                {
                    m.clientOnly = true; m.defaultAppearance = "spring";
                    m.appearances = new[] { Appearance(m.key, m.revision, "spring", Sha) };
                }
                CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2, maps = maps });
                foreach (var m in maps)
                {
                    var selected = CurrentMapCatalog.Find(m.sceneId);
                    Require(!selected.CanTravelOnline && !selected.ForAppearance("spring").CanTravelOnline);
                    m.clientOnly = false; Require(!selected.CanTravelOnline);
                }
                CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2, maps = new[] { Map() } });
                Require(CurrentMapCatalog.Find(21u).CanTravelOnline);
            });
            Check("invalid catalog does not mutate selected registry", () =>
            {
                string before = CurrentMapCatalog.Find(21u).ContentIdentity;
                Reject(() => CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2, maps = new[] { Map(),Map() } }));
                Require(CurrentMapCatalog.Find(21u).ContentIdentity == before);
            });
#endif
            Console.WriteLine(JsonSerializer.Serialize(new { passed = Passed.Count, failed = 0, scope = "Actual production contract/managed geometry and CSharp9 syntax; no Unity native JSON, renderer, device or deployment acceptance.", tests = Passed }));
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { passed = Passed.Count, failed = 1, error = error.ToString(), tests = Passed }));
            return 1;
        }
    }
}
