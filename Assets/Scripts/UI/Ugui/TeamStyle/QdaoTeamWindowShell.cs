using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.TeamStyle
{
    /// <summary>
    /// 全游统一的 team-ui-v2 风格模块化窗壳拼装底座（V2 1:1 同源精切版）：
    /// - 15px 极细青玉+香槟金三层宣纸外框（win_frame_9slice，9-slice 任意尺寸零变形）；
    /// - 极细双线切角香槟金卡片（win_card_9slice / win_card_selected_9slice，淘汰粗褐 HUD 卡）；
    /// - 同源金扣翠玉/宣纸圆角钮（win_btn_primary / win_btn_secondary，淘汰尖耳横幅钮）；
    /// - 独立破框饰件（顶中太极云纹匾、左上青玉卷耳垂珠流苏、右上圆玉关闭钮+垂珠流苏、贴角桃花、淡墨远山、细金祥云分隔线）；
    /// - 全套 644 KB 共打入 UI_Common_TeamStyle SpriteAtlas V2，全游 70 窗共用。
    /// </summary>
    public static class QdaoTeamWindowShell
    {
        public const string CommonRoot = "UI/Ugui/TeamStyleCommon/";
        public const string HudV5Root = "UI/Ugui/WorldHudV3/";

        // 与 01-wuxing-hub-preview.png / team-ui-v2.png 严格一致的宋画墨色体系
        public static readonly Color Ink = QdaoUguiTheme.Html("#1C2622");
        public static readonly Color MutedInk = QdaoUguiTheme.Html("#4E4A3E");
        public static readonly Color Ivory = QdaoUguiTheme.Html("#FAF4E2");
        public static readonly Color HairlineGold = new Color(0.83f, 0.75f, 0.56f, 0.85f);

        public sealed class MountedWindow
        {
            public RectTransform StageRoot;
            public RectTransform FrameRoot;
            public RectTransform ContentRoot;
            public TMP_Text TitleText;
            public Button CloseButton;
        }

        public static Sprite LoadCommon(string key) => QdaoUguiTheme.TryLoadSprite(CommonRoot + key);
        public static Sprite LoadHud(string key) => QdaoUguiTheme.TryLoadSprite(HudV5Root + key);

        /// <summary>
        /// 在 1920×1080 (scale=1.000) 画布节点下，按目标主体尺寸拼装一扇 1:1 原画级 team-ui-v2 窗口。
        /// 舞台外框自动预留顶匾/关闭钮/流苏/桃花破框安全区，窄屏由 QdaoMaster1to1Fit 整体等比缩放不裁切。
        /// </summary>
        public static MountedWindow CreateWindow(
            UnityEngine.Transform parent,
            string name,
            float bodyWidth,
            float bodyHeight,
            string title,
            Action onClose,
            bool showTassels = true,
            bool showBlossoms = true,
            bool showMountain = true)
        {
            const float padX = 56f;
            const float padTop = 86f;
            const float padBottom = 26f;
            float stageW = bodyWidth + padX * 2f;
            float stageH = bodyHeight + padTop + padBottom;

            var stage = QdaoUguiFactory.CreateCenteredRect(name + "Stage", parent, stageW, stageH);
            QdaoMaster1to1.AttachSafeFit(stage, stageW, stageH);

            // 1. 主体 9-slice 极细青玉+香槟金宣纸外框（15px 原画线宽）+ 1:1 平铺真宣纸纤维肌理层
            var frameRect = QdaoUguiFactory.CreateRect(name + "Frame", stage, padX, padTop, bodyWidth, bodyHeight);
            var frameSprite = LoadCommon("win_frame_9slice");
            var frameImg = frameRect.gameObject.AddComponent<Image>();
            frameImg.sprite = frameSprite;
            frameImg.type = frameSprite != null && frameSprite.border.sqrMagnitude > 0f
                ? Image.Type.Sliced : Image.Type.Simple;
            frameImg.color = frameSprite != null ? Color.white : QdaoUguiTheme.Html("#FCF8EF");
            frameImg.raycastTarget = true;
            AttachContactShadow(frameImg, -6f, 0.24f, jadeShadow: true);

            var grainSprite = LoadCommon("win_paper_grain_tile");
            if (grainSprite != null && bodyWidth > 40f && bodyHeight > 40f)
            {
                var grainImg = QdaoUguiFactory.CreateImage("PaperGrainOverlay", frameRect,
                    18f, 18f, bodyWidth - 36f, bodyHeight - 36f, grainSprite, raycastTarget: false);
                grainImg.type = Image.Type.Tiled;
                grainImg.color = Color.white;
            }

            // 1b. 内腔微沉暖宣分区底槽（形成「外框亮宣 → 微沉内腔 → 浮起白金卡片」三级原画明度层次，告别平纸贴平纸）
            var wellSprite = LoadCommon("win_card_9slice");
            if (wellSprite != null && bodyWidth > 180f && bodyHeight > 140f)
            {
                const float wellInsetX = 24f;
                const float wellInsetTop = 36f;
                const float wellInsetBot = 24f;
                var wellImg = QdaoUguiFactory.CreateImage("InnerChamberWell", frameRect,
                    wellInsetX, wellInsetTop, bodyWidth - wellInsetX * 2f, bodyHeight - wellInsetTop - wellInsetBot,
                    wellSprite, raycastTarget: false);
                wellImg.type = wellSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                wellImg.color = new Color(0.945f, 0.914f, 0.848f, 0.56f);
            }

            // 2. 底部淡墨远山装饰带（校准至原画 0.62 水墨浓度，烘托空间感且不压正文）
            if (showMountain)
            {
                var mtnSprite = LoadCommon("win_mountain_strip");
                if (mtnSprite != null)
                {
                    var mtn = QdaoUguiFactory.CreateImage("BottomMountain", frameRect,
                        24f, bodyHeight - 74f, Mathf.Max(120f, bodyWidth - 48f), 64f, mtnSprite, raycastTarget: false);
                    mtn.color = new Color(1f, 1f, 1f, 0.62f);
                }
            }

            // 3. 正文安全内容容器（坐标相对窗体左上角，置于远山之上、破框外饰之下）
            var contentRect = QdaoUguiFactory.CreateRect(name + "Content", frameRect, 0f, 0f, bodyWidth, bodyHeight);

            // 4. 破框外饰：左上青玉卷耳垂珠红流苏 + 右上关闭钮垂珠红流苏 + 底角精致贴边桃花
            if (showTassels)
            {
                var tlSprite = LoadCommon("win_corner_tl_tassel");
                if (tlSprite != null)
                {
                    var tlOrn = QdaoUguiFactory.CreateImage("CornerTlTassel", frameRect,
                        -24f, -9f, 103f, 236f, tlSprite, raycastTarget: false);
                    tlOrn.preserveAspect = true;
                }
                else
                {
                    var legacyTassel = LoadCommon("win_tassel");
                    if (legacyTassel != null)
                    {
                        var leftTassel = QdaoUguiFactory.CreateImage("TasselLeft", frameRect,
                            -18f, 44f, 38f, 152f, legacyTassel, raycastTarget: false);
                        leftTassel.preserveAspect = true;
                    }
                }

                var trTasselSprite = LoadCommon("win_close_tassel");
                if (trTasselSprite != null)
                {
                    var trTassel = QdaoUguiFactory.CreateImage("CloseTassel", frameRect,
                        bodyWidth - 20f, 35f, 62f, 142f, trTasselSprite, raycastTarget: false);
                    trTassel.preserveAspect = true;
                }
            }

            if (showBlossoms)
            {
                var blSprite = LoadCommon("win_blossom_bl");
                if (blSprite != null)
                {
                    var bl = QdaoUguiFactory.CreateImage("BlossomBL", frameRect,
                        -20f, bodyHeight - 187f, 157f, 192f, blSprite, raycastTarget: false);
                    bl.preserveAspect = true;
                }
                var brSprite = LoadCommon("win_blossom_br");
                if (brSprite != null)
                {
                    var br = QdaoUguiFactory.CreateImage("BlossomBR", frameRect,
                        bodyWidth - 151f, bodyHeight - 165f, 172f, 170f, brSprite, raycastTarget: false);
                    br.preserveAspect = true;
                }
            }

            // 5. 顶中青玉太极卷云标题匾（精准 735×136 比例，短流苏自然停在顶部卡片上方不遮挡）
            var plaqueSprite = LoadCommon("win_title_plaque");
            float plaqueW = Mathf.Min(735f, bodyWidth - 200f);
            float plaqueH = plaqueW * (136f / 735f);
            var plaqueImg = QdaoUguiFactory.CreateImage("TitlePlaque", frameRect,
                (bodyWidth - plaqueW) * 0.5f, -80f, plaqueW, plaqueH, plaqueSprite, raycastTarget: false);
            plaqueImg.preserveAspect = true;
            if (plaqueSprite == null) plaqueImg.color = QdaoUguiTheme.Html("#2E6650");
            AttachContactShadow(plaqueImg, -3.5f, 0.24f, jadeShadow: true);

            var titleText = QdaoUguiFactory.CreateText("TitleText", plaqueImg.rectTransform,
                plaqueW * 0.17f, plaqueH * 0.34f, plaqueW * 0.66f, plaqueH * 0.44f,
                title ?? string.Empty, 42f, Ivory, TextAlignmentOptions.Center);
            titleText.fontStyle = FontStyles.Normal;
            titleText.enableAutoSizing = true;
            titleText.fontSizeMin = 26f;
            titleText.fontSizeMax = 44f;
            titleText.raycastTarget = false;
            QdaoUguiTheme.ApplyTypography(titleText, QdaoUiTypographyRole.Title);

            // 6. 右上圆形翠玉关闭钮（独立可点击热区，与垂珠流苏自然衔接）
            var closeSprite = LoadCommon("win_close_btn");
            var closeBtn = QdaoUguiFactory.CreateArtButton("CloseButton", frameRect,
                bodyWidth - 76f, -61f, 108f, 112f, closeSprite, out var closeImg);
            closeImg.preserveAspect = true;
            AttachContactShadow(closeImg, -3f, 0.22f, jadeShadow: true);
            if (closeSprite == null)
            {
                closeImg.color = QdaoUguiTheme.Html("#2E6650");
                var fallbackX = QdaoUguiFactory.CreateText("CloseGlyph", closeBtn.transform,
                    0f, 0f, 108f, 112f, "✕", 36f, Ivory, TextAlignmentOptions.Center);
                fallbackX.raycastTarget = false;
            }
            ConfigureButtonFeedback(closeBtn);
            if (onClose != null) closeBtn.onClick.AddListener(() => onClose());

            return new MountedWindow
            {
                StageRoot = stage,
                FrameRoot = frameRect,
                ContentRoot = contentRect,
                TitleText = titleText,
                CloseButton = closeBtn
            };
        }

        public static Image CreateCard(UnityEngine.Transform parent, string name, float x, float y, float w, float h, bool highlighted = false)
        {
            var sprite = LoadCommon(highlighted ? "win_card_selected_9slice" : "win_card_9slice")
                ?? LoadHud(highlighted ? "quest_card_tracked" : "quest_card_normal");
            var img = QdaoUguiFactory.CreateImage(name, parent, x, y, w, h, sprite, raycastTarget: false);
            if (sprite != null)
            {
                img.type = sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                img.color = Color.white;
            }
            else
            {
                img.color = QdaoUguiTheme.Html(highlighted ? "#EFF6EA" : "#FCF8EF");
            }
            AttachContactShadow(img, -2.5f, highlighted ? 0.18f : 0.14f, jadeShadow: highlighted);
            return img;
        }

        public static Image CreateSectionHeader(UnityEngine.Transform parent, string name, float x, float y, float w, float h, string title)
        {
            var sprite = LoadCommon("win_section_header") ?? LoadHud("tab_selected");
            var img = QdaoUguiFactory.CreateImage(name, parent, x, y, w, h, sprite, raycastTarget: false);
            img.type = sprite != null && sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            img.color = sprite != null ? Color.white : QdaoUguiTheme.Html("#2E6650");
            AttachContactShadow(img, -2.5f, 0.20f, jadeShadow: true);
            var txt = QdaoUguiFactory.CreateText(name + "Title", img.rectTransform,
                w * 0.14f, 0f, w * 0.72f, h, title ?? string.Empty, 24f, Ivory, TextAlignmentOptions.Center);
            txt.fontStyle = FontStyles.Normal;
            txt.enableAutoSizing = true;
            txt.fontSizeMin = 17f;
            txt.fontSizeMax = 24f;
            txt.raycastTarget = false;
            QdaoUguiTheme.ApplyTypography(txt, QdaoUiTypographyRole.Primary);
            return img;
        }

        public static Button CreateButton(
            UnityEngine.Transform parent,
            string name,
            float x,
            float y,
            float w,
            float h,
            string label,
            Action onClick,
            bool primary = true,
            bool compact = true,
            float fontSize = 21f)
        {
            var sprite = LoadCommon(primary ? "win_btn_primary" : "win_btn_secondary")
                ?? LoadHud(primary
                    ? (compact ? "pill_btn_jade" : "action_card_primary")
                    : (compact ? "side_collapse_btn" : "action_card"));
            var btn = QdaoUguiFactory.CreateArtButton(name, parent, x, y, w, h, sprite, out var art);
            art.type = sprite != null && sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            art.color = sprite != null ? Color.white : (primary ? QdaoUguiTheme.Html("#2E6650") : QdaoUguiTheme.Html("#FAF4E6"));
            AttachContactShadow(art, -2.5f, primary ? 0.22f : 0.14f, jadeShadow: primary);
            ConfigureButtonFeedback(btn);
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            var txt = QdaoUguiFactory.CreateText(name + "Label", btn.transform,
                14f, 0f, Mathf.Max(16f, w - 28f), h, label ?? string.Empty, fontSize,
                primary ? Ivory : Ink, TextAlignmentOptions.Center);
            txt.fontStyle = FontStyles.Normal;
            txt.enableAutoSizing = true;
            txt.fontSizeMin = 14f;
            txt.fontSizeMax = fontSize;
            txt.raycastTarget = false;
            QdaoUguiTheme.ApplyTypography(txt, primary ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Body);
            return btn;
        }

        public static Image CreateSlot(UnityEngine.Transform parent, string name, float x, float y, float size, bool selected = false)
        {
            var sprite = LoadCommon(selected ? "win_slot_selected" : "win_slot_normal");
            var img = QdaoUguiFactory.CreateImage(name, parent, x, y, size, size, sprite, raycastTarget: false);
            img.type = sprite != null && sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            img.color = sprite != null ? Color.white : QdaoUguiTheme.Html("#F6EFE0");
            AttachContactShadow(img, -2f, selected ? 0.17f : 0.12f, jadeShadow: selected);
            return img;
        }

        /// <summary>
        /// 为卡片、匾额或按钮挂载零额外 GameObject、不打断 SpriteAtlas 合批的原画级柔和接触投影。
        /// </summary>
        public static Shadow AttachContactShadow(Graphic graphic, float offsetY = -2.5f, float alpha = 0.14f, bool jadeShadow = false)
        {
            if (graphic == null) return null;
            var shadow = graphic.GetComponent<Shadow>() ?? graphic.gameObject.AddComponent<Shadow>();
            shadow.effectColor = jadeShadow
                ? new Color(0.03f, 0.14f, 0.09f, alpha)
                : new Color(0.24f, 0.16f, 0.07f, alpha);
            shadow.effectDistance = new Vector2(0f, offsetY);
            shadow.useGraphicAlpha = true;
            return shadow;
        }

        public static void CreateCloudDivider(UnityEngine.Transform parent, string name, float x, float y, float width)
        {
            var root = QdaoUguiFactory.CreateRect(name, parent, x, y, width, 36f);
            var divSprite = LoadCommon("win_divider_cloud");
            if (divSprite != null)
            {
                var cloud = QdaoUguiFactory.CreateImage("CloudMotif", root,
                    0f, 0f, width, 36f, divSprite, raycastTarget: false);
                cloud.preserveAspect = false;
            }
            else
            {
                var line = QdaoUguiFactory.CreateImage("Line", root, 0f, 17f, width, 2f, null, false);
                line.color = HairlineGold;
            }
        }

        public static TMP_Text CreateInkText(
            UnityEngine.Transform parent,
            string name,
            float x,
            float y,
            float w,
            float h,
            string value,
            float fontSize,
            Color color,
            bool wrap = false,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft,
            QdaoUiTypographyRole role = QdaoUiTypographyRole.Body)
        {
            var txt = QdaoUguiFactory.CreateText(name, parent, x, y, w, h, value ?? string.Empty, fontSize, color, alignment);
            txt.fontStyle = FontStyles.Normal;
            if (wrap)
            {
                txt.textWrappingMode = TextWrappingModes.Normal;
                txt.overflowMode = TextOverflowModes.Ellipsis;
            }
            else
            {
                txt.textWrappingMode = TextWrappingModes.NoWrap;
                txt.overflowMode = TextOverflowModes.Ellipsis;
            }
            txt.raycastTarget = false;
            QdaoUguiTheme.ApplyTypography(txt, role);
            return txt;
        }

        public static void ConfigureButtonFeedback(Button button)
        {
            if (button == null) return;
            button.transition = Selectable.Transition.ColorTint;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.97f, 0.90f, 1f);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = new Color(0.86f, 0.92f, 0.87f, 1f);
            colors.disabledColor = new Color(0.75f, 0.75f, 0.75f, 0.80f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            Tweening.UiInteractiveFeedback.AttachButtonPress(button);
        }
    }
}
