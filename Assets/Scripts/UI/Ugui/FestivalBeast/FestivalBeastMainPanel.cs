using System;
using MmorpgClient.Game.FestivalBeast;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.FestivalBeast
{
    /// <summary>
    /// 瑞兽迎春活动主面板（对照 01-activity-main.png，全部文本、进度、时间窗与按钮态由服务端权威视图模型驱动）。
    /// 布局设计基准 2560×1080，主框 1760×900 居中并随外层 SafeArea 自动缩放适配多分辨率。
    /// </summary>
    public sealed class FestivalBeastMainPanel : MonoBehaviour
    {
        private const string MasterRoot = "UI/Ugui/FestivalBeastV1/Master1to1";
        private const float MasterW = 1752f;
        private const float MasterH = 897f;
        private const float FrameX = 400f;
        private const float FrameY = 90f;
        private const float FrameW = 1760f;
        private const float FrameH = 900f;

        private Action _onClose;
        private Action _onOpenRules;
        private Action _onRefresh;
        private Action _onPrimaryAction;
        private Action _onOpenPets;
        private Action _onOpenMaterialClaim;
        private Action _onOpenAppearance;

        public bool IsVisible => gameObject.activeSelf;

        public void Configure(
            Action onClose,
            Action onOpenRules,
            Action onRefresh,
            Action onPrimaryAction,
            Action onOpenPets,
            Action onOpenMaterialClaim,
            Action onOpenAppearance)
        {
            _onClose = onClose;
            _onOpenRules = onOpenRules;
            _onRefresh = onRefresh;
            _onPrimaryAction = onPrimaryAction;
            _onOpenPets = onOpenPets;
            _onOpenMaterialClaim = onOpenMaterialClaim;
            _onOpenAppearance = onOpenAppearance;
        }

        public void Show(FestivalBeastMainPanelViewModel vm)
        {
            gameObject.SetActive(true);
            Render(vm);
        }

        public void Hide() => gameObject.SetActive(false);

        public void Render(FestivalBeastMainPanelViewModel vm)
        {
            if (vm == null) return;
            FestivalBeastUiArt.Clear(transform);

            // 统一走 QdaoWindowShellV3 (TeamStyleCommon V2.1 模块化母壳)，停用旧暗褐 Master1to1 shell_empty
            var frame = QdaoUguiFactory.CreateCenteredRect("MainFrameRoot", transform, FrameW, FrameH);
            QdaoMaster1to1.AttachSafeFit(frame, 2143f, 1030f);
            string titleText = vm.IsDemoPreview ? vm.ActivityTitle + UiText.Get(UiTextIds.UI_FESTIVALBEAST_0004) : vm.ActivityTitle;
            var shell = QdaoWindowShellV3.MountCenteredOnFrame(
                frame, FrameW, FrameH, QdaoWindowShellKind.FestivalSpring, 1030f,
                titleText, _onClose,
                shellObjectName: "WindowFrame",
                titleObjectName: "TitleText",
                closeButtonName: "CloseButton",
                titleFontMax: 38f, titleFontMin: 22f);
            if (!shell.Mounted)
            {
                FestivalBeastUiArt.SlicedImage("WindowFrame", frame, 0f, 0f, FrameW, FrameH, "window_frame", FestivalBeastUiArt.Ivory, raycast: true);
                FestivalBeastUiArt.SimpleImage("TitlePlate", frame, (FrameW - 620f) * 0.5f, -18f, 620f, 104f, "title_plate", FestivalBeastUiArt.DeepJade);
                FestivalBeastUiArt.Text("TitleText", frame, (FrameW - 460f) * 0.5f, -6f, 460f, 76f,
                    titleText, 40f, FestivalBeastUiArt.Ivory, bold: true, alignment: TextAlignmentOptions.Center, autoSize: true);
                FestivalBeastUiArt.SimpleImage("LanternLeft", frame, 58f, 18f, 58f, 62f, "festival_icon_lantern", Color.clear);
                FestivalBeastUiArt.CloseButton(frame, FrameW - 86f, 10f, _onClose);
            }

            // 顶部信息条：阶段徽章 + 北京时间起止/倒计时 + 规则/刷新（整齐落入居中翠玉匾下方宣纸顶栏，零重叠）
            FestivalBeastUiArt.Text("PhaseBadge", frame, 66f, 94f, 224f, 44f,
                vm.PhaseBadgeText, 23f, FestivalBeastUiArt.DeepJade, bold: true, alignment: TextAlignmentOptions.MidlineLeft, autoSize: true);

            FestivalBeastUiArt.SlicedImage("TimeBar", frame, 298f, 90f, 1112f, 52f, "info_row", new Color(0.95f, 0.91f, 0.82f, 0.96f));
            FestivalBeastUiArt.Text("TimeWindowText", frame, 316f, 94f, 680f, 44f,
                vm.TimeWindowText, 20f, FestivalBeastUiArt.Ink, bold: false, autoSize: true);
            if (!string.IsNullOrEmpty(vm.CountdownText))
            {
                FestivalBeastUiArt.Text("CountdownText", frame, 1004f, 94f, 388f, 44f,
                    vm.CountdownText, 21f, FestivalBeastUiArt.Cinnabar, bold: true, alignment: TextAlignmentOptions.MidlineRight, autoSize: true);
            }

            FestivalBeastUiArt.Button("TopRulesBtn", frame, 1424f, 90f, 126f, 52f,
                UiText.Get(UiTextIds.UI_FESTIVALBEAST_0005), _onOpenRules, enabled: true, primary: false, fontSize: 22f);
            FestivalBeastUiArt.Button("TopRefreshBtn", frame, 1562f, 90f, 128f, 52f,
                UiText.Get(UiTextIds.UI_BATTLE_0456), _onRefresh, enabled: vm.ShowRefreshButton, primary: false, fontSize: 22f);

            // 左侧：春禧兽展示台与立绘
            FestivalBeastUiArt.SimpleImage("PetPedestal", frame, 64f, 182f, 500f, 560f, "pet_display", new Color(0.92f, 0.89f, 0.8f, 0.5f));
            FestivalBeastUiArt.SimpleImage("BeastIllustration", frame, 82f, 178f, 470f, 430f, "beast_illustration", Color.clear);
            FestivalBeastUiArt.Text("BeastNameTag", frame, 94f, 704f, 440f, 44f,
                UiText.Get(UiTextIds.UI_FESTIVALBEAST_0006), 24f, FestivalBeastUiArt.DeepJade, bold: true, alignment: TextAlignmentOptions.Center, autoSize: true);
            if (vm.ShowClaimedPetReceipt)
            {
                FestivalBeastUiArt.SlicedImage("ClaimReceiptCard", frame, 64f, 754f, 500f, 96f, "content_card", new Color(0.89f, 0.94f, 0.88f, 0.98f));
                FestivalBeastUiArt.Text("ClaimReceiptText", frame, 84f, 762f, 460f, 80f,
                    vm.ClaimedPetReceiptText, 19f, FestivalBeastUiArt.DeepJade, bold: true, wrap: true, alignment: TextAlignmentOptions.MidlineLeft, autoSize: true);
            }

            // 右侧主体：累计三胜目标 + 三节点进度条（单一目标，非三个领奖箱）
            const float rightX = 602f;
            const float rightW = 1090f;

            FestivalBeastUiArt.SlicedImage("GoalCard", frame, rightX, 162f, rightW, 184f, "content_card", FestivalBeastUiArt.Ivory);
            FestivalBeastUiArt.Text("GoalTitle", frame, rightX + 32f, 174f, 760f, 46f,
                vm.GoalSummaryText, 28f, FestivalBeastUiArt.DeepJade, bold: true, autoSize: true);
            FestivalBeastUiArt.Text("ProgressCounter", frame, rightX + rightW - 220f, 172f, 186f, 50f,
                vm.ProgressText, 34f, FestivalBeastUiArt.Cinnabar, bold: true, alignment: TextAlignmentOptions.MidlineRight);

            // 进度轨道与 3 枚累计节点
            const float trackX = rightX + 76f;
            const float trackY = 258f;
            const float trackW = 730f;
            FestivalBeastUiArt.ProgressBar(frame, trackX, trackY, trackW, 34f, vm.ProgressRatio);
            uint required = Math.Max(1u, vm.RequiredWins);
            for (uint i = 0; i < 3u; ++i)
            {
                bool done = vm.CurrentWins > i;
                float nodeCenterX = trackX + (i == 0 ? 40f : i == 1 ? trackW * 0.5f : trackW - 40f);
                FestivalBeastUiArt.SimpleImage("ProgressNode_" + (i + 1), frame,
                    nodeCenterX - 36f, trackY - 20f, 72f, 72f,
                    done ? "progress_done" : "progress_pending", done ? FestivalBeastUiArt.DeepJade : FestivalBeastUiArt.Muted);
            }
            FestivalBeastUiArt.Text("ProgressNote", frame, rightX + 830f, 240f, 232f, 72f,
                UiText.Format(UiTextIds.UI_FESTIVALBEAST_0007,required), 19f, FestivalBeastUiArt.Muted, wrap: true, alignment: TextAlignmentOptions.Center);

            // 收益区：独立两行，严格区分「今日/当期还能赚取」与「已赚取未领取跨日余额」
            FestivalBeastUiArt.SlicedImage("EarnableRow", frame, rightX, 360f, rightW, 74f, "info_row", FestivalBeastUiArt.Ivory);
            FestivalBeastUiArt.SimpleImage("EarnableIcon", frame, rightX + 18f, 372f, 50f, 50f, "activity_icon_taiji", Color.clear);
            FestivalBeastUiArt.Text("EarnableText", frame, rightX + 80f, 368f, rightW - 104f, 58f,
                vm.EarnableMaterialText, 22f, FestivalBeastUiArt.Ink, bold: true, wrap: true, autoSize: true);

            FestivalBeastUiArt.SlicedImage("AvailableRow", frame, rightX, 444f, rightW, 74f, "info_row", FestivalBeastUiArt.Ivory);
            FestivalBeastUiArt.SimpleImage("AvailableIcon", frame, rightX + 18f, 456f, 50f, 50f, "festival_icon_lantern", Color.clear);
            FestivalBeastUiArt.Text("AvailableText", frame, rightX + 80f, 452f, rightW - 280f, 58f,
                vm.AvailableMaterialText, 22f, FestivalBeastUiArt.DeepJade, bold: true, wrap: true, autoSize: true);
            FestivalBeastUiArt.Button("MaterialClaimJumpBtn", frame, rightX + rightW - 186f, 455f, 168f, 52f,
                UiText.Get(UiTextIds.UI_FESTIVALBEAST_0008), _onOpenMaterialClaim, enabled: vm.CanJumpMaterialClaim, primary: false, fontSize: 21f);

            // 准备区：当前出战宝宝 + 查看宝宝入口 + 点名机制短说明
            FestivalBeastUiArt.SimpleImage("PetPrepSlot", frame, rightX, 534f, rightW, 146f, "pet_info_slot", FestivalBeastUiArt.Ivory, preserveAspect: false);
            FestivalBeastUiArt.SimpleImage("PetPortraitFrame", frame, rightX + 20f, 550f, 114f, 114f, "portrait_frame", FestivalBeastUiArt.WarmGold);
            FestivalBeastUiArt.SimpleImage("PetPortraitArt", frame, rightX + 30f, 560f, 94f, 94f, "beast_portrait", Color.clear);
            FestivalBeastUiArt.Text("ActivePetNameText", frame, rightX + 148f, 546f, rightW - 350f, 42f,
                vm.ActivePetLabel, 24f, FestivalBeastUiArt.DeepJade, bold: true, autoSize: true);
            FestivalBeastUiArt.Text("ActivePetHintText", frame, rightX + 148f, 588f, rightW - 350f, 34f,
                vm.ActivePetHintText, 19f, FestivalBeastUiArt.Muted, autoSize: true);
            FestivalBeastUiArt.Text("CombatTipText", frame, rightX + 148f, 624f, rightW - 350f, 42f,
                vm.CombatTipText, 19f, FestivalBeastUiArt.WarnAmber, bold: true, wrap: true, autoSize: true);
            FestivalBeastUiArt.Button("ViewPetsBtn", frame, rightX + rightW - 186f, 580f, 168f, 56f,
                UiText.Get(UiTextIds.UI_FESTIVALBEAST_0009), _onOpenPets, enabled: true, primary: false, fontSize: 22f);

            // 状态提示行（异常 / 恢复 / 未同步）
            if (!string.IsNullOrEmpty(vm.StatusBannerText))
            {
                FestivalBeastUiArt.Text("StatusBannerText", frame, rightX + 12f, 690f, rightW - 24f, 42f,
                    vm.StatusBannerText, 21f, vm.StatusBannerIsError ? FestivalBeastUiArt.Cinnabar : FestivalBeastUiArt.DeepJade,
                    bold: true, wrap: true, alignment: TextAlignmentOptions.MidlineLeft, autoSize: true);
            }

            // 底部按钮行：活动规则 + 低优先级人物外观 + 严格优先级主按钮
            FestivalBeastUiArt.Button("BottomRulesBtn", frame, rightX, 748f, 210f, 76f,
                UiText.Get(UiTextIds.UI_FESTIVALBEAST_0010), _onOpenRules, enabled: true, primary: false, fontSize: 26f);

            if (vm.ShowAppearanceEntry)
            {
                FestivalBeastUiArt.Button("AppearanceEntryBtn", frame, rightX + 228f, 756f, 178f, 60f,
                    UiText.Get(UiTextIds.UI_FESTIVALBEAST_0011), _onOpenAppearance, enabled: true, primary: false, fontSize: 21f);
            }

            if (vm.PrimaryButtonKind != FestivalBeastPrimaryButtonKind.Hidden)
            {
                FestivalBeastUiArt.Button("PrimaryActionBtn", frame, rightX + rightW - 390f, 742f, 390f, 88f,
                    vm.PrimaryButtonText, _onPrimaryAction, enabled: vm.PrimaryButtonEnabled, primary: true, fontSize: 32f);
            }

            FestivalBeastUiArt.Text("PrimarySubtext", frame, rightX + 420f, 832f, rightW - 420f, 42f,
                vm.PrimarySubtext, 19f, FestivalBeastUiArt.Muted, wrap: true, alignment: TextAlignmentOptions.MidlineRight, autoSize: true);
        }

        /// <summary>
        /// 1:1 同源母图还原（01-activity-main.png 1752×897 原像素装配，静态区 0 差，完整保留全部权威服务端字段与回调）。
        /// </summary>
        private bool TryRenderMaster1to1(FestivalBeastMainPanelViewModel vm)
        {
            var frame = QdaoMaster1to1.MountMasterFrame(
                transform, "MainFrameRoot", MasterRoot, "shell_empty", MasterW, MasterH, out _);
            if (frame == null) return false;

            // 1. 顶部居中翡翠玉匾标题 + 右上朱砂圆扣关闭热区
            string titleText = vm.IsDemoPreview ? vm.ActivityTitle + UiText.Get(UiTextIds.UI_FESTIVALBEAST_0004) : vm.ActivityTitle;
            var titleRect = QdaoMaster1to1.TryGetLayoutRect(MasterRoot, "titleLabel", out var tr) ? tr : new Rect(706f, 62f, 340f, 70f);
            QdaoMaster1to1.CreateStyledText(frame, "TitleText", titleText,
                titleRect.x, titleRect.y, titleRect.width, titleRect.height,
                44f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 24f);

            var closeRect = QdaoMaster1to1.TryGetLayoutRect(MasterRoot, "closeHit", out var cr) ? cr : new Rect(1562f, 56f, 98f, 98f);
            var closeBtn = QdaoUguiFactory.CreateHitButton("CloseButton", frame, closeRect.x, closeRect.y, closeRect.width, closeRect.height);
            if (_onClose != null) closeBtn.onClick.AddListener(() => _onClose());

            // 2. 顶部轻信息条（阶段徽章 + 北京时间窗 + 倒计时 + 刷新按钮，落在玉匾下宣纸留白带内，零压边）
            string metaLine = string.IsNullOrEmpty(vm.CountdownText)
                ? $"{vm.PhaseBadgeText} · {vm.TimeWindowText}"
                : $"{vm.PhaseBadgeText} · {vm.TimeWindowText} · {vm.CountdownText}";
            QdaoMaster1to1.CreateStyledText(frame, "TimeWindowText", metaLine,
                618f, 138f, vm.ShowRefreshButton ? 810f : 920f, 32f,
                18f, FestivalBeastUiArt.Ink, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 13f);
            if (vm.ShowRefreshButton)
            {
                FestivalBeastUiArt.Button("TopRefreshBtn", frame, 1436f, 136f, 102f, 34f,
                    UiText.Get(UiTextIds.UI_BATTLE_0456), _onRefresh, enabled: true, primary: false, fontSize: 17f);
            }

            // 3. 副标题锦带 + 三节点进度条 + 2/3 计数器
            var subRect = QdaoMaster1to1.TryGetLayoutRect(MasterRoot, "subtitleLabel", out var sr) ? sr : new Rect(842f, 178f, 398f, 50f);
            QdaoMaster1to1.CreateStyledText(frame, "GoalTitle", vm.GoalSummaryText,
                subRect.x, subRect.y, subRect.width, subRect.height,
                30f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 18f);

            var l0 = QdaoMaster1to1.TryGetLayoutRect(MasterRoot, "progressLink0", out var rL0) ? rL0 : new Rect(820f, 301f, 123f, 9f);
            var l1 = QdaoMaster1to1.TryGetLayoutRect(MasterRoot, "progressLink1", out var rL1) ? rL1 : new Rect(1027f, 301f, 120f, 9f);
            if (vm.CurrentWins >= 2u)
                QdaoUguiFactory.CreateImage("ProgressLink0Fill", frame, l0.x, l0.y, l0.width, l0.height, null, false).color = QdaoUguiTheme.Html("#2E8662");
            if (vm.CurrentWins >= 3u)
                QdaoUguiFactory.CreateImage("ProgressLink1Fill", frame, l1.x, l1.y, l1.width, l1.height, null, false).color = QdaoUguiTheme.Html("#2E8662");

            var doneSprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, "node_done");
            Rect[] nodeRects =
            {
                QdaoMaster1to1.TryGetLayoutRect(MasterRoot, "progressNode0", out var n0) ? n0 : new Rect(734f, 261f, 88f, 88f),
                QdaoMaster1to1.TryGetLayoutRect(MasterRoot, "progressNode1", out var n1) ? n1 : new Rect(941f, 261f, 88f, 88f),
                QdaoMaster1to1.TryGetLayoutRect(MasterRoot, "progressNode2", out var n2) ? n2 : new Rect(1145f, 260f, 88f, 88f),
            };
            for (uint i = 0; i < 3u; ++i)
            {
                if (vm.CurrentWins > i && doneSprite != null)
                {
                    var nr = nodeRects[i];
                    var nodeImg = QdaoUguiFactory.CreateImage("ProgressNode_" + (i + 1), frame, nr.x, nr.y, nr.width, nr.height, doneSprite, false);
                    nodeImg.type = Image.Type.Simple;
                    nodeImg.color = Color.white;
                }
            }

            var cntRect = QdaoMaster1to1.TryGetLayoutRect(MasterRoot, "progressCounter", out var pr) ? pr : new Rect(1322f, 276f, 118f, 52f);
            QdaoMaster1to1.CreateStyledText(frame, "ProgressCounter", vm.ProgressText,
                cntRect.x, cntRect.y, cntRect.width, cntRect.height,
                32f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 20f);

            // 4. 左侧已领神兽回执（若已领取，贴合底座下方留白）
            if (vm.ShowClaimedPetReceipt)
            {
                FestivalBeastUiArt.SlicedImage("ClaimReceiptCard", frame, 108f, 742f, 468f, 86f, "content_card", new Color(0.92f, 0.95f, 0.89f, 0.96f));
                QdaoMaster1to1.CreateStyledText(frame, "ClaimReceiptText", vm.ClaimedPetReceiptText,
                    124f, 748f, 436f, 74f, 18f, FestivalBeastUiArt.DeepJade, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.MidlineLeft, wrap: true, autoSize: true, minFontSize: 13f);
            }

            // 5. 三条原图精绘信息框（原图自带晶石/金花/春禧兽圆像与空行框，直接灌入动态文案与快捷入口）
            QdaoMaster1to1.CreateStyledText(frame, "EarnableText", vm.EarnableMaterialText,
                776f, 366f, 708f, 66f, 22f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.MidlineLeft, wrap: true, autoSize: true, minFontSize: 15f);

            QdaoMaster1to1.CreateStyledText(frame, "AvailableText", vm.AvailableMaterialText,
                776f, 460f, 540f, 66f, 22f, FestivalBeastUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, wrap: true, autoSize: true, minFontSize: 15f);
            FestivalBeastUiArt.Button("MaterialClaimJumpBtn", frame, 1324f, 468f, 154f, 50f,
                UiText.Get(UiTextIds.UI_FESTIVALBEAST_0008), _onOpenMaterialClaim, enabled: vm.CanJumpMaterialClaim, primary: false, fontSize: 19f);

            QdaoMaster1to1.CreateStyledText(frame, "ActivePetNameText", vm.ActivePetLabel,
                814f, 562f, 542f, 38f, 23f, FestivalBeastUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 16f);
            QdaoMaster1to1.CreateStyledText(frame, "ActivePetHintText", vm.ActivePetHintText,
                814f, 600f, 542f, 32f, 18f, FestivalBeastUiArt.Muted, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 13f);
            QdaoMaster1to1.CreateStyledText(frame, "CombatTipText", vm.CombatTipText,
                814f, 634f, 542f, 56f, 18f, FestivalBeastUiArt.WarnAmber, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.MidlineLeft, wrap: true, autoSize: true, minFontSize: 13f);
            FestivalBeastUiArt.Button("ViewPetsBtn", frame, 1364f, 602f, 152f, 54f,
                UiText.Get(UiTextIds.UI_FESTIVALBEAST_0009), _onOpenPets, enabled: true, primary: false, fontSize: 20f);

            // 6. 状态提示行（异常 / 恢复 / 未同步）
            if (!string.IsNullOrEmpty(vm.StatusBannerText))
            {
                QdaoMaster1to1.CreateStyledText(frame, "StatusBannerText", vm.StatusBannerText,
                    612f, 706f, 920f, 26f, 17f,
                    vm.StatusBannerIsError ? FestivalBeastUiArt.Cinnabar : FestivalBeastUiArt.DeepJade,
                    QdaoUiTypographyRole.Body, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 12f);
            }

            // 7. 底部同源精绘按钮（「活动规则」+ 主操作大钮 + 外观低优先入口 + 副文案）
            var rulesRect = QdaoMaster1to1.TryGetLayoutRect(MasterRoot, "btnRules", out var br) ? br : new Rect(608f, 736f, 260f, 88f);
            QdaoMaster1to1.CreateMasterButton(frame, "BottomRulesBtn", UiText.Get(UiTextIds.UI_FESTIVALBEAST_0010),
                rulesRect.x, rulesRect.y, rulesRect.width, rulesRect.height,
                MasterRoot, "btn_rules", _onOpenRules, primary: false, fontSize: 30f, enabled: true);

            if (vm.ShowAppearanceEntry)
            {
                FestivalBeastUiArt.Button("AppearanceEntryBtn", frame, 610f, 826f, 256f, 38f,
                    UiText.Get(UiTextIds.UI_FESTIVALBEAST_0011), _onOpenAppearance, enabled: true, primary: false, fontSize: 17f);
            }

            if (vm.PrimaryButtonKind != FestivalBeastPrimaryButtonKind.Hidden)
            {
                var primRect = QdaoMaster1to1.TryGetLayoutRect(MasterRoot, "btnPrimary", out var bpr) ? bpr : new Rect(906f, 718f, 448f, 118f);
                QdaoMaster1to1.CreateMasterButton(frame, "PrimaryActionBtn", vm.PrimaryButtonText,
                    primRect.x, primRect.y, primRect.width, primRect.height,
                    MasterRoot, "btn_primary", _onPrimaryAction, primary: true, fontSize: 42f, enabled: vm.PrimaryButtonEnabled);
            }

            if (!string.IsNullOrEmpty(vm.PrimarySubtext))
            {
                QdaoMaster1to1.CreateStyledText(frame, "PrimarySubtext", vm.PrimarySubtext,
                    906f, 836f, 448f, 30f, 17f, FestivalBeastUiArt.Muted, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);
            }
            return true;
        }
    }
}
