using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.TeamStyle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.Attribute
{
    /// <summary>
    /// 角色属性、灵宠属性与角色技能共用的 TeamStyleCommon V2 模块化外观桥接层：
    /// 将旧 AttributesPaintedV2 惨白平框统一映射至 15px 极细青玉金框 + 极细双线切角金卡 + 金扣翠玉/宣纸钮，
    /// 并保持原有控件层级与尺寸契约 100% 兼容。
    /// </summary>
    internal static class CharacterAttributeVisuals
    {
        internal const string PaintedRoot = "UI/Ugui/AttributesPaintedV2/";
        internal const string TeamCommonRoot = "UI/Ugui/TeamStyleCommon/";
        internal const float WindowW = 2016f;
        internal const float WindowH = 928f;
        internal const float WindowX = (QdaoUguiTheme.DesignWidth - WindowW) * 0.5f - 32f;
        internal const float WindowY = 102f;
        internal const float LeftX = 100f;
        internal const float LeftW = 516f;
        internal const float RightX = 714f;
        internal const float RightW = 1182f;
        internal static readonly Color ValueBlue = QdaoUguiTheme.Html("#246850");

        internal static Sprite Load(string name)
        {
            string teamKey = MapToTeamStyleKey(name);
            if (!string.IsNullOrEmpty(teamKey))
            {
                var teamSprite = QdaoUguiTheme.TryLoadSprite(TeamCommonRoot + teamKey);
                if (teamSprite != null) return teamSprite;
            }
            return QdaoUguiTheme.RequireSprite(PaintedRoot + name);
        }

        private static string MapToTeamStyleKey(string name) => name switch
        {
            "window_frame" => "win_frame_9slice",
            "title_plate" => "win_title_plaque",
            "close_button" => "win_close_btn",
            "close_tassel" => "win_close_tassel",
            "stat_field" => "win_card_9slice",
            "card" => "win_card_9slice",
            "card_selected" => "win_card_selected_9slice",
            "button_primary" => "win_btn_primary",
            "button_secondary" => "win_btn_secondary",
            "tab_horizontal" => "win_btn_primary",
            "tab_vertical_selected" => "win_btn_primary",
            "tab_vertical_normal" => "win_btn_secondary",
            "section_header" => "win_section_header",
            "slot_normal" => "win_slot_normal",
            "slot_selected" => "win_slot_selected",
            _ => null,
        };

        internal static bool IsTeamStyleKey(string name) => MapToTeamStyleKey(name) != null;

        internal static void Skin(Image image, string name, float ppuScale = 1f)
        {
            if (image == null) return;
            var sprite = Load(name);
            image.sprite = sprite;
            image.color = Color.white;
            bool sliced = sprite != null && sprite.border.sqrMagnitude > 0f;
            image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            image.preserveAspect = !sliced;
            if (IsTeamStyleKey(name))
            {
                // TeamStyleCommon V2 均为 1:1 真实线宽精切，锁定 PPU 倍率使边框保持纤细原画比例
                image.pixelsPerUnitMultiplier = Mathf.Max(0.25f, ppuScale);
                bool jadeShadow = name == "window_frame" || name == "title_plate" || name == "close_button" ||
                    name == "button_primary" || name == "tab_horizontal" || name == "tab_vertical_selected" ||
                    name == "section_header" || name == "card_selected" || name == "slot_selected";
                float offsetY = name == "window_frame" ? -6f : -2.5f;
                float alpha = name == "window_frame" ? 0.24f : (jadeShadow ? 0.20f : 0.14f);
                QdaoTeamWindowShell.AttachContactShadow(image, offsetY, alpha, jadeShadow);
            }
            else
            {
                image.pixelsPerUnitMultiplier = Mathf.Max(0.01f,
                    sprite.rect.height / Mathf.Max(1f, image.rectTransform.rect.height));
            }
        }

        /// <summary>
        /// 为复用 _root 面板的窗口幂等挂载 TeamStyle V2 宣纸纤维肌理、远山、左上卷耳垂珠流苏与底角桃花破框饰件。
        /// </summary>
        internal static void DecorateTeamWindow(RectTransform root, float scale = 1f)
        {
            if (root == null) return;
            DecorateTeamWindow(root, root.sizeDelta.x, root.sizeDelta.y, scale);
        }

        internal static void DecorateTeamWindow(RectTransform root, float w, float h, float scale = 1f)
        {
            if (root == null || w <= 60f || h <= 60f) return;

            var grainSprite = QdaoTeamWindowShell.LoadCommon("win_paper_grain_tile");
            int nextIndex = 0;
            if (grainSprite != null)
            {
                var grain = EnsureDecorImage(root, "TeamPaperGrain", 18f * scale, 18f * scale, w - 36f * scale, h - 36f * scale, grainSprite);
                grain.type = Image.Type.Tiled;
                grain.transform.SetSiblingIndex(nextIndex++);
            }

            var wellSprite = QdaoTeamWindowShell.LoadCommon("win_card_9slice");
            if (wellSprite != null && w > 180f * scale && h > 140f * scale)
            {
                var well = EnsureDecorImage(root, "TeamInnerWell", 24f * scale, 36f * scale, w - 48f * scale, h - 60f * scale, wellSprite);
                well.type = wellSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                well.color = new Color(0.945f, 0.914f, 0.848f, 0.56f);
                well.transform.SetSiblingIndex(nextIndex++);
            }

            var mtnSprite = QdaoTeamWindowShell.LoadCommon("win_mountain_strip");
            if (mtnSprite != null)
            {
                var mtn = EnsureDecorImage(root, "TeamBottomMountain", 24f * scale, h - 74f * scale, w - 48f * scale, 64f * scale, mtnSprite);
                mtn.color = new Color(1f, 1f, 1f, 0.62f);
                mtn.transform.SetSiblingIndex(nextIndex);
            }

            var tlSprite = QdaoTeamWindowShell.LoadCommon("win_corner_tl_tassel");
            if (tlSprite != null)
            {
                var tl = EnsureDecorImage(root, "TeamCornerTlTassel", -24f * scale, -9f * scale, 103f * scale, 236f * scale, tlSprite);
                tl.preserveAspect = true;
            }

            var blSprite = QdaoTeamWindowShell.LoadCommon("win_blossom_bl");
            if (blSprite != null)
            {
                var bl = EnsureDecorImage(root, "TeamBlossomBL", -20f * scale, h - 187f * scale, 157f * scale, 192f * scale, blSprite);
                bl.preserveAspect = true;
            }

            var brSprite = QdaoTeamWindowShell.LoadCommon("win_blossom_br");
            if (brSprite != null)
            {
                var br = EnsureDecorImage(root, "TeamBlossomBR", w - 151f * scale, h - 165f * scale, 172f * scale, 170f * scale, brSprite);
                br.preserveAspect = true;
            }
        }

        private static Image EnsureDecorImage(RectTransform root, string name, float x, float y, float w, float h, Sprite sprite)
        {
            var existing = root.Find(name) as RectTransform;
            Image img;
            if (existing != null)
            {
                img = existing.GetComponent<Image>() ?? existing.gameObject.AddComponent<Image>();
                Place(existing, x, y, w, h);
                img.sprite = sprite;
            }
            else
            {
                img = QdaoUguiFactory.CreateImage(name, root, x, y, w, h, sprite, raycastTarget: false);
            }
            img.raycastTarget = false;
            return img;
        }

        internal static Image Panel(string name, UnityEngine.Transform parent, float x, float y,
            float width, float height, string sprite)
        {
            var image = QdaoUguiFactory.CreateImage(name, parent, x, y, width, height, Load(sprite));
            Skin(image, sprite);
            return image;
        }

        internal static UiTextButton Button(string name, UnityEngine.Transform parent,
            float x, float y, float width, float height, string text, bool primary = false, float fontSize = 34f)
        {
            var control = BattleUiWidgets.CreateTextButton(name, parent, x, y, width, height,
                text, fontSize, Color.white, primary ? QdaoTeamWindowShell.Ivory : QdaoTeamWindowShell.Ink);
            Skin(control.Plate, primary ? "button_primary" : "button_secondary");
            control.Label.fontStyle = FontStyles.Normal;
            QdaoUguiTheme.ApplyTypography(control.Label, primary ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            QdaoTeamWindowShell.ConfigureButtonFeedback(control.Button);
            return control;
        }

        internal static TMP_Text Stat(string name, UnityEngine.Transform parent,
            float x, float y, float width, string label)
        {
            var lbl = QdaoUguiFactory.CreateText(name + "Label", parent, x, y, 142f, 70f,
                label, 32f, QdaoTeamWindowShell.MutedInk);
            QdaoUguiTheme.ApplyTypography(lbl, QdaoUiTypographyRole.Body);
            Panel(name + "ValuePlate", parent, x + 150f, y, width - 150f, 70f, "stat_field");
            var val = QdaoUguiFactory.CreateText(name + "Value", parent, x + 170f, y,
                width - 192f, 70f, "—", 32f, QdaoTeamWindowShell.Ink);
            QdaoUguiTheme.ApplyEmphasisTypography(val, true);
            return val;
        }

        internal static UiTextButton SideTab(string name, UnityEngine.Transform parent,
            float y, string label, bool active)
        {
            var control = BattleUiWidgets.CreateTextButton(name, parent, WindowW - 12f, y,
                100f, 176f, label, 32f, active ? QdaoRefreshArt.Jade : AttributeUiStyle.FieldPlate,
                active ? QdaoTeamWindowShell.Ivory : QdaoTeamWindowShell.Ink);
            Skin(control.Plate, active ? "tab_vertical_selected" : "tab_vertical_normal");
            control.Label.color = active ? QdaoTeamWindowShell.Ivory : QdaoTeamWindowShell.Ink;
            control.Label.fontStyle = FontStyles.Normal;
            QdaoTeamWindowShell.ConfigureButtonFeedback(control.Button);
            return control;
        }

        internal static void SelectSideTab(UiTextButton control, bool active)
        {
            Skin(control.Plate, active ? "tab_vertical_selected" : "tab_vertical_normal");
            control.Label.color = active ? QdaoTeamWindowShell.Ivory : QdaoTeamWindowShell.Ink;
        }

        internal static UiPointRow PointRow(string name, UnityEngine.Transform parent,
            float x, float y, float width, float height)
        {
            var row = AttributeUiWidgets.CreatePointRow(name, parent, x, y, width, height);
            Place(row.NameLabel.rectTransform, 0f, 0f, 150f, height);
            row.NameLabel.fontSize = 32f;
            row.NameLabel.color = QdaoTeamWindowShell.Ink;
            Place(row.ValueLabel.rectTransform, 150f, 0f, 170f, height);
            row.ValueLabel.fontSize = 32f;
            row.ValueLabel.color = ValueBlue;

            const float step = 66f;
            const float sliderX = 430f;
            float sliderWidth = width - sliderX - step - 36f;
            Place((RectTransform)row.Minus.transform, 340f, (height - step) * 0.5f, step, step);
            Place((RectTransform)row.Plus.transform, width - step, (height - step) * 0.5f, step, step);
            Skin(row.Minus.GetComponent<Image>(), "step_minus");
            Skin(row.Plus.GetComponent<Image>(), "step_plus");
            foreach (var button in new[] { row.Minus, row.Plus })
            {
                button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
                button.GetComponentInChildren<TMP_Text>().gameObject.SetActive(false);
            }

            var slider = row.Slider;
            slider.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            Place((RectTransform)slider.transform, sliderX, (height - 60f) * 0.5f, sliderWidth, 60f);
            var track = slider.transform.Find(name + "SliderBg").GetComponent<Image>();
            Place(track.rectTransform, 0f, 18f, sliderWidth, 24f);
            Skin(track, "slider_track");
            Place((RectTransform)slider.fillRect.parent, 0f, 18f, sliderWidth, 24f);
            var fill = slider.fillRect.GetComponent<Image>();
            Skin(fill, "slider_fill");
            fill.pixelsPerUnitMultiplier = 23f / 24f;
            Place((RectTransform)slider.handleRect.parent, 30f, 0f, sliderWidth - 60f, 60f);
            slider.handleRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 60f);
            slider.handleRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 60f);
            Skin(slider.handleRect.GetComponent<Image>(), "slider_thumb");
            slider.transition = Selectable.Transition.ColorTint;
            return row;
        }

        internal static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
