using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>Jade, ivory and fine gold artwork shared by the three player windows.</summary>
    public static class GameplayUiArt
    {
        public const string Root = "UI/Ugui/GameplayV1/";
        private const string TeamRoot = "UI/Ugui/TeamStyleCommon/";
        /// <summary>挂机月卡 / 离线托管收获简报 / 队伍召集与阵型专属切片目录（缺图时各界面自动回退到现有功能底图）。</summary>
        public const string AfkPassTeamArtRoot = "UI/Ugui/AfkPassTeamV1/";
        public static readonly Color Ink = QdaoUguiTheme.Html("#1C2622");
        public static readonly Color Muted = QdaoUguiTheme.Html("#4E4A3E");
        public static readonly Color Cream = QdaoUguiTheme.Html("#FAF3E3");
        public static readonly Color Gold = QdaoUguiTheme.Html("#AA803E");

        public static Sprite Load(string key)
        {
            string teamKey = key switch
            {
                "main_frame" => "win_frame_9slice",
                "content_panel" or "pet_card_normal" => "win_card_9slice",
                "pet_card_selected" => "win_card_selected_9slice",
                "title_plate" => "win_title_plaque",
                "section_header" => "win_section_header",
                "button_primary" or "tab_selected" => "win_btn_primary",
                "button_secondary" or "button_disabled" or "tab_normal" => "win_btn_secondary",
                "close" => "win_close_btn",
                "close_tassel" or "tassel" => "win_close_tassel",
                "flower" => "win_blossom_br",
                "paper_tile" => "win_paper_grain_tile",
                _ => null
            };
            if (teamKey != null)
            {
                var teamSprite = QdaoUguiTheme.LoadSprite(TeamRoot + teamKey);
                if (teamSprite != null) return teamSprite;
            }
            return QdaoUguiTheme.RequireSprite(Root + key);
        }
        public static Sprite TryLoadAfkTeamArt(string key) => Resources.Load<Sprite>(AfkPassTeamArtRoot + key);

        public static void ApplyOptionalAfkTeamSprite(Image image, string key)
        {
            if (image == null) return;
            var sprite = TryLoadAfkTeamArt(key);
            if (sprite == null) return;
            image.sprite = sprite;
            image.type = sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            image.color = Color.white;
        }

        public static Image Art(UnityEngine.Transform parent, string key, float x, float y, float w, float h, bool aspect = false)
        {
            var image = QdaoUguiFactory.CreateImage(key, parent, x, y, w, h, Load(key));
            image.type = !aspect && image.sprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
            image.preserveAspect = aspect;
            image.pixelsPerUnitMultiplier = 1;
            return image;
        }

        public static TextMeshProUGUI Text(UnityEngine.Transform parent, string value, float x, float y, float w, float h,
            float size = 30, Color? color = null, bool wrap = false, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var label = QdaoUguiFactory.CreateText("Label", parent, x, y, w, h, value, size, color ?? Ink, alignment);
            label.richText = false; // Server names and descriptions are plain text, never TMP markup.
            label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            if (wrap) label.alignment = TextAlignmentOptions.TopLeft;
            QdaoUguiTheme.ApplyTypographyAuto(label);
            return label;
        }

        public static Button Button(UnityEngine.Transform parent, string label, float x, float y, float w, float h,
            Action click, bool primary = false, bool enabled = true, string key = null, float fontSize = 30)
        {
            key ??= primary ? "button_primary" : "button_secondary";
            var b = QdaoUguiFactory.CreateArtButton(label, parent, x, y, w, h, Load(key), out var image);
            image.type = image.sprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
            b.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            var colors = b.colors;
            colors.highlightedColor = new Color(1, .95f, .80f);
            colors.selectedColor = new Color(1, .94f, .77f);
            b.colors = colors;
            b.interactable = enabled;
            if (click != null) b.onClick.AddListener(() => click());
            Text(b.transform, label, 20, 0, w - 40, h, fontSize,
                primary || key == "tab_selected" || key == "pet_card_selected" ? Cream : Ink,
                alignment: TextAlignmentOptions.Center);
            return b;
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

        public static ulong MissionKey(PlayerMissionInfo mission) => ((ulong)mission.Scope << 32) | mission.MissionId;
        public static string MissionName(PlayerMissionInfo mission) =>
            string.IsNullOrWhiteSpace(mission.Name) ? UiText.Format(UiTextIds.UI_GAMEPLAY_0862,mission.MissionId) : UiText.ResolveServerText(mission.Name);
        public static string ActivityName(PlayerActivityInfo activity) =>
            string.IsNullOrWhiteSpace(activity.Name) ? UiText.Format(UiTextIds.UI_GAMEPLAY_0863,activity.ActivityId) : UiText.ResolveServerText(activity.Name);
        public static string ItemName(BagItemInfo item) =>
            string.IsNullOrWhiteSpace(item.Name) ? UiText.Format(UiTextIds.GAME_PLAYERFEATURES_0002,item.ConfigId) : UiText.ResolveServerText(item.Name);
        public static string MissionStatus(PlayerMissionStatus status) => (int)status switch
        {
            1 => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0121), 2 => UiText.Get(UiTextIds.UI_GAMEPLAY_0864), 3 => UiText.Get(UiTextIds.GAME_TOURNAMENT_0188), 4 => UiText.Get(UiTextIds.UI_GAMEPLAY_0865), _ => UiText.Get(UiTextIds.UI_GAMEPLAY_0866)
        };
        public static string ActivityStatus(PlayerActivityStatus status) => (int)status switch
        {
            1 => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0120), 2 => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0121), 3 => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0125), _ => UiText.Get(UiTextIds.UI_GAMEPLAY_0867)
        };

        // Icon paths are optional presentation metadata, scoped to game UI resources.
        public static void ItemIcon(UnityEngine.Transform parent, string key, float x, float y, float size)
        {
            Sprite icon = null;
            if (!string.IsNullOrWhiteSpace(key) && !key.Contains("..") && !key.Contains(":"))
                icon = Battle.BattleArtCatalog.LoadSprite(key.StartsWith("UI/") ? key : Root + key);
            if (icon == null) icon = Load("icon_scroll");
            var image = QdaoUguiFactory.CreateImage("ItemIcon", parent, x, y, size, size, icon);
            image.preserveAspect = true;
        }
    }
}
