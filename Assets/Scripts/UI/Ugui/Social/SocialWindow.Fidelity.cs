using System;
using System.Collections.Generic;
using MmorpgClient.Game.Social;
using MmorpgClient.Game.TacticalPuzzle;
using MmorpgClient.Game.TrialJournal;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Social.SocialUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Social
{
    public sealed partial class SocialWindow
    {
        private const string FidelityResources = "UI/Ugui/SocialV1/Fidelity20261016/";
        private RectTransform _fidelityRoot, _fidelityContent;
        private CanvasGroup _fidelityControls;
        private Image _fidelitySkin;
        private TMP_Text _fidelityStatus;
        private readonly Dictionary<SocialPage,Button> _fidelityTabs = new();

        private void RenderFidelityPage()
        {
            if (_fidelityRoot == null)
            {
                _fidelityRoot = QdaoUguiFactory.CreateCenteredRect("SocialDesign1931", _root, 1931, 814);
                _fidelityRoot.localScale = UnityEngine.Vector3.one * (2560f / 1931f);
                _fidelityControls = _fidelityRoot.gameObject.AddComponent<CanvasGroup>();
                Tweening.UiInteractiveFeedback.AttachPopupReveal(_fidelityRoot);
                _fidelitySkin = FImage(_fidelityRoot, "world_skin", 0, 0, 1931, 814);
                _fidelityContent = QdaoUguiFactory.CreateRect("SocialNativeContent", _fidelityRoot, 0, 0, 1931, 814);
            }
            _frame.gameObject.SetActive(false);
            _fidelityRoot.gameObject.SetActive(true);
            Clear(_fidelityContent); _fidelityTabs.Clear();
            _fidelitySkin.sprite = QdaoUguiTheme.RequireSprite(FidelityResources +
                (State.Page == SocialPage.Groups ? "groups_skin" : State.Page == SocialPage.Rumor ? "rumor_skin" : "world_skin"));
            // 去底后的三套皮肤已含透明太极标题牌，改用原生中文标题避免旧 exact_title 顶部的蓝天矩形露底。
            FText(_fidelityContent, "SocialTitle", UiText.Get(UiTextIds.UI_SOCIAL_0152), 816, 34, 290, 50, 38, Cream, align: TextAlignmentOptions.Center);
            float[] tx = { 677, 873, 1074 };
            int n = 0;
            foreach (SocialPage page in Enum.GetValues(typeof(SocialPage)))
            {
                var selected = page;
                _fidelityTabs[page] = FHit(_fidelityContent,"SocialTab_"+page,PageName(page),tx[n++],90,182,47,
                    () => Show(selected),size:27,color:State.Page==page?Cream:Ink);
            }
            FHit(_fidelityContent,"SocialClose","",1753,51,75,73,Hide);
            var friend=FHit(_fidelityContent,"SocialFriendRequests","",1590,94,145,38,
                () => FriendRequestsRequested?.Invoke(),!State.IsPreview);
            FText(friend.transform,"Label",UiText.Get(UiTextIds.UI_GUILD_0281),56,0,72,38,22,Ink,align:TextAlignmentOptions.Center);
            if(State.Page==SocialPage.World)RenderFidelityWorld();
            else if(State.Page==SocialPage.Groups)RenderFidelityGroups();
            else RenderFidelityRumors();
            // Operational feedback is independent of the art and stays outside
            // message text. Production data never comes from the design bitmap.
            _fidelityStatus=FText(_fidelityContent,"SocialStatus",State.Status,500,780,1245,24,14,Muted);
        }

        private Button ActivePageTab(SocialPage page) => _fidelityTabs.TryGetValue(page,out var tab) ? tab : _tabs[page];
        private Image FImage(UnityEngine.Transform parent,string key,float x,float y,float w,float h)
        {
            var image=QdaoUguiFactory.CreateImage(key,parent,x,y,w,h,QdaoUguiTheme.RequireSprite(FidelityResources+key));
            image.type=image.sprite.border.sqrMagnitude>0?Image.Type.Sliced:Image.Type.Simple;
            return image;
        }
        private TMP_Text FText(UnityEngine.Transform parent,string name,string value,float x,float y,float w,float h,
            float size=22,Color? color=null,bool wrap=false,TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft)
        {
            var ink=QdaoUguiTheme.Html("#16382A");
            var resolved=color??ink;
            if(resolved==Ink)resolved=ink;
            else if(resolved==Jade)resolved=QdaoUguiTheme.Html("#153F2E");
            else if(resolved==Muted)resolved=QdaoUguiTheme.Html("#675E48");
            var text=QdaoUguiFactory.CreateText(name,parent,x,y,w,h,value,size,resolved,align);
            text.richText=false;
            if(size>=24) QdaoUguiTheme.ApplyTypography(text, resolved.r+resolved.g>1.4f ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            else QdaoUguiTheme.ApplyTypographyAuto(text);
            text.textWrappingMode=wrap?TextWrappingModes.Normal:TextWrappingModes.NoWrap;
            text.overflowMode=TextOverflowModes.Ellipsis;
            return text;
        }
        private Button FHit(UnityEngine.Transform parent,string name,string label,float x,float y,float w,float h,
            Action clicked,bool enabled=true,float size=24,Color? color=null)
        {
            var button=QdaoUguiFactory.CreateHitButton(name,parent,x,y,w,h);
            button.interactable=enabled;button.navigation=new Navigation{mode=Navigation.Mode.Automatic};
            if(clicked!=null)button.onClick.AddListener(()=>clicked());
            if(!string.IsNullOrEmpty(label))FText(button.transform,"Label",label,0,0,w,h,size,color,align:TextAlignmentOptions.Center);
            return button;
        }
        private TMP_InputField FInput(UnityEngine.Transform parent,string name,string hint,string value,
            float x,float y,float w,float h,bool multiline=false,int limit=0)
        {
            var input=QdaoUguiFactory.CreateInputField(name,parent,x,y,w,h,hint,limit);
            input.lineType=multiline?TMP_InputField.LineType.MultiLineNewline:TMP_InputField.LineType.SingleLine;
            input.textComponent.fontSize=24;
            input.textComponent.color=Ink;input.textComponent.richText=false;
            input.textComponent.textWrappingMode=multiline?TextWrappingModes.Normal:TextWrappingModes.NoWrap;
            input.textComponent.alignment=multiline?TextAlignmentOptions.TopLeft:TextAlignmentOptions.MidlineLeft;
            QdaoUguiTheme.ApplyTypographyAuto(input.textComponent);
            if(input.placeholder is TMP_Text hintText){hintText.fontSize=24;hintText.color=Muted;hintText.richText=false;QdaoUguiTheme.ApplyTypographyAuto(hintText);}
            input.SetTextWithoutNotify(value??"");return input;
        }
        private void FPortrait(UnityEngine.Transform parent,ulong id,float x,float y,float size)
        {
            var person=State.Person(id);
            if(State.IsPreview)
                FImage(parent,"portrait_"+Mathf.Clamp((int)id,1,5),x,y,size,size).preserveAspect=true;
            else
            {
                // The chat protocol does not carry a profession or portrait.
                // Do not assign an invented identity to a live player.
                var image=QdaoUguiFactory.CreateImage("UnknownPortrait",parent,x,y,size,size,
                    QdaoUguiTheme.RequireSprite(QdaoUguiTheme.StatusDotSpritePath));
                image.color=QdaoUguiTheme.Html("#ECE7D6");
                FImage(parent,"portrait_frame",x,y,size,size);
                FText(parent,"UnknownPortraitLabel",UiText.Get(UiTextIds.UI_ATTRIBUTE_0050),x,y,size,size,size*.24f,Muted,align:TextAlignmentOptions.Center);
            }
            FHit(parent,"SocialPortrait_"+id+"Button","",x,y,size,size,()=>ShowProfile(id));
        }
        private void FMessages(RectTransform content,IReadOnlyList<SocialMessage> messages,float width)
        {
            float y=4;
            foreach(var message in messages)
            {
                bool self=message.Sender==State.PlayerId;
                var person=State.Person(message.Sender);
                bool hasTrialCard=TrialJournalModels.TryParseChallengeCardId(message.Text,out ulong trialCardId);
                ulong puzzleCardId=0ul;
                bool hasPuzzleCard=!hasTrialCard&&TacticalPuzzleModels.TryParsePuzzleCardId(message.Text,out puzzleCardId);
                string displayText=hasTrialCard
                    ? TrialJournalModels.StripChallengeCardTag(message.Text)
                    : (hasPuzzleCard ? TacticalPuzzleModels.StripPuzzleCardTag(message.Text) : message.Text);
                if(hasTrialCard&&string.IsNullOrEmpty(displayText))displayText=UiText.Get(UiTextIds.UI_SOCIAL_0048);
                else if(hasPuzzleCard&&string.IsNullOrEmpty(displayText))displayText=UiText.Get(UiTextIds.UI_SOCIAL_0153);
                float bubble=Mathf.Min(width-126,Mathf.Max(220,SocialState.TextLength(displayText)*23f+36));
                if(hasTrialCard||hasPuzzleCard)bubble=Mathf.Max(bubble,430);
                else if(!string.IsNullOrEmpty(message.Card))bubble=Mathf.Max(bubble,350);
                var probe=FText(content,"Measure",displayText,0,0,bubble-32,100,24,wrap:true);
                float textHeight=Mathf.Max(32,probe.GetPreferredValues(displayText,bubble-32,float.PositiveInfinity).y);
                probe.gameObject.SetActive(false);
                if(Application.isPlaying)UnityEngine.Object.Destroy(probe.gameObject);else UnityEngine.Object.DestroyImmediate(probe.gameObject);
                float cardHeight=(hasTrialCard||hasPuzzleCard)?72:(string.IsNullOrEmpty(message.Card)?0:message.Card=="bamboo"?61:86);
                float rowHeight=Mathf.Max(98,39+textHeight+cardHeight+18);
                var row=QdaoUguiFactory.CreateRect("SocialMessage_"+message.Id,content,0,y,width,rowHeight);
                float avatarX=self?width-100:0, bubbleX=self?width-116-bubble:117;
                FPortrait(row,message.Sender,avatarX,0,98);
                float nameWidth=Mathf.Min(Mathf.Max(80,SocialState.TextLength(person.Name)*23),bubble-90);
                FText(row,"Sender",person.Name,bubbleX,0,nameWidth,32,23,Jade);
                float levelWidth=bubble-85-nameWidth-14;
                if(person.Level>0&&levelWidth>=65)FText(row,"Level",person.Level+UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0008)+(levelWidth>=160?" · "+(person.Title??""):""),bubbleX+nameWidth+14,0,levelWidth,32,18,Muted);
                bool canReport=!self&&!message.Local&&!State.IsPreview&&message.TimeMs>0&&State.Page==SocialPage.World;
                FText(row,"Time",message.TimeLabel,bubbleX+bubble-(canReport?135:75),0,75,32,17,Muted,align:TextAlignmentOptions.MidlineRight);
                if(canReport)
                {
                    var capturedMsg=message;
                    FHit(row,"SocialReport_"+message.Id,UiText.Get(UiTextIds.UI_SOCIAL_0154),bubbleX+bubble-54,0,54,32,()=>ShowReportModal(State.Channel,capturedMsg),size:17,color:Muted);
                }
                var bubbleSkin = message.BubbleSkinId != 0u
                    ? MmorpgClient.UI.Ugui.Gameplay.AppearanceUiArt.LoadShowcaseById(message.BubbleSkinId)
                    : null;
                var paper = bubbleSkin != null
                    ? QdaoUguiFactory.CreateImage("SocialBubbleSkin_" + message.Id, row, bubbleX, 34, bubble, textHeight + 14 + cardHeight, bubbleSkin)
                    : FImage(row, "message_bubble", bubbleX, 34, bubble, textHeight + 14 + cardHeight);
                if (bubbleSkin != null)
                {
                    paper.type = bubbleSkin.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                    paper.color = Color.white;
                }
                else if (self)
                {
                    paper.color = QdaoUguiTheme.Html("#E0EFD5");
                    paper.rectTransform.localScale = new UnityEngine.Vector3(-1, 1, 1);
                    paper.rectTransform.anchoredPosition += new Vector2(bubble, 0);
                }
                FText(row,"MessageText",displayText,bubbleX+18,39,bubble-36,textHeight+4,24,Ink,true,TextAlignmentOptions.TopLeft);
                var shareCardSkin = message.ShareCardSkinId != 0u
                    ? MmorpgClient.UI.Ugui.Gameplay.AppearanceUiArt.LoadShowcaseById(message.ShareCardSkinId)
                    : null;
                if(hasTrialCard)
                {
                    ulong capturedCardId=trialCardId;
                    float cardY=43+textHeight;
                    var v3Panel=shareCardSkin??Resources.Load<Sprite>("UI/Ugui/TrialJournalV3/challenge_card_panel");
                    if(v3Panel!=null)
                    {
                        var cardBg=QdaoUguiFactory.CreateImage("SocialTrialCardBg_"+message.Id,row,bubbleX+14,cardY,bubble-28,56,v3Panel);
                        cardBg.type=v3Panel.border.sqrMagnitude>0?Image.Type.Sliced:Image.Type.Simple;
                    }
                    else
                    {
                        FImage(row,"exact_location_card",bubbleX+14,cardY,bubble-28,56);
                    }
                    var replaySprite=Resources.Load<Sprite>("UI/Ugui/TrialJournalV3/btn_watch_replay")??Load("button_secondary");
                    var replayBg=QdaoUguiFactory.CreateImage("SocialTrialReplayBg_"+message.Id,row,bubbleX+24,cardY+6,148,44,replaySprite);
                    replayBg.type=replaySprite.border.sqrMagnitude>0?Image.Type.Sliced:Image.Type.Simple;
                    var replayBtn=FHit(row,"SocialTrialReplay_"+message.Id,UiText.Get(UiTextIds.UI_SOCIAL_0050),bubbleX+24,cardY+6,148,44,
                        ()=>HandleWatchSharedTrialReplay(capturedCardId),!State.IsPreview,size:20,color:Ink);
                    replayBtn.targetGraphic=replayBg;

                    var acceptSprite=Resources.Load<Sprite>("UI/Ugui/TrialJournalV3/btn_accept_challenge")??Load("button_primary");
                    var acceptBg=QdaoUguiFactory.CreateImage("SocialTrialChallengeBg_"+message.Id,row,bubbleX+184,cardY+6,184,44,acceptSprite);
                    acceptBg.type=acceptSprite.border.sqrMagnitude>0?Image.Type.Sliced:Image.Type.Simple;
                    var acceptBtn=FHit(row,"SocialTrialChallenge_"+message.Id,UiText.Get(UiTextIds.UI_SOCIAL_0051),bubbleX+184,cardY+6,184,44,
                        ()=>HandleAcceptTrialChallengeCard(capturedCardId),!State.IsPreview,size:20,color:Cream);
                    acceptBtn.targetGraphic=acceptBg;
                }
                else if(hasPuzzleCard)
                {
                    ulong capturedPuzzleId=puzzleCardId;
                    float cardY=43+textHeight;
                    var puzzleCardBg=shareCardSkin??Resources.Load<Sprite>("UI/Ugui/TacticalPuzzleV1/puzzle_chat_card_bg");
                    if(puzzleCardBg!=null)
                    {
                        var cardBg=QdaoUguiFactory.CreateImage("SocialPuzzleCardBg_"+message.Id,row,bubbleX+14,cardY,bubble-28,64,puzzleCardBg);
                        cardBg.type=puzzleCardBg.border.sqrMagnitude>0?Image.Type.Sliced:Image.Type.Simple;
                    }
                    else
                    {
                        FImage(row,"exact_location_card",bubbleX+14,cardY,bubble-28,64);
                    }
                    var puzzleIcon=Resources.Load<Sprite>("UI/Ugui/TacticalPuzzleV1/hud_entry_puzzle");
                    if(puzzleIcon!=null)
                    {
                        var ic=QdaoUguiFactory.CreateImage("SocialPuzzleIcon_"+message.Id,row,bubbleX+24,cardY+12,40,40,puzzleIcon);
                        ic.preserveAspect=true;
                    }
                    var solSprite=Load("button_secondary");
                    var solBg=QdaoUguiFactory.CreateImage("SocialPuzzleSolBg_"+message.Id,row,bubbleX+74,cardY+10,148,44,solSprite);
                    solBg.type=solSprite!=null&&solSprite.border.sqrMagnitude>0?Image.Type.Sliced:Image.Type.Simple;
                    var solBtn=FHit(row,"SocialPuzzleSol_"+message.Id,UiText.Get(UiTextIds.UI_SOCIAL_0155),bubbleX+74,cardY+10,148,44,
                        ()=>HandleWatchTacticalPuzzleSolutionCard(capturedPuzzleId),!State.IsPreview,size:19,color:Ink);
                    solBtn.targetGraphic=solBg;

                    var chalSprite=Load("button_primary");
                    var chalBg=QdaoUguiFactory.CreateImage("SocialPuzzleChalBg_"+message.Id,row,bubbleX+232,cardY+10,164,44,chalSprite);
                    chalBg.type=chalSprite!=null&&chalSprite.border.sqrMagnitude>0?Image.Type.Sliced:Image.Type.Simple;
                    var chalBtn=FHit(row,"SocialPuzzleChal_"+message.Id,UiText.Get(UiTextIds.UI_SOCIAL_0156),bubbleX+232,cardY+10,164,44,
                        ()=>HandleChallengeTacticalPuzzleCard(capturedPuzzleId),!State.IsPreview,size:19,color:Cream);
                    chalBtn.targetGraphic=chalBg;
                }
                else if(cardHeight>0)
                {
                    var card=message.Card;
                    float cardY=43+textHeight;
                    if(card=="bamboo")
                    {
                        FImage(row,"exact_location_card",bubbleX+16,cardY,296,47);
                        FText(row,"SocialCardLabel_"+message.Id,UiText.Get(UiTextIds.UI_SOCIAL_0053),bubbleX+68,cardY+6,214,35,21,Ink);
                        FHit(row,"SocialCard_"+message.Id,"",bubbleX+16,cardY,296,47,()=>ShowCard(card));
                    }
                    else
                    {
                        FImage(row,"exact_item_card",bubbleX+16,cardY,251,78);
                        Art(row,card=="talisman"?"icon-talisman":"round_badge_taiji",bubbleX+26,cardY+10,62,59,true);
                        FText(row,"SocialCardLabel_"+message.Id,card=="talisman"?UiText.Get(UiTextIds.UI_SOCIAL_0101):UiText.Get(UiTextIds.UI_SOCIAL_0102),bubbleX+104,cardY+8,132,33,22,Ink);
                        FHit(row,"SocialCard_"+message.Id,"",bubbleX+16,cardY,251,78,()=>ShowCard(card));
                    }
                }
                y+=rowHeight+10;
            }
            if(messages.Count==0)
                FText(content,"SocialEmptyMessages",UiText.Get(UiTextIds.UI_SOCIAL_0045),40,160,width-80,60,28,Muted,align:TextAlignmentOptions.Center);
            content.sizeDelta=new Vector2(width,Mathf.Max(content.parent is RectTransform rect?rect.rect.height:490,y));
        }
        private void RenderFidelityWorld()
        {
            FText(_fidelityContent,"ChannelHeading",UiText.Get(UiTextIds.UI_SOCIAL_0157),184,134,251,52,34,Jade,align:TextAlignmentOptions.Center);
            FText(_fidelityContent,"WorldHeading",SocialState.ChannelName(State.Channel)+UiText.Get(UiTextIds.UI_SOCIAL_0158),506,143,169,45,30,Jade);
            FText(_fidelityContent,"WorldDescription",UiText.Get(UiTextIds.UI_SOCIAL_0159),667,149,680,36,22,Jade);
            FText(_fidelityContent,"CommunityNotice",UiText.Get(UiTextIds.UI_SOCIAL_0160),184,703,247,50,22,Ink,align:TextAlignmentOptions.Center);
            int index=0;
            foreach(var channel in SocialState.ChatChannels)
            {
                var captured=channel;
                FHit(_fidelityContent,"SocialChannel_"+channel,SocialState.ChannelName(channel),269,197+index*84,130,65,()=>
                { _forceBottom=true;State.SelectChannel(captured);if(!State.IsPreview&&State.Supports(captured))RefreshRequested?.Invoke(captured); },
                    size:34,color:State.Channel==channel?Cream:Ink);
                index++;
            }
            if(!State.Supports(State.Channel))
            {
                FText(_fidelityContent,"SocialUnavailable",UiText.Get(UiTextIds.UI_SOCIAL_0161),650,360,900,130,30,Muted,true,TextAlignmentOptions.Center);
                return;
            }
            _chatScroll=Scroll(_fidelityContent,"SocialChatScroll",504,198,1240,492,out var content);
            FMessages(content,State.Messages(State.Channel),1224);
            _chatScroll.onValueChanged.AddListener(_=>UpdateLatest());
            var latest=FHit(_fidelityContent,"SocialLatest",UiText.Get(UiTextIds.UI_SOCIAL_0042),1575,151,123,38,()=>
            { _chatScroll.verticalNormalizedPosition=0;State.MarkRead(State.Channel);UpdateLatest();
                if(!State.IsPreview&&State.IsReady&&!State.Busy&&!State.RequiresReconnect)RefreshRequested?.Invoke(State.Channel); },size:22);
            _latestLabel=latest.GetComponentInChildren<TMP_Text>();
            FHit(_fidelityContent,"SocialRefresh","",1690,151,56,38,()=>RefreshRequested?.Invoke(State.Channel),
                !State.IsPreview&&State.IsReady&&!State.Busy&&!State.RequiresReconnect);
            _composer=FInput(_fidelityContent,"SocialComposer",UiText.Get(UiTextIds.UI_SOCIAL_0162)+SocialState.ChannelName(State.Channel)+UiText.Get(UiTextIds.UI_SOCIAL_0163),State.Draft(State.Channel),
                680,708,727,50,true);
            _composer.interactable=State.CanSend(State.Channel);
            _counter=FText(_fidelityContent,"SocialCharacterCount","0/120",1415,713,87,43,22,Muted,align:TextAlignmentOptions.MidlineRight);
            var sendArt=FImage(_fidelityContent,"send_button",1535,701,220,68);
            _send=FHit(_fidelityContent,"SocialSend",UiText.Get(UiTextIds.UI_BATTLE_0407),1535,701,220,68,()=>SendComposer(false),size:34,color:Cream);
            _send.targetGraphic=sendArt;
            FHit(_fidelityContent,"SocialEmoji","",491,701,72,68,ShowEmoji,State.CanSend(State.Channel));
            FHit(_fidelityContent,"SocialShare","",577,701,72,68,ShowShare,State.IsPreview);
            _composer.onValueChanged.AddListener(value=>{State.SetDraft(State.Channel,value);UpdateComposer(false);});
            var keys=_composer.gameObject.AddComponent<SocialComposerKeyboard>();keys.Field=_composer;keys.Send=()=>SendComposer(false);
            UpdateComposer(false);
        }
    }
}
