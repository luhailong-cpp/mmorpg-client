using System;
using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Game.Onboarding;
using MmorpgClient.Game.PlayerFeatures;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Gameplay.GameplayUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>任务栏只派生展示；所有进度和动作能力均来自同一任务快照。</summary>
    public sealed class QuestHudContent : IDisposable
    {
        public event Action<uint, uint> DetailsRequested;
        public event Action<MissionNavigationTarget> NavigateRequested;
        public event Action ListRequested;
        public event Action RefreshRequested;
        public RectTransform Root { get; }
        private readonly RectTransform _cards;
        private readonly ScrollRect _scroll;
        private readonly TMP_Text _status, _count;
        private readonly Button _refresh;
        private readonly HashSet<ulong> _expanded = new();
        private MissionTrackingState _tracking;
        private GetMissionListResponse _snapshot;
        private bool _loading, _busy;
        private string _error;
        private bool _disposed;

        public QuestHudContent(UnityEngine.Transform mount)
        {
            Root = QdaoUguiFactory.CreateRect("QuestHudContent", mount, 0, 0, 416, 582);
            _count = Label(Root, UiText.Get(UiTextIds.UI_GAMEPLAY_1060), 16, 2, 264, 34, 24);
            _refresh = Control(Root, "QuestRefresh", UiText.Get(UiTextIds.UI_BATTLE_0456), 310, 1, 96, 34,
                () => RefreshRequested?.Invoke(), 19);
            var viewport = QdaoUguiFactory.CreateRect("QuestCardsViewport", Root, 6, 40, 404, 430);
            var hit = viewport.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            _cards = QdaoUguiFactory.CreateRect("QuestCards", viewport, 0, 0, 404, 430);
            _scroll = viewport.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = viewport; _scroll.content = _cards;
            _scroll.horizontal = false; _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 48;
            Control(Root, "QuestScrollUp", UiText.Get(UiTextIds.UI_GAMEPLAY_1061), 12, 476, 80, 32,
                () => MoveScroll(-240), 18);
            Control(Root, "QuestScrollDown", UiText.Get(UiTextIds.UI_GAMEPLAY_1062), 98, 476, 80, 32,
                () => MoveScroll(240), 18);
            Control(Root, "QuestList", UiText.Get(UiTextIds.UI_GAMEPLAY_1063), 248, 476, 158, 36,
                () => ListRequested?.Invoke(), 21);
            var auto = Control(Root, "QuestAutoTrackingUnavailable", UiText.Get(UiTextIds.UI_GAMEPLAY_1064), 12, 514, 206, 32, null, 17);
            auto.interactable = false;
            Label(Root, UiText.Get(UiTextIds.UI_GAMEPLAY_1065), 230, 514, 178, 32, 17, Muted);
            _status = Label(Root, UiText.Get(UiTextIds.UI_GAMEPLAY_1066), 44, 540, 328, 24, 17, Muted);
            UiText.LanguageChanged += HandleLanguageChanged;
            RenderCards();
        }

        /// <summary>任务卡片里的进度与目标是拼出来的，切语种时整份重画。</summary>
        private void HandleLanguageChanged(string _) { if (!_disposed) RenderCards(); }

        public void SetData(GetMissionListResponse snapshot, bool loading, string error, bool busy,
            MissionTrackingState tracking)
        {
            if (!EnsureAlive()) return;
            bool changed = !Equals(_snapshot, snapshot) || !ReferenceEquals(_tracking, tracking);
            if (!ReferenceEquals(_tracking, tracking))
            {
                if (_tracking != null) _tracking.OnChanged -= TrackingChanged;
                _tracking = tracking;
                if (_tracking != null) _tracking.OnChanged += TrackingChanged;
            }
            _snapshot = snapshot; _loading = loading; _error = error; _busy = busy;
            _refresh.interactable = !loading && !busy;
            _status.text = !string.IsNullOrWhiteSpace(error)
                ? snapshot == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_1067) : UiText.Get(UiTextIds.UI_GAMEPLAY_1068)
                : loading ? snapshot == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_1069) : UiText.Get(UiTextIds.UI_GAMEPLAY_1070)
                : snapshot == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_1066) : UiText.Get(UiTextIds.UI_GAMEPLAY_1071);
            if (changed) RenderCards();
        }

        private void TrackingChanged() { if (!_disposed) RenderCards(); }

        private void RenderCards()
        {
            if (!EnsureAlive()) return;
            float offset = _cards.anchoredPosition.y;
            Clear(_cards);
            var missions = _snapshot?.Missions.Where(IsVisibleMission)
                .OrderByDescending(m => _tracking != null && _tracking.CurrentKey == MissionKey(m))
                .ThenByDescending(m => _tracking?.IsTracked(MissionKey(m)) ?? false)
                .ThenBy(m => m.Scope).ThenBy(m => m.MissionId).ToList() ?? new List<PlayerMissionInfo>();
            _expanded.RemoveWhere(key => !missions.Any(m => MissionKey(m) == key));
            _count.text = UiText.Get(UiTextIds.UI_GAMEPLAY_1072) + missions.Count;
            float y = 0;
            foreach (var mission in missions) y += CreateCard(mission, y) + 8;
            if (missions.Count == 0)
            {
                string empty = _snapshot == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_1073) : UiText.Get(UiTextIds.UI_GAMEPLAY_1074);
                var label = Label(_cards, empty, 20, 120, 368, 110, 24, Muted);
                label.textWrappingMode = TextWrappingModes.Normal;
            }
            _cards.sizeDelta = new Vector2(404, Math.Max(430, y));
            _cards.anchoredPosition = new Vector2(0, Mathf.Clamp(offset, 0, Math.Max(0, y - 430)));
        }

        private float CreateCard(PlayerMissionInfo mission, float y)
        {
            ulong key = MissionKey(mission);
            bool tracked = _tracking?.IsTracked(key) ?? false;
            bool expanded = _expanded.Contains(key);
            var card = QdaoUguiFactory.CreateRect($"QuestCard_{mission.Scope}_{mission.MissionId}", _cards, 0, y, 404, 100);
            // 使用 team-ui-v2 同风格细边宣纸卡片切图，避免生硬纯色方块与外框割裂。
            var cardSprite = Resources.Load<Sprite>(tracked
                ? "UI/Ugui/WorldHudV3/quest_card_tracked"
                : "UI/Ugui/WorldHudV3/quest_card_normal");
            var panel = QdaoUguiFactory.CreateImage("QuestCardSurface", card, 0, 0, 404, 100, cardSprite, true);
            if (cardSprite != null)
            {
                panel.type = cardSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                panel.color = Color.white;
            }
            else
            {
                panel.color = QdaoUguiTheme.Html(tracked ? "#EEF5E8" : "#FAF5E8");
                var edge = panel.gameObject.AddComponent<Outline>();
                edge.effectColor = QdaoUguiTheme.Html(tracked ? "#8EA88E" : "#D0BF9B");
                edge.effectDistance = new Vector2(1, -1);
            }
            panel.raycastTarget = true;
            var open = panel.gameObject.AddComponent<Button>(); open.targetGraphic = panel;
            open.onClick.AddListener(() => DetailsRequested?.Invoke(mission.Scope, mission.MissionId));
            var category = Label(card, Category(mission), 12, 6, 70, 28, 17, Muted);
            category.name = "QuestCategory";
            var title = Label(card, MissionName(mission), 86, 5, 310, 29, 23);
            title.name = "QuestTitle";
            QdaoUguiTheme.ApplyEmphasisTypography(title, true);
            title.textWrappingMode = TextWrappingModes.Normal;
            float titleHeight = Math.Max(29, title.GetPreferredValues(title.text, 310, float.PositiveInfinity).y + 2);
            title.rectTransform.sizeDelta = new Vector2(310, titleHeight);
            float next = 5 + titleHeight;
            var goals = mission.Objectives.OrderBy(g => g.ObjectiveIndex).ToList();
            if (mission.Status == (PlayerMissionStatus)4)
            {
                next += Paragraph(card, string.IsNullOrWhiteSpace(mission.UnavailableReason) ? UiText.Get(UiTextIds.UI_GAMEPLAY_1075) : UiText.ResolveServerText(mission.UnavailableReason),
                    next, "QuestFailure");
            }
            if (expanded)
            {
                foreach (var goal in goals) next += Objective(card, mission, goal, next);
                if (goals.Count == 0) next += Paragraph(card, UiText.Get(UiTextIds.UI_GAMEPLAY_1013), next, "QuestNoObjectives");
            }
            else if (mission.Status != (PlayerMissionStatus)4)
            {
                var goal = goals.FirstOrDefault(g => !g.Completed) ?? goals.FirstOrDefault();
                if (goal != null) next += Objective(card, mission, goal, next);
                else next += Paragraph(card, mission.Status == (PlayerMissionStatus)3 ? UiText.Get(UiTextIds.UI_GAMEPLAY_1076) : UiText.Get(UiTextIds.UI_GAMEPLAY_1013), next, "QuestNoObjectives");
            }
            if (goals.Count > 1)
                next += Paragraph(card, UiText.Format(UiTextIds.UI_GAMEPLAY_1077,goals.Count,goals.Count(g => g.Completed)), next, "QuestGoalSummary");
            var toggle = Control(card, "QuestTrack_" + key, tracked ? UiText.Get(UiTextIds.UI_GAMEPLAY_1020) : UiText.Get(UiTextIds.UI_GAMEPLAY_1078), 270, next, 126, 32,
                () => _tracking?.Toggle(mission), 18);
            toggle.interactable = _tracking != null && ((int)mission.Status == 1 || (int)mission.Status == 3);
            Control(card, "QuestExpand_" + key, expanded ? UiText.Get(UiTextIds.UI_GAMEPLAY_1079) : UiText.Get(UiTextIds.UI_GAMEPLAY_1080), 12, next, 126, 32,
                () => { if (!_expanded.Add(key)) _expanded.Remove(key); RenderCards(); }, 18).interactable = goals.Count > 1;
            Control(card, "QuestDetails_" + key, MissionStatus(mission.Status), 146, next, 116, 32,
                () => DetailsRequested?.Invoke(mission.Scope, mission.MissionId), 18);
            float height = next + 36;
            if (StarterOnboardingModels.TryResolveMissionNavigation(mission, out var navTarget))
            {
                var capturedTarget = navTarget;
                string navLabel = navTarget.Kind == MissionNavigationKind.OpenMissionClaim
                    ? UiText.Get(UiTextIds.GAME_ONBOARD_BTN_CLAIM_MISSION)
                    : UiText.Get(UiTextIds.GAME_ONBOARD_BTN_ROADSIGN_GO);
                Control(card, "QuestNavigate_" + key, navLabel, 12, height, 384, 32,
                    () => NavigateRequested?.Invoke(capturedTarget), 18);
                height += 36;
            }
            card.sizeDelta = new Vector2(408, height); panel.rectTransform.sizeDelta = new Vector2(408, height);
            return height;
        }

        private static float Objective(UnityEngine.Transform card, PlayerMissionInfo mission, MissionObjectiveInfo goal, float y)
        {
            string description = string.IsNullOrWhiteSpace(goal.Description) ? UiText.Get(UiTextIds.UI_GAMEPLAY_1081) + ((ulong)goal.ObjectiveIndex + 1) : UiText.ResolveServerText(goal.Description);
            string count = goal.Target == 0 ? goal.Completed ? UiText.Get(UiTextIds.UI_GAMEPLAY_1004) : UiText.Get(UiTextIds.UI_GAMEPLAY_1012) : $"{goal.Progress}/{goal.Target}";
            return Paragraph(card, (goal.Completed ? UiText.Get(UiTextIds.UI_GAMEPLAY_1082) : "") + description + "  " + count, y,
                $"QuestObjective_{mission.Scope}_{mission.MissionId}_{goal.ObjectiveIndex}");
        }

        private static float Paragraph(UnityEngine.Transform parent, string value, float y, string name)
        {
            var text = Label(parent, value, 12, y, 380, 26, 19);
            text.name = name; text.textWrappingMode = TextWrappingModes.Normal;
            float height = Math.Max(26, text.GetPreferredValues(value, 380, float.PositiveInfinity).y + 4);
            text.rectTransform.sizeDelta = new Vector2(380, height);
            return height;
        }
        public static bool IsVisibleMission(PlayerMissionInfo mission)
            => mission != null && ((int)mission.Status == 1 || (int)mission.Status == 3 || (int)mission.Status == 4);
        public static string Category(PlayerMissionInfo mission) => mission.MissionType switch
        { 1 => UiText.Get(UiTextIds.UI_GAMEPLAY_1083), 2 => UiText.Get(UiTextIds.UI_GAMEPLAY_0869), _ => mission.MissionType == 0 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0868) : UiText.Get(UiTextIds.UI_GAMEPLAY_1084) + mission.MissionType };

        private void MoveScroll(float amount)
        {
            if (!EnsureAlive()) return;
            _scroll.StopMovement();
            _cards.anchoredPosition = new Vector2(0, Mathf.Clamp(_cards.anchoredPosition.y + amount, 0, Math.Max(0, _cards.rect.height - 430)));
        }

        private bool EnsureAlive()
        {
            if (_disposed) return false;
            if (Root != null && _cards != null && _scroll != null && _count != null && _status != null && _refresh != null)
                return true;
            // 壳的Unity对象可能先于常驻宿主销毁；迟到的断线/追踪回调须释放订阅，不能再访问控件。
            Dispose();
            return false;
        }
        private static TMP_Text Label(UnityEngine.Transform parent, string value, float x, float y, float w, float h, float size, Color? color = null)
        { var text = Text(parent, value, x, y, w, h, size, color); text.raycastTarget = false; return text; }
        private static Button Control(UnityEngine.Transform parent, string name, string label, float x, float y, float w, float h, Action click, float size)
        {
            var rect = QdaoUguiFactory.CreateRect(name, parent, x, y, w, h);
            var surface = rect.gameObject.AddComponent<Image>();
            var btnSprite = QdaoUguiTheme.TryLoadSprite("UI/Ugui/TeamStyleCommon/win_btn_secondary")
                ?? Resources.Load<Sprite>("UI/Ugui/WorldHudV3/side_collapse_btn");
            if (btnSprite != null)
            {
                surface.sprite = btnSprite;
                surface.type = btnSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                surface.color = Color.white;
            }
            else
            {
                surface.color = QdaoUguiTheme.Html("#F6EFE0");
                var edge = rect.gameObject.AddComponent<Outline>();
                edge.effectColor = QdaoUguiTheme.Html("#C4A76C");
                edge.effectDistance = new Vector2(1, -1);
            }
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, .96f, .86f);
            colors.pressedColor = new Color(.88f, .86f, .78f);
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = new Color(.82f, .82f, .82f, .62f);
            button.colors = colors;
            if (click != null) button.onClick.AddListener(() => click());
            var text = Label(rect, label, 6, 0, w - 12, h, size);
            text.alignment = TextAlignmentOptions.Center;
            return button;
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            UiText.LanguageChanged -= HandleLanguageChanged;
            if (_tracking != null) _tracking.OnChanged -= TrackingChanged;
            _tracking = null;
            if (Root != null)
            { Root.gameObject.SetActive(false); if (Application.isPlaying) UnityEngine.Object.Destroy(Root.gameObject); else UnityEngine.Object.DestroyImmediate(Root.gameObject); }
        }
    }
}
