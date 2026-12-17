using System;
using UnityEngine;

namespace MmorpgClient.World.CurrentMaps
{
    /// <summary>
    /// 统一锁定各张地图「建筑门洞 : 人物身高」视觉比例与问道端游/手游标准缩放窗口。
    /// 服务端世界坐标、行走掩码与协议全程保持 1× 不变；仅同步缩放角色表现尺度与镜头正交窗口，
    /// 使全服 10 张地图保持一致的 ~0.80× 门洞比例与一致的人物屏高占比。
    /// </summary>
    public static class MapVisualScalePolicy
    {
        /// <summary>1× 角色立绘实际人像高度（418px / 52ppu ≈ 8.038u，与 QdaoBoySpriteAnimator 一致）。</summary>
        public const float BaseCharacterFigureHeight = 418f / 52f;

        /// <summary>问道端游/手游经典「人物身高 / 建筑主门洞高度」目标比例。</summary>
        public const float TargetCharacterToDoorwayRatio = 0.80f;

        // ── 问道端游（PC）1× 标准缩放窗口（1080p 人物屏高：最近 22.3% / 默认 14.4% / 最远 10.0%）──
        public const float PcBaseZoomMin = 18f;
        public const float PcBaseZoomDefault = 28f;
        public const float PcBaseZoomMax = 40f;

        // ── 问道手游（Mobile）1× 标准缩放窗口（屏高：最近 23.6% / 默认 16.1% / 最远 11.5%）──
        public const float MobileBaseZoomMin = 17f;
        public const float MobileBaseZoomDefault = 25f;
        public const float MobileBaseZoomMax = 35f;

        /// <summary>1× 尺度下鼠标滚轮每格缩放步进（约 7 格覆盖全区间，细腻跟手）。</summary>
        public const float BaseScrollZoomStep = 3f;

        public readonly struct ZoomWindow
        {
            public readonly float Min;
            public readonly float Max;
            public readonly float Default;
            public readonly float ScrollStep;

            public ZoomWindow(float min, float max, float defaultZoom, float scrollStep)
            {
                Min = Mathf.Max(1f, min);
                Max = Mathf.Max(Min, max);
                Default = Mathf.Clamp(defaultZoom, Min, Max);
                ScrollStep = Mathf.Max(0.25f, scrollStep);
            }
        }

        /// <summary>
        /// 实测每张地图手绘主建筑相对 1× 基准（门洞 ≈ 10u，对应 yunyin-estate）的建筑倍率。
        /// 角色表现缩放 = worldScale / ArchScale，确保所有地图均落在 ~0.70×–0.85× 门洞比例区间。
        /// </summary>
        public static float ResolveArchitecturalScale(string mapKey)
        {
            if (string.IsNullOrEmpty(mapKey)) return 1f;
            return mapKey switch
            {
                "main" => 2.00f,            // 归元城：1× 门洞 5.0u → 角色 4.02u (0.80×)
                "waterfall-town" => 2.00f,  // 瀑布镇：1× 门洞 4.8u → 角色 4.02u (0.84×)
                "map40140" => 4.75f,        // 地图 40140：1× 门洞 2.2u → 角色 1.69u (0.77×)，与 32K worldScaleFactor 对齐
                "map14-courtyard" => 2.20f, // 竹林院落：1× 门洞 4.3u → 角色 3.65u (0.85×)
                "map23007" => 1.35f,        // 地图 23007：1× 门洞 7.0u → 角色 5.95u (0.85×)
                "summit-snow" => 1.10f,     // 山顶雪区：1× 门洞 9.0u → 角色 7.31u (0.81×)
                "yunyin-estate" => 1.00f,   // 云隐仙府：1× 门洞 10.0u → 角色 8.04u (0.80×)
                "map19000" => 1.00f,        // 地图 19000：1× 殿门 11.5u → 角色 8.04u (0.70×)
                "map07000" => 1.00f,        // 地图 07000：1× 门洞 10.0u → 角色 8.04u (0.80×)
                "map09000" => 1.00f,        // 地图 09000：海湾阶梯基准 1.00×
                _ => 1.00f,
            };
        }

        public static float ResolveArchitecturalScale(uint sceneConfigId)
        {
            if (sceneConfigId == 0u) return 1f;
            var def = CurrentMapCatalog.Find(sceneConfigId);
            if (def != null && !string.IsNullOrEmpty(def.Key))
                return ResolveArchitecturalScale(def.Key);
            return sceneConfigId switch
            {
                1u => 2.00f,
                34u => 2.00f,
                40140u => 4.75f,
                30u => 2.20f,
                23007u => 1.35f,
                18000u => 1.10f,
                _ => 1.00f,
            };
        }

        /// <summary>角色/NPC/宠物视觉缩放倍数（worldScale 在正式游戏恒为 1.0，对比预览台可传入预览放大倍率）。</summary>
        public static float ResolveActorVisualScale(string mapKey, float worldScale = 1f)
            => Mathf.Clamp(Mathf.Max(0.05f, worldScale) / ResolveArchitecturalScale(mapKey), 0.1f, 4f);

        public static float ResolveActorVisualScale(uint sceneConfigId, float worldScale = 1f)
            => Mathf.Clamp(Mathf.Max(0.05f, worldScale) / ResolveArchitecturalScale(sceneConfigId), 0.1f, 4f);

        public static bool IsMobileZoomProfile() => Application.isMobilePlatform;

        /// <summary>按当前地图的锁定人物比例换算问道端游/手游固定正交缩放窗口。</summary>
        public static ZoomWindow ResolveZoomWindow(string mapKey, bool isMobile, float worldScale = 1f)
            => BuildZoomWindow(ResolveActorVisualScale(mapKey, worldScale), isMobile);

        public static ZoomWindow ResolveZoomWindow(uint sceneConfigId, bool isMobile, float worldScale = 1f)
            => BuildZoomWindow(ResolveActorVisualScale(sceneConfigId, worldScale), isMobile);

        private static ZoomWindow BuildZoomWindow(float actorScale, bool isMobile)
        {
            float baseMin = isMobile ? MobileBaseZoomMin : PcBaseZoomMin;
            float baseDefault = isMobile ? MobileBaseZoomDefault : PcBaseZoomDefault;
            float baseMax = isMobile ? MobileBaseZoomMax : PcBaseZoomMax;
            return new ZoomWindow(
                baseMin * actorScale,
                baseMax * actorScale,
                baseDefault * actorScale,
                BaseScrollZoomStep * actorScale);
        }
    }
}
