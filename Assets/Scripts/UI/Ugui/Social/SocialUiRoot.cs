using System;
using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.PlayerFeatures;
using MmorpgClient.Game.Social;
using MmorpgClient.Game.Sync;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using MmorpgClient.Localization;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
namespace MmorpgClient.UI.Ugui.Social
{
    /// <summary>Production city entry. Never loads previews or creates local players/messages.</summary>
    public sealed class SocialUiRoot:MonoBehaviour
    {
        public static SocialUiRoot Instance{get;private set;}
        public const float EntryX=68,EntryY=912;
        public SocialState State{get;private set;}
        public SocialWindow Window{get;private set;}
        public SocialClient Client{get;private set;}
        public FriendClient Friends{get;private set;}
        public FriendWindow FriendWindow{get;private set;}
        public event Action Opened;
        private TMP_Text _entryText;
        private GameClient _game;private ulong _player;private object _connection;private RectTransform _hud;private RectTransform _friendWindowDesign;private bool _available;private int _shownRequests;
        private bool HasView => State != null && Window?.Root != null && FriendWindow?.Root != null && _hud != null;
        // 落地恢复的好友申请接线(LandingSyncBindings.BindFriendRequests):随 Friends 一起建、在它销毁之前解除;
        // Toggle / HidePanel / OnDisable / 会话复位都不碰它(FriendClient.Reset 不清钩子)。
        private IDisposable _friendSync;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] private static void AutoSpawn()
        {if(Instance!=null)return;var go=new GameObject("[SocialUi]");DontDestroyOnLoad(go);go.AddComponent<SocialUiRoot>();}
        private void Awake()
        {
            if(Instance!=null&&Instance!=this){Destroy(gameObject);return;}Instance=this;CityPanelRegistry.Register(this,HidePanel);State=new SocialState();
            var go=new GameObject("SocialCanvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));go.transform.SetParent(transform,false);
            var canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=190;
            var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(2560,1080);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            var design=QdaoUguiFactory.CreateCenteredRect("DesignRoot",go.transform,2560,1080);Viewport.UiViewportHost.Attach(go,design,Viewport.UiViewportLayoutKind.PortraitFitWrapper);_hud=QdaoUguiFactory.CreateStretch("HudRoot",design,Vector4.zero);QdaoUguiFactory.ConfigureHudCanvas(_hud);
            var entry=GameplayUiArt.Button(_hud,UiText.Get(UiTextIds.UI_SOCIAL_0012),EntryX,EntryY,BattleUiStyle.HudEntryWidth,BattleUiStyle.HudEntryHeight,Toggle,true,fontSize:32);entry.name="SocialEntry";
            _entryText=entry.GetComponentInChildren<TMP_Text>();
            WorldHudNavigation.Register(WorldHudEntry.Social,(RectTransform)entry.transform,entry,_entryText);
            var windowCanvas=QdaoMaster1to1.CreateWindowCanvas(transform,"SocialWindowCanvas",190);
            Window=new SocialWindow(windowCanvas.transform,State);Window.RefreshRequested+=channel=>{if(_available)Client?.Refresh(channel);};Window.SendRequested+=(channel,text)=>{if(_available)Client?.Send(channel,text);};Window.ReportRequested+=(channel,msg,reason,detail)=>{if(_available&&msg!=null)Client?.Report(channel,msg.Sender,msg.TimeMs,reason,detail);};_hud.gameObject.SetActive(false);
            Window.TeamInviteRequested += id => { if (_available) Team.TeamUiRoot.Instance?.OpenInviteForPlayer(id); };
            Window.FriendsRequested += OpenFriends;
            QdaoMaster1to1.CreateDualWindowCanvas(transform, "FriendWindowCanvas", 191, out _friendWindowDesign,
                snapshot => FriendWindow?.ApplyViewportLayout(snapshot));
            BuildFriendWindow();
        }
        /// <summary>好友窗的标题和固定按钮只在构造时取文案，换语种时整个重建。</summary>
        private void BuildFriendWindow()
        {
            FriendWindow?.Dispose();
            if(FriendWindow?.Root!=null){if(Application.isPlaying)Destroy(FriendWindow.Root.gameObject);else DestroyImmediate(FriendWindow.Root.gameObject);}
            FriendWindow=new FriendWindow(_friendWindowDesign != null ? _friendWindowDesign : Window.Root.parent);
            FriendWindow.Bind(Friends);
            FriendWindow.ApplyViewportLayout(Viewport.ViewportProfileService.Current);
        }
        private void Update()
        {
            if(!HasView){DisposeClients();return;}
            var game=AppBootstrap.Instance?.GameClient;bool ready=game!=null&&game.InGame&&game.IsGateReady;ulong player=ready?game.PlayerId:0;object connection=game?.GateConnectionIdentity;
            bool differentGame=!ReferenceEquals(_game,game),differentSession=_player!=player||!ReferenceEquals(_connection,connection);
            if(differentGame)
            {
                DisposeClients();_game=game;
                if(game!=null)
                {
                    Client=new SocialClient(new GameClientBattleTransport(game),State,()=>game.GateConnectionIdentity);
                    Friends=new FriendClient(new GameClientBattleTransport(game),()=>game.GateConnectionIdentity,
                        ()=>game.InGame&&game.IsGateReady);
                    if(game.LandingSync!=null)_friendSync=LandingSyncBindings.BindFriendRequests(game.LandingSync,Friends);
                }
                FriendWindow.Bind(Friends);
            }
            // Commit all observed identity fields together. Never reset one field inside the comparison of another.
            if(differentGame||differentSession){Client?.ObserveConnection();Client?.Reset();Friends?.ObserveConnection();Friends?.Reset();Window.ResetSession();FriendWindow.ResetSession();_player=player;_connection=connection;}
            Friends?.ObserveConnection();ShowRequestCount();
            Client?.ObserveConnection();_available=ready&&!(BattleUiRoot.Instance?.IsBattleLayerVisible??false);_hud.gameObject.SetActive(_available);
            if(!_available){HidePanel();return;}Window.Tick(Time.unscaledTime);
            if(!Window.IsVisible&&!FriendWindow.IsVisible&&GameplayInputGate.IsKeyboardBlocked)return;
#if ENABLE_INPUT_SYSTEM
            var keys=Keyboard.current;if(keys==null)return;
            if(keys.escapeKey.wasPressedThisFrame){if(FriendWindow.IsVisible)FriendWindow.Hide();else Window.Back();}else if(!IsTyping()&&keys.cKey.wasPressedThisFrame)Toggle();
#elif ENABLE_LEGACY_INPUT_MANAGER
            if(Input.GetKeyDown(KeyCode.Escape)){if(FriendWindow.IsVisible)FriendWindow.Hide();else Window.Back();}else if(!IsTyping()&&Input.GetKeyDown(KeyCode.C))Toggle();
#endif
        }
        public void Toggle()
        {
            if(!HasView)return;
            if(Window.IsVisible||FriendWindow.IsVisible){HidePanel();return;}
            if(!_available)return;
            OpenPanel(State.Page);
        }
        public void OpenWorldChat()
        {
            if(!HasView||!_available)return;
            OpenPanel(SocialPage.World);
        }
        /// <summary>从装备卡进入世界聊天，只填写草稿，发送仍须玩家确认。</summary>
        public bool TryComposeEquipment(BagItemInfo item)
        {
            if(!HasView)return false;
            var game=AppBootstrap.Instance?.GameClient;
            // 按当前连接再核对一次，防止点击发生在 Update 观察到换号或断线之前。
            if(!_available||Window==null||Client==null||State==null||game==null||!game.InGame||!game.IsGateReady
                ||game.PlayerId==0||!ReferenceEquals(_game,game)||_player!=game.PlayerId
                ||!ReferenceEquals(_connection,game.GateConnectionIdentity)||State.PlayerId!=game.PlayerId
                ||(BattleUiRoot.Instance?.IsBattleLayerVisible??false))
            {State?.Notify(UiText.Get(UiTextIds.UI_SOCIAL_0013));return false;}
            if(State.IsPreview||!State.CanSend(SocialChannel.World)||Client.RequiresReconnect)
            {State.Notify(State.RequiresReconnect?SocialClient.RecoveryMessage:UiText.Get(UiTextIds.UI_SOCIAL_0014));return false;}
            if(!EquipShareText.TryCreateDraft(item,State.Draft(SocialChannel.World),out var draft))
            {State.Notify(string.IsNullOrEmpty(State.Draft(SocialChannel.World))?UiText.Get(UiTextIds.UI_SOCIAL_0015):UiText.Get(UiTextIds.UI_SOCIAL_0016));return false;}

            State.SetDraft(SocialChannel.World,draft);
            State.SelectChannel(SocialChannel.World);
            // 此入口不刷新历史、不发消息；玩家可先编辑，再主动点击发送。
            OpenPanel(SocialPage.World,false);
            State.Notify(UiText.Get(UiTextIds.UI_SOCIAL_0017));
            Window.FocusComposer();
            return true;
        }
        /// <summary>五行试炼志 V3：将约战帖标签填入世界频道草稿，发送仍须玩家确认。</summary>
        public bool TryComposeTrialChallengeCard(string draft)
        {
            if(!HasView||string.IsNullOrWhiteSpace(draft))return false;
            var game=AppBootstrap.Instance?.GameClient;
            bool battleVisible=BattleUiRoot.Instance?.IsBattleLayerVisible??false;
            // 同帧刚关闭战斗结算时 Update 尚未跑过，按实时会话与战斗层状态校准 _available。
            if(!_available&&!battleVisible&&game!=null&&game.InGame&&game.IsGateReady
                &&ReferenceEquals(_game,game)&&_player==game.PlayerId
                &&ReferenceEquals(_connection,game.GateConnectionIdentity))
            {
                _available=true;
                _hud.gameObject.SetActive(true);
            }
            if(!_available||Window==null||Client==null||State==null||game==null||!game.InGame||!game.IsGateReady
                ||game.PlayerId==0||!ReferenceEquals(_game,game)||_player!=game.PlayerId
                ||!ReferenceEquals(_connection,game.GateConnectionIdentity)||State.PlayerId!=game.PlayerId
                ||battleVisible)
            {State?.Notify(UiText.Get(UiTextIds.UI_SOCIAL_0018));return false;}
            if(State.IsPreview||!State.CanSend(SocialChannel.World)||Client.RequiresReconnect)
            {State.Notify(State.RequiresReconnect?SocialClient.RecoveryMessage:UiText.Get(UiTextIds.UI_SOCIAL_0014));return false;}

            State.SetDraft(SocialChannel.World,draft);
            State.SelectChannel(SocialChannel.World);
            OpenPanel(SocialPage.World,false);
            State.Notify(UiText.Get(UiTextIds.UI_SOCIAL_0019));
            Window.FocusComposer();
            return true;
        }
        /// <summary>万象残局坊 V1：将 #PUZ:&lt;id&gt;# 残局卡片草稿填入世界频道，发送仍须玩家确认。</summary>
        public bool TryComposeTacticalPuzzleCard(string draft)
        {
            if(!HasView||string.IsNullOrWhiteSpace(draft))return false;
            var game=AppBootstrap.Instance?.GameClient;
            bool battleVisible=BattleUiRoot.Instance?.IsBattleLayerVisible??false;
            if(!_available&&!battleVisible&&game!=null&&game.InGame&&game.IsGateReady
                &&ReferenceEquals(_game,game)&&_player==game.PlayerId
                &&ReferenceEquals(_connection,game.GateConnectionIdentity))
            {
                _available=true;
                _hud.gameObject.SetActive(true);
            }
            if(!_available||Window==null||Client==null||State==null||game==null||!game.InGame||!game.IsGateReady
                ||game.PlayerId==0||!ReferenceEquals(_game,game)||_player!=game.PlayerId
                ||!ReferenceEquals(_connection,game.GateConnectionIdentity)||State.PlayerId!=game.PlayerId
                ||battleVisible)
            {State?.Notify(UiText.Get(UiTextIds.UI_SOCIAL_0020));return false;}
            if(State.IsPreview||!State.CanSend(SocialChannel.World)||Client.RequiresReconnect)
            {State.Notify(State.RequiresReconnect?SocialClient.RecoveryMessage:UiText.Get(UiTextIds.UI_SOCIAL_0014));return false;}

            State.SetDraft(SocialChannel.World,draft);
            State.SelectChannel(SocialChannel.World);
            OpenPanel(SocialPage.World,false);
            State.Notify(UiText.Get(UiTextIds.UI_SOCIAL_0021));
            Window.FocusComposer();
            return true;
        }
        private void OpenPanel(SocialPage page,bool refreshHistory=true)
        {
            if(!HasView||!_available)return;
            CityPanelRegistry.HideOthers(this);
            FriendWindow.Hide();
            Window.Show(page,refreshHistory);Opened?.Invoke();
        }
        /// <summary>有没处理的申请时直接翻到申请页，否则看好友。</summary>
        private void OpenFriends()
        {
            if(!HasView||!_available||Friends==null)return;
            CityPanelRegistry.HideOthers(this);
            Window.Hide();FriendWindow.Show(Friends.RequestNotice>0?FriendLists.Requests:FriendLists.Friends);Opened?.Invoke();
        }
        /// <summary>仙友会入口和窗口里的好友按钮带上待处理申请数；主界面社交分类的红点认的就是入口名后面的「·」。</summary>
        private void ShowRequestCount()
        {
            int count=Friends?.RequestNotice??0;if(_shownRequests==count)return;
            _shownRequests=count;Window.ShowFriendRequestCount(count);
            _entryText.text=FriendWindow.RequestsLabel(UiText.Get(UiTextIds.UI_SOCIAL_0012),count);
        }
        public void HidePanel(){if(Window?.Root!=null)Window.Hide();if(FriendWindow?.Root!=null)FriendWindow.Hide();}
        public static bool IsTyping()=>CityPanelRegistry.IsTyping();
        private void DisposeClients()
        {
            _available=false;_game=null;_player=0;_connection=null;
            _friendSync?.Dispose();_friendSync=null;
            Client?.Dispose();Client=null;Friends?.Dispose();Friends=null;
        }
        private void OnEnable(){UiText.LanguageChanged+=HandleLanguageChanged;}
        private void OnDisable(){UiText.LanguageChanged-=HandleLanguageChanged;_available=false;HidePanel();if(!HasView)DisposeClients();}
        private void HandleLanguageChanged(string _)
        {
            if(this==null)return;
            if(_entryText!=null)_entryText.text=FriendWindow.RequestsLabel(UiText.Get(UiTextIds.UI_SOCIAL_0012),_shownRequests);
            State?.RefreshLocalizedMessages();
            if(HasView)BuildFriendWindow();
        }
        private void OnDestroy(){CityPanelRegistry.Unregister(this);DisposeClients();FriendWindow?.Dispose();FriendWindow=null;Window?.Dispose();Window=null;if(Instance==this)Instance=null;}
    }
}
