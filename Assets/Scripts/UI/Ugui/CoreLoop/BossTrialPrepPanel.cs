using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Team;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.Team;
using TMPro;
using UnityEngine;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.CoreLoop
{
    /// <summary>根据权威试炼卡片渲染首领和对应难度入口。</summary>
    public sealed class BossTrialPrepPanel : MonoBehaviour
    {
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
    }
}
