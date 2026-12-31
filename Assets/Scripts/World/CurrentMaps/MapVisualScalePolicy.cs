using System;
using UnityEngine;

namespace MmorpgClient.World.CurrentMaps
{
    /// <summary>
    /// 统一锁定各张地图「建筑门洞 : 人物身高」视觉比例与问道端游/手游标准缩放窗口。
    /// 服务端世界坐标、行走掩码与协议全程保持 1× 不变；仅同步缩放角色表现尺度与镜头正交窗口，
    /// 正式场景和离线对照版共用同一套换算。
    /// </summary>
    public static class MapVisualScalePolicy
    {
        /// <summary>用于门洞与摆件校准的原始立绘标尺，3D 模型沿用客户端自身身高。</summary>
        public const float BaseCharacterFigureHeight = 418f / 52f;

        /// <summary>问道端游/手游经典「人物身高 / 建筑主门洞高度」目标比例。</summary>
        public const float TargetCharacterToDoorwayRatio = 0.80f;

        // ── 问道端游（PC）1× 标准缩放窗口（1080p 人物屏高：最近 28.7% / 默认 14.4% / 最远 10.0%）──
        public const float PcBaseZoomMin = 14f;
        public const float PcBaseZoomDefault = 28f;
        public const float PcBaseZoomMax = 40f;

        // ── 问道手游（Mobile）1× 标准缩放窗口（屏高：最近 29.8% / 默认 16.1% / 最远 11.5%）──
        public const float MobileBaseZoomMin = 13.5f;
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

        // 按有效世界范围折算常用门洞净高。无建筑的场景按桥面、灯柱或台阶估算等效高度。
        public static float ResolveArchitecturalScale(string mapKey, bool offlineVariant = false)
        {
            const float referenceHeight = 10f; // 云隐仙府
            float doorway = mapKey switch
            {
                "main" => 5f,
                "yunyin-estate" => referenceHeight,
                "map40140" => referenceHeight / 4.75f,
                "village" => 6.8f, // 月汐湾
                "map01007" => offlineVariant ? 4.6f : 5.3f, // 溪桥梯田
                "map03000" => 5.4f, // 碧溪石渡
                "map07000" => 8.3f, // 幽谷溪桥
                "map15000" => 6f, // 飞瀑仙潭
                "canglan-harbor" => 8f, // 沧澜港
                "map08000" => 8.1f, // 云纹太极崖
                "map50001" => 5.6f, // 云海莲台
                "xuanyuan-tomb-f1" => 10f, // 轩辕坟一层
                "xuanyuan-tomb-f3" => 8.6f, // 轩辕坟三层
                "taoliu-forest" => 5.3f, // 桃柳林
                "windmoon-garden" => 9.9f, // 风月谷花坛
                "waterfall-town" => offlineVariant ? 8.8f : 6.8f, // 清溪飞瀑镇
                "map14-courtyard" => offlineVariant ? 4.2f : 4.5f, // 丹崖古观
                "map09000" => offlineVariant ? 11.3f : 9.4f, // 碧海渔湾
                "summit-snow" => offlineVariant ? 9.3f : 8f, // 琼华雪台
                "map19000" => offlineVariant ? 5.3f : 4.8f, // 雪崖琼宫
                "map23007" => offlineVariant ? 11.3f : 7.8f, // 听涛渔寨
                "island" => 19f, // 八景岛
                "linghe-ferry" => 9.6f, // 灵禾渡
                "xuanyuan-tomb-f2" => 10.5f, // 轩辕坟二层
                "hefeng-water-pavilion" => 11f, // 荷风水榭
                "xuanchao-marsh" => 15f, // 玄潮泽
                "tingzhu-village" => 8.9f, // 听竹里
                "palace-gallery" => 8.6f, // 宫观阶台
                "beihai-beach" => 3.9f, // 北海沙滩
                "wuming-town" => 6f, // 无名小镇
                "taixuan-temple" => 4.7f, // 太玄道观
                "wulong-cavern" => 6.7f, // 五龙窟
                "fenghuang-mountain" => 9.4f, // 凤凰山
                "dieyun-pass" => 4.9f, // 叠云关
                "chitao-market" => 4.7f, // 赤陶集
                "map01000" => 6.7f, // 青溪古镇
                "map02000" => 8.5f, // 清溪古林
                "map04000" => 6.3f, // 翠野石桥
                "map06000" => 4.2f, // 林地双坛
                "map07001" => 5.6f, // 溪洞草甸
                "map08100" => 8.1f, // 幽洞石厅
                "map08200" => 5.5f, // 环坑石窟
                "map10100" => 4.9f, // 翠崖深谷
                "map11000" => 5.6f, // 翠林渔村
                "map19002" => 8.3f, // 望星古镇
                "map23000" => 5.3f, // 椰湾古村
                "map33009" => 4.5f, // 九崖浮台
                "map41081" => 3.7f, // 石像演武台
                "map60000" => 5.8f, // 仙海珠台
                _ => referenceHeight,
            };
            return referenceHeight / doorway;
        }

