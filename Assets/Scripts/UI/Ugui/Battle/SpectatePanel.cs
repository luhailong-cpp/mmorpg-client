using System.Collections.Generic;
using MmorpgClient.Game.Battle;
using TMPro;
using UnityEngine;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 观战入口面板(场景内悬浮,构建/交互惯例照 BattleQueuePanel):
    ///   - 「随机观战」= SpectateClient.WatchRandom()(battle_id=0,由 match 挑场);
    ///   - 个人观战交流开关:控制自己参战时是否允许局外人观战交流(关闭仅禁交流,绝不禁止观战;下次进战斗生效);
    ///   - 战斗列表:RefreshList 拉 BattleWatchSummary,条目点击进指定观战,并标注[可交流]/[静默观战];
    ///   - 列表条目只在 ApplyList 时重建(摘要是开局时刻快照,无实时刷新语义);
    ///   - 进入观战成功后由 BattleUiRoot 收面板(Watching 相位),这里不管关屏。
    /// </summary>
    public sealed class SpectatePanel
    {
        private const float PanelX = 60f;
        private const float PanelY = 100f;
        private const float PanelW = 640f;
        private const float PanelH = 900f;

        // 列表区几何(条目高度 x 条数决定面板下沿,改条数需同步 PanelH)
        private const int MaxEntries = 6;
        private const float ListTop = 248f;
        private const float EntryH = 84f;
        private const float EntryGap = 8f;

        private readonly BattleUiRoot _owner;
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

        public bool IsVisible => _root != null && _root.gameObject.activeSelf;

        public SpectatePanel(BattleUiRoot owner, UnityEngine.Transform parent)
        {
            _owner = owner;

            var bg = BattleUiWidgets.CreatePanel("SpectatePanel", parent,
                PanelX, PanelY, PanelW, PanelH, BattleUiStyle.PanelBg);
            _root = (RectTransform)bg.transform;

            QdaoUguiFactory.CreateText("Title", _root, 24f, 16f, 320f, 42f,
                UiText.Get(UiTextIds.GAME_BATTLE_0179), 28f, QdaoUguiTheme.Cream);
            _closeButton = BattleUiWidgets.CreateTextButton("Close", _root, PanelW - 64f, 12f, 48f, 48f,
                "×", 28f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            _closeButton.Button.onClick.AddListener(Hide);

            _randomButton = BattleUiWidgets.CreateTextButton("WatchRandom", _root, 30f, 76f, 380f, 68f,
                UiText.Get(UiTextIds.UI_BATTLE_0455), 24f, BattleUiStyle.ButtonPlateAccent, BattleUiStyle.ButtonText);
            _randomButton.Button.onClick.AddListener(OnRandomClicked);

            _refreshButton = BattleUiWidgets.CreateTextButton("Refresh", _root, 430f, 76f, 180f, 68f,
                UiText.Get(UiTextIds.UI_BATTLE_0456), 24f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            _refreshButton.Button.onClick.AddListener(RefreshList);

            _spectateChatToggleButton = BattleUiWidgets.CreateTextButton("SpectateChatToggle", _root,
                30f, 154f, PanelW - 60f, 50f,
                UiText.Get(UiTextIds.UI_BATTLE_0457), 20f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            _spectateChatToggleButton.Button.onClick.AddListener(OnSpectateChatToggleClicked);

            _spectateChatHintText = QdaoUguiFactory.CreateText("SpectateChatHint", _root,
                30f, 208f, PanelW - 60f, 30f,
                UiText.Get(UiTextIds.UI_BATTLE_0458),
                16f, QdaoUguiTheme.StatusCream);

            _emptyText = QdaoUguiFactory.CreateText("Empty", _root, 30f, ListTop, PanelW - 60f, 60f,
                UiText.Get(UiTextIds.UI_BATTLE_0459), 22f, QdaoUguiTheme.MutedBrown);

            _statusText = BattleUiWidgets.CreateWrappedText("Status", _root,
                30f, ListTop + MaxEntries * (EntryH + EntryGap) + 12f, PanelW - 60f, 72f,
                string.Empty, 18f, QdaoUguiTheme.StatusCream);

            BattleFidelityArt.ApplyPanel(_root);
            RefreshSpectateChatSettingUi();
            Hide();
        }

        public void Show()
        {
            if (_root != null) _root.gameObject.SetActive(true);
            BindSettingClient();
            _boundChatClient?.RefreshSetting();
            RefreshSpectateChatSettingUi();
        }

        public void Hide()
        {
            UnbindSettingClient();
            if (_root != null) _root.gameObject.SetActive(false);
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
            SetStatus(count == 0 ? string.Empty : UiText.Format(UiTextIds.UI_BATTLE_0462,count));
        }

        // ── 内部 ─────────────────────────────────────────────

        private void BuildEntry(Match.BattleWatchSummary summary, int index)
        {
            float y = ListTop + index * (EntryH + EntryGap);
            var entry = BattleUiWidgets.CreateTextButton($"Watch_{summary.BattleId}", _root,
                30f, y, PanelW - 60f, EntryH, string.Empty, 20f,
                BattleUiStyle.PanelBgLight, BattleUiStyle.ButtonText);

            // 条目双行:上行 模式 + 交流状态标记 + 开局相对时间(赛事局置顶标记),下行 玩家名单(超长省略号截断)
            string featuredTag = summary.Featured ? UiText.Get(UiTextIds.UI_BATTLE_0463) : string.Empty;
            string chatTag = summary.SpectateChatEnabled ? UiText.Get(UiTextIds.UI_BATTLE_0464) : UiText.Get(UiTextIds.UI_BATTLE_0465);
            QdaoUguiFactory.CreateText("Head", entry.Rect, 16f, 8f, PanelW - 92f, 32f,
                $"{featuredTag}{chatTag}{ModeName(summary.Mode)} · {DescribeElapsed(summary.CreatedAtMs)}",
                20f, QdaoUguiTheme.Cream);
            QdaoUguiFactory.CreateText("Players", entry.Rect, 16f, 44f, PanelW - 92f, 30f,
                FormatPlayers(summary), 17f, QdaoUguiTheme.StatusCream);

            ulong battleId = summary.BattleId;
            entry.Button.onClick.AddListener(() => OnEntryClicked(battleId));
            _entries.Add(entry);
            BattleFidelityArt.ApplyPanel(_root);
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
            if (_spectateChatToggleButton.Plate != null)
            {
                _spectateChatToggleButton.Plate.color = allow
                    ? BattleUiStyle.ButtonPlateAccent
                    : BattleUiStyle.ButtonPlate;
            }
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
                default: return UiText.Format(UiTextIds.GAME_BATTLE_0130,(int)mode);
            }
        }

        private static string DescribeElapsed(ulong createdAtMs)
        {
            long elapsedMs = BattleUiWidgets.NowUnixMs() - (long)createdAtMs;
            if (createdAtMs == 0 || elapsedMs < 0) return UiText.Get(UiTextIds.UI_BATTLE_0471);
            return elapsedMs < 60_000 ? UiText.Get(UiTextIds.UI_BATTLE_0471) : UiText.Format(UiTextIds.UI_BATTLE_0472,elapsedMs / 60_000);
        }

        private static string FormatPlayers(Match.BattleWatchSummary summary)
        {
            if (summary.PlayerNames == null || summary.PlayerNames.Count == 0) return UiText.Get(UiTextIds.UI_BATTLE_0473);
            return string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR), summary.PlayerNames);
        }
    }
}
