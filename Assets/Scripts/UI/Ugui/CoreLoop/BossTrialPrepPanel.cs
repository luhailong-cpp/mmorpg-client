using System.Collections.Generic;
using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Team;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.Team;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.CoreLoop
{
    /// <summary>根据权威试炼卡片渲染首领和对应难度入口。</summary>
    public sealed class BossTrialPrepPanel : MonoBehaviour
    {
        private const string MasterRoot = "UI/Ugui/CoreLoopV2/Master1to1";
        private const float MasterW = 1920f;
        private const float MasterH = 1080f;

        private CoreGameplayUiRoot _root;
        private CoreGameplayLoopClient _core;
        private GameClient _game;
        private TeamClient _observedTeam;
        private ulong _observedTeamSerial;
        private bool _observedTeamFresh;
        private int _selectedIndex;
        private bool _selectedHard;

        public bool IsVisible => gameObject.activeSelf;

        public void Initialize(CoreGameplayUiRoot root, CoreGameplayLoopClient core, GameClient game)
        {
            _root = root;
            _core = core;
            _game = game;
            Refresh();
            Hide();
        }

        public void Show()
        {
            if (IsVisible) return;
            gameObject.SetActive(true);
            PreBattleLoadoutQuickBar.EnsureRequested(_game?.Features);
            Refresh();
        }
        public void Hide() => gameObject.SetActive(false);

        private void Update()
        {
            if (!IsVisible) return;
            var team = CurrentTeam();
            ulong serial = team?.ViewSerial ?? 0ul;
            bool fresh = team?.HasFreshView == true && team.ServiceAvailable;
            if (object.ReferenceEquals(team, _observedTeam) && serial == _observedTeamSerial &&
                fresh == _observedTeamFresh) return;
            _observedTeam = team;
            _observedTeamSerial = serial;
            _observedTeamFresh = fresh;
            Refresh();
        }

        public void Refresh()
        {
            if (_root == null || _core == null) return;
            var cards = _core.BuildBossTrialsV2();
            if (cards == null) return;
            if (_selectedIndex >= cards.Count) _selectedIndex = 0;
            if (cards.Count > 0)
            {
                if (cards[_selectedIndex].IsHardOnly) _selectedHard = true;
                else if (_selectedHard && !cards[_selectedIndex].HardUnlocked) _selectedHard = false;
            }

            CoreLoopUiArt.Clear(transform);
            if (TryRenderMaster1to1(cards)) return;

            CoreLoopUiArt.Frame(transform, UiText.Get(UiTextIds.UI_CORELOOP_0030), _root.OpenHub);
            SeasonEconomyUiArt.DrawSeasonLobbyTabs(transform, 0,
                _root.OpenBossTrials, _root.OpenRotations, _root.OpenFormalPvp);
            var weeklyAffix = _core.BuildCurrentBossTrialWeeklyAffix();
            if (weeklyAffix != null)
            {
                CoreLoopUiArt.Image("WeeklyAffixBar", transform, 286, 260, 1434, 78, "hud-strip",
                    new Color(.96f, .93f, .84f, .94f), raycast: false);
                var affixIcon = CoreLoopUiArt.LoadV2("icon_weekly_affix_" + weeklyAffix.ElementKey);
                float textX = 304f;
                if (affixIcon != null)
                {
                    var img = QdaoUguiFactory.CreateImage("WeeklyAffixIcon", transform, 298, 273, 52, 52, affixIcon, false);
                    img.preserveAspect = true;
                    textX = 360f;
                }
                string resetSuffix = string.IsNullOrEmpty(weeklyAffix.ResetCountdownText)
                    ? UiText.Get(UiTextIds.UI_CORELOOP_0031)
                    : UiText.Format(UiTextIds.UI_CORELOOP_0032,weeklyAffix.ResetCountdownText);
                var affixHead = CoreLoopUiArt.Text("WeeklyAffixHead", transform, textX, 264, 1708f - textX, 32,
                    UiText.Format(UiTextIds.UI_CORELOOP_0033,weeklyAffix.Title,resetSuffix),
                    21, CoreLoopUiArt.DeepJade, true, false);
                affixHead.enableAutoSizing = true; affixHead.fontSizeMin = 14f; affixHead.fontSizeMax = 21f;
                var affixBody = CoreLoopUiArt.Text("WeeklyAffixBody", transform, textX, 298, 1708f - textX, 34,
                    UiText.Format(UiTextIds.UI_CORELOOP_0034,weeklyAffix.BoonText,weeklyAffix.ChallengeText,weeklyAffix.RecommendedLoadoutHint),
                    18, CoreLoopUiArt.Ink, false, false);
                affixBody.enableAutoSizing = true; affixBody.fontSizeMin = 13f; affixBody.fontSizeMax = 18f;
            }
            else
            {
                CoreLoopUiArt.Text("Intro", transform, 290, 275, 1410, 55,
                    UiText.Get(UiTextIds.UI_CORELOOP_0035), 28,
                    CoreLoopUiArt.Muted, false, true);
            }
            int claimable = _game?.TrialJournal?.ClaimableMilestoneCount ?? 0;
            string journalLabel = claimable > 0 ? UiText.Format(UiTextIds.UI_CORELOOP_0036,claimable) : UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0078);
            CoreLoopUiArt.Button("OpenTrialJournal", transform, 1740, 268, 420, 56,
                journalLabel, _root.OpenTrialJournal, true, claimable > 0, 24);

            bool compactFive = cards.Count >= 5;
            float startX = compactFive ? 286f : 320f;
            float stepX = compactFive ? 404f : 475f;
            float cardW = compactFive ? 386f : 400f;
            float innerW = cardW - 50f;
            float intentX1 = cardW - 118f;
            float intentX2 = cardW - 70f;

            for (int i = 0; i < cards.Count; ++i)
            {
                var card = cards[i];
                if (card == null) continue;
                float x = startX + i * stepX;
                bool selected = i == _selectedIndex;
                var cardSprite = SeasonEconomyUiArt.LoadControl(selected ? "card_trial_selected" : "card_trial_normal");
                if (cardSprite != null)
                    SeasonEconomyUiArt.CreateSlicedOrSimple(transform, "BossCard" + i, x, 345, cardW, 488, cardSprite, CoreLoopUiArt.Ivory);
                else
                    CoreLoopUiArt.Card(transform, "BossCard" + i, x, 345, cardW, 488, selected);
                bool isDualGuard = card.BossTrialKind == CoreGameplayLoopModels.BossTrialKindDualGuard;
                var bossAvatar = (isDualGuard ? SeasonEconomyUiArt.LoadCanonicalBossAvatar("boss_avatar_dual_guard") : null)
                    ?? (isDualGuard ? CoreLoopUiArt.LoadV2("boss_dual_guard_avatar") : null)
                    ?? SeasonEconomyUiArt.LoadIcon(SeasonEconomyUiArt.BossAvatarIconKey(card.BossTrialKind))
                    ?? (isDualGuard ? SeasonEconomyUiArt.LoadIcon("boss_break_avatar") : null);
                if (bossAvatar != null)
                {
                    var portrait = QdaoUguiFactory.CreateImage("BossPortrait" + i, transform, x + 22, 374, 106, 106, bossAvatar, false);
                    portrait.preserveAspect = true;
                }
                else
                {
                    CoreLoopUiArt.Image("BossPortrait" + i, transform, x + 22, 374, 106, 106,
                        BossIllustrationKey(card.BossTrialKind), new Color(.82f, .9f, .82f, .9f));
                }
                var hardOnlySeal = isDualGuard && card.IsHardOnly ? CoreLoopUiArt.LoadV2("badge_hard_only_seal") : null;
                if (hardOnlySeal != null)
                {
                    var seal = QdaoUguiFactory.CreateImage("HardOnlySeal" + i, transform, x + cardW - 113f, 352, 96, 33,
                        hardOnlySeal, false);
                    seal.preserveAspect = true;
                }
                float nameY = hardOnlySeal != null ? 385f : 376f;
                float nameH = hardOnlySeal != null ? 62f : 64f;
                CoreLoopUiArt.Text("BossName" + i, transform, x + 136, nameY, cardW - 150f, nameH,
                    card.BossName, compactFive ? 24 : 27, CoreLoopUiArt.DeepJade, true, true);
                CoreLoopUiArt.Badge(transform, "GuardTag" + i, x + 136, 448, cardW - 154f,
                    card.GuardTag, CoreLoopUiArt.Ink);
                CoreLoopUiArt.Text("Mechanic" + i, transform, x + 25, 512, innerW, 105,
                    card.CoreMechanicSummary, 20, CoreLoopUiArt.Ink, false, true);
                CoreLoopUiArt.Text("CounterLabel" + i, transform, x + 25, 620, innerW - 110f, 30,
                    UiText.Get(UiTextIds.UI_CORELOOP_0037), 22, CoreLoopUiArt.Gold, true);
                SeasonEconomyUiArt.BossCardIntentIcons(card.BossTrialKind, out string primaryIntent, out string secondaryIntent);
                var intent1 = QdaoUguiFactory.CreateImage("BossIntentPrimary" + i, transform, x + intentX1, 612, 42, 42,
                    SeasonEconomyUiArt.LoadIcon(primaryIntent), false);
                intent1.preserveAspect = true;
                intent1.gameObject.SetActive(intent1.sprite != null);
                var intent2 = QdaoUguiFactory.CreateImage("BossIntentSecondary" + i, transform, x + intentX2, 612, 42, 42,
                    SeasonEconomyUiArt.LoadIcon(secondaryIntent), false);
                intent2.preserveAspect = true;
                intent2.gameObject.SetActive(intent2.sprite != null);
                CoreLoopUiArt.Text("Counter" + i, transform, x + 25, 656, innerW, 88,
                    card.CounterHint, 19, CoreLoopUiArt.Muted, false, true);

                int index = i;
                if (card.IsHardOnly)
                {
                    CoreLoopUiArt.Button("Hard" + i, transform, x + 18, 760, cardW - 36f, 61,
                        card.HardUnlocked ? UiText.Format(UiTextIds.UI_CORELOOP_0038,card.HardRewardUnits) : UiText.Format(UiTextIds.UI_CORELOOP_0039,card.HardRewardUnits),
                        () => Select(index, true), card.HardUnlocked, selected && _selectedHard, 20);
                    if (!card.HardUnlocked)
                    {
                        var hint = QdaoUguiFactory.CreateHitButton("HardHint" + i,
                            transform, x + 18, 760, cardW - 36f, 61);
                        hint.onClick.AddListener(() => _root.ShowToast(card.HardLockHint));
                    }
                }
                else
                {
                    float btnW = (cardW - 50f) * 0.5f;
                    CoreLoopUiArt.Button("Normal" + i, transform, x + 18, 760, btnW, 61,
                        UiText.Get(UiTextIds.UI_CORELOOP_0040) + card.NormalRewardUnits,
                        () => Select(index, false), true, selected && !_selectedHard, 20);
                    CoreLoopUiArt.Button("Hard" + i, transform, x + 32f + btnW, 760, btnW, 61,
                        card.HardUnlocked ? UiText.Get(UiTextIds.UI_CORELOOP_0041) + card.HardRewardUnits : UiText.Get(UiTextIds.UI_CORELOOP_0041) + card.HardRewardUnits + UiText.Get(UiTextIds.UI_CORELOOP_0042),
                        () => Select(index, true), card.HardUnlocked, selected && _selectedHard, 20);
                    if (!card.HardUnlocked)
                    {
                        var hint = QdaoUguiFactory.CreateHitButton("HardHint" + i,
                            transform, x + 32f + btnW, 760, btnW, 61);
                        hint.onClick.AddListener(() => _root.ShowToast(card.HardLockHint));
                    }
                }
            }

            if (cards.Count == 0) return;
            var selectedCard = cards[_selectedIndex];
            uint selectedDungeon = _selectedHard ? selectedCard.HardDungeonId : selectedCard.NormalDungeonId;
            bool difficultyUnlocked = !_selectedHard || selectedCard.HardUnlocked;
            var team = CurrentTeam();
            bool teamReady = team?.HasFreshView == true && team.ServiceAvailable;
            bool hasTeam = teamReady && team.HasTeam;
            int partySize = hasTeam ? team.Snapshot.Members.Count : 1;
            bool canLead = teamReady && (!hasTeam || team.IsLeader) && selectedDungeon != 0u && difficultyUnlocked;
            string enterLabel = !difficultyUnlocked ? UiText.Get(UiTextIds.UI_CORELOOP_0043)
                : !teamReady ? UiText.Get(UiTextIds.UI_CORELOOP_0044)
                : hasTeam && !team.IsLeader ? UiText.Get(UiTextIds.UI_CORELOOP_0045)
                : hasTeam ? UiText.Format(UiTextIds.UI_CORELOOP_0046,partySize)
                : UiText.Get(UiTextIds.UI_CORELOOP_0047);
            string teamHint = !difficultyUnlocked ? selectedCard.HardLockHint
                : !teamReady ? UiText.Get(UiTextIds.UI_CORELOOP_0048)
                : hasTeam ? UiText.Format(UiTextIds.UI_CORELOOP_0051,partySize,team.Snapshot.Capacity,(team.IsLeader ? UiText.Get(UiTextIds.UI_CORELOOP_0049) : UiText.Get(UiTextIds.UI_CORELOOP_0050)))
                : UiText.Get(UiTextIds.UI_CORELOOP_0052);
            var tradableIcon = QdaoUguiFactory.CreateImage("RewardTradableBadge", transform, 366, 844, 40, 40,
                SeasonEconomyUiArt.LoadIcon("badge_tradable_tag"), false);
            tradableIcon.preserveAspect = true;
            tradableIcon.gameObject.SetActive(tradableIcon.sprite != null);
            CoreLoopUiArt.Text("RewardRule", transform, tradableIcon.sprite != null ? 414 : 366, 840, 1296, 42,
                selectedCard.IsHardOnly
                    ? UiText.Get(UiTextIds.UI_CORELOOP_0053)
                    : _selectedHard
                        ? UiText.Get(UiTextIds.UI_CORELOOP_0054)
                        : UiText.Get(UiTextIds.UI_CORELOOP_0055), 22, CoreLoopUiArt.Muted);
            PreBattleLoadoutQuickBar.RenderForFeatures(
                transform, "BossTrialLoadoutQuickBar", 366f, 890f, 1342f, 62f,
                _game?.Features, _game?.Battle?.Phase ?? BattlePhase.None, _root.ShowToast);
            CoreLoopUiArt.Button("EnterTrial", transform, 1740, 834, 420, 80,
                enterLabel, () => _core.EnterBossTrial(selectedDungeon), canLead, true, 28, "btn_primary_gold");
            CoreLoopUiArt.Text("PartyStatus", transform, 1740, 919, 420, 35,
                teamHint, 20, teamReady && difficultyUnlocked ? CoreLoopUiArt.Muted : CoreLoopUiArt.Warning,
                false, false, TextAlignmentOptions.Center);
        }

        private TeamClient CurrentTeam()
        {
            var team = TeamUiRoot.Instance?.Client;
            return _game != null && team != null && team.PlayerId == _game.PlayerId ? team : null;
        }

        private void Select(int index, bool hard)
        {
            var cards = _core.BuildBossTrialsV2();
            if (cards == null || index < 0 || index >= cards.Count) return;
            if (cards[index].IsHardOnly) hard = true;
            if (hard && !cards[index].HardUnlocked)
            {
                _root.ShowToast(cards[index].HardLockHint);
                return;
            }
            _selectedIndex = index;
            _selectedHard = hard;
            Refresh();
        }

        private static string BossIllustrationKey(uint bossTrialKind)
        {
            // 本映射只选择交接中已确认的三张首领插画；机制、难度与入口 ID 均由 card 决定。
            switch (bossTrialKind)
            {
                case 1u:
                case 2u: return "boss-break";
                case 3u: return "boss-barrier";
                case 4u: return "boss-venom";
                default: return "badge";
            }
        }

        private static int BossMasterArtIndex(uint bossTrialKind, int fallbackIndex) => bossTrialKind switch
        {
            1u => 0,
            2u => 1,
            3u => 2,
            4u => 3,
            _ => fallbackIndex >= 0 && fallbackIndex < 4 ? fallbackIndex : 0,
        };

        /// <summary>
        /// 1:1 同源母图还原（01-season-boss-trials.png 1920×1080 原像素装配，静态区 0 差，
        /// 完整保留左侧三页签、每周词缀、试炼志入口、全首领/双卫第5首领、普通/困难切换、队伍状态、战前换装条与开战回调）。
        /// </summary>
        private bool TryRenderMaster1to1(IReadOnlyList<BossTrialCardView> cards)
        {
            var frame = QdaoMaster1to1.MountMasterFrame(
                transform, "BossTrialMasterRoot", MasterRoot, "boss_trials_shell_empty", MasterW, MasterH, out _);
            if (frame == null) return false;

            // 1. 顶部居中玉匾主副标题 + 右上关闭钮热区
            QdaoMaster1to1.CreateStyledText(frame, "TitleMain", UiText.Get(UiTextIds.UI_CORELOOP_0071),
                804f, 68f, 312f, 64f, 44f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 24f);
            QdaoMaster1to1.CreateStyledText(frame, "TitleSub", UiText.Get(UiTextIds.UI_CORELOOP_0030),
                876f, 138f, 168f, 32f, 20f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 13f);
            var closeBtn = QdaoUguiFactory.CreateHitButton("CloseBossTrials", frame, 1764f, 64f, 96f, 96f);
            closeBtn.onClick.AddListener(_root.OpenHub);

            // 2. 左侧同源三页签（图标与玉质页签底板锁定在母壳上，点击热区与本地化标题原位叠加）
            var tab0 = QdaoUguiFactory.CreateHitButton("SeasonTab_0", frame, 80f, 200f, 256f, 100f);
            tab0.onClick.AddListener(_root.OpenBossTrials);
            QdaoMaster1to1.CreateStyledText(tab0.transform, "SeasonTabLabel_0", UiText.Get(UiTextIds.UI_CORELOOP_0078),
                102f, 24f, 144f, 52f, 28f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Primary,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 16f);

            var tab1 = QdaoUguiFactory.CreateHitButton("SeasonTab_1", frame, 92f, 322f, 238f, 92f);
            tab1.onClick.AddListener(_root.OpenRotations);
            QdaoMaster1to1.CreateStyledText(tab1.transform, "SeasonTabLabel_1", UiText.Get(UiTextIds.UI_SEASONECONOMYUIART_0001),
                88f, 22f, 140f, 48f, 26f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 15f);

            var tab2 = QdaoUguiFactory.CreateHitButton("SeasonTab_2", frame, 92f, 444f, 238f, 92f);
            tab2.onClick.AddListener(_root.OpenFormalPvp);
            QdaoMaster1to1.CreateStyledText(tab2.transform, "SeasonTabLabel_2", UiText.Get(UiTextIds.UI_CORELOOP_0081),
                88f, 22f, 140f, 48f, 26f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 15f);

            // 3. 中部标题 + 试炼志按钮 + 每周词缀/说明行
            QdaoMaster1to1.CreateStyledText(frame, "CenterHeading", UiText.Get(UiTextIds.UI_CORELOOP_0030),
                384f, 166f, 440f, 52f, 36f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 22f);

            int claimable = _game?.TrialJournal?.ClaimableMilestoneCount ?? 0;
            string journalLabel = claimable > 0 ? UiText.Format(UiTextIds.UI_CORELOOP_0036, claimable) : UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0078);
            CoreLoopUiArt.Button("OpenTrialJournal", frame, 868f, 170f, 280f, 46f,
                journalLabel, _root.OpenTrialJournal, true, claimable > 0, 20f);

            var weeklyAffix = _core.BuildCurrentBossTrialWeeklyAffix();
            if (weeklyAffix != null)
            {
                string resetSuffix = string.IsNullOrEmpty(weeklyAffix.ResetCountdownText)
                    ? UiText.Get(UiTextIds.UI_CORELOOP_0031)
                    : UiText.Format(UiTextIds.UI_CORELOOP_0032, weeklyAffix.ResetCountdownText);
                string affixLine = UiText.Format(UiTextIds.UI_CORELOOP_0033, weeklyAffix.Title, resetSuffix)
                    + " · " + UiText.Format(UiTextIds.UI_CORELOOP_0034, weeklyAffix.BoonText, weeklyAffix.ChallengeText, weeklyAffix.RecommendedLoadoutHint);
                QdaoMaster1to1.CreateStyledText(frame, "WeeklyAffixLine", affixLine,
                    384f, 222f, 764f, 58f, 17f, CoreLoopUiArt.Ink, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.MidlineLeft, wrap: true, autoSize: true, minFontSize: 12f);
            }
            else
            {
                QdaoMaster1to1.CreateStyledText(frame, "Intro", UiText.Get(UiTextIds.UI_CORELOOP_0035),
                    384f, 226f, 764f, 44f, 21f, CoreLoopUiArt.Muted, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 14f);
            }

            // 4. 中部 2×2 同源首领大卡（完整支持前 4 位首领 1:1 卡图 + 第 5 位双卫特殊首领入口）
            Rect[] cardRects =
            {
                new Rect(352f, 294f, 396f, 344f),
                new Rect(758f, 294f, 396f, 344f),
                new Rect(352f, 650f, 396f, 344f),
                new Rect(758f, 650f, 396f, 344f),
            };
            var selectedOverlaySprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, "boss_card_selected_overlay");
            int gridCount = System.Math.Min(cards.Count, 4);
            for (int i = 0; i < gridCount; ++i)
            {
                var card = cards[i];
                if (card == null) continue;
                var cr = cardRects[i];
                int artIdx = BossMasterArtIndex(card.BossTrialKind, i);
                var cardSprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, "boss_card_" + artIdx);
                int capturedIndex = i;
                var cardBtn = QdaoUguiFactory.CreateArtButton("BossCard" + i, frame, cr.x, cr.y, cr.width, cr.height, cardSprite, out var cardImg);
                cardImg.type = Image.Type.Simple;
                cardImg.color = Color.white;
                cardBtn.onClick.AddListener(() => Select(capturedIndex, card.IsHardOnly || (_selectedHard && card.HardUnlocked)));

                if (i == _selectedIndex && selectedOverlaySprite != null)
                {
                    var ring = QdaoUguiFactory.CreateImage("BossCardSelectedRing" + i, cardBtn.transform,
                        0f, 0f, cr.width, cr.height, selectedOverlaySprite, false);
                    ring.type = Image.Type.Simple;
                    ring.color = Color.white;
                }

                QdaoMaster1to1.CreateStyledText(cardBtn.transform, "BossName" + i, card.BossName,
                    92f, 224f, 212f, 36f, 26f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 16f);
                QdaoMaster1to1.CreateStyledText(cardBtn.transform, "Mechanic" + i, card.CoreMechanicSummary,
                    20f, 272f, 356f, 54f, 18f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.Center, wrap: true, autoSize: true, minFontSize: 12f);
            }

            // 第 5 位及以上特殊首领（如双卫仅困难首领）：放于左侧栏下方净宣纸处，零挤压 2×2 原图构图
            for (int i = 4; i < cards.Count; ++i)
            {
                var extraCard = cards[i];
                if (extraCard == null) continue;
                int capturedIndex = i;
                bool extraSelected = _selectedIndex == i;
                float ey = 564f + (i - 4) * 96f;
                CoreLoopUiArt.Button("BossCard" + i, frame, 94f, ey, 234f, 82f,
                    extraCard.BossName, () => Select(capturedIndex, true), true, extraSelected, 20f);
            }

            if (cards.Count == 0) return true;
            var selectedCard = cards[_selectedIndex];
            bool isDualGuard = selectedCard.BossTrialKind == CoreGameplayLoopModels.BossTrialKindDualGuard;

            // 5. 右侧详情栏：顶部选中首领名牌 + 圆形精绘立绘 + 机制与克制说明
            QdaoMaster1to1.CreateStyledText(frame, "SelectedBossTitle", selectedCard.BossName,
                1264f, 170f, 272f, 54f, 29f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 17f);

            Sprite showcaseSprite = isDualGuard
                ? (SeasonEconomyUiArt.LoadCanonicalBossAvatar("boss_avatar_dual_guard") ?? CoreLoopUiArt.LoadV2("boss_dual_guard_avatar"))
                : QdaoMaster1to1.LoadOptionalSprite(MasterRoot, "boss_showcase_" + BossMasterArtIndex(selectedCard.BossTrialKind, _selectedIndex));
            if (showcaseSprite != null)
            {
                var scImg = QdaoUguiFactory.CreateImage("SelectedBossShowcase", frame, 1188f, 230f, 256f, 174f, showcaseSprite, false);
                scImg.type = Image.Type.Simple;
                scImg.preserveAspect = isDualGuard;
                scImg.color = Color.white;
            }

            QdaoMaster1to1.CreateStyledText(frame, "RightMechHeader", UiText.Get(UiTextIds.UI_CORELOOP_0037),
                1474f, 248f, 144f, 36f, 22f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);
            string detailBody = $"◇ {selectedCard.GuardTag}\n◇ {selectedCard.CoreMechanicSummary}\n◇ {selectedCard.CounterHint}";
            QdaoMaster1to1.CreateStyledText(frame, "RightMechBody", detailBody,
                1462f, 290f, 346f, 114f, 17f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.TopLeft, wrap: true, autoSize: true, minFontSize: 12f);

            // 6. 右侧难度选择（普通 / 困难同源双态行卡，选中态自带翠玉边+对勾）
            QdaoMaster1to1.CreateStyledText(frame, "DiffHeading", UiText.Get(UiTextIds.UI_CORELOOP_0040).TrimEnd(' ', '·', '+'),
                1222f, 410f, 220f, 38f, 24f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);

            var rowSelSprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, "diff_row_selected");
            var rowNrmSprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, "diff_row_normal");

            // 普通行（若为仅困难首领则置灰不可选）
            bool normalSelected = !_selectedHard && !selectedCard.IsHardOnly;
            var normalBtn = QdaoUguiFactory.CreateArtButton("Normal" + _selectedIndex, frame, 1192f, 456f, 616f, 94f,
                normalSelected ? rowSelSprite : rowNrmSprite, out var normalImg);
            normalImg.type = Image.Type.Simple;
            normalImg.color = selectedCard.IsHardOnly ? new Color(0.82f, 0.82f, 0.80f, 0.65f) : Color.white;
            normalBtn.interactable = !selectedCard.IsHardOnly;
            normalBtn.onClick.AddListener(() => Select(_selectedIndex, false));
            QdaoMaster1to1.CreateStyledText(normalBtn.transform, "NormalTag", UiText.Get(UiTextIds.UI_CORELOOP_0040),
                96f, 26f, 84f, 42f, 24f, normalSelected ? QdaoUguiTheme.GuildTabCream : QdaoUguiTheme.GuildRichInk,
                QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);
            string normalDesc = selectedCard.IsHardOnly
                ? UiText.Get(UiTextIds.UI_CORELOOP_0053)
                : $"{UiText.Get(UiTextIds.UI_CORELOOP_0040)}+{selectedCard.NormalRewardUnits} · {UiText.Get(UiTextIds.UI_CORELOOP_0055)}";
            QdaoMaster1to1.CreateStyledText(normalBtn.transform, "NormalDesc", normalDesc,
                238f, 14f, 314f, 66f, 18f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.MidlineLeft, wrap: true, autoSize: true, minFontSize: 12f);

            // 困难行（未解锁时点按弹出 HardLockHint 提示）
            bool hardSelected = _selectedHard || selectedCard.IsHardOnly;
            var hardBtn = QdaoUguiFactory.CreateArtButton("Hard" + _selectedIndex, frame, 1192f, 558f, 616f, 94f,
                hardSelected ? rowSelSprite : rowNrmSprite, out var hardImg);
            hardImg.type = Image.Type.Simple;
            hardImg.color = selectedCard.HardUnlocked ? Color.white : new Color(0.88f, 0.86f, 0.82f, 0.85f);
            hardBtn.onClick.AddListener(() => Select(_selectedIndex, true));
            QdaoMaster1to1.CreateStyledText(hardBtn.transform, "HardTag", UiText.Get(UiTextIds.UI_CORELOOP_0041),
                96f, 26f, 84f, 42f, 24f, hardSelected ? QdaoUguiTheme.GuildTabCream : QdaoUguiTheme.GuildRichInk,
                QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);
            string hardDesc = selectedCard.HardUnlocked
                ? UiText.Format(UiTextIds.UI_CORELOOP_0038, selectedCard.HardRewardUnits) + " · " + UiText.Get(UiTextIds.UI_CORELOOP_0054)
                : UiText.Format(UiTextIds.UI_CORELOOP_0039, selectedCard.HardRewardUnits);
            QdaoMaster1to1.CreateStyledText(hardBtn.transform, "HardDesc", hardDesc,
                238f, 14f, 314f, 66f, 18f, selectedCard.HardUnlocked ? QdaoUguiTheme.GuildRichInk : CoreLoopUiArt.Warning,
                QdaoUiTypographyRole.Body, TextAlignmentOptions.MidlineLeft, wrap: true, autoSize: true, minFontSize: 12f);

            // 7. 队伍状态 + 掉落奖励说明 + 战前快速换装条 + 底部雕花主按钮
            uint selectedDungeon = _selectedHard ? selectedCard.HardDungeonId : selectedCard.NormalDungeonId;
            bool difficultyUnlocked = !_selectedHard || selectedCard.HardUnlocked;
            var team = CurrentTeam();
            bool teamReady = team?.HasFreshView == true && team.ServiceAvailable;
            bool hasTeam = teamReady && team.HasTeam;
            int partySize = hasTeam ? team.Snapshot.Members.Count : 1;
            bool canLead = teamReady && (!hasTeam || team.IsLeader) && selectedDungeon != 0u && difficultyUnlocked;
            string enterLabel = !difficultyUnlocked ? UiText.Get(UiTextIds.UI_CORELOOP_0043)
                : !teamReady ? UiText.Get(UiTextIds.UI_CORELOOP_0044)
                : hasTeam && !team.IsLeader ? UiText.Get(UiTextIds.UI_CORELOOP_0045)
                : hasTeam ? UiText.Format(UiTextIds.UI_CORELOOP_0046, partySize)
                : UiText.Get(UiTextIds.UI_CORELOOP_0047);
            string teamHint = !difficultyUnlocked ? selectedCard.HardLockHint
                : !teamReady ? UiText.Get(UiTextIds.UI_CORELOOP_0048)
                : hasTeam ? UiText.Format(UiTextIds.UI_CORELOOP_0051, partySize, team.Snapshot.Capacity, (team.IsLeader ? UiText.Get(UiTextIds.UI_CORELOOP_0049) : UiText.Get(UiTextIds.UI_CORELOOP_0050)))
                : UiText.Get(UiTextIds.UI_CORELOOP_0052);

            QdaoMaster1to1.CreateStyledText(frame, "PartyStatus", teamHint,
                1310f, 666f, 496f, 58f, 19f, teamReady && difficultyUnlocked ? QdaoUguiTheme.GuildRichInk : CoreLoopUiArt.Warning,
                QdaoUiTypographyRole.Body, TextAlignmentOptions.MidlineLeft, wrap: true, autoSize: true, minFontSize: 13f);

            string rewardRule = selectedCard.IsHardOnly ? UiText.Get(UiTextIds.UI_CORELOOP_0053)
                : _selectedHard ? UiText.Get(UiTextIds.UI_CORELOOP_0054) : UiText.Get(UiTextIds.UI_CORELOOP_0055);
            QdaoMaster1to1.CreateStyledText(frame, "RewardRule", rewardRule,
                1264f, 738f, 542f, 40f, 18f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 13f);

            QdaoMaster1to1.CreateMasterButton(frame, "EnterTrial", enterLabel,
                1274f, 890f, 442f, 112f, MasterRoot, "btn_primary_ornate",
                () => _core.EnterBossTrial(selectedDungeon), primary: true, fontSize: 38f, enabled: canLead);

            PreBattleLoadoutQuickBar.RenderForFeatures(
                frame, "BossTrialLoadoutQuickBar", 352f, 998f, 800f, 44f,
                _game?.Features, _game?.Battle?.Phase ?? BattlePhase.None, _root.ShowToast);
            return true;
        }
    }
}
