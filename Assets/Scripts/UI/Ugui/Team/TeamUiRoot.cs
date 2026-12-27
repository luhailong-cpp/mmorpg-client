using System.Collections.Generic;
using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Sync;
using MmorpgClient.Game.Team;
using MmorpgClient.Game.Team.Voice;
using MmorpgClient.UI.Ugui.Attribute;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.Pet;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using MmorpgClient.Localization;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MmorpgClient.UI.Ugui.Team
{
    /// <summary>
    /// City team entry and session lifetime. TeamClient owns every team request; State only
    /// mirrors it for the window and the entry badge.
    /// </summary>
    public sealed class TeamUiRoot : MonoBehaviour
    {
        public static TeamUiRoot Instance { get; private set; }
        public TeamWindow Window => _window;
        public TeamClient Client => _client;
        public TeamVoiceClient Voice => _voice;
        public BattleMatchEntryClient MatchEntry { get; private set; }
        public TeamInvitationWindow InvitationWindow => _invitations;
        public TeamInvitationDirectory InvitationDirectory => _directory;
        public TeamUiState State { get; } = new(() => Time.realtimeSinceStartup);
        public const float EntryX = 68;
        public const float EntryY = 496;

        private GameClient _game;
        private TeamClient _client;
        private TeamVoiceClient _voice;
        private RectTransform _hud;
        private Button _entry;
        private TMP_Text _entryLabel;
        private TeamWindow _window;
        private TeamInvitationWindow _invitations;
        private TeamInvitationDirectory _directory;
        // 落地恢复的接线(LandingSyncBindings.BindTeam):随 _client 一起建、在 DisposeClient 里先于它解除;
        // Toggle / HidePanel / OnDisable / 换角复位都不碰它(TeamClient.Reset 不清钩子)。
        private System.IDisposable _landingSync;
        private ulong _playerId;
        private bool _available;
        private bool HasView => State != null && _hud != null && _window?.Root != null && _invitations?.Root != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            if (Instance != null) return;
            var go = new GameObject("[TeamUi]");
            DontDestroyOnLoad(go);
            go.AddComponent<TeamUiRoot>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            CityPanelRegistry.Register(this, HidePanel);
            UiText.LanguageChanged += HandleLanguageChanged;
            var canvasObject = new GameObject("TeamCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 187;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(2560, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var design = QdaoUguiFactory.CreateCenteredRect("DesignRoot", canvasObject.transform, 2560, 1080);
            Viewport.UiViewportHost.Attach(canvasObject, design, Viewport.UiViewportLayoutKind.PortraitFitWrapper);
            _hud = QdaoUguiFactory.CreateStretch("HudRoot", design, Vector4.zero);
            QdaoUguiFactory.ConfigureHudCanvas(_hud);
            // The existing right column already fills the screen; use the free space below tracked quests.
            _entry = GameplayUiArt.Button(_hud, UiText.Get(UiTextIds.UI_TEAM_0094), EntryX, EntryY,
                BattleUiStyle.HudEntryWidth, BattleUiStyle.HudEntryHeight, Toggle, true, fontSize: 32);
            _entry.name = "TeamEntry";
            _entryLabel = _entry.GetComponentInChildren<TMP_Text>();
            WorldHudNavigation.Register(WorldHudEntry.Team, (RectTransform)_entry.transform, _entry, _entryLabel);
            QdaoMaster1to1.CreateDualWindowCanvas(transform, "TeamWindowCanvas", 186, out var teamWindowDesign,
                snapshot => _window?.ApplyViewportLayout(snapshot));
            _window = new TeamWindow(teamWindowDesign);
            _window.ApplyViewportLayout(Viewport.ViewportProfileService.Current);
            _window.FreshViewAvailable = () => _client?.HasFreshView == true;
            _window.GetNearbyPlayers = () =>
            {
                if (!_available || _directory == null) return null;
                _directory.Refresh(TeamInvitationSource.Nearby);
                return new List<TeamRole>(_directory.Candidates);
            };
            QdaoMaster1to1.CreateDualWindowCanvas(transform, "TeamInvitationCanvas", 187, out var invitationDesign,
                snapshot => _invitations?.ApplyViewportLayout(snapshot));
            _invitations = new TeamInvitationWindow(invitationDesign);
            _invitations.ApplyViewportLayout(Viewport.ViewportProfileService.Current);
            _invitations.FreshViewAvailable = () => _client?.HasFreshView == true;
            _window.RefreshRequested += () => { if (_available) _client?.Refresh(); };
            _window.DecisionRequested += (id, ok) => { if (_available) _client?.HandleApplication(id, ok); };
            _window.CreateRequested += () => { if (_available) _client?.Create(); };
            _window.ApplyRequested += id => { if (_available) _client?.ApplyJoin(id); };
            _window.InviteRequested += id => { if (_available) _client?.Invite(id); };
            _window.InviteBrowseRequested += () => OpenInvitations(TeamInvitationSource.Friends);
            _window.Closed += () => _invitations.Hide();
            _invitations.RefreshRequested += (source, query) => { if (_available) _directory?.Refresh(source, query); };
            _invitations.LoadMoreRequested += () => { if (_available) _directory?.LoadMore(); };
            _invitations.InviteRequested += id => { if (_available && _client?.HasFreshView == true) _client.Invite(id); };
            _invitations.CreateRequested += () => { if (_available && _client?.HasFreshView == true) _client.Create(); };
            _invitations.Closed += () => _window.SetCovered(false);
            _window.InviteResponseRequested += (teamId, ok) => { if (_available) _client?.RespondInvite(teamId, ok); };
            _window.LeaveRequested += () => { if (_available) _client?.Leave(); };
            _window.KickRequested += id => { if (_available) _client?.Kick(id); };
            _window.TransferRequested += id => { if (_available) _client?.TransferLeader(id); };
            _window.DisbandRequested += () => { if (_available) _client?.Disband(); };
            // v1 has one team dungeon; it matches the server's only PveTeamSizeByConfigId entry.
            _window.StartMatchRequested += () => { if (_available) MatchEntry?.StartPve(); };
            _window.VoiceToggleRequested += ToggleTeamVoice;
            _window.VoiceMicToggleRequested += ToggleTeamVoiceMic;
            _window.VoiceSpeakerToggleRequested += ToggleTeamVoiceSpeaker;
            State.Changed += RenderState;
            State.Reset();
            _hud.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!HasView) { DisposeClient(); return; }
            var game = AppBootstrap.Instance?.GameClient;
            if (_game != game)
            {
                DisposeClient();
                _game = game;
                if (game != null)
                {
                    _client = new TeamClient(new GameClientBattleTransport(game), () => game.GateConnectionIdentity,
                        handler => game.OnTeamSnapshot += handler, handler => game.OnTeamSnapshot -= handler,
                        () => Time.realtimeSinceStartup, game.RpcGuard)
                    {
                        SubscriberErrorHandler = Debug.LogException
                    };
                    _voice = new TeamVoiceClient(_client, new GameClientBattleTransport(game),
                        TeamVoiceChannelFactory.CreateDefault(), () => game.GateConnectionIdentity, ownsChannel: true)
                    {
                        SubscriberErrorHandler = Debug.LogException
                    };
                    _window?.SetVoice(_voice);
                    _client.PrepareMatchNetwork = (ready, failed) => game.Battle.RegionProbe.Prepare(_ => ready(), failed);
                    _client.MatchRecovery = game.TeamMatchRecovery;
                    _client.ActionRecovery = game.TeamActionRecovery;
                    MatchEntry = new BattleMatchEntryClient(_client, game.Battle,
                        BattleUiStyle.PveTeamBattleConfigId, BattleUiStyle.PvpTeamBattleConfigId,
                        () => Time.realtimeSinceStartup, game.RpcGuard);
                    MatchEntry.Notice += ShowMatchNotice;
                    _client.Changed += SyncState;
                    if (game.LandingSync != null) _landingSync = LandingSyncBindings.BindTeam(game.LandingSync, _client);
                    _client.BackfillNotice += ShowBackfillNotice;
                    _directory = new TeamInvitationDirectory(game, () => Social.SocialUiRoot.Instance?.State);
                    _directory.Changed += SyncDirectory;
                }
                _playerId = 0;
                _window.ResetSession();
                _invitations.ResetSession();
                SyncState();
            }
            _client?.ObserveConnection();
            _voice?.ObserveConnection();
            _directory?.ObserveConnection();
            bool inGame = _game != null && _game.InGame && _game.IsGateReady;
            ulong playerId = inGame ? _game.PlayerId : 0;
            if (_playerId != playerId)
            {
                _playerId = playerId;
                _window.ResetSession();
                _invitations.ResetSession();
                _directory?.Reset();
                if (_client != null) _client.Reset();
                else State.Reset(playerId);
                _voice?.Reset();
                MatchEntry?.Reset();
            }
            // 队伍补位匹配:把队伍视图的匹配态与 BattleClient 的排队态对齐(规则见 TeamBackfillQueueSync)。
            if (inGame) _backfillSync.Step(_client, BattleUiRoot.Instance?.Client);
            else _backfillSync.Reset();
            _available = inGame && !(BattleUiRoot.Instance?.IsBattleLayerVisible ?? false);
            _hud.gameObject.SetActive(_available);
            // The live path mirrors the client and holds no token, so this is a no-op kept for consistency.
            State.Tick(Time.realtimeSinceStartup);
            if (!_available) { HidePanel(); return; }
            // Probe, invites, conflict re-pulls and the 30s panel refresh all go out here, one per frame.
            _client?.DrainQueued(_window.IsVisible || _invitations.IsVisible ||
                (WorldSideHudRoot.Instance?.IsPageVisible(WorldSideHudPage.Team) ?? false));
            // A completed background read can still occupy the shared send interval. Re-enable
            // controls when that interval (or their own per-message quota) expires.
            if (_client != null && (State.InvitationCoolingDown != _client.InvitationCoolingDown ||
                State.CreationCoolingDown != _client.CreationCoolingDown)) SyncState();
            bool typing = IsTyping();
            if (!_window.IsVisible && !_invitations.IsVisible && GameplayInputGate.IsKeyboardBlocked) return;
#if ENABLE_INPUT_SYSTEM
            var keys = Keyboard.current;
            if (keys == null) return;
            if (keys.escapeKey.wasPressedThisFrame) { if (_invitations.IsVisible) _invitations.Hide(); else _window.Back(); }
            else if (!typing && keys.tKey.wasPressedThisFrame) Toggle();
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape)) { if (_invitations.IsVisible) _invitations.Hide(); else _window.Back(); }
            else if (!typing && Input.GetKeyDown(KeyCode.T)) Toggle();
