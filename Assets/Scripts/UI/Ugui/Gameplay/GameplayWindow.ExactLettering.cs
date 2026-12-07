using System;
using MmorpgClient.Localization;
using TMPro;
using UnityEngine;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    public sealed partial class GameplayWindow
    {
        /// <summary>
        /// 按稳定 UiTextIds 常量解析原图题字切图；非中文语种直接返回 false，自动退回 TMP 文本渲染。
        /// </summary>
        public static bool TryResolveOriginalLettering(
            uint textId, string languageCode, out string key, out float sourceWidth, out float sourceHeight)
        {
            key = null;
            sourceWidth = 0f;
            sourceHeight = 0f;
            if (textId == UiTextIds.None || !string.Equals(languageCode, UiLanguageCatalog.ZhCn, StringComparison.OrdinalIgnoreCase))
                return false;

            switch (textId)
            {
                case UiTextIds.UI_BATTLE_0091: key = "exact-fixed-0"; sourceWidth = 91; sourceHeight = 43; return true;
                case UiTextIds.UI_ATTRIBUTE_0064: key = "exact-fixed-1"; sourceWidth = 84; sourceHeight = 41; return true;
                case UiTextIds.UI_GAMEPLAY_0971: key = "exact-fixed-2"; sourceWidth = 88; sourceHeight = 42; return true;
                case UiTextIds.UI_GAMEPLAY_0972: key = "exact-fixed-3"; sourceWidth = 84; sourceHeight = 42; return true;
                case UiTextIds.UI_GAMEPLAY_0974: key = "exact-fixed-4"; sourceWidth = 64; sourceHeight = 30; return true;
                case UiTextIds.UI_GAMEPLAY_0991: key = "exact-fixed-5"; sourceWidth = 64; sourceHeight = 42; return true;
                case UiTextIds.UI_GAMEPLAY_0998: key = "exact-fixed-6"; sourceWidth = 137; sourceHeight = 42; return true;
                case UiTextIds.UI_GAMEPLAY_0999: key = "exact-fixed-7"; sourceWidth = 138; sourceHeight = 42; return true;
                case UiTextIds.UI_GAMEPLAY_1021: key = "exact-fixed-8"; sourceWidth = 118; sourceHeight = 38; return true;
                case UiTextIds.UI_GAMEPLAY_1022: key = "exact-fixed-9"; sourceWidth = 145; sourceHeight = 41; return true;
                case UiTextIds.UI_GAMEPLAY_1024: key = "exact-fixed-10"; sourceWidth = 164; sourceHeight = 47; return true;
                case UiTextIds.UI_GAMEPLAY_1010: key = "exact-fixed-11"; sourceWidth = 137; sourceHeight = 41; return true;
                case UiTextIds.UI_GAMEPLAY_1014: key = "exact-fixed-12"; sourceWidth = 138; sourceHeight = 34; return true;
                case UiTextIds.UI_GAMEPLAY_0891: key = "exact-fixed-13"; sourceWidth = 137; sourceHeight = 43; return true;
                case UiTextIds.UI_GAMEPLAY_0892: key = "exact-fixed-14"; sourceWidth = 140; sourceHeight = 43; return true;
                case UiTextIds.UI_GAMEPLAY_0893: key = "exact-fixed-15"; sourceWidth = 140; sourceHeight = 43; return true;
                case UiTextIds.UI_GAMEPLAY_0894: key = "exact-fixed-16"; sourceWidth = 140; sourceHeight = 45; return true;
                case UiTextIds.UI_GAMEPLAY_0949: key = "exact-fixed-17"; sourceWidth = 124; sourceHeight = 40; return true;
                case UiTextIds.UI_GAMEPLAY_0913: key = "exact-fixed-18"; sourceWidth = 138; sourceHeight = 43; return true;
                default: return false;
            }
        }

        private static void ApplyOriginalLettering(
            UnityEngine.Transform parent, TMP_Text semantic, uint textId,
            float x, float y, float w, float h, float font, Color color, TextAlignmentOptions alignment)
        {
            if (!TryResolveOriginalLettering(textId, UiText.CurrentLanguage, out string key, out float sourceWidth, out float sourceHeight))
                return;
            float scale = Mathf.Min(font / 34f, Mathf.Min((w - 6) / sourceWidth, (h - 4) / sourceHeight));
            float left = alignment == TextAlignmentOptions.Center ? x + (w - sourceWidth * scale) / 2 : x;
            var art = QdaoUguiFactory.CreateImage("OriginalLettering_" + key, parent, left, y + (h - sourceHeight * scale) / 2, sourceWidth * scale, sourceHeight * scale, NativeSprite(key));
            art.color = color;
            art.raycastTarget = false;
            semantic.enabled = false;
        }
    }
}
