using System;
using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Share;
using MmorpgClient.Game.Social;
using MmorpgClient.Game.TrialJournal;
using MmorpgClient.UI.Share;
using MmorpgClient.UI.Ugui.Jianghu;
using MmorpgClient.UI.Ugui.TrialJournal;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Social.SocialUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Social
{
    /// <summary>Painted Sprite skin and native TMP text. Sample mutation is gated by State.IsPreview.</summary>
    public sealed partial class SocialWindow : IDisposable
    {
        public SocialState State { get; }
        public RectTransform Root => _root;
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public bool HasModal => _modal != null;
        public event Action<SocialChannel> RefreshRequested;
        public event Action<SocialChannel,string> SendRequested;
        public event Action<SocialChannel,SocialMessage,uint,string> ReportRequested;
        public event Action<ulong> TeamInviteRequested;
        public event Action FriendsRequested;
        public event Action Closed;
        private readonly RectTransform _root,_frame,_body;
        private readonly CanvasGroup _frameControls;
        private readonly TMP_Text _title,_status;
        private readonly Dictionary<SocialPage,Button> _tabs=new();
        private readonly List<KeyValuePair<TMP_Text,SocialRumor>> _countdowns=new();
        private RectTransform _modal;
        private ScrollRect _chatScroll;
        private TMP_InputField _composer;
        private Button _send;
        private TMP_Text _counter,_latestLabel,_channelClock;
        private GameObject _returnFocus,_modalReturnFocus;
        private bool _forceBottom=true,_rendering,_deferred;
        private string _groupSearch="";
        private long _lastSecond=-1;
        public SocialWindow(UnityEngine.Transform parent,SocialState state)
        {
            State=state??throw new ArgumentNullException(nameof(state));
            _root=QdaoUguiFactory.CreateStretch("SocialWindow",parent,Vector4.zero);_root.gameObject.SetActive(false);
            var shade=_root.gameObject.AddComponent<Image>();shade.color=new Color(.025f,.11f,.08f,.69f);shade.raycastTarget=true;_root.gameObject.AddComponent<GameplayInputBlocker>();
            _frame=QdaoUguiFactory.CreateCenteredRect("SocialFrame",_root,2300,930);_frameControls=_frame.gameObject.AddComponent<CanvasGroup>();
            Tweening.UiInteractiveFeedback.AttachPopupReveal(_frame);
            Art(_frame,"window_frame",0,0,2300,930);Art(_frame,"title_plate",804,-63,692,123);Art(_frame,"lantern",49,-35,55,96,true);Art(_frame,"close_tassel",2215,71,34,94,true);
            _title=Text(_frame,UiText.Get(UiTextIds.UI_SOCIAL_0022),874,-39,552,83,54,Cream,heading:true,align:TextAlignmentOptions.Center,name:"SocialTitle");
            Text(_frame,UiText.Get(UiTextIds.UI_SOCIAL_0023),130,16,430,48,28,Muted,heading:true);Text(_frame,UiText.Get(UiTextIds.UI_SOCIAL_0024),1660,18,478,43,26,Muted,heading:true,align:TextAlignmentOptions.MidlineRight);
            Button(_frame,"SocialClose","",2193,5,76,76,Hide,key:"close_button");
            int index=0;foreach(SocialPage page in Enum.GetValues(typeof(SocialPage))){var captured=page;_tabs[page]=Button(_frame,"SocialTab_"+page,PageName(page),84+index*181,91,169,65,()=>Show(captured),size:31);index++;}
            Text(_frame,State.IsPreview?UiText.Get(UiTextIds.UI_SOCIAL_0026):UiText.Get(UiTextIds.UI_SOCIAL_0027),1640,102,494,44,25,Muted,align:TextAlignmentOptions.MidlineRight);
            Line(_frame,84,164,2132);_body=QdaoUguiFactory.CreateRect("SocialBody",_frame,84,185,2132,653);Line(_frame,84,855,2132);
            Art(_frame,"notice_icon",90,871,27,27,true);_status=Text(_frame,"",128,864,2010,48,23,Muted,name:"SocialStatus");
            State.Changed+=Changed;
        }
        private static string PageName(SocialPage p)=>p==SocialPage.Groups?UiText.Get(UiTextIds.UI_SOCIAL_0028):p==SocialPage.World?UiText.Get(UiTextIds.GAME_SOCIAL_0051):UiText.Get(UiTextIds.UI_SOCIAL_0029);
        public void Show(SocialPage page=SocialPage.Groups,bool refreshHistory=true)
        {
            var es=EventSystem.current;
            bool opening=!IsVisible;if(opening)_returnFocus=es!=null?es.currentSelectedGameObject:null;
            CloseModal(false);_forceBottom=true;_root.gameObject.SetActive(true);State.SelectPage(page);
            if(opening&&es!=null)es.SetSelectedGameObject(ActivePageTab(page).gameObject);
            if(refreshHistory&&!State.IsPreview&&page==SocialPage.World&&State.Supports(State.Channel))RefreshRequested?.Invoke(State.Channel);
        }
        /// <summary>聚焦已打开的聊天草稿，光标放到文末，不触发发送。</summary>
        public bool FocusComposer()
        {
            if(!IsVisible||State.Page!=SocialPage.World||_composer==null||!_composer.interactable)return false;
            var es=EventSystem.current;if(es!=null)es.SetSelectedGameObject(_composer.gameObject);
            _composer.ActivateInputField();
            _composer.MoveTextEnd(false);
            return true;
        }
        public void Hide()
        {
            if(_root==null)return;
            bool wasVisible=IsVisible;CloseModal(false);_root.gameObject.SetActive(false);
            if(wasVisible){var es=EventSystem.current;if(es!=null)es.SetSelectedGameObject(_returnFocus!=null&&_returnFocus.activeInHierarchy?_returnFocus:null);Closed?.Invoke();}_returnFocus=null;
        }
        public void Back(){if(HasModal)CloseModal();else Hide();}
        public void ResetSession(){Hide();DisposeFidelityVirtualLists();_messageHeightCache.Clear();Clear(_body);if(_fidelityContent!=null)Clear(_fidelityContent);_composer=null;_chatScroll=null;_countdowns.Clear();_groupSearch="";_hasRenderedFidelityPage=false;}
        public void Tick(float now=0)
        {
            if(!IsVisible)return;long second=State.NowMs/1000;if(second==_lastSecond)return;_lastSecond=second;
            for(int i=_countdowns.Count-1;i>=0;i--)
            {
                var pair=_countdowns[i];
                if(pair.Key==null){_countdowns.RemoveAt(i);continue;}
                pair.Key.text=FRumorStateLabel(pair.Value,pair.Key.name.StartsWith("SocialRumorArtCountdown_",StringComparison.Ordinal));
            }
            if(_channelClock!=null)_channelClock.text=UiText.Get(UiTextIds.UI_SOCIAL_0030)+TimeLabel(State.NowMs);
        }
        private void Changed(){if(!IsVisible)return;if(_modal!=null){_deferred=true;_status.text=State.Status;if(_fidelityStatus!=null)_fidelityStatus.text=State.Status;return;}Render();}
        private void Render()
        {
            if(_rendering||_root==null)return;_rendering=true;
            try
            {
                // EventSystem.currentSelectedGameObject can hold a destroyed GameObject until EventSystem.Update;
                // use Unity == null checks instead of C# ?. to avoid MissingReferenceException.
                bool reading=_chatScroll!=null&&_chatScroll.verticalNormalizedPosition>.025f;float scrollValue=reading?_chatScroll.content.anchoredPosition.y:0;
                if(CanPatchWorldChatInPlace())
                {
                    PatchFidelityWorldInPlace();
                    _status.text=State.Status;
                    if(_chatScroll!=null)
                    {
                        if(_forceBottom||!reading)_chatScroll.verticalNormalizedPosition=0;
                        else
                        {
                            float max=Mathf.Max(0,_chatScroll.content.sizeDelta.y-_chatScroll.viewport.rect.height);
                            var point=_chatScroll.content.anchoredPosition;point.y=Mathf.Clamp(scrollValue,0,max);_chatScroll.content.anchoredPosition=point;
                        }
                        _chatVirtualList?.SyncNow();
                        UpdateLatest();
                    }
                    _forceBottom=false;
                    return;
                }

                var es=EventSystem.current;
                var oldSelected=es!=null?es.currentSelectedGameObject:null;
                string focusName=oldSelected!=null?oldSelected.name:null;
                var oldInput=oldSelected!=null?oldSelected.GetComponent<TMP_InputField>():null;
                bool hadInput=oldInput!=null;
                int caret=hadInput?oldInput.stringPosition:0;
                DisposeFidelityVirtualLists();
                Clear(_body);_composer=null;_chatScroll=null;_countdowns.Clear();_latestLabel=null;_channelClock=null;
                _title.text=State.Page==SocialPage.Groups?UiText.Get(UiTextIds.UI_SOCIAL_0031):State.Page==SocialPage.World?UiText.Get(UiTextIds.UI_SOCIAL_0032):UiText.Get(UiTextIds.UI_SOCIAL_0033);
                foreach(var pair in _tabs){var img=pair.Value.GetComponent<Image>();img.sprite=Load(State.Page==pair.Key?"button_primary":"button_secondary");var label=pair.Value.GetComponentInChildren<TMP_Text>();if(label!=null)label.color=State.Page==pair.Key?Cream:Ink;}
                RenderFidelityPage();
                _status.text=State.Status;Canvas.ForceUpdateCanvases();
                if(_chatScroll!=null){if(_forceBottom||!reading)_chatScroll.verticalNormalizedPosition=0;else{float max=Mathf.Max(0,_chatScroll.content.rect.height-_chatScroll.viewport.rect.height);var point=_chatScroll.content.anchoredPosition;point.y=Mathf.Clamp(scrollValue,0,max);_chatScroll.content.anchoredPosition=point;}_chatVirtualList?.SyncNow();UpdateLatest();}
                if(!string.IsNullOrEmpty(focusName)&&_fidelityContent!=null){var selected=_fidelityContent.GetComponentsInChildren<Selectable>().FirstOrDefault(s=>s!=null&&s.name==focusName&&s.IsInteractable());if(selected!=null){var curEs=EventSystem.current;if(curEs!=null)curEs.SetSelectedGameObject(selected.gameObject);var nextInput=selected.GetComponent<TMP_InputField>();if(nextInput!=null&&hadInput){nextInput.ActivateInputField();nextInput.stringPosition=Mathf.Min(caret,nextInput.text.Length);}}}
                _forceBottom=false;
            }
            finally
            {
                _rendering=false;
            }
            Tick();
        }
        private void Empty(UnityEngine.Transform parent,string title,string message,float w,float h,string icon="round_badge_taiji")
        {
            Art(parent,icon,w*.5f-45,h*.35f-70,90,90,true);Text(parent,title,20,h*.35f+30,w-40,70,36,Jade,heading:true,align:TextAlignmentOptions.Center);
            Text(parent,message,30,h*.35f+111,w-60,135,26,Muted,wrap:true,align:TextAlignmentOptions.Center);
        }
        private void RenderWorld()
        {
            Text(_body,UiText.Get(UiTextIds.UI_SOCIAL_0034),5,1,300,62,36,Jade,heading:true);Line(_body,0,64,298);
            int index=0;foreach(var channel in SocialState.ChatChannels){var c=channel;string label=(State.Channel==c?"◆ ":"")+SocialState.ChannelName(c);if(State.Unread(c)>0)label+=" · "+State.Unread(c);Button(_body,"SocialChannel_"+c,label,4,86+index*96,283,69,()=>{_forceBottom=true;State.SelectChannel(c);if(!State.IsPreview&&State.Supports(c))RefreshRequested?.Invoke(c);},State.Channel==c,size:29);index++;}
            Text(_body,State.IsPreview?UiText.Get(UiTextIds.UI_SOCIAL_0035):UiText.Get(UiTextIds.UI_SOCIAL_0036),7,505,286,120,25,Muted,wrap:true);
            Line(_body,322,0,1);var chat=QdaoUguiFactory.CreateRect("WorldChat",_body,346,0,1786,653);
            Text(chat,UiText.Format(UiTextIds.UI_SOCIAL_0188,SocialState.ChannelName(State.Channel)),0,0,660,58,36,Jade,heading:true);
            Button(chat,"SocialRefresh",UiText.Get(UiTextIds.UI_BATTLE_0456),1613,0,167,57,()=>RefreshRequested?.Invoke(State.Channel),enabled:!State.IsPreview&&State.Supports(State.Channel)&&State.IsReady&&!State.Busy&&!State.RequiresReconnect,size:26);
            if(!State.Supports(State.Channel))
            {Empty(chat,UiText.Get(UiTextIds.UI_SOCIAL_0038),UiText.Get(UiTextIds.UI_SOCIAL_0039),1780,574);return;}
            _chatScroll=Scroll(chat,"SocialChatScroll",0,67,1784,397,out var content);RenderMessages(content,State.Messages(State.Channel),1768);
            _chatScroll.onValueChanged.AddListener(_=>UpdateLatest());BuildComposer(chat,1782,477,false);
            var latest=Button(chat,"SocialLatest",UiText.Get(UiTextIds.UI_SOCIAL_0040),1485,405,278,54,()=>{_chatScroll.verticalNormalizedPosition=0;State.MarkRead(State.Channel);UpdateLatest();},size:24);
            _latestLabel=latest.GetComponentInChildren<TMP_Text>();latest.gameObject.SetActive(State.Unread(State.Channel)>0);
        }
        private void UpdateLatest()
        {
            if(_latestLabel==null||_chatScroll==null)return;
            if(_chatScroll.verticalNormalizedPosition<=.025f)State.MarkRead(State.Channel);
            if(State.Page==SocialPage.World&&_fidelityRoot!=null&&_fidelityRoot.gameObject.activeSelf)
            {_latestLabel.transform.parent.gameObject.SetActive(true);_latestLabel.text=State.Unread(State.Channel)>0?UiText.Format(UiTextIds.UI_SOCIAL_0041,State.Unread(State.Channel)):UiText.Get(UiTextIds.UI_SOCIAL_0042);return;}
            bool visible=_chatScroll.verticalNormalizedPosition>.025f||State.Unread(State.Channel)>0;
            _latestLabel.transform.parent.gameObject.SetActive(visible);_latestLabel.text=State.Unread(State.Channel)>0?UiText.Format(UiTextIds.UI_SOCIAL_0043,State.Unread(State.Channel)):UiText.Get(UiTextIds.UI_SOCIAL_0044);
        }
        private void RenderMessages(RectTransform content,IReadOnlyList<SocialMessage> messages,float width)
        {
            if(messages.Count==0){Empty(content,UiText.Get(UiTextIds.UI_SOCIAL_0045),State.IsPreview?UiText.Get(UiTextIds.UI_SOCIAL_0046):UiText.Get(UiTextIds.UI_SOCIAL_0047),width,385);content.sizeDelta=new Vector2(width,400);return;}
            float y=8;
            foreach(var m in messages)
            {
                bool self=m.Sender==State.PlayerId;var person=State.Person(m.Sender);
                bool hasTrialCard=TrialJournalModels.TryParseChallengeCardId(m.Text,out ulong trialCardId);
                ulong brShareId=0ul;
                bool hasBrCard=!hasTrialCard&&MiniGameDeepLinkModels.TryParseBattleReportShareId(m.Text,out brShareId);
                ulong openDuelId=0ul;
                bool hasDuelCard=!hasTrialCard&&!hasBrCard&&MiniGameDeepLinkModels.TryParseOpenDuelChallengeId(m.Text,out openDuelId);
                bool hasAnyShareCard=hasTrialCard||hasBrCard||hasDuelCard;
                string displayText=hasAnyShareCard?MiniGameDeepLinkModels.StripShareToken(m.Text):m.Text;
                if(hasTrialCard&&string.IsNullOrEmpty(displayText))displayText=UiText.Get(UiTextIds.UI_SOCIAL_0048);
                else if(hasBrCard&&string.IsNullOrEmpty(displayText))displayText=UiText.Get(UiTextIds.GAME_SHARE_CHAT_REPLAY_BTN);
                else if(hasDuelCard&&string.IsNullOrEmpty(displayText))displayText=UiText.Get(UiTextIds.GAME_SHARE_CHAT_ACCEPT_DUEL_BTN);
                float maxBubble=width-116,bubble=Mathf.Min(maxBubble,Mathf.Max(360,SocialState.TextLength(displayText)*28*.60f+58));
                if(hasAnyShareCard)bubble=Mathf.Max(Mathf.Min(540,maxBubble),bubble);
                else if(!string.IsNullOrEmpty(m.Card))bubble=Mathf.Max(Mathf.Min(650,maxBubble),bubble);
                var probe=Text(content,displayText,0,0,bubble-40,100,28,Ink,wrap:true);float textH=Mathf.Max(45,probe.GetPreferredValues(displayText,bubble-40,float.PositiveInfinity).y);probe.gameObject.SetActive(false);if(Application.isPlaying)UnityEngine.Object.Destroy(probe.gameObject);else UnityEngine.Object.DestroyImmediate(probe.gameObject);
                float cardH=hasAnyShareCard?76:(string.IsNullOrEmpty(m.Card)?0:90);float height=44+textH+24+cardH;
                var row=QdaoUguiFactory.CreateRect("SocialMessage_"+m.Id,content,0,y,width,height);
                float avatarX=self?width-83:0,bubbleX=self?width-105-bubble:104;
                Portrait(row,"SocialPortrait_"+m.Sender,person.Portrait,avatarX,0,77,()=>ShowProfile(m.Sender));
                Text(row,person.Name+(person.Level>0?"  "+UiText.Format(UiTextIds.UI_ATTRIBUTE_0051,person.Level):"")+(self?UiText.Get(UiTextIds.UI_SOCIAL_0049):""),bubbleX,0,bubble-126,43,25,Jade,name:"Sender");Text(row,m.TimeLabel,bubbleX+bubble-116,0,116,43,20,Muted,align:TextAlignmentOptions.MidlineRight);
                var paper=Art(row,"stat_field",bubbleX,46,bubble,textH+26+cardH);paper.color=self?QdaoUguiTheme.Html("#E7EED6"):Color.white;
                Text(row,displayText,bubbleX+20,55,bubble-40,textH+8,28,Ink,wrap:true,name:"MessageText");
                if(hasTrialCard)
                {
                    ulong capturedCardId=trialCardId;
                    Button(row,"SocialTrialReplay_"+m.Id,UiText.Get(UiTextIds.UI_SOCIAL_0050),bubbleX+18,62+textH,180,54,()=>HandleWatchSharedTrialReplay(capturedCardId),enabled:!State.IsPreview,size:23);
                    Button(row,"SocialTrialChallenge_"+m.Id,UiText.Get(UiTextIds.UI_SOCIAL_0051),bubbleX+210,62+textH,210,54,()=>HandleAcceptTrialChallengeCard(capturedCardId),primary:true,enabled:!State.IsPreview,size:23);
                }
                else if(hasBrCard)
                {
                    ulong capturedShareId=brShareId;
                    Button(row,"SocialBattleReportReplay_"+m.Id,UiText.Get(UiTextIds.GAME_SHARE_CHAT_REPLAY_BTN),bubbleX+18,62+textH,220,54,()=>HandleWatchSharedBattleReportCard(capturedShareId),primary:true,enabled:!State.IsPreview,size:23);
                }
                else if(hasDuelCard)
                {
                    ulong capturedDuelId=openDuelId;
                    Button(row,"SocialOpenDuelAccept_"+m.Id,UiText.Get(UiTextIds.GAME_SHARE_CHAT_ACCEPT_DUEL_BTN),bubbleX+18,62+textH,220,54,()=>HandleAcceptOpenDuelShareCard(capturedDuelId),primary:true,enabled:!State.IsPreview,size:23);
                }
                else if(cardH>0){string label=m.Card=="talisman"?UiText.Get(UiTextIds.UI_SOCIAL_0052):m.Card=="bamboo"?UiText.Get(UiTextIds.UI_SOCIAL_0053):UiText.Get(UiTextIds.UI_SOCIAL_0054);Button(row,"SocialCard_"+m.Id,label,bubbleX+18,59+textH,bubble-36,70,()=>ShowCard(m.Card),size:25);}
                y+=height+23;
            }
            content.sizeDelta=new Vector2(width,Mathf.Max(430,y));
        }
        private void BuildComposer(UnityEngine.Transform parent,float width,float y,bool group)
        {
            Line(parent,0,y-9,width);Text(parent,group?UiText.Get(UiTextIds.UI_SOCIAL_0055):UiText.Format(UiTextIds.UI_SOCIAL_0056,SocialState.ChannelName(State.Channel)),0,y,width-470,45,26,Jade,heading:true);
            Button(parent,"SocialEmoji",UiText.Get(UiTextIds.UI_SOCIAL_0057),width-429,y,130,44,ShowEmoji,size:23,enabled:State.IsPreview||State.CanSend(State.Channel));
            Button(parent,"SocialShare",UiText.Get(UiTextIds.UI_GAMEPLAY_0317),width-282,y,130,44,ShowShare,size:23,enabled:State.IsPreview&&!group);
            _counter=Text(parent,"0/120",width-135,y,135,42,22,Muted,align:TextAlignmentOptions.MidlineRight);
            string draft=group?State.SelectedGroup?.Draft:State.Draft(State.Channel);
            _composer=Input(parent,"SocialComposer",UiText.Get(UiTextIds.UI_SOCIAL_0058),draft,0,y+49,width-187,85,true,0);
            _composer.interactable=group?State.IsPreview:State.CanSend(State.Channel);
            _send=Button(parent,"SocialSend",UiText.Get(UiTextIds.UI_BATTLE_0407),width-171,y+62,166,69,()=>SendComposer(group),true,size:29);
            _composer.onValueChanged.AddListener(value=>{if(group){if(State.SelectedGroup!=null)State.SelectedGroup.Draft=value;}else State.SetDraft(State.Channel,value);UpdateComposer(group);});
            var keys=_composer.gameObject.AddComponent<SocialComposerKeyboard>();keys.Field=_composer;keys.Send=()=>SendComposer(group);
            Text(parent,UiText.Get(UiTextIds.UI_SOCIAL_0059),0,y+137,width-200,33,19,Muted);UpdateComposer(group);
        }
        private void UpdateComposer(bool group)
        {if(_composer==null)return;_counter.text=SocialState.TextLength(_composer.text)+"/120";_counter.color=SocialState.TextLength(_composer.text)>120?QdaoUguiTheme.Html("#A64E36"):Muted;_send.interactable=SocialState.ValidMessage(_composer.text)&&(group?State.IsPreview:State.CanSend(State.Channel));}
        private void SendComposer(bool group)
        {
            if(_composer==null||!SocialState.ValidMessage(_composer.text))return;string value=_composer.text;_forceBottom=true;
            if(group)State.SendGroup(value);else if(State.IsPreview)State.PreviewSend(State.Channel,value);else SendRequested?.Invoke(State.Channel,value);
        }
        private void RenderGroups()
        {
            if(!State.IsPreview)
            {Empty(_body,UiText.Get(UiTextIds.UI_SOCIAL_0060),UiText.Get(UiTextIds.UI_SOCIAL_0061),2132,650);Button(_body,"SocialGroupCreate",UiText.Get(UiTextIds.UI_SOCIAL_0062),886,516,360,70,null,enabled:false,size:30);return;}
            Text(_body,UiText.Get(UiTextIds.UI_SOCIAL_0063),0,0,302,60,34,Jade,heading:true);Button(_body,"SocialGroupCreate",UiText.Get(UiTextIds.UI_SOCIAL_0064),310,3,150,55,ShowCreate,size:24);
            var search=Input(_body,"SocialGroupSearch",UiText.Get(UiTextIds.UI_SOCIAL_0065),_groupSearch,0,72,460,57,false,24);
            search.onValueChanged.AddListener(value=>{_groupSearch=value;Render();});
            Scroll(_body,"SocialGroupList",0,151,460,424,out var list);
            float y=0;var groups=State.Groups.Where(g=>string.IsNullOrEmpty(_groupSearch)||g.Name.Contains(_groupSearch)).OrderByDescending(g=>g.Pinned).ThenBy(g=>g.Id).ToArray();
            foreach(var group in groups)
            {
                var item=QdaoUguiFactory.CreateRect("SocialGroupRow_"+group.Id,list,0,y,439,122);bool selected=State.SelectedGroupId==group.Id;
                var paper=Art(item,"stat_field",0,0,439,120);paper.color=selected?QdaoUguiTheme.Html("#E4EAD4"):Color.white;
                Art(item,"round_badge_taiji",16,22,64,64,true);Text(item,group.Name,95,8,324,50,29,selected?Jade:Ink);
                Text(item,group.Messages.LastOrDefault()?.Text??UiText.Get(UiTextIds.UI_SOCIAL_0045),95,60,324,37,22,Muted);
                var hit=QdaoUguiFactory.CreateHitButton("SocialGroupSelect_"+group.Id,item,0,0,439,120);hit.navigation=new Navigation{mode=Navigation.Mode.Automatic};hit.onClick.AddListener(()=>{_forceBottom=true;State.SelectGroup(group.Id);});
                if(group.Pinned)Text(item,UiText.Get(UiTextIds.UI_GUILD_0122),342,94,82,30,16,Muted,align:TextAlignmentOptions.MidlineRight);y+=139;
            }
            if(groups.Length==0)Text(list,UiText.Get(UiTextIds.UI_SOCIAL_0066),8,55,419,145,26,Muted,wrap:true);
            list.sizeDelta=new Vector2(444,Mathf.Max(424,y));Text(_body,UiText.Get(UiTextIds.UI_SOCIAL_0067)+State.Groups.Count+UiText.Get(UiTextIds.UI_SOCIAL_0068),6,591,450,56,24,Muted);
            Solid(_body,"GroupDivider",476,0,1,653,new Color(.65f,.56f,.38f,.42f));Solid(_body,"InfoDivider",1430,0,1,653,new Color(.65f,.56f,.38f,.42f));
            var current=State.SelectedGroup;
            if(current==null){var empty=QdaoUguiFactory.CreateRect("GroupEmpty",_body,499,0,1610,653);Empty(empty,UiText.Get(UiTextIds.UI_SOCIAL_0069),UiText.Get(UiTextIds.UI_SOCIAL_0070),1610,650);return;}
            var chat=QdaoUguiFactory.CreateRect("SocialGroupChat",_body,500,0,905,653);
            Text(chat,current.Name,0,0,900,60,36,Jade,heading:true);Text(chat,current.Members.Count+UiText.Get(UiTextIds.UI_SOCIAL_0071),0,55,900,43,24,Muted);
            _chatScroll=Scroll(chat,"SocialGroupChatScroll",0,106,905,351,out var content);RenderMessages(content,current.Messages,889);BuildComposer(chat,905,477,true);
            var info=QdaoUguiFactory.CreateRect("SocialGroupInfo",_body,1455,0,677,653);Text(info,UiText.Get(UiTextIds.UI_SOCIAL_0072),0,0,430,60,34,Jade,heading:true);Button(info,"SocialGroupEdit",UiText.Get(UiTextIds.UI_SOCIAL_0073),517,0,157,55,ShowEdit,size:24,enabled:current.Owner==State.PlayerId);
            Text(info,UiText.Get(UiTextIds.UI_SOCIAL_0074),0,69,660,43,28,Jade,heading:true);Art(info,"stat_field",0,119,672,150);Text(info,current.Announcement,18,128,636,125,27,Ink,wrap:true);
            Text(info,UiText.Get(UiTextIds.UI_SOCIAL_0075)+current.Members.Count+" / 50",0,283,660,49,28,Jade,heading:true);Scroll(info,"SocialGroupMembers",0,341,672,159,out var members);
            int n=0;foreach(ulong id in current.Members){var p=State.Person(id);float mx=(n%2)*330,my=(n/2)*78;Portrait(members,"GroupMember_"+id,p.Portrait,mx,my,61,()=>ShowProfile(id));Text(members,p.Name+(id==current.Owner?UiText.Get(UiTextIds.UI_SOCIAL_0076):""),mx+75,my-1,250,42,23,Jade);Text(members,(p.Online?UiText.Get(UiTextIds.UI_JIANGHU_0048):UiText.Get(UiTextIds.UI_SOCIAL_0077))+"  "+UiText.Format(UiTextIds.UI_ATTRIBUTE_0051,p.Level),mx+75,my+35,250,35,19,Muted);n++;}members.sizeDelta=new Vector2(656,Mathf.Max(159,((n+1)/2)*78));
            Button(info,"SocialGroupPin",current.Pinned?UiText.Get(UiTextIds.UI_SOCIAL_0078):UiText.Get(UiTextIds.UI_SOCIAL_0079),0,513,318,56,()=>State.SetGroupPinned(!current.Pinned),current.Pinned,size:24);
            Button(info,"SocialGroupAlerts",current.Alerts?UiText.Get(UiTextIds.UI_SOCIAL_0080):UiText.Get(UiTextIds.UI_SOCIAL_0081),346,513,326,56,()=>State.SetGroupAlerts(!current.Alerts),current.Alerts,size:24);
            Button(info,"SocialGroupInvite",UiText.Get(UiTextIds.UI_SOCIAL_0082),0,591,318,59,ShowInvite,true,size:26);
            Button(info,"SocialGroupLeave",UiText.Get(UiTextIds.UI_SOCIAL_0083),346,591,326,59,ShowLeave,size:26);
        }        private void RenderRumors()
        {
            Art(_body,"notice_icon",4,8,49,49,true);Text(_body,UiText.Get(UiTextIds.UI_SOCIAL_0084),72,0,345,60,36,Jade,heading:true);
            Text(_body,UiText.Get(UiTextIds.UI_SOCIAL_0085),426,10,1070,53,26,Muted,name:"SocialRumorReadonlyNotice");
            Button(_body,"SocialRumorRefresh",UiText.Get(UiTextIds.UI_BATTLE_0456),1960,5,169,56,()=>RefreshRequested?.Invoke(SocialChannel.System),enabled:false,size:25);
            if(!State.IsPreview){Empty(_body,UiText.Get(UiTextIds.UI_SOCIAL_0086),UiText.Get(UiTextIds.UI_SOCIAL_0087),2132,576);return;}
            int index=0;foreach(RumorCategory category in Enum.GetValues(typeof(RumorCategory)))
            {var c=category;string label=c==RumorCategory.All?UiText.Get(UiTextIds.UI_BATTLE_0091):c==RumorCategory.Beast?UiText.Get(UiTextIds.GAME_SOCIAL_0101):c==RumorCategory.Treasure?UiText.Get(UiTextIds.GAME_SOCIAL_0104):UiText.Get(UiTextIds.GAME_SOCIAL_0106);Button(_body,"SocialRumorFilter_"+c,label,index*204,78,190,55,()=>State.FilterRumors(c,State.RumorSearch),State.RumorFilter==c,size:25);index++;}
            var search=Input(_body,"SocialRumorSearch",UiText.Get(UiTextIds.UI_SOCIAL_0088),State.RumorSearch,1601,78,527,55,false,40);search.onValueChanged.AddListener(value=>State.FilterRumors(State.RumorFilter,value));
            var scroll=Scroll(_body,"SocialRumorScroll",0,155,2132,440,out var content);float y=0;
            foreach(var rumor in State.FilteredRumors())
            {
                var row=QdaoUguiFactory.CreateRect("SocialRumor_"+rumor.Id,content,0,y,2112,158);Art(row,"stat_field",0,0,2112,155);Art(row,rumor.Icon??"round_badge_taiji",23,37,78,78,true);
                Text(row,UiText.Get(UiTextIds.UI_SOCIAL_0029),126,10,90,42,23,QdaoUguiTheme.Html("#7B5B7D"));Text(row,rumor.Title,234,8,1305,46,29,Jade,heading:true);
                Text(row,TimeLabel(rumor.TimeMs),1870,10,218,42,22,Muted,align:TextAlignmentOptions.MidlineRight);
                Text(row,rumor.Text,126,57,1760,54,28,Ink);
                var status=Text(row,FRumorStateLabel(rumor),128,109,1128,43,22,Muted,name:"SocialRumorCountdown_"+rumor.Id);_countdowns.Add(new KeyValuePair<TMP_Text,SocialRumor>(status,rumor));
                if(!string.IsNullOrEmpty(rumor.Place))Button(row,"SocialRumorLocation_"+rumor.Id,UiText.Format(UiTextIds.COMMON_NAME_NOTE_FMT,rumor.Place,rumor.Coordinates),1279,105,514,44,()=>ShowRumor(rumor),size:21);
                Button(row,"SocialRumorDetail_"+rumor.Id,UiText.Get(UiTextIds.UI_GAMEPLAY_0712),1840,102,248,49,()=>ShowRumor(rumor),size:24);y+=175;
            }
            if(y==0){Empty(content,UiText.Get(UiTextIds.UI_SOCIAL_0089),UiText.Get(UiTextIds.UI_SOCIAL_0090),2112,377);Button(content,"SocialRumorClear",UiText.Get(UiTextIds.UI_SOCIAL_0091),842,302,428,60,()=>State.FilterRumors(RumorCategory.All,""),size:26);}
            content.sizeDelta=new Vector2(2116,Mathf.Max(440,y));
            _channelClock=Text(_body,UiText.Get(UiTextIds.UI_SOCIAL_0030)+TimeLabel(State.NowMs),2,611,1060,42,23,Muted,name:"SocialChannelClock");Text(_body,UiText.Get(UiTextIds.UI_SOCIAL_0067)+State.FilteredRumors().Count()+UiText.Get(UiTextIds.UI_SOCIAL_0092),1440,611,340,42,23,Muted,align:TextAlignmentOptions.MidlineRight);
            Button(_body,"SocialRumorLatest",UiText.Get(UiTextIds.UI_SOCIAL_0093),1826,604,300,51,()=>scroll.verticalNormalizedPosition=1,size:24);
        }
        private static string TimeLabel(long value){try{return DateTimeOffset.FromUnixTimeMilliseconds(value).ToLocalTime().ToString("HH:mm:ss");}catch{return UiText.Get(UiTextIds.GAME_SOCIAL_0044);}}
        private RectTransform Modal(string title,float w=930,float h=610)
        {
            var es=EventSystem.current;
            CloseModal(false);_modalReturnFocus=es!=null?es.currentSelectedGameObject:null;
            _frameControls.interactable=false;_frameControls.blocksRaycasts=false;
            if(_fidelityControls!=null){_fidelityControls.interactable=false;_fidelityControls.blocksRaycasts=false;}
            _modal=QdaoUguiFactory.CreateStretch("SocialModal",_root,Vector4.zero);var shade=_modal.gameObject.AddComponent<Image>();shade.color=new Color(.02f,.10f,.07f,.73f);shade.raycastTarget=true;
            var panel=QdaoUguiFactory.CreateCenteredRect("SocialModalPanel",_modal,w,h);Art(panel,"window_frame",0,0,w,h);Text(panel,title,76,29,w-200,83,43,Jade,heading:true);
            var close=Button(panel,"SocialModalClose","",w-99,23,65,65,()=>CloseModal(),key:"close_button");if(es!=null)es.SetSelectedGameObject(close.gameObject);
            return panel;
        }
        private void CloseModal(bool restore=true)
        {
            if(_modal!=null){var go=_modal.gameObject;go.SetActive(false);if(Application.isPlaying)UnityEngine.Object.Destroy(go);else UnityEngine.Object.DestroyImmediate(go);_modal=null;}
            _frameControls.interactable=true;_frameControls.blocksRaycasts=true;
            if(_fidelityControls!=null){_fidelityControls.interactable=true;_fidelityControls.blocksRaycasts=true;}
            string focusName=_modalReturnFocus!=null?_modalReturnFocus.name:null;
            if(_deferred){_deferred=false;if(IsVisible)Render();}
            if(restore){GameObject focus=_modalReturnFocus!=null&&_modalReturnFocus.activeInHierarchy?_modalReturnFocus:null;
                if(focus==null&&!string.IsNullOrEmpty(focusName)&&_root!=null){var match=_root.GetComponentsInChildren<Selectable>().FirstOrDefault(s=>s!=null&&s.name==focusName&&s.IsInteractable());focus=match!=null?match.gameObject:null;}
                var es=EventSystem.current;if(es!=null)es.SetSelectedGameObject(focus!=null?focus:ActivePageTab(State.Page).gameObject);}
            _modalReturnFocus=null;
        }
        private void ShowProfile(ulong id)
        {
            var person=State.Person(id);var panel=Modal(UiText.Get(UiTextIds.UI_SOCIAL_0094),850,555);Portrait(panel,"SocialProfilePortrait",person.Portrait,92,151,149);
            Text(panel,person.Name,283,141,473,73,37,Jade);Text(panel,person.Level>0?UiText.Format(UiTextIds.UI_GAMEPLAY_0549,person.Level,person.Title):UiText.Get(UiTextIds.UI_SOCIAL_0095),283,223,473,76,27,Muted,wrap:true);
            Text(panel,State.IsPreview?UiText.Get(UiTextIds.UI_SOCIAL_0096)
                : UiText.Get(UiTextIds.UI_SOCIAL_0097) + id + (id == State.PlayerId ? UiText.Get(UiTextIds.UI_SOCIAL_0098) : UiText.Get(UiTextIds.UI_SOCIAL_0099)),84,338,682,113,27,Muted,wrap:true);
            bool isOtherPlayer = id != 0 && id != State.PlayerId;
            bool canInvite = !State.IsPreview && isOtherPlayer && TeamInviteRequested != null;
            bool canDuel = !State.IsPreview && isOtherPlayer && JianghuUiRoot.Instance != null;
            if (isOtherPlayer)
            {
                Button(panel,"SocialInviteToTeam",UiText.Get(UiTextIds.UI_SOCIAL_0100),84,459,214,61,()=>
                {
                    if (State.IsPreview || !isOtherPlayer || TeamInviteRequested == null) return;
                    CloseModal();
                    TeamInviteRequested.Invoke(id);
                },true,enabled:canInvite,size:26);
                Button(panel,"SocialChallengeDuel",UiText.Get(UiTextIds.UI_GUILD_0096),318,459,214,61,()=>
                {
                    if (State.IsPreview || !isOtherPlayer || JianghuUiRoot.Instance == null) return;
                    CloseModal(restore:false);
                    JianghuUiRoot.Instance.OpenChallengeFor(id);
                },false,enabled:canDuel,size:26);
            }
            Button(panel,"SocialModalDone",UiText.Get(UiTextIds.UI_GAMEPLAY_0140),isOtherPlayer ? 552 : 301,459,isOtherPlayer ? 214 : 325,61,()=>CloseModal(),size:26);
        }
        private void ShowCard(string card)
        {
            string title=card=="talisman"?UiText.Get(UiTextIds.UI_SOCIAL_0101):card=="bamboo"?UiText.Get(UiTextIds.GAME_SOCIAL_0103):UiText.Get(UiTextIds.UI_SOCIAL_0102);
            var panel=Modal(title,890,580);Art(panel,card=="talisman"?"icon-talisman":card=="bamboo"?"round_badge_compass":"round_badge_taiji",365,136,158,158,true);
            string copy=card=="talisman"?UiText.Get(UiTextIds.UI_SOCIAL_0103):card=="bamboo"?UiText.Get(UiTextIds.UI_SOCIAL_0104):UiText.Get(UiTextIds.UI_SOCIAL_0105);
            Text(panel,copy,85,316,720,116,29,Ink,wrap:true);
            Text(panel,UiText.Get(UiTextIds.UI_SOCIAL_0106),85,437,720,48,22,Muted);
            Button(panel,"SocialModalDone",UiText.Get(UiTextIds.UI_BATTLE_0143),321,502,248,56,()=>CloseModal(),true,size:25);
        }
        private void ShowRumor(SocialRumor rumor)
        {
            var panel=Modal(rumor.Title,960,623);Art(panel,rumor.Icon??"round_badge_taiji",405,120,150,150,true);
            Text(panel,rumor.Text,87,285,786,106,29,Ink,wrap:true);
            if(!string.IsNullOrEmpty(rumor.Place))Text(panel,UiText.Format(UiTextIds.COMMON_NAME_NOTE_FMT,rumor.Place,rumor.Coordinates),87,399,786,50,27,Jade);
            var timer=Text(panel,FRumorStateLabel(rumor),87,450,786,48,24,Muted,name:"SocialRumorModalCountdown");_countdowns.Add(new KeyValuePair<TMP_Text,SocialRumor>(timer,rumor));
            Text(panel,UiText.Get(UiTextIds.UI_SOCIAL_0107),87,496,786,42,21,Muted);Button(panel,"SocialModalDone",UiText.Get(UiTextIds.UI_BATTLE_0143),349,549,262,55,()=>CloseModal(),true,size:25);
        }
        private void ShowCreate()
        {
            if(!State.IsPreview)return;var panel=Modal(UiText.Get(UiTextIds.UI_SOCIAL_0062),940,490);Text(panel,UiText.Get(UiTextIds.UI_SOCIAL_0108),83,124,773,48,28,Jade);
            var name=Input(panel,"SocialCreateName",UiText.Get(UiTextIds.UI_SOCIAL_0109), "",84,185,771,65,false,48);
            var error=Text(panel,UiText.Get(UiTextIds.UI_SOCIAL_0110),84,267,771,80,24,Muted,wrap:true,name:"SocialModalFeedback");
            Button(panel,"SocialCreateConfirm",UiText.Get(UiTextIds.UI_SOCIAL_0062),573,390,282,61,()=>{if(State.CreateGroup(name.text)){CloseModal();}else error.text=State.Status;},true,size:27);
            Button(panel,"SocialModalCancel",UiText.Get(UiTextIds.COMMON_CANCEL),305,390,231,61,()=>CloseModal(),size:27);var es=EventSystem.current;if(es!=null)es.SetSelectedGameObject(name.gameObject);name.ActivateInputField();
        }
        private void ShowEdit()
        {
            var g=State.SelectedGroup;if(!State.IsPreview||g==null||g.Owner!=State.PlayerId)return;var panel=Modal(UiText.Get(UiTextIds.UI_SOCIAL_0111),970,675);
            Text(panel,UiText.Get(UiTextIds.UI_SOCIAL_0108),84,119,802,45,27,Jade);var name=Input(panel,"SocialEditName",UiText.Get(UiTextIds.UI_SOCIAL_0112),g.Name,84,176,802,61,false,48);
            Text(panel,UiText.Get(UiTextIds.UI_SOCIAL_0074),84,253,802,45,27,Jade);var notice=Input(panel,"SocialEditAnnouncement",UiText.Get(UiTextIds.UI_SOCIAL_0113),g.Announcement,84,310,802,175,true,200);
            var error=Text(panel,UiText.Get(UiTextIds.UI_SOCIAL_0114),84,502,802,60,22,Muted,wrap:true,name:"SocialModalFeedback");
            Button(panel,"SocialEditConfirm",UiText.Get(UiTextIds.UI_SOCIAL_0115),583,579,301,61,()=>{if(State.SaveGroup(name.text,notice.text))CloseModal();else error.text=UiText.Get(UiTextIds.UI_SOCIAL_0116);},true,size:27);
            Button(panel,"SocialModalCancel",UiText.Get(UiTextIds.COMMON_CANCEL),310,579,238,61,()=>CloseModal(),size:27);
        }
        private void ShowInvite()
        {
            var g=State.SelectedGroup;if(!State.IsPreview||g==null)return;var panel=Modal(UiText.Get(UiTextIds.UI_SOCIAL_0082),990,668);var selected=new HashSet<ulong>();
            Text(panel,UiText.Get(UiTextIds.UI_SOCIAL_0117),84,122,818,49,27,Muted);Scroll(panel,"SocialInviteList",84,189,818,317,out var list);int row=0;
            foreach(var person in State.People.Where(p=>!g.Members.Contains(p.Id)))
            {
                float y=row*96;Portrait(list,"InvitePortrait_"+person.Id,person.Portrait,5,y+9,70);
                Text(list,person.Name+" · "+UiText.Format(UiTextIds.UI_ATTRIBUTE_0051,person.Level),96,y+14,409,56,28,Jade);
                Button choice=null;choice=Button(list,"SocialInviteSelect_"+person.Id,UiText.Get(UiTextIds.UI_GAMEPLAY_0568),564,y+15,223,60,()=>{if(!selected.Add(person.Id))selected.Remove(person.Id);choice.GetComponentInChildren<TMP_Text>().text=selected.Contains(person.Id)?UiText.Get(UiTextIds.UI_SOCIAL_0118):UiText.Get(UiTextIds.UI_GAMEPLAY_0568);},size:26);row++;
            }
            if(row==0)Text(list,UiText.Get(UiTextIds.UI_SOCIAL_0119),12,73,783,100,29,Muted,wrap:true);list.sizeDelta=new Vector2(802,Mathf.Max(317,row*96));
            var feedback=Text(panel,UiText.Get(UiTextIds.UI_SOCIAL_0120),84,521,818,46,22,Muted,name:"SocialModalFeedback");
            Button(panel,"SocialInviteConfirm",UiText.Get(UiTextIds.UI_SOCIAL_0082),581,586,325,60,()=>{if(selected.Count==0){feedback.text=UiText.Get(UiTextIds.UI_SOCIAL_0121);return;}if(State.Invite(selected))CloseModal();else feedback.text=State.Status;},true,size:27);
            Button(panel,"SocialModalCancel",UiText.Get(UiTextIds.COMMON_CANCEL),311,586,235,60,()=>CloseModal(),size:27);
        }
        private void ShowLeave()
        {
            var group=State.SelectedGroup;if(!State.IsPreview||group==null)return;var panel=Modal(UiText.Get(UiTextIds.UI_SOCIAL_0083),900,466);
            Text(panel,UiText.Get(UiTextIds.UI_SOCIAL_0122)+group.Name+UiText.Get(UiTextIds.UI_SOCIAL_0123),84,147,732,90,32,Ink,wrap:true);
            Text(panel,UiText.Get(UiTextIds.UI_SOCIAL_0124),84,251,732,86,26,Muted,wrap:true);
            Button(panel,"SocialLeaveConfirm",UiText.Get(UiTextIds.UI_SOCIAL_0125),531,370,284,60,()=>{State.LeaveGroup();CloseModal();},size:27);
            Button(panel,"SocialModalCancel",UiText.Get(UiTextIds.UI_SOCIAL_0126),254,370,240,60,()=>CloseModal(),true,size:27);
        }
        private void ShowEmoji()
        {
            if(_composer==null)return;var input=_composer;var panel=Modal(UiText.Get(UiTextIds.UI_SOCIAL_0127),860,399);string[] emotes={UiText.Get(UiTextIds.UI_SOCIAL_0128),UiText.Get(UiTextIds.UI_SOCIAL_0129),UiText.Get(UiTextIds.UI_SOCIAL_0130),UiText.Get(UiTextIds.UI_SOCIAL_0131),UiText.Get(UiTextIds.UI_SOCIAL_0132),UiText.Get(UiTextIds.UI_SOCIAL_0133)};
            for(int i=0;i<emotes.Length;i++){string value=emotes[i];Button(panel,"SocialEmote_"+i,value,83+(i%3)*235,147+(i/3)*99,218,74,()=>{CloseModal();if(input!=null){input.text+=value;input.ActivateInputField();input.MoveTextEnd(false);}},size:29);}
        }
        private void ShowShare()
        {
            if(!State.IsPreview)return;var panel=Modal(UiText.Get(UiTextIds.UI_SOCIAL_0134),900,397);Text(panel,UiText.Get(UiTextIds.UI_SOCIAL_0135),84,120,732,65,27,Muted);
            Button(panel,"SocialShareTalisman",UiText.Get(UiTextIds.UI_SOCIAL_0101),84,228,348,80,()=>{CloseModal();_forceBottom=true;State.PreviewSend(State.Channel,"", "talisman");},size:28);
            Button(panel,"SocialShareCoordinates",UiText.Get(UiTextIds.UI_SOCIAL_0136),466,228,348,80,()=>{CloseModal();_forceBottom=true;State.PreviewSend(State.Channel,"", "bamboo");},size:28);
        }
        private void ShowReportModal(SocialChannel channel,SocialMessage message)
        {
            if(message==null||message.Sender==0||message.TimeMs<=0||State.IsPreview)return;
            uint selectedReason=1;
            var panel=Modal(UiText.Get(UiTextIds.UI_SOCIAL_0137),920,620);
            Text(panel,UiText.Format(UiTextIds.UI_SOCIAL_0138,State.Person(message.Sender).Name),80,126,760,46,26,Muted);
            string[] reasons={UiText.Get(UiTextIds.UI_SOCIAL_0139),UiText.Get(UiTextIds.UI_SOCIAL_0140),UiText.Get(UiTextIds.UI_SOCIAL_0141),UiText.Get(UiTextIds.UI_SOCIAL_0142)};
            Button[] reasonButtons=new Button[reasons.Length];
            void RefreshReasons()
            {
                for(int i=0;i<reasonButtons.Length;i++)
                {
                    if(reasonButtons[i]==null)continue;
                    bool active=selectedReason==(uint)(i+1);
                    reasonButtons[i].GetComponent<Image>().sprite=Load(active?"button_primary":"button_secondary");
                    var lbl=reasonButtons[i].GetComponentInChildren<TMP_Text>();
                    if(lbl!=null)lbl.color=active?Cream:Ink;
                }
            }
            for(int i=0;i<reasons.Length;i++)
            {
                uint code=(uint)(i+1);
                reasonButtons[i]=Button(panel,"SocialReportReason_"+code,reasons[i],80+(i%2)*390,188+(i/2)*84,370,68,()=>{selectedReason=code;RefreshReasons();},code==selectedReason,size:26);
            }
            // 60 个汉字 = 180 字节,落在服务端的 200 字节上限里(SocialClient.MaxReportDetailBytes;带表情时由它再按字节把关)。
            Text(panel,UiText.Get(UiTextIds.UI_SOCIAL_0143),80,368,760,40,24,Jade);
            var detail=Input(panel,"SocialReportDetail",UiText.Get(UiTextIds.UI_SOCIAL_0144),"",80,414,760,92,true,60);
            Button(panel,"SocialReportConfirm",UiText.Get(UiTextIds.UI_SOCIAL_0145),550,532,290,62,()=>
            {
                string note=(detail!=null?detail.text:"").Trim();
                CloseModal();
                ReportRequested?.Invoke(channel,message,selectedReason,note);
            },true,size:27);
            Button(panel,"SocialModalCancel",UiText.Get(UiTextIds.COMMON_CANCEL),290,532,230,62,()=>CloseModal(),size:27);
        }
        private void HandleWatchSharedTrialReplay(ulong cardId)
        {
            if(cardId==0ul)return;
            var reports=BattleReportClient.Instance;
            if(reports==null){State?.Notify(UiText.Get(UiTextIds.UI_SOCIAL_0146));return;}
            if(reports.FetchSharedTrialReplay(cardId))State?.Notify(UiText.Get(UiTextIds.UI_SOCIAL_0147));
            else State?.Notify(UiText.Get(UiTextIds.UI_SOCIAL_0148));
        }
        private void HandleAcceptTrialChallengeCard(ulong cardId)
        {
            if(cardId==0ul)return;
            var reports=BattleReportClient.Instance;
            if(reports==null){State?.Notify(UiText.Get(UiTextIds.UI_SOCIAL_0149));return;}
            State?.Notify(UiText.Get(UiTextIds.UI_SOCIAL_0150));
            reports.GetTrialChallengeCard(cardId,
                card=>
                {
                    Hide();
                    TrialJournalUiRoot.EnsureSpawned();
                    TrialJournalUiRoot.Instance?.OpenForChallengeCard(card);
                },
                err=>State?.Notify(string.IsNullOrEmpty(err)?UiText.Get(UiTextIds.UI_SOCIAL_0151):err));
        }
        private void HandleChallengeTacticalPuzzleCard(ulong puzzleId)
        {
            if(puzzleId==0ul)return;
            Hide();
            MmorpgClient.UI.Ugui.TacticalPuzzle.TacticalPuzzleUiRoot.EnsureSpawned();
            MmorpgClient.UI.Ugui.TacticalPuzzle.TacticalPuzzleUiRoot.Instance?.StartPuzzleChallenge(puzzleId,false);
        }
        private void HandleWatchTacticalPuzzleSolutionCard(ulong puzzleId)
        {
            if(puzzleId==0ul)return;
            Hide();
            MmorpgClient.UI.Ugui.TacticalPuzzle.TacticalPuzzleUiRoot.EnsureSpawned();
            MmorpgClient.UI.Ugui.TacticalPuzzle.TacticalPuzzleUiRoot.Instance?.WatchSolutionById(puzzleId);
        }
        private void HandleWatchSharedBattleReportCard(ulong shareId)
        {
            if(shareId==0ul)return;
            var reports=BattleReportClient.Instance;
            if(reports==null){State?.Notify(UiText.Get(UiTextIds.UI_SOCIAL_0146));return;}
            if(reports.FetchSharedBattleReplay(shareId)){Hide();State?.Notify(UiText.Get(UiTextIds.UI_SOCIAL_0147));}
            else State?.Notify(UiText.Get(UiTextIds.UI_SOCIAL_0148));
        }
        private void HandleAcceptOpenDuelShareCard(ulong challengeId)
        {
            if(challengeId==0ul)return;
            Hide();
            MiniGameDeepLinkCoordinator.Instance?.QueueOrDispatchIntent(
                new DeepLinkShareIntent(DeepLinkShareKind.OpenDuelInvite, challengeId), allowImmediateRepeat: true);
        }
        private void HandlePasteDeepLinkCode()
        {
            string draft=_composer!=null?_composer.text:null;
            string explicitCode=(!string.IsNullOrWhiteSpace(draft)&&MiniGameDeepLinkModels.TryParseAny(draft,out _))?draft:null;
            if(MiniGameDeepLinkCoordinator.Instance?.TryDispatchFromTextOrClipboard(explicitCode)==true)
                Hide();
        }
        public void Dispose(){State.Changed-=Changed;DisposeFidelityVirtualLists();_messageHeightCache.Clear();Hide();_countdowns.Clear();}
    }
}
