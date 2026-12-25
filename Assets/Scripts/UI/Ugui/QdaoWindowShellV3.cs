using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui
{
    using Transform = UnityEngine.Transform;

    /// <summary>1:1 无字精装宣纸母壳类型（横版对应 WindowShellsV3/layout.json，竖版对应 WindowShellsV3/Portrait/portrait_layout.json）。</summary>
    public enum QdaoWindowShellKind
    {
        CoreWide,
        ShopTreasure,
        FestivalSpring,
        ArenaScroll,
        CoreHub,
        PortraitCoreTall,
        PortraitShopTreasure,
        PortraitDialogCompact,
    }

    /// <summary>
    /// 全仓高频 UI 窗口共用的 1:1 同源无字宣纸母壳挂载器：
    /// - 严格按 layout.json 实测纵横比等比放置，杜绝太极徽章、朱砂圆扣与瑞兽装饰被拉扁；
    /// - 自动把标题文本精准居中落进顶部翡翠玉匾内区，并把关闭热区与「×」字标精准对准右上朱砂圆扣圆心；
    /// - 缺图时返回 Mounted == false，调用方安全回退原有皮肤。
    /// </summary>
    public static class QdaoWindowShellV3
    {
        public readonly struct ShellMetrics
        {
            public readonly string ResourcePath;
            public readonly float Aspect;
            public readonly float NativeWidth, NativeHeight;
            public readonly float TitleNx, TitleNy, TitleNw, TitleNh;
            public readonly float CloseNcx, CloseNcy, CloseNhitW, CloseNhitH;
            public readonly float ParchmentNx, ParchmentNy, ParchmentNw, ParchmentNh;

            public ShellMetrics(
                string resourcePath,
                float aspect,
                float nativeWidth, float nativeHeight,
                float titleNx, float titleNy, float titleNw, float titleNh,
                float closeNcx, float closeNcy, float closeNhitW, float closeNhitH,
                float parchmentNx, float parchmentNy, float parchmentNw, float parchmentNh)
            {
                ResourcePath = resourcePath;
                Aspect = aspect;
                NativeWidth = nativeWidth;
                NativeHeight = nativeHeight;
                TitleNx = titleNx;
                TitleNy = titleNy;
                TitleNw = titleNw;
                TitleNh = titleNh;
                CloseNcx = closeNcx;
                CloseNcy = closeNcy;
                CloseNhitW = closeNhitW;
                CloseNhitH = closeNhitH;
                ParchmentNx = parchmentNx;
                ParchmentNy = parchmentNy;
                ParchmentNw = parchmentNw;
                ParchmentNh = parchmentNh;
            }
        }

        public readonly struct MountedShell
        {
            public readonly bool Mounted;
            public readonly Image ShellImage;
            public readonly TMP_Text TitleText;
            public readonly Button CloseButton;
            public readonly Rect ShellRect;

            public MountedShell(bool mounted, Image shellImage, TMP_Text titleText, Button closeButton, Rect shellRect)
            {
                Mounted = mounted;
                ShellImage = shellImage;
                TitleText = titleText;
                CloseButton = closeButton;
                ShellRect = shellRect;
            }
        }

        private static readonly Color TitleCream = QdaoUguiTheme.Html("#FFF4DA");
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>(StringComparer.Ordinal);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache() => Cache.Clear();

        public static ShellMetrics GetMetrics(QdaoWindowShellKind kind) => kind switch
        {
            QdaoWindowShellKind.CoreWide => new ShellMetrics(
                "UI/Ugui/WindowShellsV3/core_wide_shell", 2.32955f, 1640f, 704f,
                0.39268f, 0.06960f, 0.22622f, 0.07386f,
                0.94634f, 0.10369f, 0.05122f, 0.11932f,
                0.07683f, 0.13778f, 0.85610f, 0.77557f),
            QdaoWindowShellKind.ShopTreasure => new ShellMetrics(
                "UI/Ugui/WindowShellsV3/shop_treasure_shell", 2.13389f, 2040f, 956f,
                0.39853f, 0.06695f, 0.20588f, 0.05753f,
                0.94706f, 0.09414f, 0.04755f, 0.10146f,
                0.08676f, 0.14017f, 0.82990f, 0.78556f),
            QdaoWindowShellKind.FestivalSpring => new ShellMetrics(
                "UI/Ugui/WindowShellsV3/festival_spring_shell", 2.08068f, 1960f, 942f,
                0.37755f, 0.07962f, 0.25306f, 0.05945f,
                0.95842f, 0.10456f, 0.04745f, 0.09873f,
                0.07806f, 0.14650f, 0.85357f, 0.79406f),
            QdaoWindowShellKind.ArenaScroll => new ShellMetrics(
                "UI/Ugui/WindowShellsV3/arena_scroll_shell", 1.87564f, 1840f, 981f,
                0.38370f, 0.06116f, 0.24239f, 0.06116f,
                0.95136f, 0.09786f, 0.05543f, 0.10398f,
                0.07609f, 0.12742f, 0.85380f, 0.78491f),
            QdaoWindowShellKind.PortraitCoreTall => new ShellMetrics(
                "UI/Ugui/WindowShellsV3/Portrait/portrait_core_tall_shell", 0.68197f, 995f, 1459f,
                0.33065f, 0.04524f, 0.35276f, 0.03633f,
                0.90905f, 0.06340f, 0.09347f, 0.06374f,
                0.15879f, 0.09801f, 0.69347f, 0.83208f),
            QdaoWindowShellKind.PortraitShopTreasure => new ShellMetrics(
                "UI/Ugui/WindowShellsV3/Portrait/portrait_shop_treasure_shell", 0.65592f, 997f, 1520f,
                0.31494f, 0.05132f, 0.38716f, 0.04013f,
                0.92277f, 0.06447f, 0.09930f, 0.06513f,
                0.18556f, 0.12566f, 0.64694f, 0.77171f),
            QdaoWindowShellKind.PortraitDialogCompact => new ShellMetrics(
                "UI/Ugui/WindowShellsV3/Portrait/portrait_dialog_compact_shell", 0.90750f, 883f, 973f,
                0.31710f, 0.06064f, 0.36693f, 0.05139f,
                0.91846f, 0.08325f, 0.08154f, 0.07400f,
                0.14383f, 0.14697f, 0.70668f, 0.76876f),
            _ => new ShellMetrics(
                "UI/Ugui/WorldHudV3/core_hub_shell", 1.51574f, 1493f, 985f,
                0.34695f, 0.05787f, 0.31882f, 0.06904f,
                0.93269f, 0.09036f, 0.05626f, 0.08528f,
                0.10500f, 0.14800f, 0.79000f, 0.76000f),
        };

        /// <summary>按当前方向自动把横版母壳种类映射为对应竖版母壳种类。</summary>
        public static QdaoWindowShellKind ResolveForMode(QdaoWindowShellKind landscapeKind, Viewport.UiOrientationMode mode)
        {
            if (mode != Viewport.UiOrientationMode.Portrait) return landscapeKind;
            return landscapeKind switch
            {
                QdaoWindowShellKind.ShopTreasure => QdaoWindowShellKind.PortraitShopTreasure,
                QdaoWindowShellKind.FestivalSpring => QdaoWindowShellKind.PortraitShopTreasure,
                QdaoWindowShellKind.CoreHub => QdaoWindowShellKind.PortraitDialogCompact,
                QdaoWindowShellKind.PortraitCoreTall => QdaoWindowShellKind.PortraitCoreTall,
                QdaoWindowShellKind.PortraitShopTreasure => QdaoWindowShellKind.PortraitShopTreasure,
                QdaoWindowShellKind.PortraitDialogCompact => QdaoWindowShellKind.PortraitDialogCompact,
                _ => QdaoWindowShellKind.PortraitCoreTall
            };
        }

        public static Sprite LoadSprite(QdaoWindowShellKind kind)
        {
            string path = GetMetrics(kind).ResourcePath;
            return LoadCached(path);
        }

        public static Sprite LoadPaperCard() => LoadCached("UI/Ugui/TeamStyleCommon/win_card_9slice")
            ?? LoadCached("UI/Ugui/WorldHudV3/quest_card_normal")
            ?? LoadCached("UI/Ugui/WorldHudV3/action_card");

        private static Sprite LoadCached(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (Cache.TryGetValue(path, out var cached) && cached != null) return cached;
            var sprite = Resources.Load<Sprite>(path);
            if (sprite != null) Cache[path] = sprite;
            return sprite;
        }

        /// <summary>
        /// 在以左上角为原点的容器（如 2560×1080 或 1920×1080 窗口容器）上居中包裹 1:1 原比例母壳。
        /// </summary>
        public static MountedShell MountCenteredOnFrame(
            Transform frameParent,
            float frameWidth,
            float frameHeight,
            QdaoWindowShellKind kind,
            float shellHeight,
            string title,
            Action onClose,
            string shellObjectName = "WindowShellV3",
            string titleObjectName = "Title",
            string closeButtonName = "Close",
            float titleFontMax = 38f,
            float titleFontMin = 20f,
            bool createCloseButton = true,
            bool raycastShell = true,
            float verticalOffset = 0f)
        {
            var metrics = GetMetrics(kind);
            float shellW = Mathf.Round(shellHeight * metrics.Aspect);
            float shellX = Mathf.Round((frameWidth - shellW) * 0.5f);
            float shellY = Mathf.Round((frameHeight - shellHeight) * 0.5f + verticalOffset);
            return Mount(
                frameParent, kind, shellX, shellY, shellW, shellHeight,
                title, onClose, shellObjectName, titleObjectName, closeButtonName,
                titleFontMax, titleFontMin, createCloseButton, raycastShell);
        }

        /// <summary>按给定 (x, y, height) 等比换算宽度后挂载 1:1 母壳。</summary>
        public static MountedShell MountByHeight(
            Transform parent,
            QdaoWindowShellKind kind,
            float shellX,
            float shellY,
            float shellHeight,
            string title,
            Action onClose,
            string shellObjectName = "WindowShellV3",
            string titleObjectName = "Title",
            string closeButtonName = "Close",
            float titleFontMax = 38f,
            float titleFontMin = 20f,
            bool createCloseButton = true,
            bool raycastShell = true)
        {
            var metrics = GetMetrics(kind);
            float shellW = Mathf.Round(shellHeight * metrics.Aspect);
            return Mount(
                parent, kind, shellX, shellY, shellW, shellHeight,
                title, onClose, shellObjectName, titleObjectName, closeButtonName,
                titleFontMax, titleFontMin, createCloseButton, raycastShell);
        }

        public static MountedShell Mount(
            Transform parent,
            QdaoWindowShellKind kind,
            float shellX,
            float shellY,
            float shellW,
            float shellH,
            string title,
            Action onClose,
            string shellObjectName = "WindowShellV3",
            string titleObjectName = "Title",
            string closeButtonName = "Close",
            float titleFontMax = 38f,
            float titleFontMin = 20f,
            bool createCloseButton = true,
            bool raycastShell = true)
        {
            var metrics = GetMetrics(kind);
            var teamFrame = LoadCached("UI/Ugui/TeamStyleCommon/win_frame_9slice");
            if (teamFrame != null)
            {
                // 按原母壳内宣纸区外扩精致留白，使调用方既有子控件坐标 100% 落入极细金玉 9-slice 框内，
                // 同时彻底淘汰 WindowShellsV3 粗厚橘黄整屏大图，全游共用 650 KB TeamStyleCommon 图集。
                float padX = Mathf.Min(28f, shellW * 0.022f);
                float padTop = Mathf.Min(32f, shellH * 0.032f);
                float padBot = Mathf.Min(26f, shellH * 0.028f);
                float bodyX = shellX + shellW * metrics.ParchmentNx - padX;
                float bodyY = shellY + shellH * metrics.ParchmentNy - padTop;
                float bodyW = Mathf.Max(220f, shellW * metrics.ParchmentNw + padX * 2f);
                float bodyH = Mathf.Max(180f, shellH * metrics.ParchmentNh + padTop + padBot);

                var teamShellImg = QdaoUguiFactory.CreateImage(shellObjectName, parent, bodyX, bodyY, bodyW, bodyH, teamFrame, raycastShell);
                teamShellImg.type = teamFrame.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                teamShellImg.color = Color.white;
                TeamStyle.QdaoTeamWindowShell.AttachContactShadow(teamShellImg, -6f, 0.24f, jadeShadow: true);
                var shellRt = teamShellImg.rectTransform;

                var grain = LoadCached("UI/Ugui/TeamStyleCommon/win_paper_grain_tile");
                if (grain != null && bodyW > 48f && bodyH > 48f)
                {
                    var grainImg = QdaoUguiFactory.CreateImage("PaperGrainOverlay", shellRt, 18f, 18f, bodyW - 36f, bodyH - 36f, grain, false);
                    grainImg.type = Image.Type.Tiled;
                }
                var well = LoadCached("UI/Ugui/TeamStyleCommon/win_card_9slice");
                if (well != null && bodyW > 180f && bodyH > 140f)
                {
                    var wellImg = QdaoUguiFactory.CreateImage("InnerChamberWell", shellRt, 22f, 34f, bodyW - 44f, bodyH - 58f, well, false);
                    wellImg.type = well.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                    wellImg.color = new Color(0.945f, 0.914f, 0.848f, 0.56f);
                }
                var mtn = LoadCached("UI/Ugui/TeamStyleCommon/win_mountain_strip");
                if (mtn != null && bodyW > 200f && bodyH > 160f)
                {
                    var mtnImg = QdaoUguiFactory.CreateImage("BottomMountain", shellRt, 24f, bodyH - 72f, bodyW - 48f, 62f, mtn, false);
                    mtnImg.color = new Color(1f, 1f, 1f, 0.62f);
                }
                bool portraitCompact = bodyW < 760f;
                if (!portraitCompact)
                {
                    var tlOrn = LoadCached("UI/Ugui/TeamStyleCommon/win_corner_tl_tassel");
                    if (tlOrn != null)
                        QdaoUguiFactory.CreateImage("CornerTlTassel", shellRt, -24f, -9f, 103f, 236f, tlOrn, false).preserveAspect = true;
                }
                var blOrn = LoadCached("UI/Ugui/TeamStyleCommon/win_blossom_bl");
                if (blOrn != null)
                {
                    float s = portraitCompact ? 0.72f : 1f;
                    QdaoUguiFactory.CreateImage("BlossomBL", shellRt, -20f * s, bodyH - 187f * s, 157f * s, 192f * s, blOrn, false).preserveAspect = true;
                }
                var brOrn = LoadCached("UI/Ugui/TeamStyleCommon/win_blossom_br");
                if (brOrn != null)
                {
                    float s = portraitCompact ? 0.72f : 1f;
                    QdaoUguiFactory.CreateImage("BlossomBR", shellRt, bodyW - 151f * s, bodyH - 165f * s, 172f * s, 170f * s, brOrn, false).preserveAspect = true;
                }

                TMP_Text teamTitle = null;
                var plaqueSprite = LoadCached("UI/Ugui/TeamStyleCommon/win_title_plaque");
                if (title != null)
                {
                    float plaqueW = Mathf.Clamp(bodyW - 160f, 340f, 735f);
                    float plaqueH = plaqueW * (136f / 735f);
                    var plaqueImg = QdaoUguiFactory.CreateImage("TitlePlaque", shellRt,
                        (bodyW - plaqueW) * 0.5f, -plaqueH * 0.58f, plaqueW, plaqueH, plaqueSprite, false);
                    plaqueImg.preserveAspect = true;
                    if (plaqueSprite == null) plaqueImg.color = QdaoUguiTheme.Html("#2E6650");
                    TeamStyle.QdaoTeamWindowShell.AttachContactShadow(plaqueImg, -3.5f, 0.24f, jadeShadow: true);

                    teamTitle = QdaoUguiFactory.CreateText(titleObjectName, parent,
                        bodyX + (bodyW - plaqueW * 0.66f) * 0.5f, bodyY - plaqueH * 0.58f + plaqueH * 0.34f,
                        plaqueW * 0.66f, plaqueH * 0.44f, title, titleFontMax, TitleCream, TextAlignmentOptions.Center);
                    teamTitle.fontStyle = FontStyles.Normal;
                    teamTitle.enableAutoSizing = true;
                    teamTitle.fontSizeMin = titleFontMin;
                    teamTitle.fontSizeMax = titleFontMax;
                    teamTitle.textWrappingMode = TextWrappingModes.NoWrap;
                    teamTitle.overflowMode = TextOverflowModes.Truncate;
                    teamTitle.raycastTarget = false;
                    QdaoUguiTheme.ApplyTypography(teamTitle, QdaoUiTypographyRole.Title);
                }

                Button teamClose = null;
                if (createCloseButton)
                {
                    var trTassel = LoadCached("UI/Ugui/TeamStyleCommon/win_close_tassel");
                    if (trTassel != null && !portraitCompact)
                        QdaoUguiFactory.CreateImage("CloseTassel", shellRt, bodyW - 20f, 35f, 62f, 142f, trTassel, false).preserveAspect = true;
                    var closeSprite = LoadCached("UI/Ugui/TeamStyleCommon/win_close_btn");
                    if (closeSprite != null)
                    {
                        teamClose = QdaoUguiFactory.CreateArtButton(closeButtonName, parent,
                            bodyX + bodyW - 76f, bodyY - 61f, 108f, 112f, closeSprite, out var closeArt);
                        closeArt.preserveAspect = true;
                        TeamStyle.QdaoTeamWindowShell.AttachContactShadow(closeArt, -3f, 0.22f, jadeShadow: true);
                        TeamStyle.QdaoTeamWindowShell.ConfigureButtonFeedback(teamClose);
                    }
                    else
                    {
                        teamClose = QdaoUguiFactory.CreateHitButton(closeButtonName, parent, bodyX + bodyW - 56f, bodyY - 40f, 80f, 80f);
                        var glyph = QdaoUguiFactory.CreateText(closeButtonName + "Glyph", teamClose.transform,
                            0f, 0f, 80f, 80f, "×", 36f, TitleCream, TextAlignmentOptions.Center);
                        glyph.raycastTarget = false;
                    }
                    if (onClose != null) teamClose.onClick.AddListener(() => onClose());
                }

                if (parent is RectTransform teamParentRect)
                    Tweening.UiInteractiveFeedback.AttachPopupReveal(teamParentRect);

                return new MountedShell(true, teamShellImg, teamTitle, teamClose, new Rect(shellX, shellY, shellW, shellH));
            }

            var sprite = LoadCached(metrics.ResourcePath);
            if (sprite == null)
                return new MountedShell(false, null, null, null, new Rect(shellX, shellY, shellW, shellH));

            var shellImg = QdaoUguiFactory.CreateImage(shellObjectName, parent, shellX, shellY, shellW, shellH, sprite, raycastShell);
            shellImg.type = Image.Type.Simple;
            shellImg.preserveAspect = false;
            shellImg.color = Color.white;

            TMP_Text titleLabel = null;
            if (title != null)
            {
                float tx = shellX + shellW * metrics.TitleNx;
                float ty = shellY + shellH * metrics.TitleNy;
                float tw = shellW * metrics.TitleNw;
                float th = shellH * metrics.TitleNh;
                titleLabel = QdaoUguiFactory.CreateText(titleObjectName, parent, tx, ty, tw, th,
                    title, titleFontMax, TitleCream, TextAlignmentOptions.Center);
                titleLabel.fontStyle = FontStyles.Normal;
                titleLabel.enableAutoSizing = true;
                titleLabel.fontSizeMin = titleFontMin;
                titleLabel.fontSizeMax = titleFontMax;
                titleLabel.textWrappingMode = TextWrappingModes.NoWrap;
                titleLabel.overflowMode = TextOverflowModes.Truncate;
                titleLabel.raycastTarget = false;
                QdaoUguiTheme.ApplyTypography(titleLabel, QdaoUiTypographyRole.Title);
            }

            Button closeBtn = null;
            if (createCloseButton)
            {
                float hitW = Mathf.Max(64f, shellW * metrics.CloseNhitW);
                float hitH = Mathf.Max(64f, shellH * metrics.CloseNhitH);
                float hitSize = Mathf.Max(hitW, hitH);
                float cx = shellX + shellW * metrics.CloseNcx;
                float cy = shellY + shellH * metrics.CloseNcy;
                closeBtn = QdaoUguiFactory.CreateHitButton(closeButtonName, parent,
                    cx - hitSize * 0.5f, cy - hitSize * 0.5f, hitSize, hitSize);
                if (onClose != null)
                    closeBtn.onClick.AddListener(() => onClose());
                var glyph = QdaoUguiFactory.CreateText(closeButtonName + "Glyph", closeBtn.transform,
                    0f, 0f, hitSize, hitSize, "×", Mathf.Clamp(hitSize * 0.50f, 28f, 46f),
                    TitleCream, TextAlignmentOptions.Center);
                glyph.fontStyle = FontStyles.Normal;
                glyph.raycastTarget = false;
                QdaoUguiTheme.ApplyTypography(glyph, QdaoUiTypographyRole.Title);
            }

            if (parent is RectTransform parentRect)
                Tweening.UiInteractiveFeedback.AttachPopupReveal(parentRect);

            return new MountedShell(true, shellImg, titleLabel, closeBtn, new Rect(shellX, shellY, shellW, shellH));
        }

        /// <summary>创建与母壳同源的暖宣纸淡金边切片卡片（替代易压字的红云条或光秃纯色块）。</summary>
        public static Image CreatePaperCard(Transform parent, string name, float x, float y, float w, float h, Color fallback, bool raycast = false)
        {
            var card = LoadPaperCard();
            var img = QdaoUguiFactory.CreateImage(name, parent, x, y, w, h, card, raycast);
            if (card != null)
            {
                img.type = card.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                img.color = Color.white;
            }
            else
            {
                img.type = Image.Type.Simple;
                img.color = fallback;
            }
            TeamStyle.QdaoTeamWindowShell.AttachContactShadow(img, -2.5f, 0.14f);
            return img;
        }
    }
}
