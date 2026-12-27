using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui
{
    /// <summary>
    /// 按帮会首要标准原图 approved-guild-reference.png 实测笔画厚度分档：
    /// Body(正文 2px) / Heading(栏标题与深色页签 3~4px) / Primary(绿底主钮与选中页签 3~4px+玉影) / Title(顶牌 4~6px+玉影)。
    /// </summary>
    public enum QdaoUiTypographyRole { Body, Heading, Primary, Title }

    /// <summary>
    /// Shared visual constants and resource loading for the native uGUI screen.
    /// One design unit maps to one pixel at the 2560x1080 reference resolution.
    /// </summary>
    public static class QdaoUguiTheme
    {
        public const float DesignWidth = 2560f;
        public const float DesignHeight = 1080f;

        // The screen artwork contains only immutable decoration. Interactive
        // controls, localized text and semantic status lights remain separate
        // uGUI objects in the baked prefab.
        public const string ScreenArtSpritePath = "UI/Ugui/Native/screen_art_headband";
        public const string StatusDotSpritePath = "UI/Ugui/Native/status_dot_mask";
        public const string CredentialSpritePath = "UI/Ugui/Native/credential_panel_v2";
        public const string CredentialCancelSpritePath = "UI/Ugui/Native/credential_btn_cancel";
        public const string CredentialSubmitSpritePath = "UI/Ugui/Native/credential_btn_submit";

        public const string PrimarySdfPath = "Fonts/LXGWWenKaiLite SDF";
        public const string PrimaryFontPath = "Fonts/LXGWWenKaiLite-Medium";
        private const string SimKaiSdfPath = "Fonts/SimKai SDF";
        private const string SimKaiFontPath = "Fonts/SimKai";

        private static readonly Dictionary<string, Sprite> Sprites = new();
        private static readonly HashSet<string> MissingSprites = new();
        private static TMP_FontAsset _font;
        private static TMP_FontAsset _cjkFallback;
        private static TMP_FontAsset _symbolFallback;
        private static Material _matBase;
        private static Material _matSmall;
        private static Material _matBody;
        private static Material _matHeading;
        private static Material _matPrimarySmall;
        private static Material _matPrimary;
        private static Material _matTitle;
        private static readonly Dictionary<(Material Source, float Width, Color Color), Material> WorldOutlineMaterials = new();

        public static readonly Color DarkBrown = Html("#3D2914");
        public static readonly Color Brown = Html("#5A4025");
        public static readonly Color MutedBrown = Html("#7C6043");
        public static readonly Color SelectedRed = Html("#9C2B1A");
        public static readonly Color Cream = Html("#FFF5D4");
        public static readonly Color StatusCream = Html("#FFF0BD");
        public static readonly Color PanelPaper = Html("#F1E6D8");
        public static readonly Color Letterbox = Html("#07181D");

        // 帮会标准原图 approved-guild-reference.png 实测墨色与鎏金玉白
        public static readonly Color GuildRichInk = new Color32(18, 13, 8, 255);
        public static readonly Color GuildInk = new Color32(31, 29, 27, 255);
        public static readonly Color GuildMuted = new Color32(84, 68, 48, 255);
        public static readonly Color GuildDeepJade = new Color32(0, 41, 19, 255);
        public static readonly Color GuildSelectedInk = new Color32(6, 34, 17, 255);
        public static readonly Color GuildTitleCream = new Color32(254, 250, 225, 255);
        public static readonly Color GuildTabCream = new Color32(255, 252, 202, 255);

        public static Sprite LoadSprite(string resourcePath)
        {
            if (string.IsNullOrWhiteSpace(resourcePath))
                return null;

            if (Sprites.TryGetValue(resourcePath, out var cached) && cached != null)
                return cached;

            var sprite = Resources.Load<Sprite>(resourcePath);
            if (sprite == null)
                Debug.LogError($"[QdaoUgui] Missing sprite: Resources/{resourcePath}.png");
            else
            {
                MissingSprites.Remove(resourcePath);
                Sprites[resourcePath] = sprite;
            }
            return sprite;
        }

        /// <summary>尝试加载可选精灵（支持回退链），缺图时静默返回 null 并缓存缺失记录，不刷报错日志。</summary>
        public static Sprite TryLoadSprite(string resourcePath)
        {
            if (string.IsNullOrWhiteSpace(resourcePath))
                return null;

            if (Sprites.TryGetValue(resourcePath, out var cached) && cached != null)
                return cached;

            if (MissingSprites.Contains(resourcePath))
                return null;

            var sprite = Resources.Load<Sprite>(resourcePath);
            if (sprite != null)
                Sprites[resourcePath] = sprite;
            else
                MissingSprites.Add(resourcePath);
            return sprite;
        }

        public static Sprite RequireSprite(string resourcePath)
        {
            var sprite = LoadSprite(resourcePath);
            if (sprite == null)
                throw new MissingReferenceException($"Required qdao uGUI sprite is missing: Resources/{resourcePath}.png");
            return sprite;
        }

        public static bool IsPrimaryCalligraphyFont(TMP_FontAsset font)
        {
            if (font == null || string.IsNullOrEmpty(font.name)) return false;
            return font.name.IndexOf("WenKai", StringComparison.OrdinalIgnoreCase) >= 0
                || font.name.IndexOf("SimKai", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void InitializeRuntimeFontSafety()
        {
            ResetRuntimeCaches();
            DisableOsFontFallbacks();
        }

        private static void DisableOsFontFallbacks()
        {
            // Unity 7 编辑器 TMP_OSFallbackFontAssetStore 跨 PlayMode 缓存动态 OS 字体，
            // 其 m_AtlasTextures 卸载后失效会触发 MissingReferenceException 风暴；
            // 项目已挂齐霞鹜文楷 + SimKai + QdaoBody 三级字库并在 TMP Settings 配好全局回退，禁用 OS 回退。
            if (TMP_Settings.instance != null && TMP_Settings.useOSFontFallbacks)
                TMP_Settings.useOSFontFallbacks = false;
        }

        private static bool HasValidAtlas(TMP_FontAsset font)
        {
            if (font == null || font.atlasTexture == null) return false;
            var list = font.atlasTextures;
            if (list == null || list.Length == 0 || list[0] == null) return false;
            for (int i = 0; i < list.Length; ++i)
            {
                // TMP 多图集按 2 倍扩容会留出末尾真 null 槽位；仅当已分配槽位的原生纹理被销毁时才判为失效。
                if (!ReferenceEquals(list[i], null) && list[i] == null)
                    return false;
            }
            return true;
        }

        private static void ProtectFontAtlas(TMP_FontAsset font)
        {
            if (font == null) return;
            if (font.atlasTexture != null) font.atlasTexture.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            var list = font.atlasTextures;
            if (list == null) return;
            for (int i = 0; i < list.Length; ++i)
                if (list[i] != null) list[i].hideFlags |= HideFlags.DontSave;
        }

        public static TMP_FontAsset ResolveFont()
        {
            DisableOsFontFallbacks();

            if (_font != null && HasValidAtlas(_font))
            {
                ProtectFontAtlas(_font);
                return _font;
            }
            _font = null;

            // 首选免费商用手写楷体 霞鹜文楷（LXGW WenKai Lite Medium，OFL-1.1），与帮会原图笔意对齐；
            // 若尚未预烘焙静态 SDF 资源，则直接从内嵌 TTF 动态构建多图集 SDF，开箱即用。
            _font = Resources.Load<TMP_FontAsset>(PrimarySdfPath);
            if (_font != null && HasValidAtlas(_font))
            {
                _font.isMultiAtlasTexturesEnabled = true;
                ProtectFontAtlas(_font);
                AttachFontFallbacks(_font, includeSimKaiFallback: true);
                return _font;
            }

            var wenKaiSource = Resources.Load<Font>(PrimaryFontPath);
            if (wenKaiSource != null)
            {
                _font = TMP_FontAsset.CreateFontAsset(
                    wenKaiSource, 72, 8, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                    2048, 2048, AtlasPopulationMode.Dynamic, true);
                _font.name = "LXGWWenKaiLite SDF (Runtime)";
                _font.hideFlags = HideFlags.DontSave;
                if (_font.material != null) _font.material.hideFlags = HideFlags.DontSave;
                _font.isMultiAtlasTexturesEnabled = true;
                ProtectFontAtlas(_font);
                AttachFontFallbacks(_font, includeSimKaiFallback: true);
                return _font;
            }

            _font = Resources.Load<TMP_FontAsset>(SimKaiSdfPath);
            if (_font != null && HasValidAtlas(_font))
            {
                _font.isMultiAtlasTexturesEnabled = true;
                ProtectFontAtlas(_font);
                AttachFontFallbacks(_font, includeSimKaiFallback: false);
                return _font;
            }

            // Runtime safety net. The editor builder creates a persistent SDF
            // asset, but a clean checkout remains usable before that menu item
            // has been run.
            var sourceFont = Resources.Load<Font>(SimKaiFontPath);
            if (sourceFont == null)
            {
                Debug.LogError($"[QdaoUgui] Missing font: Resources/{PrimaryFontPath}.ttf and Resources/{SimKaiFontPath}.ttf");
                return null;
            }

            _font = TMP_FontAsset.CreateFontAsset(
                sourceFont, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                2048, 2048, AtlasPopulationMode.Dynamic, true);
            _font.name = "SimKai SDF (Runtime)";
            _font.hideFlags = HideFlags.DontSave;
            if (_font.material != null) _font.material.hideFlags = HideFlags.DontSave;
            _font.isMultiAtlasTexturesEnabled = true;
            ProtectFontAtlas(_font);
            AttachFontFallbacks(_font, includeSimKaiFallback: false);
            return _font;
        }

        /// <summary>
        /// 为主手写楷体挂接两级兜底：先挂 SimKai 补全极少生僻古字（保持楷体不跳黑体），
        /// 再挂 QdaoBody SDF 补全 ✓/•/▶/▸/›/① 等 UI 符号，彻底消除缺字豆腐块。
        /// </summary>
        private static void AttachFontFallbacks(TMP_FontAsset primary, bool includeSimKaiFallback)
        {
            if (primary == null) return;
            if (primary.fallbackFontAssetTable == null)
                primary.fallbackFontAssetTable = new List<TMP_FontAsset>();

            if (includeSimKaiFallback)
            {
                if (_cjkFallback == null || !HasValidAtlas(_cjkFallback))
                {
                    _cjkFallback = Resources.Load<TMP_FontAsset>(SimKaiSdfPath);
                    if (_cjkFallback == null || !HasValidAtlas(_cjkFallback))
                    {
                        var simKaiSource = Resources.Load<Font>(SimKaiFontPath);
                        if (simKaiSource != null)
                        {
                            _cjkFallback = TMP_FontAsset.CreateFontAsset(
                                simKaiSource, 72, 7, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                                1024, 1024, AtlasPopulationMode.Dynamic, true);
                            if (_cjkFallback != null)
                            {
                                _cjkFallback.name = "SimKai Fallback SDF (Runtime)";
                                _cjkFallback.hideFlags = HideFlags.DontSave;
                                if (_cjkFallback.material != null) _cjkFallback.material.hideFlags = HideFlags.DontSave;
                            }
                        }
                    }
                    if (_cjkFallback != null && HasValidAtlas(_cjkFallback))
                    {
                        _cjkFallback.isMultiAtlasTexturesEnabled = true;
                        ProtectFontAtlas(_cjkFallback);
                    }
                }
                if (_cjkFallback != null && !ReferenceEquals(_cjkFallback, primary) &&
                    !primary.fallbackFontAssetTable.Contains(_cjkFallback))
                    primary.fallbackFontAssetTable.Add(_cjkFallback);
            }

            if (_symbolFallback == null || !HasValidAtlas(_symbolFallback))
            {
                _symbolFallback = Resources.Load<TMP_FontAsset>(QdaoUguiTypography.BodyFontResourcePath);
                if (_symbolFallback != null)
                {
                    _symbolFallback.isMultiAtlasTexturesEnabled = true;
                    ProtectFontAtlas(_symbolFallback);
                }
            }
            if (_symbolFallback != null && !ReferenceEquals(_symbolFallback, primary) &&
                !primary.fallbackFontAssetTable.Contains(_symbolFallback))
                primary.fallbackFontAssetTable.Add(_symbolFallback);
        }

        // 与 WorldNameplate 一致：不设 DontUnloadUnusedAsset，也不在切换字体或 Reset 时显式 Destroy，
        // 避免仍在渲染的 TextMeshProUGUI 触发 TMP_MaterialManager.ComputeCRC() 的 MissingReferenceException；
        // 旧材质在无引用后由 Resources.UnloadUnusedAssets 自动回收。
        private const HideFlags SharedTypographyMaterialHideFlags =
            HideFlags.HideInHierarchy | HideFlags.NotEditable | HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;

        private static void ReleaseMaterialCache()
        {
            _matSmall = null;
            _matBody = null;
            _matHeading = null;
            _matPrimarySmall = null;
            _matPrimary = null;
            _matTitle = null;
            WorldOutlineMaterials.Clear();
        }

        public static Material ResolveTypographyMaterial(TMP_FontAsset font, QdaoUiTypographyRole role, float fontSize = 26f)
        {
            if (font == null || font.material == null) return null;
            if (!ReferenceEquals(_matBase, font.material) || _matSmall == null || _matBody == null ||
                _matHeading == null || _matPrimarySmall == null || _matPrimary == null || _matTitle == null)
            {
                ReleaseMaterialCache();
                _matBase = font.material;
                bool isWenKai = font.name != null && font.name.IndexOf("WenKai", StringComparison.OrdinalIgnoreCase) >= 0;

                // 霞鹜文楷 Medium 对齐 team-ui-v2 与 previews/01~12 原画手写立体笔锋：
                // 1) 宣纸深墨字（Small/Body/Heading）饱满润笔，Heading 叠加极柔暖褐纸面衬底；
                // 2) 顶匾与翠玉主钮浅字（PrimarySmall/Primary/Title）同时启用 OUTLINE_ON 深墨翠微描边 + UNDERLAY_ON 柔和玉影，
                //    解决 Mobile/Distance Field 着色器未开 OUTLINE_ON 导致白字“裸奔发飘”的病根。
                _matSmall = new Material(_matBase) { name = "QdaoKaiSmall", hideFlags = SharedTypographyMaterialHideFlags };
                _matSmall.SetFloat("_FaceDilate", isWenKai ? 0.012f : 0.024f);
                _matSmall.SetFloat("_OutlineSoftness", 0.01f);

                _matBody = new Material(_matBase) { name = "QdaoKaiBody", hideFlags = SharedTypographyMaterialHideFlags };
                _matBody.SetFloat("_FaceDilate", isWenKai ? 0.032f : 0.050f);
                _matBody.SetFloat("_OutlineSoftness", isWenKai ? 0.01f : 0.014f);

                _matHeading = new Material(_matBase) { name = "QdaoKaiHeading", hideFlags = SharedTypographyMaterialHideFlags };
                _matHeading.SetFloat("_FaceDilate", isWenKai ? 0.074f : 0.102f);
                _matHeading.SetFloat("_OutlineSoftness", isWenKai ? 0.012f : 0.018f);
                _matHeading.EnableKeyword("UNDERLAY_ON");
                _matHeading.SetColor("_UnderlayColor", new Color(0.38f, 0.27f, 0.13f, 0.20f));
                _matHeading.SetFloat("_UnderlayOffsetX", 0f);
                _matHeading.SetFloat("_UnderlayOffsetY", -0.18f);
                _matHeading.SetFloat("_UnderlayDilate", 0.02f);
                _matHeading.SetFloat("_UnderlaySoftness", 0.20f);

                var jadeOutline = new Color(0.024f, 0.155f, 0.098f, 0.88f);
                var plaqueOutline = new Color(0.020f, 0.145f, 0.090f, 0.92f);

                _matPrimarySmall = new Material(_matBase) { name = "QdaoKaiPrimarySmall", hideFlags = SharedTypographyMaterialHideFlags };
                _matPrimarySmall.SetFloat("_FaceDilate", isWenKai ? 0.032f : 0.045f);
                _matPrimarySmall.EnableKeyword("OUTLINE_ON");
                _matPrimarySmall.SetColor("_OutlineColor", jadeOutline);
                _matPrimarySmall.SetFloat("_OutlineWidth", isWenKai ? 0.050f : 0.044f);
                _matPrimarySmall.SetFloat("_OutlineSoftness", 0.018f);
                _matPrimarySmall.EnableKeyword("UNDERLAY_ON");
                _matPrimarySmall.SetColor("_UnderlayColor", new Color(0.015f, 0.10f, 0.055f, 0.72f));
                _matPrimarySmall.SetFloat("_UnderlayOffsetX", 0f);
                _matPrimarySmall.SetFloat("_UnderlayOffsetY", isWenKai ? -0.24f : -0.26f);
                _matPrimarySmall.SetFloat("_UnderlayDilate", isWenKai ? 0.03f : 0.04f);
                _matPrimarySmall.SetFloat("_UnderlaySoftness", 0.15f);

                _matPrimary = new Material(_matBase) { name = "QdaoKaiPrimary", hideFlags = SharedTypographyMaterialHideFlags };
                _matPrimary.SetFloat("_FaceDilate", isWenKai ? 0.058f : 0.095f);
                _matPrimary.EnableKeyword("OUTLINE_ON");
                _matPrimary.SetColor("_OutlineColor", jadeOutline);
                _matPrimary.SetFloat("_OutlineWidth", isWenKai ? 0.068f : 0.060f);
                _matPrimary.SetFloat("_OutlineSoftness", 0.020f);
                _matPrimary.EnableKeyword("UNDERLAY_ON");
                _matPrimary.SetColor("_UnderlayColor", new Color(0.015f, 0.10f, 0.055f, 0.78f));
                _matPrimary.SetFloat("_UnderlayOffsetX", 0f);
                _matPrimary.SetFloat("_UnderlayOffsetY", isWenKai ? -0.30f : -0.32f);
                _matPrimary.SetFloat("_UnderlayDilate", isWenKai ? 0.05f : 0.065f);
                _matPrimary.SetFloat("_UnderlaySoftness", 0.16f);

                _matTitle = new Material(_matBase) { name = "QdaoKaiTitle", hideFlags = SharedTypographyMaterialHideFlags };
                _matTitle.SetFloat("_FaceDilate", isWenKai ? 0.082f : 0.125f);
                _matTitle.EnableKeyword("OUTLINE_ON");
                _matTitle.SetColor("_OutlineColor", plaqueOutline);
                _matTitle.SetFloat("_OutlineWidth", isWenKai ? 0.082f : 0.072f);
                _matTitle.SetFloat("_OutlineSoftness", 0.022f);
                _matTitle.EnableKeyword("UNDERLAY_ON");
                _matTitle.SetColor("_UnderlayColor", new Color(0.010f, 0.09f, 0.048f, 0.84f));
                _matTitle.SetFloat("_UnderlayOffsetX", 0f);
                _matTitle.SetFloat("_UnderlayOffsetY", isWenKai ? -0.36f : -0.40f);
                _matTitle.SetFloat("_UnderlayDilate", isWenKai ? 0.075f : 0.09f);
                _matTitle.SetFloat("_UnderlaySoftness", 0.18f);
            }

            // 字号保护：小字绝不使用重膨胀材质，杜绝模糊堵团
            return role switch
            {
                QdaoUiTypographyRole.Title => fontSize >= 34f ? _matTitle : _matPrimary,
                QdaoUiTypographyRole.Primary => fontSize < 24f ? _matPrimarySmall : _matPrimary,
                QdaoUiTypographyRole.Heading => fontSize <= 22f ? _matSmall : fontSize < 27f ? _matBody : _matHeading,
                _ => fontSize <= 22f ? _matSmall : _matBody,
            };
        }

        public static void ApplyTypography(TMP_Text text, QdaoUiTypographyRole role)
        {
            if (text == null) return;
            var font = ResolveFont();
            if (font == null) return;
            if ((text.fontStyle & FontStyles.Bold) != 0 && IsPrimaryCalligraphyFont(font))
            {
                // 剥离 TMP 顶点水平错位伪粗体（会导致手写楷书笔画双影糊团），改用 SDF _FaceDilate 润笔分档表达字重。
                text.fontStyle &= ~FontStyles.Bold;
                if (role == QdaoUiTypographyRole.Body)
                    role = QdaoUiTypographyRole.Heading;
            }
            text.font = font;
            float size = text.enableAutoSizing && text.fontSizeMax > 0f ? text.fontSizeMax : text.fontSize;
            var mat = ResolveTypographyMaterial(font, role, size);
            if (mat != null) text.fontSharedMaterial = mat;
        }

        /// <summary>
        /// 为大世界 3D TextMeshPro（NPC 气泡、传送路牌等）统一绑定主字库并开启 Mobile/Distance Field 的 OUTLINE_ON 描边。
        /// 同字库、同描边的文字共用一份材质。不走 outlineWidth / fontMaterial：它们给每个文字各建一份实例，
        /// 换一次地图就丢下一批没人回收的材质，在编辑器里（含 EditMode 测试）还会报错。
        /// </summary>
        public static void ApplyWorldTextStyle(TMP_Text text, float outlineWidth, Color outlineColor)
        {
            if (text == null) return;
            var font = ResolveFont();
            if (font != null) text.font = font;
            var source = text.font != null ? text.font.material : null;
            if (source == null) return;
            if (outlineWidth <= 0.001f)
            {
                text.fontSharedMaterial = source;
                return;
            }
            var key = (source, outlineWidth, outlineColor);
            if (!WorldOutlineMaterials.TryGetValue(key, out var outlined) || outlined == null)
            {
                outlined = new Material(source) { name = "QdaoWorldOutline", hideFlags = SharedTypographyMaterialHideFlags };
                outlined.EnableKeyword("OUTLINE_ON");
                outlined.SetFloat("_OutlineWidth", outlineWidth);
                outlined.SetColor("_OutlineColor", outlineColor);
                WorldOutlineMaterials[key] = outlined;
            }
            text.fontSharedMaterial = outlined;
        }

        /// <summary>按字号与色相亮度自动匹配防糊厚楷材质，让全量 uGUI 文本零改动即获帮会原图笔意。</summary>
        public static void ApplyTypographyAuto(TMP_Text text)
        {
            if (text == null) return;
            float luma = 0.299f * text.color.r + 0.587f * text.color.g + 0.114f * text.color.b;
            bool lightText = luma >= 0.72f && text.color.a > 0.2f;
            float size = text.enableAutoSizing && text.fontSizeMax > 0f ? text.fontSizeMax : text.fontSize;
            QdaoUiTypographyRole role = lightText
                ? (size >= 38f ? QdaoUiTypographyRole.Title : QdaoUiTypographyRole.Primary)
                : (size >= 28f ? QdaoUiTypographyRole.Heading : QdaoUiTypographyRole.Body);
            ApplyTypography(text, role);
        }

        /// <summary>替代楷书伪粗体 FontStyles.Bold：浅色字保持描边玉影(Title/Primary)，深墨字按强调态使用 Heading/Body SDF 润笔。</summary>
        public static void ApplyEmphasisTypography(TMP_Text text, bool emphasized = true)
        {
            if (text == null) return;
            float luma = 0.299f * text.color.r + 0.587f * text.color.g + 0.114f * text.color.b;
            bool lightText = luma >= 0.72f && text.color.a > 0.2f;
            float size = text.enableAutoSizing && text.fontSizeMax > 0f ? text.fontSizeMax : text.fontSize;
            QdaoUiTypographyRole role = lightText
                ? (size >= 38f ? QdaoUiTypographyRole.Title : QdaoUiTypographyRole.Primary)
                : (emphasized ? QdaoUiTypographyRole.Heading : QdaoUiTypographyRole.Body);
            ApplyTypography(text, role);
        }

        public static void ResetRuntimeCaches()
        {
            Sprites.Clear();
            MissingSprites.Clear();
            _font = null;
            _cjkFallback = null;
            _symbolFallback = null;
            _matBase = null;
            ReleaseMaterialCache();
            QdaoUguiTypography.ResetRuntimeCache();
        }

        public static Color Html(string value)
        {
            return ColorUtility.TryParseHtmlString(value, out var color) ? color : Color.white;
        }
    }

    /// <summary>
    /// 主城互斥全屏面板注册表与统一输入焦点判定。各 *UiRoot 在 Awake 注册、OnDestroy 注销，
    /// 打开前调 <see cref="HideOthers"/> 统一收起其余面板，避免新增面板时各处手工列表漂移漏关。
    /// </summary>
    public static class CityPanelRegistry
    {
        private static readonly List<(object Owner, Action Hide)> Panels = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState() => Panels.Clear();

        public static void Register(object owner, Action hide)
        {
            if (owner == null || hide == null) return;
            for (int i = 0; i < Panels.Count; i++)
            {
                if (ReferenceEquals(Panels[i].Owner, owner))
                {
                    Panels[i] = (owner, hide);
                    return;
                }
            }
            Panels.Add((owner, hide));
        }

        public static void Unregister(object owner)
        {
            if (owner == null) return;
            for (int i = Panels.Count - 1; i >= 0; i--)
                if (ReferenceEquals(Panels[i].Owner, owner)) Panels.RemoveAt(i);
        }

        public static void HideOthers(object except)
        {
            if (Panels.Count == 0) return;
            var snapshot = Panels.ToArray();
            for (int i = 0; i < snapshot.Length; i++)
            {
                var (owner, hide) = snapshot[i];
                if (ReferenceEquals(owner, except)) continue;
                if (owner is UnityEngine.Object unityObject && unityObject == null)
                {
                    Unregister(owner);
                    continue;
                }
                hide();
            }
        }

        public static bool IsTyping()
        {
            var current = EventSystem.current;
            if (current == null) return false;
            var selected = current.currentSelectedGameObject;
            // Unity 已销毁对象需用其重载的空值判断，?. 仍会访问失效的原生对象。
            if (selected == null) return false;
            return selected.GetComponentInParent<TMP_InputField>()?.isFocused == true
                || selected.GetComponentInParent<InputField>()?.isFocused == true;
        }
    }
}
