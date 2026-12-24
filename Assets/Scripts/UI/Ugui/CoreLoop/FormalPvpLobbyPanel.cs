using System.Collections.Generic;
using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Ranked;
using MmorpgClient.Game.Season;
using MmorpgClient.Game.Team;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.Ranked;
using MmorpgClient.UI.Ugui.Team;
using MmorpgClient.UI.Ugui.TeamStyle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.CoreLoop
{
    /// <summary>
    /// 正式人宠会武 1V1～5V5 五档规模大厅（1:1 对齐 14-formal-pvp-1v1-5v5-lobby-preview.png，
    /// 100% 由 QdaoTeamWindowShell 1491×813 公共图集模块拼装，横屏 1920×1080 scale=1.000 零模糊、竖屏等比居中无裁切）：
    /// - 仅展示本人真实养成与服务端开放的 1V1 / 2V2 / 3V3 / 4V4 / 5V5 五档规模，严禁出现免费 3×3 预设；
    /// - 顶栏：左侧三页签（首领试炼 / 首季轮换 / 人宠会武）+ 右侧四档案抽屉（排行榜 / 赛季记录 / 玉符称号 / 问道名局）；
    /// - 段位荣誉横幅：当前段位徽章与分值、升段提示、本季有效场次与 6 胜锋芒进度条；
    /// - 中部五联竖卡：1V1～5V5 精绘圆徽 + 规模大字 + 翠玉/宣纸状态胶囊 + 组队规则说明；
    /// - 底部养成与匹配区：战前换流派快捷条、装备/灵宠/赛季印摘要跳转、实时排队进度条、组队与主匹配按钮。
    /// </summary>
    public sealed class FormalPvpLobbyPanel : MonoBehaviour
    {
        private const float BodyW = 1491f;
        private const float BodyH = 813f;
        private const string IconsRoot = "UI/Ugui/TeamStyleCommon/Icons/";

        private static readonly string[] ScaleMedallionIcons =
        {
            "icon_tab_swords_v5",
            "icon_hub_duel_v5",
            "icon_tab_boss_v5",
            "icon_hub_wuxing_v5",
            "icon_hub_pvp_v5",
        };

        private CoreGameplayUiRoot _root;
        private CoreGameplayLoopClient _core;
        private GameClient _game;
        private TeamClient _observedTeam;
        private ulong _observedTeamSerial;
        private uint _selectedSize;
        private bool _queuePromptDismissed;
        private bool _confirmNoPetOpen;
        private uint _lastQueuedSeconds;
        private float _nextQueueRefreshAt;

        public bool IsVisible => gameObject.activeSelf;

        public void Initialize(CoreGameplayUiRoot root, CoreGameplayLoopClient core, GameClient game)
        {
            _root = root;
            _core = core;
            _game = game;
            _selectedSize = 0;
            Refresh();
            Hide();
        }

        public void Show()
        {
            if (IsVisible) return;
            uint preferred = _game?.Ranked?.SelectedTeamSize ?? 0u;
            if (preferred >= 1u && preferred <= 5u) _selectedSize = preferred;
            gameObject.SetActive(true);
            PreBattleLoadoutQuickBar.EnsureRequested(_game?.Features);
            Refresh();
        }

        public void Hide()
        {
            _confirmNoPetOpen = false;
            gameObject.SetActive(false);
        }

        public void Tick()
        {
            if (!IsVisible || _game?.Battle == null) return;
            var team = TeamUiRoot.Instance?.Client;
            ulong teamSerial = team?.ViewSerial ?? 0ul;
            if (!ReferenceEquals(team, _observedTeam) || teamSerial != _observedTeamSerial)
            {
                _observedTeam = team;
                _observedTeamSerial = teamSerial;
                Refresh();
                return;
            }
            if (Time.unscaledTime < _nextQueueRefreshAt) return;
            _nextQueueRefreshAt = Time.unscaledTime + 1f;
            var status = _game.Battle.LastQueueStatus;
            uint seconds = status?.QueuedSeconds ?? 0u;
            if (seconds != _lastQueuedSeconds) Refresh();
        }

        public void Refresh()
        {
            if (_root == null || _core == null || _game == null) return;
            var scales = _core.BuildFormalPvpScales();
            if (scales == null) return;
            bool selectedValid = false;
            for (int i = 0; i < scales.Count; ++i)
                if (scales[i].TeamSize == _selectedSize && scales[i].CanEnterWithCurrentParty) selectedValid = true;
            if (!selectedValid)
            {
                _selectedSize = 0;
                for (int i = 0; i < scales.Count; ++i)
                    if (scales[i].CanEnterWithCurrentParty) { _selectedSize = scales[i].TeamSize; break; }
            }
            if (_game.Ranked != null && _selectedSize >= 1u && _selectedSize <= 5u)
                _game.Ranked.SelectedTeamSize = _selectedSize;

            var phase = _game.Battle?.Phase ?? BattlePhase.None;
            if (phase != BattlePhase.Queued) _queuePromptDismissed = false;
            if (phase != BattlePhase.None) _confirmNoPetOpen = false;

            CoreLoopUiArt.Clear(transform);
            var win = QdaoTeamWindowShell.CreateWindow(
                transform, "FormalPvp", BodyW, BodyH,
                UiText.Get(UiTextIds.GAME_CORELOOP_0216), _root.OpenHub);
            var content = win.ContentRoot;

            // 1. 顶栏左：三玩法切换胶囊组（首领试炼 / 首季轮换 / 人宠会武）
            QdaoTeamWindowShell.CreateCard(content, "TopTabsTray", 32f, 52f, 540f, 56f);
            QdaoTeamWindowShell.CreateButton(content, "SeasonTab_0", 40f, 58f, 168f, 44f,
                UiText.Get(UiTextIds.UI_CORELOOP_0078), _root.OpenBossTrials, primary: false, compact: true, fontSize: 19f);
            QdaoTeamWindowShell.CreateButton(content, "SeasonTab_1", 216f, 58f, 168f, 44f,
                UiText.Get(UiTextIds.UI_SEASONECONOMYUIART_0001), _root.OpenRotations, primary: false, compact: true, fontSize: 19f);
            QdaoTeamWindowShell.CreateButton(content, "SeasonTab_2", 392f, 58f, 172f, 44f,
                UiText.Get(UiTextIds.UI_CORELOOP_0081), _root.OpenFormalPvp, primary: true, compact: true, fontSize: 19f);

            // 2. 顶栏右：四档案抽屉捷径胶囊组（排行榜 / 赛季记录 / 玉符与称号 / 问道名局）
            QdaoTeamWindowShell.CreateCard(content, "TopDrawerTray", 856f, 52f, 603f, 56f);
            QdaoTeamWindowShell.CreateButton(content, "RankedDrawerBoard", 864f, 58f, 140f, 44f,
                UiText.Get(UiTextIds.UI_CORELOOP_0143), () => _root.OpenRankedDrawer(RankedDrawerTab.Leaderboard), primary: false, compact: true, fontSize: 17f);
            QdaoTeamWindowShell.CreateButton(content, "RankedDrawerRecord", 1012f, 58f, 142f, 44f,
                UiText.Get(UiTextIds.UI_CORELOOP_0144), () => _root.OpenRankedDrawer(RankedDrawerTab.SeasonRecord), primary: false, compact: true, fontSize: 17f);
            QdaoTeamWindowShell.CreateButton(content, "RankedDrawerCosmetics", 1162f, 58f, 142f, 44f,
                UiText.Get(UiTextIds.UI_CORELOOP_0145), () => _root.OpenRankedDrawer(RankedDrawerTab.Cosmetics), primary: false, compact: true, fontSize: 17f);
            QdaoTeamWindowShell.CreateButton(content, "RankedDrawerFeatured", 1312f, 58f, 140f, 44f,
                UiText.Get(UiTextIds.UI_CORELOOP_0146), () => _root.OpenRankedDrawer(RankedDrawerTab.FeaturedBuilds), primary: false, compact: true, fontSize: 17f);

            // 3. 段位荣誉与 6 胜锋芒横幅（x=32, y=118, w=1427, h=86）
            DrawRankedHonorBanner(content);

            // 4. 中部 1V1～5V5 五联圆徽卡片（x=32..1459, y=216, h=350）
            DrawFiveScaleCards(content, scales, phase);

            // 5. 本人真实养成三联摘要 + 战前换流派快捷条（y=578..686）
            DrawOwnProgressionAndLoadout(content, phase);

            // 6. 底部实时排队条 + 组队 + 主匹配按钮（y=694..774）
            DrawQueueStatusAndActions(content, phase);

            if (_confirmNoPetOpen && phase == BattlePhase.None)
                DrawNoPetConfirmModal(content);
        }

        private void DrawRankedHonorBanner(RectTransform content)
        {
            QdaoTeamWindowShell.CreateCard(content, "OwnProgressionBanner", 32f, 118f, 1427f, 86f, highlighted: true);
            var profile = _game.Ranked?.Profile;
            var progress = profile?.CurrentProgress;
            var tier = progress?.CurrentTier ?? Match.RankedTier.Unspecified;
            bool qualified = progress?.Qualified == true;

            var badgeSprite = RankedArtCatalog.RankBadge(tier);
            var badge = QdaoUguiFactory.CreateImage("TierBadge", content, 48f, 128f, 66f, 66f, badgeSprite, false);
            badge.preserveAspect = true;
            badge.gameObject.SetActive(badgeSprite != null);

            string tierText = progress != null
                ? UiText.Format(UiTextIds.GAME_CORELOOP_0249, RankedFormatting.TierDisplayName(tier, qualified), RankedFormatting.FormatRating(progress.RatingCenti))
                : UiText.Get(UiTextIds.UI_CORELOOP_0148);
            string nextTier = profile != null ? profile.GetNextTierHint() : UiText.Get(UiTextIds.UI_CORELOOP_0149);
            float leftX = badgeSprite != null ? 124f : 52f;

            var tierLbl = QdaoTeamWindowShell.CreateInkText(content, "RankTierLine", leftX, 126f, 590f, 34f,
                tierText, 23f, CoreLoopUiArt.DeepJade, wrap: false, alignment: TextAlignmentOptions.MidlineLeft,
                role: QdaoUiTypographyRole.Heading);
            tierLbl.enableAutoSizing = true;
            tierLbl.fontSizeMin = 15f;
            tierLbl.fontSizeMax = 23f;

            var nextLbl = QdaoTeamWindowShell.CreateInkText(content, "RankNextTier", leftX, 162f, 590f, 30f,
                nextTier, 16f, QdaoTeamWindowShell.MutedInk, wrap: false, alignment: TextAlignmentOptions.MidlineLeft);
            nextLbl.enableAutoSizing = true;
            nextLbl.fontSizeMin = 12f;
            nextLbl.fontSizeMax = 16f;

            uint validMatches = progress?.ValidMatches ?? 0u;
            uint wins = progress?.Wins ?? 0u;
            uint winTarget = profile?.MilestoneWinMatches ?? RankedFormatting.DefaultMilestoneWinMatches;
            string winHint = profile != null ? profile.GetWinMilestoneHint() : RankedFormatting.WinMilestoneHint(0u);

            var ownProg = QdaoTeamWindowShell.CreateInkText(content, "OwnProgression", 730f, 126f, 708f, 32f,
                UiText.Format(UiTextIds.UI_CORELOOP_0150, validMatches, RankedFormatting.NextMilestoneHint(validMatches)),
                18f, CoreLoopUiArt.DeepJade, wrap: false, alignment: TextAlignmentOptions.MidlineRight,
                role: QdaoUiTypographyRole.Heading);
            ownProg.enableAutoSizing = true;
            ownProg.fontSizeMin = 13f;
            ownProg.fontSizeMax = 18f;

            float winRatio = winTarget > 0u ? Mathf.Clamp01((float)wins / winTarget) : 0f;
            var trackSprite = QdaoTeamWindowShell.LoadHud("bar_track");
            var fillSprite = QdaoTeamWindowShell.LoadHud("bar_fill_hp") ?? QdaoTeamWindowShell.LoadHud("bar_fill_exp");
            const float barX = 740f;
            const float barY = 166f;
            const float barW = 216f;
            const float barH = 20f;
            if (trackSprite != null)
            {
                var trackImg = QdaoUguiFactory.CreateImage("FangmangTrack", content, barX, barY, barW, barH, trackSprite, false);
                trackImg.type = trackSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                trackImg.color = Color.white;
                if (winRatio > 0f)
                {
                    float fillW = Mathf.Max(6f, (barW - 6f) * winRatio);
                    var fillImg = QdaoUguiFactory.CreateImage("FangmangFill", content, barX + 3f, barY + 2f, fillW, barH - 4f, fillSprite, false);
                    fillImg.type = fillSprite != null && fillSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                    fillImg.color = fillSprite != null ? Color.white : CoreLoopUiArt.Jade;
                }
            }

            float msX = trackSprite != null ? barX + barW + 12f : 740f;
            var milestoneLbl = QdaoTeamWindowShell.CreateInkText(content, "MilestoneSummary", msX, 162f, 1438f - msX, 28f,
                winHint, 16f, CoreLoopUiArt.Warning, wrap: false, alignment: TextAlignmentOptions.MidlineRight,
                role: QdaoUiTypographyRole.Heading);
            milestoneLbl.enableAutoSizing = true;
            milestoneLbl.fontSizeMin = 12f;
            milestoneLbl.fontSizeMax = 16f;
        }

        private void DrawFiveScaleCards(RectTransform content, IReadOnlyList<PvpScaleSlotView> scales, BattlePhase phase)
        {
            int count = scales.Count;
            if (count <= 0) return;
            const float startX = 32f;
            const float totalW = 1427f;
            const float gap = 14f;
            float cardW = count > 1 ? (totalW - gap * (count - 1)) / count : totalW;
            const float cardY = 216f;
            const float cardH = 348f;

            var pillPri = QdaoTeamWindowShell.LoadCommon("win_btn_primary");
            var pillSec = QdaoTeamWindowShell.LoadCommon("win_btn_secondary");

            for (int i = 0; i < count; ++i)
            {
                var slot = scales[i];
                if (slot == null) continue;
                float x = startX + i * (cardW + gap);
                bool selected = slot.TeamSize == _selectedSize;
                uint targetSize = slot.TeamSize;

                var cardImg = QdaoTeamWindowShell.CreateCard(content, "ScaleCard" + targetSize, x, cardY, cardW, cardH, highlighted: selected);
                if (selected)
                {
                    var outline = cardImg.gameObject.AddComponent<Outline>();
                    outline.effectColor = QdaoUguiTheme.Html("#2E7D5B");
                    outline.effectDistance = new Vector2(2f, -2f);
                }

                string iconKey = ScaleMedallionIcons[Mathf.Clamp((int)targetSize - 1, 0, ScaleMedallionIcons.Length - 1)];
                var medallion = QdaoUguiTheme.TryLoadSprite(IconsRoot + iconKey);
                if (medallion != null)
                {
                    var mImg = QdaoUguiFactory.CreateImage("ScaleMedallion" + targetSize, content,
                        x + (cardW - 116f) * 0.5f, cardY + 18f, 116f, 116f, medallion, false);
                    mImg.preserveAspect = true;
                    if (!slot.ServerOpen)
                        mImg.color = new Color(0.82f, 0.82f, 0.78f, 0.75f);
                }

                var nameLbl = QdaoTeamWindowShell.CreateInkText(content, "ScaleName" + targetSize,
                    x + 14f, cardY + 142f, cardW - 28f, 44f, slot.Label, 34f,
                    slot.ServerOpen ? CoreLoopUiArt.DeepJade : QdaoTeamWindowShell.MutedInk,
                    wrap: false, alignment: TextAlignmentOptions.Center, role: QdaoUiTypographyRole.Title);
                nameLbl.enableAutoSizing = true;
                nameLbl.fontSizeMin = 22f;
                nameLbl.fontSizeMax = 34f;

                var pillSp = selected ? pillPri : pillSec;
                float pillW = Mathf.Min(232f, cardW - 28f);
                float pillX = x + (cardW - pillW) * 0.5f;
                if (pillSp != null)
                {
                    var pillImg = QdaoUguiFactory.CreateImage("ScaleBadgePlate" + targetSize, content,
                        pillX, cardY + 196f, pillW, 44f, pillSp, false);
                    pillImg.type = pillSp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                    pillImg.color = slot.CanEnterWithCurrentParty || selected ? Color.white : new Color(0.88f, 0.86f, 0.82f, 0.82f);
                }

                var badgeLbl = QdaoTeamWindowShell.CreateInkText(content, "ScaleBadge" + targetSize,
                    pillX + 16f, cardY + 198f, pillW - 32f, 40f, slot.BadgeText, 17f,
                    selected ? QdaoTeamWindowShell.Ivory : (slot.ServerOpen ? CoreLoopUiArt.DeepJade : QdaoTeamWindowShell.MutedInk),
                    wrap: false, alignment: TextAlignmentOptions.Center,
                    role: selected ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
                badgeLbl.enableAutoSizing = true;
                badgeLbl.fontSizeMin = 12f;
                badgeLbl.fontSizeMax = 17f;

                var div = QdaoUguiFactory.CreateImage("ScaleRule" + targetSize, content, x + 28f, cardY + 252f, cardW - 56f, 1f, null, false);
                div.color = QdaoTeamWindowShell.HairlineGold;

                string reasonText = !string.IsNullOrEmpty(slot.BlockedReason)
                    ? slot.BlockedReason
                    : UiText.Get(UiTextIds.UI_CORELOOP_0147);
                var reasonLbl = QdaoTeamWindowShell.CreateInkText(content, "ScaleReason" + targetSize,
                    x + 16f, cardY + 260f, cardW - 32f, 72f, reasonText, 15.5f,
                    !string.IsNullOrEmpty(slot.BlockedReason) ? CoreLoopUiArt.Warning : QdaoTeamWindowShell.MutedInk,
                    wrap: true, alignment: TextAlignmentOptions.Center);
                reasonLbl.enableAutoSizing = true;
                reasonLbl.fontSizeMin = 12f;
                reasonLbl.fontSizeMax = 16f;

                var hit = QdaoUguiFactory.CreateHitButton("ChooseScale" + targetSize, content, x, cardY, cardW, cardH);
                hit.interactable = slot.CanEnterWithCurrentParty && phase == BattlePhase.None;
                hit.onClick.AddListener(() => SelectScale(targetSize));
            }
        }

        private void DrawOwnProgressionAndLoadout(RectTransform content, BattlePhase phase)
        {
            string equipSummary = UiText.Get(UiTextIds.UI_CORELOOP_0156);
            if (_game.Features?.Equipment?.Layout != null)
            {
                var wornSlots = EquipBagModel.Slots(_game.Features.Equipment);
                uint count = 0u;
                ulong totalEnhance = 0ul;
                for (int i = 0; i < wornSlots.Count; ++i)
                {
                    var item = wornSlots[i].Item;
                    if (item == null) continue;
                    ++count;
                    totalEnhance += item.EnhanceLevel;
                }
                equipSummary = count == 0 ? UiText.Get(UiTextIds.UI_CORELOOP_0157)
                    : UiText.Format(UiTextIds.UI_CORELOOP_0158, count, (float)totalEnhance / count);
            }

            string petSummary = UiText.Get(UiTextIds.UI_CORELOOP_0159);
            bool missingActivePet = false;
            var pets = _game.Pets?.Pets;
            if (pets != null)
            {
                if (pets.ActivePetId == 0)
                {
                    missingActivePet = true;
                    petSummary = UiText.Get(UiTextIds.UI_CORELOOP_0160);
                }
                else
                {
                    for (int i = 0; i < pets.Pets.Count; ++i)
                        if (pets.Pets[i].PetId == pets.ActivePetId)
                        { petSummary = UiText.Get(UiTextIds.UI_CORELOOP_0161) + pets.Pets[i].DisplayName; break; }
                }
            }

            var seasonSnap = _game.Season?.Snapshot;
            var seal = SeasonModels.FindEquippedSeal(seasonSnap);
            string affixName = SeasonModels.DescribeWeeklyAffixShort(seasonSnap?.WeeklyAffix?.AffixId ?? 0u);
            string sealSummary = seal != null
                ? (string.IsNullOrEmpty(affixName) ? UiText.Get(UiTextIds.UI_CORELOOP_0162) + seal.Name : UiText.Format(UiTextIds.UI_CORELOOP_0163, seal.Name, affixName))
                : UiText.Get(UiTextIds.GAME_CORELOOP_0252);

            // 左侧：战前换流派条（x=32, y=578, w=574, h=50）
            QdaoTeamWindowShell.CreateCard(content, "LoadoutCardBg", 32f, 574f, 586f, 56f);
            PreBattleLoadoutQuickBar.RenderForFeatures(
                content, "FormalPvpLoadoutQuickBar", 42f, 580f, 566f, 44f,
                _game?.Features, phase, _root.ShowToast, darkBackdrop: false);

            // 右侧：本人装备 / 出战灵宠 / 赛季印三联快捷卡（x=630..1459, y=574, h=56）
            DrawCompactSummary(content, "Equipment", 630f, 574f, 268f, 56f, equipSummary, _root.OpenEquipment, warn: false);
            DrawCompactSummary(content, "Pet", 908f, 574f, 268f, 56f, petSummary, _root.OpenPets, warn: missingActivePet);
            DrawCompactSummary(content, "Seal", 1186f, 574f, 273f, 56f, sealSummary, _root.OpenSeasonSeal, warn: false);
        }

        private static void DrawCompactSummary(
            RectTransform content,
            string key,
            float x,
            float y,
            float w,
            float h,
            string value,
            System.Action open,
            bool warn)
        {
            QdaoTeamWindowShell.CreateCard(content, key + "Summary", x, y, w, h, highlighted: warn);
            var lbl = QdaoTeamWindowShell.CreateInkText(content, key + "Text", x + 12f, y + 6f, w - 94f, h - 12f,
                value, 15f, warn ? CoreLoopUiArt.Warning : QdaoTeamWindowShell.Ink,
                wrap: true, alignment: TextAlignmentOptions.MidlineLeft, role: QdaoUiTypographyRole.Heading);
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = 11f;
            lbl.fontSizeMax = 15f;

            QdaoTeamWindowShell.CreateButton(content, key + "Open", x + w - 78f, y + 10f, 68f, h - 20f,
                warn ? UiText.Get(UiTextIds.UI_CORELOOP_0164) : UiText.Get(UiTextIds.UI_CORELOOP_0100),
                open, primary: warn, compact: true, fontSize: 14f);
        }

        private void DrawQueueStatusAndActions(RectTransform content, BattlePhase phase)
        {
            var battle = _game.Battle;
            var queue = battle?.LastQueueStatus;
            _lastQueuedSeconds = queue?.QueuedSeconds ?? 0u;
            bool cancelling = _core.FallbackSwitchState == QueueFallbackSwitchState.Cancelling
                || (battle?.IsCancellingQueue ?? false);
            uint waitPrompt = queue != null && queue.WaitPromptSeconds != 0u
                ? queue.WaitPromptSeconds
                : (_game.Ranked?.Profile?.WaitPromptSeconds ?? RankedFormatting.DefaultWaitPromptSeconds);
            bool inQueue = phase == BattlePhase.Queued;

            // 左侧：匹配状态与进度条卡（x=32, y=640, w=962, h=126）
            QdaoTeamWindowShell.CreateCard(content, "QueuePanel", 32f, 640f, 962f, 126f);
            string spread = queue != null && queue.CurrentRatingSpread > 0u
                ? UiText.Format(UiTextIds.UI_CORELOOP_0165, queue.CurrentRatingSpread) : string.Empty;
            string queueHeadline = cancelling
                ? UiText.Get(UiTextIds.UI_CORELOOP_0166)
                : inQueue
                    ? UiText.Format(UiTextIds.UI_CORELOOP_0167, RankedFormatting.FormatElapsedClock(_lastQueuedSeconds), RankedFormatting.FormatElapsedClock(waitPrompt), spread)
                    : UiText.Get(UiTextIds.UI_CORELOOP_0168);

            var headLbl = QdaoTeamWindowShell.CreateInkText(content, "QueueHeading", 52f, 648f, 922f, 30f,
                queueHeadline, 18f, cancelling || inQueue ? CoreLoopUiArt.DeepJade : QdaoTeamWindowShell.Ink,
                wrap: false, alignment: TextAlignmentOptions.MidlineLeft, role: QdaoUiTypographyRole.Heading);
            headLbl.enableAutoSizing = true;
            headLbl.fontSizeMin = 13f;
            headLbl.fontSizeMax = 18f;

            var trackSprite = QdaoTeamWindowShell.LoadHud("bar_track");
            var fillSprite = QdaoTeamWindowShell.LoadHud("bar_fill_hp") ?? QdaoTeamWindowShell.LoadHud("bar_fill_exp");
            var trackImg = QdaoUguiFactory.CreateImage("QueueTrack", content, 52f, 682f, 922f, 16f, trackSprite, false);
            if (trackSprite != null)
            {
                trackImg.type = trackSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                trackImg.color = Color.white;
            }
            else
            {
                trackImg.color = new Color(0.84f, 0.82f, 0.73f, 0.95f);
            }

            float ratio = inQueue && waitPrompt > 0u ? Mathf.Clamp01((float)_lastQueuedSeconds / waitPrompt) : 0f;
            if (ratio > 0f)
            {
                var fillImg = QdaoUguiFactory.CreateImage("QueueFill", content, 55f, 684f, Mathf.Max(8f, 916f * ratio), 12f, fillSprite, false);
                if (fillSprite != null)
                {
                    fillImg.type = fillSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                    fillImg.color = Color.white;
                }
                else
                {
                    fillImg.color = CoreLoopUiArt.Jade;
                }
            }

            bool showTimeoutChoices = cancelling || (inQueue && _lastQueuedSeconds >= waitPrompt && !_queuePromptDismissed);
            if (_core.FallbackSwitchState == QueueFallbackSwitchState.ReturnedToMatchedBattle)
                showTimeoutChoices = false;

            if (showTimeoutChoices)
            {
                var tip = QdaoTeamWindowShell.CreateInkText(content, "QueueFallbackTip", 52f, 706f, 496f, 50f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0169), 15f, CoreLoopUiArt.Warning, wrap: true, alignment: TextAlignmentOptions.MidlineLeft);
                tip.enableAutoSizing = true; tip.fontSizeMin = 12f; tip.fontSizeMax = 15f;

                var contBtn = QdaoTeamWindowShell.CreateButton(content, "ContinueWait", 560f, 710f, 168f, 42f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0170), () => { _queuePromptDismissed = true; Refresh(); },
                    primary: false, compact: true, fontSize: 16f);
                contBtn.interactable = !cancelling;

                var swBtn = QdaoTeamWindowShell.CreateButton(content, "SwitchToBoss", 738f, 710f, 236f, 42f,
                    cancelling ? UiText.Get(UiTextIds.UI_CORELOOP_0171) : UiText.Get(UiTextIds.UI_CORELOOP_0172),
                    () => _core.CancelQueueAndSwitchToBossTrial(), primary: true, compact: true, fontSize: 16f);
                swBtn.interactable = !cancelling;
            }
            else if (inQueue)
            {
                var tip = QdaoTeamWindowShell.CreateInkText(content, "QueueNormalTip", 52f, 708f, 660f, 46f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0173), 15f, QdaoTeamWindowShell.MutedInk, wrap: true, alignment: TextAlignmentOptions.MidlineLeft);
                tip.enableAutoSizing = true; tip.fontSizeMin = 12f; tip.fontSizeMax = 15f;

                var swBtn = QdaoTeamWindowShell.CreateButton(content, "SwitchToBossEarly", 726f, 710f, 248f, 42f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0172), () => _core.CancelQueueAndSwitchToBossTrial(),
                    primary: false, compact: true, fontSize: 16f);
                swBtn.interactable = !cancelling;
            }
            else
            {
                var tip = QdaoTeamWindowShell.CreateInkText(content, "QueueIdleTip", 52f, 708f, 922f, 46f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0174), 15.5f, QdaoTeamWindowShell.MutedInk, wrap: true, alignment: TextAlignmentOptions.MidlineLeft);
                tip.enableAutoSizing = true; tip.fontSizeMin = 12f; tip.fontSizeMax = 16f;
            }

            // 右下主行动区：组队入口 + 开始匹配 / 取消匹配主按钮（x=1008..1459, y=640..766）
            var teamBtn = QdaoTeamWindowShell.CreateButton(content, "Team", 1008f, 640f, 451f, 52f,
                UiText.Get(UiTextIds.UI_CORELOOP_0175), _root.OpenTeam, primary: false, compact: true, fontSize: 19f);
            teamBtn.interactable = !inQueue && !cancelling;

            if (inQueue)
            {
                var cancelBtn = QdaoTeamWindowShell.CreateButton(content, "CancelQueue", 1008f, 700f, 451f, 66f,
                    cancelling ? UiText.Get(UiTextIds.UI_CORELOOP_0171) : UiText.Get(UiTextIds.UI_CORELOOP_0176),
                    CancelQueue, primary: false, compact: false, fontSize: 24f);
                cancelBtn.interactable = !cancelling;
            }
            else
            {
                bool canQueue = _selectedSize != 0 && phase == BattlePhase.None;
                var queueBtn = QdaoTeamWindowShell.CreateButton(content, "Queue", 1008f, 700f, 451f, 66f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0177), StartQueue, primary: true, compact: false, fontSize: 25f);
                queueBtn.interactable = canQueue;
            }
        }

        private void DrawNoPetConfirmModal(RectTransform content)
        {
            var dim = QdaoUguiFactory.CreateImage("NoPetDim", content, 0f, 0f, BodyW, BodyH, null, true);
            dim.color = new Color(0.03f, 0.07f, 0.06f, 0.58f);

            const float mw = 740f;
            const float mh = 360f;
            float mx = (BodyW - mw) * 0.5f;
            float my = (BodyH - mh) * 0.5f;

            var modalFrame = QdaoTeamWindowShell.LoadCommon("win_frame_9slice");
            var bg = QdaoUguiFactory.CreateImage("NoPetModalCard", content, mx, my, mw, mh, modalFrame, true);
            if (modalFrame != null)
            {
                bg.type = modalFrame.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                bg.color = Color.white;
            }
            else
            {
                bg.color = QdaoTeamWindowShell.Ivory;
            }

            var plaqueSp = QdaoTeamWindowShell.LoadCommon("win_title_plaque");
            if (plaqueSp != null)
                QdaoUguiFactory.CreateImage("NoPetTitlePlaque", content, mx + (mw - 420f) * 0.5f, my - 38f, 420f, 78f, plaqueSp, false).preserveAspect = true;

            QdaoTeamWindowShell.CreateInkText(content, "NoPetTitle", mx + 160f, my - 18f, mw - 320f, 46f,
                UiText.Get(UiTextIds.UI_CORELOOP_0151), 25f, plaqueSp != null ? QdaoTeamWindowShell.Ivory : CoreLoopUiArt.Warning,
                wrap: false, alignment: TextAlignmentOptions.Center, role: QdaoUiTypographyRole.Title);

            var bodyTxt = QdaoTeamWindowShell.CreateInkText(content, "NoPetBody", mx + 46f, my + 78f, mw - 92f, 160f,
                RankedFormatting.ActivePetWarning(0ul) + UiText.Get(UiTextIds.UI_CORELOOP_0152),
                20f, QdaoTeamWindowShell.Ink, wrap: true, alignment: TextAlignmentOptions.Center);
            bodyTxt.enableAutoSizing = true;
            bodyTxt.fontSizeMin = 14f;
            bodyTxt.fontSizeMax = 20f;

            QdaoTeamWindowShell.CreateButton(content, "NoPetGoPets", mx + 36f, my + 266f, 240f, 56f,
                UiText.Get(UiTextIds.UI_CORELOOP_0153), () => { _confirmNoPetOpen = false; _root.OpenPets(); },
                primary: true, compact: true, fontSize: 19f);
            QdaoTeamWindowShell.CreateButton(content, "NoPetContinue", mx + 292f, my + 266f, 214f, 56f,
                UiText.Get(UiTextIds.UI_CORELOOP_0154), () => { _confirmNoPetOpen = false; if (_selectedSize != 0) _core.EnterFormalPvp(_selectedSize); Refresh(); },
                primary: false, compact: true, fontSize: 19f);
            QdaoTeamWindowShell.CreateButton(content, "NoPetCancel", mx + 522f, my + 266f, 182f, 56f,
                UiText.Get(UiTextIds.UI_CORELOOP_0155), () => { _confirmNoPetOpen = false; Refresh(); },
                primary: false, compact: true, fontSize: 19f);
        }

        private void SelectScale(uint size)
        {
            var scales = _core.BuildFormalPvpScales();
            for (int i = 0; i < scales.Count; ++i)
            {
                if (scales[i].TeamSize != size) continue;
                if (!scales[i].CanEnterWithCurrentParty)
                { _root.ShowToast(scales[i].BlockedReason); return; }
                _selectedSize = size;
                if (_game?.Ranked != null) _game.Ranked.SelectedTeamSize = size;
                Refresh();
                return;
            }
        }

        private void StartQueue()
        {
            if (_selectedSize == 0) return;
            var pets = _game?.Pets?.Pets;
            if (pets != null && pets.ActivePetId == 0 && !_confirmNoPetOpen)
            {
                _confirmNoPetOpen = true;
                Refresh();
                return;
            }
            _core.EnterFormalPvp(_selectedSize);
        }

        private void CancelQueue()
        {
            var entry = TeamUiRoot.Instance?.MatchEntry;
            if (entry != null) entry.Cancel();
            else _game?.Battle?.CancelQueue();
            Refresh();
        }
    }
}
