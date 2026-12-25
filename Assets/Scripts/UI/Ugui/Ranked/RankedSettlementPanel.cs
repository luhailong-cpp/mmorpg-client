using System;
using System.Collections.Generic;
using Match;
using MmorpgClient.Game.Ranked;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Ranked.RankedArtCatalog;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Ranked
{
    using Transform = UnityEngine.Transform;
    /// <summary>
    /// 论剑单局个人结算面板（1920x1080 坐标系）：
    /// - 严格分离两条权威来源：match RPC 451（积分/段位/有效场次/展示权益）与 scene 终局/补查（日常材料自选额度）；
    /// - 积分未确认（PENDING）期间绝不展示本地推测分值或段位，明确显示「积分待确认」并提供刷新重试；
    /// - 作废局（VOID）不展示分值变化，不计季场次，无道具/材料变动；
    /// - 材料额度卡明确提示「已入材料账，前往领取后入包」，日额度满时展示「+0 · 赛季照记」；
    /// - 底部「返回」与「同规模再排」严格按 GEMINI_HANDOFF.md 坐标摆位。
    /// </summary>
    public sealed class RankedSettlementPanel
    {
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public RectTransform Root => _root;

        public event Action BackRequested;
        public event Action<uint> RequeueSameSizeRequested;
        public event Action RefreshRatingRequested;
        public event Action OpenMaterialClaimRequested;
        public event Action<uint> OpenTrialJournalRequested;
        public event Action<ulong, ulong, string> RematchRequested;
        public event Action<ulong> WatchReplayRequested;
        public event Action<ulong> ShareReportRequested;

        private readonly RectTransform _root;
        private readonly TMP_Text _outcomeTitle, _metaLine, _confirmBadge;
        private readonly Image _surrenderBadgePlate;
        private readonly TMP_Text _surrenderBadgeText;
        private readonly Image _tierBadge;
        private readonly TMP_Text _ratingMainText, _tierTransitionText;
        private readonly Button _refreshRatingBtn;
        // 论剑 V4 战后复盘高光卡（右侧对称槽 [1446, 292, 324, 250]）与破势终结印章（左侧对称槽 [150, 292, 324, 68]）
        private readonly RectTransform _highlightCard;
        private readonly Image _highlightIcon;
        private readonly TMP_Text _highlightTitle, _highlightStatsText;
        private readonly Image _streakBreakPlate;
        private readonly TMP_Text _streakBreakText;
        private readonly Image _revengeStampPlate;
        private readonly TMP_Text _revengeStampText;
        private readonly Image _underdogStampPlate;
        private readonly TMP_Text _underdogStampText;
        private readonly Button _watchReplayBtn, _shareReportBtn;

        // 底部三卡（panel-paper：150 / 705 / 1260, y=570, 510x259）
        private readonly TMP_Text _card1Main, _card1Sub;
        private readonly TMP_Text _card2Main, _card2Sub;
        private readonly TMP_Text _card3Main, _card3Sub;
        private readonly RectTransform[] _legacyRewardCards = new RectTransform[3];
        private readonly Button _claimMaterialBtn;

        private readonly Button _backBtn, _requeueBtn, _rematchBtn, _trialJournalBtn;
        private readonly TMP_Text _requeueLabel, _rematchLabel, _trialJournalLabel;

        private uint _lastTeamSize = RankedFormatting.DefaultTeamSize;
        private uint _trialJournalEntryId;
        private ulong _activeBattleId;
        private ulong _rematchBattleId;
        private ulong _rematchOpponentId;
        private string _rematchOpponentName = string.Empty;
        private bool _rematchSent;

        public RankedSettlementPanel(Transform designParent)
        {
            _root = QdaoUguiFactory.CreateRect("RankedSettlementPanel", designParent, 0f, 0f, DesignWidth, DesignHeight);

            // 统一使用 TeamStyleCommon V2.1 9-slice 极细金玉宣纸窗壳 + 顶中太极云纹匾
            var settlementBase = CreateGuildArt("SettlementBase", _root, 96f, 128f, 1728f, 828f, "guild_empty_shell", preserveAspect: false, raycastTarget: true);
            var grainSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_paper_grain_tile");
            if (grainSp != null)
            {
                var grainImg = QdaoUguiFactory.CreateImage("PaperGrainOverlay", settlementBase.transform, 18f, 18f, 1692f, 792f, grainSp, false);
                grainImg.type = Image.Type.Tiled;
            }
            Attribute.CharacterAttributeVisuals.DecorateTeamWindow(settlementBase.rectTransform, 1728f, 828f);
            var plaqueSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque");
            if (plaqueSp != null)
                QdaoUguiFactory.CreateImage("SettlementTitlePlaque", _root, (DesignWidth - 735f) * 0.5f, 68f, 735f, 136f, plaqueSp, false).preserveAspect = true;

            _outcomeTitle = CreateLabel("OutcomeTitle", _root, 640f, 110f, 640f, 54f,
                UiText.Get(UiTextIds.UI_RANKED_0001), 40f, GoldCream, TextAlignmentOptions.Center, bold: true);
            QdaoUguiTheme.ApplyTypography(_outcomeTitle, QdaoUiTypographyRole.Title);
            _metaLine = CreateLabel("OutcomeMeta", _root, 360f, 214f, 1200f, 36f,
                "", 22f, InkSecondary, TextAlignmentOptions.Center);
            _confirmBadge = CreateLabel("ConfirmBadge", _root, 640f, 250f, 640f, 32f,
                UiText.Get(UiTextIds.UI_RANKED_0002), 20f, BronzeHint, TextAlignmentOptions.Center, bold: true);

            // 体面认输温和玉色角标（非逃跑红警、不额外扣奖，仅在 state.Surrendered==true 时显示）
            _surrenderBadgePlate = QdaoUguiFactory.CreateImage("SurrenderDignityBadge", _root, 1290f, 246f, 340f, 36f, null, false);
            _surrenderBadgePlate.color = SeasonEconomyUiArt.BattleArenaJadeLight;
            _surrenderBadgeText = CreateLabel("SurrenderDignityText", _surrenderBadgePlate.transform, 10f, 0f, 320f, 36f,
                UiText.Get(UiTextIds.UI_RANKED_0003), 18f, SeasonEconomyUiArt.BattleArenaJade, TextAlignmentOptions.Center, bold: true);
            _surrenderBadgePlate.gameObject.SetActive(false);

            // 右上角战报回放与分享卡快捷入口（非作废有效对局展示）
            _watchReplayBtn = CreateGuildButton("SettlementWatchReplayBtn", _root, 1392f, 150f, 186f, 46f,
                "guild_button_secondary", UiText.Get(UiTextIds.GAME_UNDERDOG_WATCH_REPLAY_BTN), 19f, JadeDark, out _, out _);
            _watchReplayBtn.onClick.AddListener(() =>
            {
                if (_activeBattleId != 0UL) WatchReplayRequested?.Invoke(_activeBattleId);
            });
            _watchReplayBtn.gameObject.SetActive(false);

            _shareReportBtn = CreateGuildButton("SettlementShareReportBtn", _root, 1590f, 150f, 198f, 46f,
                "guild_button_primary", UiText.Get(UiTextIds.GAME_UNDERDOG_SHARE_REPORT_BTN), 19f, ButtonGoldText, out _, out _);
            _shareReportBtn.onClick.AddListener(() =>
            {
                if (_activeBattleId != 0UL) ShareReportRequested?.Invoke(_activeBattleId);
            });
            _shareReportBtn.gameObject.SetActive(false);

            // 中部权威段位与分值变化区（采用已验收帮会宣纸高亮底 + 暖金描边，低光污高可读）
            var rankBorder = QdaoUguiFactory.CreateImage("SettlementRankBorder", _root, 488f, 290f, 944f, 254f, null, false);
            rankBorder.color = SeasonEconomyUiArt.BattleArenaWarmGold;
            var rankPanel = CreateGuildArt("SettlementRankPanel", _root, 490f, 292f, 940f, 250f, "guild_row_self");
            _tierBadge = CreateArt("SettlementTierBadge", rankPanel.transform, 72f, 22f, 206f, 206f, "rank-1", preserveAspect: true);
            _tierTransitionText = CreateLabel("TierTransition", rankPanel.transform, 312f, 38f, 590f, 54f,
                UiText.Get(UiTextIds.UI_RANKED_0004), 36f, JadeDark, bold: true);
            _ratingMainText = CreateLabel("RatingMain", rankPanel.transform, 312f, 102f, 590f, 104f,
                UiText.Get(UiTextIds.UI_RANKED_0005), 23f, InkSecondary, wrap: true);

            _refreshRatingBtn = CreateGuildButton("RefreshRatingBtn", rankPanel.transform, 738f, 192f, 170f, 44f,
                "guild_button_secondary", UiText.Get(UiTextIds.UI_RANKED_0006), 19f, JadeDark, out _, out _);
            _refreshRatingBtn.onClick.AddListener(() => RefreshRatingRequested?.Invoke());

            // 论剑以弱胜强金印（原尺寸 280×68，跨 >=12% 修为反杀获胜时展示）
            _underdogStampPlate = QdaoUguiFactory.CreateImage("UnderdogReversalStamp", _root, 172f, 304f, 280f, 68f, null, false);
            var underdogStampSprite = SeasonEconomyUiArt.LoadRankedPlayV4Asset("streak_break_stamp");
            bool hasUnderdogArt = underdogStampSprite != null;
            if (hasUnderdogArt) SeasonEconomyUiArt.ApplyFixedControlSprite(_underdogStampPlate, underdogStampSprite, SeasonEconomyUiArt.BattleArenaWarmGold);
            else _underdogStampPlate.color = SeasonEconomyUiArt.BattleArenaWarmGold;
            _underdogStampText = CreateLabel("UnderdogReversalText", _underdogStampPlate.transform, 14f, 0f, 252f, 68f,
                string.Empty, 19f, hasUnderdogArt ? JadeDark : GoldCream, TextAlignmentOptions.Center, bold: true);
            _underdogStampText.enableAutoSizing = true;
            _underdogStampText.fontSizeMin = 14f;
            _underdogStampText.fontSizeMax = 19f;
            _underdogStampPlate.gameObject.SetActive(false);

            // 论剑 V4 左侧破势终结印章（原尺寸 280×68 宣纸金框底图，高对比深墨叠字，终结对手 >=3 连胜时显示）
            _streakBreakPlate = QdaoUguiFactory.CreateImage("StreakBreakStamp", _root, 172f, 382f, 280f, 68f, null, false);
            var streakBreakSprite = SeasonEconomyUiArt.LoadRankedPlayV4Asset("streak_break_stamp");
            bool hasStreakBreakArt = streakBreakSprite != null;
            if (hasStreakBreakArt) SeasonEconomyUiArt.ApplyFixedControlSprite(_streakBreakPlate, streakBreakSprite, SeasonEconomyUiArt.BattleArenaAmber);
            else _streakBreakPlate.color = SeasonEconomyUiArt.BattleArenaAmber;
            _streakBreakText = CreateLabel("StreakBreakText", _streakBreakPlate.transform, 14f, 0f, 252f, 68f,
                string.Empty, 19f, hasStreakBreakArt ? JadeDark : GoldCream, TextAlignmentOptions.Center, bold: true);
            _streakBreakText.enableAutoSizing = true;
            _streakBreakText.fontSizeMin = 15f;
            _streakBreakText.fontSizeMax = 19f;
            _streakBreakPlate.gameObject.SetActive(false);

            // 论剑 V6 左侧宿敌「雪耻复仇」荣誉印章（原尺寸 280×68，中央文字区 x=66..214 避让左右朱印，纯荣誉不改分）
            _revengeStampPlate = QdaoUguiFactory.CreateImage("RevengeRivalStamp", _root, 172f, 460f, 280f, 68f, null, false);
            var revengeSprite = SeasonEconomyUiArt.LoadRankedPlayV6Asset("rivalry_revenge_stamp");
            bool hasRevengeArt = revengeSprite != null;
            if (hasRevengeArt) SeasonEconomyUiArt.ApplyFixedControlSprite(_revengeStampPlate, revengeSprite, SeasonEconomyUiArt.BattleArenaVermilion);
            else _revengeStampPlate.color = SeasonEconomyUiArt.BattleArenaVermilion;
            _revengeStampText = CreateLabel("RevengeRivalText", _revengeStampPlate.transform,
                hasRevengeArt ? 66f : 14f, 6f, hasRevengeArt ? 148f : 252f, 56f,
                string.Empty, 19f, hasRevengeArt ? WarnRed : GoldCream, TextAlignmentOptions.Center, bold: true);
            _revengeStampText.enableAutoSizing = true;
            _revengeStampText.fontSizeMin = 12f;
            _revengeStampText.fontSizeMax = 19f;
            _revengeStampText.overflowMode = TextOverflowModes.Ellipsis;
            _revengeStampPlate.gameObject.SetActive(false);

            // 论剑 V4 右侧战术复盘高光卡（与中部段位卡等高齐平 [1446, 292, 324, 250]）
            var highlightPanel = CreateGuildArt("SettlementHighlightCard", _root, 1446f, 292f, 324f, 250f, "guild_row_self");
            _highlightCard = highlightPanel.rectTransform;
            _highlightIcon = QdaoUguiFactory.CreateImage("HighlightIcon", _highlightCard, 16f, 16f, 68f, 68f, null, false);
            _highlightIcon.preserveAspect = true;
            _highlightIcon.color = Color.white;
            _highlightIcon.gameObject.SetActive(false);
            _highlightTitle = CreateLabel("HighlightTitle", _highlightCard, 92f, 24f, 214f, 52f,
                UiText.Get(UiTextIds.UI_RANKED_0007), 26f, JadeDark, TextAlignmentOptions.MidlineLeft, bold: true);
            _highlightTitle.enableAutoSizing = true;
            _highlightTitle.fontSizeMin = 20f;
            _highlightTitle.fontSizeMax = 26f;
            _highlightStatsText = CreateLabel("HighlightStats", _highlightCard, 20f, 92f, 284f, 146f,
                string.Empty, 19f, InkSecondary, TextAlignmentOptions.TopLeft, wrap: true);
            _highlightCard.gameObject.SetActive(false);

            // 底部 3 张说明卡：x = 150 / 705 / 1260, y = 570, w = 510, h = 259（与 CoreSettlementRewardSection 对齐）
            _legacyRewardCards[0] = (RectTransform)BuildCard(150f, UiText.Get(UiTextIds.UI_RANKED_0008), out _card1Main, out _card1Sub, 122f);
            _legacyRewardCards[1] = (RectTransform)BuildCard(705f, UiText.Get(UiTextIds.UI_RANKED_0009), out _card2Main, out _card2Sub, 122f);
            var card3 = BuildCard(1260f, UiText.Get(UiTextIds.UI_RANKED_0010), out _card3Main, out _card3Sub, 76f);
            _legacyRewardCards[2] = (RectTransform)card3;

            _claimMaterialBtn = CreateGuildButton("ClaimMaterialBtn", card3, 155f, 194f, 200f, 46f,
                "guild_button_secondary", UiText.Get(UiTextIds.UI_RANKED_0011), 19f, JadeDark, out _, out _);
            _claimMaterialBtn.onClick.AddListener(() => OpenMaterialClaimRequested?.Invoke());

            // 底部双按钮：采用已验收帮会主/次按钮切片，置于窗框下沿内侧
            _backBtn = CreateGuildButton("SettlementBackBtn", _root, 560f, 846f, 290f, 68f,
                "guild_button_secondary", UiText.Get(UiTextIds.UI_GAMEPLAY_0140), 26f, JadeDark, out _, out _);
            _backBtn.onClick.AddListener(() => BackRequested?.Invoke());

            _requeueBtn = CreateGuildButton("SettlementRequeueBtn", _root, 900f, 840f, 420f, 78f,
                "guild_button_primary", UiText.Get(UiTextIds.UI_RANKED_0012), 28f, ButtonGoldText, out _, out _requeueLabel);
            _requeueBtn.onClick.AddListener(() => RequeueSameSizeRequested?.Invoke(_lastTeamSize));

            // 论剑 V7：正式 1V1 战后「不服再战」切磋复仇入口（240×68 三段 [50,50] 玉绿金边底，图标 (38,20,28×28)、文案 (76,20,124×28)）
            var rematchBtnSprite = SeasonEconomyUiArt.LoadRankedPlayV7Asset("btn_rematch_duel");
            var rematchIconSprite = SeasonEconomyUiArt.LoadRankedPlayV7Asset("icon_rematch_swords");
            bool hasRematchArt = rematchBtnSprite != null;
            if (hasRematchArt)
            {
                _rematchBtn = QdaoUguiFactory.CreateArtButton("SettlementRematchBtn", _root, 1028f, 846f, 240f, 68f,
                    rematchBtnSprite, out var rImg);
                rImg.type = rematchBtnSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                rImg.pixelsPerUnitMultiplier = 1f;
                _rematchLabel = CreateLabel("SettlementRematchBtn_Label", _rematchBtn.transform,
                    rematchIconSprite != null ? 76f : 50f, 14f, rematchIconSprite != null ? 124f : 140f, 40f,
                    UiText.Get(UiTextIds.UI_RANKED_0013), 22f, ButtonGoldText, TextAlignmentOptions.Center, bold: true);
            }
            else
            {
                _rematchBtn = CreateGuildButton("SettlementRematchBtn", _root, 1028f, 846f, 240f, 68f,
                    "guild_button_secondary", UiText.Get(UiTextIds.UI_RANKED_0013), 22f, WarnRed, out _, out _rematchLabel);
            }
            if (rematchIconSprite != null)
            {
                float iconX = hasRematchArt ? 38f : 18f;
                var rIcon = QdaoUguiFactory.CreateImage("RematchSwordsIcon", _rematchBtn.transform, iconX, 20f, 28f, 28f, rematchIconSprite, false);
                rIcon.preserveAspect = true;
            }
            _rematchLabel.enableAutoSizing = true;
            _rematchLabel.fontSizeMin = 14f;
            _rematchLabel.fontSizeMax = 22f;
            _rematchBtn.onClick.AddListener(() =>
            {
                if (_rematchSent || _rematchBattleId == 0UL || _rematchOpponentId == 0UL) return;
                _rematchSent = true;
                _rematchBtn.interactable = false;
                _rematchLabel.text = UiText.Get(UiTextIds.UI_RANKED_0014);
                RematchRequested?.Invoke(_rematchBattleId, _rematchOpponentId, _rematchOpponentName);
            });
            _rematchBtn.gameObject.SetActive(false);

            // 卷三 303「人宠会武」试炼志结算直达入口（仅当 trialJournalEntryId != 0 时展示）
            _trialJournalBtn = CreateGuildButton("SettlementTrialJournalBtn", _root, 1360f, 846f, 240f, 68f,
                "guild_button_secondary", UiText.Get(UiTextIds.GAME_BATTLE_0163), 24f, JadeDark, out _, out _trialJournalLabel);
            _trialJournalBtn.onClick.AddListener(() =>
            {
                if (_trialJournalEntryId != 0u) OpenTrialJournalRequested?.Invoke(_trialJournalEntryId);
            });
            _trialJournalBtn.gameObject.SetActive(false);

            _root.gameObject.SetActive(false);
        }

        public void SetTrialJournalEntry(uint entryId, string label = null)
        {
            _trialJournalEntryId = entryId;
            if (_trialJournalLabel != null)
                _trialJournalLabel.text = string.IsNullOrEmpty(label) ? UiText.Get(UiTextIds.GAME_BATTLE_0163) : label;
            if (_trialJournalBtn != null)
                _trialJournalBtn.gameObject.SetActive(entryId != 0u);
        }

        public void Show(RankedBattleSettlementState state, RankedProfileSnapshot profile = null)
        {
            _root.SetAsLastSibling();
            _root.gameObject.SetActive(true);
            Render(state, profile);
        }

        public void Hide()
        {
            _root.gameObject.SetActive(false);
        }

        /// <summary>
        /// 现场结算：左侧保留本季有效场次与赛季展示权益两卡，右侧用核心权威材料拆解块替代旧卡 3；
        /// 重登补查结算：恢复原有等宽三卡。
        /// </summary>
        public void SetCoreSettlementVisible(bool visible)
        {
            if (_legacyRewardCards[0] != null)
            {
                _legacyRewardCards[0].gameObject.SetActive(true);
                LayoutInfoCard(_legacyRewardCards[0], 150f, visible ? 390f : 510f);
            }
            if (_legacyRewardCards[1] != null)
            {
                _legacyRewardCards[1].gameObject.SetActive(true);
                LayoutInfoCard(_legacyRewardCards[1], visible ? 556f : 705f, visible ? 390f : 510f);
            }
            if (_legacyRewardCards[2] != null)
                _legacyRewardCards[2].gameObject.SetActive(!visible);
        }

        private static void LayoutInfoCard(RectTransform card, float x, float width)
        {
            card.anchoredPosition = new Vector2(x, -570f);
            card.sizeDelta = new Vector2(width, 259f);
            float pad = width < 450f ? 22f : 28f;
            float innerWidth = width - pad * 2f;
            for (int i = 0; i < card.childCount; i++)
            {
                if (card.GetChild(i) is RectTransform child)
                {
                    if (child.name == "CardHeaderBg") continue;
                    child.anchoredPosition = new Vector2(pad, child.anchoredPosition.y);
                    child.sizeDelta = new Vector2(innerWidth, child.sizeDelta.y);
                }
            }
        }

        private static void SetBtnRect(Button btn, float x, float y, float w, float h)
        {
            if (btn == null || !(btn.transform is RectTransform rt)) return;
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        public void Render(RankedBattleSettlementState state, RankedProfileSnapshot profile = null)
        {
            if (state == null) return;
            _activeBattleId = state.BattleId;
            bool canReplayActions = !state.IsVoid && !state.IsZeroRound && state.BattleId != 0UL;
            if (_watchReplayBtn != null) _watchReplayBtn.gameObject.SetActive(canReplayActions);
            if (_shareReportBtn != null) _shareReportBtn.gameObject.SetActive(canReplayActions);
            if (state.BattleId != _rematchBattleId)
            {
                _rematchBattleId = state.BattleId;
                _rematchSent = false;
            }
            _rematchOpponentId = state.RematchOpponentId;
            _rematchOpponentName = state.RematchOpponentName ?? string.Empty;
            bool showRematch = state.CanOfferRematch;
            if (_rematchBtn != null)
            {
                _rematchBtn.gameObject.SetActive(showRematch);
                _rematchBtn.interactable = showRematch && !_rematchSent;
                if (_rematchLabel != null) _rematchLabel.text = _rematchSent ? UiText.Get(UiTextIds.UI_RANKED_0014) : UiText.Get(UiTextIds.UI_RANKED_0013);
                // 有 1V1「不服再战」时 4 按钮对称铺排，避免与「同规模再排」/「看试炼志」重叠
                SetBtnRect(_backBtn, showRematch ? 370f : 560f, 846f, showRematch ? 250f : 290f, 68f);
                SetBtnRect(_requeueBtn, showRematch ? 644f : 900f, 840f, showRematch ? 360f : 420f, 78f);
                SetBtnRect(_rematchBtn, 1028f, 846f, 240f, 68f);
                SetBtnRect(_trialJournalBtn, showRematch ? 1292f : 1360f, 846f, 240f, 68f);
            }

            _lastTeamSize = state.EffectiveTeamSize;
            _requeueLabel.text = UiText.Format(UiTextIds.UI_RANKED_0015,_lastTeamSize,_lastTeamSize);

            _outcomeTitle.text = RankedFormatting.OutcomeBannerText(state.EffectiveOutcome, state.PlayerTeamIndex, state.IsVoid);
            string recTag = state.FromRecovery ? UiText.Get(UiTextIds.UI_RANKED_0016) : "";
            string surrenderTag = state.Surrendered ? UiText.Get(UiTextIds.UI_RANKED_0017) : "";
            _metaLine.text = UiText.Format(UiTextIds.UI_RANKED_0018,_lastTeamSize,_lastTeamSize,state.TotalRounds,state.BattleId,surrenderTag,recTag);
            if (_surrenderBadgePlate != null)
                _surrenderBadgePlate.gameObject.SetActive(state.Surrendered && !state.IsVoid);

            // 论剑以弱胜强金印、V4 破势终结印章、V6 雪耻复仇印章与战术复盘高光卡（纯荣誉，不改分、不改材料）
            if (_underdogStampPlate != null && _underdogStampText != null)
            {
                string underdogText = !state.IsVoid
                    ? RankedFormatting.UnderdogReversalStampText(state.EffectiveUnderdogDeficitPct)
                    : string.Empty;
                bool showUnderdog = !string.IsNullOrEmpty(underdogText);
                _underdogStampPlate.gameObject.SetActive(showUnderdog);
                if (showUnderdog) _underdogStampText.text = underdogText;
            }
            bool showBreak = false;
            if (_streakBreakPlate != null && _streakBreakText != null)
            {
                string breakText = !state.IsVoid
                    ? RankedFormatting.StreakBreakBannerText(state.EffectiveEndedOpponentStreak)
                    : string.Empty;
                showBreak = !string.IsNullOrEmpty(breakText);
                _streakBreakPlate.gameObject.SetActive(showBreak);
                if (showBreak) _streakBreakText.text = breakText;
            }
            if (_revengeStampPlate != null && _revengeStampText != null)
            {
                string revengeText = !state.IsVoid
                    ? RankedFormatting.RevengeStampText(
                        state.EffectiveRevengedRival,
                        state.EffectiveRevengedOpponentName,
                        state.EffectiveRevengedWinsAfter,
                        state.EffectiveRevengedLossesAfter)
                    : string.Empty;
                bool showRevenge = !string.IsNullOrEmpty(revengeText);
                _revengeStampPlate.gameObject.SetActive(showRevenge);
                if (showRevenge)
                {
                    _revengeStampText.text = revengeText;
                    _revengeStampPlate.rectTransform.anchoredPosition = new Vector2(172f, showBreak ? -460f : -382f);
                }
            }
            if (_highlightCard != null && _highlightTitle != null && _highlightStatsText != null)
            {
                bool showHighlight = state.HasCombatHighlight;
                _highlightCard.gameObject.SetActive(showHighlight);
                if (showHighlight)
                {
                    string medal = RankedFormatting.HighlightDisplayName(state.HighlightKind);
                    _highlightTitle.text = string.IsNullOrEmpty(medal) ? UiText.Get(UiTextIds.UI_RANKED_0007) : UiText.Format(UiTextIds.UI_RANKED_0019,medal);
                    var medalSprite = SeasonEconomyUiArt.LoadRankedPlayV4Asset(
                        RankedFormatting.HighlightAssetKey(state.HighlightKind));
                    if (_highlightIcon != null)
                    {
                        _highlightIcon.sprite = medalSprite;
                        _highlightIcon.gameObject.SetActive(medalSprite != null);
                        _highlightTitle.rectTransform.anchoredPosition = new Vector2(medalSprite != null ? 92f : 20f, -24f);
                        _highlightTitle.rectTransform.sizeDelta = new Vector2(medalSprite != null ? 214f : 284f, 52f);
                    }
                    _highlightStatsText.text =
                        UiText.Format(UiTextIds.UI_RANKED_0020,state.TotalDamageDealt) +
                        UiText.Format(UiTextIds.UI_RANKED_0021,state.PrimaryFocusDamageDealt) +
                        UiText.Format(UiTextIds.UI_RANKED_0022,state.TotalSupportValue) +
                        UiText.Format(UiTextIds.UI_RANKED_0023,state.ControlAndDispelCount,state.DamageTaken);
                }
            }

            // 中部：权威积分与段位
            var view = state.AuthoritativeView;
            if (state.IsVoid)
            {
                _confirmBadge.text = UiText.Get(UiTextIds.UI_RANKED_0024);
                _confirmBadge.color = WarnRed;
                _tierBadge.sprite = RankBadge(RankedTier.Unspecified);
                _tierTransitionText.text = UiText.Get(UiTextIds.GAME_BATTLE_0137);
                _ratingMainText.text = UiText.Get(UiTextIds.UI_RANKED_0025);
                _refreshRatingBtn.gameObject.SetActive(false);
            }
            else if (state.IsZeroRound)
            {
                _confirmBadge.text = UiText.Get(UiTextIds.UI_RANKED_0026);
                _confirmBadge.color = BronzeHint;
                _tierBadge.sprite = RankBadge(view?.TierAfter ?? RankedTier.Unspecified);
                _tierTransitionText.text = UiText.Get(UiTextIds.UI_RANKED_0027);
                _ratingMainText.text = UiText.Get(UiTextIds.UI_RANKED_0028);
                _refreshRatingBtn.gameObject.SetActive(false);
            }
            else if (state.IsRatingConfirmed && view != null)
            {
                _confirmBadge.text = state.Surrendered ? UiText.Get(UiTextIds.UI_RANKED_0029) : UiText.Get(UiTextIds.UI_RANKED_0030);
                _confirmBadge.color = JadeAccent;
                _tierBadge.sprite = RankBadge(view.TierAfter);

                string beforeTier = RankedFormatting.TierDisplayName(view.TierBefore, !view.NewlyQualified && view.TierBefore != RankedTier.Unspecified);
                string afterTier = RankedFormatting.TierDisplayName(view.TierAfter, view.TierAfter != RankedTier.Unspecified);
                _tierTransitionText.text = view.TierBefore != view.TierAfter
                    ? $"{beforeTier}  →  {afterTier}"
                    : afterTier;

                string beforeScore = RankedFormatting.FormatRating(view.RatingBeforeCenti);
                string afterScore = RankedFormatting.FormatRating(view.RatingAfterCenti);
                string deltaStr = RankedFormatting.FormatRatingDelta(view.RatingDeltaCenti);
                string qualNote = view.NewlyQualified ? UiText.Get(UiTextIds.UI_RANKED_0031) : "";
                string partNote = view.Fled ? UiText.Get(UiTextIds.UI_RANKED_0032)
                    : state.Surrendered ? UiText.Get(UiTextIds.UI_RANKED_0033)
                    : !view.Participated ? UiText.Get(UiTextIds.UI_RANKED_0034) : "";
                _ratingMainText.text = UiText.Format(UiTextIds.UI_RANKED_0035,beforeScore,afterScore,deltaStr,qualNote,partNote);
                _refreshRatingBtn.gameObject.SetActive(false);
            }
            else
            {
                _confirmBadge.text = state.RatingLoading ? UiText.Get(UiTextIds.UI_RANKED_0036) : UiText.Get(UiTextIds.UI_RANKED_0002);
                _confirmBadge.color = BronzeHint;
                _tierBadge.sprite = RankBadge(RankedTier.Unspecified);
                _tierTransitionText.text = UiText.Get(UiTextIds.UI_RANKED_0002);
                _ratingMainText.text = string.IsNullOrEmpty(state.RatingError)
                    ? UiText.Get(UiTextIds.UI_RANKED_0037)
                    : UiText.Format(UiTextIds.UI_RANKED_0038,state.RatingError);
                _refreshRatingBtn.gameObject.SetActive(true);
                _refreshRatingBtn.interactable = !state.RatingLoading;
            }

            // 卡 1：本季有效场次 + 6 胜「锋芒」进度
            if (state.IsVoid)
            {
                _card1Main.text = UiText.Get(UiTextIds.UI_RANKED_0039);
                _card1Sub.text = UiText.Get(UiTextIds.UI_RANKED_0040);
            }
            else if (state.IsRatingConfirmed && view != null)
            {
                bool newlyWonTitle = false;
                foreach (var r in view.NewlyUnlockedRewards)
                    if (r.Kind == RankedRewardKind.RankedRewardWinMilestone) { newlyWonTitle = true; break; }
                string winLine = newlyWonTitle
                    ? UiText.Get(UiTextIds.UI_RANKED_0041)
                    : profile != null ? profile.GetWinMilestoneHint() : string.Empty;
                _card1Main.text = UiText.Format(UiTextIds.UI_RANKED_0042,view.SeasonValidMatchesAfter);
                string baseLine = view.Participated
                    ? UiText.Format(UiTextIds.UI_RANKED_0043,RankedFormatting.NextMilestoneHint(view.SeasonValidMatchesAfter))
                    : UiText.Get(UiTextIds.UI_RANKED_0044);
                _card1Sub.text = string.IsNullOrEmpty(winLine) ? baseLine : $"{baseLine}\n{winLine}";
            }
            else
            {
                _card1Main.text = UiText.Get(UiTextIds.UI_RANKED_0045);
                _card1Sub.text = UiText.Get(UiTextIds.UI_RANKED_0046);
            }

            // 卡 2：赛季展示权益
            if (state.IsVoid)
            {
                _card2Main.text = UiText.Get(UiTextIds.UI_RANKED_0047);
                _card2Sub.text = UiText.Get(UiTextIds.UI_RANKED_0048);
            }
            else if (state.IsRatingConfirmed && view != null)
            {
                if (view.NewlyUnlockedRewards.Count > 0)
                {
                    var names = new List<string>(view.NewlyUnlockedRewards.Count);
                    foreach (var r in view.NewlyUnlockedRewards) names.Add(RankedFormatting.RewardKindName(r.Kind));
                    _card2Main.text = UiText.Format(UiTextIds.UI_RANKED_0049, string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR), names));
                    _card2Sub.text = UiText.Get(UiTextIds.UI_RANKED_0050);
                }
                else
                {
                    _card2Main.text = UiText.Get(UiTextIds.UI_RANKED_0051);
                    _card2Sub.text = RankedFormatting.NextMilestoneHint(view.SeasonValidMatchesAfter) + UiText.Get(UiTextIds.UI_RANKED_0052);
                }
            }
            else
            {
                _card2Main.text = UiText.Get(UiTextIds.UI_RANKED_0053);
                _card2Sub.text = UiText.Get(UiTextIds.UI_RANKED_0054);
            }

            // 卡 3：日常材料自选额度（来自 scene 权威终局/补查，与材料领取入包分离）
            if (state.IsVoid)
            {
                _card3Main.text = UiText.Get(UiTextIds.UI_RANKED_0055);
                _card3Sub.text = UiText.Get(UiTextIds.UI_RANKED_0056);
                _claimMaterialBtn.gameObject.SetActive(false);
            }
            else if (!state.MaterialCreditConfirmed)
            {
                _card3Main.text = UiText.Get(UiTextIds.UI_RANKED_0057);
                _card3Sub.text = UiText.Get(UiTextIds.UI_RANKED_0058);
                _claimMaterialBtn.gameObject.SetActive(true);
            }
            else if (state.MaterialCreditUnitsAdded > 0)
            {
                _card3Main.text = state.MaterialTradableUnitsAdded > 0
                    ? UiText.Format(UiTextIds.UI_RANKED_0059,state.MaterialCreditUnitsAdded,state.MaterialTradableUnitsAdded)
                    : UiText.Format(UiTextIds.UI_RANKED_0060,state.MaterialCreditUnitsAdded);
                _card3Sub.text = UiText.Get(UiTextIds.UI_RANKED_0061);
                _claimMaterialBtn.gameObject.SetActive(true);
            }
            else if (state.MaterialPvpLossIneligible)
            {
                _card3Main.text = UiText.Get(UiTextIds.UI_RANKED_0062);
                _card3Sub.text = UiText.Get(UiTextIds.UI_RANKED_0063);
                _claimMaterialBtn.gameObject.SetActive(true);
            }
            else
            {
                _card3Main.text = UiText.Get(UiTextIds.UI_RANKED_0064);
                _card3Sub.text = UiText.Get(UiTextIds.UI_RANKED_0065);
                _claimMaterialBtn.gameObject.SetActive(true);
            }

            if (!state.IsVoid && state.Progression != null && state.Progression.HasVisibleRewards)
            {
                string progLine = state.Progression.LeveledUp
                    ? $"{state.Progression.LevelUpBannerLine} · {state.Progression.RewardSummaryLine}"
                    : state.Progression.RewardSummaryLine;
                _card3Sub.text = string.IsNullOrEmpty(_card3Sub.text) ? progLine : $"{_card3Sub.text}\n{progLine}";
            }
        }

        private Transform BuildCard(float x, string header, out TMP_Text mainText, out TMP_Text subText, float subHeight = 82f)
        {
            var card = CreateGuildArt("SettlementCard_" + x, _root, x, 570f, 510f, 259f, "guild_row_normal");
            var headerBar = CreateGuildArt("CardHeaderBg", card.transform, 0f, 0f, 510f, 46f, "guild_table_header");
            headerBar.rectTransform.anchorMin = new Vector2(0f, 1f);
            headerBar.rectTransform.anchorMax = new Vector2(1f, 1f);
            headerBar.rectTransform.offsetMin = new Vector2(0f, -46f);
            headerBar.rectTransform.offsetMax = Vector2.zero;
            CreateLabel("CardHeader", card.transform, 28f, 8f, 454f, 32f, header, 21f, JadeHeading, bold: true);
            mainText = CreateLabel("CardMain", card.transform, 28f, 60f, 454f, 46f, "", 27f, JadeAccent, bold: true);
            subText = CreateLabel("CardSub", card.transform, 28f, 112f, 454f, subHeight, "", 19f, InkMuted, wrap: true);
            return card.transform;
        }
    }
}
