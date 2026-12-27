using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.Guild
{
    /// <summary>帮会设计包的独立皮肤与原生文字，不改变其他窗口的共享美术。</summary>
    internal static class GuildUiArt
    {
        public const string Root = "UI/Ugui/GuildV2/";
        private const string TeamCommonRoot = "UI/Ugui/TeamStyleCommon/";
        public static readonly Color Ink = QdaoUguiTheme.Html("#1C2622");
        public static readonly Color Muted = QdaoUguiTheme.Html("#4E4A3E");
        public static readonly Color Cream = QdaoUguiTheme.Html("#FAF3E3");
        public static readonly Color Gold = QdaoUguiTheme.Html("#AA803E");
        public static readonly Color Jade = QdaoUguiTheme.Html("#2E6650");
        public static readonly Color Rule = new Color(.66f, .56f, .36f, .42f);

        public const string FidelityRoot = "UI/Ugui/GuildFidelity20261016/";
        public static Sprite Load(string key)
        {
            string teamKey = key switch
            {
                "guild_empty_shell" or "window_frame" => "win_frame_9slice",
                "stat_field" or "guild_announcement" or "guild_row_normal" or "content_panel" => "win_card_9slice",
                "guild_row_self" => "win_card_selected_9slice",
                "button_primary" or "guild_button_primary" or "guild_tab_selected" => "win_btn_primary",
                "button_secondary" or "guild_button_secondary" or "guild_tab_normal" => "win_btn_secondary",
                "title_plate" => "win_title_plaque",
                "guild_close" or "close_button" => "win_close_btn",
                "close_tassel" => "win_close_tassel",
                _ => null
            };
            if (teamKey != null)
            {
                var ts = QdaoUguiTheme.LoadSprite(TeamCommonRoot + teamKey);
                if (ts != null) return ts;
            }
            string alias = key switch {
                "button_primary" => "guild_button_primary", "button_secondary" => "guild_button_secondary",
                "stat_field" => "guild_announcement", "crest" => "guild_crest", _ => key };
            return Resources.Load<Sprite>(FidelityRoot + alias) ?? QdaoUguiTheme.RequireSprite(Root + key);
        }
        public static TextMeshProUGUI FidelityLabel(UnityEngine.Transform parent, string name, string value,
            float x, float y, float w, float h, float size, Color color, bool wrap = false,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
        {
            var text = QdaoUguiFactory.CreateText(name, parent, x, y, w, h, value, size, color, align);
            text.richText = false;
            text.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            if (wrap) text.alignment = TextAlignmentOptions.TopLeft;
            QdaoUguiTheme.ApplyTypographyAuto(text);
            return text;
        }

        public static Image Art(UnityEngine.Transform parent, string key, float x, float y, float w, float h, bool aspect = false)
        {
            var image = QdaoUguiFactory.CreateImage(key, parent, x, y, w, h, Load(key));
            image.type = !aspect && image.sprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
            image.preserveAspect = aspect;
            return image;
        }

        public static Image Line(UnityEngine.Transform parent, string name, float x, float y, float w, float h = 1.5f)
        {
            var image = QdaoUguiFactory.CreateImage(name, parent, x, y, w, h, null);
            image.color = Rule;
            return image;
        }

        public static TextMeshProUGUI Text(UnityEngine.Transform parent, string value, float x, float y, float w, float h,
            float size = 30, Color? color = null, bool wrap = false, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            // Keep supporting copy readable when the 2560-wide canvas scales to 1280.
            size = Mathf.Max(30, size);
            var label = QdaoUguiFactory.CreateText("Label", parent, x, y, w, h, value, size, color ?? Ink, alignment);
            label.richText = false;
            label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            if (wrap) label.alignment = TextAlignmentOptions.TopLeft;
            QdaoUguiTheme.ApplyTypographyAuto(label);
            return label;
        }

        public static TextMeshProUGUI Heading(UnityEngine.Transform parent, string value, float x, float y, float w, float h,
            float size = 42, Color? color = null, bool wrap = false, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var label = Text(parent, value, x, y, w, h, size, color, wrap, alignment);
            QdaoUguiTheme.ApplyEmphasisTypography(label, true);
            return label;
        }

        public static Button Button(UnityEngine.Transform parent, string label, float x, float y, float w, float h,
            Action click, bool primary = false, bool enabled = true, string key = null, float fontSize = 30)
        {
            key ??= primary ? "button_primary" : "button_secondary";
            var button = QdaoUguiFactory.CreateArtButton(label, parent, x, y, w, h, Load(key), out var image);
            image.type = image.sprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
            image.preserveAspect = key == "close_button";
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            var colors = button.colors;
            colors.highlightedColor = new Color(1, .95f, .80f);
            colors.selectedColor = new Color(1, .94f, .77f);
            colors.disabledColor = primary ? new Color(0.82f, 0.88f, 0.84f, 0.88f) : new Color(0.88f, 0.87f, 0.84f, 0.80f);
            button.colors = colors;
            button.interactable = enabled;
            if (click != null) button.onClick.AddListener(() => click());
            var caption = FidelityLabel(button.transform, "ButtonCaption", label, 18, 0, w - 36, h, fontSize,
                primary ? Cream : QdaoUguiTheme.GuildRichInk, align: TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypography(caption, primary ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            return button;
        }

        public static void Clear(UnityEngine.Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; --i)
            {
                var child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                if (Application.isPlaying) UnityEngine.Object.Destroy(child);
                else UnityEngine.Object.DestroyImmediate(child);
            }
        }
    }
}
