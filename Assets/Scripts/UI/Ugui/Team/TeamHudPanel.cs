using System;
using MmorpgClient.Game.Team;
using MmorpgClient.Game.Team.Voice;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Team
{
    /// <summary>共用世界栏中的轻量队伍视图；只读现有队伍真值，动作回到原组队及跟随宿主。</summary>
    public sealed class TeamHudPanel : IDisposable
    {
        public static string SummonUnavailableReason => UiText.Get(UiTextIds.UI_TEAM_0014);
        private static readonly Color HostedJade = QdaoUguiTheme.Html("#1F6F52");
        private const float RowHeight = 76;
        private const float ListHeight = 270;
        private const float RowWidth = 396;
        private readonly RectTransform _root, _rows, _voiceBar;
        private readonly TMP_Text _summary, _status, _followStatus, _summonLabel, _formationLabel, _footerHint;
        private readonly Button _list, _leave, _summon, _follow, _formation;
        private readonly Button _voiceToggle, _voiceMic, _voiceSpeaker;
        private readonly TMP_Text _voiceToggleLabel, _voiceMicLabel, _voiceSpeakerLabel;
        private readonly TMP_Text _followLabel;
        private readonly Image _formationIcon;
        private readonly ScrollRect _scroll;
        private TeamUiRoot _owner;
        private TeamUiState _state;
        private TeamVoiceClient _voice;
        private bool _fresh, _disposed;
        private TeamFollowStatus _shownFollow = (TeamFollowStatus)(-1);
        private int _shownRecallSec = -1;

        public RectTransform Root => _root;

        public TeamHudPanel(RectTransform mount)
        {
            if (mount == null) throw new ArgumentNullException(nameof(mount));
            _root = QdaoUguiFactory.CreateRect("TeamHudPanel", mount, 0, 0, 416, 582);
            // 优先使用 team-ui-v2 同风格青翠玉底页签，缺省回退旧底板。
            var title = QdaoUguiFactory.CreateImage("TeamHudTitlePlate", _root, 0, 0, 416, 44,
                Resources.Load<Sprite>("UI/Ugui/WorldHudV3/tab_selected")
                ?? QdaoUguiTheme.RequireSprite("UI/Ugui/WorldHud20261022/chrome/tab-selected"));
            title.type = Image.Type.Sliced;
            Label(UiText.Get(UiTextIds.UI_TEAM_0015), "TeamHudTitle", _root, 18, 2, 380, 40, 27,
                TeamUiArt.Cream, TextAlignmentOptions.Center);
            _summary = Label(UiText.Get(UiTextIds.GAME_TEAM_0115), "TeamHudSummary", _root, 8, 48, 400, 30, 23);
            _status = Label("", "TeamHudStatus", _root, 8, 82, 400, 44, 19, GameplayUiArt.Muted);
            _status.textWrappingMode = TextWrappingModes.Normal;
            _status.alignment = TextAlignmentOptions.TopLeft;

            var viewport = QdaoUguiFactory.CreateRect("TeamHudViewport", _root, 0, 130, 416, ListHeight);
            var hit = viewport.gameObject.AddComponent<Image>();
            hit.color = new Color(1, 1, 1, .001f);
            hit.raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            _rows = QdaoUguiFactory.CreateRect("TeamHudRows", viewport, 0, 0, RowWidth, ListHeight);
            _scroll = viewport.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = viewport;
            _scroll.content = _rows;
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 36;
            var rail = QdaoUguiFactory.CreateRect("TeamHudScrollbar", viewport, 402, 0, 14, ListHeight);
            var railImage = rail.gameObject.AddComponent<Image>();
            railImage.color = QdaoUguiTheme.Html("#E7D6B2");
            var handle = QdaoUguiFactory.CreateStretch("Handle", rail, new Vector4(2, 2, 2, 2));
            var handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = GameplayUiArt.Gold;
            var scrollbar = rail.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = handleImage;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            _scroll.verticalScrollbar = scrollbar;
            _scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            _list = Control(UiText.Get(UiTextIds.UI_TEAM_0016), "TeamHudList", 0, 414, 132, OpenList);
            _leave = Control(UiText.Get(UiTextIds.UI_TEAM_0017), "TeamHudLeave", 142, 414, 132, Leave);
            _summon = Control(UiText.Get(UiTextIds.UI_TEAM_0018), "TeamHudSummon", 284, 414, 132, Summon, true);
            _summonLabel = _summon.GetComponentInChildren<TMP_Text>(true);
            AttachOptionalButtonIcon(_summon, "icon_team_recall");
            _summon.interactable = false;
            _follow = Control(TeamFollowUiRoot.LabelAway, "TeamHudFollow", 0, 474, 132, ToggleFollow);
            _followLabel = _follow.GetComponentInChildren<TMP_Text>(true);
            _formation = Control(UiText.Get(UiTextIds.UI_TEAM_0019), "TeamHudFormation", 142, 474, 132, CycleFormation);
            _formationLabel = _formation.GetComponentInChildren<TMP_Text>(true);
            _formationIcon = AttachOptionalButtonIcon(_formation, "icon_formation_column");
            _formation.interactable = false;
            _followStatus = Label("", "TeamHudFollowStatus", _root, 282, 476, 134, 42, 18, GameplayUiArt.Muted);
            _footerHint = Label(SummonUnavailableReason, "TeamHudSummonReason", _root, 8, 532, 400, 45, 18, GameplayUiArt.Muted);
            _footerHint.textWrappingMode = TextWrappingModes.Normal;
            _footerHint.alignment = TextAlignmentOptions.TopLeft;

            // 组队实时语音紧凑操作条：默认整块隐藏，仅当服务端开启语音且本机宿主有可用语音桥时展示（零侵入首审与既有截图）。
            _voiceBar = QdaoUguiFactory.CreateRect("TeamHudVoiceBar", _root, 0, 532, 416, 44);
            _voiceToggle = TeamUiArt.Button(_voiceBar, TeamVoiceStrings.JoinVoice, 0, 0, 152, 44, ToggleVoice, true, fontSize: 21);
            _voiceToggle.name = "TeamHudVoiceToggle";
            _voiceToggleLabel = _voiceToggle.GetComponentInChildren<TMP_Text>(true);
            _voiceMic = TeamUiArt.Button(_voiceBar, TeamVoiceStrings.MicOn, 162, 0, 122, 44, ToggleVoiceMic, false, fontSize: 20);
            _voiceMic.name = "TeamHudVoiceMic";
            _voiceMicLabel = _voiceMic.GetComponentInChildren<TMP_Text>(true);
            _voiceSpeaker = TeamUiArt.Button(_voiceBar, TeamVoiceStrings.SpeakerOn, 294, 0, 122, 44, ToggleVoiceSpeaker, false, fontSize: 20);
            _voiceSpeaker.name = "TeamHudVoiceSpeaker";
            _voiceSpeakerLabel = _voiceSpeaker.GetComponentInChildren<TMP_Text>(true);
            _voiceBar.gameObject.SetActive(false);
            UiText.LanguageChanged += HandleLanguageChanged;
            Render();
        }

        /// <summary>成员行、召回冷却和阵型名是拼出来的，切语种时整份重画。</summary>
        private void HandleLanguageChanged(string _) => Render();

        /// <summary>同一宿主反复调用不会增加订阅；换宿主先解绑并清空旧主体显示。</summary>
        public void Bind(TeamUiRoot root)
        {
            if (_disposed) return;
            var nextVoice = root != null ? root.Voice : null;
            if (ReferenceEquals(_owner, root) && ReferenceEquals(_voice, nextVoice) && (_state == null || root != null)) return;
            if (_state != null) _state.Changed -= StateChanged;
            if (_voice != null) _voice.Changed -= VoiceChanged;
            _owner = root;
            _state = root != null ? root.State : null;
            _voice = nextVoice;
            _fresh = root != null && root.Client != null && root.Client.HasFreshView;
            if (_state != null) _state.Changed += StateChanged;
            if (_voice != null) _voice.Changed += VoiceChanged;
            _shownFollow = (TeamFollowStatus)(-1);
            _scroll.verticalNormalizedPosition = 1;
            Render();
        }

        /// <summary>显式离线视图入口，用于原生截图和UI测试；不创建网络客户端。</summary>
        public void SetState(TeamUiState state, bool fresh)
        {
            if (_disposed) return;
            if (_state != null) _state.Changed -= StateChanged;
            if (_voice != null) _voice.Changed -= VoiceChanged;
            _owner = null;
            _voice = null;
            _state = state;
            _fresh = fresh;
            if (_state != null) _state.Changed += StateChanged;
            Render();
        }

        public void Tick()
        {
            if (_disposed) return;
            if (_owner != null)
            {
                if (!ReferenceEquals(_voice, _owner.Voice))
                {
                    if (_voice != null) _voice.Changed -= VoiceChanged;
                    _voice = _owner.Voice;
                    if (_voice != null) _voice.Changed += VoiceChanged;
                    RenderVoiceControls();
                }
                bool fresh = _owner.Client != null && _owner.Client.HasFreshView;
                bool freshChanged = _fresh != fresh;
                int recallSec = Mathf.CeilToInt(_owner.RecallCooldownRemainingSeconds);
                if (freshChanged || _shownRecallSec != recallSec)
                {
                    _fresh = fresh;
                    _shownRecallSec = recallSec;
                    UpdateLeaderControls();
                    if (freshChanged) Render();
                }
            }
            RenderFollow();
        }

        private void StateChanged()
        {
            if (_owner != null) _fresh = _owner.Client != null && _owner.Client.HasFreshView;
            Render();
        }

        private void VoiceChanged()
        {
            if (_disposed) return;
            Render();
        }

        private bool CanLeave => _state != null && _state.HasLoaded && _state.HasTeam &&
            _fresh && _state.ServiceAvailable && !_state.IsBusy && !_state.MatchStarting;

        private bool CanLeaderControl => _owner != null && _state != null && _state.HasLoaded && _state.HasTeam &&
            _state.IsLeader && _fresh && _state.ServiceAvailable && !_state.IsBusy;

        private bool CanSummon => CanLeaderControl && !(_owner?.RecallCoolingDown ?? true);

        private void UpdateLeaderControls()
        {
            bool hasTeam = _state != null && _state.HasLoaded && _state.HasTeam;
            int recallSec = _owner != null ? Mathf.CeilToInt(_owner.RecallCooldownRemainingSeconds) : 0;
            _shownRecallSec = recallSec;
            _summon.interactable = CanSummon;
            if (_summonLabel != null)
                _summonLabel.text = recallSec > 0 ? UiText.Format(UiTextIds.UI_TEAM_0020,recallSec) : UiText.Get(UiTextIds.UI_TEAM_0018);
            _formation.interactable = CanLeaderControl;
            if (_formationLabel != null)
                _formationLabel.text = hasTeam
                    ? UiText.Get(UiTextIds.UI_TEAM_0021) + TeamViewMapper.FormatFormationShortName(_state.Snapshot.FollowFormation)
                    : UiText.Get(UiTextIds.UI_TEAM_0022);
            if (_formationIcon != null)
            {
                string key = hasTeam ? FormationIconKey(_state.Snapshot.FollowFormation) : "icon_formation_column";
                var sprite = GameplayUiArt.TryLoadAfkTeamArt(key);
                _formationIcon.sprite = sprite;
                _formationIcon.gameObject.SetActive(sprite != null);
            }
            if (_footerHint != null)
            {
                _footerHint.text = !hasTeam
                    ? SummonUnavailableReason
                    : CanLeaderControl
                        ? UiText.Format(UiTextIds.UI_TEAM_0023,TeamViewMapper.FormatFormationName(_state.Snapshot.FollowFormation))
                        : !_state.IsLeader && _owner != null && _fresh && _state.ServiceAvailable
                            ? UiText.Format(UiTextIds.UI_TEAM_0024,TeamViewMapper.FormatFormationName(_state.Snapshot.FollowFormation))
                            : SummonUnavailableReason;
            }
        }

        private void Render()
        {
            if (_disposed || _root == null) return;
            // 空列表的归一化位置会被ScrollRect返回为0；首次出现溢出名单时应从顶部开始。
            float position = _rows.rect.height > _scroll.viewport.rect.height + .5f ? _scroll.verticalNormalizedPosition : 1;
            GameplayUiArt.Clear(_rows);
            bool loaded = _state != null && _state.HasLoaded;
            bool hasTeam = loaded && _state.HasTeam;
            var snapshot = _state?.Snapshot;
            _summary.text = !loaded ? UiText.Get(UiTextIds.GAME_TEAM_0115) : !hasTeam ? UiText.Get(UiTextIds.UI_TEAM_0025) :
                UiText.Format(UiTextIds.UI_TEAM_0026,snapshot.Members.Count,snapshot.Capacity) + (_state.IsLeader ? UiText.Get(UiTextIds.UI_TEAM_0027) : UiText.Get(UiTextIds.UI_TEAM_0028));
            _status.text = StatusText();
            // 大窗也是查看失败原因与重新同步的入口；业务服务不可用不应封死只读导航。
            _list.interactable = _owner != null;
            _leave.interactable = CanLeave;
            UpdateLeaderControls();
            int rowCount = 0;
            if (hasTeam)
            {
                // TeamViewMapper已按显式JoinSeq稳定排序；行名使用玩家身份，不从下标推导成员身份。
                foreach (var role in snapshot.Members)
                {
                    if (role == null) continue;
                    MemberRow(role, snapshot, rowCount++ * RowHeight);
                }
                int emptyCount = Math.Max(0, snapshot.Capacity - snapshot.Members.Count);
                for (int i = 0; i < emptyCount; ++i)
                    EmptyRow(i, rowCount++ * RowHeight);
            }
            else
            {
                Label(!loaded ? UiText.Get(UiTextIds.UI_TEAM_0029) : UiText.Get(UiTextIds.UI_TEAM_0030), "TeamHudEmpty",
                    _rows, 26, 78, 344, 86, 24, GameplayUiArt.Muted, TextAlignmentOptions.Center)
                    .textWrappingMode = TextWrappingModes.Normal;
            }
            _rows.sizeDelta = new Vector2(RowWidth, Mathf.Max(ListHeight, rowCount * RowHeight));
            _scroll.verticalNormalizedPosition = position;
            _shownFollow = (TeamFollowStatus)(-1);
            RenderFollow();
            RenderVoiceControls();
        }

        private string StatusText()
        {
            if (_state == null) return UiText.Get(UiTextIds.UI_TEAM_0031);
            if (!_state.ServiceAvailable) return string.IsNullOrWhiteSpace(_state.Status) ? UiText.Get(UiTextIds.UI_TEAM_0031) : _state.Status;
            if (!_state.HasLoaded) return string.IsNullOrWhiteSpace(_state.Status) ? UiText.Get(UiTextIds.UI_TEAM_0032) : _state.Status;
            if (!_fresh) return string.IsNullOrWhiteSpace(_state.Status) ? UiText.Get(UiTextIds.UI_TEAM_0033) :
                _state.Status + UiText.Get(UiTextIds.UI_TEAM_0034);
            if (_state.IsLoading) return UiText.Get(UiTextIds.UI_TEAM_0035);
            if (_state.IsBusy) return string.IsNullOrWhiteSpace(_state.Status) ? UiText.Get(UiTextIds.UI_TEAM_0036) : _state.Status;
            if (!string.IsNullOrWhiteSpace(_state.Status)) return _state.Status;
            if (_state.MatchStarting) return UiText.Get(UiTextIds.UI_TEAM_0037);
            if (_state.MatchQueued) return UiText.Format(UiTextIds.UI_TEAM_0038,_state.Snapshot.MatchTargetSize);
            if (_voice != null && _voice.CanShowEntry && !string.IsNullOrWhiteSpace(_voice.Status) &&
                (_voice.State == TeamVoiceConnectionState.Failed || _voice.IsActive))
                return _voice.Status;
            return _state.HasTeam ? UiText.Get(UiTextIds.UI_TEAM_0039) : UiText.Get(UiTextIds.UI_TEAM_0040);
        }

        private void MemberRow(TeamRole role, TeamSnapshot snapshot, float y)
        {
            var row = QdaoUguiFactory.CreateRect("TeamHudMember_" + role.PlayerId, _rows, 0, y, RowWidth, 72);
            TeamUiArt.Art(row, "member_row", 0, 0, RowWidth, 72);
            Portrait(row, role);
            string displayName = TeamViewMapper.DisplayName(role);
            if (_voice != null && _voice.IsConnected && _voice.IsPlayerSpeaking(role.PlayerId))
                displayName += TeamVoiceStrings.SpeakingTag;
            Label(displayName, "TeamHudName_" + role.PlayerId, row, 82, 5, 214, 32, 24);
            string level = role.Level > 0 ? UiText.Format(UiTextIds.UI_ATTRIBUTE_0051,role.Level) : UiText.Get(UiTextIds.UI_TEAM_0041);
            string school = !string.IsNullOrWhiteSpace(role.SchoolName) ? role.SchoolName :
                role.ClassId switch { 1 => UiText.Get(UiTextIds.GAME_BATTLE_0131), 2 => UiText.Get(UiTextIds.GAME_BATTLE_0132), 3 => UiText.Get(UiTextIds.GAME_BATTLE_0133), 4 => UiText.Get(UiTextIds.GAME_BATTLE_0134), _ => UiText.Get(UiTextIds.UI_TEAM_0042) };
            Label(level + " · " + school, "TeamHudDetail_" + role.PlayerId, row, 82, 38, 214, 28, 18, GameplayUiArt.Muted);
            bool leader = role.PlayerId == snapshot.LeaderId;
            bool self = role.PlayerId == snapshot.LocalPlayerId;
            Label(leader ? (self ? UiText.Get(UiTextIds.UI_TEAM_0043) : UiText.Get(UiTextIds.GAME_TOURNAMENT_0101)) : self ? UiText.Get(UiTextIds.UI_BATTLE_0363) : UiText.Get(UiTextIds.GAME_TEAM_0095), "TeamHudRole_" + role.PlayerId,
                row, 296, 6, 90, 30, 18, GameplayUiArt.Ink, TextAlignmentOptions.MidlineRight);
            string presence = !role.OnlineStatusKnown ? UiText.Get(UiTextIds.UI_SKILLS_0129)
                : !role.IsOnline ? (role.IsHosted ? UiText.Get(UiTextIds.UI_SKILLS_0121) : UiText.Get(UiTextIds.UI_GUILD_0235))
                : role.InBattle ? UiText.Get(UiTextIds.UI_SPIRITSHOP_0022) : UiText.Get(UiTextIds.UI_GUILD_0229);
            Color presenceColor = !role.OnlineStatusKnown ? GameplayUiArt.Muted
                : role.IsOnline ? GameplayUiArt.Ink
                : role.IsHosted ? HostedJade : GameplayUiArt.Muted;
            if (role.OnlineStatusKnown && !role.IsOnline && role.IsHosted)
            {
                var hostedSprite = GameplayUiArt.TryLoadAfkTeamArt("icon_team_hosted");
                if (hostedSprite != null)
                {
                    var hostedIcon = QdaoUguiFactory.CreateImage("TeamHudHostedIcon_" + role.PlayerId, row, 304, 42, 22, 22, hostedSprite);
                    hostedIcon.preserveAspect = true;
                    hostedIcon.raycastTarget = false;
                }
            }
            Label(presence, "TeamHudPresence_" + role.PlayerId, row, 296, 39, 90, 28, 18,
                presenceColor, TextAlignmentOptions.MidlineRight);
        }

        private static Image AttachOptionalButtonIcon(Button button, string key)
        {
            if (button == null) return null;
            var sprite = GameplayUiArt.TryLoadAfkTeamArt(key);
            var icon = QdaoUguiFactory.CreateImage("Icon_" + key, button.transform, 10, 11, 24, 24, sprite);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.gameObject.SetActive(sprite != null);
            if (sprite != null)
            {
                var label = button.GetComponentInChildren<TMP_Text>(true);
                if (label != null)
                {
                    var btnRect = (RectTransform)button.transform;
                    float w = btnRect.sizeDelta.x;
                    float h = btnRect.sizeDelta.y;
                    var lr = label.rectTransform;
                    lr.anchorMin = new Vector2(0, 1);
                    lr.anchorMax = new Vector2(0, 1);
                    lr.pivot = new Vector2(0, 1);
                    lr.anchoredPosition = new Vector2(36f, 0f);
                    lr.sizeDelta = new Vector2(Mathf.Max(40f, w - 44f), h);
                }
            }
            return icon;
        }

        private static string FormationIconKey(Teampb.TeamFollowFormationStyle style) => style switch
        {
            Teampb.TeamFollowFormationStyle.TeamFollowFormationEchelon => "icon_formation_echelon",
            Teampb.TeamFollowFormationStyle.TeamFollowFormationWuxing => "icon_formation_wuxing",
            _ => "icon_formation_column",
        };

        private void Portrait(RectTransform row, TeamRole role)
        {
            string id = role.CharacterId;
            if (string.IsNullOrEmpty(id) && role.ClassId >= 1 && role.ClassId <= 4 && (role.Gender == 1 || role.Gender == 2))
                id = QdaoCharacterCatalog.ResolveRole(role.ClassId, role.Gender);
            var sprite = QdaoCharacterCatalog.LoadPortrait(id);
            var circle = QdaoUguiTheme.RequireSprite(QdaoUguiTheme.StatusDotSpritePath);
            var border = QdaoUguiFactory.CreateImage("TeamHudPortraitBorder", row, 7, 4, 64, 64, circle);
            border.color = GameplayUiArt.Gold;
            var mask = QdaoUguiFactory.CreateImage("TeamHudPortraitMask", row, 9, 6, 60, 60, circle);
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var portrait = QdaoUguiFactory.CreateImage("TeamHudPortrait_" + role.PlayerId, mask.transform,
                -30, -4.2f, 120, 120, sprite);
            portrait.preserveAspect = true;
            portrait.gameObject.SetActive(sprite != null);
            if (sprite == null) Label(UiText.Get(UiTextIds.UI_TEAM_0044), "TeamHudPortraitUnknown_" + role.PlayerId,
                row, 10, 22, 58, 28, 16, GameplayUiArt.Muted, TextAlignmentOptions.Center);
        }

        private void EmptyRow(int index, float y)
        {
            var row = QdaoUguiFactory.CreateRect("TeamHudEmptySlot_" + index, _rows, 0, y, RowWidth, 72);
            TeamUiArt.Art(row, "member_row", 0, 0, RowWidth, 72);
            var invite = TeamUiArt.Button(row, "+", 11, 10, 52, 52, OpenList, false,
                _owner != null && _state?.ServiceAvailable == true, fontSize: 30);
            invite.name = "TeamHudEmptySlotAction_" + index;
            Label(UiText.Get(UiTextIds.UI_TEAM_0045), "TeamHudEmptySlotLabel", row, 82, 8, 280, 30, 23);
            Label(UiText.Get(UiTextIds.UI_TEAM_0046), "TeamHudEmptySlotHint", row, 82, 38, 280, 26, 18, GameplayUiArt.Muted);
        }

        private void RenderFollow()
        {
            var status = TeamFollowUiRoot.Instance != null ? TeamFollowUiRoot.Instance.Follow.Status : TeamFollowStatus.None;
            if (_shownFollow == status) return;
            _shownFollow = status;
            bool member = _state != null && _state.HasLoaded && _state.HasTeam && !_state.IsLeader;
            // 暂离让服务器停止驱动，过期视图也不能阻止玩家停下跟随；归队会让服务端移动人，须有新鲜视图。
            _follow.interactable = _owner != null && member && (TeamFollowUiRoot.Instance?.CanToggleAway ?? false);
            _followLabel.text = status == TeamFollowStatus.Away ? TeamFollowUiRoot.LabelRejoin : TeamFollowUiRoot.LabelAway;
            _followStatus.text = status switch
            {
                TeamFollowStatus.Following => UiText.Get(UiTextIds.UI_TEAM_0047),
                TeamFollowStatus.Away => UiText.Get(UiTextIds.UI_TEAM_0048),
                TeamFollowStatus.LeaderOutOfSight => UiText.Get(UiTextIds.UI_TEAM_0049),
                _ => _state?.IsLeader == true ? UiText.Get(UiTextIds.UI_TEAM_0050) : UiText.Get(UiTextIds.UI_TEAM_0051)
            };
        }

        private void OpenList() => _owner?.OpenTeamList();
        private void Summon() { if (CanSummon) _owner?.RecallTeamMembers(); }
        private void CycleFormation() { if (CanLeaderControl) _owner?.CycleTeamFormation(); }
        private void ToggleVoice() => _owner?.ToggleTeamVoice();
        private void ToggleVoiceMic() => _owner?.ToggleTeamVoiceMic();
        private void ToggleVoiceSpeaker() => _owner?.ToggleTeamVoiceSpeaker();

        private void RenderVoiceControls()
        {
            if (_voiceBar == null) return;
            bool show = _voice != null && _voice.CanShowEntry;
            _voiceBar.gameObject.SetActive(show);
            if (_footerHint != null) _footerHint.gameObject.SetActive(!show);
            if (!show) return;

            bool active = _voice.IsActive;
            bool connected = _voice.IsConnected;
            if (_voiceToggleLabel != null)
            {
                _voiceToggleLabel.text = connected ? TeamVoiceStrings.LeaveVoice
                    : active ? TeamVoiceStrings.Connecting : TeamVoiceStrings.JoinVoice;
            }
            _voiceToggle.interactable = !active || connected;
            _voiceMic.interactable = active;
            _voiceSpeaker.interactable = active;
            if (_voiceMicLabel != null) _voiceMicLabel.text = _voice.IsMicMuted ? TeamVoiceStrings.MicMuted : TeamVoiceStrings.MicOn;
            if (_voiceSpeakerLabel != null) _voiceSpeakerLabel.text = _voice.IsSpeakerMuted ? TeamVoiceStrings.SpeakerMuted : TeamVoiceStrings.SpeakerOn;
        }

        /// <summary>暂离随时可点(撤回跟随声明)；归队会重新声明、由服务端把人带回队长身后，必须有新鲜视图及可用服务。</summary>
        public static bool CanToggleFollow(TeamFollowStatus status, bool fresh, bool serviceAvailable) => status switch
        {
            TeamFollowStatus.Following or TeamFollowStatus.LeaderOutOfSight => true,
            TeamFollowStatus.Away => fresh && serviceAvailable,
            _ => false
        };

        private void Leave() { if (CanLeave) _owner?.RequestLeaveConfirmation(); }
        private void ToggleFollow()
        {
            if (!_follow.interactable) return;
            TeamFollowUiRoot.Instance?.ToggleAway();
            var events = EventSystem.current;
            if (events != null && events.currentSelectedGameObject == _follow.gameObject)
                events.SetSelectedGameObject(null);
            _shownFollow = (TeamFollowStatus)(-1);
            RenderFollow();
            RenderVoiceControls();
        }

        private Button Control(string caption, string name, float x, float y, float width, Action action, bool primary = false)
        {
            var button = TeamUiArt.Button(_root, caption, x, y, width, 44, action, primary, fontSize: 23);
            button.name = name;
            return button;
        }

        private static TMP_Text Label(string value, string name, UnityEngine.Transform parent, float x, float y,
            float width, float height, float size, Color? color = null, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var text = GameplayUiArt.Text(parent, value, x, y, width, height, size, color ?? GameplayUiArt.Ink, alignment: alignment);
            text.name = name;
            return text;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            UiText.LanguageChanged -= HandleLanguageChanged;
            if (_state != null) _state.Changed -= StateChanged;
            if (_voice != null) _voice.Changed -= VoiceChanged;
            _state = null;
            _voice = null;
            _owner = null;
            if (_root == null) return;
            _root.gameObject.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(_root.gameObject);
            else UnityEngine.Object.DestroyImmediate(_root.gameObject);
        }
    }
}
