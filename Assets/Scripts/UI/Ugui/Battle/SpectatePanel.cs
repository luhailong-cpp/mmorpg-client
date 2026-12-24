using System.Collections.Generic;
using MmorpgClient.Game.Battle;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.TeamStyle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 观战入口面板（统一对齐 team-ui-v2 居中宣纸金玉窗壳，横竖屏自适应）：
    ///   - 「随机观战」= SpectateClient.WatchRandom()；
    ///   - 个人观战交流开关：开启为翠玉胶囊、关闭为宣纸胶囊（杜绝旧版深绿叠色黑字糊底）；
    ///   - 正在进行的战斗列表：每条独立宣纸金线卡片展示模式、交流状态、开局时长与对战双方名单。
    /// </summary>
    public sealed class SpectatePanel
    {
        private const float PanelW = 1040f;
        private const float PanelH = 780f;

        private const int MaxEntries = 6;
        private const float ListTop = 224f;
        private const float EntryH = 74f;
        private const float EntryGap = 8f;

        private readonly BattleUiRoot _owner;
        private readonly RectTransform _backdrop;
        private readonly RectTransform _root;
        private readonly UiTextButton _randomButton;
        private readonly UiTextButton _refreshButton;
        private readonly UiTextButton _spectateChatToggleButton;
        private readonly TMP_Text _spectateChatHintText;
        private readonly UiTextButton _closeButton;
        private readonly TMP_Text _emptyText;
        private readonly TMP_Text _statusText;
        private readonly List<UiTextButton> _entries = new();
        private BattleSpectateChatClient _boundChatClient;

        public bool IsVisible => _backdrop != null && _backdrop.gameObject.activeSelf;

        public SpectatePanel(BattleUiRoot owner, UnityEngine.Transform parent)
        {
            _owner = owner;

            _backdrop = QdaoMaster1to1.CreateDimBackdrop(parent, "SpectatePanelBackdrop", new Color(0.03f, 0.07f, 0.06f, 0.62f));
            var dismiss = _backdrop.gameObject.AddComponent<Button>();
            dismiss.transition = Selectable.Transition.None;
            dismiss.onClick.AddListener(Hide);

            _root = QdaoUguiFactory.CreateCenteredRect("SpectatePanel", _backdrop, PanelW, PanelH);
            var bg = _root.gameObject.AddComponent<Image>();
            bg.raycastTarget = true;
            QdaoMaster1to1.AttachSafeFit(_root, PanelW + 112f, PanelH + 120f);

            QdaoUguiFactory.CreateText("Title", _root, 0f, 16f, 360f, 44f,
                UiText.Get(UiTextIds.GAME_BATTLE_0179), 32f, BattleFidelityArt.Ivory, TextAlignmentOptions.Center);
            _closeButton = BattleUiWidgets.CreateTextButton("Close", _root, PanelW - 68f, -48f, 96f, 100f,
                "×", 28f, Color.white, BattleFidelityArt.Ivory);
            _closeButton.Button.onClick.AddListener(Hide);

            QdaoTeamWindowShell.CreateCard(_root, "SpectateHeaderCard", 36f, 64f, PanelW - 72f, 144f);

            _randomButton = BattleUiWidgets.CreateTextButton("WatchRandom", _root, 56f, 80f, 360f, 64f,
                UiText.Get(UiTextIds.UI_BATTLE_0455), 24f, Color.white, BattleFidelityArt.Ivory);
            _randomButton.Button.onClick.AddListener(OnRandomClicked);

            _refreshButton = BattleUiWidgets.CreateTextButton("Refresh", _root, 432f, 80f, 184f, 64f,
                UiText.Get(UiTextIds.UI_BATTLE_0456), 23f, Color.white, BattleFidelityArt.Ink);
            _refreshButton.Button.onClick.AddListener(RefreshList);

            _spectateChatToggleButton = BattleUiWidgets.CreateTextButton("SpectateChatToggle", _root,
                632f, 80f, 352f, 64f,
                UiText.Get(UiTextIds.UI_BATTLE_0457), 20f, Color.white, BattleFidelityArt.Ink);
            _spectateChatToggleButton.Button.onClick.AddListener(OnSpectateChatToggleClicked);

            _spectateChatHintText = QdaoUguiFactory.CreateText("SpectateChatHint", _root,
                56f, 156f, PanelW - 112f, 36f,
                UiText.Get(UiTextIds.UI_BATTLE_0458),
                18f, BattleFidelityArt.Muted, TextAlignmentOptions.MidlineLeft);

            QdaoTeamWindowShell.CreateCard(_root, "SpectateListCard", 36f, 214f, PanelW - 72f, 516f);

            _emptyText = QdaoUguiFactory.CreateText("Empty", _root, 56f, 420f, PanelW - 112f, 60f,
                UiText.Get(UiTextIds.UI_BATTLE_0459), 24f, BattleFidelityArt.Muted, TextAlignmentOptions.Center);

            _statusText = BattleUiWidgets.CreateWrappedText("Status", _root,
                56f, PanelH - 46f, PanelW - 112f, 34f,
                string.Empty, 18f, BattleFidelityArt.Muted, TextAlignmentOptions.MidlineLeft);

            BattleFidelityArt.ApplyPanel(_root);
            BattleFidelityArt.SetButtonSelected(_randomButton, true);
            BattleFidelityArt.SetButtonSelected(_refreshButton, false);
            RefreshSpectateChatSettingUi();
            Hide();
        }

        public void Show()
        {
            if (_backdrop != null)
            {
                _backdrop.gameObject.SetActive(true);
                _backdrop.SetAsLastSibling();
            }
            BindSettingClient();
            _boundChatClient?.RefreshSetting();
            RefreshSpectateChatSettingUi();
        }

        public void Hide()
        {
            UnbindSettingClient();
            if (_backdrop != null) _backdrop.gameObject.SetActive(false);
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

        /// <summary>拉取可观战列表(条数按面板可容纳的 MaxEntries 收口)。</summary>
        public void RefreshList()
        {
            var spectate = _owner?.Spectate;
            if (spectate == null) { SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0460)); return; }
            spectate.RefreshList(MaxEntries);
            SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0461));
        }

        /// <summary>SpectateClient.OnListUpdated 转发进来的列表结果(BattleUiRoot 接线)。</summary>
        public void ApplyList(Match.ListWatchableBattlesResponse resp)
        {
            foreach (var entry in _entries)
            {
                if (entry.Rect != null)
                    UnityEngine.Object.Destroy(entry.Rect.gameObject);
            }
            _entries.Clear();

            int count = 0;
            if (resp?.Battles != null)
            {
                foreach (var summary in resp.Battles)
                {
                    if (summary == null || summary.BattleId == 0) continue;
                    if (count >= MaxEntries) break;
                    BuildEntry(summary, count);
                    count++;
                }
            }
            _emptyText.gameObject.SetActive(count == 0);
            SetStatus(count == 0 ? string.Empty : UiText.Format(UiTextIds.UI_BATTLE_0462, count));
        }

        private void BuildEntry(Match.BattleWatchSummary summary, int index)
        {
            float y = ListTop + index * (EntryH + EntryGap);
            float rowW = PanelW - 112f;
            var entry = BattleUiWidgets.CreateTextButton($"Watch_{summary.BattleId}", _root,
                56f, y, rowW, EntryH, string.Empty, 20f, Color.white, BattleFidelityArt.Ink);
            BattleFidelityArt.SkinCard(entry.Plate, selected: summary.Featured);
            QdaoTeamWindowShell.ConfigureButtonFeedback(entry.Button);

            string featuredTag = summary.Featured ? UiText.Get(UiTextIds.UI_BATTLE_0463) : string.Empty;
            string chatTag = summary.SpectateChatEnabled ? UiText.Get(UiTextIds.UI_BATTLE_0464) : UiText.Get(UiTextIds.UI_BATTLE_0465);
            var head = QdaoUguiFactory.CreateText("Head", entry.Rect, 22f, 8f, rowW - 44f, 30f,
                $"{featuredTag}{chatTag}{ModeName(summary.Mode)} · {DescribeElapsed(summary.CreatedAtMs)}",
                21f, BattleFidelityArt.Ink);
            QdaoUguiTheme.ApplyTypography(head, QdaoUiTypographyRole.Heading);

            var players = QdaoUguiFactory.CreateText("Players", entry.Rect, 22f, 40f, rowW - 44f, 26f,
                FormatPlayers(summary), 18f, BattleFidelityArt.Muted);
            QdaoUguiTheme.ApplyTypography(players, QdaoUiTypographyRole.Body);

            ulong battleId = summary.BattleId;
            entry.Button.onClick.AddListener(() => OnEntryClicked(battleId));
            _entries.Add(entry);
        }

        private void BindSettingClient()
        {
            var current = BattleSpectateChatClient.Instance;
            if (ReferenceEquals(_boundChatClient, current)) return;
            UnbindSettingClient();
            _boundChatClient = current;
            if (_boundChatClient != null)
            {
                _boundChatClient.SettingChanged += OnSpectateChatSettingChanged;
            }
        }

        private void UnbindSettingClient()
        {
            if (_boundChatClient != null)
            {
                _boundChatClient.SettingChanged -= OnSpectateChatSettingChanged;
                _boundChatClient = null;
            }
        }

        private void OnSpectateChatToggleClicked()
        {
            BindSettingClient();
            if (_boundChatClient == null)
            {
                SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0059));
                return;
            }
            _boundChatClient.SetAllowSpectateChat(!_boundChatClient.EffectiveAllowSpectateChat);
            RefreshSpectateChatSettingUi();
        }

        private void OnSpectateChatSettingChanged()
        {
            RefreshSpectateChatSettingUi();
            if (_boundChatClient != null && !string.IsNullOrEmpty(_boundChatClient.SettingStatus))
            {
                SetStatus(_boundChatClient.SettingStatus);
            }
        }

        private void RefreshSpectateChatSettingUi()
        {
            if (_spectateChatToggleButton == null) return;
            var client = _boundChatClient ?? BattleSpectateChatClient.Instance;
            bool allow = client == null || client.EffectiveAllowSpectateChat;
            bool saving = client != null && client.SettingSaving;
            _spectateChatToggleButton.SetText(allow
                ? UiText.Get(UiTextIds.UI_BATTLE_0466)
                : UiText.Get(UiTextIds.UI_BATTLE_0467));
            _spectateChatToggleButton.SetInteractable(!saving);
            BattleFidelityArt.SetButtonSelected(_spectateChatToggleButton, allow);
            if (_spectateChatHintText != null)
            {
                _spectateChatHintText.text = allow
                    ? UiText.Get(UiTextIds.UI_BATTLE_0468)
                    : UiText.Get(UiTextIds.UI_BATTLE_0469);
            }
        }

        private void OnRandomClicked()
        {
            var spectate = _owner?.Spectate;
            if (spectate == null) { SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0460)); return; }
            spectate.WatchRandom();
        }

        private void OnEntryClicked(ulong battleId)
        {
            var spectate = _owner?.Spectate;
            if (spectate == null) { SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0460)); return; }
            spectate.WatchBattle(battleId);
        }

        private static string ModeName(Match.MatchMode mode)
        {
            switch (mode)
            {
                case Match.MatchMode.PveSolo: return UiText.Get(UiTextIds.GAME_BATTLE_0128);
                case Match.MatchMode.PveTeam: return UiText.Get(UiTextIds.GAME_BATTLE_0129);
                case Match.MatchMode._1V1: return "PVP 1v1";
                case Match.MatchMode._3V3: return "PVP 3v3";
                case Match.MatchMode._5V5: return "PVP 5v5";
                case Match.MatchMode.GuildWarPvp: return UiText.Get(UiTextIds.GAME_BATTLE_0124);
                case Match.MatchMode.GuildWarSiege: return UiText.Get(UiTextIds.GAME_BATTLE_0125);
                case Match.MatchMode.PvpChallenge: return UiText.Get(UiTextIds.GAME_BATTLE_0127);
                case Match.MatchMode.JianghuDuel: return UiText.Get(UiTextIds.UI_BATTLE_0470);
                default: return UiText.Format(UiTextIds.GAME_BATTLE_0130, (int)mode);
            }
        }

        private static string DescribeElapsed(ulong createdAtMs)
        {
            long elapsedMs = BattleUiWidgets.NowUnixMs() - (long)createdAtMs;
            if (createdAtMs == 0 || elapsedMs < 0) return UiText.Get(UiTextIds.UI_BATTLE_0471);
            return elapsedMs < 60_000 ? UiText.Get(UiTextIds.UI_BATTLE_0471) : UiText.Format(UiTextIds.UI_BATTLE_0472, elapsedMs / 60_000);
        }

        private static string FormatPlayers(Match.BattleWatchSummary summary)
        {
            if (summary.PlayerNames == null || summary.PlayerNames.Count == 0) return UiText.Get(UiTextIds.UI_BATTLE_0473);
            return string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR), summary.PlayerNames);
        }
    }
}
