using System.Collections.Generic;
using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Ranked;
using MmorpgClient.Game.Season;
using MmorpgClient.Game.Team;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.Ranked;
using MmorpgClient.UI.Ugui.Team;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.CoreLoop
{
    /// <summary>正式会武只展示本人真实养成与服务端开放的五档规模，严禁出现免费 3×3 预设（1:1 对齐 03-season-pvp-arena.png）。</summary>
    public sealed class FormalPvpLobbyPanel : MonoBehaviour
    {
        private const string MasterRoot = "UI/Ugui/CoreLoopV2/Master1to1/FormalPvp";
        private const float MasterW = 1920f;
        private const float MasterH = 1080f;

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
            if (TryRenderMaster1to1(scales, phase)) return;
            CoreLoopUiArt.Frame(transform, UiText.Get(UiTextIds.GAME_CORELOOP_0216), _root.OpenHub);
            SeasonEconomyUiArt.DrawSeasonLobbyTabs(transform, 2,
                _root.OpenBossTrials, _root.OpenRotations, _root.OpenFormalPvp);
            // 顶栏右侧：复用既有论剑档案抽屉（排行榜 / 赛季记录 / 玉符与称号 / 问道名局）
            CoreLoopUiArt.Button("RankedDrawerBoard", transform, 1566, 176, 122, 60,
                UiText.Get(UiTextIds.UI_CORELOOP_0143), () => _root.OpenRankedDrawer(RankedDrawerTab.Leaderboard), true, false, 20);
            CoreLoopUiArt.Button("RankedDrawerRecord", transform, 1696, 176, 122, 60,
                UiText.Get(UiTextIds.UI_CORELOOP_0144), () => _root.OpenRankedDrawer(RankedDrawerTab.SeasonRecord), true, false, 20);
            CoreLoopUiArt.Button("RankedDrawerCosmetics", transform, 1826, 176, 122, 60,
                UiText.Get(UiTextIds.UI_CORELOOP_0145), () => _root.OpenRankedDrawer(RankedDrawerTab.Cosmetics), true, false, 20);
            CoreLoopUiArt.Button("RankedDrawerFeatured", transform, 1956, 176, 122, 60,
                UiText.Get(UiTextIds.UI_CORELOOP_0146), () => _root.OpenRankedDrawer(RankedDrawerTab.FeaturedBuilds), true, false, 20);
            DrawRankedHonorBanner();

            DrawOwnProgressionSummary();
            var scaleHead = CoreLoopUiArt.Text("ScaleHeading", transform, 290, 488, 450, 44,
                UiText.Get(UiTextIds.UI_CORELOOP_0147), 24, CoreLoopUiArt.Ink, true);
            scaleHead.enableAutoSizing = true;
            scaleHead.fontSizeMin = 18f;
            scaleHead.fontSizeMax = 24f;
            PreBattleLoadoutQuickBar.RenderForFeatures(
                transform, "FormalPvpLoadoutQuickBar", 756f, 478f, 1524f, 58f,
                _game?.Features, phase, _root.ShowToast);
            for (int i = 0; i < scales.Count; ++i)
            {
                var slot = scales[i];
                if (slot == null) continue;
                float x = 280 + i * 405;
                bool selected = slot.TeamSize == _selectedSize;
                CoreLoopUiArt.Card(transform, "ScaleCard" + slot.TeamSize, x, 548, 382, 202, selected);
                CoreLoopUiArt.Text("ScaleName" + slot.TeamSize, transform, x + 18, 560, 346, 58,
                    slot.Label, 38, slot.ServerOpen ? CoreLoopUiArt.DeepJade : CoreLoopUiArt.Muted, true, false, TextAlignmentOptions.Center);
                string pillKey = selected ? "size_pill_active" : (slot.CanEnterWithCurrentParty ? "size_pill_normal" : "size_pill_locked");
                var pillSprite = SeasonEconomyUiArt.LoadControl(pillKey);
                if (pillSprite != null)
                {
                    SeasonEconomyUiArt.CreateSlicedOrSimple(transform, "ScaleBadgePlate" + slot.TeamSize,
                        x + 27, 622, 328, 52, pillSprite, CoreLoopUiArt.Ivory);
                    var pillText = CoreLoopUiArt.Text("ScaleBadge" + slot.TeamSize, transform, x + 56, 626, 270, 44,
                        slot.BadgeText, 20, selected ? CoreLoopUiArt.Ivory : (slot.ServerOpen ? CoreLoopUiArt.DeepJade : CoreLoopUiArt.Muted),
                        true, false, TextAlignmentOptions.Center);
                    pillText.enableAutoSizing = true;
                    pillText.fontSizeMin = 15;
                    pillText.fontSizeMax = 20;
                }
                else
                {
                    CoreLoopUiArt.Badge(transform, "ScaleBadge" + slot.TeamSize, x + 27, 628, 328,
                        slot.BadgeText, slot.ServerOpen ? CoreLoopUiArt.Jade : CoreLoopUiArt.Muted);
                }
                CoreLoopUiArt.Text("ScaleReason" + slot.TeamSize, transform, x + 24, 682, 334, 58,
                    slot.BlockedReason, 20, CoreLoopUiArt.Warning, false, true,
                    TextAlignmentOptions.Center);
                uint targetSize = slot.TeamSize;
                var hit = QdaoUguiFactory.CreateHitButton("ChooseScale" + targetSize,
                    transform, x + 18, 552, 345, 194);
                hit.interactable = slot.CanEnterWithCurrentParty && phase == BattlePhase.None;
                hit.onClick.AddListener(() => SelectScale(targetSize));
            }

            DrawQueueStatusAndActions(phase);
            if (_confirmNoPetOpen && phase == BattlePhase.None)
                DrawNoPetConfirmModal();
        }

        private void DrawRankedHonorBanner()
        {
            CoreLoopUiArt.Image("OwnProgressionBanner", transform, 280, 260, 2000, 96,
                "hud-strip", new Color(.83f, .91f, .84f, .95f));
            var profile = _game.Ranked?.Profile;
            var progress = profile?.CurrentProgress;
            var tier = progress?.CurrentTier ?? Match.RankedTier.Unspecified;
            bool qualified = progress?.Qualified == true;

            var badgeSprite = RankedArtCatalog.RankBadge(tier);
            var badge = QdaoUguiFactory.CreateImage("TierBadge", transform, 304f, 268f, 78f, 78f, badgeSprite, false);
            badge.preserveAspect = true;
            badge.gameObject.SetActive(badgeSprite != null);

            string tierText = progress != null
                ? UiText.Format(UiTextIds.GAME_CORELOOP_0249,RankedFormatting.TierDisplayName(tier, qualified),RankedFormatting.FormatRating(progress.RatingCenti))
                : UiText.Get(UiTextIds.UI_CORELOOP_0148);
            string nextTier = profile != null ? profile.GetNextTierHint() : UiText.Get(UiTextIds.UI_CORELOOP_0149);
            float leftX = badgeSprite != null ? 394f : 310f;
            CoreLoopUiArt.Text("RankTierLine", transform, leftX, 266f, 680f, 40f,
                tierText, 27f, CoreLoopUiArt.DeepJade, true);
            CoreLoopUiArt.Text("RankNextTier", transform, leftX, 310f, 680f, 34f,
                nextTier, 21f, CoreLoopUiArt.Ink);

            uint validMatches = progress?.ValidMatches ?? 0u;
            uint wins = progress?.Wins ?? 0u;
            uint winTarget = profile?.MilestoneWinMatches ?? RankedFormatting.DefaultMilestoneWinMatches;
            string winHint = profile != null ? profile.GetWinMilestoneHint() : RankedFormatting.WinMilestoneHint(0u);
            CoreLoopUiArt.Text("OwnProgression", transform, 1086f, 264f, 1168f, 36f,
                UiText.Format(UiTextIds.UI_CORELOOP_0150,validMatches,RankedFormatting.NextMilestoneHint(validMatches)),
                22f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.MidlineRight);

            // 6 胜「锋芒」进度条（接入 ranked-play-v2-ui-20261125 fangmang-progress-track.png 450x92 等比底框与 guild_progress_fill）
            float winRatio = winTarget > 0u ? Mathf.Clamp01((float)wins / winTarget) : 0f;
            var trackSprite = SeasonEconomyUiArt.LoadRankedPlayV2Control("fangmang-progress-track");
            var fillSprite = SeasonEconomyUiArt.LoadGuildFidelityAsset("guild_progress_fill");
            const float barX = 1086f;
            const float barY = 304f;
            const float barW = 240f;
            const float barH = 44f;
            if (trackSprite != null)
            {
                var trackImg = QdaoUguiFactory.CreateImage("FangmangTrack", transform, barX, barY, barW, barH, trackSprite, false);
                trackImg.type = UnityEngine.UI.Image.Type.Simple;
                trackImg.color = Color.white;
                if (winRatio > 0f)
                {
                    float fillW = Mathf.Max(8f, (barW - 22f) * winRatio);
                    var fillImg = QdaoUguiFactory.CreateImage("FangmangFill", transform, barX + 11f, barY + 13f, fillW, barH - 26f, fillSprite, false);
                    fillImg.type = UnityEngine.UI.Image.Type.Simple;
                    fillImg.color = fillSprite != null ? Color.white : CoreLoopUiArt.Jade;
                }
            }
            var milestoneLbl = CoreLoopUiArt.Text("MilestoneSummary", transform, trackSprite != null ? barX + barW + 14f : 1086f, 310f,
                trackSprite != null ? (2254f - (barX + barW + 14f)) : 1168f, 34f,
                winHint, 20f, CoreLoopUiArt.Warning, true, false, TextAlignmentOptions.MidlineRight);
            milestoneLbl.enableAutoSizing = true;
            milestoneLbl.fontSizeMin = 15f;
            milestoneLbl.fontSizeMax = 20f;
        }

        private void DrawNoPetConfirmModal()
        {
            var dim = QdaoUguiFactory.CreateImage("NoPetDim", transform, 0f, 0f, 2560f, 1080f, null, true);
            dim.color = new Color(0.03f, 0.06f, 0.05f, 0.56f);
            // 严格匹配 no-pet-modal-base.png 原图比例 840x440（居中 x=860, y=320），顶部深玉标题牌 + 米白正文区
            var modalSprite = SeasonEconomyUiArt.LoadBattleArenaControl("no-pet-modal-base");
            if (modalSprite != null)
            {
                var bg = QdaoUguiFactory.CreateImage("NoPetModalCard", transform, 860f, 320f, 840f, 440f, modalSprite, true);
                bg.type = UnityEngine.UI.Image.Type.Simple;
                bg.color = Color.white;
            }
            else
            {
                CoreLoopUiArt.Card(transform, "NoPetModalCard", 860f, 320f, 840f, 440f, true);
            }
            CoreLoopUiArt.Text("NoPetTitle", transform, 1056f, 336f, 448f, 78f,
                UiText.Get(UiTextIds.UI_CORELOOP_0151), 32f, modalSprite != null ? SeasonEconomyUiArt.GoldText : CoreLoopUiArt.Warning,
                true, false, TextAlignmentOptions.Center);
            CoreLoopUiArt.Text("NoPetBody", transform, 910f, 458f, 740f, 146f,
                RankedFormatting.ActivePetWarning(0ul) + UiText.Get(UiTextIds.UI_CORELOOP_0152),
                23f, SeasonEconomyUiArt.BattleArenaInk, false, true, TextAlignmentOptions.Center);

            DrawModalButton("NoPetGoPets", 896f, 658f, 286f, 64f, UiText.Get(UiTextIds.UI_CORELOOP_0153), true,
                () => { _confirmNoPetOpen = false; _root.OpenPets(); });
            DrawModalButton("NoPetContinue", 1200f, 658f, 246f, 64f, UiText.Get(UiTextIds.UI_CORELOOP_0154), false,
                () => { _confirmNoPetOpen = false; if (_selectedSize != 0) _core.EnterFormalPvp(_selectedSize); Refresh(); });
            DrawModalButton("NoPetCancel", 1464f, 658f, 200f, 64f, UiText.Get(UiTextIds.UI_CORELOOP_0155), false,
                () => { _confirmNoPetOpen = false; Refresh(); });
        }

        private void DrawModalButton(string name, float x, float y, float w, float h, string label, bool primary, System.Action onClick)
        {
            var sprite = SeasonEconomyUiArt.LoadBattleArenaAsset(primary ? "guild_button_primary" : "guild_button_secondary");
            if (sprite == null)
            {
                CoreLoopUiArt.Button(name, transform, x, y, w, h, label, onClick, true, primary, 23f, primary ? "btn_primary_gold" : null);
                return;
            }
            var btn = QdaoUguiFactory.CreateArtButton(name, transform, x, y, w, h, sprite, out var img);
            img.type = UnityEngine.UI.Image.Type.Simple;
            img.preserveAspect = false;
            img.color = Color.white;
            btn.onClick.AddListener(() => onClick?.Invoke());
            var txt = CoreLoopUiArt.Text(name + "Label", btn.transform, 14f, 0f, w - 28f, h,
                label, 23f, primary ? SeasonEconomyUiArt.GoldText : SeasonEconomyUiArt.BattleArenaInk,
                true, false, TextAlignmentOptions.Center);
            txt.enableAutoSizing = true;
            txt.fontSizeMin = 16f;
            txt.fontSizeMax = 23f;
        }

        private void DrawOwnProgressionSummary()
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
                    : UiText.Format(UiTextIds.UI_CORELOOP_0158,count,(float)totalEnhance / count);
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
                ? (string.IsNullOrEmpty(affixName) ? UiText.Get(UiTextIds.UI_CORELOOP_0162) + seal.Name : UiText.Format(UiTextIds.UI_CORELOOP_0163,seal.Name,affixName))
                : UiText.Get(UiTextIds.GAME_CORELOOP_0252);
            DrawSummary("Equipment", 305, equipSummary, _root.OpenEquipment);
            DrawSummary("Pet", 970, petSummary, _root.OpenPets, missingActivePet);
            DrawSummary("Seal", 1635, sealSummary, _root.OpenSeasonSeal);
        }

        private void DrawSummary(string key, float x, string value, System.Action open, bool warn = false)
        {
            CoreLoopUiArt.Card(transform, key + "Summary", x, 376, 620, 90, warn);
            CoreLoopUiArt.Text(key + "Text", transform, x + 22, 387, 450, 65,
                value, 25, warn ? CoreLoopUiArt.Warning : CoreLoopUiArt.Ink, true, true);
            CoreLoopUiArt.Button(key + "Open", transform, x + 475, 395, 125, 52,
                warn ? UiText.Get(UiTextIds.UI_CORELOOP_0164) : UiText.Get(UiTextIds.UI_CORELOOP_0100), open, true, warn, 22);
        }

        private void DrawQueueStatusAndActions(BattlePhase phase)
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

            // 匹配等待进度条（对齐 03-formal-pvp-lobby.png）
            CoreLoopUiArt.Card(transform, "QueuePanel", 280, 774, 1340, 186);
            string spread = queue != null && queue.CurrentRatingSpread > 0u
                ? UiText.Format(UiTextIds.UI_CORELOOP_0165,queue.CurrentRatingSpread) : string.Empty;
            string queueHeadline = cancelling
                ? UiText.Get(UiTextIds.UI_CORELOOP_0166)
                : inQueue
                    ? UiText.Format(UiTextIds.UI_CORELOOP_0167,RankedFormatting.FormatElapsedClock(_lastQueuedSeconds),RankedFormatting.FormatElapsedClock(waitPrompt),spread)
                    : UiText.Get(UiTextIds.UI_CORELOOP_0168);
            CoreLoopUiArt.Text("QueueHeading", transform, 310, 790, 1280, 42,
                queueHeadline, 23, cancelling || inQueue ? CoreLoopUiArt.DeepJade : CoreLoopUiArt.Ink, true, true);

            var trackSprite = SeasonEconomyUiArt.LoadBattleArenaAsset("guild_progress_track");
            var fillSprite = SeasonEconomyUiArt.LoadBattleArenaAsset("guild_progress_fill");
            var trackImg = QdaoUguiFactory.CreateImage("QueueTrack", transform, 310, 840, 1280, 22, trackSprite, false);
            SeasonEconomyUiArt.ApplyFixedControlSprite(trackImg, trackSprite, new Color(.84f, .82f, .73f, .95f));
            float ratio = inQueue && waitPrompt > 0u ? Mathf.Clamp01((float)_lastQueuedSeconds / waitPrompt) : 0f;
            if (ratio > 0f)
            {
                var fillImg = QdaoUguiFactory.CreateImage("QueueFill", transform, 314, 843, Mathf.Max(8f, 1272f * ratio), 16, fillSprite, false);
                SeasonEconomyUiArt.ApplyFixedControlSprite(fillImg, fillSprite, CoreLoopUiArt.Jade);
            }

            bool showTimeoutChoices = cancelling || (inQueue && _lastQueuedSeconds >= waitPrompt && !_queuePromptDismissed);
            if (_core.FallbackSwitchState == QueueFallbackSwitchState.ReturnedToMatchedBattle)
                showTimeoutChoices = false;

            if (showTimeoutChoices)
            {
                CoreLoopUiArt.Text("QueueFallbackTip", transform, 310, 872, 620, 72,
                    UiText.Get(UiTextIds.UI_CORELOOP_0169), 21, CoreLoopUiArt.Warning, false, true);
                CoreLoopUiArt.Button("ContinueWait", transform, 946, 882, 230, 56,
                    UiText.Get(UiTextIds.UI_CORELOOP_0170), () => { _queuePromptDismissed = true; Refresh(); }, !cancelling, false, 22);
                CoreLoopUiArt.Button("SwitchToBoss", transform, 1192, 882, 396, 56,
                    cancelling ? UiText.Get(UiTextIds.UI_CORELOOP_0171) : UiText.Get(UiTextIds.UI_CORELOOP_0172),
                    () => _core.CancelQueueAndSwitchToBossTrial(), !cancelling, true, 22);
            }
            else if (inQueue)
            {
                CoreLoopUiArt.Text("QueueNormalTip", transform, 310, 882, 860, 54,
                    UiText.Get(UiTextIds.UI_CORELOOP_0173), 21, CoreLoopUiArt.Muted, false, true);
                CoreLoopUiArt.Button("SwitchToBossEarly", transform, 1192, 882, 396, 56,
                    UiText.Get(UiTextIds.UI_CORELOOP_0172), () => _core.CancelQueueAndSwitchToBossTrial(), !cancelling, false, 22);
            }
            else
            {
                CoreLoopUiArt.Text("QueueIdleTip", transform, 310, 882, 1260, 54,
                    UiText.Get(UiTextIds.UI_CORELOOP_0174),
                    20, CoreLoopUiArt.Muted, false, true);
            }

            // 右下主行动区：空闲时「开始匹配」，排队中切换为可点击的「取消匹配」
            CoreLoopUiArt.Button("Team", transform, 1656, 782, 624, 68,
                UiText.Get(UiTextIds.UI_CORELOOP_0175), _root.OpenTeam, !inQueue && !cancelling, false, 24);
            if (inQueue)
            {
                CoreLoopUiArt.Button("CancelQueue", transform, 1656, 872, 624, 84,
                    cancelling ? UiText.Get(UiTextIds.UI_CORELOOP_0171) : UiText.Get(UiTextIds.UI_CORELOOP_0176), CancelQueue, !cancelling, false, 30);
            }
            else
            {
                bool canQueue = _selectedSize != 0 && phase == BattlePhase.None;
                CoreLoopUiArt.Button("Queue", transform, 1656, 872, 624, 84,
                    UiText.Get(UiTextIds.UI_CORELOOP_0177), StartQueue, canQueue, true, 32, "btn_primary_gold");
            }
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

        private bool TryRenderMaster1to1(IReadOnlyList<PvpScaleSlotView> scales, BattlePhase phase)
        {
            var frame = QdaoMaster1to1.MountMasterFrame(
                transform, "FormalPvpMasterRoot", MasterRoot, "formal_pvp_shell_empty", MasterW, MasterH, out _);
            if (frame == null) return false;

            // 1. 顶部玉匾主标题 + 左上角品牌名 + 右上档案抽屉捷径与返回按钮
            QdaoMaster1to1.CreateStyledText(frame, "TitleMain", UiText.Get(UiTextIds.GAME_CORELOOP_0216),
                616f, 90f, 688f, 78f, 42f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 22f);
            QdaoMaster1to1.CreateStyledText(frame, "TopLeftBrand", UiText.Get(UiTextIds.UI_CORELOOP_0071),
                156f, 140f, 180f, 44f, 24f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);

            CoreLoopUiArt.Button("RankedDrawerBoard", frame, 1284f, 142f, 88f, 40f,
                UiText.Get(UiTextIds.UI_CORELOOP_0143), () => _root.OpenRankedDrawer(RankedDrawerTab.Leaderboard), true, false, 15f);
            CoreLoopUiArt.Button("RankedDrawerRecord", frame, 1378f, 142f, 88f, 40f,
                UiText.Get(UiTextIds.UI_CORELOOP_0144), () => _root.OpenRankedDrawer(RankedDrawerTab.SeasonRecord), true, false, 15f);
            CoreLoopUiArt.Button("RankedDrawerCosmetics", frame, 1472f, 142f, 88f, 40f,
                UiText.Get(UiTextIds.UI_CORELOOP_0145), () => _root.OpenRankedDrawer(RankedDrawerTab.Cosmetics), true, false, 15f);
            CoreLoopUiArt.Button("RankedDrawerFeatured", frame, 1566f, 142f, 88f, 40f,
                UiText.Get(UiTextIds.UI_CORELOOP_0146), () => _root.OpenRankedDrawer(RankedDrawerTab.FeaturedBuilds), true, false, 15f);

            var closeBtn = QdaoUguiFactory.CreateHitButton("CloseFormalPvp", frame, 1664f, 140f, 102f, 46f);
            closeBtn.onClick.AddListener(_root.OpenHub);
            QdaoMaster1to1.CreateStyledText(closeBtn.transform, "CloseLabel", UiText.Get(UiTextIds.UI_GAMEPLAY_0140),
                0f, 0f, 102f, 46f, 21f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 13f);

            // 2. 顶栏三页签（图标与边框锁死在母壳，叠加点击热区与本地化标题）
            var tab0 = QdaoUguiFactory.CreateHitButton("SeasonTab_0", frame, 194f, 198f, 502f, 88f);
            tab0.onClick.AddListener(_root.OpenBossTrials);
            QdaoMaster1to1.CreateStyledText(tab0.transform, "Label", UiText.Get(UiTextIds.UI_CORELOOP_0078),
                216f, 14f, 200f, 58f, 32f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 18f);

            var tab1 = QdaoUguiFactory.CreateHitButton("SeasonTab_1", frame, 706f, 198f, 504f, 88f);
            tab1.onClick.AddListener(_root.OpenRotations);
            QdaoMaster1to1.CreateStyledText(tab1.transform, "Label", UiText.Get(UiTextIds.UI_SEASONECONOMYUIART_0001),
                214f, 14f, 200f, 58f, 32f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 18f);

            var tab2 = QdaoUguiFactory.CreateHitButton("SeasonTab_2", frame, 1218f, 198f, 504f, 88f);
            tab2.onClick.AddListener(_root.OpenFormalPvp);
            QdaoMaster1to1.CreateStyledText(tab2.transform, "Label", UiText.Get(UiTextIds.UI_CORELOOP_0081),
                212f, 14f, 200f, 58f, 32f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Primary,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 18f);

            // 3. 左卡：本人真实养成（立绘与四装备图标锁死在母壳，底部注入实时装备/出战灵宠/赛季印快捷卡 + 战前换装条）
            QdaoMaster1to1.CreateStyledText(frame, "LeftSubTitle", UiText.Get(UiTextIds.UI_CORELOOP_0147),
                174f, 326f, 260f, 42f, 22f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Primary,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);
            DrawMasterOwnProgression(frame);
            PreBattleLoadoutQuickBar.RenderForFeatures(
                frame, "FormalPvpLoadoutQuickBar", 176f, 872f, 526f, 44f,
                _game?.Features, phase, _root.ShowToast);

            // 4. 中央墨玉段位竖卡（段位徽章锁死在母壳，注入实时段位/积分/升段提示）
            var profile = _game.Ranked?.Profile;
            var progress = profile?.CurrentProgress;
            var tier = progress?.CurrentTier ?? Match.RankedTier.Unspecified;
            bool qualified = progress?.Qualified == true;
            QdaoMaster1to1.CreateStyledText(frame, "CenterRankTitle", UiText.Get(UiTextIds.UI_RANKED_0179),
                790f, 344f, 286f, 44f, 26f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 16f);
            string tierName = progress != null ? RankedFormatting.TierDisplayName(tier, qualified) : UiText.Get(UiTextIds.UI_CORELOOP_0148);
            string ratingStr = progress != null ? RankedFormatting.FormatRating(progress.RatingCenti) : string.Empty;
            string nextTier = profile != null ? profile.GetNextTierHint() : UiText.Get(UiTextIds.UI_CORELOOP_0149);
            QdaoMaster1to1.CreateStyledText(frame, "RankTierLine", tierName,
                784f, 622f, 298f, 62f, 42f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 20f);
            QdaoMaster1to1.CreateStyledText(frame, "RankRatingLine", ratingStr,
                784f, 686f, 298f, 54f, 36f, SeasonEconomyUiArt.GoldText, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 18f);
            QdaoMaster1to1.CreateStyledText(frame, "RankNextTier", nextTier,
                776f, 750f, 314f, 82f, 17f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.Center, wrap: true, autoSize: true, minFontSize: 12f);

            // 5. 右列上方：服务端开放档位动态卡片（使用同源 scale_card_selected / scale_card_normal）
            QdaoMaster1to1.CreateStyledText(frame, "ScaleHeading", UiText.Get(UiTextIds.UI_CORELOOP_0147),
                1132f, 318f, 380f, 46f, 26f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);
            int scaleCount = scales.Count;
            if (scaleCount > 0)
            {
                const float areaX = 1132f;
                const float areaY = 376f;
                const float areaW = 640f;
                const float areaH = 120f;
                float gap = scaleCount <= 2 ? 12f : 8f;
                float cardW = (areaW - gap * (scaleCount - 1)) / scaleCount;
                var selSprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, "scale_card_selected");
                var nrmSprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, "scale_card_normal");
                for (int i = 0; i < scaleCount; ++i)
                {
                    var slot = scales[i];
                    if (slot == null) continue;
                    bool selected = slot.TeamSize == _selectedSize;
                    float cx = areaX + i * (cardW + gap);
                    uint targetSize = slot.TeamSize;
                    var btn = QdaoUguiFactory.CreateArtButton("ChooseScale" + targetSize, frame, cx, areaY, cardW, areaH,
                        selected ? selSprite : nrmSprite, out var img);
                    img.type = Image.Type.Simple;
                    img.color = slot.CanEnterWithCurrentParty ? Color.white : new Color(0.84f, 0.82f, 0.78f, 0.78f);
                    btn.interactable = slot.CanEnterWithCurrentParty && phase == BattlePhase.None;
                    btn.onClick.AddListener(() => SelectScale(targetSize));

                    Color titleCol = selected ? QdaoUguiTheme.GuildTabCream
                        : (slot.ServerOpen ? QdaoUguiTheme.GuildRichInk : CoreLoopUiArt.Muted);
                    QdaoMaster1to1.CreateStyledText(btn.transform, "ScaleName" + targetSize, slot.Label,
                        10f, 16f, cardW - 20f, 46f, scaleCount <= 2 ? 32f : 24f, titleCol, QdaoUiTypographyRole.Title,
                        TextAlignmentOptions.Center, autoSize: true, minFontSize: 15f);
                    string sub = !string.IsNullOrEmpty(slot.BlockedReason) ? slot.BlockedReason : slot.BadgeText;
                    QdaoMaster1to1.CreateStyledText(btn.transform, "ScaleBadge" + targetSize, sub,
                        10f, 68f, cardW - 20f, 36f, 16f,
                        selected ? SeasonEconomyUiArt.GoldText : (slot.CanEnterWithCurrentParty ? CoreLoopUiArt.DeepJade : CoreLoopUiArt.Warning),
                        QdaoUiTypographyRole.Body, TextAlignmentOptions.Center, autoSize: true, minFontSize: 11f);
                }
            }

            // 6. 右列中部：本季战绩与胜场进度条（三枚外观奖励图标锁死在母壳）
            uint validMatches = progress?.ValidMatches ?? 0u;
            uint wins = progress?.Wins ?? 0u;
            uint winTarget = profile?.MilestoneWinMatches ?? RankedFormatting.DefaultMilestoneWinMatches;
            float winRatio = winTarget > 0u ? Mathf.Clamp01((float)wins / winTarget) : 0f;
            string winHint = profile != null ? profile.GetWinMilestoneHint() : RankedFormatting.WinMilestoneHint(0u);
            QdaoMaster1to1.CreateStyledText(frame, "OwnProgression",
                UiText.Format(UiTextIds.UI_CORELOOP_0150, validMatches, RankedFormatting.NextMilestoneHint(validMatches)),
                1132f, 524f, 430f, 42f, 20f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 13f);
            QdaoMaster1to1.CreateStyledText(frame, "SeasonProgressPill", $"{wins} / {winTarget}",
                1576f, 524f, 180f, 40f, 20f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 13f);
            if (winRatio > 0f)
            {
                var fill = QdaoUguiFactory.CreateImage("SeasonProgressFill", frame, 1166f, 586f, Mathf.Max(8f, 572f * winRatio), 14f, null, false);
                fill.color = QdaoUguiTheme.Html("#35966F");
            }
            QdaoMaster1to1.CreateStyledText(frame, "MilestoneSummary", winHint,
                1150f, 694f, 600f, 34f, 17f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

            // 7. 右列下方：材料与排队实时状态区（宝箱图标锁死在母壳）
            DrawMasterQueueAndBottomActions(frame, phase);

            if (_confirmNoPetOpen && phase == BattlePhase.None)
                DrawMasterNoPetConfirmModal(frame);

            return true;
        }

        private void DrawMasterOwnProgression(RectTransform frame)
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

            DrawMasterProgressionRow(frame, "Equipment", 740f, equipSummary, _root.OpenEquipment, warn: false);
            DrawMasterProgressionRow(frame, "Pet", 782f, petSummary, _root.OpenPets, warn: missingActivePet);
            DrawMasterProgressionRow(frame, "Seal", 824f, sealSummary, _root.OpenSeasonSeal, warn: false);
        }

        private static void DrawMasterProgressionRow(RectTransform frame, string key, float y, string text, System.Action open, bool warn)
        {
            QdaoMaster1to1.CreateStyledText(frame, key + "Text", text,
                182f, y, 420f, 36f, 18f, warn ? CoreLoopUiArt.Warning : QdaoUguiTheme.GuildRichInk,
                QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 12f);
            CoreLoopUiArt.Button(key + "Open", frame, 608f, y + 2f, 92f, 32f,
                warn ? UiText.Get(UiTextIds.UI_CORELOOP_0164) : UiText.Get(UiTextIds.UI_CORELOOP_0100),
                open, true, warn, 15f);
        }

        private void DrawMasterQueueAndBottomActions(RectTransform frame, BattlePhase phase)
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

            string spread = queue != null && queue.CurrentRatingSpread > 0u
                ? UiText.Format(UiTextIds.UI_CORELOOP_0165, queue.CurrentRatingSpread) : string.Empty;
            string queueHeadline = cancelling
                ? UiText.Get(UiTextIds.UI_CORELOOP_0166)
                : inQueue
                    ? UiText.Format(UiTextIds.UI_CORELOOP_0167, RankedFormatting.FormatElapsedClock(_lastQueuedSeconds), RankedFormatting.FormatElapsedClock(waitPrompt), spread)
                    : UiText.Get(UiTextIds.UI_CORELOOP_0168);

            QdaoMaster1to1.CreateStyledText(frame, "QueueHeading", queueHeadline,
                1132f, 744f, 624f, 38f, 20f, cancelling || inQueue ? CoreLoopUiArt.DeepJade : QdaoUguiTheme.GuildRichInk,
                QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 13f);

            bool showTimeoutChoices = cancelling || (inQueue && _lastQueuedSeconds >= waitPrompt && !_queuePromptDismissed);
            if (_core.FallbackSwitchState == QueueFallbackSwitchState.ReturnedToMatchedBattle)
                showTimeoutChoices = false;

            if (showTimeoutChoices)
            {
                QdaoMaster1to1.CreateStyledText(frame, "QueueFallbackTip", UiText.Get(UiTextIds.UI_CORELOOP_0169),
                    1318f, 788f, 434f, 52f, 16f, CoreLoopUiArt.Warning, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.TopLeft, wrap: true, autoSize: true, minFontSize: 12f);
                CoreLoopUiArt.Button("ContinueWait", frame, 1318f, 846f, 168f, 44f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0170), () => { _queuePromptDismissed = true; Refresh(); }, !cancelling, false, 16f);
                CoreLoopUiArt.Button("SwitchToBoss", frame, 1496f, 846f, 254f, 44f,
                    cancelling ? UiText.Get(UiTextIds.UI_CORELOOP_0171) : UiText.Get(UiTextIds.UI_CORELOOP_0172),
                    () => _core.CancelQueueAndSwitchToBossTrial(), !cancelling, true, 16f);
            }
            else if (inQueue)
            {
                QdaoMaster1to1.CreateStyledText(frame, "QueueNormalTip", UiText.Get(UiTextIds.UI_CORELOOP_0173),
                    1318f, 788f, 434f, 52f, 16f, CoreLoopUiArt.Muted, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.TopLeft, wrap: true, autoSize: true, minFontSize: 12f);
                CoreLoopUiArt.Button("SwitchToBossEarly", frame, 1318f, 846f, 340f, 44f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0172), () => _core.CancelQueueAndSwitchToBossTrial(), !cancelling, false, 16f);
            }
            else
            {
                QdaoMaster1to1.CreateStyledText(frame, "QueueIdleTip", UiText.Get(UiTextIds.UI_CORELOOP_0174),
                    1318f, 792f, 434f, 96f, 19f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.MidlineLeft, wrap: true, autoSize: true, minFontSize: 13f);
            }

            // 底部居中雕花主按钮（按钮底框已无缝融合在母壳底部云纹中，叠加点击热区与标题字）
            if (inQueue)
            {
                var cancelHit = QdaoUguiFactory.CreateHitButton("CancelQueue", frame, 744f, 920f, 432f, 96f);
                cancelHit.interactable = !cancelling;
                cancelHit.onClick.AddListener(CancelQueue);
                QdaoMaster1to1.CreateStyledText(cancelHit.transform, "Label",
                    cancelling ? UiText.Get(UiTextIds.UI_CORELOOP_0171) : UiText.Get(UiTextIds.UI_CORELOOP_0176),
                    24f, 0f, 384f, 96f, 38f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 22f);
            }
            else
            {
                bool canQueue = _selectedSize != 0 && phase == BattlePhase.None;
                var queueHit = QdaoUguiFactory.CreateHitButton("Queue", frame, 744f, 920f, 432f, 96f);
                queueHit.interactable = canQueue;
                queueHit.onClick.AddListener(StartQueue);
                QdaoMaster1to1.CreateStyledText(queueHit.transform, "Label", UiText.Get(UiTextIds.UI_CORELOOP_0177),
                    24f, 0f, 384f, 96f, 40f, canQueue ? QdaoUguiTheme.GuildTabCream : CoreLoopUiArt.Muted, QdaoUiTypographyRole.Title,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 22f);
            }

            // 右侧轻组队入口（紧贴主按钮右侧安全留白）
            CoreLoopUiArt.Button("Team", frame, 1232f, 940f, 224f, 56f,
                UiText.Get(UiTextIds.UI_CORELOOP_0175), _root.OpenTeam, !inQueue && !cancelling, false, 20f);
        }

        private void DrawMasterNoPetConfirmModal(RectTransform frame)
        {
            var dim = QdaoUguiFactory.CreateImage("NoPetDim", frame, 0f, 0f, MasterW, MasterH, null, true);
            dim.color = new Color(0.03f, 0.06f, 0.05f, 0.56f);
            const float mx = (MasterW - 840f) * 0.5f;
            const float my = (MasterH - 440f) * 0.5f;
            var modalSprite = SeasonEconomyUiArt.LoadBattleArenaControl("no-pet-modal-base");
            if (modalSprite != null)
            {
                var bg = QdaoUguiFactory.CreateImage("NoPetModalCard", frame, mx, my, 840f, 440f, modalSprite, true);
                bg.type = Image.Type.Simple;
                bg.color = Color.white;
            }
            else
            {
                CoreLoopUiArt.Card(frame, "NoPetModalCard", mx, my, 840f, 440f, true);
            }
            QdaoMaster1to1.CreateStyledText(frame, "NoPetTitle", UiText.Get(UiTextIds.UI_CORELOOP_0151),
                mx + 196f, my + 16f, 448f, 78f, 32f, modalSprite != null ? SeasonEconomyUiArt.GoldText : CoreLoopUiArt.Warning,
                QdaoUiTypographyRole.Title, TextAlignmentOptions.Center, autoSize: true, minFontSize: 20f);
            QdaoMaster1to1.CreateStyledText(frame, "NoPetBody",
                RankedFormatting.ActivePetWarning(0ul) + UiText.Get(UiTextIds.UI_CORELOOP_0152),
                mx + 50f, my + 138f, 740f, 146f, 23f, SeasonEconomyUiArt.BattleArenaInk,
                QdaoUiTypographyRole.Body, TextAlignmentOptions.Center, wrap: true, autoSize: true, minFontSize: 15f);
            CoreLoopUiArt.Button("NoPetGoPets", frame, mx + 36f, my + 338f, 286f, 64f,
                UiText.Get(UiTextIds.UI_CORELOOP_0153), () => { _confirmNoPetOpen = false; _root.OpenPets(); }, true, true, 22f);
            CoreLoopUiArt.Button("NoPetContinue", frame, mx + 340f, my + 338f, 246f, 64f,
                UiText.Get(UiTextIds.UI_CORELOOP_0154), () => { _confirmNoPetOpen = false; if (_selectedSize != 0) _core.EnterFormalPvp(_selectedSize); Refresh(); }, true, false, 22f);
            CoreLoopUiArt.Button("NoPetCancel", frame, mx + 604f, my + 338f, 200f, 64f,
                UiText.Get(UiTextIds.UI_CORELOOP_0155), () => { _confirmNoPetOpen = false; Refresh(); }, true, false, 22f);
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
