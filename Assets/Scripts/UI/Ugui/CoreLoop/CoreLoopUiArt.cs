using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.CoreLoop
{
    /// <summary>核心玩法页面共用的玉青、米白、暖金 uGUI 绘制工具。固定装饰优先取已导入的手绘切片。</summary>
    internal static class CoreLoopUiArt
    {
        private const string ResourcePrefix = "UI/Ugui/CoreLoopV1/";
        private const string V2ResourcePrefix = "UI/Ugui/CoreLoopV2/";
        private static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, Sprite> V2Sprites = new Dictionary<string, Sprite>();

        internal static readonly Color Ink = QdaoUguiTheme.Html("#1C2622");
        internal static readonly Color Muted = QdaoUguiTheme.Html("#4E4A3E");
        internal static readonly Color Jade = QdaoUguiTheme.Html("#285D4D");
        internal static readonly Color DeepJade = QdaoUguiTheme.Html("#1C3B30");
        internal static readonly Color Ivory = QdaoUguiTheme.Html("#FAF4E2");
        internal static readonly Color Gold = QdaoUguiTheme.Html("#BD914B");
        internal static readonly Color Warning = QdaoUguiTheme.Html("#98601E");

        internal static Sprite Load(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (Sprites.TryGetValue(key, out var cached)) return cached;
            // 主参考组队界面的宽形切片已有 Unity 九宫格边距；新作固定比例原图仍原样展示。
            string path = key switch
            {
                "frame" => "UI/Ugui/TeamV2/main_frame",
                "wide-card" => "UI/Ugui/TeamV2/application_card",
                "wide-strip" => "UI/Ugui/TeamV2/member_row",
                "wide-primary" => "UI/Ugui/TeamV2/button_primary",
                "wide-secondary" => "UI/Ugui/TeamV2/button_secondary",
                "close" => "UI/Ugui/TeamV2/close",
                _ => ResourcePrefix + key,
            };
            var sprite = Resources.Load<Sprite>(path);
            Sprites.Add(key, sprite);
            return sprite;
        }

        internal static Sprite LoadV2(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (V2Sprites.TryGetValue(key, out var cached)) return cached;

            var sprite = Resources.Load<Sprite>(V2ResourcePrefix + key);
            V2Sprites.Add(key, sprite);
            return sprite;
        }

        internal static RectTransform Rect(string name, UnityEngine.Transform parent, float x, float y, float width, float height) =>
            QdaoUguiFactory.CreateRect(name, parent, x, y, width, height);

        internal static Image Image(string name, UnityEngine.Transform parent, float x, float y, float width, float height,
            string spriteKey, Color fallback, bool raycast = false)
        {
            if (spriteKey == "hud-strip")
            {
                var paperStrip = QdaoWindowShellV3.LoadPaperCard();
                if (paperStrip != null)
                {
                    var stripImg = QdaoUguiFactory.CreateImage(name, parent, x, y, width, height, paperStrip, raycast);
                    stripImg.type = paperStrip.border.sqrMagnitude > 0f ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                    stripImg.color = Color.white;
                    return stripImg;
                }
            }
            var sprite = FittingSprite(spriteKey, width, height);
            bool sliced = false;
            if (sprite == null && (spriteKey == "card" || spriteKey == "hud-strip"))
            {
                sprite = QdaoWindowShellV3.LoadPaperCard() ?? Load(spriteKey == "card" ? "wide-card" : "wide-strip");
                sliced = sprite != null && sprite.border.sqrMagnitude > 0f;
            }
            var image = QdaoUguiFactory.CreateImage(name, parent, x, y, width, height,
                sprite, raycast);
            image.color = image.sprite == null ? fallback : Color.white;
            image.type = sliced ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            return image;
        }

        internal static TMP_Text Text(string name, UnityEngine.Transform parent, float x, float y, float width, float height,
            string value, float fontSize, Color color, bool bold = false, bool wrap = false,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var label = QdaoUguiFactory.CreateText(name, parent, x, y, width, height, value, fontSize, color, alignment);
            label.fontStyle = FontStyles.Normal;
            if (wrap)
            {
                label.textWrappingMode = TextWrappingModes.Normal;
                label.overflowMode = TextOverflowModes.Truncate;
            }
            QdaoUguiTheme.ApplyTypography(label, bold ? QdaoUiTypographyRole.Heading : QdaoUiTypographyRole.Body);
            return label;
        }

        internal static Button Button(string name, UnityEngine.Transform parent, float x, float y, float width, float height,
            string label, Action onClick, bool enabled = true, bool primary = true, float fontSize = 27f,
            string controlSpriteKey = null)
        {
            bool effectivePrimary = controlSpriteKey == "tab_active" || (string.IsNullOrEmpty(controlSpriteKey) ? primary : controlSpriteKey != "tab_normal" && controlSpriteKey != "btn_secondary_paper");
            var teamSprite = QdaoUguiTheme.TryLoadSprite(effectivePrimary
                ? "UI/Ugui/TeamStyleCommon/win_btn_primary"
                : "UI/Ugui/TeamStyleCommon/win_btn_secondary");
            if (teamSprite != null)
            {
                var teamBtn = QdaoUguiFactory.CreateArtButton(name, parent, x, y, width, height, teamSprite, out var teamArt);
                teamArt.type = teamSprite.border.sqrMagnitude > 0f ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                teamArt.color = Color.white;
                TeamStyle.QdaoTeamWindowShell.ConfigureButtonFeedback(teamBtn);
                teamBtn.interactable = enabled;
                if (onClick != null) teamBtn.onClick.AddListener(() => onClick());
                float tPadX = Mathf.Min(20f, width * 0.12f);
                var teamTxt = QdaoUguiFactory.CreateText(name + "Label", teamBtn.transform,
                    tPadX, 0f, Mathf.Max(16f, width - tPadX * 2f), height, label ?? string.Empty,
                    fontSize, effectivePrimary ? Ivory : Ink, TextAlignmentOptions.Center);
                teamTxt.fontStyle = FontStyles.Normal;
                teamTxt.enableAutoSizing = true;
                teamTxt.fontSizeMin = Mathf.Max(13f, fontSize - 9f);
                teamTxt.fontSizeMax = fontSize;
                teamTxt.raycastTarget = false;
                QdaoUguiTheme.ApplyTypography(teamTxt, effectivePrimary ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Body);
                return teamBtn;
            }

            Image art;
            string seasonKey = !string.IsNullOrEmpty(controlSpriteKey)
                ? controlSpriteKey
                : (primary ? "btn_primary_jade" : "btn_secondary_paper");
            var sprite = SeasonEconomyUiArt.LoadControl(seasonKey);
            bool isSeasonControl = sprite != null;
            bool sliced = false;
            if (!isSeasonControl)
            {
                sprite = FittingSprite(primary ? "button-primary" : "button-secondary", width, height);
                if (sprite == null)
                {
                    sprite = Load(primary ? "wide-primary" : "wide-secondary");
                    sliced = sprite != null;
                }
            }
            var button = QdaoUguiFactory.CreateArtButton(name, parent, x, y, width, height,
                sprite, out art);
            if (isSeasonControl)
            {
                SeasonEconomyUiArt.ApplyHorizontalSlice(art, sprite, height);
            }
            else
            {
                art.color = art.sprite == null ? (primary ? Jade : Ivory) : Color.white;
                if (sliced) art.type = UnityEngine.UI.Image.Type.Sliced;
            }
            button.interactable = enabled;
            if (onClick != null) button.onClick.AddListener(() => onClick());
            Color textColor = isSeasonControl && seasonKey == "btn_primary_gold"
                ? SeasonEconomyUiArt.GoldButtonInk
                : isSeasonControl && seasonKey == "tab_active"
                    ? Ivory
                    : isSeasonControl && (seasonKey == "tab_normal" || seasonKey == "btn_secondary_paper")
                        ? Ink
                        : (primary ? Ivory : Ink);
            float padX = isSeasonControl ? Mathf.Min(24f, width * 0.14f) : 8f;
            var text = Text(name + "Label", button.transform, padX, 0, width - padX * 2f, height,
                label, fontSize, textColor, true, false, TextAlignmentOptions.Center);
            text.enableAutoSizing = true;
            text.fontSizeMin = Mathf.Max(15, fontSize - 9);
            text.fontSizeMax = fontSize;
            return button;
        }

        internal static void Clear(UnityEngine.Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; --i)
            {
                var child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                if (Application.isPlaying) UnityEngine.Object.Destroy(child);
                else UnityEngine.Object.DestroyImmediate(child);
            }
        }

        internal static void Frame(UnityEngine.Transform parent, string title, Action close)
        {
            // 若父容器挂在 1920×1080 Master 画布下，自动转为 2560×1080 安全等比舞台（可见宽 2300 覆盖右上关闭钮/流苏/桃花防裁切）。
            if (parent is RectTransform rt && rt.anchorMin == Vector2.zero && rt.anchorMax == Vector2.one)
            {
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(2560f, 1080f);
                QdaoMaster1to1.AttachSafeFit(rt, 2560f, 1080f, visibleW: 2300f, visibleH: 1060f);
            }

            // 优先使用 TeamStyleCommon 9-slice 极细金玉宣纸窗壳（由 QdaoWindowShellV3 统一拼装）。
            var mounted = QdaoWindowShellV3.MountByHeight(
                parent, QdaoWindowShellKind.CoreWide, 64f, 18f, 1044f,
                title, close, shellObjectName: "Frame", titleObjectName: "Title", closeButtonName: "Close",
                titleFontMax: 40f, titleFontMin: 22f, createCloseButton: true, raycastShell: true);
            if (mounted.Mounted)
                return;

            var seasonFrame = SeasonEconomyUiArt.LoadControl(SeasonEconomyUiArt.SeasonFrame9SliceControlKey);
            if (seasonFrame != null)
                SeasonEconomyUiArt.CreateSlicedOrSimple(parent, "Frame", 180f, 58f, 2200f, 972f, seasonFrame, Ivory, raycast: true);
            else
                Image("Frame", parent, 190, 95, 2180, 923, "frame", Ivory, true);

            var seasonPlaque = SeasonEconomyUiArt.LoadControl(SeasonEconomyUiArt.SeasonTitlePlaqueControlKey);
            if (seasonPlaque != null)
            {
                var plaque = QdaoUguiFactory.CreateImage("TitlePlaque", parent, 992f, 66f, 576f, 198f, seasonPlaque, false);
                plaque.preserveAspect = true;
                var titleLabel = Text("Title", parent, 1100f, 142f, 360f, 50f, title, 36f, Ivory, true, false, TextAlignmentOptions.Center);
                titleLabel.enableAutoSizing = true;
                titleLabel.fontSizeMin = 24f;
                titleLabel.fontSizeMax = 38f;
            }
            else
            {
                Image("TitlePlaque", parent, 1061, 132, 437, 152, "title-plaque", DeepJade);
                Text("Title", parent, 1093, 164, 373, 78, title, 43, Ivory, true, false, TextAlignmentOptions.Center);
            }

            var closeButton = QdaoUguiFactory.CreateArtButton("Close", parent, 2090, 168, 74, 74,
                Load("close"), out _);
            if (close != null) closeButton.onClick.AddListener(() => close());
        }

        internal static void Card(UnityEngine.Transform parent, string name, float x, float y, float width, float height,
            bool selected = false)
        {
            var teamCard = QdaoUguiTheme.TryLoadSprite(selected
                ? "UI/Ugui/TeamStyleCommon/win_card_selected_9slice"
                : "UI/Ugui/TeamStyleCommon/win_card_9slice");
            if (teamCard != null)
            {
                var cardImg = QdaoUguiFactory.CreateImage(name, parent, x, y, width, height, teamCard, false);
                cardImg.type = teamCard.border.sqrMagnitude > 0f ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                cardImg.color = Color.white;
                return;
            }
            var image = Image(name, parent, x, y, width, height, "card", Ivory);
            if (image.sprite == null)
            {
                var paperCard = QdaoWindowShellV3.LoadPaperCard();
                if (paperCard != null)
                {
                    image.sprite = paperCard;
                    image.type = paperCard.border.sqrMagnitude > 0f ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                    image.color = selected ? QdaoUguiTheme.Html("#EAF3E4") : Color.white;
                }
                else
                {
                    if (selected) image.color = QdaoUguiTheme.Html("#DFEEDA");
                    Image(name + "GoldTop", parent, x, y, width, 3, null, Gold);
                    Image(name + "GoldBottom", parent, x, y + height - 3, width, 3, null, Gold);
                    Image(name + "GoldLeft", parent, x, y, 3, height, null, Gold);
                    Image(name + "GoldRight", parent, x + width - 3, y, 3, height, null, Gold);
                }
            }
            if (selected)
                Image(name + "Accent", parent, x, y, width, 7, null, Gold);
        }

        internal static void Badge(UnityEngine.Transform parent, string name, float x, float y, float width, string value,
            Color color)
        {
            QdaoWindowShellV3.CreatePaperCard(parent, name + "Plate", x, y, width, 42,
                new Color(0.89f, 0.86f, 0.72f, 0.8f));
            // 太极徽章为 120×120；在长标签内单独等比放置，避免整图拉成横条。
            Image(name + "Icon", parent, x + 2, y + 1, 40, 40, "badge", Color.clear);
            Text(name, parent, x + 48, y + 3, width - 54, 36, value, 21, color, true,
                false, TextAlignmentOptions.Center);
        }

        private static Sprite FittingSprite(string key, float width, float height)
        {
            var sprite = Load(key);
            if (sprite == null || width <= 0 || height <= 0) return null;
            float sourceAspect = sprite.rect.width / sprite.rect.height;
            float targetAspect = width / height;
            return Mathf.Abs(sourceAspect / targetAspect - 1f) <= 0.12f ? sprite : null;
        }
    }
}
