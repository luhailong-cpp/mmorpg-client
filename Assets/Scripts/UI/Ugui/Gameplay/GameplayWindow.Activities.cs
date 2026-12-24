using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Gameplay.GameplayUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    public sealed partial class GameplayWindow
    {
        public event Action<uint, ulong, uint, ulong> ActivityRewardClaimRequested;
        public event Action ActivityChallengeRequested;
        public event Action ActivityContestRequested;
        public event Action FestivalBeastRequested;
        public event Action TravelPassRequested;
        public event Action AppearanceShowcaseRequested;
        public event Action SpiritShopShowcaseRequested;
        private readonly ActivityPreferences _activityPreferences;
        private int _activityCategory = -1, _activityRewardFilter;
        private bool _activityRewardBusy;
        private string _activityRewardError = string.Empty;
        private uint _activityClaimConfirmation;
        private uint _activityClaimRule;
        private ulong _activityClaimPeriod, _activityClaimRevision;
        private int _activityUtility;

        /// <summary>收藏仅属于当前角色；连接与角色真值由装配层提供，0表示尚未同步。</summary>
        public void SetActivityContext(ulong playerId)
        {
            if (_activityPreferences.PlayerId == playerId) return;
            _activityPreferences.SetPlayer(playerId);
            _activities = null; _activityRewardBusy = false; _activityRewardError = string.Empty;
            _activityCategory = _activityPreferences.Category;
            _activityRewardFilter = _activityPreferences.Reward;
            _activityScroll = 1; _activityDetails = _activityClaimConfirmation = 0; _activityUtility = 0;
            if (IsVisible && Page == GameplayPage.Activities) Render();
        }

        private void SetActivityFilters(int category, int reward)
        {
            _activityCategory = category; _activityRewardFilter = reward;
            _activityPreferences.SetFilters(category, reward);
            _activityScroll = 1; _activityDetails = _activityClaimConfirmation = 0; _activityUtility = 0;
            Render();
        }

        private static RectTransform ActivityPanel(UnityEngine.Transform parent, string name, float x, float y, float w, float h)
        {
            var panel = QdaoUguiFactory.CreateRect(name, parent, x, y, w, h);
            var paper = Art(panel, "content_panel", 0, 0, w, h);
            paper.raycastTarget = true;
            return panel;
        }

        private bool MatchesActivity(PlayerActivityInfo activity)
        {
            bool category = _activityCategory switch
            {
                0 => _activityPreferences.Contains(activity.ActivityId, activity.DefinitionKey),
                1 => (int)activity.Category == 1,
                2 => (int)activity.Category == 2,
                3 => (int)activity.Category == 3,
                4 => (int)activity.Status == 1,
                5 => (int)activity.Category == 0 || (int)activity.Category == 4,
                _ => true
            };
            return category && (_activityRewardFilter == 0 || activity.RewardTypes.Any(t => (int)t == _activityRewardFilter));
        }

        private static int ActivityOrder(PlayerActivityInfo activity) => (int)activity.Status switch { 2 => 0, 1 => 1, 0 => 2, _ => 3 };
        private PlayerMissionInfo ActivityMission(PlayerActivityInfo activity) => _missions?.Missions.FirstOrDefault(
            m => m.Scope == activity.MissionScope && m.MissionId == activity.MissionId && (int)m.Status != 0);
        private bool ActivitySnapshotUsable => _activities != null && !_activityLoading && string.IsNullOrEmpty(_activityError);

        private static bool IsFestivalBeastActivity(PlayerActivityInfo activity)
            => activity != null && activity.EntryKind == PlayerActivityEntryKind.PlayerActivityEntryFestivalBeast;

        private static bool IsTravelPassActivity(PlayerActivityInfo activity)
            => activity != null && activity.EntryKind == PlayerActivityEntryKind.PlayerActivityEntryTravelPass;

        private static bool IsAppearanceShowcaseActivity(PlayerActivityInfo activity)
            => activity != null && activity.EntryKind == PlayerActivityEntryKind.PlayerActivityEntryAppearanceShowcase;

        private static bool IsSpiritShopShowcaseActivity(PlayerActivityInfo activity)
            => activity != null && activity.EntryKind == PlayerActivityEntryKind.PlayerActivityEntrySpiritShopShowcase;

        private string ActivityReason(PlayerActivityInfo activity, PlayerMissionInfo mission)
        {
            if (IsFestivalBeastActivity(activity))
            {
                if (!ActivitySnapshotUsable) return _activityLoading ? UiText.Get(UiTextIds.UI_GAMEPLAY_0871) : UiText.Get(UiTextIds.UI_GAMEPLAY_0872);
                if (activity.HasClaimableReward) return UiText.Get(UiTextIds.UI_GAMEPLAY_0873);
                if (!string.IsNullOrWhiteSpace(activity.UnavailableReason)) return UiText.ResolveServerText(activity.UnavailableReason);
                return (int)activity.Status == 2 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0874) : UiText.Get(UiTextIds.UI_GAMEPLAY_0875);
            }
            if (IsTravelPassActivity(activity))
            {
                if (!ActivitySnapshotUsable) return _activityLoading ? UiText.Get(UiTextIds.UI_GAMEPLAY_0871) : UiText.Get(UiTextIds.UI_GAMEPLAY_0872);
                if (activity.HasClaimableReward) return UiText.Get(UiTextIds.UI_GAMEPLAY_0876);
                if (!string.IsNullOrWhiteSpace(activity.UnavailableReason)) return UiText.ResolveServerText(activity.UnavailableReason);
                return UiText.Get(UiTextIds.UI_GAMEPLAY_0877);
            }
            if (IsAppearanceShowcaseActivity(activity))
            {
                if (!ActivitySnapshotUsable) return _activityLoading ? UiText.Get(UiTextIds.UI_GAMEPLAY_0871) : UiText.Get(UiTextIds.UI_GAMEPLAY_0872);
                return UiText.Get(UiTextIds.UI_GAMEPLAY_0878);
            }
            if (IsSpiritShopShowcaseActivity(activity))
            {
                if (!ActivitySnapshotUsable) return _activityLoading ? UiText.Get(UiTextIds.UI_GAMEPLAY_0871) : UiText.Get(UiTextIds.UI_GAMEPLAY_0872);
                return UiText.Get(UiTextIds.UI_GAMEPLAY_0879);
            }
            if (!string.IsNullOrEmpty(_missionError)) return _missionError;
            if (_missionActionBusy) return UiText.Get(UiTextIds.UI_GAMEPLAY_0880);
            if (!ActivitySnapshotUsable) return _activityLoading ? UiText.Get(UiTextIds.UI_GAMEPLAY_0871) : UiText.Get(UiTextIds.UI_GAMEPLAY_0872);
            if (mission != null) return mission.CanClaim ? UiText.Get(UiTextIds.UI_GAMEPLAY_0881) : MissionStatus(mission.Status);
            if (!string.IsNullOrWhiteSpace(activity.UnavailableReason)) return UiText.ResolveServerText(activity.UnavailableReason);
            if ((int)activity.EntryKind != 1 || activity.MissionId == 0) return UiText.Get(UiTextIds.UI_GAMEPLAY_0882);
            if (_missionLoading || _missions == null) return _missionLoading ? UiText.Get(UiTextIds.UI_GAMEPLAY_0883) : UiText.Get(UiTextIds.UI_GAMEPLAY_0884);
            if (activity.CompletionCountKnown && activity.CompletionLimit != 0 && activity.CompletedCount >= activity.CompletionLimit) return UiText.Get(UiTextIds.UI_GAMEPLAY_0885);
            return activity.CanParticipate ? UiText.Get(UiTextIds.UI_GAMEPLAY_0886) : UiText.Get(UiTextIds.UI_GAMEPLAY_0887);
        }

        private bool CanUseActivity(PlayerActivityInfo activity, PlayerMissionInfo mission)
        {
            if (IsFestivalBeastActivity(activity)) return ActivitySnapshotUsable && FestivalBeastRequested != null;
            if (IsTravelPassActivity(activity)) return ActivitySnapshotUsable && TravelPassRequested != null;
            if (IsAppearanceShowcaseActivity(activity)) return ActivitySnapshotUsable && AppearanceShowcaseRequested != null;
            if (IsSpiritShopShowcaseActivity(activity)) return ActivitySnapshotUsable && SpiritShopShowcaseRequested != null;
            return ActivitySnapshotUsable &&
                !_missionActionBusy && !_missionLoading && string.IsNullOrEmpty(_missionError) && _missions != null &&
                (mission != null || ((int)activity.EntryKind == 1 && activity.MissionId != 0 && activity.CanParticipate &&
                    (!activity.CompletionCountKnown || activity.CompletionLimit == 0 || activity.CompletedCount < activity.CompletionLimit)));
        }

        private void UseActivity(uint activityId)
        {
            // 事件闭包只携带稳定ID；点击时重新从最新快照取资格，旧详情不能提交已经失效的活动。
            var activity = _activities?.Activities.FirstOrDefault(a => a.ActivityId == activityId);
            if (activity == null) return;
            if (IsFestivalBeastActivity(activity))
            {
                if (!ActivitySnapshotUsable) return;
                _selectedActivity = activityId;
                FestivalBeastRequested?.Invoke();
                return;
            }
            if (IsTravelPassActivity(activity))
            {
                if (!ActivitySnapshotUsable) return;
                _selectedActivity = activityId;
                TravelPassRequested?.Invoke();
                return;
            }
            if (IsAppearanceShowcaseActivity(activity))
            {
                if (!ActivitySnapshotUsable) return;
                _selectedActivity = activityId;
                AppearanceShowcaseRequested?.Invoke();
                return;
            }
            if (IsSpiritShopShowcaseActivity(activity))
            {
                if (!ActivitySnapshotUsable) return;
                _selectedActivity = activityId;
                SpiritShopShowcaseRequested?.Invoke();
                return;
            }
            var mission = ActivityMission(activity);
            if (!CanUseActivity(activity, mission)) return;
            _selectedActivity = activityId;
            if (mission != null) ShowMission(mission);
            else MissionAcceptRequested?.Invoke(activity.MissionScope, activity.MissionId);
        }

        private static string ActivityCounts(PlayerActivityInfo activity) => !activity.CompletionCountKnown ? UiText.Get(UiTextIds.UI_GAMEPLAY_0888) :
            UiText.Get(UiTextIds.UI_GAMEPLAY_0889) + activity.CompletedCount + "/" + (activity.CompletionLimit == 0 ? "—" : activity.CompletionLimit.ToString());
        private static string ActivityRewardText(IEnumerable<PlayerActivityRewardItem> rewards)
        {
            var list = rewards?.Select(r =>
            {
                string text = (string.IsNullOrWhiteSpace(r.Name) ? UiText.Get(UiTextIds.GAME_MAIL_0009) + r.ItemConfigId : UiText.ResolveServerText(r.Name)) + " ×" + r.Count;
                return string.IsNullOrWhiteSpace(r.BindingDescription) ? text
                    : UiText.Format(UiTextIds.COMMON_NAME_NOTE_FMT, text, UiText.ResolveServerText(r.BindingDescription));
            }).ToArray();
            return list == null || list.Length == 0 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0890) : string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR), list);
        }

        private void RenderActivities()
        {
            // 左分类栏 + 右活动主框 + 底活跃度横栏（1:1 还原 activities-frame 原画三区块分栏）
            NativeArt(_body, "inner-card", 156f, 90f, 340f, 670f).raycastTarget = false;
            NativeArt(_body, "inner-card", 508f, 90f, 1276f, 576f).raycastTarget = false;
            NativeArt(_body, "inner-card", 508f, 674f, 1276f, 86f).raycastTarget = false;

            // Original four large navigation plaques stay at their approved positions. The current
            // protocol has welfare rather than festival metadata; all six real filters live in Tools.
            uint[] categoryIds = { UiTextIds.UI_GAMEPLAY_0891, UiTextIds.UI_GAMEPLAY_0892, UiTextIds.UI_GAMEPLAY_0893, UiTextIds.UI_GAMEPLAY_0894 };
            string[] icons = { "activity-menu-scroll", "activity-menu-taiji", "activity-menu-hourglass", "activity-menu-lantern" };
            int[] filters = { -1, 1, 2, -2 };
            for (int i = 0; i < categoryIds.Length; ++i)
            {
                int category = filters[i]; bool selected = _activityCategory == category;
                var button = NativeButton(_body, "ActivityPrimary_" + i, "", selected ? "activity-nav-selected" : "activity-nav",
                    168, 102 + i * 108, 316, 100, () => SetActivityFilters(category, _activityRewardFilter), category != -2);
                NativeArt(button.transform, icons[i], 24, 13, 76, 76);
                NativeText(button.transform, UiText.Get(categoryIds[i]), 106, 16, 174, 65, 30, selected ? Cream : Ink, TextAlignmentOptions.Center, letteringTextId: categoryIds[i]);
                if (selected) NativeArt(button.transform, "activity-selected-circle", 256, 28, 46, 46).name = "ActivitySelectionMark";
            }
            string heading = _activityCategory switch { 0 => UiText.Get(UiTextIds.UI_GAMEPLAY_0895), 1 => UiText.Get(UiTextIds.UI_GAMEPLAY_0892), 2 => UiText.Get(UiTextIds.UI_GAMEPLAY_0893), 3 => UiText.Get(UiTextIds.UI_GAMEPLAY_0896), 4 => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0120), 5 => UiText.Get(UiTextIds.UI_GAMEPLAY_0897), _ => UiText.Get(UiTextIds.UI_GAMEPLAY_0891) };
            NativeText(_body, heading, 536, 98, 807, 56, 38);
            NativeButton(_body, "RefreshActivityFooter", UiText.Get(UiTextIds.UI_BATTLE_0456), "bag-tab-normal", 1504, 106, 118, 40, Refresh,
                !_activityLoading && !_missionActionBusy && !_activityRewardBusy, 21);
            NativeButton(_body, "ActivityTools", UiText.Get(UiTextIds.UI_GAMEPLAY_0898), "bag-tab-normal", 1634, 106, 128, 40, () => { _activityTools = !_activityTools; Render(); }, font: 21);

            var list = _activities?.Activities.Where(MatchesActivity)
                .Where(a => _activityFilter == 0 || (_activityFilter == 1 ? (int)a.Status == 2 : (int)a.Status < 2))
                .OrderBy(ActivityOrder).ThenBy(a => a.ActivityId).ToList() ?? new List<PlayerActivityInfo>();
            var stale = _activityCategory == 0 && _activityRewardFilter == 0
                ? _activityPreferences.Favorites.Where(f => _activities != null && !_activities.Activities.Any(a => a.ActivityId == f.activityId && a.DefinitionKey == f.definitionKey)).ToArray()
                : Array.Empty<ActivityPreferences.Favorite>();
            if (!list.Any(a => a.ActivityId == _selectedActivity)) _selectedActivity = 0;
            if (_activityDetails != 0 && !list.Any(a => a.ActivityId == _activityDetails)) _activityDetails = 0;
            int total = list.Count + stale.Length;
            var cards = NativeScroll(_body, "ActivityCardsScroll", 522, 159, 1256, 495, 495,
                _activityScroll, p => _activityScroll = p, true, Math.Max(1256, total * 418 - 8));
            for (int i = 0; i < list.Count; ++i) RenderActivityCard(cards, list[i], i * 418, 0);
            for (int i = 0; i < stale.Length; ++i)
            {
                var favorite = stale[i]; int slot = list.Count + i;
                var card = QdaoUguiFactory.CreateRect("UnavailableFavorite_" + favorite.activityId, cards, slot * 418, 0, 410, 495);
                NativeArt(card, "activity-card", 0, 0, 410, 495);
                NativeText(card, string.IsNullOrEmpty(favorite.displayName) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0899) + favorite.activityId : favorite.displayName, 28, 29, 354, 90, 34, wrap: true);
                NativeText(card, UiText.Get(UiTextIds.UI_GAMEPLAY_0900), 28, 160, 354, 150, 28, Muted, wrap: true).overflowMode = TextOverflowModes.Ellipsis;
                NativeButton(card, "RemoveFavorite_" + favorite.activityId, UiText.Get(UiTextIds.UI_GAMEPLAY_0901), "activity-button", 41, 412, 327, 66,
                    () => { _activityPreferences.Toggle(favorite.activityId, favorite.definitionKey, favorite.displayName); Render(); }, font: 30, jade: true);
            }
            string state = !string.IsNullOrEmpty(_activityError) ? _activityError : _activityLoading ? UiText.Get(UiTextIds.UI_GAMEPLAY_0871) :
                _activities == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_0902) : total == 0 ? (_activityCategory == 0 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0903) : UiText.Get(UiTextIds.UI_GAMEPLAY_0904)) : string.Empty;
            if (state.Length != 0) NativeStatus(state, 548, total == 0 ? 348 : 627, 1180, !string.IsNullOrEmpty(_activityError));
            if (!string.IsNullOrEmpty(_activityPreferences.Error)) NativeStatus(_activityPreferences.Error, 548, total == 0 ? 394 : 627, 1180, true);
            RenderActivityVitality();
            if (_activityDetails != 0) RenderActivityDetails(_activities.Activities.First(a => a.ActivityId == _activityDetails));
            if (_activityUtility != 0) RenderActivityUtility();
            if (_activityTools) RenderActivityTools();
            if (_activityClaimConfirmation != 0) RenderActivityClaimConfirmation();
        }

        private void RenderActivityCard(UnityEngine.Transform parent, PlayerActivityInfo activity, float x, float y)
        {
            var card = QdaoUguiFactory.CreateRect("Activity_" + activity.ActivityId, parent, x, y, 410, 495);
            NativeArt(card, "activity-card", 0, 0, 410, 495);
            bool isFestival = IsFestivalBeastActivity(activity);
            bool isTravelPass = IsTravelPassActivity(activity);
            bool isAppearance = IsAppearanceShowcaseActivity(activity);
            bool isSpiritShop = IsSpiritShopShowcaseActivity(activity);
            RenderActivityEntryIcon(card, activity, 24, 21, 155);
            NativeText(card, ActivityName(activity), 196, 15, 200, 62, 34);
            string status = isFestival && activity.HasClaimableReward ? UiText.Get(UiTextIds.UI_GAMEPLAY_0905)
                : isTravelPass && activity.HasClaimableReward ? UiText.Get(UiTextIds.UI_GAMEPLAY_0906)
                : (int)activity.Status == 0 ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0022) : ActivityStatus(activity.Status);
            string badge = (int)activity.Category == 2 ? "activity-badge-blue" : (int)activity.Category == 3 ? "activity-badge-pink" : "activity-badge-green";
            NativeArt(card, badge, 200, 80, 115, 40);
            NativeText(card, status, 200, 80, 115, 40, 22, Cream, TextAlignmentOptions.Center);
            NativeButton(card, "ActivityDetails_" + activity.ActivityId, UiText.Get(UiTextIds.UI_BATTLE_0138), "bag-tab-normal", 322, 80, 74, 40,
                () => { _activityDetails = activity.ActivityId; Render(); }, font: 19);
            var mission = ActivityMission(activity);
            bool importantReason = !string.IsNullOrWhiteSpace(_missionError) || _missionActionBusy || !string.IsNullOrWhiteSpace(activity.UnavailableReason);
            string summary = importantReason ? ActivityReason(activity, mission) : string.IsNullOrWhiteSpace(activity.Description) ? ActivityReason(activity, mission) : UiText.ResolveServerText(activity.Description);
            NativeText(card, summary, 201, 129, 190, 64, 24, !string.IsNullOrWhiteSpace(_missionError) ? QdaoUguiTheme.Html("#9A442D") : Ink, wrap: true).overflowMode = TextOverflowModes.Ellipsis;
            NativeArt(card, "activity-progress-label", 44, 216, 55, 29);
            // Activity completion counts are authoritative. Mission objective progress is a separate fact.
            var completion = NativeText(card, ActivityCounts(activity), 0, 0, 1, 1, 1); completion.name = "ActivityCompletionCount"; completion.enabled = false;
            string count = !activity.CompletionCountKnown ? "—/—" : activity.CompletedCount + "/" + (activity.CompletionLimit == 0 ? "—" : activity.CompletionLimit.ToString());
            NativeText(card, count, 250, 208, 116, 43, 28, Ink, TextAlignmentOptions.MidlineRight).name = "ActivityProgress";
            NativeArt(card, "activity-reward-heading", 26, 257, 359, 36).name = "ActivityRewardHeading";
            var rewards = QdaoUguiFactory.CreateRect("ActivityRewards", card, 72, 297, 268, 112);
            for (int i = 0; i < 2; ++i)
            {
                float left = i * 148;
                NativeArt(rewards, "activity-reward-empty-frame", left, 0, 120, 112).name = "ActivityRewardEmptySlot_" + i;
                var reward = activity.Rewards.ElementAtOrDefault(i);
                if (reward == null) NativeText(rewards, "—", left, 34, 120, 44, 25, Muted, TextAlignmentOptions.Center);
                else
                {
                    if (!string.IsNullOrWhiteSpace(reward.IconKey)) ItemIcon(rewards, reward.IconKey, left + 15, 6, 80);
                    else NativeText(rewards, string.IsNullOrWhiteSpace(reward.Name) ? UiText.Get(UiTextIds.GAME_MAIL_0009) + reward.ItemConfigId : reward.Name, left + 5, 8, 110, 72, 22, Ink, TextAlignmentOptions.Center, true);
                    NativeText(rewards, "×" + reward.Count, left + 5, 81, 110, 27, 22, Ink, TextAlignmentOptions.MidlineRight);
                }
            }
            string actionText = isFestival
                ? (activity.HasClaimableReward ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0092) : (int)activity.Status == 2 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0907) : UiText.Get(UiTextIds.UI_FESTIVALBEAST_0014))
                : isTravelPass ? (activity.HasClaimableReward ? UiText.Get(UiTextIds.UI_GAMEPLAY_0908) : UiText.Get(UiTextIds.UI_GAMEPLAY_0909))
                : isAppearance ? UiText.Get(UiTextIds.UI_GAMEPLAY_0910)
                : isSpiritShop ? UiText.Get(UiTextIds.UI_GAMEPLAY_0911)
                : (_missionActionBusy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0166) : mission != null ? UiText.Get(UiTextIds.UI_GAMEPLAY_0912) : UiText.Get(UiTextIds.UI_GAMEPLAY_0913));
            bool isJoinAction = !isFestival && !isTravelPass && !isAppearance && !isSpiritShop && !_missionActionBusy && mission == null;
            NativeButton(card, "ActivityAction_" + activity.ActivityId, actionText,
                "activity-button", 41, 412, 327, 66, () => UseActivity(activity.ActivityId), CanUseActivity(activity, mission), 32, true,
                letteringTextId: isJoinAction ? UiTextIds.UI_GAMEPLAY_0913 : UiTextIds.None);
        }

        private void RenderActivityTools()
        {
            var panel = ActivityPanel(_body, "ActivityToolsPanel", 526, 164, 1238, 468);
            NativeText(panel, UiText.Get(UiTextIds.UI_GAMEPLAY_0914), 30, 17, 800, 53, 35);
            NativeButton(panel, "CloseActivityTools", UiText.Get(UiTextIds.UI_FESTIVALBEAST_0013), "bag-tab-normal", 1040, 20, 167, 49, () => { _activityTools = false; Render(); }, font: 23);
            NativeText(panel, UiText.Get(UiTextIds.UI_GAMEPLAY_0915), 30, 92, 164, 44, 28);
            string[] categories = { UiText.Get(UiTextIds.UI_GAMEPLAY_0895), UiText.Get(UiTextIds.UI_GAMEPLAY_0916), UiText.Get(UiTextIds.UI_GAMEPLAY_0893), UiText.Get(UiTextIds.UI_GAMEPLAY_0896), UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0120), UiText.Get(UiTextIds.UI_GAMEPLAY_0897) };
            for (int i = 0; i < categories.Length; ++i)
            {
                int category = i; bool selected = _activityCategory == i;
                NativeButton(panel, "ActivityCategory_" + i, categories[i], selected ? "bag-tab-selected" : "bag-tab-normal",
                    200 + i % 3 * 330, 83 + i / 3 * 67, 310, 58,
                    () => { _activityTools = false; SetActivityFilters(category, _activityRewardFilter); }, font: 29, jade: selected);
            }
            NativeText(panel, UiText.Get(UiTextIds.UI_GAMEPLAY_0917), 30, 238, 164, 44, 28);
            string[] rewards = { UiText.Get(UiTextIds.UI_BATTLE_0091), UiText.Get(UiTextIds.UI_BATTLE_0149), UiText.Get(UiTextIds.UI_GAMEPLAY_0918), UiText.Get(UiTextIds.GAME_JUBAOZHAI_0030), UiText.Get(UiTextIds.UI_ATTRIBUTE_0064) };
            for (int i = 0; i < rewards.Length; ++i)
            {
                int filter = i; bool selected = _activityRewardFilter == i;
                NativeButton(panel, "ActivityRewardFilter_" + i, rewards[i], selected ? "bag-tab-selected" : "bag-tab-normal",
                    200 + i * 195, 232, 184, 52, () => { _activityTools = false; SetActivityFilters(_activityCategory, filter); }, font: 27, jade: selected);
            }
            NativeText(panel, UiText.Get(UiTextIds.UI_GAMEPLAY_0919), 30, 310, 164, 44, 28);
            string[] statuses = { UiText.Get(UiTextIds.UI_GAMEPLAY_0920), UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0121), UiText.Get(UiTextIds.UI_GAMEPLAY_0867) };
            for (int i = 0; i < statuses.Length; ++i)
            {
                int filter = i; bool selected = _activityFilter == i;
                NativeButton(panel, "ActivityStatusFilter_" + i, statuses[i], selected ? "bag-tab-selected" : "bag-tab-normal",
                    200 + i * 330, 300, 310, 52, () => { _activityFilter = filter; _activityScroll = 1; _activityTools = false; Render(); }, font: 27, jade: selected);
            }
            var vitality = _activities?.Vitality;
            if (vitality != null && vitality.Available)
                NativeText(panel, UiText.Get(UiTextIds.UI_GAMEPLAY_0921) + ActivityTime(vitality.PeriodStartsAtMs) + UiText.Get(UiTextIds.UI_GAMEPLAY_0922) + ActivityTime(vitality.PeriodEndsAtMs) +
                    UiText.Get(UiTextIds.UI_GAMEPLAY_0923) + ActivityTime(vitality.PeriodEndsAtMs) + " UTC+8", 30, 359, 1170, 28, 17, Muted);
            NativeButton(panel, "ClearActivityFilters", UiText.Get(UiTextIds.UI_GAMEPLAY_0924), "bag-tab-normal", 30, 394, 155, 47,
                () => { _activityTools = false; _activityFilter = 0; SetActivityFilters(-1, 0); }, font: 21);
            NativeButton(panel, "ActivityStatistics", UiText.Get(UiTextIds.UI_GAMEPLAY_0925), "bag-tab-normal", 197, 394, 108, 47, () => { _activityTools = false; _activityUtility = 1; Render(); }, _activities != null, 21);
            NativeButton(panel, "ActivityReminder", UiText.Get(UiTextIds.UI_GAMEPLAY_0926), "bag-tab-normal", 316, 394, 108, 47, null, false, 21);
            NativeButton(panel, "ActivityNotifications", UiText.Get(UiTextIds.UI_GAMEPLAY_0927), "bag-tab-normal", 435, 394, 108, 47, null, false, 21);
            NativeButton(panel, "ActivityMainTab", UiText.Get(UiTextIds.UI_GAMEPLAY_0869), "bag-tab-selected", 566, 394, 157, 47, null, false, 25, true);
            NativeButton(panel, "ActivityChallengeTab", UiText.Get(UiTextIds.UI_GAMEPLAY_0928), "bag-tab-normal", 740, 394, 157, 47, () => ActivityChallengeRequested?.Invoke(), ActivityChallengeRequested != null, 25);
            NativeButton(panel, "ActivityContestTab", UiText.Get(UiTextIds.UI_GAMEPLAY_0929), "bag-tab-normal", 914, 394, 157, 47, () => ActivityContestRequested?.Invoke(), ActivityContestRequested != null, 25);
            string navigationReason = ActivityChallengeRequested == null && ActivityContestRequested == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_0930) :
                ActivityChallengeRequested == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_0931) : ActivityContestRequested == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_0932) : string.Empty;
            NativeText(panel, UiText.Get(UiTextIds.UI_GAMEPLAY_0933) + navigationReason, 30, 444, 1145, 24, 17, Muted);
        }

        private static void RenderActivityEntryIcon(UnityEngine.Transform parent, PlayerActivityInfo activity, float x, float y, float size)
        {
            if (IsFestivalBeastActivity(activity))
            {
                var portrait = Resources.Load<Sprite>("UI/Ugui/FestivalBeastV1/beast_portrait");
                if (portrait != null)
                {
                    var img = QdaoUguiFactory.CreateImage("FestivalPortrait", parent, x, y, size, size, portrait, false);
                    img.preserveAspect = true;
                    return;
                }
            }
            else
            {
                string dedicatedPath = IsTravelPassActivity(activity) ? "UI/Ugui/TravelPassV1/travel_pass_card_icon"
                    : IsAppearanceShowcaseActivity(activity) ? "UI/Ugui/TravelPassV1/showcase_appearance_icon"
                    : IsSpiritShopShowcaseActivity(activity) ? "UI/Ugui/TravelPassV1/showcase_spirit_shop_icon"
                    : null;
                if (dedicatedPath != null)
                {
                    string objName = IsTravelPassActivity(activity) ? "TravelPassCardIcon"
                        : IsAppearanceShowcaseActivity(activity) ? "AppearanceShowcaseIcon"
                        : "SpiritShopShowcaseIcon";
                    var sprite = (!string.IsNullOrWhiteSpace(activity.IconKey) ? Resources.Load<Sprite>(activity.IconKey) : null)
                        ?? Resources.Load<Sprite>(dedicatedPath);
                    if (sprite != null)
                    {
                        var img = QdaoUguiFactory.CreateImage(objName, parent, x, y, size, size, sprite, false);
                        img.preserveAspect = true;
                        return;
                    }
                }
            }
            if (!string.IsNullOrWhiteSpace(activity.IconKey)) ItemIcon(parent, activity.IconKey, x, y, size);
        }

        private void RenderActivityDetails(PlayerActivityInfo activity)
        {
            var panel = ActivityPanel(_body, "ActivityDetailsPanel", 526, 164, 1238, 468);
            RenderActivityEntryIcon(panel, activity, 23, 20, 91);
            NativeText(panel, ActivityName(activity), 133, 18, 745, 55, 36);
            bool favorite = _activityPreferences.Contains(activity.ActivityId, activity.DefinitionKey);
            NativeButton(panel, "FavoriteActivity_" + activity.ActivityId, favorite ? UiText.Get(UiTextIds.UI_GAMEPLAY_0934) : UiText.Get(UiTextIds.UI_GAMEPLAY_0935), favorite ? "bag-tab-selected" : "bag-tab-normal", 895, 22, 148, 49,
                () => { _activityPreferences.Toggle(activity.ActivityId, activity.DefinitionKey, ActivityName(activity)); Render(); },
                _activityPreferences.CanSave && !string.IsNullOrWhiteSpace(activity.DefinitionKey), 22, jade: favorite);
            NativeButton(panel, "CloseActivityDetails_" + activity.ActivityId, UiText.Get(UiTextIds.UI_FESTIVALBEAST_0013), "bag-tab-normal", 1050, 22, 163, 49,
                () => { _activityDetails = 0; Render(); }, font: 23);
            string description = string.IsNullOrWhiteSpace(activity.Description) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0936) : UiText.ResolveServerText(activity.Description);
            string period = string.IsNullOrWhiteSpace(activity.CompletionPeriod) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0937) : UiText.ResolveServerText(activity.CompletionPeriod);
            string details = ActivitySchedule(activity) + "\n" + ActivityCounts(activity) + " · " + period + "\n" +
                (_activities?.Vitality?.Available == true ? UiText.Get(UiTextIds.UI_GAMEPLAY_0938) + activity.VitalityPoints : UiText.Get(UiTextIds.UI_GAMEPLAY_0939)) + UiText.Get(UiTextIds.UI_GAMEPLAY_0940) + ActivityRewardText(activity.Rewards) + "\n\n" + description;
            NativeParagraph(panel, details, 33, 120, 1166, 230, 26);
            var mission = ActivityMission(activity);
            NativeText(panel, ActivityReason(activity, mission), 33, 369, 836, 39, 24, Muted);
            string detailAction = IsTravelPassActivity(activity) ? (activity.HasClaimableReward ? UiText.Get(UiTextIds.UI_GAMEPLAY_0908) : UiText.Get(UiTextIds.UI_GAMEPLAY_0909))
                : IsAppearanceShowcaseActivity(activity) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0910)
                : IsSpiritShopShowcaseActivity(activity) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0911)
                : mission != null ? UiText.Get(UiTextIds.UI_GAMEPLAY_0912) : UiText.Get(UiTextIds.UI_GAMEPLAY_0295);
            NativeButton(panel, "ActivityDetailAction_" + activity.ActivityId, detailAction, "activity-button", 971, 371, 228, 62,
                () => UseActivity(activity.ActivityId), CanUseActivity(activity, mission), 29, true);
            if (!_activityPreferences.CanSave || string.IsNullOrWhiteSpace(activity.DefinitionKey))
                NativeText(panel, !_activityPreferences.CanSave ? UiText.Get(UiTextIds.UI_GAMEPLAY_0941) : UiText.Get(UiTextIds.UI_GAMEPLAY_0942), 33, 418, 886, 31, 20, Muted);
        }

        private void RenderActivityVitality()
        {
            var vitality = _activities?.Vitality;
            // Durable recovery, period identity and eligibility remain backend-owned.
            if (!string.IsNullOrEmpty(_activityRewardError)) NativeStatus(_activityRewardError, 543, 627, 1205, true);
            else if (_activityRewardBusy) NativeStatus(UiText.Get(UiTextIds.UI_GAMEPLAY_0943), 543, 627, 1205);
            NativeText(_body, UiText.Get(UiTextIds.UI_GAMEPLAY_0944), 545, 683, 170, 57, 34);
            bool available = vitality != null && vitality.Available;
            NativeText(_body, available ? vitality.Points + "/" + vitality.PointsLimit : "—/—", 715, 683, 100, 57, 27, available ? Ink : Muted).name = "ActivityVitalityPoints";
            var track = QdaoUguiFactory.CreateImage("ActivityVitalityTrack", _body,
                799, 697, 650, 29, NativeSprite("activity-vitality-empty-track"), false);
            track.type = Image.Type.Sliced; track.preserveAspect = false; track.pixelsPerUnitMultiplier = 1f;
            float ratio = available && vitality.PointsLimit > 0 ? Mathf.Clamp01((float)vitality.Points / vitality.PointsLimit) : 0;
            var fill = QdaoUguiFactory.CreateImage("ActivityVitalityFill", _body,
                799, 697, 650 * ratio, 29, NativeSprite("activity-vitality-source-fill"), false);
            fill.type = Image.Type.Sliced; fill.preserveAspect = false; fill.pixelsPerUnitMultiplier = 1f; fill.enabled = ratio > 0;
            if (!available)
            {
                string unavailable = vitality == null || string.IsNullOrEmpty(vitality.UnavailableReason) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0945) : UiText.ResolveServerText(vitality.UnavailableReason);
                NativeText(_body, unavailable, 799, 737, 650, 26, 18, Muted);
                string[] art = { "activity-chest-inactive-purple", "activity-chest-inactive-purple", "activity-chest-inactive-red", "activity-chest-inactive-red-last" };
                float[] x = { 946, 1094, 1237, 1376 };
                for (int i = 0; i < art.Length; ++i)
                    NativeArt(_body, art[i], x[i], 665, 73, 66).name = "ActivityVitalityUnavailableChest_" + i;
            }
            else
            {
                // Any number of real thresholds stays reachable; the first four occupy the original chest strip.
                var rewards = vitality.Rewards.OrderBy(r => r.RequiredPoints).ThenBy(r => r.ThresholdId).ToList();
                var area = NativeScroll(_body, "ActivityVitalityRewardsScroll", 943, 656, 510, 111, 111, 1, _ => { }, true, Math.Max(510, rewards.Count * 143 - 61));
                for (int i = 0; i < rewards.Count; ++i)
                {
                    var reward = rewards[i]; string state = reward.Claimed ? (reward.Durable ? UiText.Get(UiTextIds.UI_CORELOOP_0292) : UiText.Get(UiTextIds.UI_GAMEPLAY_0946)) : reward.CanClaim ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0188) : vitality.Points < reward.RequiredPoints ? UiText.Get(UiTextIds.UI_CORELOOP_0293) : UiText.Get(UiTextIds.UI_GAMEPLAY_0947);
                    var button = NativeHit(area, "ActivityVitalityChest_" + reward.ThresholdId, "", i * 143, 0, 82, 111,
                        () => { _activityClaimConfirmation = reward.ThresholdId; _activityClaimRule = vitality.RuleId;
                            _activityClaimPeriod = vitality.PeriodId; _activityClaimRevision = vitality.ConfigurationRevision; Render(); }, !_activityRewardBusy);
                    NativeArt(button.transform, i < 2 ? "activity-chest-inactive-purple" : "activity-chest-inactive-red", 3, 9, 73, 66);
                    var label = NativeText(button.transform, UiText.Format(UiTextIds.UI_GAMEPLAY_0948, reward.RequiredPoints, state), -24, 75, 130, 36, 14, Muted, TextAlignmentOptions.Center);
                    label.textWrappingMode = TextWrappingModes.Normal; label.overflowMode = TextOverflowModes.Overflow;
                }
            }
            NativeButton(_body, "ActivityCalendar", UiText.Get(UiTextIds.UI_GAMEPLAY_0949), "bag-button-normal", 1564, 684, 194, 66,
                () => { _activityTools = false; _activityUtility = 2; Render(); }, _activities != null, 32, letteringTextId: UiTextIds.UI_GAMEPLAY_0949);
        }

        private void RenderActivityClaimConfirmation()
        {
            var vitality = _activities?.Vitality;
            var reward = vitality?.Rewards.FirstOrDefault(r => r.ThresholdId == _activityClaimConfirmation);
            if (vitality == null || !vitality.Available || reward == null || vitality.RuleId != _activityClaimRule ||
                vitality.PeriodId != _activityClaimPeriod || vitality.ConfigurationRevision != _activityClaimRevision)
            { _activityClaimConfirmation = 0; return; }
            var shade = QdaoUguiFactory.CreateRect("ActivityConfirmationShade", _body, 526, 164, 1238, 468).gameObject.AddComponent<Image>();
            shade.color = new Color(.02f, .12f, .08f, .48f); shade.raycastTarget = true;
            var panel = ActivityPanel(_body, "ActivityClaimConfirmation", 750, 245, 780, 329);
            NativeText(panel, UiText.Format(UiTextIds.UI_GAMEPLAY_0950, reward.RequiredPoints), 28, 19, 723, 52, 34);
            NativeParagraph(panel, ActivityRewardText(reward.Items), 28, 86, 723, 109, 25);
            string reason = reward.Claimed ? (reward.Durable ? UiText.Get(UiTextIds.UI_GAMEPLAY_0951) : UiText.Get(UiTextIds.UI_GAMEPLAY_0952)) : !reward.CanClaim ? UiText.ResolveServerText(reward.UnavailableReason) : string.Empty;
            NativeText(panel, reason, 28, 203, 723, 39, 22, Muted);
            uint rule = vitality.RuleId, threshold = reward.ThresholdId;
            ulong period = vitality.PeriodId, revision = vitality.ConfigurationRevision;
            NativeButton(panel, "ConfirmActivityReward", _activityRewardBusy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0166) : UiText.Get(UiTextIds.UI_GAMEPLAY_0704), "bag-button-primary", 421, 255, 330, 54,
                () =>
                {
                    var latest = _activities?.Vitality;
                    var current = latest?.Rewards.FirstOrDefault(r => r.ThresholdId == threshold);
                    if (!ActivitySnapshotUsable || _activityRewardBusy || latest == null || !latest.Available ||
                        latest.RuleId != rule || latest.PeriodId != period || latest.ConfigurationRevision != revision ||
                        current == null || !current.CanClaim || current.Claimed) return;
                    _activityClaimConfirmation = 0;
                    ActivityRewardClaimRequested?.Invoke(rule, period, threshold, revision);
                }, ActivitySnapshotUsable && !_activityRewardBusy && reward.CanClaim && !reward.Claimed && ActivityRewardClaimRequested != null, 28, true);
            NativeButton(panel, "CancelActivityReward", UiText.Get(UiTextIds.UI_GAMEPLAY_0140), "bag-button-normal", 28, 255, 330, 54,
                () => { _activityClaimConfirmation = 0; Render(); }, font: 28);
        }

        private void RenderActivityUtility()
        {
            var panel = ActivityPanel(_body, "ActivityUtilityPanel", 526, 164, 1238, 468);
            NativeText(panel, _activityUtility == 1 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0953) : UiText.Get(UiTextIds.UI_GAMEPLAY_0954), 30, 17, 990, 53, 35);
            NativeHit(panel, "CloseActivityUtility", UiText.Get(UiTextIds.UI_FESTIVALBEAST_0013), 1040, 20, 167, 49, () => { _activityUtility = 0; Render(); }, font: 25);
            var source = _activities?.Activities.OrderBy(a => a.StartsAtMs).ThenBy(a => a.ActivityId).ToList() ?? new List<PlayerActivityInfo>();
            var content = NativeScroll(panel, "ActivityUtilityScroll", 30, 90, 1176, 347, Math.Max(347, source.Count * 105), 1, _ => { });
            for (int i = 0; i < source.Count; ++i)
            {
                var activity = source[i];
                NativeText(content, ActivityName(activity), 6, i * 105, 398, 39, 28);
                NativeText(content, _activityUtility == 1 ? ActivityCounts(activity) + " · " + (string.IsNullOrEmpty(activity.CompletionPeriod) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0955) : UiText.ResolveServerText(activity.CompletionPeriod)) : ActivitySchedule(activity),
                    408, i * 105, 754, 92, 25, Muted, wrap: true);
            }
            if (source.Count == 0) NativeText(content, UiText.Get(UiTextIds.UI_GAMEPLAY_0956), 20, 77, 1100, 55, 29, Muted, TextAlignmentOptions.Center);
        }

    }
}
