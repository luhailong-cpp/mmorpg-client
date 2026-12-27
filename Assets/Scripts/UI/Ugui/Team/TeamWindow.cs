using System;
using System.Collections.Generic;
using System.Globalization;
using MmorpgClient.Game.Team;
using MmorpgClient.Game.Team.Voice;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.World;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Team.TeamUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Team
{
    /// <summary>
    /// Member and application (or received-invite) lists share one view, driven only by
    /// authoritative state; every button re-checks its permission before emitting an intent.
    /// </summary>
    public sealed partial class TeamWindow
    {
        public const int RowsPerPage = 4;
        public const int MaxMemberCards = 5;
        public event Action RefreshRequested;
        public event Action<ulong, bool> DecisionRequested;
        public event Action CreateRequested;
        public event Action<ulong> ApplyRequested;
        public event Action<ulong> InviteRequested;
        public event Action InviteBrowseRequested;
        public event Action<ulong, bool> InviteResponseRequested;
        public event Action LeaveRequested;
        public event Action<ulong> KickRequested;
        public event Action<ulong> TransferRequested;
        public event Action DisbandRequested;
        public event Action StartMatchRequested;
        public event Action VoiceToggleRequested;
        public event Action VoiceMicToggleRequested;
        public event Action VoiceSpeakerToggleRequested;
        /// <summary>队伍补位匹配:参数是目标人数(大于当前队伍人数)。直接开战仍走 StartMatchRequested。</summary>
        public event Action<uint> BackfillRequested;
        public event Action Closed;
        public RectTransform Root => _root;
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public bool IsModalOpen => _modal != null;
        /// <summary>生产宿主提供队伍视图新鲜度；离线预览可省略，不影响只读刷新与浏览。</summary>
        public Func<bool> FreshViewAvailable { get; set; }
        public Func<IReadOnlyList<TeamRole>> GetNearbyPlayers { get; set; }
        // Kept for callers that open a particular list. Both lists remain visible.
        public TeamPage Page { get; private set; }
        public int MemberPageIndex { get; private set; }
        public int ApplicationPageIndex { get; private set; }
        public int PageIndex => Page == TeamPage.Applications ? ApplicationPageIndex : MemberPageIndex;

        private static readonly Color BodyInk = QdaoUguiTheme.Html("#1C2622");
        private static readonly Color BodyMuted = QdaoUguiTheme.Html("#4E4A3E");
        private static readonly Color Jade = QdaoUguiTheme.Html("#2E6650");
        private static readonly Color Border = QdaoUguiTheme.Html("#C7B68E");
        private static readonly Color ErrorInk = QdaoUguiTheme.Html("#9A3B2E");
        private static string BusyHint => UiText.Get(UiTextIds.GAME_TEAM_0019);
        private static TMP_FontAsset _bodyFont;
        private readonly RectTransform _root, _frame, _members, _applications;
        private readonly CanvasGroup _frameControls;
        private readonly Image _exactApplicationTitle, _exactRefresh;
        private readonly Image _summaryFallbackPlate, _exactLeaderState, _exactFooterSync, _exactInstruction;
        private readonly TMP_Text _teamCountValue, _teamIdValue, _memberVacancyValue;
        private readonly TMP_Text _summary, _status, _memberCount, _applicationCount, _applicationTitle, _leaderState, _footerSync;
        private readonly TMP_Text _memberPageLabel, _applicationPageLabel, _refreshLabel, _startMatchLabel;
        private readonly Button _refresh, _close, _memberPrevious, _memberNext, _applicationPrevious, _applicationNext;
        private readonly Button _startMatch, _invite, _disband, _leave, _create, _apply;
        private readonly Button _teamNumber;
        private readonly RectTransform _voiceBar;
        private readonly Button _voiceToggle, _voiceMic, _voiceSpeaker;
        private readonly TMP_Text _voiceToggleLabel, _voiceMicLabel, _voiceSpeakerLabel;
        private TeamUiState _state;
        private TeamVoiceClient _voice;
        private GameObject _returnFocus, _modalReturnFocus;
        // Row buttons are rebuilt by every Render, so the opener is also remembered by name and list.
        private string _modalReturnName;
        private UnityEngine.Transform _modalReturnList;
        private RectTransform _modal;
        private Func<bool> _modalAllowed;
        private bool _modalLeader;
        private TMP_Text _modalHint;
        // Set only while a dialog re-checks its permission: a request in flight is transient and must not
        // close the dialog or silently drop its action.
        private bool _ignoreBusy;

        public TeamWindow(UnityEngine.Transform parent)
        {
            _root=QdaoUguiFactory.CreateStretch("TeamWindow",parent,Vector4.zero);
            _root.gameObject.SetActive(false);
            var shade=_root.gameObject.AddComponent<Image>();shade.color=new Color(.025f,.10f,.08f,.68f);shade.raycastTarget=true;
            _root.gameObject.AddComponent<GameplayInputBlocker>();
            // All main-panel measurements are original-art pixels (1931×814, opaque width 1738px); lock 1:1 on >=1920px viewports.
            var frame=QdaoUguiFactory.CreateCenteredRect("TeamFrame",_root,1931,814);
            _frame = frame;
            QdaoMaster1to1.AttachSafeFit(frame,1931f,814f,1744f,814f);
            _frameControls=frame.gameObject.AddComponent<CanvasGroup>();
            Tweening.UiInteractiveFeedback.AttachPopupReveal(frame);
            // 使用 TeamStyleCommon V2.1 公共 9-slice 母壳与破框贴片拼装，外框严格对齐 team-ui-v2.png 实测金框 (136, 86, 1656, 703)，使顶部云匾破框凸出 83px。
            var skin = Art(frame, "team_skin", 136, 86, 1656, 703);
            skin.name = "TeamSkin";
            skin.type = skin.sprite != null && skin.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            skin.raycastTarget = false;
            Attribute.CharacterAttributeVisuals.DecorateTeamWindow(skin.rectTransform, 1656f, 703f);
            var plaqueSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque");
            if (plaqueSp != null)
            {
                QdaoUguiFactory.CreateImage("TeamTitlePlaque", frame, (1931f - 720f) * 0.5f, 3f, 720f, 132f, plaqueSp, false).preserveAspect = true;
                var heading = Label(frame, UiText.Get(UiTextIds.UI_TEAM_0015), (1931f - 500f) * 0.5f, 45f, 500f, 56f, 45f, Cream, TextAlignmentOptions.Center, bold: true);
                QdaoUguiTheme.ApplyTypography(heading, QdaoUiTypographyRole.Title);
            }
            var subPill = Art(frame, "badge_self", (1931f - 252f) * 0.5f, 108f, 252f, 36f);
            subPill.raycastTarget = false;
            Label(frame, UiText.Get(UiTextIds.UI_TEAM_0094), (1931f - 232f) * 0.5f, 108f, 232f, 36f, 19f, Cream, TextAlignmentOptions.Center, bold: true);

            // 左右双栏宣纸金线内框（1:1 对齐 team-ui-v2.png 实测像素：左框 y=157..721，右框 y=182..721）
            var leftInnerCard = Art(frame, "content_panel", 183f, 157f, 884f, 564f);
            leftInnerCard.name = "TeamMembersInnerCard";
            leftInnerCard.raycastTarget = false;
            var rightInnerCard = Art(frame, "content_panel", 1090f, 182f, 656f, 539f);
            rightInnerCard.name = "TeamApplicationsInnerCard";
            rightInnerCard.raycastTarget = false;

            var leftHeader = Art(frame, "section_header", 175f, 122f, 426f, 71f);
            leftHeader.raycastTarget = false;
            Label(frame, UiText.Get(UiTextIds.GAME_TOURNAMENT_0104), 260f, 136f, 210f, 46f, 33f, Cream, TextAlignmentOptions.MidlineLeft, bold: true);
            var closeTasselSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_tassel");
            if (closeTasselSp != null)
                QdaoUguiFactory.CreateImage("CloseTassel", frame, 1784f, 112f, 62f, 142f, closeTasselSp, false).preserveAspect = true;
            var closeSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_btn");
            if (closeSp != null)
            {
                _close = QdaoUguiFactory.CreateArtButton("CloseTeamWindow", frame, 1736f, 24f, 108f, 112f, closeSp, out var closeArt);
                closeArt.preserveAspect = true;
                TeamStyle.QdaoTeamWindowShell.ConfigureButtonFeedback(_close);
            }
            else
            {
                _close = QdaoUguiFactory.CreateHitButton("CloseTeamWindow", frame, 1747, 32, 86, 86);
            }
            _close.navigation=new Navigation{mode=Navigation.Mode.Automatic};_close.onClick.AddListener(Hide);
            _summaryFallbackPlate=ExactArt(frame,"summary-fallback",1206,111,338,43);
            _summaryFallbackPlate.gameObject.SetActive(false);
            _summary=Label(frame,UiText.Get(UiTextIds.UI_TEAM_0097),1142,112,394,36,21,BodyInk,TextAlignmentOptions.MidlineRight);
            _summary.enableAutoSizing=true;_summary.fontSizeMin=16;_summary.fontSizeMax=21;
            _teamCountValue=Label(frame,"",1288,114,51,36,20,BodyInk,TextAlignmentOptions.Center);
            _teamIdValue=Label(frame,"",1462,114,68,36,20,BodyInk,TextAlignmentOptions.Center);
            _teamNumber = QdaoUguiFactory.CreateHitButton("ShowTeamNumbers", frame, 1280, 110, 260, 42);
            _teamNumber.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            _teamNumber.onClick.AddListener(ShowTeamNumbers);
            Art(frame,"badge_self",1545,108,159,44);
            _leaderState=Label(frame,UiText.Get(UiTextIds.UI_TEAM_0044),1553,108,143,44,24,Cream,TextAlignmentOptions.Center);
            _exactLeaderState=ExactArt(frame,"leader-state",1543,108,161,47);
            _memberCount=Label(frame,"",896,160,151,34,25,BodyMuted,TextAlignmentOptions.MidlineRight);
            _memberVacancyValue=Label(frame,"",973,160,30,34,25,BodyMuted,TextAlignmentOptions.Center);
            _memberVacancyValue.enableAutoSizing=true;_memberVacancyValue.fontSizeMin=16;_memberVacancyValue.fontSizeMax=25;
            ExactArt(frame,"application-title-empty",1102,152,420,68);
            _applicationTitle=Text(frame,UiText.Get(UiTextIds.UI_TEAM_0098),1190,163,174,44,33,Cream);
            _applicationTitle.alignment = TextAlignmentOptions.MidlineLeft;
            QdaoUguiTheme.ApplyTypography(_applicationTitle, QdaoUiTypographyRole.Title);
            _exactApplicationTitle=ExactArt(frame,"application-title",1102,152,420,68);
            var countDot=ExactArt(frame,"application-count-empty",1368,163,46,44);countDot.name="ApplicationCountBadge";
            _applicationCount=Label(frame,"",1370,163,42,44,25,Cream,TextAlignmentOptions.Center);
            _applicationCount.enableAutoSizing=true;_applicationCount.fontSizeMin=18;_applicationCount.fontSizeMax=32;
            _applicationCount.name="TeamApplicationCount";
            _members=QdaoUguiFactory.CreateRect("TeamMembers",frame,197,201,851,516);
            _applications=QdaoUguiFactory.CreateRect("TeamApplications",frame,1110,238,619,399);
            _memberPrevious=Control(frame,UiText.Get(UiTextIds.UI_GUILD_0365),638,160,83,35,()=>MovePage(TeamPage.Members,-1),size:20);_memberPrevious.name="MemberPreviousPage";
            _memberPageLabel=Label(frame,"",724,160,85,35,20,BodyMuted,TextAlignmentOptions.Center);
            _memberNext=Control(frame,UiText.Get(UiTextIds.UI_GUILD_0366),812,160,83,35,()=>MovePage(TeamPage.Members,1),size:20);_memberNext.name="MemberNextPage";
            _applicationPrevious=Control(frame,UiText.Get(UiTextIds.UI_GUILD_0365),1532,190,66,36,()=>MovePage(TeamPage.Applications,-1),size:18);_applicationPrevious.name="ApplicationPreviousPage";
            _applicationPageLabel=Label(frame,"",1598,190,60,36,18,BodyMuted,TextAlignmentOptions.Center);
            _applicationNext=Control(frame,UiText.Get(UiTextIds.UI_GUILD_0366),1658,190,66,36,()=>MovePage(TeamPage.Applications,1),size:18);_applicationNext.name="ApplicationNextPage";
            var divSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_divider_cloud");
            if (divSp != null)
            {
                var statusDivL = QdaoUguiFactory.CreateImage("TeamApplyHintRuleL", frame, 1144f, 678f, 110f, 14f, divSp, false);
                statusDivL.color = new Color(1f, 1f, 1f, 0.72f);
                var statusDivR = QdaoUguiFactory.CreateImage("TeamApplyHintRuleR", frame, 1582f, 678f, 110f, 14f, divSp, false);
                statusDivR.color = new Color(1f, 1f, 1f, 0.72f);
            }
            _status=Label(frame,"",1112,663,612,44,23,BodyMuted,TextAlignmentOptions.Center);
            _exactInstruction=ExactArt(frame,"application-instruction",1276,664,283,39);
            var syncDot = Art(frame, "status_online", 246f, 740f, 29f, 29f, true);
            syncDot.raycastTarget = false;
            _footerSync=Label(frame,UiText.Get(UiTextIds.UI_BATTLE_0368),288,734,258,43,23,BodyMuted);
            _exactFooterSync=ExactArt(frame,"footer-sync",284,732,174,45);
            // Added gameplay actions retain fixed slots inside the original panel's footer.
            _startMatch=Control(frame,UiText.Get(UiTextIds.UI_TEAM_0099),568,733,166,44,ConfirmStartMatch,true,size:23);_startMatch.name="StartTeamMatch";
            _startMatchLabel=_startMatch.GetComponentInChildren<TMP_Text>(true);
            _invite=Control(frame,UiText.Get(UiTextIds.UI_SOCIAL_0082),741,733,166,44,PromptInvite,size:23);_invite.name="InviteToTeam";
            _disband=Control(frame,UiText.Get(UiTextIds.UI_TEAM_0100),914,733,166,44,ConfirmDisband,size:23);_disband.name="DisbandTeam";
            _create=Control(frame,UiText.Get(UiTextIds.UI_TEAM_0058),914,733,166,44,()=>{if(CanCreate)CreateRequested?.Invoke();},true,size:23);_create.name="CreateTeam";
            _leave=Control(frame,UiText.Get(UiTextIds.UI_TEAM_0101),1087,733,166,44,ConfirmLeave,size:23);_leave.name="LeaveTeam";
            _apply=Control(frame,UiText.Get(UiTextIds.UI_TEAM_0102),1087,733,166,44,PromptApply,size:23);_apply.name="ApplyJoinTeam";
            _refresh=Control(frame,UiText.Get(UiTextIds.UI_BATTLE_0456),1538,725,181,54,()=>{if(CanAct)RefreshRequested?.Invoke();},size:27);_refresh.name="RefreshTeam";
            _refreshLabel=_refresh.GetComponentInChildren<TMP_Text>(true);
            _exactRefresh=ExactArt(_refresh.transform,"refresh",-2,0,184,54);
            _refresh.targetGraphic=_refresh.GetComponent<Image>();
            // 组队大窗实时语音操作条：默认整块隐藏，仅当服务端开启语音且本机宿主可用时展示（零侵入既有截图与首审）。
            _voiceBar=QdaoUguiFactory.CreateRect("TeamWindowVoiceBar",frame,1260,733,268,44);
            _voiceToggle=Control(_voiceBar,TeamVoiceStrings.JoinVoice,0,0,106,44,()=>VoiceToggleRequested?.Invoke(),true,size:19);
            _voiceToggle.name="TeamWindowVoiceToggle";
            _voiceToggleLabel=_voiceToggle.GetComponentInChildren<TMP_Text>(true);
            _voiceMic=Control(_voiceBar,TeamVoiceStrings.MicOn,110,0,76,44,()=>VoiceMicToggleRequested?.Invoke(),size:17);
            _voiceMic.name="TeamWindowVoiceMic";
            _voiceMicLabel=_voiceMic.GetComponentInChildren<TMP_Text>(true);
            _voiceSpeaker=Control(_voiceBar,TeamVoiceStrings.SpeakerOn,190,0,78,44,()=>VoiceSpeakerToggleRequested?.Invoke(),size:17);
            _voiceSpeaker.name="TeamWindowVoiceSpeaker";
            _voiceSpeakerLabel=_voiceSpeaker.GetComponentInChildren<TMP_Text>(true);
            _voiceBar.gameObject.SetActive(false);
            UpdateFooter(false,false,false);
        }

        public void SetState(TeamUiState state)
        {
            _state = state;
            if (IsVisible) Render();
        }

        public void SetVoice(TeamVoiceClient voice)
        {
            if (ReferenceEquals(_voice, voice)) return;
            if (_voice != null) _voice.Changed -= HandleVoiceChanged;
            _voice = voice;
            if (_voice != null) _voice.Changed += HandleVoiceChanged;
            if (IsVisible) Render();
            else UpdateVoiceBar();
        }

        private void HandleVoiceChanged()
        {
            if (IsVisible) Render();
            else UpdateVoiceBar();
        }

        /// <summary>The invitation overlay owns both pointer and keyboard focus while it is visible.</summary>
        public void SetCovered(bool covered)
        {
            if (_frameControls == null) return;
            _frameControls.interactable = !covered;
            _frameControls.blocksRaycasts = !covered;
        }

        public void Show(TeamPage page = TeamPage.Members)
        {
            bool opening = !IsVisible;
            if (opening) _returnFocus = EventSystem.current?.currentSelectedGameObject;
            // Legacy Approved callers land on members; approval history is never rendered.
            Page = page == TeamPage.Applications ? TeamPage.Applications : TeamPage.Members;
            _root.gameObject.SetActive(true);
            Render();
            if (opening && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(_close.gameObject);
        }

        public void Hide()
        {
            if (_root == null) return;
            CloseModal();
            bool visible = IsVisible;
            _root.gameObject.SetActive(false);
            if (visible && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(_returnFocus != null && _returnFocus.activeInHierarchy ? _returnFocus : null);
            _returnFocus = null;
            if (visible) Closed?.Invoke();
        }

        /// <summary>Escape: an open dialog closes first, then the window.</summary>
        public void Back()
        {
            if (IsModalOpen) CloseModal();
            else Hide();
        }

        public void ResetSession()
        {
            CloseModal();
            Hide();
            _state = null;
            MemberPageIndex = ApplicationPageIndex = 0;
            Page = TeamPage.Members;
            Clear(_members);
            Clear(_applications);
        }

        private bool CanAct => _state != null && _state.ServiceAvailable && (_ignoreBusy || !_state.IsBusy);
        private bool CanWrite => CanAct && FreshViewAvailable?.Invoke() != false;
        private bool CanJoin => CanWrite && _state.HasLoaded && !_state.HasTeam;
        private bool CanCreate => CanJoin && !_state.CreationCoolingDown;
        private bool CanManage => CanWrite && _state.IsLeader && !_state.MatchStarting;
        // 补位匹配中不锁名单(名单一变服务端就让全队退出匹配),只是不能再发起一次开战。
        private bool CanStartMatch => CanManage && !_state.MatchQueued;
        private bool CanLeave => CanWrite && _state.HasTeam && !_state.MatchStarting;
        // Invitations and rejections stay open while the roster is locked for a match.
        private bool CanInvite => CanWrite && _state.IsLeader && !_state.IsFull;
        private bool CanApprove => CanWrite && _state.IsLeader && !_state.IsFull && !_state.MatchStarting;
        private bool CanReject => CanWrite && _state.IsLeader;
        private bool NoTeam => _state != null && _state.HasLoaded && !_state.HasTeam;

        private void MovePage(TeamPage page, int delta)
        {
            Page = page;
            if (page == TeamPage.Applications) ApplicationPageIndex += delta;
            else MemberPageIndex += delta;
            Render();
        }

        private void Render()
        {
            string focusName = null;
            RectTransform focusContainer = null;
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (selected != null)
            {
                if (selected.transform.IsChildOf(_members)) focusContainer = _members;
                else if (selected.transform.IsChildOf(_applications)) focusContainer = _applications;
                if (focusContainer != null) focusName = selected.name;
            }
            Clear(_members);
            Clear(_applications);
            var data = _state?.Snapshot;
            bool hasTeam = _state?.HasTeam == true;
            bool noTeam = NoTeam;
            bool leader = _state?.IsLeader == true;
            int members = data?.Members.Count ?? 0;
            int capacity = Math.Max(1, data?.Capacity ?? MaxMemberCards);
            int applications = data?.Applications.Count ?? 0;
            int invites = _state?.Invites.Count ?? 0;
            int rightItems = noTeam ? invites : applications;
            // 队员看不到申请明细,标题计数取服务器给的总数,与正文"N 条待处理申请"一致
            int applicationTotal = hasTeam && !leader ? (int)(_state.Snapshot?.ApplicationCount ?? 0) : applications;
            _summary.text=hasTeam ? UiText.Format(UiTextIds.UI_TEAM_0103,members,capacity,data.TeamId)
                : noTeam ? UiText.Format(UiTextIds.UI_TEAM_0104,data.LocalPlayerId) : UiText.Get(UiTextIds.UI_TEAM_0097);
            _summaryFallbackPlate.gameObject.SetActive(false);
            _summary.color=BodyInk;
            _teamCountValue.text="";
            _teamIdValue.text="";
            _teamNumber.gameObject.SetActive(hasTeam);
            _leaderState.text=hasTeam?(leader?UiText.Get(UiTextIds.UI_CORELOOP_0049):UiText.Get(UiTextIds.UI_TEAM_0105)):UiText.Get(UiTextIds.UI_TEAM_0106);
            _exactLeaderState.gameObject.SetActive(false);
            _leaderState.color=Cream;
            _footerSync.text=_state?.HasLoaded==true?UiText.Get(UiTextIds.UI_TEAM_0107):UiText.Get(UiTextIds.UI_BATTLE_0368);
            _exactFooterSync.gameObject.SetActive(false);
            _footerSync.color=BodyMuted;
            _memberCount.text=UiText.Format(UiTextIds.UI_TEAM_0108,Math.Max(0,capacity-members));
            _memberVacancyValue.text="";
            _applicationTitle.text = noTeam ? UiText.Get(UiTextIds.UI_TEAM_0109) : UiText.Get(UiTextIds.UI_TEAM_0098);
            _exactApplicationTitle.gameObject.SetActive(false);
            _applicationTitle.color = Cream;
            _applicationCount.text = (noTeam ? invites : applicationTotal).ToString();
            _status.text = StatusText();
            _exactInstruction.gameObject.SetActive(false);
            _status.color=BodyMuted;
            _refresh.interactable = CanAct;
            _refreshLabel.text = _state?.IsLoading == true ? UiText.Get(UiTextIds.UI_TEAM_0111) : UiText.Get(UiTextIds.UI_BATTLE_0456);
            _exactRefresh.gameObject.SetActive(false);
            _refreshLabel.color = Ink;
            UpdateFooter(hasTeam, leader, noTeam);
            UpdateVoiceBar();
            int memberPages = noTeam ? 1 : 1 + (Math.Max(capacity, members) - 1) / MaxMemberCards;
            int applicationPages = Math.Max(1, (rightItems + RowsPerPage - 1) / RowsPerPage);
            MemberPageIndex = Mathf.Clamp(MemberPageIndex, 0, memberPages - 1);
            ApplicationPageIndex = Mathf.Clamp(ApplicationPageIndex, 0, applicationPages - 1);
            Pagination(_memberPrevious, _memberNext, _memberPageLabel, MemberPageIndex, memberPages);
            Pagination(_applicationPrevious, _applicationNext, _applicationPageLabel, ApplicationPageIndex, applicationPages);
            if (noTeam)
            {
                RenderNoTeam();
                RenderInvites();
            }
            else
            {
                RenderMembers(capacity);
                RenderApplications();
            }
            if (focusName != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(FocusInList(focusContainer, focusName));
            else if (selected != null && !Usable(selected) && selected.transform.IsChildOf(_root) && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(_close.gameObject);
            // An open dialog follows the state: it closes once its action is no longer permitted (a request
            // in flight does not count) or the local player's leadership changed, so its text never goes stale.
            if (_modal != null && (!ModalPermitted() || (_state?.IsLeader == true) != _modalLeader)) CloseModal();
            else if (_modalHint != null && _state?.IsBusy != true && _modalHint.text == BusyHint) _modalHint.text = "";
        }

        /// <summary>Rebuilt rows keep focus in the same list: same button, else its first usable one, else refresh / close.</summary>
        private GameObject FocusInList(UnityEngine.Transform list, string name)
        {
            if (list != null)
            {
                Button first = null;
                foreach (var button in list.GetComponentsInChildren<Button>())
                {
                    if (!button.interactable) continue;
                    if (button.name == name) return button.gameObject;
                    if (first == null) first = button;
                }
                if (first != null) return first.gameObject;
            }
            return _refresh.interactable ? _refresh.gameObject : _close.gameObject;
        }

        private static bool Usable(GameObject target) =>
            target != null && target.activeInHierarchy &&
            (!target.TryGetComponent(out Selectable selectable) || selectable.interactable);

        private string StatusText()
        {
            if (_state == null) return UiText.Get(UiTextIds.UI_TEAM_0112);
            if (!string.IsNullOrWhiteSpace(_state.Status)) return _state.Status;
            if (_state.IsBusy) return UiText.Get(UiTextIds.UI_TEAM_0113);
            if (!_state.ServiceAvailable) return UiText.Get(UiTextIds.UI_TEAM_0112);
            if (!_state.HasLoaded) return UiText.Get(UiTextIds.GAME_TEAM_0012);
            if (!_state.HasTeam) return UiText.Get(UiTextIds.UI_TEAM_0114);
            if (_state.MatchStarting) return UiText.Get(UiTextIds.UI_TEAM_0115);
            if (_state.MatchQueued)
                // 状态栏只有一行(936 宽、28 号、溢出省略),这句话要控制在 30 个全角字以内;完整规则在开战确认框和排队面板里。
                return _state.Snapshot.MatchMode == Match.MatchMode.PvpTeam
                    ? UiText.Format(UiTextIds.UI_TEAM_0116,_state.Snapshot.MatchTargetSize,_state.Snapshot.MatchTargetSize)
                    : UiText.Format(UiTextIds.UI_TEAM_0117,_state.Snapshot.MatchTargetSize);
            if (!_state.IsLeader) return UiText.Get(UiTextIds.UI_TEAM_0118);
            if (_state.IsFull) return UiText.Get(UiTextIds.UI_TEAM_0119);
            return UiText.Get(UiTextIds.UI_TEAM_0110);
        }

        private void UpdateFooter(bool hasTeam, bool leader, bool noTeam)
        {
            Footer(_startMatch, leader, CanStartMatch);
            Footer(_invite, leader || (noTeam && InviteBrowseRequested != null),
                InviteBrowseRequested != null ? CanAct && _state.HasLoaded : CanInvite);
            Footer(_disband, leader, CanManage);
            Footer(_leave, hasTeam, CanLeave);
            Footer(_create, noTeam, CanCreate);
            Footer(_apply, noTeam, CanJoin);
            _startMatchLabel.text = _state?.MatchStarting == true ? UiText.Get(UiTextIds.UI_TEAM_0120)
                : _state?.MatchQueued == true ? UiText.Get(UiTextIds.UI_TEAM_0121) : UiText.Get(UiTextIds.UI_TEAM_0099);
        }

        private void UpdateVoiceBar()
        {
            if (_voiceBar == null) return;
            bool show = _voice != null && _voice.CanShowEntry;
            _voiceBar.gameObject.SetActive(show);
            if (!show) return;
            bool active = _voice.IsActive;
            bool connected = _voice.IsConnected;
            if (_voiceToggleLabel != null)
                _voiceToggleLabel.text = connected ? TeamVoiceStrings.LeaveVoice : active ? TeamVoiceStrings.Connecting : TeamVoiceStrings.JoinVoice;
            _voiceToggle.interactable = !active || connected;
            _voiceMic.interactable = active;
            _voiceSpeaker.interactable = active;
            if (_voiceMicLabel != null) _voiceMicLabel.text = _voice.IsMicMuted ? TeamVoiceStrings.MicMuted : TeamVoiceStrings.MicOn;
            if (_voiceSpeakerLabel != null) _voiceSpeakerLabel.text = _voice.IsSpeakerMuted ? TeamVoiceStrings.SpeakerMuted : TeamVoiceStrings.SpeakerOn;
        }

        private static void Footer(Button button, bool visible, bool enabled)
        {
            button.gameObject.SetActive(visible);
            button.interactable = visible && enabled;
        }

        private static void Pagination(Button previous, Button next, TMP_Text label, int page, int pages)
        {
            previous.interactable = page > 0;
            next.interactable = page + 1 < pages;
            previous.gameObject.SetActive(pages > 1);
            next.gameObject.SetActive(pages > 1);
            label.gameObject.SetActive(pages > 1);
            label.text = $"{page + 1} / {pages}";
        }

        private void RenderNoTeam()
        {
            var card=Row(_members,"NoTeamCard",0,0,851,516,"application_card");
            Label(card,UiText.Get(UiTextIds.UI_TEAM_0122),42,155,767,61,34,BodyInk,TextAlignmentOptions.Center,bold:true);
            Label(card,UiText.Get(UiTextIds.UI_TEAM_0123),60,243,731,120,26,
                BodyMuted,TextAlignmentOptions.Center,wrap:true);
        }

        private void RenderMembers(int capacity)
        {
            var data=_state?.Snapshot;bool manageRows=_state?.IsLeader==true;
            int start=MemberPageIndex*MaxMemberCards;
            int visible=Math.Min(MaxMemberCards,Math.Max(capacity,data?.Members.Count??0)-start);
            for(int i=0;i<visible;i++)
            {
                int slot=start+i;var role=data!=null&&slot<data.Members.Count?data.Members[slot]:null;
                bool self=role!=null&&role.PlayerId==data.LocalPlayerId;
                bool highlighted=role!=null&&_state.HighlightPlayerId!=0&&role.PlayerId==_state.HighlightPlayerId;
                float[] rowY={0,108,216,323,423}; float[] rowHeight={100,101,102,94,91};
                var row=ExactRow(_members,"TeamMemberSlot_"+slot,0,rowY[i],851,rowHeight[i],"member-row-"+i,
                    highlighted?QdaoUguiTheme.Html("#F6D9D2"):Color.white);
                if(role==null)
                {
                    ExactArt(row,i==4?"empty-row-4":"empty-row-3",0,0,851,rowHeight[i]);
                    Label(row,UiText.Get(UiTextIds.UI_TEAM_0045),175,8,430,44,29,Color.clear);
                    Label(row,UiText.Get(UiTextIds.UI_TEAM_0124),175,56,430,34,23,Color.clear);
                    continue;
                }
                float[] portraitX={41,42,41,44,44};float[] portraitY={0,0,-2,3,1};float[] portraitSize={105,103,104,88,88};
                Portrait(row,role,portraitX[i],portraitY[i],portraitSize[i]);
                string memberName = DisplayName(role);
                if (_voice != null && _voice.IsConnected && _voice.IsPlayerSpeaking(role.PlayerId))
                    memberName += TeamVoiceStrings.SpeakingTag;
                Label(row,memberName,173,9,236,49,40,bold:true).name="TeamName_"+role.PlayerId;
                Label(row,Level(role)+" · "+School(role),173,56,236,35,26,BodyInk).name="TeamLevel_"+role.PlayerId;
                bool leader=role.PlayerId==data.LeaderId;
                ExactArt(row,leader?"role-leader":"role-member",410,28,122,44);
                Label(row,leader?UiText.Get(UiTextIds.GAME_TOURNAMENT_0101):UiText.Get(UiTextIds.GAME_TEAM_0095),421,30,102,42,26,Color.clear,TextAlignmentOptions.Center);
                if(self)
                {
                    ExactArt(row,"self-state",545,29,88,42);
                    Label(row,UiText.Get(UiTextIds.UI_BATTLE_0363),555,31,74,40,23,Color.clear,TextAlignmentOptions.Center);
                }
                else if(manageRows)
                {
                    ulong id=role.PlayerId;
                    bool transferring=_state.PendingAction==TeamAction.Transfer&&_state.PendingTarget==id;
                    bool kicking=_state.PendingAction==TeamAction.Kick&&_state.PendingTarget==id;
                    var transfer=Control(row,transferring?UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0106):UiText.Get(UiTextIds.UI_GUILD_0254),542,32,76,40,()=>ConfirmTransfer(id),
                        enabled:CanManage&&role.IsOnline,size:transferring?16:21);transfer.name="Transfer_"+id;
                    var kick=Control(row,kicking?UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0106):UiText.Get(UiTextIds.UI_GUILD_0258),624,32,76,40,()=>ConfirmKick(id),
                        enabled:CanManage,size:kicking?16:21);kick.name="Kick_"+id;
                }
                bool hostedOffline=role.OnlineStatusKnown&&!role.IsOnline&&role.IsHosted;
                bool originalOnlineState=role.OnlineStatusKnown&&!hostedOffline&&(!role.IsOnline||!role.InBattle);
                Sprite hostedBadge=hostedOffline?Gameplay.GameplayUiArt.TryLoadAfkTeamArt("status_hosted_badge"):null;
                if(originalOnlineState)ExactArt(row,role.IsOnline?"status-online":"status-offline",702,29,138,46);
                else if(hostedBadge!=null)
                {
                    var badge=QdaoUguiFactory.CreateImage("HostedStatusBadge_"+role.PlayerId,row,702,29,138,46,hostedBadge);
                    badge.type=hostedBadge.border.sqrMagnitude>0f?Image.Type.Sliced:Image.Type.Simple;
                    badge.raycastTarget=false;
                }
                else if(role.OnlineStatusKnown)Art(row,role.IsOnline||hostedOffline?"status_online":"status_offline",710,38,23,23,true);
                string presenceText=!role.OnlineStatusKnown?UiText.Get(UiTextIds.UI_TEAM_0044)
                    :hostedOffline?UiText.Get(UiTextIds.UI_SKILLS_0121)
                    :role.IsOnline?(role.InBattle?UiText.Get(UiTextIds.UI_SPIRITSHOP_0022):UiText.Get(UiTextIds.UI_GUILD_0229)):UiText.Get(UiTextIds.UI_GUILD_0235);
                if(hostedBadge!=null)
                    Label(row,presenceText,702,29,138,46,24,Cream,TextAlignmentOptions.Center);
                else
                    Label(row,presenceText,
                        741,27,95,45,25,originalOnlineState?Color.clear:(role.IsOnline||hostedOffline?Jade:BodyMuted),TextAlignmentOptions.MidlineRight);
            }
        }

        private void RenderApplications()
        {
            var list=_state?.Snapshot?.Applications;
            if(list==null||list.Count==0)
            {
                bool member=_state!=null&&_state.HasTeam&&!_state.IsLeader;
                Row(_applications,"EmptyApplications",0,0,619,399,"application_card", new Color(1f, 1f, 1f, 0.45f));
                string title=member?UiText.Get(UiTextIds.UI_TEAM_0125):_state?.IsBusy==true?UiText.Get(UiTextIds.UI_TEAM_0126):UiText.Get(UiTextIds.UI_TEAM_0127);
                Label(_applications,title,25,120,569,62,33,BodyInk,TextAlignmentOptions.Center,bold:true);
                string detail=member?UiText.Format(UiTextIds.UI_TEAM_0128,_state.Snapshot.ApplicationCount):_state?.ServiceAvailable==true
                    ?UiText.Get(UiTextIds.UI_TEAM_0129):UiText.Get(UiTextIds.UI_TEAM_0130);
                Label(_applications,detail,52,206,515,93,25,BodyMuted,TextAlignmentOptions.Center,wrap:true);return;
            }
            int start=ApplicationPageIndex*RowsPerPage,count=Math.Min(RowsPerPage,list.Count-start);bool compact=count>2;
            for(int i=0;i<count;i++)
            {
                var role=list[start+i];if(role==null)continue;
                var row=compact?Row(_applications,"TeamRow_"+role.PlayerId,0,i*101,619,94,"application_card")
                    :ExactRow(_applications,"TeamRow_"+role.PlayerId,0,i*204,619,194,"application-card-"+i,Color.white);
                Portrait(row,role,compact?14:19,compact?9:8,compact?76:130);
                Label(row,DisplayName(role),compact?103:168,compact?5:21,compact?208:420,compact?41:50,
                    compact?27:42,bold:!compact).name="TeamName_"+role.PlayerId;
                Label(row,Level(role)+" · "+School(role),compact?103:168,compact?49:77,compact?208:420,compact?34:41,
                    compact?20:28,BodyInk).name="TeamDetails_"+role.PlayerId;
                bool pending=_state?.PendingPlayerId==role.PlayerId;float y=compact?25:121;
                var reject=Control(row,UiText.Get(UiTextIds.BATTLE_CHALLENGE_DECLINE),compact?326:131,y,compact?123:219,compact?50:60,
                    ()=>Decide(role.PlayerId,false),enabled:CanReject,size:compact?22:30);reject.name="Reject_"+role.PlayerId;
                var approve=Control(row,pending?UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0106):UiText.Get(UiTextIds.UI_GUILD_0268),compact?459:363,y,compact?138:224,compact?50:60,
                    ()=>Decide(role.PlayerId,true),primary:true,enabled:CanApprove,size:pending?23:compact?22:30);approve.name="Approve_"+role.PlayerId;
            }
        }

        private void RenderInvites()
        {
            var list = _state?.Invites;
            if (list == null || list.Count == 0)
            {
                Row(_applications, "EmptyInvites", 0, 0, 619, 399, "application_card", new Color(1f, 1f, 1f, 0.45f));
                Label(_applications, UiText.Get(UiTextIds.UI_TEAM_0131), 25, 120, 569, 62, 33, BodyInk, TextAlignmentOptions.Center, bold: true);
                Label(_applications, UiText.Get(UiTextIds.UI_TEAM_0132), 52, 206, 515, 93, 25,
                    BodyMuted, TextAlignmentOptions.Center, wrap: true);
                return;
            }
            int start = ApplicationPageIndex * RowsPerPage;
            int count = Math.Min(RowsPerPage, list.Count - start);
            bool compact = count > 2;
            for (int i = 0; i < count; i++)
            {
                var invite = list[start + i];
                if (invite == null) continue;
                ulong teamId = invite.TeamId;
                var inviter = invite.Inviter ?? new TeamRole { PlayerId = invite.LeaderId };
                var row = Row(_applications, "TeamInvite_" + teamId, 0, i * (compact ? 101 : 204), 619,
                    compact ? 94 : 194, "application_card");
                Portrait(row, inviter, compact ? 14 : 19, compact ? 9 : 8, compact ? 76 : 130);
                Label(row, UiText.Format(UiTextIds.UI_TEAM_0133,DisplayName(inviter)), compact ? 103 : 168, compact ? 5 : 21,
                    compact ? 208 : 420, 50, compact ? 27 : 33, bold: true).name = "TeamInviteName_" + teamId;
                Label(row, UiText.Format(UiTextIds.UI_TEAM_0134,teamId,invite.MemberCount), compact ? 103 : 168, compact ? 49 : 77,
                    compact ? 208 : 420, 41, compact ? 20 : 25, BodyMuted).name = "TeamInviteDetails_" + teamId;
                bool pending = _state.PendingAction == TeamAction.RespondInvite && _state.PendingTarget == teamId;
                float y = compact ? 25 : 122;
                var reject = Control(row, UiText.Get(UiTextIds.UI_TEAM_0135), compact ? 326 : 135, y, compact ? 123 : 214,
                    compact ? 50 : 57, () => RespondInvite(teamId, false), enabled: CanJoin, size: compact ? 22 : 30);
                reject.name = "RejectInvite_" + teamId;
                var accept = Control(row, pending ? UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0106) : UiText.Get(UiTextIds.UI_TEAM_0136), compact ? 459 : 365, y, compact ? 138 : 214,
                    compact ? 50 : 57, () => RespondInvite(teamId, true), primary: true,
                    enabled: CanJoin, size: pending ? 27 : compact ? 22 : 30);
                accept.name = "AcceptInvite_" + teamId;
            }
        }

        private void Decide(ulong playerId, bool approve)
        {
            if (approve ? !CanApprove : !CanReject) return;
            foreach (var role in _state.Snapshot.Applications)
                if (role != null && role.PlayerId == playerId) { DecisionRequested?.Invoke(playerId, approve); return; }
        }

        private void RespondInvite(ulong teamId, bool accept)
        {
            if (!CanJoin) return;
            foreach (var invite in _state.Invites)
                if (invite != null && invite.TeamId == teamId) { InviteResponseRequested?.Invoke(teamId, accept); return; }
        }

        private void PromptApply()
        {
            if (!CanJoin) return;
            TargetPrompt(UiText.Get(UiTextIds.UI_TEAM_0102), UiText.Get(UiTextIds.UI_TEAM_0137), UiText.Get(UiTextIds.UI_TEAM_0138),
                () => CanJoin, id => ApplyRequested?.Invoke(id), GetNearbyPlayers?.Invoke());
        }

        private void ShowTeamNumbers()
        {
            if (_state?.HasTeam != true) return;
            ulong teamId = _state.Snapshot.TeamId, leaderId = _state.Snapshot.LeaderId;
            if (leaderId == 0) return;
            string playerNumber = leaderId.ToString(CultureInfo.InvariantCulture);
            Confirm(UiText.Get(UiTextIds.UI_TEAM_0139), UiText.Format(UiTextIds.UI_TEAM_0140,teamId,playerNumber),
                () => _state?.Snapshot.TeamId == teamId && _state.Snapshot.LeaderId == leaderId,
                () => GUIUtility.systemCopyBuffer = playerNumber, UiText.Get(UiTextIds.UI_TEAM_0141));
        }

        private void PromptInvite()
        {
            if (InviteBrowseRequested != null)
            {
                if (CanAct && _state.HasLoaded) InviteBrowseRequested.Invoke();
                return;
            }
            if (!CanInvite) return;
            TargetPrompt(UiText.Get(UiTextIds.UI_SOCIAL_0082), UiText.Get(UiTextIds.UI_TEAM_0142), UiText.Get(UiTextIds.UI_GUILD_0367),
                () => CanInvite, id => InviteRequested?.Invoke(id));
        }

        private void ConfirmLeave() => RequestLeaveConfirmation();

        /// <summary>轻量HUD复用原有离队确认；确认意图只属于打开弹窗时的那一支队伍。</summary>
        public void RequestLeaveConfirmation(Func<bool> permission = null)
        {
            if (!CanLeave || permission?.Invoke() == false) return;
            ulong expectedTeamId = _state.Snapshot.TeamId;
            ulong expectedMembershipEpoch = _state.Snapshot.MembershipEpoch;
            Confirm(UiText.Get(UiTextIds.UI_TEAM_0101), _state.IsLeader ? UiText.Get(UiTextIds.UI_TEAM_0143) : UiText.Get(UiTextIds.UI_TEAM_0144),
                () => CanLeave && _state.Snapshot.TeamId == expectedTeamId &&
                    _state.Snapshot.MembershipEpoch == expectedMembershipEpoch && permission?.Invoke() != false,
                () => LeaveRequested?.Invoke());
        }

        private void ConfirmDisband()
        {
            if (!CanManage) return;
            Confirm(UiText.Get(UiTextIds.UI_TEAM_0100), UiText.Get(UiTextIds.UI_TEAM_0145),
                () => CanManage, () => DisbandRequested?.Invoke());
        }

        private static string DirectStartDescription => UiText.Get(UiTextIds.UI_TEAM_0146);

        private static string BackfillDescription(uint target) =>
            UiText.Format(UiTextIds.UI_TEAM_0147,target);

        /// <summary>目标人数按钮的文案:当前人数那一档是直接开战,更大的档是匹配补位;选中的带「√」。</summary>
        public static string StartTargetLabel(int size, int memberCount, bool selected) =>
            (selected ? "√" : "") + (size == memberCount ? UiText.Format(UiTextIds.UI_TEAM_0148,size) : UiText.Format(UiTextIds.UI_TEAM_0149,size));

        /// <summary>
        /// 开战确认框。队伍没满副本上限时多一排目标人数:当前人数 = 直接开战(StartMatchRequested),
        /// 更大 = 整队进人数档队列等补位(BackfillRequested)。默认选直接开战,与加这排按钮之前的行为一致。
        /// </summary>
        private void ConfirmStartMatch()
        {
            if (!CanStartMatch) return;
            int memberCount = _state.Snapshot.Members.Count;
            // 人数是这个确认框的前提(选项、说明、确认后的行为都按打开时的人数算):名单一变就不再允许,
            // Render 会把框关掉(与队长变更同一机制),确认时也会复核。
            bool StillAllowed() => CanStartMatch && _state.Snapshot.Members.Count == memberCount;
            Confirm(UiText.Get(UiTextIds.UI_TEAM_0150), DirectStartDescription, StillAllowed, () => StartMatchRequested?.Invoke());
        }

        private void ConfirmTransfer(ulong playerId)
        {
            var role = FindMember(playerId);
            if (!CanManage || role == null || !role.IsOnline || role.PlayerId == _state.Snapshot.LocalPlayerId) return;
            Confirm(UiText.Get(UiTextIds.UI_TEAM_0151), UiText.Format(UiTextIds.UI_TEAM_0152,DisplayName(role)),
                () => CanManage && FindMember(playerId)?.IsOnline == true, () => TransferRequested?.Invoke(playerId));
        }

        private void ConfirmKick(ulong playerId)
        {
            var role = FindMember(playerId);
            if (!CanManage || role == null || role.PlayerId == _state.Snapshot.LocalPlayerId) return;
            Confirm(UiText.Get(UiTextIds.UI_TEAM_0153), UiText.Format(UiTextIds.UI_TEAM_0154,DisplayName(role)),
                () => CanManage && FindMember(playerId) != null, () => KickRequested?.Invoke(playerId));
        }

        private TeamRole FindMember(ulong playerId)
        {
            var members = _state?.Snapshot?.Members;
            if (members == null || playerId == 0) return null;
            foreach (var role in members)
                if (role != null && role.PlayerId == playerId) return role;
            return null;
        }

        private RectTransform Modal(string title, string description, Func<bool> allowed)
        {
            CloseModal();
            _modalReturnFocus = EventSystem.current?.currentSelectedGameObject;
            _modalReturnName = _modalReturnFocus != null ? _modalReturnFocus.name : null;
            _modalReturnList = _modalReturnFocus == null ? null
                : _modalReturnFocus.transform.IsChildOf(_members) ? _members
                : _modalReturnFocus.transform.IsChildOf(_applications) ? _applications : null;
            _modalAllowed = allowed;
            _modalLeader = _state?.IsLeader == true;
            // Dialogs hang off the window root, so Render never destroys them or their typed text.
            _modal = QdaoUguiFactory.CreateStretch("TeamModal", _root, Vector4.zero);
            var dim = _modal.gameObject.AddComponent<Image>();
            dim.color = new Color(.03f, .10f, .08f, .74f);
            dim.raycastTarget = true;
            var frame = QdaoUguiFactory.CreateCenteredRect("TeamModalFrame", _modal, 1100, 560);
            var modalShell = Art(frame, "team_skin", 0, 0, 1100, 560);
            modalShell.raycastTarget = true;
            Attribute.CharacterAttributeVisuals.DecorateTeamWindow(modalShell.rectTransform, 1100f, 560f);
            var modalPlaqueSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque");
            if (modalPlaqueSp != null)
            {
                QdaoUguiFactory.CreateImage("TeamModalPlaque", frame, (1100f - 540f) * 0.5f, -52f, 540f, 100f, modalPlaqueSp, false).preserveAspect = true;
                var mTitle = Label(frame, title, (1100f - 420f) * 0.5f, -20f, 420f, 52f, 34f, Cream, TextAlignmentOptions.Center, bold: true);
                mTitle.name = "TeamModalTitle";
                QdaoUguiTheme.ApplyTypography(mTitle, QdaoUiTypographyRole.Title);
            }
            else
            {
                Label(frame, title, 66, 44, 968, 72, 42, bold: true).name = "TeamModalTitle";
            }
            Label(frame, description, 66, 116, 968, 122, 29, BodyMuted, wrap: true).name = "TeamModalDescription";
            return frame;
        }

        /// <summary>The permission is re-checked on confirm; the state may have changed while the dialog was open.</summary>
        private void Confirm(string title, string description, Func<bool> allowed, Action action, string confirmLabel = null)
        {
            var frame = Modal(title, description, allowed);
            _modalHint = Label(frame, "", 66, 356, 968, 44, 25, ErrorInk);
            _modalHint.name = "TeamModalError";
            var cancel = Control(frame, UiText.Get(UiTextIds.COMMON_CANCEL), 66, 440, 300, 82, CloseModal);
            cancel.name = "TeamModalCancel";
            var confirm = Control(frame, string.IsNullOrEmpty(confirmLabel) ? UiText.Get(UiTextIds.COMMON_CONFIRM) : confirmLabel, 692, 440, 340, 82, () => SubmitModal(action), primary: true);
            confirm.name = "TeamModalConfirm";
            EventSystem.current?.SetSelectedGameObject(cancel.gameObject);
        }

        /// <summary>
        /// Emits only when still permitted. A request in flight (a silent refresh counts) keeps the dialog
        /// open with a hint instead of dropping the action; a lost permission closes it without emitting.
        /// </summary>
        private void SubmitModal(Action action)
        {
            if (_modalAllowed?.Invoke() == true)
            {
                CloseModal();
                action();
                return;
            }
            if (_state != null && _state.IsBusy && ModalPermitted())
            {
                if (_modalHint != null) _modalHint.text = BusyHint;
                return;
            }
            CloseModal();
        }

        /// <summary>The open dialog's permission with any in-flight request ignored.</summary>
        private bool ModalPermitted()
        {
            if (_modalAllowed == null) return false;
            _ignoreBusy = true;
            try { return _modalAllowed(); }
            finally { _ignoreBusy = false; }
        }

        private void TargetPrompt(string title, string description, string confirmLabel, Func<bool> allowed,
            Action<ulong> submit, IReadOnlyList<TeamRole> nearby = null)
        {
            var frame = Modal(title, description, allowed);
            Solid(frame, "TeamTargetInputBorder", 149, 269, 802, 78, Border);
            Solid(frame, "TeamTargetInputPaper", 150, 270, 800, 76, QdaoUguiTheme.Html("#FFF8E9"));
            var input = QdaoUguiFactory.CreateInputField("TeamTargetInput", frame, 150, 270, 800, 76, UiText.Get(UiTextIds.UI_TEAM_0155), 20);
            input.contentType = TMP_InputField.ContentType.IntegerNumber;
            input.textComponent.fontSize = 30;
            input.textComponent.richText = false;
            input.textComponent.color = BodyInk;
            input.textComponent.alignment = TextAlignmentOptions.MidlineLeft;
            QdaoUguiTheme.ApplyTypographyAuto(input.textComponent);
            if (input.placeholder is TMP_Text hint)
            {
                hint.fontSize = 27;
                hint.color = BodyMuted;
                hint.richText = false;
                QdaoUguiTheme.ApplyTypographyAuto(hint);
            }
            var error = Label(frame, "", 150, 356, 800, 44, 25, ErrorInk);
            error.name = "TeamModalError";
            _modalHint = error;
            if (nearby != null && nearby.Count > 0)
                AddNearbyTargets(frame, nearby, id => { input.text = id.ToString(CultureInfo.InvariantCulture); error.text = ""; });
            var cancel = Control(frame, UiText.Get(UiTextIds.COMMON_CANCEL), 66, 440, 300, 82, CloseModal);
            cancel.name = "TeamModalCancel";
            var confirm = Control(frame, confirmLabel, 692, 440, 340, 82, () =>
            {
                if (!ulong.TryParse(input.text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) || id == 0)
                {
                    error.text = UiText.Get(UiTextIds.UI_TEAM_0093);
                    return;
                }
                if (_state != null && id == _state.Snapshot.LocalPlayerId)
                {
                    error.text = UiText.Get(UiTextIds.UI_TEAM_0156);
                    return;
                }
                SubmitModal(() => submit(id));
            }, primary: true);
            confirm.name = "TeamModalConfirm";
            EventSystem.current?.SetSelectedGameObject(input.gameObject);
        }

        private static void AddNearbyTargets(RectTransform frame, IReadOnlyList<TeamRole> targets, Action<ulong> select)
        {
            const int perPage = 3;
            int page = 0;
            var names = QdaoUguiFactory.CreateRect("NearbyApplyCandidates", frame, 150, 209, 800, 54);
            Button previous = null, next = null;
            void ShowPage(int index)
            {
                page = index;
                Clear(names);
                previous.interactable = page > 0;
                next.interactable = (page + 1) * perPage < targets.Count;
                for (int slot = 0; slot < perPage && page * perPage + slot < targets.Count; ++slot)
                {
                    var target = targets[page * perPage + slot];
                    var button = Control(names, DisplayName(target), 65 + 225 * slot, 0, 220, 54,
                        () => select(target.PlayerId), size: 23);
                    button.name = "ApplyCandidate_" + target.PlayerId;
                }
            }
            previous = Control(frame, "‹", 150, 209, 55, 54, () => { if (page > 0) ShowPage(page - 1); });
            next = Control(frame, "›", 895, 209, 55, 54, () => { if ((page + 1) * perPage < targets.Count) ShowPage(page + 1); });
            previous.name = "PreviousNearbyApplyCandidates";
            next.name = "NextNearbyApplyCandidates";
            ShowPage(0);
        }

        private void CloseModal()
        {
            if (_modal == null) return;
            _modal.gameObject.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(_modal.gameObject);
            else UnityEngine.Object.DestroyImmediate(_modal.gameObject);
            _modal = null;
            _modalAllowed = null;
            _modalHint = null;
            // A row opener is destroyed by any Render while the dialog is open: fall back to the button of
            // the same name in its list, then the list's first usable one, then refresh / close (as Render).
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(Usable(_modalReturnFocus) ? _modalReturnFocus
                    : FocusInList(_modalReturnList, _modalReturnName));
            _modalReturnFocus = null;
            _modalReturnName = null;
            _modalReturnList = null;
        }

        private static void Portrait(UnityEngine.Transform parent, TeamRole role, float x, float y, float size)
        {
            string id = role.CharacterId;
            // This marker is issued only by the explicit offline capture fixture, never inferred from a player id.
            if(!string.IsNullOrEmpty(id)&&id.StartsWith(TeamUiArt.PreviewPortraitPrefix,StringComparison.Ordinal))
            {
                string key="preview_portrait_"+id.Substring(TeamUiArt.PreviewPortraitPrefix.Length);
                var sample=Art(parent,key,x,y,size,size,true);sample.name="TeamPortrait_"+role.PlayerId;return;
            }
            if (string.IsNullOrEmpty(id))
            {
                uint cls = role.ClassId;
                if (cls < 1 || cls > 4)
                {
                    string sc = School(role);
                    if (sc == UiText.Get(UiTextIds.GAME_BATTLE_0131)) cls = 1;
                    else if (sc == UiText.Get(UiTextIds.GAME_BATTLE_0132)) cls = 2;
                    else if (sc == UiText.Get(UiTextIds.GAME_BATTLE_0133)) cls = 3;
                    else if (sc == UiText.Get(UiTextIds.GAME_BATTLE_0134)) cls = 4;
                }
                uint gender = role.Gender == 2 ? 2u : 1u;
                id = cls >= 1 && cls <= 4 ? QdaoCharacterCatalog.ResolveRole(cls, gender) : QdaoCharacterCatalog.DefaultId;
            }
            var sprite = QdaoCharacterCatalog.LoadPortrait(id);
            var mask = QdaoUguiFactory.CreateImage("PortraitMask", parent, x, y, size, size,
                QdaoUguiTheme.RequireSprite(QdaoUguiTheme.StatusDotSpritePath));
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var portrait = QdaoUguiFactory.CreateImage("TeamPortrait_" + role.PlayerId, mask.transform,
                -size * .5f, -size * .07f, size * 2, size * 2, sprite);
            portrait.preserveAspect = true;
            portrait.gameObject.SetActive(sprite != null);
            Art(parent, "portrait_frame", x, y, size, size);
            if (sprite == null) Label(parent, UiText.Get(UiTextIds.UI_TEAM_0044), x + 3, y + size * .3f, size - 6, size * .4f,
                20, BodyMuted, TextAlignmentOptions.Center);
        }

        private static RectTransform Row(UnityEngine.Transform parent, string name, float x, float y, float w, float h,
            string key, Color? tint = null)
        {
            var row = QdaoUguiFactory.CreateRect(name, parent, x, y, w, h);
            var paper = Art(row, key, 0, 0, w, h);
            paper.color = tint ?? Color.white;
            return row;
        }

        private static void Solid(UnityEngine.Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var image = QdaoUguiFactory.CreateImage(name, parent, x, y, w, h, null);
            image.color = color;
        }

        private static TMP_FontAsset BodyFont()
        {
            // The approved artwork uses a Chinese calligraphic serif; match it in native labels.
            return _bodyFont!=null?_bodyFont:(_bodyFont=QdaoUguiTheme.ResolveFont());
        }

        private static TextMeshProUGUI Label(UnityEngine.Transform parent, string value, float x, float y, float w, float h,
            float size, Color? color = null, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft,
            bool bold = false, bool wrap = false)
        {
            // Noto CJK line metrics exceed the old KaiTi boxes; Ellipsis otherwise hides a whole line.
            h = Mathf.Max(h, size * 1.18f);
            var label = Text(parent, value, x, y, w, h, size, color ?? BodyInk, alignment: alignment);
            QdaoUguiTheme.ApplyTypography(label, bold ? QdaoUiTypographyRole.Heading : QdaoUiTypographyRole.Body);
            label.fontStyle = FontStyles.Normal;
            label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            return label;
        }

        private static Button Control(UnityEngine.Transform parent, string value, float x, float y, float w, float h,
            Action click, bool primary = false, bool enabled = true, string key = null, float size = 30)
        {
            var button = Button(parent, value, x, y, w, h, click, primary, enabled, key, size);
            var caption = button.GetComponentInChildren<TMP_Text>(true);
            QdaoUguiTheme.ApplyTypography(caption, primary ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            return button;
        }

        private static RectTransform ExactRow(UnityEngine.Transform parent,string name,float x,float y,float w,float h,string key,Color tint)
        {
            var row=QdaoUguiFactory.CreateRect(name,parent,x,y,w,h);
            ExactArt(row,key,0,0,w,h).color=tint;return row;
        }

        private static Image ExactArt(UnityEngine.Transform parent, string key, float x, float y, float w, float h)
        {
            string teamKey = key switch
            {
                _ when key.StartsWith("member-row-", StringComparison.Ordinal) => "win_card_9slice",
                _ when key.StartsWith("application-card-", StringComparison.Ordinal) => "win_card_9slice",
                "summary-fallback" => "win_card_9slice",
                "application-title-empty" => "win_section_header",
                _ => null
            };
            Sprite sp = teamKey != null
                ? QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/" + teamKey)
                : null;
            sp ??= QdaoUguiTheme.RequireSprite("UI/Ugui/TeamExact20261017/" + key);
            var image = QdaoUguiFactory.CreateImage("Exact_" + key, parent, x, y, w, h, sp);
            image.type = sp != null && sp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            image.pixelsPerUnitMultiplier = 1f;
            image.raycastTarget = false;
            return image;
        }

        private static string DisplayName(TeamRole role) => TeamViewMapper.DisplayName(role);
        private static string Level(TeamRole role) => role.Level > 0 ? UiText.Format(UiTextIds.UI_TEAM_0157,role.Level) : UiText.Get(UiTextIds.UI_TEAM_0158);
        private static string School(TeamRole role) => !string.IsNullOrWhiteSpace(role.SchoolName) ? role.SchoolName
            : role.ClassId switch { 1 => UiText.Get(UiTextIds.GAME_BATTLE_0131), 2 => UiText.Get(UiTextIds.GAME_BATTLE_0132), 3 => UiText.Get(UiTextIds.GAME_BATTLE_0133), 4 => UiText.Get(UiTextIds.GAME_BATTLE_0134), _ => UiText.Get(UiTextIds.UI_TEAM_0159) };
    }
}
