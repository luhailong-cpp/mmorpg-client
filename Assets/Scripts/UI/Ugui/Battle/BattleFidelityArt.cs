using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 战斗内外弹窗与 HUD 控件的统一 team-ui-v2 表现层皮肤（复用 UI_Common_TeamStyle 共享图集）：
    /// - 为战斗匹配（1V1-5V5 PVE/PVP）、观战、战报、切磋应战、结算、战报复盘及战斗日志弹窗挂载完整
    ///   win_frame_9slice + win_paper_grain_tile + 顶中太极青玉云匾 + 右上圆玉关闭钮 + 流苏/桃花/淡墨远山；
    /// - 杜绝旧版暗褐底色（#18120B / #2A2015）与深绿/橘棕叠色（#1E3A2F / #B8742E）污染宣纸按钮导致黑字糊底；
    /// - 保持全部既有节点名与层级索引不变，零改动战斗协议与单测契约。
    /// </summary>
    internal static class BattleFidelityArt
    {
        internal static readonly Color Ink = QdaoUguiTheme.Html("#1C2622");
        internal static readonly Color Muted = QdaoUguiTheme.Html("#4E4A3E");
        internal static readonly Color Ivory = QdaoUguiTheme.Html("#FAF4E2");

        private const string Root = "UI/Ugui/AttributesPaintedV2/";
        private const string TeamRoot = "UI/Ugui/TeamStyleCommon/";

        internal static Sprite LoadTeam(string teamKey)
            => string.IsNullOrEmpty(teamKey) ? null : QdaoUguiTheme.LoadSprite(TeamRoot + teamKey);

        private static void Skin(Image image, string key)
        {
            if (image == null) return;
            string teamKey = key switch
            {
                "window_frame" => "win_frame_9slice",
                "pet_card_normal" or "content_panel" => "win_card_9slice",
                "card_selected" => "win_card_selected_9slice",
                "input_field" => "win_input_field",
                "title_plate" => "win_title_plaque",
                "tab_horizontal" => "win_section_header",
                "button_primary" or "slider_thumb" => "win_btn_primary",
                "button_secondary" => "win_btn_secondary",
                "close_button" => "win_close_btn",
                _ => null
            };
            Sprite sp = LoadTeam(teamKey) ?? QdaoUguiTheme.RequireSprite(Root + key);
            image.sprite = sp;
            image.color = Color.white;
            image.type = sp != null && sp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            image.preserveAspect = image.type == Image.Type.Simple;
            image.pixelsPerUnitMultiplier = teamKey != null || sp == null
                ? 1f
                : sp.rect.height / Mathf.Max(1f, image.rectTransform.rect.height);
        }

        internal static void SkinCard(Image image, bool selected = false)
        {
            if (image == null) return;
            Skin(image, selected ? "card_selected" : "content_panel");
            image.preserveAspect = false;
        }

        internal static void SkinInputPlate(Image image)
        {
            if (image == null) return;
            var sp = LoadTeam("win_input_field") ?? LoadTeam("win_card_9slice");
            if (sp != null)
            {
                image.sprite = sp;
                image.type = sp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                image.preserveAspect = false;
                image.pixelsPerUnitMultiplier = 1f;
                image.color = Color.white;
            }
            else
            {
                image.color = QdaoUguiTheme.Html("#FAF4E6");
            }
        }

        internal static void SetButtonSelected(UiTextButton widget, bool primary)
        {
            if (widget == null) return;
            if (widget.Button != null)
            {
                Button(widget.Button, primary);
            }
            else if (widget.Plate != null)
            {
                Skin(widget.Plate, primary ? "button_primary" : "button_secondary");
                widget.Plate.preserveAspect = false;
                if (widget.Label != null)
                {
                    widget.Label.color = primary ? Ivory : Ink;
                    QdaoUguiTheme.ApplyTypography(widget.Label, primary ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
                }
            }
        }

        internal static void Button(Button button, bool primary = false)
        {
            if (button == null) return;
            var image = button.targetGraphic as Image;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            bool close = button.name.IndexOf("Close", StringComparison.OrdinalIgnoreCase) >= 0;
            bool command = button.name.StartsWith("Cmd_", StringComparison.Ordinal);
            Skin(image, close ? "close_button" : command ? "slider_thumb" : primary ? "button_primary" : "button_secondary");
            if (!close && image != null) image.preserveAspect = false;
            TeamStyle.QdaoTeamWindowShell.ConfigureButtonFeedback(button);
            foreach (var text in button.GetComponentsInChildren<TMP_Text>(true))
            {
                text.fontStyle = FontStyles.Normal;
                text.color = primary || command ? Ivory : Ink;
                QdaoUguiTheme.ApplyTypography(text, primary || command ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            }
            if (close && label != null) label.gameObject.SetActive(false);
        }

        private static Image EnsureOrnament(RectTransform root, string name, Sprite sprite, float x, float y, float w, float h, bool preserveAspect, Image.Type imageType = Image.Type.Simple, float alpha = 1f)
        {
            if (root == null || sprite == null) return null;
            var existing = root.Find(name) as RectTransform;
            Image img;
            if (existing != null)
            {
                img = existing.GetComponent<Image>();
                existing.anchoredPosition = new Vector2(x, -y);
                existing.sizeDelta = new Vector2(w, h);
            }
            else
            {
                img = QdaoUguiFactory.CreateImage(name, root, x, y, w, h, sprite, raycastTarget: false);
            }
            if (img != null)
            {
                img.sprite = sprite;
                img.type = imageType;
                img.preserveAspect = preserveAspect;
                img.color = new Color(1f, 1f, 1f, alpha);
                img.raycastTarget = false;
            }
            return img;
        }

        internal static void ApplyPanel(RectTransform root)
        {
            if (root == null) return;
            var rootImg = root.GetComponent<Image>();
            Skin(rootImg, "window_frame");
            if (rootImg != null) rootImg.preserveAspect = false;

            float w = root.rect.width > 10f ? root.rect.width : root.sizeDelta.x;
            float h = root.rect.height > 10f ? root.rect.height : root.sizeDelta.y;

            // 隐藏旧版双层粗框
            var legacyFrame = root.Find("PaintedWindowFrame");
            if (legacyFrame != null) legacyFrame.gameObject.SetActive(false);

            // 挂载真宣纸纤维平铺底纹 + 远山 + 流苏 + 贴角桃花（幂等，置于底层不遮挡交互）
            if (w >= 420f && h >= 320f)
            {
                var grainSp = LoadTeam("win_paper_grain_tile");
                var grain = EnsureOrnament(root, "TeamPaperGrain", grainSp, 16f, 16f, w - 32f, h - 32f, false, Image.Type.Tiled);
                var mtnSp = LoadTeam("win_mountain_strip");
                var mtn = EnsureOrnament(root, "TeamBottomMountain", mtnSp, 22f, h - 72f, Mathf.Max(120f, w - 44f), 58f, false, Image.Type.Simple, 0.42f);
                if (mtn != null) mtn.transform.SetAsFirstSibling();
                if (grain != null) grain.transform.SetAsFirstSibling();

                EnsureOrnament(root, "TeamCornerTlTassel", LoadTeam("win_corner_tl_tassel"), -22f, -8f, 96f, 220f, true);
                EnsureOrnament(root, "TeamCloseTassel", LoadTeam("win_close_tassel"), w - 18f, 32f, 58f, 132f, true);
                EnsureOrnament(root, "TeamBlossomBL", LoadTeam("win_blossom_bl"), -18f, h - 172f, 144f, 176f, true);
                EnsureOrnament(root, "TeamBlossomBR", LoadTeam("win_blossom_br"), w - 138f, h - 152f, 156f, 154f, true);
            }

            // 将内部列表行卡/输入底板从旧暗褐 #2A2015 统一升级为宣纸金线卡
            foreach (var img in root.GetComponentsInChildren<Image>(true))
            {
                if (img == rootImg || img.sprite != null) continue;
                string n = img.name;
                if (n.StartsWith("Report_", StringComparison.Ordinal)
                    || n.StartsWith("BuildInspect", StringComparison.Ordinal)
                    || n.StartsWith("Build_", StringComparison.Ordinal)
                    || n.StartsWith("Bm_", StringComparison.Ordinal)
                    || n.StartsWith("ActorStat_", StringComparison.Ordinal)
                    || n == "ExpandBookmarksBar"
                    || n.EndsWith("CardBg", StringComparison.Ordinal))
                {
                    SkinCard(img, selected: false);
                }
                else if (n == "MvpBox" || n.EndsWith("SelectedCardBg", StringComparison.Ordinal))
                {
                    SkinCard(img, selected: true);
                }
                else if (n == "DuelInputPlate" || n == "ItemInputPlate" || n == "ReplayJumpPlate")
                {
                    SkinInputPlate(img);
                }
            }

            foreach (var label in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (label.name == "VerdictText" || label.name == "HighlightPillText") continue;
                if (label.name == "Title" && root.name == "BattleResultPanel") continue;
                if (label.name == "MvpBadgeText")
                {
                    label.color = Ink;
                    QdaoUguiTheme.ApplyTypography(label, QdaoUiTypographyRole.Heading);
                    continue;
                }
                bool isHeading = label.name == "Title"
                    || label.name == "Head"
                    || label.name == "InspectTitle"
                    || label.name == "InspectBanTitle"
                    || label.name == "BuildHead"
                    || label.name == "BmTitle"
                    || label.name.EndsWith("Heading", StringComparison.Ordinal)
                    || label.name.EndsWith("Title", StringComparison.Ordinal);
                label.fontStyle = FontStyles.Normal;
                label.color = isHeading ? Ink : Muted;
                QdaoUguiTheme.ApplyTypography(label, isHeading ? QdaoUiTypographyRole.Heading : QdaoUiTypographyRole.Body);
            }

            foreach (var button in root.GetComponentsInChildren<Button>(true))
            {
                bool isPrimary = button.name.Contains("Join", StringComparison.Ordinal)
                    || button.name.Contains("WatchRandom", StringComparison.Ordinal)
                    || button.name.Contains("WatchReplay", StringComparison.Ordinal)
                    || button.name.Contains("Accept", StringComparison.Ordinal)
                    || button.name.Contains("Confirm", StringComparison.Ordinal)
                    || button.name.Contains("SaveBookmark", StringComparison.Ordinal)
                    || button.name.Contains("ApplyBm", StringComparison.Ordinal)
                    || button.name.Contains("ExpandSavedBuilds", StringComparison.Ordinal)
                    || button.name.Contains("CancelQueue", StringComparison.Ordinal);
                Button(button, isPrimary);
            }

            // 顶中青玉太极卷云标题匾 + 右上圆玉关闭钮精准防撞排布
            if (root.name == "BattleQueuePanel"
                || root.name == "SpectatePanel"
                || root.name == "BattleReportPanel"
                || root.name == "BattleChallengePopup"
                || root.name == "ReplayStatsPanel"
                || root.name == "BattleLogPanel"
                || root.name == "SkillPanel")
            {
                float plaqueW = Mathf.Clamp(w - 180f, 360f, 680f);
                float plaqueH = plaqueW * (136f / 735f);
                var plateSp = LoadTeam("win_title_plaque") ?? QdaoUguiTheme.RequireSprite(Root + "title_plate");
                var plate = EnsureOrnament(root, "FidelityTitlePlate", plateSp, (w - plaqueW) * 0.5f, -plaqueH * 0.56f, plaqueW, plaqueH, true);
                if (plate != null) plate.transform.SetAsLastSibling();

                var title = (root.Find("Title") ?? root.Find("SkillTitle"))?.GetComponent<TMP_Text>();
                if (title != null)
                {
                    title.rectTransform.anchorMin = title.rectTransform.anchorMax = new Vector2(0f, 1f);
                    title.rectTransform.pivot = new Vector2(0f, 1f);
                    title.rectTransform.anchoredPosition = new Vector2((w - plaqueW * 0.66f) * 0.5f, -(-plaqueH * 0.56f + plaqueH * 0.33f));
                    title.rectTransform.sizeDelta = new Vector2(plaqueW * 0.66f, plaqueH * 0.46f);
                    title.fontSize = 36f;
                    title.enableAutoSizing = true;
                    title.fontSizeMin = 22f;
                    title.fontSizeMax = 38f;
                    title.alignment = TextAlignmentOptions.Center;
                    title.color = Ivory;
                    title.raycastTarget = false;
                    title.transform.SetAsLastSibling();
                    QdaoUguiTheme.ApplyTypography(title, QdaoUiTypographyRole.Title);
                }

                var closeRect = (root.Find("ClosePlate") ?? root.Find("Close") ?? root.Find("SkillClosePlate")) as RectTransform;
                if (closeRect != null)
                {
                    closeRect.anchorMin = closeRect.anchorMax = new Vector2(0f, 1f);
                    closeRect.pivot = new Vector2(0f, 1f);
                    closeRect.anchoredPosition = new Vector2(w - 68f, 52f);
                    closeRect.sizeDelta = new Vector2(96f, 100f);
                    closeRect.SetAsLastSibling();
                }
            }
        }

        internal static void ApplyParty(RectTransform root)
        {
            if (root == null) return;
            foreach (UnityEngine.Transform child in root)
            {
                Skin(child.GetComponent<Image>(), "pet_card_normal");
                foreach (var label in child.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (label.name == "Name" || label.name == "Level")
                    {
                        label.color = label.name == "Name" ? Ink : Muted;
                        QdaoUguiTheme.ApplyTypography(label, label.name == "Name" ? QdaoUiTypographyRole.Heading : QdaoUiTypographyRole.Body);
                    }
                }
            }
        }

        internal static void ApplyHud(RectTransform root)
        {
            if (root == null) return;
            bool hasArenaRoundBase = SeasonEconomyUiArt.LoadBattleArenaControl("round-counter-base") != null;
            foreach (var image in root.GetComponentsInChildren<Image>(true))
            {
                if (image.name == "RoundFrame" && !hasArenaRoundBase) Skin(image, "tab_horizontal");
                if ((image.name == "Gold" || image.name == "Inner") && image.transform.parent?.name == "RoundFrame")
                    image.gameObject.SetActive(false);
                if (image.name == "RingBase") image.color = new Color(1f, 1f, 1f, 0.35f);
            }
            foreach (var button in root.GetComponentsInChildren<Button>(true))
            {
                if (button.name.StartsWith("Prep", StringComparison.Ordinal)
                    || button.name.StartsWith("Surrender", StringComparison.Ordinal)
                    || button.name.StartsWith("Summon", StringComparison.Ordinal)
                    || button.name.StartsWith("Ping", StringComparison.Ordinal))
                    continue;
                Button(button, button.name.StartsWith("Cmd_", StringComparison.Ordinal)
                    || button.name.Contains("ConfirmAction", StringComparison.Ordinal)
                    || button.name.Contains("ChannelReconnect", StringComparison.Ordinal));
            }
            foreach (var panelName in new[] { "BattleLogPanel", "SkillPanel" })
            {
                var panel = root.Find(panelName) as RectTransform;
                if (panel != null) ApplyPanel(panel);
            }
            foreach (var label in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (label.name == "RoundA" || label.name == "RoundB")
                {
                    if (!hasArenaRoundBase) label.color = Ivory;
                    QdaoUguiTheme.ApplyTypographyAuto(label);
                }
                if (label.name == "Phase" || label.name == "TargetHint")
                {
                    label.color = BattleUiStyle.WarnText;
                    BattleUiWidgets.ApplyOutline(label, 0.22f, new Color32(0, 0, 0, 220));
                }
                else if (label.name == "Hint" || label.name == "Pending" || label.name == "SpectateInfo")
                {
                    label.color = QdaoUguiTheme.StatusCream;
                    BattleUiWidgets.ApplyOutline(label, 0.22f, new Color32(0, 0, 0, 220));
                }
            }
        }
    }
}