#endif
        }

        public void Toggle()
        {
            if (!HasView) return;
            if (_window.IsVisible) { HidePanel(); return; }
            OpenPanel();
        }

        private void OpenPanel(bool refresh = true)
        {
            if (!HasView || !_available) return;
            CityPanelRegistry.HideOthers(this);
            RenderState();
            _window.Show();
            // Opening the panel asks for GetMyTeam; the client queues it when busy or too soon.
            if (refresh) _client?.Refresh();
        }

        public void HidePanel()
        {
            if (_invitations?.Root != null) _invitations.Hide();
            if (_window?.Root != null) _window.Hide();
        }

        /// <summary>组队HUD的列表入口；已经打开时保留大窗，不使用Toggle把它关闭。</summary>
        public void OpenTeamList()
        {
            if (!HasView || !_available) return;
            if (!_window.IsVisible) OpenPanel();
            else _window.Show(TeamPage.Members);
        }

        /// <summary>复用大窗确认与唯一TeamClient；过期视图不能发起依赖成员关系的写操作。</summary>
        public void RequestLeaveConfirmation()
        {
            bool Permitted() => HasView && _available && _client != null && _client.HasFreshView &&
                _client.ServiceAvailable && !State.MatchStarting;
            if (!Permitted() || State.IsBusy || !State.HasLoaded || !State.HasTeam) return;
            // 已有可信视图，先显示确认。此处若用普通列表入口同步刷新，会立即变忙而吞掉本次确认。
            if (!_window.IsVisible) OpenPanel(refresh: false);
            else _window.Show(TeamPage.Members);
            _window.RequestLeaveConfirmation(Permitted);
        }

        public bool RecallCoolingDown => _client?.RecallCoolingDown ?? false;
        public float RecallCooldownRemainingSeconds => _client?.RecallCooldownRemainingSeconds ?? 0f;

        /// <summary>队长一键召集全体在线队员归队(15s 服务端团队冷却)。</summary>
        public void RecallTeamMembers()
        {
            if (!HasView || !_available || _client == null || !_client.HasFreshView || !_client.ServiceAvailable) return;
            if (!_client.IsLeader || _client.Busy) return;
            _client.RecallMembers();
        }

        /// <summary>队长按 长蛇 -> 雁行 -> 五行 顺序切换跑图跟随队形。</summary>
        public void CycleTeamFormation()
        {
            if (!HasView || !_available || _client == null || !_client.HasFreshView || !_client.ServiceAvailable) return;
            if (!_client.IsLeader || _client.Busy) return;
            _client.SetFormation(TeamViewMapper.NextFormation(_client.Snapshot.FollowFormation));
        }

        /// <summary>由玩家显式点击触发开启/退出组队实时语音（满足 WebGL 用户手势与隐私合规）。</summary>
        public void ToggleTeamVoice()
        {
            if (!HasView || _voice == null) return;
            if (_voice.IsActive) _voice.LeaveVoice();
            else if (_voice.CanShowEntry) _voice.JoinVoice();
        }

        public void ToggleTeamVoiceMic() => _voice?.ToggleMicMuted();

        public void ToggleTeamVoiceSpeaker() => _voice?.ToggleSpeakerMuted();

        public void OpenInviteForPlayer(ulong playerId)
        {
            if (!HasView || !_available || playerId == 0 || playerId == _playerId) return;
            _directory?.RememberChatPlayer(playerId);
            OpenInvitations(TeamInvitationSource.Chat, playerId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        public void OpenInvitations(TeamInvitationSource source, string query = "")
        {
            if (!HasView || !_available) return;
            if (!_window.IsVisible) Toggle();
            CityPanelRegistry.HideOthers(this);
            _invitations.SetState(State);
            _window.SetCovered(true);
            _invitations.Show(source, query);
        }

        private readonly TeamBackfillQueueSync _backfillSync = new TeamBackfillQueueSync();

        private void SyncDirectory()
        {
            if (!HasView || _directory == null) return;
            _invitations?.SetCandidates(_directory.Source, _directory.Candidates, _directory.IsLoading,
                _directory.Status, _directory.HasMore);
        }

        private void SyncState()
        {
            if (State == null) return;
            if (_client == null) { State.Reset(_playerId); return; }
            // A probe answered without a view (server read failure) leaves a placeholder "no team"
            // snapshot; the window must show "not synced" rather than offer Create / Apply to a member.
            State.Sync(_client.Snapshot, _client.Invites, _client.HasLoaded && _client.HasView, _client.ServiceAvailable,
                _client.MatchNetworkPreparing ? TeamAction.StartMatch : _client.PendingAction, _client.PendingTarget, _client.HighlightPlayerId, _client.Status,
                _client.InvitationCoolingDown, _client.CreationCoolingDown);
        }

        /// <summary>队伍补位匹配的推送提示:队伍面板通常没开,交给战斗界面弹出来(结束类的还会写进排队面板)。</summary>
        private static void ShowBackfillNotice(string message, bool ended) =>
            BattleUiRoot.Instance?.ShowQueueNotice(message, ended);

        private static void ShowMatchNotice(string message) => BattleUiRoot.Instance?.ShowQueueNotice(message, false);

        /// <summary>入口角标带申请数、组队窗口带成员信息，都是拼出来的，切语种时整份重画。</summary>
        private void HandleLanguageChanged(string _) => RenderState();

        private void RenderState()
        {
            if (!HasView) return;
            _window?.SetState(State);
            _invitations?.SetState(State);
            if (_entryLabel == null) return;
            int applications = State.Snapshot.Applications.Count;
            int invites = State.Invites.Count;
            _entryLabel.text = State.IsLeader && applications > 0 ? UiText.Format(UiTextIds.UI_TEAM_0095,applications)
                : State.HasLoaded && !State.HasTeam && invites > 0 ? UiText.Format(UiTextIds.UI_TEAM_0096,invites)
                : UiText.Get(UiTextIds.UI_TEAM_0094);
        }

        private void DisposeClient()
        {
            _available = false; _game = null; _playerId = 0;
            _backfillSync.Reset();
            if (MatchEntry != null)
            {
                MatchEntry.Notice -= ShowMatchNotice;
                MatchEntry = null;
            }
            // 先解绑再销毁客户端,且放在任何提前返回之前,保证一定释放。
            _landingSync?.Dispose();
            _landingSync = null;
            if (_directory != null)
            {
                _directory.Changed -= SyncDirectory;
                _directory.Dispose();
                _directory = null;
            }
            if (_voice != null)
            {
                _window?.SetVoice(null);
                _voice.Dispose();
                _voice = null;
            }
            if (_client == null) return;
            _client.Changed -= SyncState;
            _client.BackfillNotice -= ShowBackfillNotice;
            _client.Dispose();
            _client = null;
        }

        private static bool IsTyping() => CityPanelRegistry.IsTyping();

        private void OnApplicationPause(bool paused) => _voice?.HandleApplicationPause(paused);

        private void OnDisable() { _available = false; HidePanel(); if (!HasView) DisposeClient(); }

        private void OnDestroy()
        {
            CityPanelRegistry.Unregister(this);
            UiText.LanguageChanged -= HandleLanguageChanged;
            DisposeClient();
            if (State != null) State.Changed -= RenderState;
            HidePanel();
            if (Instance == this) Instance = null;
        }
    }
}
