using System;
using System.Collections.Generic;
using MmorpgClient.UI.Ugui.Attribute;
using MmorpgClient.UI.Ugui.TeamStyle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>
    /// 装备打造与典籍制书窗口的绘制底座（统一映射至 650 KB 公共 TeamStyleCommon V2 图集）：
    /// 窗口工作坐标 3966×1586 由 EquipmentUiFit 等比缩放到屏幕（1080p 下约 0.44×），
    /// 通过 TeamPpuMultiplier = 0.44f 反补偿九宫格线宽，使极细金玉边框在屏幕上精确呈现 1:1 原画 15px 锐利厚度。
    /// </summary>
    public static class EquipmentUiArt
    {
        public const float Width = 3966f;
        public const float Height = 1586f;
        public const string ResourceRoot = "UI/Ugui/Equipment20261117/";
        private const string TeamCommonRoot = "UI/Ugui/TeamStyleCommon/";
        private const float TeamPpuMultiplier = 0.44f;

        public static readonly Color Ink = QdaoTeamWindowShell.Ink;
        public static readonly Color Muted = QdaoTeamWindowShell.MutedInk;
        public static readonly Color Jade = QdaoUguiTheme.Html("#1E5A46");
        public static readonly Color Cream = QdaoTeamWindowShell.Ivory;
        public static readonly Color Danger = QdaoUguiTheme.Html("#A6362B");

        private static readonly Dictionary<string, Vector2> FixedControlSizes = new()
        {
            ["main-panel"] = new Vector2(345, 315),
            ["title-plaque"] = new Vector2(365, 170),
            ["detail-card"] = new Vector2(335, 305),
            ["comparison-card"] = new Vector2(375, 305),
            ["selection-dialog"] = new Vector2(345, 300),
            ["tab"] = new Vector2(330, 130),
            ["close-button"] = new Vector2(255, 300),
            ["equipment-slot"] = new Vector2(315, 300),
            ["empty-slot"] = new Vector2(320, 300),
            ["selected-frame"] = new Vector2(330, 300),
            ["radio-empty"] = new Vector2(210, 200),
            ["radio-selected"] = new Vector2(190, 200),
            ["checkmark"] = new Vector2(220, 190),
            ["quantity-minus"] = new Vector2(290, 190),
            ["quantity-plus"] = new Vector2(290, 190),
            ["scrollbar"] = new Vector2(120, 440),
            ["tooltip-bubble"] = new Vector2(515, 265),
            ["main-panel-nine"] = new Vector2(1774, 887),
            ["detail-card-nine"] = new Vector2(1774, 887),
        };

        private static string MapToTeamKey(string controlKey) => controlKey switch
        {
            "main-panel" or "main-panel-nine" => "win_frame_9slice",
            "detail-card" or "detail-card-nine" or "comparison-card" or "selection-dialog" or "tooltip-bubble" => "win_card_9slice",
            "title-plaque" => "win_title_plaque",
            "close-button" => "win_close_btn",
            "tab" or "secondary-button" => "win_btn_secondary",
            "primary-button" => "win_btn_primary",
            "equipment-slot" or "empty-slot" => "win_slot_normal",
            "selected-frame" => "win_slot_selected",
            _ => null,
        };

        public static TextMeshProUGUI Label(UnityEngine.Transform parent, string name, string text,
            float x, float y, float w, float h, float font = 44, bool wrap = false, Color? color = null)
        {
            var label = QdaoUguiFactory.CreateText(name, parent, x, y, w, h, text, font,
                color ?? Ink, wrap ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft);
            label.richText = false;
            label.enableAutoSizing = false;
            label.fontStyle = FontStyles.Normal;
            label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            QdaoUguiTheme.ApplyTypographyAuto(label);
            return label;
        }

        public static Image Panel(UnityEngine.Transform parent, string name, float x, float y,
            float w, float h, bool main = false)
        {
            string teamKey = main ? "win_frame_9slice" : "win_card_9slice";
            var teamSprite = QdaoUguiTheme.TryLoadSprite(TeamCommonRoot + teamKey);
            if (teamSprite != null)
            {
                var teamImg = Artwork(parent, name, teamSprite, x, y, w, h, Cream);
                teamImg.type = teamSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                teamImg.preserveAspect = false;
                teamImg.pixelsPerUnitMultiplier = TeamPpuMultiplier;
                QdaoTeamWindowShell.AttachContactShadow(teamImg, main ? -12f : -5.5f, main ? 0.24f : 0.14f, jadeShadow: main);
                if (main && w >= 1600f && h >= 900f)
                    CharacterAttributeVisuals.DecorateTeamWindow(teamImg.rectTransform, scale: 2.25f);
                return teamImg;
            }

            var sprite = Load(ResourceRoot + "Controls/" + (main ? "main-panel-nine" : "detail-card-nine"));
            if (w <= 380 || h <= 315)
            {
                Debug.LogError($"[EquipmentUi] Panel '{name}' is smaller than its fixed nine-slice borders: {w}x{h}");
                sprite = null;
            }
            var image = Artwork(parent, name, sprite, x, y, w, h, Cream);
            if (sprite != null) Slice(image);
            return image;
        }

        public static Image Control(UnityEngine.Transform parent, string key, float x, float y)
        {
            if (key == null || !FixedControlSizes.TryGetValue(key, out var size))
                throw new ArgumentException("Control requires a fixed-size equipment control key; horizontal bars are not allowed.", nameof(key));

            var legacySprite = QdaoUguiTheme.TryLoadSprite(ResourceRoot + "Controls/" + key);
            if (legacySprite != null) size = legacySprite.rect.size;

            string teamKey = MapToTeamKey(key);
            var teamSprite = teamKey != null ? QdaoUguiTheme.TryLoadSprite(TeamCommonRoot + teamKey) : null;
            if (teamSprite != null)
            {
                var tImg = Artwork(parent, key, teamSprite, x, y, size.x, size.y, Cream);
                if (teamSprite.border.sqrMagnitude > 0f)
                {
                    tImg.type = Image.Type.Sliced;
                    tImg.preserveAspect = false;
                    tImg.pixelsPerUnitMultiplier = TeamPpuMultiplier;
                }
                else
                {
                    tImg.type = Image.Type.Simple;
                    tImg.preserveAspect = true;
                }
                bool jadeShadow = key == "title-plaque" || key == "close-button" || key == "selected-frame" || key == "primary-button";
                QdaoTeamWindowShell.AttachContactShadow(tImg, -5.5f, jadeShadow ? 0.22f : 0.14f, jadeShadow);
                return tImg;
            }

            var sprite = legacySprite ?? Load(ResourceRoot + "Controls/" + key);
            var image = Artwork(parent, key, sprite, x, y, size.x, size.y, Cream);
            image.preserveAspect = true;
            return image;
        }

        public static Button Button(UnityEngine.Transform parent, string name, string text, float x, float y,
            float w, Action click, bool primary = false, bool enabled = true)
        {
            var key = primary ? "primary-button" : "secondary-button";
            string teamKey = primary ? "win_btn_primary" : "win_btn_secondary";
            var teamSprite = QdaoUguiTheme.TryLoadSprite(TeamCommonRoot + teamKey);
            float minWidth = primary ? 355f : 350f;
            float width = Mathf.Max(w, minWidth);

            Sprite sprite = teamSprite ?? Load(ResourceRoot + "Controls/" + key);
            var button = QdaoUguiFactory.CreateArtButton(name, parent, x, y, width, 140, sprite, out var image);
            if (teamSprite != null)
            {
                image.type = Image.Type.Sliced;
                image.preserveAspect = false;
                image.pixelsPerUnitMultiplier = TeamPpuMultiplier;
                QdaoTeamWindowShell.AttachContactShadow(image, -5.5f, primary ? 0.22f : 0.14f, jadeShadow: primary);
            }
            else if (sprite != null)
            {
                Slice(image);
            }
            else
            {
                image.color = primary ? Jade : Cream;
            }

            QdaoTeamWindowShell.ConfigureButtonFeedback(button);
            button.interactable = enabled;
            if (click != null) button.onClick.AddListener(() => click());
            var label = Label(button.transform, "Label", text, 52, 0, width - 104, 140,
                color: primary ? Cream : Ink);
            label.alignment = TextAlignmentOptions.Center;
            QdaoUguiTheme.ApplyTypography(label, primary ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            return button;
        }

        public static Image Icon(UnityEngine.Transform parent, BagItemInfo item, float x, float y, float size)
        {
            string key = EquipmentScreenModel.IconKey(item);
            if (string.IsNullOrWhiteSpace(key) && item != null && !string.IsNullOrWhiteSpace(item.IconKey))
                key = item.IconKey.StartsWith("UI/", StringComparison.Ordinal)
                    ? item.IconKey : GameplayUiArt.Root + item.IconKey;
            if (string.IsNullOrWhiteSpace(key)) key = GameplayUiArt.Root + "icon_scroll";
            var image = Artwork(parent, "ItemIcon", Load(key), x, y, size, size, Cream);
            image.preserveAspect = true;
            if (item != null && SeasonEconomyUiArt.IsMaxEnhanced(item.EnhanceLevel, item.EnhanceMaxLevel))
            {
                var haloSprite = SeasonEconomyUiArt.LoadIcon(SeasonEconomyUiArt.Plus11SlotHaloIconKey);
                if (haloSprite != null)
                {
                    var halo = QdaoUguiFactory.CreateImage("Plus11SlotHalo", parent, x, y, size, size, haloSprite, false);
                    halo.preserveAspect = true;
                }
            }
            return image;
        }

        public static RectTransform Scroll(UnityEngine.Transform parent, string name,
            float x, float y, float w, float h, float contentHeight)
        {
            var viewport = QdaoUguiFactory.CreateRect(name, parent, x, y, w, h);
            var hit = viewport.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0.001f);
            hit.raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = QdaoUguiFactory.CreateRect("Content", viewport, 0, 0, w, Mathf.Max(h, contentHeight));
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = false;
            scroll.scrollSensitivity = 80;
            scroll.verticalNormalizedPosition = 1;
            return content;
        }

        public static VirtualDynamicList VirtualScroll(UnityEngine.Transform parent, string name,
            float x, float y, float w, float h, int count, float rowStride, Action<RectTransform, int> buildRow)
        {
            var content = Scroll(parent, name, x, y, w, h, Math.Max(h, count * rowStride));
            var scroll = content.parent.GetComponent<ScrollRect>();
            var list = new VirtualDynamicList(scroll, content);
            list.SetFixed(count, rowStride, 0f, 0f, 0f, w, h, buildRow);
            return list;
        }

        public static void Clear(UnityEngine.Transform parent) => GameplayUiArt.Clear(parent);

        private static Image Artwork(UnityEngine.Transform parent, string name, Sprite sprite,
            float x, float y, float w, float h, Color fallback)
        {
            var image = QdaoUguiFactory.CreateImage(name, parent, x, y, w, h, sprite);
            image.color = sprite != null ? Color.white : fallback;
            return image;
        }

        private static void Slice(Image image)
        {
            image.type = Image.Type.Sliced;
            image.preserveAspect = false;
            var canvas = image.GetComponentInParent<Canvas>();
            image.pixelsPerUnitMultiplier = canvas != null && image.sprite.pixelsPerUnit > 0
                ? canvas.referencePixelsPerUnit / image.sprite.pixelsPerUnit : 1;
        }

        private static Sprite Load(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || !key.StartsWith("UI/", StringComparison.Ordinal) ||
                key.Contains("..") || key.Contains(":") || key.Contains("\\") ||
                key.IndexOf("/screens/", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Debug.LogError("[EquipmentUi] Missing or invalid runtime sprite key; using a plain color fallback.");
                return null;
            }
            var sprite = Resources.Load<Sprite>(key);
            if (sprite == null)
                Debug.LogError($"[EquipmentUi] Missing sprite: Resources/{key}; using a plain color fallback.");
            return sprite;
        }
    }
}
