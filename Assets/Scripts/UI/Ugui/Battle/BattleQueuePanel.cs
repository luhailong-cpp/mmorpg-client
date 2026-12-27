using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Ranked;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.TeamStyle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 演武出战 · 战斗匹配与快速约战面板（统一对齐 team-ui-v2 居中双栏宣纸金玉窗壳，横屏 1.000 清晰、竖屏居中安全区等比适配）：
    ///   - 左卡（秘境历练 · PVE + 偏好开关）：按当前队伍人数立即开战，配套「连续战斗」与「观战交流」轻量开关胶囊；
    ///   - 右卡（论剑对决 · 1V1～5V5 PVP）：五档人数胶囊（选中翠玉金扣 / 未选暖宣纸金线，彻底淘汰旧版深绿/暗橙乘色黑字糊底）、匹配计时与取消；
    ///   - 底卡（道友切磋 PK）：浅色宣纸内凹输入框 + 发起切磋按钮 + 实时状态反馈。
    /// </summary>
    public sealed class BattleQueuePanel
    {
        private const float PanelW = 1220f;
        private const float PanelH = 740f;

        private readonly BattleUiRoot _owner;
        private readonly RectTransform _backdrop;
        private readonly RectTransform _root;
        private readonly UiTextButton _pveButton;
        private readonly UiTextButton[] _sizeButtons;
        private uint _pvpTeamSize = 1; // PVP 每方目标人数；PVE 始终按权威队伍现有人数。
        private readonly UiTextButton _pvpButton;
        private readonly TMP_Text _matchHint;
        private readonly UiTextButton _continuousButton;
        private readonly UiTextButton _spectateChatButton;
        private readonly UiTextButton _cancelButton;
        private readonly UiTextButton _duelButton;
        private readonly UiTextButton _closeButton;
        private readonly TMP_Text _queueText;
        private readonly TMP_Text _statusText;
        private readonly TMP_InputField _targetInput;
        private BattleSpectateChatClient _boundChatClient;

        private bool _queueing;
        private float _queueStartRealtime;
        private uint _serverQueuedSeconds;
        private uint _serverEstimateSeconds;
        private uint _serverWaitPromptSeconds;
        private float _serverStatusAt = -1f;

        public bool IsVisible => _backdrop != null && _backdrop.gameObject.activeSelf;
        /// <summary>状态行当前的文字(最后一次 SetStatus 写入的内容)。</summary>
        public string StatusText => _statusText != null ? _statusText.text : string.Empty;

        public BattleQueuePanel(BattleUiRoot owner, UnityEngine.Transform parent)
        {
            _owner = owner;

            _backdrop = QdaoMaster1to1.CreateDimBackdrop(parent, "BattleQueueBackdrop", new Color(0.03f, 0.07f, 0.06f, 0.62f));
            var dismiss = _backdrop.gameObject.AddComponent<Button>();
            dismiss.transition = Selectable.Transition.None;
            dismiss.onClick.AddListener(Hide);

            _root = QdaoUguiFactory.CreateCenteredRect("BattleQueuePanel", _backdrop, PanelW, PanelH);
            var bg = _root.gameObject.AddComponent<Image>();
            bg.raycastTarget = true;
            QdaoMaster1to1.AttachSafeFit(_root, PanelW + 112f, PanelH + 120f);

            QdaoUguiFactory.CreateText("Title", _root, 0f, 16f, 360f, 44f,
                UiText.Get(UiTextIds.UI_BATTLE_0040), 32f, BattleFidelityArt.Ivory, TextAlignmentOptions.Center);
            _closeButton = BattleUiWidgets.CreateTextButton("Close", _root, PanelW - 68f, -48f, 96f, 100f,
                "×", 28f, Color.white, BattleFidelityArt.Ivory);
            _closeButton.Button.onClick.AddListener(Hide);

            // ── 左卡：PVE 历练 & 战斗偏好 ──
            QdaoTeamWindowShell.CreateCard(_root, "PveArenaCard", 36f, 68f, 556f, 412f);
            QdaoTeamWindowShell.CreateSectionHeader(_root, "PveSectionHeader", 56f, 86f, 224f, 42f, "PVE");

            _matchHint = BattleUiWidgets.CreateWrappedText("MatchHint", _root, 58f, 142f, 512f, 104f,
                UiText.Get(UiTextIds.UI_BATTLE_0042), 20f, BattleFidelityArt.Muted, TextAlignmentOptions.MidlineLeft);

            _pveButton = BattleUiWidgets.CreateTextButton("JoinPve", _root, 58f, 264f, 512f, 76f,
                string.Empty, 25f, Color.white, BattleFidelityArt.Ivory);
            _pveButton.Button.onClick.AddListener(OnJoinPveClicked);

            QdaoTeamWindowShell.CreateCloudDivider(_root, "PvePrefDivider", 66f, 352f, 496f);

            _continuousButton = BattleUiWidgets.CreateTextButton("Continuous", _root, 58f, 396f, 248f, 62f,
                UiText.Get(UiTextIds.UI_BATTLE_0044), 20f, Color.white, BattleFidelityArt.Ink);
            _continuousButton.Button.onClick.AddListener(OnContinuousClicked);

            _spectateChatButton = BattleUiWidgets.CreateTextButton("SpectateChatPref", _root, 322f, 396f, 248f, 62f,
                UiText.Get(UiTextIds.UI_BATTLE_0045), 20f, Color.white, BattleFidelityArt.Ink);
            _spectateChatButton.Button.onClick.AddListener(OnSpectateChatToggleClicked);

            // ── 右卡：1V1～5V5 PVP 规模选择 & 匹配队列 ──
            QdaoTeamWindowShell.CreateCard(_root, "PvpArenaCard", 612f, 68f, 572f, 412f, highlighted: true);
            QdaoTeamWindowShell.CreateSectionHeader(_root, "PvpSectionHeader", 632f, 86f, 224f, 42f, "PVP 1V1 - 5V5");

            int sizeCount = (int)BattleUiStyle.PveTeamMaxSize;
            const float sizeStartX = 634f;
            const float sizeRowW = 528f;
            const float sizeGap = 10f;
            float sizeWidth = (sizeRowW - sizeGap * (sizeCount - 1)) / sizeCount;
            _sizeButtons = new UiTextButton[sizeCount];
            for (int i = 0; i < sizeCount; i++)
            {
                uint size = (uint)(i + 1);
                _sizeButtons[i] = BattleUiWidgets.CreateTextButton($"PvpSize{size}", _root,
                    sizeStartX + i * (sizeWidth + sizeGap), 148f, sizeWidth, 68f,
                    $"{size}V{size}", 24f, Color.white, BattleFidelityArt.Ink);
                _sizeButtons[i].Button.onClick.AddListener(() => SelectPvpTeamSize(size));
            }

            _pvpButton = BattleUiWidgets.CreateTextButton("JoinPvp", _root, 634f, 242f, 528f, 76f,
                UiText.Get(UiTextIds.UI_BATTLE_0041), 25f, Color.white, BattleFidelityArt.Ivory);
            _pvpButton.Button.onClick.AddListener(OnJoinPvpClicked);

            _queueText = QdaoUguiFactory.CreateText("QueueText", _root, 634f, 330f, 528f, 42f,
                string.Empty, 21f, QdaoUguiTheme.Html("#8E5A1B"), TextAlignmentOptions.Center);

            _cancelButton = BattleUiWidgets.CreateTextButton("CancelQueue", _root, 634f, 382f, 528f, 68f,
                UiText.Get(UiTextIds.UI_BATTLE_0043), 23f, Color.white, BattleFidelityArt.Ivory);
            _cancelButton.Button.onClick.AddListener(OnCancelClicked);

            // ── 底卡：道友切磋 PK & 状态反馈 ──
            QdaoTeamWindowShell.CreateCard(_root, "DuelQuickCard", 36f, 496f, 1148f, 208f);
            var duelHeading = QdaoUguiFactory.CreateText("DuelDivider", _root, 60f, 512f, 260f, 34f,
                UiText.Get(UiTextIds.UI_BATTLE_0046), 22f, BattleFidelityArt.Ink, TextAlignmentOptions.MidlineLeft);
            QdaoUguiTheme.ApplyTypography(duelHeading, QdaoUiTypographyRole.Heading);

            QdaoUguiFactory.CreateText("DuelHint", _root, 330f, 512f, 828f, 34f,
                UiText.Get(UiTextIds.UI_BATTLE_0047), 19f, BattleFidelityArt.Muted, TextAlignmentOptions.MidlineRight);

            var inputPlate = QdaoUguiFactory.CreateImage("DuelInputPlate", _root, 60f, 558f, 790f, 60f, null, raycastTarget: true);
            BattleFidelityArt.SkinInputPlate(inputPlate);
            _targetInput = QdaoUguiFactory.CreateInputField("DuelInput", inputPlate.transform,
                16f, 0f, 758f, 60f, UiText.Get(UiTextIds.UI_BATTLE_0048), 22);
            _targetInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            if (_targetInput.textComponent != null) _targetInput.textComponent.color = BattleFidelityArt.Ink;
            if (_targetInput.placeholder is TMP_Text ph) ph.color = BattleFidelityArt.Muted;

            _duelButton = BattleUiWidgets.CreateTextButton("Duel", _root, 870f, 558f, 288f, 60f,
                UiText.Get(UiTextIds.UI_BATTLE_0049), 23f, Color.white, BattleFidelityArt.Ivory);
            _duelButton.Button.onClick.AddListener(OnDuelClicked);

            _statusText = BattleUiWidgets.CreateWrappedText("Status", _root, 60f, 628f, 1098f, 62f,
                string.Empty, 19f, BattleFidelityArt.Muted, TextAlignmentOptions.MidlineLeft);

            BattleFidelityArt.ApplyPanel(_root);
            BattleFidelityArt.SetButtonSelected(_duelButton, true);
            RefreshButtons();
            RefreshContinuousButton();
            RefreshSpectateChatButton();
            Hide();
        }

        public void Show()
        {
            if (_backdrop != null)
            {
                _backdrop.gameObject.SetActive(true);
                _backdrop.SetAsLastSibling();
            }
            RefreshContinuousButton();
            BindSettingClient();
            if (_boundChatClient != null && !_boundChatClient.SettingLoaded)
            {
                _boundChatClient.RefreshSetting();
            }
            RefreshSpectateChatButton();
            RefreshMatchSelection();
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

        /// <summary>由 Phase 变化驱动(Queued 进入/离开)。</summary>
        public void SetQueueing(bool value)
        {
            if (_queueing != value)
            {
                _queueing = value;
                if (value)
                {
                    _queueStartRealtime = Time.realtimeSinceStartup;
                    _serverStatusAt = -1f;
                }
                else
                {
                    if (_queueText != null) _queueText.text = string.Empty;
                }
            }
            RefreshButtons();
        }

        /// <summary>BattleClient.OnQueueStatus 转发进来的服务器排队状态。</summary>
        public void ApplyStatus(Match.GetQueueStatusResponse status)
        {
            if (status == null) return;
            if (status.State == Match.QueueState.Queued || status.State == Match.QueueState.Matched)
            {
                _serverQueuedSeconds = status.QueuedSeconds;
                _serverEstimateSeconds = status.EstimatedWaitSeconds;
                _serverWaitPromptSeconds = status.WaitPromptSeconds;
                _serverStatusAt = Time.realtimeSinceStartup;
            }
        }

        public void SetStatus(string value)
        {
            if (_statusText != null) _statusText.text = value ?? string.Empty;
        }

        /// <summary>每帧刷新排队计时文案。</summary>
        public void Tick()
        {
            if (IsVisible) RefreshMatchSelection();
            if (!IsVisible || !_queueing || _queueText == null) return;
            uint waited = _serverStatusAt >= 0f
                ? _serverQueuedSeconds + (uint)Mathf.Max(0f, Time.realtimeSinceStartup - _serverStatusAt)
                : (uint)Mathf.Max(0f, Time.realtimeSinceStartup - _queueStartRealtime);
            uint promptSec = _serverWaitPromptSeconds > 0u ? _serverWaitPromptSeconds : RankedFormatting.DefaultWaitPromptSeconds;
            if (waited >= promptSec)
            {
                _queueText.text = UiText.Format(UiTextIds.UI_RANKED_0226, RankedFormatting.FormatElapsedClock(waited));
                return;
            }
            string estimate = (_serverStatusAt >= 0f && _serverEstimateSeconds > 0)
                ? UiText.Format(UiTextIds.UI_BATTLE_0050, _serverEstimateSeconds)
                : "--";
            _queueText.text = UiText.Format(UiTextIds.UI_BATTLE_0051, waited, estimate);
        }

        private void SelectPvpTeamSize(uint size)
        {
            if (_queueing) return;
            _pvpTeamSize = size;
            RefreshMatchSelection();
        }

        private void RefreshMatchSelection()
        {
            var entry = _owner?.MatchEntry;
            uint members = entry?.CurrentSize ?? 1;
            if (!_queueing && (_pvpTeamSize < members || entry?.PvpSizeAllowed(_pvpTeamSize) == false))
                _pvpTeamSize = members;

            if (_sizeButtons != null)
            {
                for (int i = 0; i < _sizeButtons.Length; i++)
                {
                    var button = _sizeButtons[i];
                    if (button == null) continue;
                    uint size = (uint)(i + 1);
                    bool selected = size == _pvpTeamSize;
                    BattleFidelityArt.SetButtonSelected(button, selected);
                    button.SetText($"{size}V{size}");
                    button.SetInteractable(!_queueing && entry?.Pending != true && (entry?.PvpSizeAllowed(size) ?? size >= members));
                }
            }

            _pveButton?.SetText(UiText.Format(UiTextIds.UI_BATTLE_0052, members));
            _pvpButton?.SetText(UiText.Format(UiTextIds.UI_BATTLE_0053, _pvpTeamSize, _pvpTeamSize));
            BattleFidelityArt.SetButtonSelected(_pveButton, true);
            BattleFidelityArt.SetButtonSelected(_pvpButton, true);

            bool ready = !_queueing && entry?.CanStartNow == true;
            _pveButton?.SetInteractable(ready);
            _pvpButton?.SetInteractable(ready);
            _cancelButton?.SetInteractable(_queueing && (entry?.CanCancelNow ?? true));
            if (_matchHint != null)
            {
                _matchHint.text = entry == null ? UiText.Get(UiTextIds.UI_BATTLE_0054)
                    : !entry.CanStartNow ? entry.StartBlockedReason
                    : members < 5 && entry?.PvpSizeAllowed(5) == false ? UiText.Get(UiTextIds.UI_BATTLE_0055)
                    : UiText.Get(UiTextIds.UI_BATTLE_0056);
            }
        }

        private void OnJoinPveClicked()
        {
            var entry = _owner?.MatchEntry;
            if (entry == null) { SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0054)); return; }
            entry.StartPve();
            SetStatus(entry.Status);
        }

        private void OnJoinPvpClicked()
        {
            var rankedUi = Ranked.RankedUiRoot.Instance;
            if (rankedUi != null)
            {
                Hide();
                rankedUi.OpenLobby(_pvpTeamSize);
                return;
            }
            var entry = _owner?.MatchEntry;
            if (entry == null) { SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0054)); return; }
            entry.StartPvp(_pvpTeamSize);
            SetStatus(entry.Status);
        }

        private void OnContinuousClicked()
        {
            var client = _owner?.Client;
            if (client == null) { SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0057)); return; }
            client.ContinuousBattle = !client.ContinuousBattle;
            RefreshContinuousButton();
        }

        private void RefreshContinuousButton()
        {
            bool on = _owner?.Client != null && _owner.Client.ContinuousBattle;
            _continuousButton?.SetText(on ? UiText.Get(UiTextIds.UI_BATTLE_0058) : UiText.Get(UiTextIds.UI_BATTLE_0044));
            BattleFidelityArt.SetButtonSelected(_continuousButton, on);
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
            RefreshSpectateChatButton();
        }

        private void OnSpectateChatSettingChanged()
        {
            RefreshSpectateChatButton();
            if (_boundChatClient != null && !string.IsNullOrEmpty(_boundChatClient.SettingStatus))
            {
                SetStatus(_boundChatClient.SettingStatus);
            }
        }

        private void RefreshSpectateChatButton()
        {
            if (_spectateChatButton == null) return;
            var client = _boundChatClient ?? BattleSpectateChatClient.Instance;
            bool allow = client == null || client.EffectiveAllowSpectateChat;
            bool saving = client != null && client.SettingSaving;
            _spectateChatButton.SetText(allow ? UiText.Get(UiTextIds.UI_BATTLE_0045) : UiText.Get(UiTextIds.UI_BATTLE_0060));
            _spectateChatButton.SetInteractable(!saving);
            BattleFidelityArt.SetButtonSelected(_spectateChatButton, allow);
        }

        private void OnCancelClicked()
        {
            var client = _owner?.Client;
            if (client == null) { SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0057)); return; }
            var entry = _owner?.MatchEntry;
            if (entry != null)
            {
                if (!entry.Cancel()) { SetStatus(entry.Status); return; }
                SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0061));
                return;
            }
            SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0061));
            client.CancelQueue();
        }

        private void OnDuelClicked()
        {
            var client = _owner?.Client;
            if (client == null) { SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0057)); return; }
            string raw = (_targetInput != null ? _targetInput.text : string.Empty)?.Trim();
            if (string.IsNullOrEmpty(raw) || !ulong.TryParse(raw, out ulong target) || target == 0)
            {
                SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0062));
                return;
            }
            if (target == client.MyPlayerId)
            {
                SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0063));
                return;
            }
            SetStatus(UiText.Format(UiTextIds.UI_BATTLE_0064, target));
            client.ChallengePlayer(target);
        }

        private void RefreshButtons()
        {
            bool idle = !_queueing;
            _pveButton?.SetInteractable(idle);
            if (_sizeButtons != null)
            {
                foreach (var sizeButton in _sizeButtons) sizeButton?.SetInteractable(idle);
            }
            _pvpButton?.SetInteractable(idle);
            RefreshMatchSelection();
            _duelButton?.SetInteractable(idle);
            _cancelButton?.SetVisible(_queueing);
            if (_queueText != null && !_queueing) _queueText.text = string.Empty;
        }
    }
}
