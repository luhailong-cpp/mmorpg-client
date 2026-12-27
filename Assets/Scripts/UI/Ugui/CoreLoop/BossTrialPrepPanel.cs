using System.Collections.Generic;
using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Onboarding;
using MmorpgClient.Game.Team;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.Team;
using MmorpgClient.UI.Ugui.TeamStyle;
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

        public void FocusNormalBossKind(uint bossTrialKind)
        {
            var cards = _core?.BuildBossTrialsV2();
            int targetIndex = 0;
            if (cards != null)
            {
                for (int i = 0; i < cards.Count; i++)
                {
                    var card = cards[i];
                    if (card != null && !card.IsHardOnly && card.BossTrialKind == bossTrialKind)
                    {
                        targetIndex = i;
                        break;
                    }
                }
            }
            _selectedIndex = targetIndex;
            _selectedHard = false;
            if (IsVisible) Refresh();
        }

        private bool IsStarterFirstTrialRecommended(BossTrialCardView selectedCard)
        {
            if (selectedCard == null || selectedCard.IsHardOnly || _selectedHard || selectedCard.BossTrialKind != 1u)
                return false;
            var features = _game?.Features;
            if (features?.Equipment == null || StarterOnboardingModels.HasWornFormalEquipment(features.Equipment))
                return false;
            var reward = features.EquipmentMaterialReward;
            return reward == null || (!reward.WeeklyPhaseActive && reward.LifetimeEarned == 0u);
        }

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
            if (teamReady && difficultyUnlocked && IsStarterFirstTrialRecommended(selectedCard))
                teamHint = UiText.Get(UiTextIds.GAME_ONBOARD_PREP_RECOMMEND_TAG) + " · " + teamHint;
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
        /// 按 02-boss-trials-preview.png 的 1491×813 1:1 构图，100% 由公共 QdaoTeamWindowShell V2 图集模块拼装：
        /// 彻底淘汰 boss_trials_shell_empty 粗黄云死图，保留左侧三页签+试炼志、周词缀、2×2 首领精绘圆徽卡（及第 5 双卫首领）、
        /// 右侧青玉云纹匾、普通/困难切换、反制提示卡、4 槽掉落预览卡、战前换装条与开战回调。
        /// </summary>
        private bool TryRenderMaster1to1(IReadOnlyList<BossTrialCardView> cards)
        {
            const float bodyW = 1491f;
            const float bodyH = 813f;
            const string iconsRoot = "UI/Ugui/TeamStyleCommon/Icons/";

            var win = QdaoTeamWindowShell.CreateWindow(
                transform, "BossTrials", bodyW, bodyH,
                UiText.Get(UiTextIds.UI_CORELOOP_0030), _root.OpenHub);
            var content = win.ContentRoot;

            // 1. 左侧导航列（x=28, w=224）：三页签 + 第 5 首领（如有）+ 左下五行试炼志
            DrawLobbySideTab(content, "SeasonTab_0", 28f, 66f, 224f, 84f,
                UiText.Get(UiTextIds.UI_CORELOOP_0078), QdaoUguiTheme.TryLoadSprite(iconsRoot + "icon_tab_boss_v5"),
                active: true, _root.OpenBossTrials);
            DrawLobbySideTab(content, "SeasonTab_1", 28f, 164f, 224f, 82f,
                UiText.Get(UiTextIds.UI_SEASONECONOMYUIART_0001), QdaoUguiTheme.TryLoadSprite(iconsRoot + "icon_tab_dice_v5"),
                active: false, _root.OpenRotations);
            DrawLobbySideTab(content, "SeasonTab_2", 28f, 260f, 224f, 82f,
                UiText.Get(UiTextIds.UI_CORELOOP_0081), QdaoUguiTheme.TryLoadSprite(iconsRoot + "icon_tab_swords_v5"),
                active: false, _root.OpenFormalPvp);

            for (int i = 4; i < cards.Count; ++i)
            {
                var extraCard = cards[i];
                if (extraCard == null) continue;
                int capturedIndex = i;
                bool extraSelected = _selectedIndex == i;
                float ey = 366f + (i - 4) * 68f;
                QdaoTeamWindowShell.CreateButton(content, "BossCard" + i, 32f, ey, 216f, 56f,
                    extraCard.BossName, () => Select(capturedIndex, true),
                    primary: extraSelected, compact: true, fontSize: 19f);
            }

            int claimable = _game?.TrialJournal?.ClaimableMilestoneCount ?? 0;
            string journalLabel = claimable > 0
                ? UiText.Format(UiTextIds.UI_CORELOOP_0036, claimable)
                : UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0078);
            QdaoTeamWindowShell.CreateButton(content, "OpenTrialJournal", 36f, 718f, 208f, 50f,
                journalLabel, _root.OpenTrialJournal, primary: claimable > 0, compact: true, fontSize: 19f);

            // 左右细金分隔竖线
            var divLeft = QdaoUguiFactory.CreateImage("LeftColRule", content, 268f, 58f, 1.5f, 712f, null, false);
            divLeft.color = QdaoTeamWindowShell.HairlineGold;
            var divRight = QdaoUguiFactory.CreateImage("RightColRule", content, 998f, 58f, 1.5f, 712f, null, false);
            divRight.color = QdaoTeamWindowShell.HairlineGold;

            // 2. 中栏顶部：本周五行词缀卡（x=286, y=56, w=694, h=62）
            QdaoTeamWindowShell.CreateCard(content, "WeeklyAffixCard", 286f, 56f, 694f, 62f);
            var weeklyAffix = _core.BuildCurrentBossTrialWeeklyAffix();
            string affixText;
            if (weeklyAffix != null)
            {
                string resetSuffix = string.IsNullOrEmpty(weeklyAffix.ResetCountdownText)
                    ? UiText.Get(UiTextIds.UI_CORELOOP_0031)
                    : UiText.Format(UiTextIds.UI_CORELOOP_0032, weeklyAffix.ResetCountdownText);
                affixText = UiText.Format(UiTextIds.UI_CORELOOP_0033, weeklyAffix.Title, resetSuffix)
                    + "  " + UiText.Format(UiTextIds.UI_CORELOOP_0034, weeklyAffix.BoonText, weeklyAffix.ChallengeText, weeklyAffix.RecommendedLoadoutHint);
            }
            else
            {
                affixText = UiText.Get(UiTextIds.UI_CORELOOP_0035);
            }
            var affixLbl = QdaoTeamWindowShell.CreateInkText(content, "WeeklyAffixLine", 306f, 62f, 654f, 50f,
                affixText, 16f, QdaoTeamWindowShell.Ink, wrap: true, alignment: TextAlignmentOptions.Center);
            affixLbl.enableAutoSizing = true;
            affixLbl.fontSizeMin = 12f;
            affixLbl.fontSizeMax = 17f;

            // 3. 中栏主体：2×2 首领精绘大卡（340×286，使用无字圆徽立绘 boss_showcase_0..3 + 双线切角金卡）
            Rect[] cardRects =
            {
                new Rect(286f, 130f, 340f, 286f),
                new Rect(640f, 130f, 340f, 286f),
                new Rect(286f, 428f, 340f, 286f),
                new Rect(640f, 428f, 340f, 286f),
            };
            int gridCount = System.Math.Min(cards.Count, 4);
            for (int i = 0; i < gridCount; ++i)
            {
                var card = cards[i];
                if (card == null) continue;
                var cr = cardRects[i];
                bool isSel = i == _selectedIndex;
                int capturedIndex = i;

                var cardImg = QdaoTeamWindowShell.CreateCard(content, "BossCardBg" + i, cr.x, cr.y, cr.width, cr.height, highlighted: isSel);
                if (isSel)
                {
                    var outline = cardImg.gameObject.AddComponent<Outline>();
                    outline.effectColor = QdaoUguiTheme.Html("#2E7D5B");
                    outline.effectDistance = new Vector2(2f, -2f);
                }

                var hitBtn = QdaoUguiFactory.CreateHitButton("BossCard" + i, content, cr.x, cr.y, cr.width, cr.height);
                hitBtn.onClick.AddListener(() => Select(capturedIndex, card.IsHardOnly || (_selectedHard && card.HardUnlocked)));

                int artIdx = BossMasterArtIndex(card.BossTrialKind, i);
                var portraitSprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, "boss_showcase_" + artIdx)
                    ?? SeasonEconomyUiArt.LoadIcon(SeasonEconomyUiArt.BossAvatarIconKey(card.BossTrialKind));
                if (portraitSprite != null)
                {
                    var pImg = QdaoUguiFactory.CreateImage("BossPortrait" + i, hitBtn.transform,
                        (cr.width - 236f) * 0.5f, 12f, 236f, 162f, portraitSprite, false);
                    pImg.preserveAspect = true;
                }

                var nameLbl = QdaoTeamWindowShell.CreateInkText(hitBtn.transform, "BossName" + i,
                    18f, 180f, cr.width - 36f, 36f, card.BossName, 25f,
                    QdaoTeamWindowShell.Ink, wrap: false, alignment: TextAlignmentOptions.Center,
                    role: QdaoUiTypographyRole.Heading);
                nameLbl.enableAutoSizing = true;
                nameLbl.fontSizeMin = 17f;
                nameLbl.fontSizeMax = 25f;

                var divider = QdaoUguiFactory.CreateImage("CardRule" + i, hitBtn.transform, 32f, 220f, cr.width - 64f, 1f, null, false);
                divider.color = QdaoTeamWindowShell.HairlineGold;

                var mechLbl = QdaoTeamWindowShell.CreateInkText(hitBtn.transform, "Mechanic" + i,
                    18f, 226f, cr.width - 36f, 50f, card.CoreMechanicSummary, 15f,
                    QdaoTeamWindowShell.MutedInk, wrap: true, alignment: TextAlignmentOptions.Center);
                mechLbl.enableAutoSizing = true;
                mechLbl.fontSizeMin = 12f;
                mechLbl.fontSizeMax = 15f;
            }

            if (cards.Count == 0) return true;
            var selectedCard = cards[_selectedIndex];

            // 中栏底部：战前快捷换装条（x=286, y=726, w=694, h=44）
            PreBattleLoadoutQuickBar.RenderForFeatures(
                content, "BossTrialLoadoutQuickBar", 286f, 726f, 694f, 44f,
                _game?.Features, _game?.Battle?.Phase ?? BattlePhase.None, _root.ShowToast);

            // 4. 右侧详情栏（x=1016..1460, w=444）：青玉卷云匾 + 普通/困难双钮 + 反制提示卡 + 通关掉落预览卡 + 开战大钮
            QdaoTeamWindowShell.CreateSectionHeader(content, "SelectedBossHeader",
                1016f, 54f, 442f, 64f, selectedCard.BossName);

            bool normalSelected = !_selectedHard && !selectedCard.IsHardOnly;
            bool hardSelected = _selectedHard || selectedCard.IsHardOnly;
            string normalBtnText = selectedCard.IsHardOnly
                ? UiText.Get(UiTextIds.UI_CORELOOP_0053)
                : $"{UiText.Get(UiTextIds.GAME_JIANGHU_0046)} +{selectedCard.NormalRewardUnits}";
            string hardBtnText = selectedCard.HardUnlocked
                ? $"{UiText.Get(UiTextIds.UI_TRIALJOURNAL_0061)} +{selectedCard.HardRewardUnits}"
                : $"{UiText.Get(UiTextIds.UI_TRIALJOURNAL_0061)} +{selectedCard.HardRewardUnits}{UiText.Get(UiTextIds.UI_CORELOOP_0042)}";

            var normalBtn = QdaoTeamWindowShell.CreateButton(content, "Normal" + _selectedIndex,
                1016f, 130f, 214f, 50f, normalBtnText, () => Select(_selectedIndex, false),
                primary: normalSelected, compact: true, fontSize: 19f);
            normalBtn.interactable = !selectedCard.IsHardOnly;

            QdaoTeamWindowShell.CreateButton(content, "Hard" + _selectedIndex,
                1244f, 130f, 214f, 50f, hardBtnText, () => Select(_selectedIndex, true),
                primary: hardSelected, compact: true, fontSize: 19f);

            // 反制提示卡
            QdaoTeamWindowShell.CreateCard(content, "CounterCard", 1016f, 198f, 442f, 224f);
            DrawCardPillHeader(content, "CounterHeaderPill", 1142f, 184f, 190f, 38f, UiText.Get(UiTextIds.UI_CORELOOP_0037));
            string detailBody = $"· {selectedCard.GuardTag}\n· {selectedCard.CoreMechanicSummary}\n· {selectedCard.CounterHint}";
            var detailTxt = QdaoTeamWindowShell.CreateInkText(content, "RightMechBody",
                1040f, 232f, 394f, 174f, detailBody, 16f, QdaoTeamWindowShell.Ink,
                wrap: true, alignment: TextAlignmentOptions.TopLeft);
            detailTxt.enableAutoSizing = true;
            detailTxt.fontSizeMin = 12f;
            detailTxt.fontSizeMax = 17f;

            // 通关掉落预览卡
            QdaoTeamWindowShell.CreateCard(content, "DropPreviewCard", 1016f, 444f, 442f, 196f);
            DrawCardPillHeader(content, "DropHeaderPill", 1132f, 430f, 210f, 38f, UiText.Get(UiTextIds.UI_GAMEPLAY_0094));
            string rewardRule = selectedCard.IsHardOnly
                ? UiText.Get(UiTextIds.UI_CORELOOP_0053)
                : _selectedHard ? UiText.Get(UiTextIds.UI_CORELOOP_0054) : UiText.Get(UiTextIds.UI_CORELOOP_0055);
            var ruleTxt = QdaoTeamWindowShell.CreateInkText(content, "RewardRule",
                1036f, 472f, 402f, 34f, rewardRule, 15f, QdaoTeamWindowShell.MutedInk,
                wrap: false, alignment: TextAlignmentOptions.Center);
            ruleTxt.enableAutoSizing = true;
            ruleTxt.fontSizeMin = 12f;
            ruleTxt.fontSizeMax = 15f;

            Sprite[] dropIcons =
            {
                SeasonEconomyUiArt.LoadBindGoldIcon() ?? QdaoUguiTheme.TryLoadSprite(iconsRoot + "icon_drop_coin_v5"),
                SeasonEconomyUiArt.LoadIcon("mat_tier1_ore") ?? QdaoUguiTheme.TryLoadSprite(iconsRoot + "icon_drop_crystal_v5"),
                QdaoUguiTheme.TryLoadSprite(iconsRoot + "icon_hub_rotation_v5"),
                QdaoUguiTheme.TryLoadSprite(iconsRoot + "icon_hub_seal_v5"),
            };
            for (int s = 0; s < 4; ++s)
            {
                float sx = 1044f + s * 99f;
                var slotImg = QdaoTeamWindowShell.CreateSlot(content, "DropSlot" + s, sx, 516f, 88f);
                if (dropIcons[s] != null)
                {
                    var dImg = QdaoUguiFactory.CreateImage("DropIcon" + s, slotImg.rectTransform, 12f, 12f, 64f, 64f, dropIcons[s], false);
                    dImg.preserveAspect = true;
                }
            }

            // 队伍状态 + 开战主按钮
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
            if (teamReady && difficultyUnlocked && IsStarterFirstTrialRecommended(selectedCard))
                teamHint = UiText.Get(UiTextIds.GAME_ONBOARD_PREP_RECOMMEND_TAG) + " · " + teamHint;

            var partyTxt = QdaoTeamWindowShell.CreateInkText(content, "PartyStatus",
                1016f, 648f, 442f, 28f, teamHint, 15f,
                teamReady && difficultyUnlocked ? QdaoTeamWindowShell.MutedInk : CoreLoopUiArt.Warning,
                wrap: false, alignment: TextAlignmentOptions.Center);
            partyTxt.enableAutoSizing = true;
            partyTxt.fontSizeMin = 12f;
            partyTxt.fontSizeMax = 15f;

            var enterBtn = QdaoTeamWindowShell.CreateButton(content, "EnterTrial",
                1022f, 684f, 430f, 66f, enterLabel, () => _core.EnterBossTrial(selectedDungeon),
                primary: true, compact: false, fontSize: 25f);
            enterBtn.interactable = canLead;
            return true;
        }

        private static void DrawLobbySideTab(
            UnityEngine.Transform parent,
            string name,
            float x,
            float y,
            float w,
            float h,
            string label,
            Sprite icon,
            bool active,
            System.Action onClick)
        {
            var bgSprite = QdaoTeamWindowShell.LoadCommon(active ? "win_btn_primary" : "win_card_9slice");
            var btn = QdaoUguiFactory.CreateArtButton(name, parent, x, y, w, h, bgSprite, out var art);
            art.type = bgSprite != null && bgSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            art.color = Color.white;
            QdaoTeamWindowShell.ConfigureButtonFeedback(btn);
            if (!active && onClick != null) btn.onClick.AddListener(() => onClick());

            float textX = 20f;
            if (icon != null)
            {
                var ic = QdaoUguiFactory.CreateImage(name + "Icon", btn.transform, 18f, (h - 48f) * 0.5f, 48f, 48f, icon, false);
                ic.preserveAspect = true;
                textX = 74f;
            }
            var txt = QdaoTeamWindowShell.CreateInkText(btn.transform, name + "Label",
                textX, 0f, w - textX - 16f, h, label, 24f,
                active ? QdaoTeamWindowShell.Ivory : QdaoTeamWindowShell.Ink,
                wrap: false, alignment: TextAlignmentOptions.MidlineLeft,
                role: active ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            txt.enableAutoSizing = true;
            txt.fontSizeMin = 16f;
            txt.fontSizeMax = 24f;
        }

        private static void DrawCardPillHeader(UnityEngine.Transform parent, string name, float x, float y, float w, float h, string title)
        {
            var sprite = QdaoTeamWindowShell.LoadCommon("win_btn_secondary");
            var img = QdaoUguiFactory.CreateImage(name, parent, x, y, w, h, sprite, false);
            img.type = sprite != null && sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            img.color = Color.white;
            var lbl = QdaoTeamWindowShell.CreateInkText(img.rectTransform, "Label", 14f, 0f, w - 28f, h,
                title, 19f, QdaoTeamWindowShell.Ink, wrap: false, alignment: TextAlignmentOptions.Center,
                role: QdaoUiTypographyRole.Heading);
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = 13f;
            lbl.fontSizeMax = 19f;
        }
    }
}
