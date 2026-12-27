using MmorpgClient.Game;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.PlayerFeatures;
using MmorpgClient.Game.Season;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.Skills;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.CoreLoop
{
    /// <summary>
    /// 「破阵之季 · 赛季印」单槽赛季面板与试炼志页签（对齐 designs/season-ui-v1 三态效果图）。
    /// 全部数值、报价与可操作态严格取自服务端 <see cref="global::SeasonStateSnapshot"/>。
    /// </summary>
    public sealed class SeasonSealPanel : MonoBehaviour
    {
        private const string MasterRoot = "UI/Ugui/SeasonV1/Master1to1";
        private const float MasterW = 1536f;
        private const float MasterH = 1024f;

        public const string WuxingMasterRoot = "UI/Ugui/WuxingAffinityV1/Master1to1";
        public const float WuxingMasterW = 1680f;
        public const float WuxingMasterH = 944f;

        private CoreGameplayUiRoot _root;
        private GameClient _game;
        private int _activeTab; // 0=赛季印, 1=五行阵法, 2=试炼志, 3=十季荣誉墙
        private bool _skillsExpanded;
        private SeasonCatchupQuote? _pendingCatchupQuote;
        private int _milestonePage;

        public bool IsVisible => gameObject.activeSelf;

        public void Initialize(CoreGameplayUiRoot root, CoreGameplayLoopClient core, GameClient game)
        {
            _root = root;
            _game = game;
            Refresh();
            Hide();
        }

        public void Show()
        {
            _activeTab = 0;
            _skillsExpanded = false;
            _pendingCatchupQuote = null;
            gameObject.SetActive(true);
            _game?.Season?.RequestState();
            Refresh();
        }

        public void ShowHonorsWall()
        {
            _activeTab = 3;
            _skillsExpanded = false;
            _pendingCatchupQuote = null;
            gameObject.SetActive(true);
            _game?.Season?.RequestState();
            Refresh();
        }

        public void ShowFormations()
        {
            _activeTab = 1;
            _skillsExpanded = false;
            _pendingCatchupQuote = null;
            gameObject.SetActive(true);
            _game?.Season?.RequestState();
            if (_game?.Features != null && !_game.Features.HasBag && !_game.Features.BagLoading)
                _game.Features.RequestBag(PlayerFeaturesClient.CharacterBagType);
            EquipLoadoutModel.EnsureEquipLoadoutsRequested(_game?.Features);
            Refresh();
        }

        public void ShowTrialJournal()
        {
            _activeTab = 2;
            _pendingCatchupQuote = null;
            gameObject.SetActive(true);
            _game?.TrialJournal?.RequestSnapshot();
            Refresh();
        }

        public void Hide()
        {
            _pendingCatchupQuote = null;
            gameObject.SetActive(false);
        }

        public void Refresh()
        {
            if (_root == null || _game == null) return;
            var season = _game.Season;
            var snapshot = season?.Snapshot;
            ValidatePendingQuote(snapshot);

            CoreLoopUiArt.Clear(transform);
            if (_activeTab == 1 && TryRenderMaster1to1WuxingTab(season))
            {
                return;
            }
            string frameTitle = _activeTab switch
            {
                1 => UiText.Get(UiTextIds.UI_CORELOOP_0215),
                3 => UiText.Get(UiTextIds.UI_CORELOOP_0216),
                0 when snapshot != null && snapshot.Available && !string.IsNullOrWhiteSpace(snapshot.SeasonName)
                    => UiText.Format(UiTextIds.UI_CORELOOP_0217,snapshot.SeasonName),
                _ => UiText.Get(UiTextIds.UI_CORELOOP_0218),
            };
            ConfigureSurfaceMode(masterMode: false);
            CoreLoopUiArt.Frame(transform, frameTitle, _root.CloseCurrent);

            CoreLoopUiArt.Button("SeasonTab", transform, 295f, 246f, 150f, 48f,
                UiText.Get(UiTextIds.GAME_CORELOOP_0251), Show, true, _activeTab == 0, 21f, _activeTab == 0 ? "tab_active" : "tab_normal");
            CoreLoopUiArt.Button("HonorsTab", transform, 453f, 246f, 150f, 48f,
                UiText.Get(UiTextIds.UI_CORELOOP_0219), ShowHonorsWall, true, _activeTab == 3, 21f, _activeTab == 3 ? "tab_active" : "tab_normal");
            CoreLoopUiArt.Button("FormationTab", transform, 611f, 246f, 155f, 48f,
                UiText.Get(UiTextIds.UI_CORELOOP_0220), ShowFormations, true, _activeTab == 1, 21f, _activeTab == 1 ? "tab_active" : "tab_normal");
            CoreLoopUiArt.Button("JournalTab", transform, 774f, 246f, 146f, 48f,
                UiText.Get(UiTextIds.UI_CORELOOP_0221), () => _root.OpenTrialJournal(), true, _activeTab == 2, 21f, _activeTab == 2 ? "tab_active" : "tab_normal");

            if (_activeTab == 1)
            {
                DrawWuxingFormationsView(season);
                return;
            }
            if (_activeTab == 2)
            {
                DrawTrialJournal();
                return;
            }

            if (snapshot == null)
            {
                CoreLoopUiArt.Text("Loading", transform, 400f, 420f, 1760f, 120f,
                    season?.StatePending == true ? UiText.Get(UiTextIds.UI_CORELOOP_0222) : (season?.Status ?? UiText.Get(UiTextIds.UI_CORELOOP_0223)),
                    34f, CoreLoopUiArt.Muted, false, true, TextAlignmentOptions.Center);
                CoreLoopUiArt.Button("Retry", transform, 1070f, 575f, 420f, 68f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0224), () => season?.RequestState(true), season?.StatePending != true, true, 26f);
                return;
            }

            bool busy = season.ActionPending || season.RequiresReconnect;
            if (_activeTab == 3)
            {
                DrawHonorsWall(season, snapshot, busy);
                return;
            }

            if (!snapshot.Available)
            {
                CoreLoopUiArt.Text("Unavailable", transform, 400f, 340f, 1760f, 80f,
                    string.IsNullOrWhiteSpace(snapshot.UnavailableReason) ? UiText.Get(UiTextIds.UI_CORELOOP_0225) : UiText.ResolveServerText(snapshot.UnavailableReason),
                    34f, CoreLoopUiArt.Muted, false, true, TextAlignmentOptions.Center);
                if (snapshot.Honors.Count > 0)
                    DrawHonorsStrip(snapshot, 434f);
                CoreLoopUiArt.Button("Retry", transform, 1070f, snapshot.Honors.Count > 0 ? 730f : 520f, 420f, 68f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0224), () => season?.RequestState(true), season?.StatePending != true, true, 26f);
                return;
            }

            DrawSeasonHeaderPill(snapshot);
            DrawProgressAndLightStats(snapshot);

            bool maxed = snapshot.MaxPoints > 0u && snapshot.ProgressPoints >= snapshot.MaxPoints;
            if (maxed)
                DrawMaxedBody(season, snapshot, busy);
            else
                DrawStandardBody(season, snapshot, busy);

            if (!string.IsNullOrEmpty(season.Status))
            {
                CoreLoopUiArt.Text("SeasonStatus", transform, 300f, 946f, 1960f, 34f,
                    season.Status, 21f, season.StatusIsError ? CoreLoopUiArt.Warning : CoreLoopUiArt.Jade,
                    false, false, TextAlignmentOptions.MidlineLeft);
            }

            if (_pendingCatchupQuote.HasValue)
                DrawCatchupConfirmModal(season, snapshot, _pendingCatchupQuote.Value, busy);
        }

        private void DrawSeasonHeaderPill(global::SeasonStateSnapshot snapshot)
        {
            string timeLabel = SeasonModels.FormatSeasonTimeLabel(snapshot.EndsAtMs, snapshot.ServerNowMs);
            var banner = SeasonV1UiArt.CreateHorizontalSlice(transform, "SeasonBanner",
                936f, 240f, 924f, 60f, "season_banner", CoreLoopUiArt.DeepJade);
            var bannerText = CoreLoopUiArt.Text("SeasonBannerTitle", banner.transform,
                28f, 0f, 868f, 60f, SeasonModels.FormatSeasonTermBanner(snapshot), 26f, SeasonV1UiArt.BadgeIvoryText,
                true, false, TextAlignmentOptions.Center);
            bannerText.enableAutoSizing = true;
            bannerText.fontSizeMin = 17f;
            bannerText.fontSizeMax = 26f;
            bannerText.raycastTarget = false;

            SeasonV1UiArt.CreateBadgePill(transform, "SeasonTimePill",
                1876f, 244f, 260f, 52f, "season_badge_free", timeLabel, 22f,
                new Color(0.95f, 0.91f, 0.78f, 0.96f), CoreLoopUiArt.DeepJade);
        }

        private void DrawProgressAndLightStats(global::SeasonStateSnapshot snapshot)
        {
            const float y = 314f;
            const float h = 128f;

            // 左侧：单槽赛季印徽章 + 进度条（统一采用 TeamStyleCommon 宣纸金边高亮卡 + WorldHudV3 进度槽，淘汰纯色深绿矩形块）
            TeamStyle.QdaoTeamWindowShell.CreateCard(transform, "ProgressPlate", 295f, y, 560f, h, highlighted: true);

            var equipped = SeasonModels.FindEquippedSeal(snapshot);
            TeamStyle.QdaoTeamWindowShell.CreateSlot(transform, "EquippedSlotFrame", 316f, y + 14f, 100f, selected: true);
            SeasonV1UiArt.CreateFixedIcon(transform, "EquippedSlotIcon", 328f, y + 26f, 76f, 76f,
                SeasonV1UiArt.LoadSealIcon(equipped?.SealId ?? snapshot.EquippedSealId, equipped?.IconKey),
                CoreLoopUiArt.Ivory);

            CoreLoopUiArt.Text("ProgressFraction", transform, 434f, y + 10f, 396f, 44f,
                $"{snapshot.ProgressPoints} / {snapshot.MaxPoints}", 34f, CoreLoopUiArt.DeepJade,
                true, false, TextAlignmentOptions.Center);

            float ratio = SeasonEconomyUiArt.ComputeProgressRatio(snapshot.ProgressPoints, snapshot.MaxPoints);
            var trackSp = TeamStyle.QdaoTeamWindowShell.LoadHud("bar_track");
            var fillSp = TeamStyle.QdaoTeamWindowShell.LoadHud("bar_fill_hp");
            var track = QdaoUguiFactory.CreateImage("ProgressTrack", transform, 442f, y + 60f, 380f, 22f, trackSp, false);
            track.type = trackSp != null && trackSp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            track.color = trackSp != null ? Color.white : new Color(0.24f, 0.22f, 0.18f, 0.85f);
            var fill = QdaoUguiFactory.CreateImage("ProgressFill", transform, 445f, y + 63f,
                Mathf.Max(0f, 374f * ratio), 16f, fillSp, false);
            fill.type = fillSp != null && fillSp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            fill.color = fillSp != null ? Color.white : new Color(0.22f, 0.62f, 0.44f, 1f);

            CoreLoopUiArt.Text("ProgressBreakdown", transform, 434f, y + 88f, 396f, 30f,
                SeasonModels.DescribeProgressBreakdown(snapshot), 20f, CoreLoopUiArt.Muted,
                false, false, TextAlignmentOptions.Center);

            // 右侧：轻属性区（只展示气血与防御，明文注明不含速度与控制）
            CoreLoopUiArt.Card(transform, "LightStatsCard", 872f, y, 1393f, h);
            string hpLine = UiText.Format(UiTextIds.UI_CORELOOP_0226,SeasonModels.FormatBpsOneDecimal(snapshot.CurrentMaxHealthBps),SeasonModels.FormatBpsOneDecimal(snapshot.CapMaxHealthBps));
            string defLine = UiText.Format(UiTextIds.UI_CORELOOP_0227,SeasonModels.FormatBpsOneDecimal(snapshot.CurrentDefenseBps),SeasonModels.FormatBpsOneDecimal(snapshot.CapDefenseBps));
            CoreLoopUiArt.Text("HealthBonus", transform, 902f, y + 12f, 650f, 42f,
                hpLine, 27f, CoreLoopUiArt.DeepJade, true);
            CoreLoopUiArt.Text("DefenseBonus", transform, 1582f, y + 12f, 655f, 42f,
                defLine, 27f, CoreLoopUiArt.DeepJade, true);
            CoreLoopUiArt.Text("NoSpeedNote", transform, 902f, y + 56f, 1335f, 28f,
                UiText.Get(UiTextIds.UI_CORELOOP_0228), 20f, CoreLoopUiArt.Muted,
                false, false, TextAlignmentOptions.Center);
            CoreLoopUiArt.Text("SourceRuleLine", transform, 902f, y + 88f, 1335f, 30f,
                BuildRuleAndHonorLine(snapshot), 20f, CoreLoopUiArt.Warning,
                false, false, TextAlignmentOptions.Center);
        }

        private string BuildRuleAndHonorLine(global::SeasonStateSnapshot snapshot)
        {
            string baseRule = SeasonModels.DescribeSourceRuleLine(snapshot);
            var currentHonor = SeasonModels.FindCurrentHonor(snapshot);
            if (currentHonor == null || string.IsNullOrWhiteSpace(currentHonor.HonorTitleName))
                return baseRule;
            int unlockedTotal = SeasonModels.CountUnlockedHonors(snapshot);
            string honorTag = currentHonor.Unlocked
                ? UiText.Format(UiTextIds.UI_CORELOOP_0229,currentHonor.HonorTitleName,unlockedTotal)
                : UiText.Format(UiTextIds.UI_CORELOOP_0230,currentHonor.HonorTitleName);
            return $"{baseRule}  |  {honorTag}";
        }

        private void DrawWeeklyAffixAndPresetsBar(SeasonClient season, global::SeasonStateSnapshot snapshot, bool busy, float y)
        {
            // 左侧：本周全员对称环境词缀条；右侧：3 套本季一键推荐流派（免费切印 + 搭配技能）
            var affix = snapshot.WeeklyAffix;
            bool hasAffix = affix != null && affix.AffixId != 0u;
            CoreLoopUiArt.Card(transform, "WeeklyAffixCard", 295f, y, 760f, 56f);
            if (hasAffix)
            {
                string title = UiText.Format(UiTextIds.UI_CORELOOP_0231,affix.WeekIndex,SeasonModels.DescribeWeeklyAffixShort(affix.AffixId));
                string desc = SeasonModels.DescribeWeeklyAffixDetail(affix.AffixId);
                CoreLoopUiArt.Text("WeeklyAffixTitle", transform, 312f, y + 4f, 728f, 24f,
                    title, 19f, CoreLoopUiArt.DeepJade, true);
                var descLbl = CoreLoopUiArt.Text("WeeklyAffixDesc", transform, 312f, y + 28f, 728f, 24f,
                    desc, 16f, CoreLoopUiArt.Ink);
                descLbl.enableAutoSizing = true; descLbl.fontSizeMin = 12f; descLbl.fontSizeMax = 16f;
            }
            else
            {
                CoreLoopUiArt.Text("WeeklyAffixEmpty", transform, 312f, y + 14f, 728f, 28f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0232), 18f, CoreLoopUiArt.Muted);
            }

            var presets = SeasonModels.BuildRecommendedLoadouts(snapshot);
            float startX = 1070f;
            float gap = 12f;
            int count = Mathf.Min(presets.Count, 3);
            if (count == 0) return;
            float cardW = (1195f - gap * (count - 1)) / count;
            for (int i = 0; i < count; ++i)
            {
                var p = presets[i];
                float x = startX + i * (cardW + gap);
                CoreLoopUiArt.Card(transform, "PresetCard_" + p.PresetKey, x, y, cardW, 56f, selected: p.RecommendedThisWeek);
                string header = p.RecommendedThisWeek ? UiText.Format(UiTextIds.UI_CORELOOP_0233,p.Title) : p.Title;
                var hLbl = CoreLoopUiArt.Text("PresetTitle_" + p.PresetKey, transform, x + 10f, y + 4f, cardW - 108f, 24f,
                    header, 17f, p.RecommendedThisWeek ? SeasonEconomyUiArt.GoldHighlight : CoreLoopUiArt.DeepJade, true);
                hLbl.enableAutoSizing = true; hLbl.fontSizeMin = 12f; hLbl.fontSizeMax = 17f;

                var sLbl = CoreLoopUiArt.Text("PresetSkills_" + p.PresetKey, transform, x + 10f, y + 29f, cardW - 108f, 22f,
                    $"{p.SealName} · {p.PairedSkillsSummary}", 14f, CoreLoopUiArt.Muted);
                sLbl.enableAutoSizing = true; sLbl.fontSizeMin = 11f; sLbl.fontSizeMax = 14f;

                uint sealId = p.SealId;
                bool canApply = !busy && snapshot.CanSwitchSeal && !p.IsCurrentlyEquipped;
                CoreLoopUiArt.Button("ApplyPreset_" + p.PresetKey, transform, x + cardW - 94f, y + 10f, 84f, 36f,
                    p.IsCurrentlyEquipped ? UiText.Get(UiTextIds.UI_CORELOOP_0234) : UiText.Get(UiTextIds.UI_CORELOOP_0235),
                    () => season.EquipSeal(sealId), canApply, p.RecommendedThisWeek && !p.IsCurrentlyEquipped, 15f);
            }
        }

        private void DrawHonorsStrip(global::SeasonStateSnapshot snapshot, float y)
        {
            int count = Mathf.Min(snapshot.Honors.Count, 10);
            int rows = count > 5 ? 2 : 1;
            float panelH = 48f + rows * 108f;
            CoreLoopUiArt.Card(transform, "SeasonHonorsBar", 295f, y, 1970f, panelH);
            CoreLoopUiArt.Text("SeasonHonorsTitle", transform, 320f, y + 10f, 1920f, 30f,
                UiText.Format(UiTextIds.UI_CORELOOP_0236,SeasonModels.CountUnlockedHonors(snapshot),snapshot.Honors.Count),
                22f, CoreLoopUiArt.DeepJade, true);
            for (int i = 0; i < count; ++i)
            {
                var h = snapshot.Honors[i];
                if (h == null) continue;
                int col = i % 5;
                int row = i / 5;
                float x = 315f + col * 388f;
                float iy = y + 48f + row * 104f;
                var badgeImg = SeasonV1UiArt.CreateFixedIcon(transform, "HonorBadge_" + h.SeasonId,
                    x, iy + 8f, 64f, 64f,
                    SeasonV1UiArt.LoadHonorBadgeIcon(h.SeasonId, h.HonorBadgeIconKey),
                    h.Unlocked ? CoreLoopUiArt.Gold : CoreLoopUiArt.Muted);
                if (!h.Unlocked) badgeImg.color = new Color(0.72f, 0.72f, 0.72f, 0.52f);
                string statusText = h.Unlocked
                    ? UiText.Format(UiTextIds.UI_CORELOOP_0237,h.HonorTitleName)
                    : UiText.Format(UiTextIds.UI_CORELOOP_0238,h.ProgressPoints,h.MaxPoints);
                var nameLbl = CoreLoopUiArt.Text("HonorName_" + h.SeasonId, transform, x + 74f, iy + 10f, 300f, 28f,
                    $"S{h.SeasonId} · {h.SeasonName}", 19f, CoreLoopUiArt.Ink, true);
                nameLbl.enableAutoSizing = true; nameLbl.fontSizeMin = 13f; nameLbl.fontSizeMax = 19f;
                var stLbl = CoreLoopUiArt.Text("HonorStatus_" + h.SeasonId, transform, x + 74f, iy + 40f, 300f, 26f,
                    statusText, 17f, h.Unlocked ? SeasonEconomyUiArt.GoldHighlight : CoreLoopUiArt.Muted);
                stLbl.enableAutoSizing = true; stLbl.fontSizeMin = 12f; stLbl.fontSizeMax = 17f;
            }
        }

        private void DrawHonorsWall(SeasonClient season, global::SeasonStateSnapshot snapshot, bool busy)
        {
            int unlockedTotal = SeasonModels.CountUnlockedHonors(snapshot);
            int total = snapshot.Honors.Count;
            global::SeasonHonorView retroTarget = null;
            for (int i = 0; i < snapshot.Honors.Count; ++i)
            {
                var h = snapshot.Honors[i];
                if (h != null && (h.IsRetroTarget || (snapshot.RetroHonorTargetSeasonId != 0u && h.SeasonId == snapshot.RetroHonorTargetSeasonId)))
                {
                    retroTarget = h;
                    break;
                }
            }

            CoreLoopUiArt.Card(transform, "HonorsWallSummary", 295f, 314f, 1970f, 76f);
            CoreLoopUiArt.Text("HonorsWallHeadline", transform, 320f, 322f, 1620f, 30f,
                UiText.Format(UiTextIds.UI_CORELOOP_0239,unlockedTotal,total),
                21f, CoreLoopUiArt.DeepJade, true);
            string retroSummary = retroTarget != null
                ? UiText.Format(UiTextIds.UI_CORELOOP_0242,retroTarget.SeasonId,retroTarget.SeasonName,retroTarget.HonorTitleName,retroTarget.ProgressPoints,retroTarget.MaxPoints,(snapshot.RetroHonorTargetExplicit ? UiText.Get(UiTextIds.UI_CORELOOP_0240) : UiText.Get(UiTextIds.UI_CORELOOP_0241)))
                : (total > 0 && unlockedTotal >= total
                    ? UiText.Get(UiTextIds.UI_CORELOOP_0243)
                    : UiText.Get(UiTextIds.UI_CORELOOP_0244));
            var subLbl = CoreLoopUiArt.Text("HonorsWallRetroLine", transform, 320f, 354f, 1620f, 28f,
                retroSummary, 18f, retroTarget != null ? SeasonEconomyUiArt.GoldHighlight : CoreLoopUiArt.Muted,
                retroTarget != null);
            subLbl.enableAutoSizing = true; subLbl.fontSizeMin = 13f; subLbl.fontSizeMax = 18f;

            CoreLoopUiArt.Button("ResetRetroHonorAuto", transform, 2006f, 327f, 236f, 50f,
                UiText.Get(UiTextIds.UI_CORELOOP_0245), () => season.SetRetroHonorTarget(0u),
                !busy && snapshot.CanSwitchSeal && snapshot.RetroHonorTargetExplicit, false, 20f);

            const float cardW = 382f;
            const float cardH = 248f;
            const float gapX = 15f;
            const float gapY = 16f;
            int count = Mathf.Min(snapshot.Honors.Count, 10);
            for (int i = 0; i < count; ++i)
            {
                var h = snapshot.Honors[i];
                if (h == null) continue;
                int col = i % 5;
                int row = i / 5;
                float cx = 295f + col * (cardW + gapX);
                float cy = 404f + row * (cardH + gapY);
                bool isRetro = h.IsRetroTarget || (snapshot.RetroHonorTargetSeasonId != 0u && h.SeasonId == snapshot.RetroHonorTargetSeasonId);
                CoreLoopUiArt.Card(transform, "HonorWallCard_" + h.SeasonId, cx, cy, cardW, cardH,
                    selected: h.Unlocked || isRetro);

                var badgeImg = SeasonV1UiArt.CreateFixedIcon(transform, "HonorWallBadge_" + h.SeasonId,
                    cx + 16f, cy + 16f, 80f, 80f,
                    SeasonV1UiArt.LoadHonorBadgeIcon(h.SeasonId, h.HonorBadgeIconKey),
                    h.Unlocked ? CoreLoopUiArt.Gold : CoreLoopUiArt.Muted);
                if (!h.Unlocked) badgeImg.color = new Color(0.72f, 0.72f, 0.72f, 0.52f);

                var sName = CoreLoopUiArt.Text("HonorWallSeason_" + h.SeasonId, transform, cx + 108f, cy + 16f, 258f, 30f,
                    $"S{h.SeasonId} · {h.SeasonName}", 21f, CoreLoopUiArt.DeepJade, true);
                sName.enableAutoSizing = true; sName.fontSizeMin = 15f; sName.fontSizeMax = 21f;

                var tName = CoreLoopUiArt.Text("HonorWallTitle_" + h.SeasonId, transform, cx + 108f, cy + 48f, 258f, 26f,
                    UiText.Format(UiTextIds.UI_CORELOOP_0246,h.HonorTitleName), 17f, h.Unlocked ? SeasonEconomyUiArt.GoldHighlight : CoreLoopUiArt.Ink, h.Unlocked);
                tName.enableAutoSizing = true; tName.fontSizeMin = 13f; tName.fontSizeMax = 17f;

                string tagText = h.Unlocked ? UiText.Get(UiTextIds.UI_CORELOOP_0247)
                    : h.IsCurrentSeason ? UiText.Get(UiTextIds.UI_CORELOOP_0248)
                    : isRetro ? UiText.Get(UiTextIds.UI_CORELOOP_0249)
                    : UiText.Get(UiTextIds.UI_CORELOOP_0250);
                Color tagColor = h.Unlocked ? SeasonEconomyUiArt.GoldHighlight
                    : (h.IsCurrentSeason || isRetro) ? CoreLoopUiArt.Jade
                    : CoreLoopUiArt.Muted;
                CoreLoopUiArt.Text("HonorWallTag_" + h.SeasonId, transform, cx + 108f, cy + 78f, 258f, 24f,
                    tagText, 16f, tagColor, true);

                uint maxPts = h.MaxPoints > 0u ? h.MaxPoints : 12u;
                uint curPts = h.Unlocked ? maxPts : System.Math.Min(h.ProgressPoints, maxPts);
                CoreLoopUiArt.Text("HonorWallProg_" + h.SeasonId, transform, cx + 16f, cy + 114f, 350f, 24f,
                    UiText.Format(UiTextIds.UI_CORELOOP_0251,curPts,maxPts), 16f, CoreLoopUiArt.Ink);
                CoreLoopUiArt.Image("HonorWallTrack_" + h.SeasonId, transform, cx + 16f, cy + 144f, 350f, 12f,
                    null, new Color(0.76f, 0.80f, 0.72f, 0.92f));
                float ratio = SeasonEconomyUiArt.ComputeProgressRatio(curPts, maxPts);
                if (ratio > 0f)
                {
                    CoreLoopUiArt.Image("HonorWallFill_" + h.SeasonId, transform, cx + 16f, cy + 144f, 350f * ratio, 12f,
                        null, h.Unlocked ? SeasonEconomyUiArt.GoldHighlight : CoreLoopUiArt.Jade);
                }

                if (h.Unlocked)
                {
                    SeasonV1UiArt.CreateBadgePill(transform, "HonorWallDone_" + h.SeasonId,
                        cx + 16f, cy + 178f, 350f, 48f, "season_badge_equipped", UiText.Get(UiTextIds.UI_CORELOOP_0252), 18f,
                        CoreLoopUiArt.DeepJade, SeasonV1UiArt.BadgeIvoryText);
                }
                else if (h.IsCurrentSeason)
                {
                    SeasonV1UiArt.CreateBadgePill(transform, "HonorWallCur_" + h.SeasonId,
                        cx + 16f, cy + 178f, 350f, 48f, "season_badge_free", UiText.Get(UiTextIds.UI_CORELOOP_0253), 18f,
                        new Color(0.84f, 0.92f, 0.85f, 0.96f), CoreLoopUiArt.DeepJade);
                }
                else if (isRetro)
                {
                    SeasonV1UiArt.CreateBadgePill(transform, "HonorWallActive_" + h.SeasonId,
                        cx + 16f, cy + 178f, 350f, 48f, "season_badge_equipped",
                        snapshot.RetroHonorTargetExplicit ? UiText.Get(UiTextIds.UI_CORELOOP_0254) : UiText.Get(UiTextIds.UI_CORELOOP_0255), 18f,
                        CoreLoopUiArt.Jade, SeasonV1UiArt.BadgeIvoryText);
                }
                else
                {
                    uint capturedSid = h.SeasonId;
                    CoreLoopUiArt.Button("SetRetroTarget_" + capturedSid, transform, cx + 16f, cy + 178f, 350f, 48f,
                        UiText.Get(UiTextIds.UI_CORELOOP_0256), () => season.SetRetroHonorTarget(capturedSid),
                        !busy && snapshot.CanSwitchSeal, true, 19f);
                }
            }

            if (!string.IsNullOrEmpty(season.Status))
            {
                CoreLoopUiArt.Text("HonorsWallStatus", transform, 300f, 938f, 1960f, 34f,
                    season.Status, 21f, season.StatusIsError ? CoreLoopUiArt.Warning : CoreLoopUiArt.Jade,
                    false, false, TextAlignmentOptions.MidlineLeft);
            }
        }

        private void DrawStandardBody(SeasonClient season, global::SeasonStateSnapshot snapshot, bool busy)
        {
            if (_skillsExpanded)
            {
                DrawExpandedSkillsView(snapshot);
                return;
            }

            // 本周全员对称词缀 + 一键推荐流派条
            DrawWeeklyAffixAndPresetsBar(season, snapshot, busy, 448f);

            // 中部：4 选 1 赛季印列表（每行左图标 + 名称 + 说明 + 右侧「当前佩戴 / 切换」）
            int count = Mathf.Min(snapshot.Seals.Count, 4);
            for (int i = 0; i < count; ++i)
            {
                var seal = snapshot.Seals[i];
                if (seal == null) continue;
                DrawSealRow(season, snapshot, seal, 295f, 512f + i * 68f, 1970f, 62f, busy, compact: false);
            }

            string switchHint = snapshot.CanSwitchSeal
                ? UiText.Get(UiTextIds.UI_CORELOOP_0257)
                : (!string.IsNullOrWhiteSpace(snapshot.ActionUnavailableReason)
                    ? UiText.ResolveServerText(snapshot.ActionUnavailableReason)
                    : UiText.Get(UiTextIds.UI_CORELOOP_0258));
            CoreLoopUiArt.Text("SwitchHint", transform, 295f, 786f, 1970f, 28f,
                switchHint, 21f, snapshot.CanSwitchSeal ? CoreLoopUiArt.Muted : CoreLoopUiArt.Warning,
                false, false, TextAlignmentOptions.Center);

            // 底部轻追赶区：灵石余额 + 补 1 点 + 一键补满
            CoreLoopUiArt.Card(transform, "CatchupBar", 295f, 818f, 1970f, 66f);
            string currencyName = SeasonModels.CurrencyName(snapshot.CatchupCurrencyType);
            CoreLoopUiArt.Text("CurrencyBalance", transform, 324f, 830f, 620f, 42f,
                UiText.Format(UiTextIds.UI_CORELOOP_0259,currencyName,snapshot.CurrencyBalance), 26f, CoreLoopUiArt.Ink, true);

            if (snapshot.CatchupPricePerPoint > 0UL)
            {
                bool hasOneQuote = SeasonModels.TryBuildCatchupQuote(snapshot, 1u, out var oneQuote);
                bool hasFullQuote = SeasonModels.TryBuildCatchupQuote(snapshot, 0u, out var fullQuote);
                bool canOpenOne = !busy && hasOneQuote;
                bool canOpenFull = !busy && hasFullQuote;

                CoreLoopUiArt.Button("CatchupOne", transform, 1080f, 825f, 470f, 52f,
                    UiText.Format(UiTextIds.UI_CORELOOP_0260,snapshot.CatchupPricePerPoint,currencyName),
                    () => OpenCatchupConfirm(oneQuote), canOpenOne, false, 23f);

                ulong fullPrice = hasFullQuote ? fullQuote.TotalPrice : snapshot.CatchupRemainingTotalPrice;
                uint rem = SeasonModels.RemainingCatchupPoints(snapshot);
                CoreLoopUiArt.Button("CatchupFull", transform, 1575f, 825f, 665f, 52f,
                    UiText.Format(UiTextIds.UI_CORELOOP_0261,rem,fullPrice,currencyName),
                    () => OpenCatchupConfirm(fullQuote), canOpenFull, true, 23f);
            }
            else
            {
                CoreLoopUiArt.Text("CatchupDisabled", transform, 1080f, 830f, 1160f, 42f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0262), 23f, CoreLoopUiArt.Muted,
                    false, false, TextAlignmentOptions.MidlineRight);
            }

            // 最底：可折叠「本季免费技能」预览条
            DrawFreeSkillsToggleStrip(snapshot, 892f);
        }

        private void DrawMaxedBody(SeasonClient season, global::SeasonStateSnapshot snapshot, bool busy)
        {
            // 满级 12/12 态：顶条展示本周对称词缀 + 一键推荐流派；左 4 枚赛季印，右 2×2 本季免费技能预览
            DrawWeeklyAffixAndPresetsBar(season, snapshot, busy, 448f);

            int count = Mathf.Min(snapshot.Seals.Count, 4);
            for (int i = 0; i < count; ++i)
            {
                var seal = snapshot.Seals[i];
                if (seal == null) continue;
                DrawSealRow(season, snapshot, seal, 295f, 512f + i * 74f, 960f, 68f, busy, compact: true);
            }

            var previewHeader = SeasonV1UiArt.CreateHorizontalSlice(transform, "FreeSkillsHeader",
                1280f, 512f, 985f, 44f, "season_banner", CoreLoopUiArt.DeepJade);
            var previewTitle = CoreLoopUiArt.Text("FreeSkillsHeaderTitle", previewHeader.transform,
                20f, 0f, 945f, 44f, UiText.Get(UiTextIds.UI_CORELOOP_0263), 23f, SeasonV1UiArt.BadgeIvoryText,
                true, false, TextAlignmentOptions.Center);
            previewTitle.raycastTarget = false;

            DrawSkillsGrid(snapshot, 1280f, 564f, 482f, 114f, 20f, 12f);

            var currentHonor = SeasonModels.FindCurrentHonor(snapshot);
            global::SeasonHonorView retroTarget = null;
            for (int i = 0; i < snapshot.Honors.Count; ++i)
            {
                var h = snapshot.Honors[i];
                if (h != null && !h.Unlocked && (h.IsRetroTarget || (snapshot.RetroHonorTargetSeasonId != 0u && h.SeasonId == snapshot.RetroHonorTargetSeasonId)))
                {
                    retroTarget = h;
                    break;
                }
            }
            string maxedMsg;
            if (retroTarget != null)
            {
                maxedMsg = UiText.Format(UiTextIds.UI_CORELOOP_0264,retroTarget.SeasonName,retroTarget.HonorTitleName,retroTarget.ProgressPoints,retroTarget.MaxPoints);
            }
            else if (currentHonor != null && currentHonor.Unlocked && !string.IsNullOrWhiteSpace(currentHonor.HonorTitleName))
            {
                maxedMsg = UiText.Format(UiTextIds.UI_CORELOOP_0265,currentHonor.HonorTitleName);
            }
            else
            {
                maxedMsg = UiText.Get(UiTextIds.UI_CORELOOP_0266);
            }
            CoreLoopUiArt.Card(transform, "MaxedNoticeBar", 295f, 814f, 1970f, 64f);
            if (currentHonor != null && currentHonor.Unlocked)
            {
                SeasonV1UiArt.CreateFixedIcon(transform, "MaxedHonorBadge", 315f, 822f, 48f, 48f,
                    SeasonV1UiArt.LoadHonorBadgeIcon(currentHonor.SeasonId, currentHonor.HonorBadgeIconKey),
                    CoreLoopUiArt.Gold);
            }
            var maxedLbl = CoreLoopUiArt.Text("MaxedNoticeText", transform, 375f, 824f, 1635f, 44f,
                maxedMsg, 23f, CoreLoopUiArt.DeepJade,
                true, false, TextAlignmentOptions.MidlineLeft);
            maxedLbl.enableAutoSizing = true;
            maxedLbl.fontSizeMin = 15f;
            maxedLbl.fontSizeMax = 23f;

            CoreLoopUiArt.Button("OpenHonorsWallFromMaxed", transform, 2028f, 821f, 220f, 50f,
                UiText.Get(UiTextIds.UI_CORELOOP_0267), ShowHonorsWall, true, retroTarget != null, 20f);

            DrawMaxedFreeSkillsFooter(snapshot, 886f);
        }

        private void DrawSealRow(
            SeasonClient season,
            global::SeasonStateSnapshot snapshot,
            global::SeasonSealOption seal,
            float x,
            float y,
            float w,
            float h,
            bool busy,
            bool compact)
        {
            bool isEquipped = seal.SealId == snapshot.EquippedSealId || seal.Equipped;
            string cardSprite = isEquipped ? "season_seal_card_equipped" : "season_seal_card_normal";
            SeasonV1UiArt.CreateHorizontalSlice(transform, "SealCard_" + seal.SealId, x, y, w, h,
                cardSprite, isEquipped ? SeasonV1UiArt.EquippedCardTint : SeasonV1UiArt.NormalCardTint);

            float iconSize = h - 14f;
            SeasonV1UiArt.CreateFixedIcon(transform, "SealIcon_" + seal.SealId,
                x + 20f, y + 7f, iconSize, iconSize,
                SeasonV1UiArt.LoadSealIcon(seal.SealId, seal.IconKey), CoreLoopUiArt.Ivory);

            float nameX = x + 20f + iconSize + 16f;
            float nameW = compact ? 156f : 210f;
            CoreLoopUiArt.Text("SealName_" + seal.SealId, transform, nameX, y + 8f, nameW, h - 16f,
                seal.Name, compact ? 25f : 29f, CoreLoopUiArt.DeepJade, true);

            float descX = nameX + nameW + 14f;
            float rightW = compact ? 170f : 220f;
            float descW = Mathf.Max(140f, w - (descX - x) - rightW - 28f);
            string resonanceHint = SeasonModels.DescribeSealResonance(seal, snapshot.SeasonId);
            if (!string.IsNullOrEmpty(resonanceHint))
            {
                float innerH = h - 10f;
                float topH = innerH * 0.54f;
                float bottomH = innerH - topH;
                var descLbl = CoreLoopUiArt.Text("SealDesc_" + seal.SealId, transform, descX, y + 5f, descW, topH,
                    seal.Description, compact ? 16f : 19f, CoreLoopUiArt.Ink, false, false);
                descLbl.enableAutoSizing = true; descLbl.fontSizeMin = 12f; descLbl.fontSizeMax = compact ? 16f : 19f;
                var resLbl = CoreLoopUiArt.Text("SealResonance_" + seal.SealId, transform, descX, y + 5f + topH, descW, bottomH,
                    resonanceHint, compact ? 14f : 17f, CoreLoopUiArt.DeepJade, true, false);
                resLbl.enableAutoSizing = true; resLbl.fontSizeMin = 11f; resLbl.fontSizeMax = compact ? 14f : 17f;
            }
            else
            {
                CoreLoopUiArt.Text("SealDesc_" + seal.SealId, transform, descX, y + 8f, descW, h - 16f,
                    seal.Description, compact ? 18f : 21f, CoreLoopUiArt.Ink, false, true);
            }

            float actionX = x + w - rightW - 18f;
            float actionY = y + (h - 48f) * 0.5f;
            if (isEquipped)
            {
                SeasonV1UiArt.CreateBadgePill(transform, "SealEquipped_" + seal.SealId,
                    actionX, actionY, rightW, 48f, "season_badge_equipped", UiText.Get(UiTextIds.UI_CORELOOP_0268), 22f,
                    CoreLoopUiArt.DeepJade, SeasonV1UiArt.BadgeIvoryText);
            }
            else
            {
                uint capturedId = seal.SealId;
                bool canSwitch = !busy && snapshot.CanSwitchSeal;
                CoreLoopUiArt.Button("EquipSeal_" + capturedId, transform,
                    actionX, actionY, rightW, 48f, UiText.Get(UiTextIds.UI_CORELOOP_0269),
                    () => season.EquipSeal(capturedId), canSwitch, false, 22f);
            }
        }

        private void DrawFreeSkillsToggleStrip(global::SeasonStateSnapshot snapshot, float y)
        {
            CoreLoopUiArt.Card(transform, "FreeSkillsBar", 295f, y, 1970f, 50f);
            var tag = SeasonV1UiArt.CreateHorizontalSlice(transform, "FreeSkillsTag",
                307f, y + 5f, 470f, 40f, "season_banner", CoreLoopUiArt.DeepJade);
            var tagText = CoreLoopUiArt.Text("FreeSkillsTagText", tag.transform,
                16f, 0f, 438f, 40f, UiText.Format(UiTextIds.UI_CORELOOP_0270,snapshot.SeasonSkills.Count), 21f,
                SeasonV1UiArt.BadgeIvoryText, true, false, TextAlignmentOptions.Center);
            tagText.raycastTarget = false;

            CoreLoopUiArt.Text("FreeSkillsSummary", transform, 796f, y + 6f, 1140f, 38f,
                UiText.Get(UiTextIds.UI_CORELOOP_0271), 20f, CoreLoopUiArt.Ink);

            CoreLoopUiArt.Button("ToggleSkillsPreview", transform, 1966f, y + 6f, 286f, 38f,
                UiText.Get(UiTextIds.UI_CORELOOP_0272), () => { _skillsExpanded = true; Refresh(); }, true, false, 20f);
        }

        private void DrawMaxedFreeSkillsFooter(global::SeasonStateSnapshot snapshot, float y)
        {
            CoreLoopUiArt.Card(transform, "MaxedSkillsFooter", 295f, y, 1970f, 52f);
            var tag = SeasonV1UiArt.CreateHorizontalSlice(transform, "MaxedSkillsTag",
                307f, y + 6f, 360f, 40f, "season_banner", CoreLoopUiArt.DeepJade);
            var tagText = CoreLoopUiArt.Text("MaxedSkillsTagText", tag.transform,
                14f, 0f, 332f, 40f, UiText.Format(UiTextIds.UI_CORELOOP_0273,snapshot.SeasonSkills.Count), 21f,
                SeasonV1UiArt.BadgeIvoryText, true, false, TextAlignmentOptions.Center);
            tagText.raycastTarget = false;

            CoreLoopUiArt.Text("MaxedSkillsBullets", transform, 688f, y + 7f, 1280f, 38f,
                UiText.Get(UiTextIds.UI_CORELOOP_0274),
                21f, CoreLoopUiArt.DeepJade, true);

            CoreLoopUiArt.Button("OpenSkillBookFromSeason", transform, 1995f, y + 7f, 256f, 38f,
                UiText.Get(UiTextIds.UI_CORELOOP_0275), OpenSkillBook, true, false, 20f);
        }

        private void DrawExpandedSkillsView(global::SeasonStateSnapshot snapshot)
        {
            var header = SeasonV1UiArt.CreateHorizontalSlice(transform, "ExpandedSkillsHeader",
                295f, 456f, 1970f, 54f, "season_banner", CoreLoopUiArt.DeepJade);
            var title = CoreLoopUiArt.Text("ExpandedSkillsTitle", header.transform,
                24f, 0f, 1500f, 54f, UiText.Format(UiTextIds.UI_CORELOOP_0276,snapshot.SeasonSkills.Count),
                25f, SeasonV1UiArt.BadgeIvoryText, true);
            title.raycastTarget = false;

            DrawSkillsGrid(snapshot, 295f, 524f, 972f, 152f, 26f, 18f);

            CoreLoopUiArt.Button("CollapseSkillsPreview", transform, 1650f, 868f, 290f, 54f,
                UiText.Get(UiTextIds.UI_CORELOOP_0277), () => { _skillsExpanded = false; Refresh(); }, true, false, 23f);
            CoreLoopUiArt.Button("OpenSkillBookExpanded", transform, 1960f, 868f, 305f, 54f,
                UiText.Get(UiTextIds.UI_CORELOOP_0278), OpenSkillBook, true, true, 23f);
        }

        private void DrawSkillsGrid(
            global::SeasonStateSnapshot snapshot,
            float startX,
            float startY,
            float cardW,
            float cardH,
            float gapX,
            float gapY)
        {
            int count = Mathf.Min(snapshot.SeasonSkills.Count, 4);
            for (int i = 0; i < count; ++i)
            {
                var skill = snapshot.SeasonSkills[i];
                if (skill == null) continue;
                int col = i % 2;
                int row = i / 2;
                float x = startX + col * (cardW + gapX);
                float y = startY + row * (cardH + gapY);
                CoreLoopUiArt.Card(transform, "SeasonSkillCard_" + skill.SkillTableId, x, y, cardW, cardH);

                float iconSize = Mathf.Min(104f, cardH - 22f);
                var icon = SeasonV1UiArt.CreateFixedIcon(transform, "SeasonSkillIcon_" + skill.SkillTableId,
                    x + 14f, y + (cardH - iconSize) * 0.5f, iconSize, iconSize,
                    SeasonV1UiArt.LoadSkillIcon(skill.SkillTableId, skill.IconKey), CoreLoopUiArt.DeepJade);
                SeasonV1UiArt.CreateSeasonCornerBadge(icon.transform, "CornerBadge", iconSize - 26f, 2f, 24f);

                float textX = x + 14f + iconSize + 14f;
                float textW = cardW - (textX - x) - 14f;
                CoreLoopUiArt.Text("SeasonSkillName_" + skill.SkillTableId, transform,
                    textX, y + 10f, Mathf.Max(120f, textW - 148f), 34f,
                    skill.Name, 24f, CoreLoopUiArt.DeepJade, true);

                string badgeText = skill.Unlocked ? UiText.Get(UiTextIds.UI_CORELOOP_0279) : UiText.Format(UiTextIds.UI_CORELOOP_0280,skill.UnlockLevel);
                SeasonV1UiArt.CreateBadgePill(transform, "SeasonSkillFreeBadge_" + skill.SkillTableId,
                    x + cardW - 144f, y + 10f, 130f, 34f, "season_badge_free", badgeText, 17f,
                    CoreLoopUiArt.Jade, SeasonV1UiArt.BadgeIvoryText);

                string rankText = skill.Unlocked
                    ? UiText.Format(UiTextIds.UI_CORELOOP_0281,skill.EffectiveRank,skill.MaxRank)
                    : UiText.Format(UiTextIds.UI_CORELOOP_0282,skill.UnlockLevel);
                CoreLoopUiArt.Text("SeasonSkillRank_" + skill.SkillTableId, transform,
                    textX, y + 44f, textW, 24f, rankText, 17f, CoreLoopUiArt.Jade);

                CoreLoopUiArt.Text("SeasonSkillDesc_" + skill.SkillTableId, transform,
                    textX, y + 68f, textW, cardH - 76f,
                    skill.Description, 17f, CoreLoopUiArt.Muted, false, true);
            }
        }

        private void DrawCatchupConfirmModal(
            SeasonClient season,
            global::SeasonStateSnapshot snapshot,
            SeasonCatchupQuote quote,
            bool busy)
        {
            var shade = QdaoUguiFactory.CreateImage("CatchupModalShade", transform, 0f, 0f, 2560f, 1080f, null, true);
            shade.color = new Color(0.02f, 0.08f, 0.06f, 0.65f);

            const float mx = 770f;
            const float my = 250f;
            const float mw = 1020f;
            const float mh = 560f;
            CoreLoopUiArt.Card(transform, "CatchupModalFrame", mx, my, mw, mh, selected: true);

            var banner = SeasonV1UiArt.CreateHorizontalSlice(transform, "CatchupModalBanner",
                mx + 180f, my + 20f, 660f, 70f, "season_banner", CoreLoopUiArt.DeepJade);
            var title = CoreLoopUiArt.Text("CatchupModalTitle", banner.transform,
                20f, 0f, 620f, 70f, UiText.Get(UiTextIds.UI_CORELOOP_0283), 32f, SeasonV1UiArt.BadgeIvoryText,
                true, false, TextAlignmentOptions.Center);
            title.raycastTarget = false;

            var closeBtn = QdaoUguiFactory.CreateArtButton("CatchupModalClose", transform,
                mx + mw - 78f, my + 18f, 60f, 60f, CoreLoopUiArt.Load("close"), out _);
            closeBtn.onClick.AddListener(() => { _pendingCatchupQuote = null; Refresh(); });

            string currencyName = SeasonModels.CurrencyName(quote.CurrencyType);
            bool affordable = snapshot.CurrencyBalance >= quote.TotalPrice;
            CoreLoopUiArt.Card(transform, "CatchupCostBox", mx + 120f, my + 120f, mw - 240f, 92f);
            CoreLoopUiArt.Text("CatchupCostText", transform, mx + 140f, my + 132f, mw - 280f, 68f,
                UiText.Format(UiTextIds.UI_CORELOOP_0284,quote.TotalPrice,currencyName), 38f,
                affordable ? CoreLoopUiArt.DeepJade : CoreLoopUiArt.Warning, true, false, TextAlignmentOptions.Center);

            SeasonV1UiArt.CreateBadgePill(transform, "CatchupProgressArrow",
                mx + 250f, my + 236f, mw - 500f, 62f, "season_badge_free",
                $"{quote.ProgressBefore}/{quote.MaxPoints}  →  {quote.ProgressAfter}/{quote.MaxPoints}",
                29f, new Color(0.84f, 0.92f, 0.85f, 0.96f), CoreLoopUiArt.DeepJade);

            CoreLoopUiArt.Card(transform, "CatchupPromiseBox", mx + 90f, my + 322f, mw - 180f, 78f);
            CoreLoopUiArt.Text("CatchupPromiseText", transform, mx + 106f, my + 332f, mw - 212f, 58f,
                affordable
                    ? UiText.Get(UiTextIds.UI_CORELOOP_0285)
                    : UiText.Format(UiTextIds.UI_CORELOOP_0286,currencyName,snapshot.CurrencyBalance,quote.TotalPrice),
                23f, affordable ? CoreLoopUiArt.Ink : CoreLoopUiArt.Warning, false, true, TextAlignmentOptions.Center);

            CoreLoopUiArt.Button("CatchupConfirmCancel", transform, mx + 120f, my + 436f, 350f, 76f,
                UiText.Get(UiTextIds.COMMON_CANCEL), () => { _pendingCatchupQuote = null; Refresh(); }, !busy, false, 28f);

            var capturedQuote = quote;
            CoreLoopUiArt.Button("CatchupConfirmSubmit", transform, mx + mw - 470f, my + 436f, 350f, 76f,
                UiText.Get(UiTextIds.UI_CORELOOP_0287), () =>
                {
                    _pendingCatchupQuote = null;
                    season.CatchupSeal(capturedQuote.RequestPoints);
                }, !busy && affordable && snapshot.CanCatchup, true, 28f);
        }

        private void OpenCatchupConfirm(SeasonCatchupQuote quote)
        {
            _pendingCatchupQuote = quote;
            Refresh();
        }

        private void ValidatePendingQuote(global::SeasonStateSnapshot snapshot)
        {
            if (!_pendingCatchupQuote.HasValue) return;
            var q = _pendingCatchupQuote.Value;
            if (snapshot == null || !snapshot.Available || snapshot.SeasonId != q.SeasonId ||
                snapshot.ProgressPoints != q.ProgressBefore || !snapshot.CanCatchup ||
                snapshot.CatchupCurrencyType != q.CurrencyType)
            {
                // 快照已刷新（如刚结算一局或报价变化）：关闭旧确认框，避免按旧报价误提交。
                _pendingCatchupQuote = null;
            }
        }

        private void OpenSkillBook()
        {
            _root?.CloseCurrent();
            SkillUiRoot.Open();
        }

        private void ConfigureSurfaceMode(bool masterMode)
        {
            if (!(transform is RectTransform rt)) return;
            var fit = GetComponent<QdaoMaster1to1Fit>();
            var reveal = GetComponent<Tweening.UiPopupRevealFeedback>();
            if (masterMode)
            {
                if (fit != null) fit.enabled = false;
                if (reveal != null) reveal.enabled = false;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                rt.localScale = UnityEngine.Vector3.one;
            }
            else
            {
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(2560f, 1080f);
                var safeFit = QdaoMaster1to1.AttachSafeFit(rt, 2560f, 1080f, visibleW: 2160f, visibleH: 1020f);
                if (safeFit != null) safeFit.enabled = true;
                if (reveal != null) reveal.enabled = true;
            }
        }

        /// <summary>
        /// 1:1 同源母图还原（01-season-seal-main-transparent.png 1536×1024 原像素装配，静态区 0 差，
        /// 完整保留全部 4 页签切换、进度/追赶、4 选 1 赛季印、免费技能折叠展开与二次确认报价弹窗）。
        /// </summary>
        private bool TryRenderMaster1to1Tab0(SeasonClient season, global::SeasonStateSnapshot snapshot, string frameTitle)
        {
            ConfigureSurfaceMode(masterMode: true);
            var frame = QdaoMaster1to1.MountMasterFrame(
                transform, "SeasonSealMasterRoot", MasterRoot, "season_seal_shell_empty", MasterW, MasterH, out _);
            if (frame == null) return false;

            bool busy = season.ActionPending || season.RequiresReconnect;
            bool maxed = snapshot.MaxPoints > 0u && snapshot.ProgressPoints >= snapshot.MaxPoints;

            // 1. 顶部居中翡翠玉匾主标题 + 右上赛季常开/时间胶囊 + 右上关闭钮热区
            QdaoMaster1to1.CreateStyledText(frame, "SeasonMasterTitle", frameTitle,
                524f, 48f, 488f, 68f, 42f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 22f);

            string timeLabel = SeasonModels.FormatSeasonTimeLabel(snapshot.EndsAtMs, snapshot.ServerNowMs);
            QdaoMaster1to1.CreateStyledText(frame, "SeasonTimePill", timeLabel,
                1196f, 90f, 166f, 44f, 22f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 13f);

            var closeBtn = QdaoUguiFactory.CreateHitButton("CloseSeasonSeal", frame, 1394f, 44f, 92f, 92f);
            closeBtn.onClick.AddListener(_root.CloseCurrent);

            // 左上宣纸留白区：4 个轻量页签入口，保留荣誉墙/阵法/试炼志全部跳转能力且绝不遮挡玉匾
            CoreLoopUiArt.Button("SeasonTab", frame, 112f, 96f, 76f, 34f,
                UiText.Get(UiTextIds.GAME_CORELOOP_0251), Show, true, true, 15f, "tab_active");
            CoreLoopUiArt.Button("HonorsTab", frame, 192f, 96f, 76f, 34f,
                UiText.Get(UiTextIds.UI_CORELOOP_0219), ShowHonorsWall, true, false, 15f, "tab_normal");
            CoreLoopUiArt.Button("FormationTab", frame, 272f, 96f, 76f, 34f,
                UiText.Get(UiTextIds.UI_CORELOOP_0220), ShowFormations, true, false, 15f, "tab_normal");
            CoreLoopUiArt.Button("JournalTab", frame, 352f, 96f, 76f, 34f,
                UiText.Get(UiTextIds.UI_CORELOOP_0221), () => _root.OpenTrialJournal(), true, false, 15f, "tab_normal");

            // 2. 左上翡翠进度玉牌（6 / 12 + 动态翡翠进度条 + 战斗/追赶来源拆解）
            QdaoMaster1to1.CreateStyledText(frame, "ProgressFraction", $"{snapshot.ProgressPoints} / {snapshot.MaxPoints}",
                304f, 156f, 200f, 48f, 34f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 20f);
            float ratio = SeasonEconomyUiArt.ComputeProgressRatio(snapshot.ProgressPoints, snapshot.MaxPoints);
            if (ratio > 0f)
            {
                var fill = QdaoUguiFactory.CreateImage("ProgressFill", frame, 297f, 215f, Mathf.Max(6f, 208f * ratio), 16f, null, false);
                fill.color = QdaoUguiTheme.Html("#47C986");
            }
            QdaoMaster1to1.CreateStyledText(frame, "ProgressBreakdown", SeasonModels.DescribeProgressBreakdown(snapshot),
                290f, 240f, 224f, 32f, 18f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

            // 3. 右上轻属性区（心形/盾形图标锁定在母壳上，原位灌入气血与防御实时加成及规则行）
            string hpValText = UiText.Format(UiTextIds.UI_CORELOOP_0226,
                SeasonModels.FormatBpsOneDecimal(snapshot.CurrentMaxHealthBps),
                SeasonModels.FormatBpsOneDecimal(snapshot.CapMaxHealthBps));
            string defValText = UiText.Format(UiTextIds.UI_CORELOOP_0227,
                SeasonModels.FormatBpsOneDecimal(snapshot.CurrentDefenseBps),
                SeasonModels.FormatBpsOneDecimal(snapshot.CapDefenseBps));
            QdaoMaster1to1.CreateStyledText(frame, "HealthBonus", hpValText,
                634f, 158f, 360f, 36f, 20f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 13f);
            QdaoMaster1to1.CreateStyledText(frame, "DefenseBonus", defValText,
                1068f, 158f, 344f, 36f, 20f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 13f);
            QdaoMaster1to1.CreateStyledText(frame, "NoSpeedNote", UiText.Get(UiTextIds.UI_CORELOOP_0228),
                740f, 200f, 460f, 32f, 18f, CoreLoopUiArt.Muted, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);
            QdaoMaster1to1.CreateStyledText(frame, "SourceRuleLine", BuildRuleAndHonorLine(snapshot),
                566f, 240f, 840f, 36f, 18f, CoreLoopUiArt.Ink, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

            // 4. 中部主区：4 选 1 赛季印列表 或 展开态 2×2 免费技能网格
            if (_skillsExpanded)
            {
                DrawMasterExpandedSkills(frame, snapshot);
            }
            else
            {
                float[] rowYs = { 296f, 414f, 522f, 630f };
                float[] iconCenterYs = { 354f, 467f, 575f, 683f };
                var selRowSprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, "seal_row_selected");
                var nrmRowSprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, "seal_row_normal");
                int count = Mathf.Min(snapshot.Seals.Count, 4);
                for (int i = 0; i < count; ++i)
                {
                    var seal = snapshot.Seals[i];
                    if (seal == null) continue;
                    bool isEquipped = seal.SealId == snapshot.EquippedSealId || seal.Equipped;
                    float ry = rowYs[i];
                    float rh = isEquipped ? 116f : 106f;
                    var rowBg = QdaoUguiFactory.CreateImage("SealCard_" + seal.SealId, frame, 96f, ry, 1330f, rh,
                        isEquipped ? selRowSprite : nrmRowSprite, false);
                    rowBg.type = Image.Type.Simple;
                    rowBg.color = Color.white;

                    var iconSprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, "seal_icon_" + i)
                        ?? SeasonV1UiArt.LoadSealIcon(seal.SealId, seal.IconKey);
                    if (iconSprite != null)
                    {
                        var iconImg = QdaoUguiFactory.CreateImage("SealIcon_" + seal.SealId, frame,
                            235f - 58f, iconCenterYs[i] - 58f, 116f, 116f, iconSprite, false);
                        iconImg.type = Image.Type.Simple;
                        iconImg.color = Color.white;
                    }

                    QdaoMaster1to1.CreateStyledText(frame, "SealName_" + seal.SealId, seal.Name,
                        312f, ry + 18f, 194f, rh - 36f, 32f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                        TextAlignmentOptions.Center, autoSize: true, minFontSize: 18f);

                    string resonanceHint = SeasonModels.DescribeSealResonance(seal, snapshot.SeasonId);
                    string descFull = string.IsNullOrEmpty(resonanceHint) ? seal.Description : $"{seal.Description}\n{resonanceHint}";
                    QdaoMaster1to1.CreateStyledText(frame, "SealDesc_" + seal.SealId, descFull,
                        536f, ry + 14f, 626f, rh - 28f, 20f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                        TextAlignmentOptions.MidlineLeft, wrap: true, autoSize: true, minFontSize: 13f);

                    // 右侧按钮区（已佩戴翡翠胶囊 / 可切换暖宣纸钮）
                    float btnY = ry + (rh - 58f) * 0.5f;
                    if (isEquipped)
                    {
                        QdaoMaster1to1.CreateStyledText(frame, "SealEquipped_" + seal.SealId, UiText.Get(UiTextIds.UI_CORELOOP_0268),
                            1186f, btnY, 196f, 58f, 24f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Primary,
                            TextAlignmentOptions.Center, autoSize: true, minFontSize: 15f);
                    }
                    else
                    {
                        uint capturedId = seal.SealId;
                        bool canSwitch = !busy && snapshot.CanSwitchSeal;
                        var swBtn = QdaoUguiFactory.CreateHitButton("EquipSeal_" + capturedId, frame, 1180f, btnY, 208f, 58f);
                        swBtn.interactable = canSwitch;
                        swBtn.onClick.AddListener(() => season.EquipSeal(capturedId));
                        QdaoMaster1to1.CreateStyledText(swBtn.transform, "Label", UiText.Get(UiTextIds.UI_CORELOOP_0269),
                            0f, 0f, 208f, 58f, 24f, canSwitch ? QdaoUguiTheme.GuildRichInk : CoreLoopUiArt.Muted,
                            QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, autoSize: true, minFontSize: 15f);
                    }
                }
            }

            // 5. 云纹分隔线动态切换提示
            string switchHint = snapshot.CanSwitchSeal
                ? UiText.Get(UiTextIds.UI_CORELOOP_0257)
                : (!string.IsNullOrWhiteSpace(snapshot.ActionUnavailableReason)
                    ? UiText.ResolveServerText(snapshot.ActionUnavailableReason)
                    : UiText.Get(UiTextIds.UI_CORELOOP_0258));
            QdaoMaster1to1.CreateStyledText(frame, "SwitchHint", switchHint,
                620f, 758f, 296f, 42f, 22f, snapshot.CanSwitchSeal ? QdaoUguiTheme.GuildRichInk : CoreLoopUiArt.Warning,
                QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);

            // 6. 底部追赶栏（未满级显示余额+补1点+一键补满；已满级显示满级荣誉与荣誉墙直达）
            string currencyName = SeasonModels.CurrencyName(snapshot.CatchupCurrencyType);
            QdaoMaster1to1.CreateStyledText(frame, "CurrencyBalance",
                UiText.Format(UiTextIds.UI_CORELOOP_0259, currencyName, snapshot.CurrencyBalance),
                236f, 830f, 282f, 52f, 25f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);

            if (maxed)
            {
                var currentHonor = SeasonModels.FindCurrentHonor(snapshot);
                string maxedMsg = currentHonor != null && currentHonor.Unlocked && !string.IsNullOrWhiteSpace(currentHonor.HonorTitleName)
                    ? UiText.Format(UiTextIds.UI_CORELOOP_0265, currentHonor.HonorTitleName)
                    : UiText.Get(UiTextIds.UI_CORELOOP_0266);
                QdaoMaster1to1.CreateStyledText(frame, "MaxedNoticeText", maxedMsg,
                    564f, 830f, 570f, 52f, 21f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 14f);
                QdaoMaster1to1.CreateMasterButton(frame, "OpenHonorsWallFromMaxed", UiText.Get(UiTextIds.UI_CORELOOP_0267),
                    1148f, 816f, 234f, 80f, MasterRoot, "btn_catchup_full", ShowHonorsWall, primary: true, fontSize: 22f);
            }
            else if (snapshot.CatchupPricePerPoint > 0UL)
            {
                bool hasOneQuote = SeasonModels.TryBuildCatchupQuote(snapshot, 1u, out var oneQuote);
                bool hasFullQuote = SeasonModels.TryBuildCatchupQuote(snapshot, 0u, out var fullQuote);
                bool canOpenOne = !busy && hasOneQuote;
                bool canOpenFull = !busy && hasFullQuote;

                QdaoMaster1to1.CreateMasterButton(frame, "CatchupOne",
                    UiText.Format(UiTextIds.UI_CORELOOP_0260, snapshot.CatchupPricePerPoint, currencyName),
                    570f, 814f, 376f, 84f, MasterRoot, "btn_catchup_one",
                    () => OpenCatchupConfirm(oneQuote), primary: false, fontSize: 24f, enabled: canOpenOne);

                ulong fullPrice = hasFullQuote ? fullQuote.TotalPrice : snapshot.CatchupRemainingTotalPrice;
                uint rem = SeasonModels.RemainingCatchupPoints(snapshot);
                QdaoMaster1to1.CreateMasterButton(frame, "CatchupFull",
                    UiText.Format(UiTextIds.UI_CORELOOP_0261, rem, fullPrice, currencyName),
                    972f, 814f, 410f, 84f, MasterRoot, "btn_catchup_full",
                    () => OpenCatchupConfirm(fullQuote), primary: true, fontSize: 24f, enabled: canOpenFull);
            }
            else
            {
                QdaoMaster1to1.CreateStyledText(frame, "CatchupDisabled", UiText.Get(UiTextIds.UI_CORELOOP_0262),
                    570f, 830f, 810f, 52f, 21f, CoreLoopUiArt.Muted, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 14f);
            }

            // 7. 底部免费技能折叠条（整条与右箭头可点击展开/收起免费技能 2×2 预览）
            QdaoMaster1to1.CreateStyledText(frame, "FreeSkillsTagText",
                UiText.Format(UiTextIds.UI_CORELOOP_0270, snapshot.SeasonSkills.Count),
                256f, 920f, 402f, 42f, 20f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Primary,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 13f);
            QdaoMaster1to1.CreateStyledText(frame, "FreeSkillsSummary", UiText.Get(UiTextIds.UI_CORELOOP_0271),
                696f, 920f, 592f, 42f, 18f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 12f);
            var toggleBtn = QdaoUguiFactory.CreateHitButton("ToggleSkillsPreview", frame, 180f, 914f, 1180f, 54f);
            toggleBtn.onClick.AddListener(() => { _skillsExpanded = !_skillsExpanded; Refresh(); });

            if (!string.IsNullOrEmpty(season.Status))
            {
                QdaoMaster1to1.CreateStyledText(frame, "SeasonStatus", season.Status,
                    180f, 968f, 1176f, 28f, 16f, season.StatusIsError ? CoreLoopUiArt.Warning : CoreLoopUiArt.DeepJade,
                    QdaoUiTypographyRole.Body, TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);
            }

            if (_pendingCatchupQuote.HasValue)
                DrawMasterCatchupConfirmModal(frame, season, snapshot, _pendingCatchupQuote.Value, busy);

            return true;
        }

        private void DrawMasterExpandedSkills(RectTransform frame, global::SeasonStateSnapshot snapshot)
        {
            QdaoMaster1to1.CreateStyledText(frame, "ExpandedSkillsTitle",
                UiText.Format(UiTextIds.UI_CORELOOP_0276, snapshot.SeasonSkills.Count),
                136f, 304f, 860f, 42f, 24f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);
            CoreLoopUiArt.Button("CollapseSkillsPreview", frame, 1020f, 304f, 176f, 42f,
                UiText.Get(UiTextIds.UI_CORELOOP_0277), () => { _skillsExpanded = false; Refresh(); }, true, false, 18f);
            CoreLoopUiArt.Button("OpenSkillBookExpanded", frame, 1210f, 304f, 196f, 42f,
                UiText.Get(UiTextIds.UI_CORELOOP_0278), OpenSkillBook, true, true, 18f);

            int count = Mathf.Min(snapshot.SeasonSkills.Count, 4);
            const float cardW = 626f;
            const float cardH = 182f;
            const float gapX = 24f;
            const float gapY = 16f;
            for (int i = 0; i < count; ++i)
            {
                var skill = snapshot.SeasonSkills[i];
                if (skill == null) continue;
                int col = i % 2;
                int row = i / 2;
                float x = 132f + col * (cardW + gapX);
                float y = 358f + row * (cardH + gapY);
                CoreLoopUiArt.Card(frame, "SeasonSkillCard_" + skill.SkillTableId, x, y, cardW, cardH);
                var icon = SeasonV1UiArt.CreateFixedIcon(frame, "SeasonSkillIcon_" + skill.SkillTableId,
                    x + 16f, y + 36f, 108f, 108f,
                    SeasonV1UiArt.LoadSkillIcon(skill.SkillTableId, skill.IconKey), CoreLoopUiArt.DeepJade);
                SeasonV1UiArt.CreateSeasonCornerBadge(icon.transform, "CornerBadge", 82f, 2f, 24f);
                QdaoMaster1to1.CreateStyledText(frame, "SeasonSkillName_" + skill.SkillTableId, skill.Name,
                    x + 138f, y + 14f, 320f, 36f, 23f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);
                string badgeText = skill.Unlocked ? UiText.Get(UiTextIds.UI_CORELOOP_0279) : UiText.Format(UiTextIds.UI_CORELOOP_0280, skill.UnlockLevel);
                SeasonV1UiArt.CreateBadgePill(frame, "SeasonSkillFreeBadge_" + skill.SkillTableId,
                    x + cardW - 146f, y + 14f, 130f, 34f, "season_badge_free", badgeText, 16f,
                    CoreLoopUiArt.Jade, SeasonV1UiArt.BadgeIvoryText);
                string rankText = skill.Unlocked
                    ? UiText.Format(UiTextIds.UI_CORELOOP_0281, skill.EffectiveRank, skill.MaxRank)
                    : UiText.Format(UiTextIds.UI_CORELOOP_0282, skill.UnlockLevel);
                QdaoMaster1to1.CreateStyledText(frame, "SeasonSkillRank_" + skill.SkillTableId, rankText,
                    x + 138f, y + 52f, cardW - 154f, 26f, 17f, CoreLoopUiArt.Jade, QdaoUiTypographyRole.Body);
                QdaoMaster1to1.CreateStyledText(frame, "SeasonSkillDesc_" + skill.SkillTableId, skill.Description,
                    x + 138f, y + 80f, cardW - 154f, 90f, 17f, CoreLoopUiArt.Muted, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.TopLeft, wrap: true, autoSize: true, minFontSize: 12f);
            }
        }

        private void DrawMasterCatchupConfirmModal(
            RectTransform frame,
            SeasonClient season,
            global::SeasonStateSnapshot snapshot,
            SeasonCatchupQuote quote,
            bool busy)
        {
            var shade = QdaoUguiFactory.CreateImage("CatchupModalShade", frame, 0f, 0f, MasterW, MasterH, null, true);
            shade.color = new Color(0.02f, 0.08f, 0.06f, 0.65f);
            const float mw = 860f;
            const float mh = 490f;
            float mx = (MasterW - mw) * 0.5f;
            float my = (MasterH - mh) * 0.5f;
            CoreLoopUiArt.Card(frame, "CatchupModalFrame", mx, my, mw, mh, selected: true);
            QdaoMaster1to1.CreateStyledText(frame, "CatchupModalTitle", UiText.Get(UiTextIds.UI_CORELOOP_0283),
                mx + 80f, my + 24f, mw - 160f, 56f, 30f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 20f);
            string currencyName = SeasonModels.CurrencyName(quote.CurrencyType);
            bool affordable = snapshot.CurrencyBalance >= quote.TotalPrice;
            QdaoMaster1to1.CreateStyledText(frame, "CatchupCostText",
                UiText.Format(UiTextIds.UI_CORELOOP_0284, quote.TotalPrice, currencyName),
                mx + 60f, my + 104f, mw - 120f, 64f, 34f,
                affordable ? CoreLoopUiArt.DeepJade : CoreLoopUiArt.Warning, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 20f);
            QdaoMaster1to1.CreateStyledText(frame, "CatchupProgressArrow",
                $"{quote.ProgressBefore}/{quote.MaxPoints}  →  {quote.ProgressAfter}/{quote.MaxPoints}",
                mx + 120f, my + 184f, mw - 240f, 52f, 28f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center);
            QdaoMaster1to1.CreateStyledText(frame, "CatchupPromiseText",
                affordable
                    ? UiText.Get(UiTextIds.UI_CORELOOP_0285)
                    : UiText.Format(UiTextIds.UI_CORELOOP_0286, currencyName, snapshot.CurrencyBalance, quote.TotalPrice),
                mx + 70f, my + 252f, mw - 140f, 96f, 21f, affordable ? CoreLoopUiArt.Ink : CoreLoopUiArt.Warning,
                QdaoUiTypographyRole.Body, TextAlignmentOptions.Center, wrap: true, autoSize: true, minFontSize: 14f);
            QdaoMaster1to1.CreateMasterButton(frame, "CatchupConfirmCancel", UiText.Get(UiTextIds.COMMON_CANCEL),
                mx + 60f, my + 376f, 340f, 78f, MasterRoot, "btn_catchup_one",
                () => { _pendingCatchupQuote = null; Refresh(); }, primary: false, fontSize: 26f, enabled: !busy);
            var capturedQuote = quote;
            QdaoMaster1to1.CreateMasterButton(frame, "CatchupConfirmSubmit", UiText.Get(UiTextIds.UI_CORELOOP_0287),
                mx + mw - 400f, my + 376f, 340f, 78f, MasterRoot, "btn_catchup_full",
                () =>
                {
                    _pendingCatchupQuote = null;
                    season.CatchupSeal(capturedQuote.RequestPoints);
                }, primary: true, fontSize: 26f, enabled: !busy && affordable && snapshot.CanCatchup);
        }

        private void DrawTrialJournal()
        {
            var journal = _game.TrialJournal;
            var snapshot = journal?.Snapshot;
            if (snapshot == null || !snapshot.Available)
            {
                CoreLoopUiArt.Text("JournalUnavailable", transform, 350f, 390f, 1840f, 100f,
                    string.IsNullOrWhiteSpace(snapshot?.UnavailableReason) ? UiText.Get(UiTextIds.UI_CORELOOP_0288) : UiText.ResolveServerText(snapshot.UnavailableReason), 32f,
                    CoreLoopUiArt.Muted, false, true, TextAlignmentOptions.Center);
                CoreLoopUiArt.Button("JournalRetry", transform, 1060f, 555f, 420f, 70f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0289), () => journal?.RequestSnapshot(true), true, true, 27f);
                return;
            }

            CoreLoopUiArt.Text("JournalProgress", transform, 315f, 320f, 1480f, 60f,
                UiText.Format(UiTextIds.UI_CORELOOP_0290,snapshot.TotalPermanentLitSeals,snapshot.TotalPermanentSeals,journal.ClaimableMilestoneCount),
                30f, CoreLoopUiArt.DeepJade, true);
            CoreLoopUiArt.Button("OpenFullJournal", transform, 1825f, 322f, 420f, 56f,
                UiText.Get(UiTextIds.UI_CORELOOP_0291), _root.OpenTrialJournal, true, false, 21f);
            var milestones = snapshot.Milestones;
            int pageCount = Mathf.Max(1, (milestones.Count + 3) / 4);
            _milestonePage = Mathf.Clamp(_milestonePage, 0, pageCount - 1);
            for (int visible = 0; visible < 4; ++visible)
            {
                int index = _milestonePage * 4 + visible;
                if (index >= milestones.Count) break;
                var milestone = milestones[index];
                if (milestone == null) continue;
                float x = 310f + (visible % 2) * 980f;
                float y = 405f + (visible / 2) * 224f;
                CoreLoopUiArt.Card(transform, "Milestone" + index, x, y, 940f, 202f);
                CoreLoopUiArt.Text("MilestoneName" + index, transform, x + 22f, y + 12f, 720f, 42f,
                    milestone.Title, 27f, CoreLoopUiArt.DeepJade, true);
                CoreLoopUiArt.Badge(transform, "MilestoneStatus" + index, x + 718f, y + 13f, 195f,
                    milestone.Claimed ? UiText.Get(UiTextIds.UI_CORELOOP_0292) : milestone.Claimable ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0188) : UiText.Get(UiTextIds.UI_CORELOOP_0293),
                    milestone.Claimable ? CoreLoopUiArt.Jade : CoreLoopUiArt.Muted);
                CoreLoopUiArt.Text("MilestoneDesc" + index, transform, x + 22f, y + 59f, 880f, 53f,
                    milestone.Desc, 21f, CoreLoopUiArt.Ink, false, true);
                CoreLoopUiArt.Text("MilestoneSeals" + index, transform, x + 22f, y + 119f, 510f, 32f,
                    UiText.Format(UiTextIds.UI_CORELOOP_0294,milestone.CurrentSeals,milestone.RequiredSeals,milestone.BoundSandCount,milestone.BoundArtifactVoucherCount),
                    20f, CoreLoopUiArt.Muted);
                uint milestoneId = milestone.MilestoneId;
                CoreLoopUiArt.Button("ClaimMilestone" + index, transform, x + 707f, y + 139f, 208f, 52f,
                    milestone.Claimed ? UiText.Get(UiTextIds.UI_CORELOOP_0292) : UiText.Get(UiTextIds.UI_CORELOOP_0295),
                    () => journal.ClaimMilestone(milestoneId),
                    milestone.Claimable && snapshot.CanOperate, true, 23f);
            }
            CoreLoopUiArt.Button("PrevMilestonePage", transform, 835f, 860f, 210f, 59f,
                UiText.Get(UiTextIds.UI_CORELOOP_0296), () => { --_milestonePage; Refresh(); }, _milestonePage > 0, false, 23f);
            CoreLoopUiArt.Text("MilestonePage", transform, 1075f, 867f, 270f, 45f,
                $"{_milestonePage + 1} / {pageCount}", 25f, CoreLoopUiArt.Muted,
                false, false, TextAlignmentOptions.Center);
            CoreLoopUiArt.Button("NextMilestonePage", transform, 1370f, 860f, 210f, 59f,
                UiText.Get(UiTextIds.UI_CORELOOP_0297), () => { ++_milestonePage; Refresh(); }, _milestonePage + 1 < pageCount, false, 23f);
            if (!string.IsNullOrEmpty(journal.Status))
                CoreLoopUiArt.Text("JournalStatus", transform, 330f, 928f, 1840f, 34f,
                    journal.Status, 21f, journal.StatusIsError ? CoreLoopUiArt.Warning : CoreLoopUiArt.Jade);
        }

        private bool TryRenderMaster1to1WuxingTab(SeasonClient season)
        {
            ConfigureSurfaceMode(masterMode: true);
            var frame = RenderWuxingMaster1to1(
                transform,
                season,
                _game,
                onClose: _root.CloseCurrent,
                onTabSeason: Show,
                onTabHonors: ShowHonorsWall,
                onTabJournal: () => _root.OpenTrialJournal());
            if (frame != null) return true;
            ConfigureSurfaceMode(masterMode: false);
            return false;
        }

        private static Rect WuxingLayoutRect(string key, float fx, float fy, float fw, float fh) =>
            QdaoMaster1to1.TryGetLayoutRect(WuxingMasterRoot, key, out var r) ? r : new Rect(fx, fy, fw, fh);

        /// <summary>
        /// 1:1 同源母图还原（designs/wuxing-affinity-yinyang-v1/master_approved.png 1680×944 原像素装配，
        /// 静态区 max_diff == 0，完整承载本命五行参悟/切换、太极阴阳攻守拨片、十态生克双环、五行八卦阵盘与 7 套流派同步）。
        /// </summary>
        public static RectTransform RenderWuxingMaster1to1(
            UnityEngine.Transform host,
            SeasonClient season,
            GameClient game,
            System.Action onClose,
            System.Action onTabSeason,
            System.Action onTabHonors,
            System.Action onTabJournal,
            ulong? silverOverride = null,
            string loadoutLabelOverride = null)
        {
            var frame = QdaoMaster1to1.MountMasterFrame(
                host, "WuxingAffinityMasterRoot", WuxingMasterRoot, "wuxing_affinity_shell_empty",
                WuxingMasterW, WuxingMasterH, out _, attachReveal: false);
            if (frame == null) return null;

            uint equipped = season?.EquippedFormationId ?? 0u;
            bool busy = season != null && (season.ActionPending || season.RequiresReconnect);
            uint myClassId = game != null ? game.ResolveRoleClassId(game.PlayerId) : 2u;
            uint activePetTableId = ResolveActivePetTableId(game);

            uint playerElem = season != null && WuxingExpansionModels.IsValidElement(season.WuxingElement)
                ? season.WuxingElement
                : WuxingExpansionModels.DefaultElementOfClass(myClassId);
            if (!WuxingExpansionModels.IsValidElement(playerElem))
                playerElem = WuxingExpansionModels.ElementMetal;

            uint activeStance = season != null
                ? WuxingExpansionModels.NormalizeStance(season.YinYangStance)
                : WuxingExpansionModels.StanceYang;
            bool isYang = activeStance == WuxingExpansionModels.StanceYang;
            uint petElem = WuxingExpansionModels.ElementOfPet(activePetTableId);
            bool synergyReady = WuxingExpansionModels.AreElementsMutuallyGenerating(playerElem, petElem);
            ulong unlockCostGold = season?.WuxingUnlockCostGold ?? WuxingExpansionModels.UnlockCostGold;

            // 1. 顶部主牌匾题字 + 右上关闭钮热区
            var titleR = WuxingLayoutRect("titleLabel", 562f, 54f, 556f, 56f);
            QdaoMaster1to1.CreateStyledText(frame, "WuxingMasterTitle",
                UiText.Get(UiTextIds.GAME_WUXING_PANEL_MAIN_TITLE),
                titleR.x, titleR.y, titleR.width, titleR.height,
                38f, QdaoUguiTheme.GuildTitleCream, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 22f);

            var closeR = WuxingLayoutRect("closeHit", 1544f, 48f, 92f, 92f);
            var closeBtn = QdaoUguiFactory.CreateHitButton("CloseWuxingMaster", frame, closeR.x, closeR.y, closeR.width, closeR.height);
            if (onClose != null) closeBtn.onClick.AddListener(() => onClose());

            // 2. 顶部资源与规则条（银两余额 / 已参悟数量 / 0 银两秒切 / 7 套流派联动胶囊）
            var silverR = WuxingLayoutRect("resSilverText", 236f, 134f, 304f, 44f);
            string silverText = TryResolveTotalSilver(game, silverOverride, out ulong totalSilver)
                ? UiText.Format(UiTextIds.GAME_WUXING_RES_SILVER_FMT, totalSilver)
                : UiText.Get(UiTextIds.GAME_WUXING_RES_SILVER_PENDING);
            QdaoMaster1to1.CreateStyledText(frame, "ResSilverText", silverText,
                silverR.x, silverR.y, silverR.width, silverR.height,
                20f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 13f);

            int unlockedCount = CountUnlockedWuxingElements(season, playerElem);
            var unlockedR = WuxingLayoutRect("resUnlockedText", 628f, 134f, 206f, 44f);
            QdaoMaster1to1.CreateStyledText(frame, "ResUnlockedText",
                UiText.Format(UiTextIds.GAME_WUXING_RES_UNLOCKED_FMT, unlockedCount),
                unlockedR.x, unlockedR.y, unlockedR.width, unlockedR.height,
                20f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 13f);

            var freeSwR = WuxingLayoutRect("resFreeSwitchText", 932f, 134f, 290f, 44f);
            QdaoMaster1to1.CreateStyledText(frame, "ResFreeSwitchText",
                UiText.Get(UiTextIds.GAME_WUXING_RES_FREE_SWITCH),
                freeSwR.x, freeSwR.y, freeSwR.width, freeSwR.height,
                20f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 13f);

            var syncPillR = WuxingLayoutRect("resLoadoutPillText", 1274f, 134f, 258f, 44f);
            QdaoMaster1to1.CreateStyledText(frame, "ResLoadoutSyncText",
                UiText.Get(UiTextIds.GAME_WUXING_RES_LOADOUT_SYNC),
                syncPillR.x, syncPillR.y, syncPillR.width, syncPillR.height,
                19f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

            // 3. 顶部 4 页签（赛季道印 / 十季荣誉 / 五行阴阳[选中] / 试炼志）
            var tab0R = WuxingLayoutRect("tab0", 238f, 198f, 288f, 62f);
            var tab1R = WuxingLayoutRect("tab1", 536f, 198f, 299f, 62f);
            var tab2R = WuxingLayoutRect("tab2", 842f, 197f, 312f, 63f);
            var tab3R = WuxingLayoutRect("tab3", 1162f, 198f, 284f, 62f);
            QdaoMaster1to1.CreateMasterButton(frame, "SeasonTab", UiText.Get(UiTextIds.GAME_CORELOOP_0251),
                tab0R.x, tab0R.y, tab0R.width, tab0R.height, WuxingMasterRoot, "tab_normal", onTabSeason, primary: false, fontSize: 25f);
            QdaoMaster1to1.CreateMasterButton(frame, "HonorsTab", UiText.Get(UiTextIds.UI_CORELOOP_0219),
                tab1R.x, tab1R.y, tab1R.width, tab1R.height, WuxingMasterRoot, "tab_normal", onTabHonors, primary: false, fontSize: 25f);
            QdaoMaster1to1.CreateMasterButton(frame, "FormationTab", UiText.Get(UiTextIds.UI_CORELOOP_0220),
                tab2R.x, tab2R.y, tab2R.width, tab2R.height, WuxingMasterRoot, "tab_selected", null, primary: true, fontSize: 25f);
            QdaoMaster1to1.CreateMasterButton(frame, "JournalTab", UiText.Get(UiTextIds.UI_CORELOOP_0221),
                tab3R.x, tab3R.y, tab3R.width, tab3R.height, WuxingMasterRoot, "tab_normal", onTabJournal, primary: false, fontSize: 25f);

            // 4. 左卡：本命五行参悟盘 · 阴阳攻守拨片
            var leftHdrR = WuxingLayoutRect("leftSectionTitle", 180f, 276f, 430f, 42f);
            QdaoMaster1to1.CreateStyledText(frame, "LeftSectionTitle",
                UiText.Get(UiTextIds.GAME_WUXING_LEFT_CARD_TITLE),
                leftHdrR.x, leftHdrR.y, leftHdrR.width, leftHdrR.height,
                24f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);

            uint freeBelowLv = season?.WuxingFreeBelowLevel > 0u ? season.WuxingFreeBelowLevel : WuxingExpansionModels.UnlockFreeBelowLevel;
            var leftRuleR = WuxingLayoutRect("leftSectionRule", 612f, 280f, 316f, 36f);
            QdaoMaster1to1.CreateStyledText(frame, "LeftSectionRule",
                UiText.Format(UiTextIds.GAME_WUXING_LEFT_CARD_RULE_FMT, freeBelowLv),
                leftRuleR.x, leftRuleR.y, leftRuleR.width, leftRuleR.height,
                16f, season != null && season.IsNewbieWuxingFree ? CoreLoopUiArt.DeepJade : CoreLoopUiArt.Muted,
                QdaoUiTypographyRole.Body, TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 11f);

            var pedBaseR = WuxingLayoutRect("elemPedestal0", 165f, 352f, 155f, 158f);
            var bdgBaseR = WuxingLayoutRect("elemActiveBadge0", 173f, 319f, 139f, 41f);
            var pedSprite = QdaoMaster1to1.LoadOptionalSprite(WuxingMasterRoot, "elem_pedestal_active");
            var bdgSprite = QdaoMaster1to1.LoadOptionalSprite(WuxingMasterRoot, "badge_elem_active");
            var ingotSprite = QdaoMaster1to1.LoadOptionalSprite(WuxingMasterRoot, "icon_silver_ingot_lock");

            for (uint elem = WuxingExpansionModels.ElementMetal; elem <= WuxingExpansionModels.ElementEarth; ++elem)
            {
                int idx = (int)(elem - 1u);
                uint capturedElem = elem;
                bool isCurrent = elem == playerElem;
                bool isUnlocked = isCurrent
                    || (season != null && (season.IsNewbieWuxingFree || season.IsWuxingElementUnlocked(elem)))
                    || unlockCostGold == 0ul;

                float defaultMx = 176f + idx * 151f;
                var medalR = WuxingLayoutRect("elemMedal" + idx, defaultMx, 354f, 132f, 132f);
                var pillR = WuxingLayoutRect("elemPill" + idx, defaultMx - 2f, 473f, 138f, 38f);

                if (isCurrent)
                {
                    if (pedSprite != null)
                    {
                        float pedX = medalR.x + (medalR.width - pedBaseR.width) * 0.5f;
                        var pedImg = QdaoUguiFactory.CreateImage("ElemPedestalActive", frame,
                            pedX, pedBaseR.y, pedBaseR.width, pedBaseR.height, pedSprite, false);
                        pedImg.type = Image.Type.Simple;
                        pedImg.color = Color.white;
                    }
                    if (bdgSprite != null)
                    {
                        float bdgX = medalR.x + (medalR.width - bdgBaseR.width) * 0.5f;
                        var bdgImg = QdaoUguiFactory.CreateImage("ElemBadgeActive", frame,
                            bdgX, bdgBaseR.y, bdgBaseR.width, bdgBaseR.height, bdgSprite, false);
                        bdgImg.type = Image.Type.Simple;
                        bdgImg.color = Color.white;
                        QdaoMaster1to1.CreateStyledText(frame, "ElemBadgeActiveText",
                            UiText.Get(UiTextIds.GAME_WUXING_BADGE_CURRENT),
                            bdgX + 34f, bdgBaseR.y, bdgBaseR.width - 42f, bdgBaseR.height,
                            18f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Primary,
                            TextAlignmentOptions.Center, autoSize: true, minFontSize: 11f);
                    }
                }

                var medalSprite = QdaoMaster1to1.LoadOptionalSprite(WuxingMasterRoot, "elem_medal_" + elem)
                    ?? WuxingExpansionsUiArt.LoadElementIcon(elem);
                var medalBtn = QdaoUguiFactory.CreateArtButton("WuxingElemBtn_" + elem, frame,
                    medalR.x, medalR.y, medalR.width, medalR.height, medalSprite, out var medalImg);
                medalImg.type = Image.Type.Simple;
                medalImg.preserveAspect = true;
                medalImg.color = Color.white;
                medalBtn.interactable = !busy && !isCurrent;
                medalBtn.onClick.AddListener(() => season?.ConfigureWuxingAffinity(capturedElem, activeStance));

                if (!isCurrent)
                {
                    if (!isUnlocked && ingotSprite != null)
                    {
                        var ingotImg = QdaoUguiFactory.CreateImage("ElemLockIngot_" + elem, frame,
                            medalR.x + 66f, medalR.y + 89f, 60f, 34f, ingotSprite, false);
                        ingotImg.type = Image.Type.Simple;
                        ingotImg.color = Color.white;
                    }

                    string pillLabel = isUnlocked
                        ? UiText.Get(UiTextIds.GAME_WUXING_PILL_UNLOCKED_FREE)
                        : UiText.Format(UiTextIds.GAME_WUXING_PILL_UNLOCK_COST_FMT, unlockCostGold);
                    QdaoMaster1to1.CreateMasterButton(frame, "WuxingElemPill_" + elem, pillLabel,
                        pillR.x, pillR.y, pillR.width, pillR.height, WuxingMasterRoot, "pill_elem_status",
                        () => season?.ConfigureWuxingAffinity(capturedElem, activeStance),
                        primary: false, fontSize: 16f, enabled: !busy);
                }
            }

            // 5. 太极阴阳攻守拨片（左翼阳势 + 右翼阴势 + 居中太极圆盘，三处均可点击切换）
            var leftWingR = WuxingLayoutRect("dialLeftWing", 158f, 536f, 322f, 120f);
            var rightWingR = WuxingLayoutRect("dialRightWing", 608f, 538f, 306f, 118f);
            var centerDiscR = WuxingLayoutRect("dialCenterDisc", 460f, 524f, 168f, 146f);
            var leftTitleR = WuxingLayoutRect("dialLeftTitle", 266f, 556f, 184f, 38f);
            var leftPillR = WuxingLayoutRect("dialLeftPill", 284f, 597f, 138f, 36f);
            var rightTitleR = WuxingLayoutRect("dialRightTitle", 712f, 556f, 184f, 38f);
            var rightPillR = WuxingLayoutRect("dialRightPill", 722f, 597f, 142f, 36f);

            var leftWingSp = QdaoMaster1to1.LoadOptionalSprite(WuxingMasterRoot, isYang ? "dial_wing_left_active" : "dial_wing_left_normal");
            var yangBtn = QdaoUguiFactory.CreateArtButton("WuxingDialYangBtn", frame,
                leftWingR.x, leftWingR.y, leftWingR.width, leftWingR.height, leftWingSp, out var yangImg);
            yangImg.type = Image.Type.Simple;
            yangImg.color = Color.white;
            yangBtn.interactable = !busy && !isYang;
            yangBtn.onClick.AddListener(() => season?.ConfigureWuxingAffinity(playerElem, WuxingExpansionModels.StanceYang));

            var rightWingSp = QdaoMaster1to1.LoadOptionalSprite(WuxingMasterRoot, !isYang ? "dial_wing_right_active" : "dial_wing_right_normal");
            var yinBtn = QdaoUguiFactory.CreateArtButton("WuxingDialYinBtn", frame,
                rightWingR.x, rightWingR.y, rightWingR.width, rightWingR.height, rightWingSp, out var yinImg);
            yinImg.type = Image.Type.Simple;
            yinImg.color = Color.white;
            yinBtn.interactable = !busy && isYang;
            yinBtn.onClick.AddListener(() => season?.ConfigureWuxingAffinity(playerElem, WuxingExpansionModels.StanceYin));

            QdaoMaster1to1.CreateStyledText(frame, "DialYangTitle",
                UiText.Get(UiTextIds.GAME_WUXING_STANCE_YANG_LABEL),
                leftTitleR.x, leftTitleR.y, leftTitleR.width, leftTitleR.height,
                24f, isYang ? QdaoUguiTheme.GuildTabCream : QdaoUguiTheme.GuildRichInk,
                isYang ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f).raycastTarget = false;

            QdaoMaster1to1.CreateStyledText(frame, "DialYangPillText",
                UiText.Get(isYang ? UiTextIds.GAME_WUXING_DIAL_PILL_ACTIVE : UiTextIds.GAME_WUXING_DIAL_PILL_FREE),
                leftPillR.x, leftPillR.y, leftPillR.width, leftPillR.height,
                17f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 11f).raycastTarget = false;

            QdaoMaster1to1.CreateStyledText(frame, "DialYinTitle",
                UiText.Get(UiTextIds.GAME_WUXING_STANCE_YIN_LABEL),
                rightTitleR.x, rightTitleR.y, rightTitleR.width, rightTitleR.height,
                24f, !isYang ? QdaoUguiTheme.GuildTabCream : QdaoUguiTheme.GuildRichInk,
                !isYang ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f).raycastTarget = false;

            QdaoMaster1to1.CreateStyledText(frame, "DialYinPillText",
                UiText.Get(!isYang ? UiTextIds.GAME_WUXING_DIAL_PILL_ACTIVE : UiTextIds.GAME_WUXING_DIAL_PILL_FREE),
                rightPillR.x, rightPillR.y, rightPillR.width, rightPillR.height,
                17f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 11f).raycastTarget = false;

            var discSp = QdaoMaster1to1.LoadOptionalSprite(WuxingMasterRoot, "dial_taiji_center");
            var discBtn = QdaoUguiFactory.CreateArtButton("WuxingDialCenterDisc", frame,
                centerDiscR.x, centerDiscR.y, centerDiscR.width, centerDiscR.height, discSp, out var discImg);
            discImg.type = Image.Type.Simple;
            discImg.color = Color.white;
            discBtn.interactable = !busy;
            uint toggledStance = isYang ? WuxingExpansionModels.StanceYin : WuxingExpansionModels.StanceYang;
            discBtn.onClick.AddListener(() => season?.ConfigureWuxingAffinity(playerElem, toggledStance));

            // 6. 下方十态详情与生克双环/人宠相生三胶囊
            var line1R = WuxingLayoutRect("stanceLine1", 174f, 682f, 734f, 34f);
            QdaoMaster1to1.CreateStyledText(frame, "ActiveStanceEffect",
                UiText.Format(UiTextIds.GAME_WUXING_STANCE_ACTIVE_LINE_FMT,
                    WuxingExpansionModels.StanceFullName(playerElem, activeStance),
                    WuxingExpansionModels.StanceDescription(playerElem, activeStance)),
                line1R.x, line1R.y, line1R.width, line1R.height,
                20f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 13f);

            var line2R = WuxingLayoutRect("stanceLine2", 174f, 718f, 734f, 32f);
            QdaoMaster1to1.CreateStyledText(frame, "AlternateStancePreview",
                UiText.Format(UiTextIds.GAME_WUXING_STANCE_PREVIEW_LINE_FMT,
                    WuxingExpansionModels.StanceShortLabel(toggledStance),
                    WuxingExpansionModels.StanceFullName(playerElem, toggledStance),
                    WuxingExpansionModels.StanceDescription(playerElem, toggledStance)),
                line2R.x, line2R.y, line2R.width, line2R.height,
                18f, CoreLoopUiArt.Muted, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 12f);

            var synChipSp = QdaoMaster1to1.LoadOptionalSprite(WuxingMasterRoot, "pill_synergy_chip");
            string[] chipTexts =
            {
                UiText.Format(UiTextIds.GAME_WUXING_CHIP_COUNTER_FMT,
                    WuxingExpansionModels.ElementName(WuxingExpansionModels.CounterTargetOf(playerElem))),
                UiText.Format(UiTextIds.GAME_WUXING_CHIP_DRAIN_FMT,
                    WuxingExpansionModels.ElementName(WuxingExpansionModels.DrainedAttackerOf(playerElem))),
                UiText.Format(UiTextIds.GAME_WUXING_CHIP_PET_SYNERGY_FMT,
                    WuxingExpansionModels.ElementName(WuxingExpansionModels.DrainedAttackerOf(playerElem)),
                    WuxingExpansionModels.ElementName(WuxingExpansionModels.GeneratedTargetOf(playerElem))),
            };
            Rect[] chipRects =
            {
                WuxingLayoutRect("synergyChip0", 164f, 758f, 216f, 42f),
                WuxingLayoutRect("synergyChip1", 386f, 758f, 203f, 42f),
                WuxingLayoutRect("synergyChip2", 596f, 758f, 320f, 42f),
            };
            for (int i = 0; i < 3; ++i)
            {
                var cr = chipRects[i];
                var cImg = QdaoUguiFactory.CreateImage("SynergyChipBg_" + i, frame, cr.x, cr.y, cr.width, cr.height, synChipSp, false);
                cImg.type = synChipSp != null && synChipSp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                cImg.color = Color.white;
                QdaoMaster1to1.CreateStyledText(frame, "SynergyChipText_" + i, chipTexts[i],
                    cr.x + 10f, cr.y + 2f, cr.width - 20f, cr.height - 4f,
                    15f, (i == 2 && synergyReady) ? CoreLoopUiArt.DeepJade : QdaoUguiTheme.GuildRichInk,
                    QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, autoSize: true, minFontSize: 10.5f);
            }

            // 7. 右卡：五行八卦阵盘 · 全员免费（点击上方八卦罗盘或已启用阵法均可卸下阵法）
            var rightHdrR = WuxingLayoutRect("rightSectionTitle", 1004f, 276f, 390f, 42f);
            QdaoMaster1to1.CreateStyledText(frame, "RightSectionTitle",
                UiText.Get(UiTextIds.GAME_WUXING_RIGHT_CARD_TITLE),
                rightHdrR.x, rightHdrR.y, rightHdrR.width, rightHdrR.height,
                24f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);

            var compassR = WuxingLayoutRect("compassHit", 1138f, 328f, 246f, 122f);
            var compassBtn = QdaoUguiFactory.CreateHitButton("UnequipFormationCompassHit", frame,
                compassR.x, compassR.y, compassR.width, compassR.height);
            compassBtn.interactable = !busy && equipped != 0u;
            compassBtn.onClick.AddListener(() => season?.EquipFormation(0u));

            var rowSelSp = QdaoMaster1to1.LoadOptionalSprite(WuxingMasterRoot, "formation_row_selected");
            var rowNrmSp = QdaoMaster1to1.LoadOptionalSprite(WuxingMasterRoot, "formation_row_normal");
            var formations = WuxingExpansionModels.Formations;
            for (int i = 0; i < formations.Length && i < 5; ++i)
            {
                var def = formations[i];
                bool isEquipped = equipped == def.Id;
                var rr = WuxingLayoutRect("formRow" + i, 963f, 452f + i * 70f, 593f, isEquipped ? 72f : 68f);

                var rowSp = isEquipped ? rowSelSp : rowNrmSp;
                var rowImg = QdaoUguiFactory.CreateImage("FormationRow" + def.Id, frame, rr.x, rr.y, rr.width, rr.height, rowSp, false);
                rowImg.type = rowSp != null && rowSp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                rowImg.color = Color.white;

                var fIconSp = QdaoMaster1to1.LoadOptionalSprite(WuxingMasterRoot, "formation_icon_" + def.Id)
                    ?? WuxingExpansionsUiArt.LoadFormationIcon(def.Id)
                    ?? WuxingExpansionsUiArt.LoadElementIcon(def.Element);
                if (fIconSp != null)
                {
                    var icImg = QdaoUguiFactory.CreateImage("FormIcon" + def.Id, frame,
                        rr.x + 19f, rr.y + (rr.height - 62f) * 0.5f, 62f, 62f, fIconSp, false);
                    icImg.type = Image.Type.Simple;
                    icImg.color = Color.white;
                }

                QdaoMaster1to1.CreateStyledText(frame, "FormName" + def.Id, def.Name,
                    rr.x + 88f, rr.y + 4f, 100f, rr.height - 8f,
                    22f, isEquipped ? CoreLoopUiArt.DeepJade : QdaoUguiTheme.GuildRichInk,
                    QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 14f);

                QdaoMaster1to1.CreateStyledText(frame, "FormBonus" + def.Id, def.BonusSummary,
                    rr.x + 190f, rr.y + 4f, 290f, rr.height - 8f,
                    16f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.MidlineLeft, wrap: true, autoSize: true, minFontSize: 11f);

                uint capturedId = def.Id;
                uint targetFormationId = isEquipped ? 0u : capturedId;
                QdaoMaster1to1.CreateMasterButton(frame, "EquipFormBtn" + def.Id,
                    isEquipped ? UiText.Get(UiTextIds.UI_CORELOOP_0301) : UiText.Get(UiTextIds.UI_CORELOOP_0304),
                    rr.x + 488f, rr.y + (rr.height - 42f) * 0.5f, 92f, 42f,
                    WuxingMasterRoot, isEquipped ? "badge_form_equipped" : "btn_form_switch",
                    () => season?.EquipFormation(targetFormationId),
                    primary: isEquipped, fontSize: 18f, enabled: !busy);
            }

            // 8. 底部淡墨山水流派绑定状态条 + 右侧「保存至当前流派」/「战前快捷切态」双按钮
            var footerR = WuxingLayoutRect("footerBannerText", 250f, 842f, 722f, 48f);
            bool hasErr = season != null && season.StatusIsError && !string.IsNullOrWhiteSpace(season.Status);
            string loadoutLabel = !string.IsNullOrWhiteSpace(loadoutLabelOverride)
                ? loadoutLabelOverride
                : ResolveActiveLoadoutDisplayName(game);
            string footerText = hasErr
                ? season.Status
                : UiText.Format(UiTextIds.GAME_WUXING_FOOTER_BOUND_FMT,
                    loadoutLabel,
                    WuxingExpansionModels.StanceFullName(playerElem, activeStance),
                    WuxingExpansionModels.FormationName(equipped));
            QdaoMaster1to1.CreateStyledText(frame, "FooterBoundStatus", footerText,
                footerR.x, footerR.y, footerR.width, footerR.height,
                21f, hasErr ? CoreLoopUiArt.Warning : QdaoUguiTheme.GuildRichInk,
                QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 13f);

            var saveR = WuxingLayoutRect("btnSaveLoadout", 1002f, 833f, 240f, 65f);
            QdaoMaster1to1.CreateMasterButton(frame, "SaveToCurrentLoadoutBtn",
                UiText.Get(UiTextIds.GAME_WUXING_BTN_SAVE_LOADOUT),
                saveR.x, saveR.y, saveR.width, saveR.height,
                WuxingMasterRoot, "btn_bottom_secondary",
                () => SaveWuxingToActiveLoadout(game, playerElem, activeStance, equipped),
                primary: false, fontSize: 22f, enabled: !busy);

            var quickR = WuxingLayoutRect("btnQuickSwitch", 1247f, 829f, 311f, 69f);
            QdaoMaster1to1.CreateMasterButton(frame, "QuickCycleStanceBtn",
                UiText.Get(UiTextIds.GAME_WUXING_BTN_QUICK_SWITCH),
                quickR.x, quickR.y, quickR.width, quickR.height,
                WuxingMasterRoot, "btn_bottom_primary",
                () =>
                {
                    if (season == null || busy) return;
                    bool newbieFree = season.IsNewbieWuxingFree || season.UnlockedWuxingMask == WuxingExpansionModels.AllElementsMask;
                    var next = EquipLoadoutModel.CycleQuickDialAffinity(season.UnlockedWuxingMask, newbieFree, playerElem, activeStance);
                    season.ConfigureWuxingAffinity(next.element, next.stance);
                },
                primary: true, fontSize: 24f, enabled: !busy);

            return frame;
        }

        private static uint ResolveActivePetTableId(GameClient game)
        {
            var petList = game?.Pets?.Pets;
            if (petList == null || petList.ActivePetId == 0ul) return 0u;
            for (int i = 0; i < petList.Pets.Count; ++i)
            {
                if (petList.Pets[i].PetId == petList.ActivePetId)
                    return petList.Pets[i].PetTableId;
            }
            return 0u;
        }

        private static bool TryResolveTotalSilver(GameClient game, ulong? silverOverride, out ulong totalSilver)
        {
            if (silverOverride.HasValue)
            {
                totalSilver = silverOverride.Value;
                return true;
            }
            var values = game?.Features?.CharacterBag?.Currency?.Values;
            if (values == null)
            {
                totalSilver = 0ul;
                return false;
            }
            ulong gold = values.Count > PlayerFeaturesClient.GoldCurrencyIndex ? values[PlayerFeaturesClient.GoldCurrencyIndex] : 0ul;
            ulong bind = values.Count > PlayerFeaturesClient.BindGoldCurrencyIndex ? values[PlayerFeaturesClient.BindGoldCurrencyIndex] : 0ul;
            totalSilver = ulong.MaxValue - gold < bind ? ulong.MaxValue : gold + bind;
            return true;
        }

        private static int CountUnlockedWuxingElements(SeasonClient season, uint activeElement)
        {
            if (season != null && season.IsNewbieWuxingFree) return 5;
            int count = 0;
            for (uint e = WuxingExpansionModels.ElementMetal; e <= WuxingExpansionModels.ElementEarth; ++e)
            {
                if (e == activeElement || (season != null && season.IsWuxingElementUnlocked(e)))
                    ++count;
            }
            return Mathf.Clamp(count, 1, 5);
        }

        private static string ResolveActiveLoadoutDisplayName(GameClient game)
        {
            var snap = game?.Features?.EquipLoadouts;
            if (snap != null && snap.Schemes != null)
            {
                uint activeId = snap.ActiveSchemeId >= 1u ? snap.ActiveSchemeId : 1u;
                for (int i = 0; i < snap.Schemes.Count; ++i)
                {
                    var s = snap.Schemes[i];
                    if (s != null && s.SchemeId == activeId)
                        return EquipLoadoutModel.SchemeDisplayName(s);
                }
            }
            return EquipLoadoutModel.DefaultSchemeName(1u);
        }

        private static void SaveWuxingToActiveLoadout(GameClient game, uint wuxingElem, uint yinYangStance, uint formationId)
        {
            var features = game?.Features;
            var snap = features?.EquipLoadouts;
            if (features == null || snap == null || snap.Schemes == null || snap.Schemes.Count == 0)
            {
                features?.RequestEquipLoadouts();
                GameplayUiRoot.Instance?.OpenEquipment();
                return;
            }
            uint activeId = snap.ActiveSchemeId >= 1u ? snap.ActiveSchemeId : 1u;
            EquipLoadoutSchemeInfo scheme = null;
            for (int i = 0; i < snap.Schemes.Count; ++i)
            {
                if (snap.Schemes[i] != null && snap.Schemes[i].SchemeId == activeId)
                {
                    scheme = snap.Schemes[i];
                    break;
                }
            }
            if (scheme == null || !scheme.Unlocked)
            {
                GameplayUiRoot.Instance?.OpenEquipment();
                return;
            }
            features.SaveEquipLoadout(
                scheme.SchemeId,
                EquipLoadoutModel.SchemeDisplayName(scheme),
                scheme.RoleTag,
                captureCurrentEquipped: true,
                explicitSlots: null,
                linkedSkillSchemeId: scheme.LinkedSkillSchemeId,
                linkedAttributeSchemeId: scheme.LinkedAttributeSchemeId,
                linkedPetId: scheme.LinkedPetId,
                linkedFormationId: formationId,
                linkedWuxingElement: wuxingElem,
                linkedYinyangStance: yinYangStance);
            CoreGameplayUiRoot.Instance?.ShowToast(UiText.Format(
                UiTextIds.GAME_WUXING_TOAST_SAVED_LOADOUT_FMT,
                WuxingExpansionModels.StanceFullName(wuxingElem, yinYangStance),
                WuxingExpansionModels.FormationName(formationId)));
        }

        private void DrawWuxingFormationsView(SeasonClient season)
        {
            uint equipped = season?.EquippedFormationId ?? 0u;
            bool busy = season == null || season.ActionPending;

            uint myClassId = _game != null ? _game.ResolveRoleClassId(_game.PlayerId) : 0u;
            uint activePetTableId = 0u;
            var petList = _game?.Pets?.Pets;
            if (petList != null && petList.ActivePetId != 0ul)
            {
                for (int i = 0; i < petList.Pets.Count; ++i)
                {
                    if (petList.Pets[i].PetId == petList.ActivePetId)
                    {
                        activePetTableId = petList.Pets[i].PetTableId;
                        break;
                    }
                }
            }
            uint playerElem = season != null && WuxingExpansionModels.IsValidElement(season.WuxingElement)
                ? season.WuxingElement
                : WuxingExpansionModels.DefaultElementOfClass(myClassId);
            if (!WuxingExpansionModels.IsValidElement(playerElem))
                playerElem = WuxingExpansionModels.ElementMetal;
            uint activeStance = season != null ? WuxingExpansionModels.NormalizeStance(season.YinYangStance) : WuxingExpansionModels.StanceYang;
            uint petElem = WuxingExpansionModels.ElementOfPet(activePetTableId);
            bool synergyReady = WuxingExpansionModels.AreElementsMutuallyGenerating(playerElem, petElem);

            // 顶部：本命五行五灵盘 + 阴阳攻守拨片（5 行 × 2 态 = 10 态）+ 生克双环与人宠相生实时预览
            CoreLoopUiArt.Card(transform, "WuxingAffinityDialCard", 295f, 304f, 1970f, 184f, selected: synergyReady);
            CoreLoopUiArt.Text("AffinityTitle", transform, 316f, 310f, 760f, 34f,
                UiText.Get(UiTextIds.GAME_WUXING_AFFINITY_SECTION_TITLE), 23f, CoreLoopUiArt.DeepJade, true);
            string ruleText = season != null && season.IsNewbieWuxingFree
                ? UiText.Format(UiTextIds.GAME_WUXING_UNLOCK_FREE_NEWBIE_FMT, season.WuxingFreeBelowLevel)
                : UiText.Get(UiTextIds.GAME_WUXING_AFFINITY_SECTION_SUBTITLE);
            CoreLoopUiArt.Text("AffinityRuleHint", transform, 1082f, 312f, 896f, 32f,
                ruleText, 17f, season != null && season.IsNewbieWuxingFree ? CoreLoopUiArt.DeepJade : CoreLoopUiArt.Muted, false, false, TextAlignmentOptions.MidlineRight);
            CoreLoopUiArt.Button("UnequipFormation", transform, 1994f, 309f, 248f, 40f,
                equipped == 0u ? UiText.Get(UiTextIds.UI_CORELOOP_0299) : UiText.Get(UiTextIds.UI_CORELOOP_0300),
                () => season?.EquipFormation(0u), !busy && equipped != 0u, false, 18f);

            ulong unlockCostGold = season?.WuxingUnlockCostGold ?? WuxingExpansionModels.UnlockCostGold;
            for (uint elem = WuxingExpansionModels.ElementMetal; elem <= WuxingExpansionModels.ElementEarth; ++elem)
            {
                uint capturedElem = elem;
                bool isCurrent = elem == playerElem;
                bool isUnlocked = isCurrent || (season != null && season.IsWuxingElementUnlocked(elem));
                string elemName = WuxingExpansionModels.ElementName(elem);
                string btnLabel = isCurrent
                    ? UiText.Format(UiTextIds.GAME_WUXING_ACTIVE_BTN_FMT, elemName)
                    : (isUnlocked || unlockCostGold == 0ul
                        ? UiText.Format(UiTextIds.GAME_WUXING_SWITCH_FREE_BTN_FMT, elemName)
                        : UiText.Format(UiTextIds.GAME_WUXING_UNLOCK_COST_BTN_FMT, elemName, unlockCostGold));
                float ex = 315f + (elem - 1u) * 254f;
                CoreLoopUiArt.Button("WuxingElemBtn_" + elem, transform, ex, 352f, 244f, 50f,
                    btnLabel, () => season?.ConfigureWuxingAffinity(capturedElem, activeStance),
                    !busy && !isCurrent, isCurrent, 18f);
            }

            bool isYang = activeStance == WuxingExpansionModels.StanceYang;
            CoreLoopUiArt.Button("WuxingDialYangBtn", transform, 1602f, 352f, 314f, 50f,
                UiText.Get(UiTextIds.GAME_WUXING_STANCE_YANG_LABEL),
                () => season?.ConfigureWuxingAffinity(playerElem, WuxingExpansionModels.StanceYang),
                !busy && !isYang, isYang, 19f);
            CoreLoopUiArt.Button("WuxingDialYinBtn", transform, 1928f, 352f, 314f, 50f,
                UiText.Get(UiTextIds.GAME_WUXING_STANCE_YIN_LABEL),
                () => season?.ConfigureWuxingAffinity(playerElem, WuxingExpansionModels.StanceYin),
                !busy && isYang, !isYang, 19f);

            var pElemIcon = WuxingExpansionsUiArt.LoadElementIcon(playerElem);
            var petElemIcon = WuxingExpansionsUiArt.LoadElementIcon(petElem);
            if (pElemIcon != null)
                SeasonV1UiArt.CreateFixedIcon(transform, "PlayerElemIcon", 316f, 418f, 48f, 48f, pElemIcon, Color.clear);
            if (petElemIcon != null)
                SeasonV1UiArt.CreateFixedIcon(transform, "PetElemIcon", 370f, 418f, 48f, 48f, petElemIcon, Color.clear);
            float synTextX = (pElemIcon != null || petElemIcon != null) ? 430f : 326f;
            string stanceEffectLine = UiText.Format(
                UiTextIds.COMMON_NAME_NOTE_FMT,
                WuxingExpansionModels.StanceFullName(playerElem, activeStance),
                WuxingExpansionModels.StanceDescription(playerElem, activeStance));
            CoreLoopUiArt.Text("ActiveStanceEffect", transform, synTextX, 410f, 1810f, 34f,
                stanceEffectLine, 21f, CoreLoopUiArt.DeepJade, true);
            string cycleAndSynergyLine = WuxingExpansionModels.FormatDualCycleSummary(playerElem)
                + "  |  " + WuxingExpansionModels.DescribeSynergy(myClassId, activePetTableId, playerElem);
            CoreLoopUiArt.Text("SynergyTitle", transform, synTextX, 446f, 1810f, 32f,
                cycleAndSynergyLine, 18f, synergyReady ? CoreLoopUiArt.DeepJade : CoreLoopUiArt.Ink, false);

            // 左侧：1:1 八卦五行阵盘（formation_compass_bg.png），5 枚阵法徽章精准落入外环五槽
            CoreLoopUiArt.Card(transform, "FormationCompassCard", 295f, 498f, 530f, 432f);
            const float compassSize = 396f;
            const float compassX = 362f;
            const float compassY = 504f;
            var compassBg = WuxingExpansionsUiArt.LoadFormationCompassBg();
            if (compassBg != null)
                SeasonV1UiArt.CreateFixedIcon(transform, "FormationCompassBg", compassX, compassY, compassSize, compassSize, compassBg, Color.white);

            // 中心安全区显示当前阵法名与阵法相克说明
            CoreLoopUiArt.Text("CompassCenterName", transform, compassX + 122f, compassY + 162f, 152f, 34f,
                WuxingExpansionModels.FormationName(equipped), 20f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.Center);
            CoreLoopUiArt.Text("CompassCenterSub", transform, compassX + 122f, compassY + 198f, 152f, 40f,
                equipped > 0u ? UiText.Get(UiTextIds.UI_CORELOOP_0301) : UiText.Get(UiTextIds.UI_CORELOOP_0302), 15f, CoreLoopUiArt.Muted, false, true, TextAlignmentOptions.Center);
            CoreLoopUiArt.Text("FormationCounterRule", transform, 310f, 898f, 500f, 26f,
                UiText.Get(UiTextIds.UI_CORELOOP_0298), 15f, CoreLoopUiArt.Muted, false, false, TextAlignmentOptions.Center);

            var formations = WuxingExpansionModels.Formations;
            // 五槽中心比例（顺时针：顶/右上/右下/左下/左上，精确对齐重绘 512×512 formation_compass_bg.png 五圆槽质心）
            Vector2[] socketNorm =
            {
                new Vector2(0.500f, 0.168f),
                new Vector2(0.796f, 0.378f),
                new Vector2(0.689f, 0.707f),
                new Vector2(0.304f, 0.707f),
                new Vector2(0.199f, 0.378f),
            };
            for (int i = 0; i < formations.Length && i < socketNorm.Length; ++i)
            {
                var def = formations[i];
                bool isEquipped = equipped == def.Id;
                float badgeSize = isEquipped ? 64f : 56f;
                float bx = compassX + socketNorm[i].x * compassSize - badgeSize * 0.5f;
                float by = compassY + socketNorm[i].y * compassSize - badgeSize * 0.5f;
                var socketIcon = WuxingExpansionsUiArt.LoadFormationIcon(def.Id) ?? WuxingExpansionsUiArt.LoadElementIcon(def.Element);
                if (socketIcon != null)
                    SeasonV1UiArt.CreateFixedIcon(transform, "CompassBadge" + def.Id, bx, by, badgeSize, badgeSize, socketIcon, Color.clear);
                uint capturedSocketId = def.Id;
                var hitBtn = QdaoUguiFactory.CreateRect("CompassHit" + def.Id, transform, bx, by, badgeSize, badgeSize);
                var hitImg = hitBtn.gameObject.AddComponent<UnityEngine.UI.Image>();
                hitImg.color = isEquipped ? new Color(1f, 0.88f, 0.42f, 0.16f) : new Color(0f, 0f, 0f, 0f);
                hitImg.raycastTarget = true;
                var btn = hitBtn.gameObject.AddComponent<UnityEngine.UI.Button>();
                btn.interactable = !busy && !isEquipped;
                btn.onClick.AddListener(() => season?.EquipFormation(capturedSocketId));
            }

            // 右侧：5 套免费道家阵法详情与切换列表
            for (int i = 0; i < formations.Length; ++i)
            {
                var def = formations[i];
                float fy = 498f + i * 87f;
                bool isEquipped = equipped == def.Id;
                CoreLoopUiArt.Card(transform, "FormationRow" + def.Id, 842f, fy, 1423f, 80f, selected: isEquipped);

                var formIcon = WuxingExpansionsUiArt.LoadFormationIcon(def.Id) ?? WuxingExpansionsUiArt.LoadElementIcon(def.Element);
                if (formIcon != null)
                    SeasonV1UiArt.CreateFixedIcon(transform, "FormIcon" + def.Id, 862f, fy + 12f, 56f, 56f, formIcon, Color.clear);

                var elemIcon = WuxingExpansionsUiArt.LoadElementIcon(def.Element);
                if (elemIcon != null)
                    SeasonV1UiArt.CreateFixedIcon(transform, "FormElemIcon" + def.Id, 926f, fy + 21f, 38f, 38f, elemIcon, Color.clear);

                CoreLoopUiArt.Text("FormName" + def.Id, transform, 976f, fy + 8f, 200f, 34f,
                    def.Name, 24f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.MidlineLeft);
                CoreLoopUiArt.Text("FormElemText" + def.Id, transform, 976f, fy + 44f, 200f, 26f,
                    UiText.Format(UiTextIds.UI_CORELOOP_0303,WuxingExpansionModels.ElementName(def.Element)), 16f, CoreLoopUiArt.Muted, false, false, TextAlignmentOptions.MidlineLeft);
                CoreLoopUiArt.Text("FormBonus" + def.Id, transform, 1188f, fy + 10f, 800f, 60f,
                    def.BonusSummary, 19f, CoreLoopUiArt.Ink, false, true, TextAlignmentOptions.MidlineLeft);

                uint capturedId = def.Id;
                CoreLoopUiArt.Button("EquipFormBtn" + def.Id, transform, 2006f, fy + 14f, 236f, 52f,
                    isEquipped ? UiText.Get(UiTextIds.UI_CORELOOP_0301) : UiText.Get(UiTextIds.UI_CORELOOP_0304),
                    () => season?.EquipFormation(capturedId), !busy && !isEquipped, !isEquipped, 20f);
            }

            if (season != null && !string.IsNullOrEmpty(season.Status))
                CoreLoopUiArt.Text("FormationStatus", transform, 300f, 940f, 1960f, 34f,
                    season.Status, 21f, season.StatusIsError ? CoreLoopUiArt.Warning : CoreLoopUiArt.Jade);
        }
    }
}
