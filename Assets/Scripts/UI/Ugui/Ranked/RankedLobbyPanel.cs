using System;
using System.Collections.Generic;
using Match;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Pet;
using MmorpgClient.Game.Ranked;
using MmorpgClient.Game.Team;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Ranked.RankedArtCatalog;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Ranked
{
    using Transform = UnityEngine.Transform;
    /// <summary>
    /// 论剑排位大厅主画面（1920x1080 设计坐标系，由外层 EquipmentUiFit 适配屏幕安全区）：
    /// - 严格落实 GEMINI_HANDOFF.md §3 与 state-layout.json 的全部 8 态与槽位；
    /// - 左栏：段位徽章与分值卡、赛季累计场次 4/8/12 三档展示权益预览卡；
    /// - 右栏：1V1–5V5 人数档页签、队伍与就地排队状态条、3 人物战法卡、3 宝宝战法卡（独立选择，零宠账号可用默认竞技宝宝）、
    ///   主操作按钮与仅在 120s 超时提示态出现的左侧次取消按钮。
    /// </summary>
    public sealed class RankedLobbyPanel
    {
        private sealed class PresetCardView
        {
            public uint PresetId;
            public Button Button;
            public Image Bg;
            public Image Portrait;
            public Image CheckMark;
            public TMP_Text Title;
            public TMP_Text Sub;
        }

        public event Action CloseRequested;
        public event Action AppearanceEntryRequested;
        public event Action<RankedDrawerTab> DrawerRequested;
        public event Action OpenTeamRequested;
        public event Action<uint> TeamSizeSelected;
        public event Action<uint, uint> PresetSelected; // (charPresetId, petPresetId)
        public event Action TeamConfirmPresetRequested;
        public event Action PrimaryActionClicked;
        public event Action TimeoutCancelClicked;

        private readonly RectTransform _root;
        private readonly TMP_Text _seasonSubtitle;
        private readonly Image _rankBadge;
        private readonly TMP_Text _rankTierText, _rankScoreText;
        private readonly TMP_Text _matchesNumText, _matchesNextBadge, _matchesNextFooter;
        private readonly TMP_Text[] _milestoneStatus = new TMP_Text[3];

        private readonly Button[] _sizeButtons = new Button[5];
        private readonly Image[] _sizeImages = new Image[5];
        private readonly TMP_Text[] _sizeLabels = new TMP_Text[5];

        private readonly TMP_Text _teamLeftText, _teamReadyPillText, _queueStatusText;
        private readonly Button _teamConfirmBtn, _teamOpenBtn;
        private readonly TMP_Text _teamConfirmLabel;

        private readonly PresetCardView[] _charCards = new PresetCardView[3];
        private readonly PresetCardView[] _petCards = new PresetCardView[3];

        private readonly Button _primaryBtn, _timeoutCancelBtn;
        private readonly TMP_Text _primaryLabel;

        private uint _selectedSize = RankedFormatting.DefaultTeamSize;
        private uint _selectedChar = RankedFormatting.DefaultCharacterPresetId;
        private uint _selectedPet = RankedFormatting.DefaultPetPresetId;
        private uint _waitPromptDismissedAtSec;
        private bool _wasQueued;

        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public string ActiveStateKey { get; private set; } = "idle";

        public RankedLobbyPanel(Transform designParent)
        {
            _root = QdaoUguiFactory.CreateRect("RankedLobbyPanel", designParent, 0f, 0f, DesignWidth, DesignHeight);

            // 1. 主窗口底板（统一复用 TeamStyleCommon V2.1 模块化母壳 + 真宣纸肌理）
            var winBase = CreateGuildArt("WindowBase", _root, 96f, 152f, 1728f, 792f, "guild_empty_shell", preserveAspect: false, raycastTarget: true);
            var grainSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_paper_grain_tile");
            if (grainSp != null)
            {
                var grainImg = QdaoUguiFactory.CreateImage("PaperGrainOverlay", winBase.transform, 18f, 18f, 1692f, 756f, grainSp, false);
                grainImg.type = Image.Type.Tiled;
            }
            Attribute.CharacterAttributeVisuals.DecorateTeamWindow(winBase.rectTransform, 1728f, 792f);
            var plaqueSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque");
            if (plaqueSp != null)
                QdaoUguiFactory.CreateImage("TeamTitlePlaque", _root, (DesignWidth - 735f) * 0.5f, 92f, 735f, 136f, plaqueSp, false).preserveAspect = true;
            var closeTasselSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_tassel");
            if (closeTasselSp != null)
                QdaoUguiFactory.CreateImage("CloseTassel", _root, 1804f, 186f, 62f, 142f, closeTasselSp, false).preserveAspect = true;

            // 2. 顶部标题与导航
            var lTitle = CreateLabel("LobbyTitle", _root, 760f, 132f, 400f, 58f, UiText.Get(UiTextIds.UI_RANKED_0160), 42f, GoldCream, TextAlignmentOptions.Center, bold: true);
            QdaoUguiTheme.ApplyTypography(lTitle, QdaoUiTypographyRole.Title);
            CreateLabel("BrandTag", _root, 140f, 212f, 152f, 34f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0005), 24f, JadeHeading, bold: true);
            _seasonSubtitle = CreateLabel("SeasonSubtitle", _root, 296f, 214f, 336f, 32f, UiText.Get(UiTextIds.UI_RANKED_0178), 21f, InkMuted);

            // 复用已有 10 元易容外观入口与帮会同源手绘次按钮
            var appearanceBtn = CreateGuildButton("AppearanceEntry", _root, 1300f, 208f, 164f, 46f,
                "guild_button_secondary", UiText.Get(UiTextIds.UI_ATTRIBUTE_0103), 20f, JadeDark, out _, out _);
            appearanceBtn.onClick.AddListener(() => AppearanceEntryRequested?.Invoke());

            var rankNavBtn = QdaoUguiFactory.CreateHitButton("NavLeaderboard", _root, 1476f, 209f, 124f, 44f);
            CreateLabel("NavLeaderboardText", rankNavBtn.transform, 0f, 0f, 124f, 44f, UiText.Get(UiTextIds.UI_CORELOOP_0143), 23f, JadeDark, TextAlignmentOptions.Center, bold: true);
            rankNavBtn.onClick.AddListener(() => DrawerRequested?.Invoke(RankedDrawerTab.Leaderboard));

            var recordNavBtn = QdaoUguiFactory.CreateHitButton("NavSeasonRecord", _root, 1610f, 209f, 126f, 44f);
            CreateLabel("NavSeasonRecordText", recordNavBtn.transform, 0f, 0f, 126f, 44f, UiText.Get(UiTextIds.UI_CORELOOP_0144), 23f, JadeDark, TextAlignmentOptions.Center, bold: true);
            recordNavBtn.onClick.AddListener(() => DrawerRequested?.Invoke(RankedDrawerTab.SeasonRecord));

            // 关闭按钮：贴合 guild_empty_shell 右上角手绘朱红金边圆章（避免在下方叠旧扁平白框）
            var closeBtn = CreateGuildButton("LobbyClose", _root, 1752f, 94f, 108f, 112f,
                "guild_close", "", 24f, Color.clear, out _, out _, preserveAspect: true);
            closeBtn.onClick.AddListener(() => CloseRequested?.Invoke());

            // 3. 左上：当前段位卡（130, 270, 500, 357，改用已验收帮会同源宣纸底 + 表头）
            var rankCardBtn = CreateGuildButton("RankCard", _root, 130f, 270f, 500f, 357f,
                "guild_row_self", "", 18f, Color.clear, out _, out _);
            rankCardBtn.onClick.AddListener(() => DrawerRequested?.Invoke(RankedDrawerTab.Leaderboard));
            CreateGuildArt("RankCardHeaderBg", rankCardBtn.transform, 0f, 0f, 500f, 48f, "guild_table_header");
            CreateLabel("RankCardHeader", rankCardBtn.transform, 100f, 7f, 300f, 34f, UiText.Get(UiTextIds.UI_RANKED_0179), 22f, JadeHeading, TextAlignmentOptions.Center, bold: true);
            _rankBadge = CreateArt("RankBadge", rankCardBtn.transform, 130f, 54f, 240f, 194f, "rank-1", preserveAspect: true);
            _rankTierText = CreateLabel("RankTier", rankCardBtn.transform, 40f, 248f, 420f, 52f, UiText.Get(UiTextIds.UI_RANKED_0077), 42f, JadeDark, TextAlignmentOptions.Center, bold: true);
            _rankScoreText = CreateLabel("RankScore", rankCardBtn.transform, 40f, 302f, 420f, 40f, UiText.Get(UiTextIds.UI_RANKED_0083), 32f, BronzeHint, TextAlignmentOptions.Center, bold: true);

            // 4. 左下：赛季进度与三档永久展示奖励卡（130, 650, 500, 260，改用已验收帮会同源宣纸底 + 表头）
            var seasonCardBtn = CreateGuildButton("SeasonProgressCard", _root, 130f, 650f, 500f, 260f,
                "guild_row_normal", "", 18f, Color.clear, out _, out _);
            seasonCardBtn.onClick.AddListener(() => DrawerRequested?.Invoke(RankedDrawerTab.Cosmetics));
            CreateGuildArt("SeasonProgressHeaderBg", seasonCardBtn.transform, 0f, 0f, 500f, 56f, "guild_table_header");
            CreateLabel("SeasonProgressPrefix", seasonCardBtn.transform, 24f, 10f, 70f, 38f, UiText.Get(UiTextIds.UI_RANKED_0180), 24f, JadeDark, bold: true);
            _matchesNumText = CreateLabel("SeasonMatchesNum", seasonCardBtn.transform, 94f, 8f, 190f, 42f, UiText.Get(UiTextIds.UI_RANKED_0181), 28f, JadeAccent, bold: true);
            _matchesNextBadge = CreateLabel("SeasonNextBadge", seasonCardBtn.transform, 286f, 12f, 192f, 32f, UiText.Get(UiTextIds.UI_RANKED_0182), 18f, BronzeHint, TextAlignmentOptions.MidlineRight);

            string[] mIcons = { "frame-pattern", "namecard-pattern", "talisman" };
            string[] mNames = { UiText.Get(UiTextIds.GAME_RANKED_0020), UiText.Get(UiTextIds.GAME_RANKED_0021), UiText.Get(UiTextIds.GAME_RANKED_0022) };
            float[] mCenterXs = { 85f, 250f, 415f };
            for (int i = 0; i < 3; i++)
            {
                CreateArt("MilestoneIcon_" + i, seasonCardBtn.transform, mCenterXs[i] - 36f, 84f, 72f, 63f, mIcons[i], preserveAspect: true);
                CreateLabel("MilestoneName_" + i, seasonCardBtn.transform, mCenterXs[i] - 72f, 154f, 144f, 28f,
                    mNames[i], 19f, InkSecondary, TextAlignmentOptions.Center);
                _milestoneStatus[i] = CreateLabel("MilestoneState_" + i, seasonCardBtn.transform, mCenterXs[i] - 78f, 182f, 156f, 26f,
                    UiText.Format(UiTextIds.UI_RANKED_0183,(i + 1) * 4), 17f, BronzeHint, TextAlignmentOptions.Center);
            }
            _matchesNextFooter = CreateLabel("SeasonNextFooter", seasonCardBtn.transform, 20f, 218f, 460f, 30f,
                UiText.Get(UiTextIds.UI_RANKED_0184), 18f, BronzeHint, TextAlignmentOptions.Center);

            // 5. 右上：五档人数选择（1V1..5V5，统一采用帮会同源手绘页签）
            CreateLabel("SizeHeading", _root, 675f, 266f, 320f, 38f, UiText.Get(UiTextIds.UI_RANKED_0185), 28f, JadeHeading, bold: true);
            CreateLabel("SizeSub", _root, 1460f, 268f, 310f, 34f, UiText.Get(UiTextIds.UI_RANKED_0186), 19f, InkMuted, TextAlignmentOptions.MidlineRight);
            for (int i = 0; i < 5; i++)
            {
                uint size = (uint)(i + 1);
                var btn = CreateGuildButton("SizeTab_" + size, _root, 675f + i * 223f, 319f, 204f, 77f,
                    size == _selectedSize ? "guild_tab_selected" : "guild_tab_normal",
                    $"{size}V{size}", 34f, size == _selectedSize ? ButtonGoldText : InkSecondary,
                    out _sizeImages[i], out _sizeLabels[i]);
                btn.onClick.AddListener(() =>
                {
                    _selectedSize = size;
                    TeamSizeSelected?.Invoke(size);
                });
                _sizeButtons[i] = btn;
            }

            // 6. 队伍复用条 + 就地队列状态槽（teamStrip: [675,415,1096,58], queueStatus: [1230,423,520,42]）
            var stripBg = CreateGuildArt("TeamStrip", _root, 675f, 415f, 1096f, 58f, "guild_table_header").rectTransform;

            _teamLeftText = CreateLabel("TeamStripPlayer", stripBg, 16f, 8f, 260f, 42f, UiText.Get(UiTextIds.UI_RANKED_0187), 22f, JadeDark, bold: true);
            _teamReadyPillText = CreateLabel("TeamReadyPill", stripBg, 280f, 10f, 130f, 38f, UiText.Get(UiTextIds.UI_RANKED_0188), 18f, BronzeHint, TextAlignmentOptions.Center, bold: true);

            _teamConfirmBtn = CreateGuildButton("TeamConfirmPresetBtn", stripBg, 416f, 8f, 126f, 42f,
                "guild_button_secondary", UiText.Get(UiTextIds.UI_RANKED_0189), 17f, JadeDark, out _, out _teamConfirmLabel);
            _teamConfirmBtn.onClick.AddListener(() => TeamConfirmPresetRequested?.Invoke());
            _teamConfirmBtn.gameObject.SetActive(false);

            _teamOpenBtn = CreateGuildButton("TeamOpenBtn", stripBg, 548f, 8f, 90f, 42f,
                "guild_button_secondary", UiText.Get(UiTextIds.GAME_SOCIAL_0053), 17f, JadeDark, out _, out _);
            _teamOpenBtn.onClick.AddListener(() => OpenTeamRequested?.Invoke());

            _queueStatusText = CreateLabel("QueueStatusText", _root, 1230f, 423f, 520f, 42f,
                UiText.Get(UiTextIds.UI_RANKED_0190), 20f, InkMuted, TextAlignmentOptions.MidlineRight, bold: true);

            // 7. 人物战法独立选区（3 选 1，x=675/1050/1425, y=537, 345x114）
            CreateLabel("CharPresetHeading", _root, 675f, 488f, 150f, 36f, UiText.Get(UiTextIds.UI_RANKED_0191), 27f, JadeHeading, bold: true);
            CreateLabel("CharPresetSub", _root, 804f, 490f, 360f, 32f, UiText.Get(UiTextIds.UI_RANKED_0192), 18f, InkMuted);
            uint[] charIds = { 101u, 102u, 103u };
            string[] charNames = { UiText.Get(UiTextIds.GAME_RANKED_0076), UiText.Get(UiTextIds.GAME_BATTLE_0165), UiText.Get(UiTextIds.GAME_RANKED_0077) };
            string[] charTags = { UiText.Get(UiTextIds.UI_RANKED_0193), UiText.Get(UiTextIds.UI_RANKED_0194), UiText.Get(UiTextIds.UI_RANKED_0195) };
            float[] cardXs = { 675f, 1050f, 1425f };
            for (int i = 0; i < 3; i++)
            {
                uint pid = charIds[i];
                _charCards[i] = BuildPresetCard("CharPreset_" + pid, cardXs[i], 537f, pid,
                    CharacterAvatar(pid), charNames[i], charTags[i],
                    () => SelectPreset(pid, _selectedPet));
            }

            // 8. 宝宝战法独立选区（3 选 1，x=675/1050/1425, y=717, 345x114）
            CreateLabel("PetPresetHeading", _root, 675f, 668f, 150f, 36f, UiText.Get(UiTextIds.UI_RANKED_0196), 27f, JadeHeading, bold: true);
            CreateLabel("PetPresetSub", _root, 804f, 670f, 520f, 32f, UiText.Get(UiTextIds.UI_RANKED_0197), 18f, InkMuted);
            uint[] petIds = { 201u, 202u, 203u };
            string[] petNames = { UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0074), UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0075), UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0076) };
            string[] petTags = { UiText.Get(UiTextIds.UI_RANKED_0198), UiText.Get(UiTextIds.UI_RANKED_0199), UiText.Get(UiTextIds.UI_RANKED_0200) };
            for (int i = 0; i < 3; i++)
            {
                uint pid = petIds[i];
                _petCards[i] = BuildPresetCard("PetPreset_" + pid, cardXs[i], 717f, pid,
                    PetPortrait(pid), petNames[i], petTags[i],
                    () => SelectPreset(_selectedChar, pid));
            }

            // 9. 底部主操作与 120s 超时次取消按钮（统一帮会同源手绘按钮）
            CreateLabel("RuleLine1", _root, 675f, 862f, 410f, 32f, UiText.Get(UiTextIds.UI_RANKED_0201), 20f, InkMuted);
            CreateLabel("RuleLine2", _root, 675f, 898f, 410f, 30f, UiText.Get(UiTextIds.UI_RANKED_0202), 18f, InkMuted);

            // 超时次按钮（仅 waiting_120_seconds 态显示）：[1100, 875, 200, 60]
            _timeoutCancelBtn = CreateGuildButton("TimeoutCancelBtn", _root, 1100f, 875f, 200f, 60f,
                "guild_button_secondary", UiText.Get(UiTextIds.COMMON_CANCEL), 24f, JadeDark, out _, out _);
            _timeoutCancelBtn.onClick.AddListener(() => TimeoutCancelClicked?.Invoke());
            _timeoutCancelBtn.gameObject.SetActive(false);

            // 主按钮：[1337, 858, 430, 89]，采用帮会同源鎏金玉绿主按钮
            _primaryBtn = CreateGuildButton("PrimaryQueueBtn", _root, 1337f, 858f, 430f, 89f,
                "guild_button_primary", UiText.Get(UiTextIds.UI_CORELOOP_0177), 31f, ButtonGoldText, out _, out _primaryLabel);
            _primaryBtn.onClick.AddListener(OnPrimaryClicked);

            CreateLabel("FooterRule", _root, 260f, 956f, 1400f, 34f,
                UiText.Get(UiTextIds.UI_RANKED_0203), 20f, InkMuted, TextAlignmentOptions.Center);
        }

        public void SetVisible(bool visible)
        {
            _root.gameObject.SetActive(visible);
        }

        public void SetSelectedTeamSize(uint size)
        {
            if (size >= 1 && size <= 5) _selectedSize = size;
        }

        public uint SelectedTeamSize => _selectedSize;
        public uint SelectedCharacterPresetId => _selectedChar;
        public uint SelectedPetPresetId => _selectedPet;

        public void ContinueWaitingFromTimeout(uint currentQueuedSeconds)
        {
            _waitPromptDismissedAtSec = currentQueuedSeconds + 1u;
        }

        public void Render(
            RankedClient ranked,
            TeamClient team,
            BattleClient battle,
            BattleMatchEntryClient entry,
            PetClient pets,
            string localPlayerName,
            bool gateReady)
        {
            var profile = ranked?.Profile;
            if (profile?.SelectedPresets != null)
            {
                if (profile.SelectedPresets.CharacterPresetId != 0) _selectedChar = profile.SelectedPresets.CharacterPresetId;
                if (profile.SelectedPresets.PetPresetId != 0) _selectedPet = profile.SelectedPresets.PetPresetId;
            }

            // 1. 赛季副标题 & 左栏段位/进度
            if (profile != null && profile.HasSeason)
            {
                var s = profile.CurrentSeason;
                _seasonSubtitle.text = s.State == RankedSeasonState.Settling
                    ? UiText.Format(UiTextIds.UI_RANKED_0204,s.SeasonName)
                    : UiText.Format(UiTextIds.UI_RANKED_0205,s.SeasonName);
                var p = profile.CurrentProgress;
                bool qualified = p?.Qualified == true;
                var tier = p?.CurrentTier ?? RankedTier.Unspecified;
                _rankBadge.sprite = RankBadge(tier);
                _rankTierText.text = RankedFormatting.TierDisplayName(tier, qualified);
                _rankScoreText.text = UiText.Format(UiTextIds.UI_TOURNAMENT_0090,RankedFormatting.FormatRating(p?.RatingCenti ?? 150000L));

                uint valid = p?.ValidMatches ?? 0u;
                _matchesNumText.text = UiText.Format(UiTextIds.UI_RANKED_0042,valid);
                _matchesNextBadge.text = valid >= 12 ? UiText.Get(UiTextIds.UI_RANKED_0206) : UiText.Format(UiTextIds.UI_RANKED_0207,(valid < 4 ? 4 - valid : valid < 8 ? 8 - valid : 12 - valid));
                _matchesNextFooter.text = RankedFormatting.NextMilestoneHint(valid);
                _milestoneStatus[0].text = profile.HasEntitlement(RankedRewardKind.RankedRewardAvatarPattern) ? UiText.Get(UiTextIds.UI_RANKED_0208) : UiText.Get(UiTextIds.UI_RANKED_0209);
                _milestoneStatus[1].text = profile.HasEntitlement(RankedRewardKind.RankedRewardCardBackground) ? UiText.Get(UiTextIds.UI_RANKED_0210) : UiText.Get(UiTextIds.UI_RANKED_0211);
                _milestoneStatus[2].text = profile.HasEntitlement(RankedRewardKind.RankedRewardTalisman) ? UiText.Get(UiTextIds.UI_RANKED_0212) : UiText.Get(UiTextIds.UI_RANKED_0213);
            }
            else
            {
                _seasonSubtitle.text = ranked?.ProfileLoading == true ? UiText.Get(UiTextIds.UI_RANKED_0214) : UiText.Get(UiTextIds.UI_RANKED_0178);
            }

            // 2. 预设卡动态文案（含服务器下发预设表文案 & 玩家实有宝宝/零宠区分）
            string activePetName = ResolveActivePetDisplayName(pets);
            ApplyPresetCards(profile, activePetName, battle?.Phase == BattlePhase.None && ranked?.PresetSaving != true);

            // 3. 队伍与五档人数状态
            bool inTeam = team != null && team.HasTeam;
            uint partySize = inTeam ? (uint)Math.Max(1, team.Snapshot.Members.Count) : 1u;
            bool isMember = inTeam && !team.IsLeader;
            bool teamPresetsReady = !inTeam || team.Snapshot.RankedPresetsAllConfirmed;
            bool queued = battle != null && battle.Phase == BattlePhase.Queued;
            bool preparing = battle != null && battle.Phase == BattlePhase.Preparing;
            if (!queued && _wasQueued) _waitPromptDismissedAtSec = 0u;
            _wasQueued = queued;

            if (!queued && !preparing)
            {
                bool curOpen = profile != null ? profile.IsTeamSizeOpen(_selectedSize) : (_selectedSize == 1u || _selectedSize == 3u);
                bool keepFourChooseFive = inTeam && partySize == 4u && _selectedSize == 5u;
                if (!curOpen && !keepFourChooseFive)
                    _selectedSize = partySize <= 1u ? 1u : 3u;
            }

            for (int i = 0; i < 5; i++)
            {
                uint size = (uint)(i + 1);
                bool selected = size == _selectedSize;
                bool sizeOpen = profile != null ? profile.IsTeamSizeOpen(size) : (size == 1u || size == 3u);
                bool allowFourChooseFive = inTeam && partySize == 4u && size == 5u;
                _sizeImages[i].sprite = LoadGuildApproved(selected ? "guild_tab_selected" : "guild_tab_normal");
                _sizeLabels[i].color = selected ? ButtonGoldText : (sizeOpen ? InkSecondary : InkMuted);
                // 冷启动仅开放 1V1 / 3V3（保留 4 人队点 5V5 的引导提示态），排队/开局期间锁定档位
                _sizeButtons[i].interactable = !queued && !preparing && size >= partySize && (sizeOpen || allowFourChooseFive);
            }

            if (inTeam)
            {
                int confirmed = 0;
                foreach (var m in team.Snapshot.Members) if (m != null && m.RankedPresetConfirmed) confirmed++;
                _teamLeftText.text = UiText.Format(UiTextIds.UI_RANKED_0215,partySize,confirmed,partySize);
                _teamReadyPillText.text = teamPresetsReady ? UiText.Get(UiTextIds.UI_RANKED_0216) : UiText.Get(UiTextIds.UI_RANKED_0217);
                _teamReadyPillText.color = teamPresetsReady ? JadeAccent : BronzeHint;
                _teamConfirmBtn.gameObject.SetActive(true);
                _teamConfirmBtn.interactable = !queued && !preparing && !team.Busy;
                _teamConfirmLabel.text = team.PendingAction == TeamAction.ConfirmRankedPreset ? UiText.Get(UiTextIds.UI_RANKED_0218) : UiText.Get(UiTextIds.UI_RANKED_0189);
            }
            else
            {
                _teamLeftText.text = string.IsNullOrEmpty(localPlayerName) ? UiText.Get(UiTextIds.UI_RANKED_0187) : localPlayerName;
                _teamReadyPillText.text = UiText.Get(UiTextIds.UI_RANKED_0188);
                _teamReadyPillText.color = BronzeHint;
                _teamConfirmBtn.gameObject.SetActive(false);
            }

            // 4. 严格映射 state-layout.json 的 8 态
            bool settling = profile != null && profile.IsSeasonSettling;
            bool fourChooseFive = inTeam && TeamClient.PvpPartySizeForbidden(_selectedSize, partySize);
            var qStatus = battle?.LastQueueStatus;
            uint elapsed = qStatus?.QueuedSeconds ?? 0u;
            uint waitPrompt = qStatus != null && qStatus.WaitPromptSeconds != 0
                ? qStatus.WaitPromptSeconds
                : (profile?.WaitPromptSeconds ?? RankedFormatting.DefaultWaitPromptSeconds);

            _timeoutCancelBtn.gameObject.SetActive(false);
            if (!gateReady || (ranked != null && ranked.ProfileLoading && profile == null))
            {
                ActiveStateKey = "recovering";
                _queueStatusText.text = UiText.Get(UiTextIds.UI_RANKED_0219);
                _queueStatusText.color = BronzeHint;
                _primaryLabel.text = UiText.Get(UiTextIds.UI_RANKED_0220);
                _primaryBtn.interactable = false;
            }
            else if (preparing)
            {
                ActiveStateKey = "matched";
                uint matchedSize = qStatus != null && qStatus.TeamSize != 0 ? qStatus.TeamSize : _selectedSize;
                _queueStatusText.text = UiText.Format(UiTextIds.UI_RANKED_0221,matchedSize,matchedSize);
                _queueStatusText.color = JadeAccent;
                _primaryLabel.text = UiText.Get(UiTextIds.UI_RANKED_0222);
                _primaryBtn.interactable = false;
            }
            else if (battle != null && battle.IsCancellingQueue)
            {
                ActiveStateKey = "cancelling";
                _queueStatusText.text = UiText.Get(UiTextIds.UI_RANKED_0223);
                _queueStatusText.color = BronzeHint;
                _primaryLabel.text = UiText.Get(UiTextIds.UI_RANKED_0224);
                _primaryBtn.interactable = false;
            }
            else if (queued && battle.IsJoinPending)
            {
                ActiveStateKey = "registering";
                _queueStatusText.text = UiText.Get(UiTextIds.UI_RANKED_0225);
                _queueStatusText.color = BronzeHint;
                _primaryLabel.text = UiText.Get(UiTextIds.GAME_BATTLE_0070);
                _primaryBtn.interactable = false;
            }
            else if (queued && elapsed >= waitPrompt && elapsed >= _waitPromptDismissedAtSec)
            {
                ActiveStateKey = "waiting_120_seconds";
                _queueStatusText.text = UiText.Format(UiTextIds.UI_RANKED_0226,RankedFormatting.FormatElapsedClock(elapsed));
                _queueStatusText.color = BronzeHint;
                _primaryLabel.text = UiText.Get(UiTextIds.UI_CORELOOP_0170);
                _primaryBtn.interactable = true;
                _timeoutCancelBtn.gameObject.SetActive(true);
                _timeoutCancelBtn.interactable = entry?.CanCancelNow != false;
            }
            else if (queued)
            {
                ActiveStateKey = "waiting";
                string spread = qStatus != null && qStatus.CurrentRatingSpread > 0 ? UiText.Format(UiTextIds.UI_RANKED_0227,qStatus.CurrentRatingSpread) : "";
                _queueStatusText.text = UiText.Format(UiTextIds.UI_RANKED_0228,RankedFormatting.FormatElapsedClock(elapsed),spread);
                _queueStatusText.color = JadeAccent;
                _primaryLabel.text = UiText.Get(UiTextIds.UI_CORELOOP_0176);
                _primaryBtn.interactable = entry?.CanCancelNow != false;
            }
            else if (fourChooseFive)
            {
                ActiveStateKey = "four_members_choose_five";
                _queueStatusText.text = UiText.Get(UiTextIds.GAME_BATTLE_0068);
                _queueStatusText.color = WarnRed;
                _primaryLabel.text = UiText.Get(UiTextIds.UI_CORELOOP_0177);
                _primaryBtn.interactable = false;
            }
            else
            {
                ActiveStateKey = "idle";
                _primaryLabel.text = UiText.Get(UiTextIds.UI_CORELOOP_0177);
                if (settling)
                {
                    _queueStatusText.text = UiText.Get(UiTextIds.UI_RANKED_0229);
                    _queueStatusText.color = WarnRed;
                    _primaryBtn.interactable = false;
                }
                else if (inTeam && isMember)
                {
                    _queueStatusText.text = teamPresetsReady ? UiText.Get(UiTextIds.UI_RANKED_0230) : UiText.Get(UiTextIds.UI_RANKED_0231);
                    _queueStatusText.color = BronzeHint;
                    _primaryBtn.interactable = false;
                }
                else if (inTeam && !teamPresetsReady)
                {
                    _queueStatusText.text = UiText.Get(UiTextIds.UI_RANKED_0232);
                    _queueStatusText.color = WarnRed;
                    _primaryBtn.interactable = false;
                }
                else if (!string.IsNullOrEmpty(ranked?.LastError))
                {
                    _queueStatusText.text = ranked.LastError;
                    _queueStatusText.color = WarnRed;
                    _primaryBtn.interactable = entry?.CanStartNow != false;
                }
                else
                {
                    _queueStatusText.text = inTeam
                        ? UiText.Format(UiTextIds.UI_RANKED_0233,_selectedSize,_selectedSize)
                        : UiText.Format(UiTextIds.UI_RANKED_0234,_selectedSize,_selectedSize);
                    _queueStatusText.color = InkMuted;
                    _primaryBtn.interactable = entry?.CanStartNow != false;
                }
            }
        }

        private void ApplyPresetCards(RankedProfileSnapshot profile, string activePetName, bool interactable)
        {
            var serverChars = profile?.CharacterPresets;
            for (int i = 0; i < _charCards.Length; i++)
            {
                var card = _charCards[i];
                var pv = FindPreset(serverChars, card.PresetId);
                if (pv != null)
                {
                    card.Title.text = RankedFormatting.CharacterPresetTitle(pv.PresetId, pv.Name);
                    if (!string.IsNullOrEmpty(pv.RoleTag)) card.Sub.text = pv.RoleTag;
                }
                bool selected = card.PresetId == _selectedChar;
                card.Bg.sprite = LoadGuildApproved(selected ? "guild_row_self" : "guild_row_normal");
                card.CheckMark.gameObject.SetActive(selected);
                card.Title.color = selected ? JadeSelected : InkSecondary;
                card.Button.interactable = interactable;
            }

            var serverPets = profile?.PetPresets;
            for (int i = 0; i < _petCards.Length; i++)
            {
                var card = _petCards[i];
                var pv = FindPreset(serverPets, card.PresetId);
                string tacticName = RankedFormatting.PetPresetTitle(card.PresetId, pv?.Name);
                string species = !string.IsNullOrEmpty(activePetName)
                    ? activePetName
                    : RankedFormatting.PetDefaultSpeciesName(card.PresetId);
                card.Title.text = $"{tacticName} · {species}";
                if (pv != null && !string.IsNullOrEmpty(pv.RoleTag))
                    card.Sub.text = string.IsNullOrEmpty(activePetName) ? UiText.Format(UiTextIds.UI_RANKED_0235,pv.RoleTag) : pv.RoleTag;
                bool selected = card.PresetId == _selectedPet;
                card.Bg.sprite = LoadGuildApproved(selected ? "guild_row_self" : "guild_row_normal");
                card.CheckMark.gameObject.SetActive(selected);
                card.Title.color = selected ? JadeSelected : InkSecondary;
                card.Button.interactable = interactable;
            }
        }

        private PresetCardView BuildPresetCard(string name, float x, float y, uint presetId,
            Sprite portraitSprite, string titleText, string subText, Action onClick)
        {
            var btn = CreateGuildButton(name, _root, x, y, 345f, 114f,
                "guild_row_normal", "", 18f, Color.clear, out var bg, out _);
            btn.onClick.AddListener(() => onClick?.Invoke());
            var portrait = QdaoUguiFactory.CreateImage(name + "_Portrait", btn.transform, 22f, 19f, 76f, 76f, portraitSprite);
            portrait.preserveAspect = true;
            if (portrait.sprite == null)
            {
                portrait.color = SeasonEconomyUiArt.BattleArenaJade;
                CreateLabel(name + "_Glyph", portrait.transform, 0f, 0f, 76f, 76f,
                    titleText.Length > 0 ? titleText.Substring(0, 1) : UiText.Get(UiTextIds.UI_GAMEPLAY_0969), 32f, GoldCream, TextAlignmentOptions.Center, bold: true);
            }
            var title = CreateLabel(name + "_Title", btn.transform, 114f, 18f, 190f, 38f, titleText, 26f, InkSecondary, bold: true);
            var sub = CreateLabel(name + "_Sub", btn.transform, 114f, 58f, 214f, 32f, subText, 19f, InkMuted);
            var check = CreateGuildArt(name + "_Check", btn.transform, 304f, 14f, 28f, 28f, "guild_self_mark", preserveAspect: true);
            check.gameObject.SetActive(false);
            return new PresetCardView
            {
                PresetId = presetId, Button = btn, Bg = bg, Portrait = portrait,
                CheckMark = check, Title = title, Sub = sub,
            };
        }

        private void SelectPreset(uint charId, uint petId)
        {
            _selectedChar = charId;
            _selectedPet = petId;
            PresetSelected?.Invoke(charId, petId);
        }

        private void OnPrimaryClicked()
        {
            PrimaryActionClicked?.Invoke();
        }

        private static RankedPresetView FindPreset(IReadOnlyList<RankedPresetView> list, uint id)
        {
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].PresetId == id) return list[i];
            }
            return null;
        }

        private static string ResolveActivePetDisplayName(PetClient pets)
        {
            var list = pets?.Pets;
            if (list == null || list.ActivePetId == 0) return string.Empty;
            foreach (var p in list.Pets)
            {
                if (p != null && p.PetId == list.ActivePetId)
                    return !string.IsNullOrEmpty(p.Name) ? p.Name : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0141);
            }
            return string.Empty;
        }
    }
}