        // 保留校准之前的移动与碰撞尺度，避免调镜头和模型时改变走图速度。
        public static float ResolveMovementScale(string mapKey, float worldScale = 1f)
            => worldScale / (mapKey switch
            {
                "main" or "waterfall-town" => 2f,
                "map40140" => 4.75f,
                "map14-courtyard" => 2.2f,
                "summit-snow" => 1.1f,
                _ => 1f,
            });

        public static float ResolveArchitecturalScale(uint sceneConfigId)
        {
            if (sceneConfigId == 0u) return 1f;
            var def = CurrentMapCatalog.Find(sceneConfigId);
            if (def != null && !string.IsNullOrEmpty(def.Key))
                return ResolveArchitecturalScale(def.Key);
            string fallbackKey = ResolveFallbackMapKey(sceneConfigId);
            return fallbackKey != null ? ResolveArchitecturalScale(fallbackKey) : 1.00f;
        }

        public static string ResolveFallbackMapKey(uint sceneConfigId) => sceneConfigId switch
        {
            1u => "main",
            2u => "island",
            3u => "village",
            6u => "canglan-harbor",
            7u => "linghe-ferry",
            10u => "xuanyuan-tomb-f1",
            11u => "xuanyuan-tomb-f2",
            12u => "hefeng-water-pavilion",
            13u => "xuanchao-marsh",
            14u => "tingzhu-village",
            15u => "yunyin-estate",
            16u => "palace-gallery",
            22u => "xuanyuan-tomb-f3",
            23u => "beihai-beach",
            24u => "wuming-town",
            25u => "taoliu-forest",
            27u => "taixuan-temple",
            28u => "wulong-cavern",
            29u => "fenghuang-mountain",
            30u => "map14-courtyard",
            31u => "dieyun-pass",
            33u => "chitao-market",
            34u => "waterfall-town",
            35u => "windmoon-garden",
            1000u => "map01000",
            1007u => "map01007",
            2000u => "map02000",
            3000u => "map03000",
            4000u => "map04000",
            6000u => "map06000",
            7000u => "map07000",
            7001u => "map07001",
            8000u => "map08000",
            8100u => "map08100",
            8200u => "map08200",
            9000u => "map09000",
            10100u => "map10100",
            11000u => "map11000",
            15000u => "map15000",
            18000u => "summit-snow",
            19000u => "map19000",
            19002u => "map19002",
            23000u => "map23000",
            23007u => "map23007",
            33009u => "map33009",
            40140u => "map40140",
            41081u => "map41081",
            50001u => "map50001",
            60000u => "map60000",
            _ => null,
        };

        /// <summary>角色/NPC/宠物视觉缩放倍数（worldScale 在正式游戏恒为 1.0，对比预览台可传入预览放大倍率）。</summary>
        public static float ResolveActorVisualScale(string mapKey, float worldScale = 1f, bool offlineVariant = false)
            => Mathf.Clamp(Mathf.Max(0.05f, worldScale) / ResolveArchitecturalScale(mapKey, offlineVariant), 0.1f, 4f);

        public static float ResolveActorVisualScale(uint sceneConfigId, float worldScale = 1f)
            => Mathf.Clamp(Mathf.Max(0.05f, worldScale) / ResolveArchitecturalScale(sceneConfigId), 0.1f, 4f);

        public static bool IsMobileZoomProfile() => Application.isMobilePlatform;

        /// <summary>按当前地图的锁定人物比例换算问道端游/手游固定正交缩放窗口。</summary>
        public static ZoomWindow ResolveZoomWindow(string mapKey, bool isMobile, float worldScale = 1f)
            => BuildZoomWindow(ResolveActorVisualScale(mapKey, worldScale), isMobile);

        public static ZoomWindow ResolveZoomWindow(uint sceneConfigId, bool isMobile, float worldScale = 1f)
            => BuildZoomWindow(ResolveActorVisualScale(sceneConfigId, worldScale), isMobile);

        internal static ZoomWindow BuildZoomWindow(float actorScale, bool isMobile)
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
