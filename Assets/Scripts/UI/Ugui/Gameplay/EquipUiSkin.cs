using System;
using MmorpgClient.UI.Ugui.TeamStyle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>Text-free GPT Image artwork; all names, values and interactions stay native uGUI.</summary>
    public static class EquipUiSkin
    {
        public const string ResourceRoot = "UI/Ugui/EquipmentV1/";
        // The painted card has a jade heading and an ivory body. Keep rarity hues readable on paper.
        public static readonly Color Paper = QdaoUguiTheme.Html("#FCF8EF");
        public static readonly Color Ink = QdaoTeamWindowShell.Ink;
        public static readonly Color Muted = QdaoTeamWindowShell.MutedInk;
        public static readonly Color Jade = QdaoUguiTheme.Html("#1E5A46");
        public static readonly Color HeaderText = QdaoTeamWindowShell.Ivory;
        public static readonly Color HeaderMuted = QdaoUguiTheme.Html("#E4DFC0");
        public static readonly Color Blue = QdaoUguiTheme.Html("#245A92");
        public static readonly Color Pink = QdaoUguiTheme.Html("#92346C");
        public static readonly Color Gold = QdaoUguiTheme.Html("#806011");
        public static readonly Color Green = QdaoUguiTheme.Html("#286246");
        public static readonly Color Unmet = QdaoUguiTheme.Html("#A6362B");
        public static Sprite Load(string key)
        {
            string teamKey = key switch
            {
                "window_frame" or "frame" or "panel_frame" => "win_frame_9slice",
                "title_plate" or "title_plaque" => "win_title_plaque",
                "close" or "close_button" => "win_close_btn",
                "card" or "detail_card" or "panel" or "paper_card" => "win_card_9slice",
                "card_selected" => "win_card_selected_9slice",
                "slot" or "item_slot" or "empty_slot" => "win_slot_normal",
                "slot_selected" => "win_slot_selected",
                "button_primary" => "win_btn_primary",
                "button_secondary" => "win_btn_secondary",
                "section_plate" => "win_section_header",
                _ => null,
            };
            if (teamKey != null)
            {
                var shared = QdaoTeamWindowShell.LoadCommon(teamKey);
                if (shared != null) return shared;
            }
            return Resources.Load<Sprite>(ResourceRoot + key);
        }

        // Existing isolated fixtures use the previous dark-card palette. Normalize those known
        // colors at the presentation boundary; custom caller colors are otherwise preserved.
        public static Color PaperInk(Color color)
        {
            if (color == QdaoUguiTheme.Html("#FFF3D6")) return Ink;
            if (color == QdaoUguiTheme.Html("#5AA7FF")) return Blue;
            if (color == QdaoUguiTheme.Html("#FF7AD9")) return Pink;
            if (color == QdaoUguiTheme.Html("#FFD84A")) return Gold;
            if (color == QdaoUguiTheme.Html("#52D96A")) return Green;
            return color;
        }

        public static bool Apply(Image image, string key, Color fallback)
        {
            var sprite = Load(key);
            image.sprite = sprite;
            image.color = sprite != null ? Color.white : fallback;
            image.type = sprite != null && sprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
            image.preserveAspect = sprite != null && sprite.border.sqrMagnitude == 0;
            image.pixelsPerUnitMultiplier = 1;
            return sprite != null;
        }

        public static Image Art(UnityEngine.Transform parent, string key, float x, float y, float w, float h,
            Color fallback, bool raycast = false)
        {
            var image = QdaoUguiFactory.CreateImage(key, parent, x, y, w, h, null, raycast);
            Apply(image, key, fallback);
            return image;
        }

        public static Button Button(UnityEngine.Transform parent, string name, string label,
            float x, float y, float w, float h, Action click, bool primary = false, bool enabled = true,
            float fontSize = 30, string artKey = null)
        {
            var button = QdaoUguiFactory.CreateArtButton(name, parent, x, y, w, h, null, out var plate);
            Apply(plate, artKey ?? (primary ? "button_primary" : "button_secondary"),
                primary ? Jade : Paper);
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            var colors = button.colors;
            colors.highlightedColor = new Color(1f, .94f, .75f);
            colors.selectedColor = new Color(1f, .85f, .48f);
            colors.pressedColor = new Color(.78f, .87f, .76f);
            colors.disabledColor = new Color(.67f, .67f, .62f, .65f);
            colors.fadeDuration = .10f;
            button.colors = colors;
            button.interactable = enabled;
            if (click != null) button.onClick.AddListener(() => click());
            GameplayUiArt.Text(button.transform, label, 12, 0, w - 24, h, fontSize,
                primary ? HeaderText : Ink,
                alignment: TextAlignmentOptions.Center);
            return button;
        }
    }
}
