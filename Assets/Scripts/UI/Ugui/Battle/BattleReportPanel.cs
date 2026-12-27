using System;
using System.Collections.Generic;
using System.Globalization;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Season;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// PVP 战报列表面板(docs/handoff/battle-report-replay-client.md §3):
    ///   - 打开时拉一次 ListBattleReports(单飞、不轮询);
    ///   - 可滚动展示服务端返回的全部条目(最多 100 条),严格保持服务端顺序(不按 battle_id 重排);
    ///   - 每条显示胜负、模式、结束时间、回合数、双方成员(名字/等级/职业与职业图标)与「看回放」按钮;
    ///   - has_replay = false 时置灰为「无回放」;拉取回放期间防连点。
    /// </summary>
    public sealed class BattleReportPanel
    {
        private const float PanelW = 1040f;
        private const float PanelH = 820f;

        private const float ListTop = 186f;
        private const float ListBottomMargin = 86f;
        private const float ListWidth = PanelW - 60f;
        private const float ListHeight = PanelH - ListTop - ListBottomMargin;
        private const float EntryH = 116f;
        private const float EntryGap = 8f;
        private const float ClassIconSize = 28f;
        private const float ClassIconGap = 4f;

        private static readonly ulong MaxUnixMilliseconds = (ulong)DateTimeOffset.MaxValue.ToUnixTimeMilliseconds();
        private static readonly Color WinColor = QdaoUguiTheme.Html("#205B46");

        private readonly BattleUiRoot _owner;
        private readonly RectTransform _root;
        private readonly UiTextButton _refreshButton;
        private readonly UiTextButton _closeButton;
        private readonly TMP_Text _statsText;
        private readonly UiTextButton _filterAllButton;
        private readonly UiTextButton _filterWinButton;
        private readonly UiTextButton _filterLoseButton;
        private readonly UiTextButton _filterModeButton;
        private readonly UiTextButton _bookmarksToggleButton;
        private readonly RectTransform _content;
        private readonly ScrollRect _scroll;
        private readonly TMP_Text _emptyText;
        private readonly TMP_Text _statusText;
        private readonly List<GameObject> _rows = new List<GameObject>();
        private readonly List<(UiTextButton Button, bool HasReplay)> _watchButtons = new List<(UiTextButton, bool)>();
        private readonly List<Match.BattleReportSummary> _allReports = new List<Match.BattleReportSummary>();
        private readonly List<Match.MatchMode> _availableModes = new List<Match.MatchMode>();
        private ulong _myPlayerId;
        private BattleReportVerdictFilter _verdictFilter = BattleReportVerdictFilter.All;
        private Match.MatchMode _modeFilter = Match.MatchMode.Unspecified;
        private bool _showingBookmarks;
        private BattleReplay _inspectedReplay;

        public bool IsVisible => _root != null && _root.gameObject.activeSelf;

        public BattleReportPanel(BattleUiRoot owner, UnityEngine.Transform parent)
        {
            _owner = owner;

            _root = QdaoUguiFactory.CreateCenteredRect("BattleReportPanel", parent, PanelW, PanelH);
            var bg = _root.gameObject.AddComponent<Image>();
            bg.raycastTarget = true;
            QdaoMaster1to1.AttachSafeFit(_root, PanelW + 112f, PanelH + 120f);

            QdaoUguiFactory.CreateText("Title", _root, 24f, 16f, 360f, 44f,
                UiText.Get(UiTextIds.UI_BATTLE_0075), 28f, QdaoUguiTheme.Cream);

            _closeButton = BattleUiWidgets.CreateTextButton("Close", _root, PanelW - 64f, 12f, 48f, 48f,
                "×", 28f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            _closeButton.Button.onClick.AddListener(Hide);

            _refreshButton = BattleUiWidgets.CreateTextButton("Refresh", _root, 30f, 78f, 152f, 46f,
                UiText.Get(UiTextIds.UI_BATTLE_0076), 20f, BattleUiStyle.ButtonPlateAccent, BattleUiStyle.ButtonText);
            _refreshButton.Button.onClick.AddListener(RefreshList);

            _statsText = QdaoUguiFactory.CreateText("StatsSummary", _root, 196f, 82f, PanelW - 226f, 38f,
                UiText.Get(UiTextIds.UI_BATTLE_0077), 18f, QdaoUguiTheme.StatusCream);
            _statsText.overflowMode = TextOverflowModes.Ellipsis;

            _filterAllButton = BattleUiWidgets.CreateTextButton("FilterAll", _root, 30f, 134f, 96f, 40f,
                UiText.Get(UiTextIds.UI_BATTLE_0078), 18f, BattleUiStyle.ButtonPlateAccent, BattleUiStyle.ButtonText);
            _filterAllButton.Button.onClick.AddListener(() => SetVerdictFilter(BattleReportVerdictFilter.All));

            _filterWinButton = BattleUiWidgets.CreateTextButton("FilterWin", _root, 134f, 134f, 96f, 40f,
                UiText.Get(UiTextIds.UI_BATTLE_0079), 18f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            _filterWinButton.Button.onClick.AddListener(() => SetVerdictFilter(BattleReportVerdictFilter.Win));

            _filterLoseButton = BattleUiWidgets.CreateTextButton("FilterLose", _root, 238f, 134f, 96f, 40f,
                UiText.Get(UiTextIds.UI_BATTLE_0080), 18f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            _filterLoseButton.Button.onClick.AddListener(() => SetVerdictFilter(BattleReportVerdictFilter.Lose));

            _filterModeButton = BattleUiWidgets.CreateTextButton("FilterMode", _root, 348f, 134f, 224f, 40f,
                UiText.Get(UiTextIds.UI_BATTLE_0081), 18f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            _filterModeButton.Button.onClick.AddListener(CycleModeFilter);

            _bookmarksToggleButton = BattleUiWidgets.CreateTextButton("BookmarksToggle", _root, 586f, 134f, 210f, 40f,
                UiText.Get(UiTextIds.UI_BATTLE_0082), 18f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            _bookmarksToggleButton.Button.onClick.AddListener(() =>
            {
                _showingBookmarks = !_showingBookmarks;
                _inspectedReplay = null;
                if (_showingBookmarks) SeasonClient.Instance?.RequestState();
                RenderFiltered();
            });

            var viewport = QdaoUguiFactory.CreateRect("Viewport", _root, 30f, ListTop, ListWidth, ListHeight);
            viewport.gameObject.AddComponent<RectMask2D>();
            var surface = viewport.gameObject.AddComponent<Image>();
            surface.color = new Color(1f, 1f, 1f, 0.001f);
            surface.raycastTarget = true;

            _content = QdaoUguiFactory.CreateRect("Content", viewport, 0f, 0f, ListWidth, ListHeight);
            _scroll = viewport.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = viewport;
            _scroll.content = _content;
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = EntryH;
            _scroll.inertia = false;

            _emptyText = QdaoUguiFactory.CreateText("Empty", _root, 30f, ListTop + 24f, ListWidth, 60f,
                UiText.Get(UiTextIds.UI_BATTLE_0083), 22f, QdaoUguiTheme.MutedBrown, TextAlignmentOptions.Center);

            _statusText = BattleUiWidgets.CreateWrappedText("Status", _root,
                30f, PanelH - 78f, ListWidth, 62f,
                string.Empty, 18f, QdaoUguiTheme.StatusCream);

            BattleFidelityArt.ApplyPanel(_root);
            Hide();
        }

        public void Show()
        {
            if (_root != null) _root.gameObject.SetActive(true);
            var season = SeasonClient.Instance;
            if (season != null)
            {
                season.Changed -= HandleSeasonBookmarksChanged;
                season.Changed += HandleSeasonBookmarksChanged;
            }
            RefreshInteractable();
        }

        public void Hide()
        {
            var season = SeasonClient.Instance;
            if (season != null) season.Changed -= HandleSeasonBookmarksChanged;
            if (_root != null) _root.gameObject.SetActive(false);
        }

        private void HandleSeasonBookmarksChanged()
        {
            if (IsVisible && _showingBookmarks && _inspectedReplay == null)
                RenderFiltered();
        }

        public void Toggle()
        {
            if (IsVisible) Hide();
            else Show();
        }

        public void SetStatus(string value)
        {
            if (_statusText != null) _statusText.text = value ?? string.Empty;
        }

        public void RefreshList()
        {
            var reports = _owner?.Reports;
            if (reports == null) { SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0084)); return; }
            if (reports.RefreshList())
            {
                SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0085));
            }
            RefreshInteractable();
        }

        public void RefreshInteractable()
        {
            var reports = _owner?.Reports;
            bool listing = reports != null && reports.IsListing;
            bool fetching = reports != null && reports.IsFetching;
            _refreshButton?.SetInteractable(!listing);
            foreach (var (button, hasReplay) in _watchButtons)
            {
                button?.SetInteractable(hasReplay && !fetching);
            }
        }

        public void ApplyList(IReadOnlyList<Match.BattleReportSummary> reports, ulong myPlayerId)
        {
            _myPlayerId = myPlayerId;
            _allReports.Clear();
            _availableModes.Clear();
            var seenModes = new HashSet<Match.MatchMode>();
            int count = reports?.Count ?? 0;
            for (int i = 0; i < count; i++)
            {
                var summary = reports[i];
                if (summary == null || summary.BattleId == 0) continue;
                _allReports.Add(summary);
                if (summary.Mode != Match.MatchMode.Unspecified && seenModes.Add(summary.Mode))
                    _availableModes.Add(summary.Mode);
            }
            if (_modeFilter != Match.MatchMode.Unspecified && !seenModes.Contains(_modeFilter))
                _modeFilter = Match.MatchMode.Unspecified;

            UpdateStatsHeader();
            RenderFiltered();
        }

        public void SetVerdictFilter(BattleReportVerdictFilter filter)
        {
            _verdictFilter = filter;
            RenderFiltered();
        }

        public void SetModeFilter(Match.MatchMode mode)
        {
            _modeFilter = mode;
            RenderFiltered();
        }

        private void CycleModeFilter()
        {
            if (_availableModes.Count == 0)
            {
                SetModeFilter(Match.MatchMode.Unspecified);
                return;
            }
            if (_modeFilter == Match.MatchMode.Unspecified)
            {
                SetModeFilter(_availableModes[0]);
                return;
            }
            int idx = _availableModes.IndexOf(_modeFilter);
            SetModeFilter(idx >= 0 && idx + 1 < _availableModes.Count
                ? _availableModes[idx + 1]
                : Match.MatchMode.Unspecified);
        }

        private void UpdateStatsHeader()
        {
            if (_statsText == null) return;
            var stats = BattleReplayAnalyzer.ComputeListStats(_allReports, _myPlayerId);
            if (stats.Total == 0)
            {
                _statsText.text = UiText.Get(UiTextIds.UI_BATTLE_0077);
                return;
            }
            string streak = stats.CurrentStreak >= 2
                ? UiText.Format(UiTextIds.UI_BATTLE_0086,stats.CurrentStreak)
                : stats.CurrentStreak <= -2
                    ? UiText.Format(UiTextIds.UI_BATTLE_0087,-stats.CurrentStreak)
                    : string.Empty;
            string drawPart = stats.Draws > 0 ? UiText.Format(UiTextIds.UI_BATTLE_0088,stats.Draws) : string.Empty;
            _statsText.text = UiText.Format(UiTextIds.UI_BATTLE_0089,stats.Total,stats.WinRatePercent,stats.Wins,stats.Losses,drawPart,streak);
        }

        private void RenderFiltered()
        {
            ClearRows();
            if (_bookmarksToggleButton != null)
                _bookmarksToggleButton.SetText(_showingBookmarks ? UiText.Get(UiTextIds.UI_BATTLE_0090) : UiText.Get(UiTextIds.UI_BATTLE_0082));

            if (_inspectedReplay != null)
            {
                RenderInspectedBuilds(_inspectedReplay);
            }
            else if (_showingBookmarks)
            {
                RenderBookmarksView();
            }
            else
            {
                var visible = BattleReplayAnalyzer.FilterReports(_allReports, _myPlayerId, _verdictFilter, _modeFilter);
                for (int i = 0; i < visible.Count; i++)
                {
                    BuildRow(visible[i], _rows.Count, _myPlayerId);
                }
            }

            float contentH = Mathf.Max(ListHeight, _rows.Count * (EntryH + EntryGap));
            _content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, contentH);
            _scroll.StopMovement();
            _content.anchoredPosition = Vector2.zero;
            _scroll.verticalNormalizedPosition = 1f;

            _filterAllButton?.SetText(_verdictFilter == BattleReportVerdictFilter.All ? UiText.Get(UiTextIds.UI_BATTLE_0078) : UiText.Get(UiTextIds.UI_BATTLE_0091));
            _filterWinButton?.SetText(_verdictFilter == BattleReportVerdictFilter.Win ? UiText.Get(UiTextIds.UI_BATTLE_0092) : UiText.Get(UiTextIds.UI_BATTLE_0079));
            _filterLoseButton?.SetText(_verdictFilter == BattleReportVerdictFilter.Lose ? UiText.Get(UiTextIds.UI_BATTLE_0093) : UiText.Get(UiTextIds.UI_BATTLE_0080));
            _filterModeButton?.SetText(_modeFilter == Match.MatchMode.Unspecified
                ? UiText.Get(UiTextIds.UI_BATTLE_0081)
                : UiText.Format(UiTextIds.UI_BATTLE_0094,BattleReportClient.ModeName(_modeFilter)));

            bool filtered = _verdictFilter != BattleReportVerdictFilter.All || _modeFilter != Match.MatchMode.Unspecified;
            if (_inspectedReplay != null)
            {
                _emptyText.text = UiText.Get(UiTextIds.UI_BATTLE_0095);
                _emptyText.gameObject.SetActive(_inspectedReplay.ActorBuilds.Count == 0);
            }
            else if (_showingBookmarks)
            {
                _emptyText.text = UiText.Get(UiTextIds.UI_BATTLE_0096);
                _emptyText.gameObject.SetActive(_rows.Count == 0);
            }
            else
            {
                _emptyText.text = _allReports.Count == 0 ? UiText.Get(UiTextIds.UI_BATTLE_0083) : UiText.Get(UiTextIds.UI_BATTLE_0097);
                _emptyText.gameObject.SetActive(_rows.Count == 0);
                SetStatus(_allReports.Count == 0
                    ? string.Empty
                    : filtered
                        ? UiText.Format(UiTextIds.UI_BATTLE_0098,_rows.Count,_allReports.Count)
                        : UiText.Format(UiTextIds.UI_BATTLE_0099,_rows.Count));
            }
            RefreshInteractable();
            BattleFidelityArt.ApplyPanel(_root);
            BattleFidelityArt.SetButtonSelected(_refreshButton, true);
            BattleFidelityArt.SetButtonSelected(_filterAllButton, !_showingBookmarks && _verdictFilter == BattleReportVerdictFilter.All);
            BattleFidelityArt.SetButtonSelected(_filterWinButton, !_showingBookmarks && _verdictFilter == BattleReportVerdictFilter.Win);
            BattleFidelityArt.SetButtonSelected(_filterLoseButton, !_showingBookmarks && _verdictFilter == BattleReportVerdictFilter.Lose);
            BattleFidelityArt.SetButtonSelected(_filterModeButton, !_showingBookmarks && _modeFilter != Match.MatchMode.Unspecified);
            BattleFidelityArt.SetButtonSelected(_bookmarksToggleButton, _showingBookmarks);
        }

        // ── 纯格式化工具 ─────────────────────────────────────

        public static string FormatTimestamp(ulong finishedAtMs)
        {
            if (finishedAtMs == 0 || finishedAtMs > MaxUnixMilliseconds) return "--";
            return DateTimeOffset.FromUnixTimeMilliseconds((long)finishedAtMs)
                .ToLocalTime()
                .ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        public static string FormatMembers(Match.BattleReportSummary summary)
        {
            if (summary == null || summary.Members.Count == 0) return UiText.Get(UiTextIds.UI_BATTLE_0100);
            var teamA = new List<string>();
            var teamB = new List<string>();
            foreach (var member in summary.Members)
            {
                if (member == null) continue;
                string name = string.IsNullOrWhiteSpace(member.Name) ? UiText.Format(UiTextIds.COMMON_PLAYER_FALLBACK_FMT,member.PlayerId) : member.Name;
                string className = BattleReportClient.ClassName(member.ClassId);
                string item = !string.IsNullOrEmpty(className) && member.Level > 0
                    ? $"{name}({className} Lv.{member.Level})"
                    : !string.IsNullOrEmpty(className)
                        ? $"{name}({className})"
                        : member.Level > 0
                            ? $"{name}(Lv.{member.Level})"
                            : name;
                if (member.TeamIndex == 0) teamA.Add(item);
                else teamB.Add(item);
            }
            string left = teamA.Count > 0 ? string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR), teamA) : UiText.Get(UiTextIds.UI_BATTLE_0101);
            string right = teamB.Count > 0 ? string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR), teamB) : UiText.Get(UiTextIds.UI_BATTLE_0102);
            return $"{left}  VS  {right}";
        }

        /// <summary>职业图标资源名(与选角 RoleFlowUi.ClassBadges 同口径;未知/未带职业回落太极徽章)。</summary>
        public static string ClassIconAssetName(uint classId) => classId switch
        {
            1 => "round_badge_sword",
            2 => "round_badge_water",
            3 => "round_badge_furnace",
            4 => "round_badge_mountain",
            _ => "round_badge_taiji",
        };

        public static string VerdictLabel(BattleReportVerdict verdict) => verdict switch
        {
            BattleReportVerdict.Win => UiText.Get(UiTextIds.GAME_JIANGHU_0062),
            BattleReportVerdict.Lose => UiText.Get(UiTextIds.GAME_JIANGHU_0063),
            BattleReportVerdict.Draw => UiText.Get(UiTextIds.GAME_JIANGHU_0064),
            _ => "—",
        };

        // ── 内部 ─────────────────────────────────────────────

        private void BuildRow(Match.BattleReportSummary summary, int index, ulong myPlayerId)
        {
            float y = index * (EntryH + EntryGap);
            var rowPanel = BattleUiWidgets.CreatePanel($"Report_{summary.BattleId}", _content,
                0f, y, ListWidth, EntryH, BattleUiStyle.PanelBgLight);
            var rowRect = (RectTransform)rowPanel.transform;
            _rows.Add(rowPanel.gameObject);

            var verdict = BattleReportClient.ResolveVerdict(summary, myPlayerId);
            Color badgeColor = verdict switch
            {
                BattleReportVerdict.Win => WinColor,
                BattleReportVerdict.Lose => BattleUiStyle.DamageText,
                _ => QdaoUguiTheme.MutedBrown,
            };
            string stampKey = verdict switch
            {
                BattleReportVerdict.Win => BattleReportUiArt.StampWin,
                BattleReportVerdict.Lose => BattleReportUiArt.StampLose,
                _ => BattleReportUiArt.StampDraw,
            };
            var badgeBg = BattleUiWidgets.CreatePanel("VerdictBadge", rowRect,
                14f, 28f, 60f, 60f, badgeColor, raycastTarget: false);
            BattleReportUiArt.ApplyOptional(badgeBg, stampKey, badgeColor);
            var badgeText = QdaoUguiFactory.CreateText("VerdictText", badgeBg.transform,
                0f, 0f, 60f, 60f, VerdictLabel(verdict), 28f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyEmphasisTypography(badgeText, true);

            float textX = 88f;
            float textW = ListWidth - textX - 178f;
            var head = QdaoUguiFactory.CreateText("Head", rowRect, textX, 10f, textW, 30f,
                UiText.Format(UiTextIds.UI_BATTLE_0103,BattleReportClient.ModeName(summary.Mode),FormatTimestamp(summary.FinishedAtMs),summary.TotalRounds),
                20f, QdaoUguiTheme.Cream);
            head.textWrappingMode = TextWrappingModes.NoWrap;
            head.overflowMode = TextOverflowModes.Ellipsis;

            var members = QdaoUguiFactory.CreateText("Members", rowRect, textX, 44f, textW, 28f,
                FormatMembers(summary), 18f, QdaoUguiTheme.StatusCream);
            members.textWrappingMode = TextWrappingModes.NoWrap;
            members.overflowMode = TextOverflowModes.Ellipsis;

            BuildClassIcons(rowRect, summary, textX, 76f, textW);

            bool hasReplay = summary.HasReplay;
            var buildButton = BattleUiWidgets.CreateTextButton("InspectBuild", rowRect,
                ListWidth - 294f, 30f, 124f, 56f,
                UiText.Get(UiTextIds.UI_BATTLE_0104), 18f,
                hasReplay ? BattleUiStyle.ButtonPlate : BattleUiStyle.ButtonPlate,
                BattleUiStyle.ButtonText);
            buildButton.SetInteractable(hasReplay);
            if (hasReplay)
            {
                ulong battleId = summary.BattleId;
                buildButton.Button.onClick.AddListener(() => OnInspectBuildClicked(battleId));
            }
            _watchButtons.Add((buildButton, hasReplay));

            var watchButton = BattleUiWidgets.CreateTextButton("WatchReplay", rowRect,
                ListWidth - 160f, 30f, 144f, 56f,
                hasReplay ? UiText.Get(UiTextIds.UI_BATTLE_0105) : UiText.Get(UiTextIds.UI_BATTLE_0106), 20f,
                hasReplay ? BattleUiStyle.ButtonPlateAccent : BattleUiStyle.ButtonPlate,
                BattleUiStyle.ButtonText);
            watchButton.SetInteractable(hasReplay);
            if (hasReplay)
            {
                ulong battleId = summary.BattleId;
                watchButton.Button.onClick.AddListener(() => OnWatchClicked(battleId));
            }
            _watchButtons.Add((watchButton, hasReplay));
        }

        private static void BuildClassIcons(RectTransform rowRect, Match.BattleReportSummary summary,
            float x, float y, float maxWidth)
        {
            var container = QdaoUguiFactory.CreateRect("ClassIcons", rowRect, x, y, maxWidth, ClassIconSize + 2f);
            if (summary == null || summary.Members.Count == 0) return;

            var teamA = new List<uint>();
            var teamB = new List<uint>();
            foreach (var member in summary.Members)
            {
                if (member == null) continue;
                if (member.TeamIndex == 0) teamA.Add(member.ClassId);
                else teamB.Add(member.ClassId);
            }

            float cursorX = 0f;
            for (int i = 0; i < teamA.Count && cursorX + ClassIconSize <= maxWidth; i++)
            {
                AddClassIcon(container, $"TeamA_ClassIcon_{i}", cursorX, teamA[i]);
                cursorX += ClassIconSize + ClassIconGap;
            }
            if (teamA.Count > 0 && teamB.Count > 0 && cursorX + 28f <= maxWidth)
            {
                var vs = QdaoUguiFactory.CreateText("ClassIconsVs", container, cursorX, 0f, 28f, ClassIconSize,
                    "VS", 15f, QdaoUguiTheme.MutedBrown, TextAlignmentOptions.Center);
                vs.raycastTarget = false;
                cursorX += 28f + ClassIconGap;
            }
            for (int i = 0; i < teamB.Count && cursorX + ClassIconSize <= maxWidth; i++)
            {
                AddClassIcon(container, $"TeamB_ClassIcon_{i}", cursorX, teamB[i]);
                cursorX += ClassIconSize + ClassIconGap;
            }
        }

        private static void AddClassIcon(RectTransform parent, string name, float x, uint classId)
        {
            var icon = QdaoUguiFactory.CreateImage(name, parent, x, 0f, ClassIconSize, ClassIconSize,
                QdaoRefreshArt.Load(ClassIconAssetName(classId)), raycastTarget: false);
            icon.preserveAspect = true;
        }

        private void OnWatchClicked(ulong battleId)
        {
            var reports = _owner?.Reports;
            if (reports == null) { SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0084)); return; }
            if (reports.FetchReplay(battleId))
            {
                SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0107));
            }
            RefreshInteractable();
        }

        private void OnInspectBuildClicked(ulong battleId)
        {
            var reports = _owner?.Reports;
            if (reports == null) { SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0084)); return; }
            if (reports.FetchReplay(battleId, replay =>
            {
                _inspectedReplay = replay;
                _showingBookmarks = false;
                RenderFiltered();
            }))
            {
                SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0108));
            }
            RefreshInteractable();
        }

        private void RenderInspectedBuilds(BattleReplay replay)
        {
            var headerRow = BattleUiWidgets.CreatePanel("BuildInspectHead", _content,
                0f, 0f, ListWidth, EntryH, BattleUiStyle.PanelBgLight);
            var hRect = (RectTransform)headerRow.transform;
            _rows.Add(headerRow.gameObject);
            QdaoUguiFactory.CreateText("InspectTitle", hRect, 18f, 14f, ListWidth - 200f, 38f,
                UiText.Format(UiTextIds.UI_BATTLE_0109,replay.BattleId,replay.ActorBuilds.Count), 21f, QdaoUguiTheme.Cream);
            QdaoUguiFactory.CreateText("InspectSub", hRect, 18f, 58f, ListWidth - 200f, 34f,
                UiText.Get(UiTextIds.UI_BATTLE_0110), 16f, QdaoUguiTheme.StatusCream);
            var backBtn = BattleUiWidgets.CreateTextButton("BackToReports", hRect, ListWidth - 168f, 30f, 152f, 54f,
                UiText.Get(UiTextIds.UI_BATTLE_0111), 18f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            backBtn.Button.onClick.AddListener(() => { _inspectedReplay = null; RenderFiltered(); });

            if (replay.StartState != null && BattleSkillBanModels.HasAnyBanOrProtectReveal(replay.StartState))
            {
                float banY = _rows.Count * (EntryH + EntryGap);
                var banRow = BattleUiWidgets.CreatePanel("BuildInspectBans", _content,
                    0f, banY, ListWidth, EntryH, BattleUiStyle.PanelBgLight);
                var bRect = (RectTransform)banRow.transform;
                _rows.Add(banRow.gameObject);
                string counterNote = replay.StartState.CounteredBanSkillIds.Count > 0
                    ? UiText.Format(UiTextIds.UI_BATTLE_0112,replay.StartState.CounteredBanSkillIds.Count)
                    : string.Empty;
                QdaoUguiFactory.CreateText("InspectBanTitle", bRect, 18f, 14f, ListWidth - 36f, 34f,
                    UiText.Format(UiTextIds.UI_BATTLE_0113,replay.StartState.BannedSkillIds.Count,counterNote),
                    19f, QdaoUguiTheme.Cream);
                QdaoUguiFactory.CreateText("InspectBanDetail", bRect, 18f, 56f, ListWidth - 36f, 44f,
                    BattleSkillBanModels.FormatTeamBansSummary(replay.StartState),
                    17f, QdaoUguiTheme.StatusCream);
            }

            for (int i = 0; i < replay.ActorBuilds.Count; ++i)
            {
                var build = replay.ActorBuilds[i];
                if (build == null) continue;
                float y = _rows.Count * (EntryH + EntryGap);
                var row = BattleUiWidgets.CreatePanel($"Build_{build.PlayerId}_{i}", _content,
                    0f, y, ListWidth, EntryH, BattleUiStyle.PanelBgLight);
                var rRect = (RectTransform)row.transform;
                _rows.Add(row.gameObject);

                string teamTag = build.TeamIndex == 0u ? UiText.Get(UiTextIds.UI_BATTLE_0114) : UiText.Get(UiTextIds.UI_BATTLE_0115);
                QdaoUguiFactory.CreateText("BuildHead", rRect, 18f, 14f, ListWidth - 200f, 34f,
                    $"{teamTag} {WuxingExpansionModels.FormatBuildSummary(build)}", 18f, QdaoUguiTheme.Cream);
                QdaoUguiFactory.CreateText("BuildSkills", rRect, 18f, 56f, ListWidth - 200f, 44f,
                    UiText.Format(UiTextIds.UI_BATTLE_0116,build.SkillTableIds.Count,build.WuxingSigilIds.Count), 16f, QdaoUguiTheme.StatusCream);

                var captured = build;
                ulong battleId = replay.BattleId;
                var saveBtn = BattleUiWidgets.CreateTextButton("SaveBookmark", rRect, ListWidth - 312f, 30f, 144f, 54f,
                    UiText.Get(UiTextIds.UI_BATTLE_0117), 17f, BattleUiStyle.ButtonPlateAccent, BattleUiStyle.ButtonText);
                saveBtn.Button.onClick.AddListener(() => SubmitSaveBookmark(captured, battleId, pinReplay: false));

                var pinBtn = BattleUiWidgets.CreateTextButton("SavePinBookmark", rRect, ListWidth - 160f, 30f, 148f, 54f,
                    UiText.Get(UiTextIds.UI_BATTLE_0118), 17f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
                pinBtn.Button.onClick.AddListener(() => SubmitSaveBookmark(captured, battleId, pinReplay: true));
            }
            SetStatus(UiText.Format(UiTextIds.UI_BATTLE_0119,replay.BattleId));
        }

        private void SubmitSaveBookmark(global::BattleActorBuildSummary captured, ulong battleId, bool pinReplay)
        {
            var season = SeasonClient.Instance;
            if (season == null) { SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0120)); return; }
            var bm = new global::SavedBattleBuildBookmarkView
            {
                Title = string.IsNullOrWhiteSpace(captured.Name) ? UiText.Format(UiTextIds.UI_BATTLE_0121,battleId) : UiText.Format(UiTextIds.UI_BATTLE_0122,captured.Name),
                SourceBattleId = battleId,
                SourcePlayerId = captured.PlayerId,
                SourcePlayerName = captured.Name ?? string.Empty,
                ClassId = captured.ClassId,
                FormationId = captured.FormationId,
                SeasonSealId = captured.SeasonSealId,
                ActivePetTableId = captured.ActivePetTableId,
                ActivePetName = captured.ActivePetName ?? string.Empty,
                PinReplay = pinReplay,
                WuxingElement = captured.WuxingElement,
                YinyangStance = captured.YinyangStance,
            };
            for (int s = 0; s < captured.SkillTableIds.Count; ++s) bm.SkillTableIds.Add(captured.SkillTableIds[s]);
            for (int g = 0; g < captured.WuxingSigilIds.Count; ++g) bm.WuxingSigilIds.Add(captured.WuxingSigilIds[g]);
            season.SaveBattleBuildBookmark(bm);
            SetStatus(pinReplay ? UiText.Format(UiTextIds.UI_BATTLE_0123,bm.Title) : UiText.Format(UiTextIds.UI_BATTLE_0124,bm.Title));
        }

        private void RenderBookmarksView()
        {
            var season = SeasonClient.Instance;
            var builds = season?.SavedBuilds;
            int count = builds?.Count ?? 0;
            uint cap = season?.SavedBuildCapacity ?? (uint)WuxingExpansionModels.MaxSavedBuildBookmarks;
            uint maxCap = season?.MaxSavedBuildCapacity ?? 48u;
            ulong expandPrice = season?.NextSavedBuildExpandPriceDiamond ?? 0ul;

            // B3 战报配装收藏夹扩容条（每次 +12 槽，上限 48 槽；价格 0 = 当前不卖；受 M-8 IapEnabled 门控）
            if (season != null && cap < maxCap && expandPrice != 0ul && MmorpgClient.Game.RewardedAd.ClientDistributionPolicy.Current.IapEnabled)
            {
                var expRow = BattleUiWidgets.CreatePanel("ExpandBookmarksBar", _content,
                    0f, 0f, ListWidth, 72f, BattleUiStyle.PanelBgLight);
                var eRect = (RectTransform)expRow.transform;
                _rows.Add(expRow.gameObject);
                var expIcon = MmorpgClient.UI.Ugui.Gameplay.AppearanceUiArt.LoadReplayBookmarkExpandIcon();
                if (expIcon != null)
                {
                    var img = QdaoUguiFactory.CreateImage("BookmarkExpandIcon", eRect, 14f, 12f, 48f, 48f, expIcon);
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                }
                QdaoUguiFactory.CreateText("ExpandDesc", eRect, 74f, 16f, ListWidth - 340f, 40f,
                    UiText.Format(UiTextIds.UI_BATTLE_0125,count,cap,maxCap), 17f, QdaoUguiTheme.Cream);
                uint capturedCap = cap;
                ulong capturedPrice = expandPrice;
                var expBtn = BattleUiWidgets.CreateTextButton("ExpandSavedBuildsBtn", eRect, ListWidth - 244f, 12f, 228f, 48f,
                    UiText.Format(UiTextIds.UI_BATTLE_0126,expandPrice), 16f, BattleUiStyle.ButtonPlateAccent, BattleUiStyle.ButtonText);
                expBtn.Button.onClick.AddListener(() =>
                {
                    season.ExpandSavedBuildSlots(capturedCap, capturedPrice);
                    SetStatus(UiText.Format(UiTextIds.UI_BATTLE_0127,capturedCap,Math.Min(maxCap, capturedCap + 12u)));
                });
            }

            float baseOffsetY = _rows.Count > 0 ? 80f : 0f;
            for (int i = 0; i < count; ++i)
            {
                var bm = builds[i];
                if (bm == null) continue;
                float y = baseOffsetY + i * (EntryH + EntryGap);
                var row = BattleUiWidgets.CreatePanel($"Bm_{bm.BookmarkId}", _content,
                    0f, y, ListWidth, EntryH, BattleUiStyle.PanelBgLight);
                var rRect = (RectTransform)row.transform;
                _rows.Add(row.gameObject);

                string pinTag = bm.PinReplay ? UiText.Get(UiTextIds.UI_BATTLE_0128) : string.Empty;
                string bmTitle = UiText.ResolveServerText(bm.Title);
                string bmWuxing = WuxingExpansionModels.IsValidElement(bm.WuxingElement)
                    ? $" · {WuxingExpansionModels.StanceFullName(bm.WuxingElement, bm.YinyangStance)}"
                    : string.Empty;
                QdaoUguiFactory.CreateText("BmTitle", rRect, 18f, 12f, ListWidth - 340f, 34f,
                    $"{pinTag}{bmTitle}{bmWuxing} · {WuxingExpansionModels.FormationName(bm.FormationId)}", 19f, QdaoUguiTheme.Cream);
                string detail = UiText.Format(UiTextIds.UI_BATTLE_0129,bm.SourcePlayerName,bm.SeasonSealId,bm.ActivePetDisplayName);
                QdaoUguiFactory.CreateText("BmDetail", rRect, 18f, 52f, ListWidth - 340f, 44f,
                    detail, 16f, QdaoUguiTheme.StatusCream);

                uint formId = bm.FormationId;
                uint sealId = bm.SeasonSealId;
                uint bmElem = bm.WuxingElement;
                uint bmStance = WuxingExpansionModels.NormalizeStance(bm.YinyangStance);
                ulong bmId = bm.BookmarkId;
                var applyBtn = BattleUiWidgets.CreateTextButton("ApplyBm", rRect, ListWidth - 310f, 30f, 154f, 54f,
                    UiText.Get(UiTextIds.UI_BATTLE_0130), 17f, BattleUiStyle.ButtonPlateAccent, BattleUiStyle.ButtonText);
                applyBtn.Button.onClick.AddListener(() =>
                {
                    if (season == null) return;
                    bool needFormation = formId <= 5u && formId != season.EquippedFormationId;
                    bool canApplyWuxing = WuxingExpansionModels.IsValidElement(bmElem)
                        && season.IsWuxingElementUnlocked(bmElem)
                        && (bmElem != season.WuxingElement || bmStance != season.YinYangStance);
                    if (needFormation)
                    {
                        season.EquipFormation(formId);
                        SetStatus(UiText.Format(UiTextIds.UI_BATTLE_0131,WuxingExpansionModels.FormationName(formId)) +
                            (sealId > 0u || canApplyWuxing ? UiText.Get(UiTextIds.UI_BATTLE_0132) : string.Empty));
                    }
                    else if (canApplyWuxing)
                    {
                        season.ConfigureWuxingAffinity(bmElem, bmStance);
                        SetStatus(UiText.Format(UiTextIds.GAME_WUXING_TOAST_SWITCHED_FMT, WuxingExpansionModels.StanceFullName(bmElem, bmStance)));
                    }
                    else if (sealId > 0u)
                    {
                        season.EquipSeal(sealId);
                        SetStatus(UiText.Format(UiTextIds.UI_BATTLE_0133,sealId));
                    }
                    else
                    {
                        SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0134));
                    }
                });
                var delBtn = BattleUiWidgets.CreateTextButton("DelBm", rRect, ListWidth - 144f, 30f, 128f, 54f,
                    UiText.Get(UiTextIds.UI_BATTLE_0135), 17f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
                delBtn.Button.onClick.AddListener(() =>
                {
                    season?.DeleteBattleBuildBookmark(bmId);
                    SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0136));
                });
            }
            SetStatus(UiText.Format(UiTextIds.UI_BATTLE_0137,count,cap,maxCap));
        }

        private void ClearRows()
        {
            foreach (var row in _rows)
            {
                if (row == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(row);
                else UnityEngine.Object.DestroyImmediate(row);
            }
            _rows.Clear();
            _watchButtons.Clear();
        }
    }
}
