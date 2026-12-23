using System;
using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Game.Social;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Social.SocialUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Social
{
    public sealed partial class SocialWindow
    {
        private void RenderFidelityGroups()
        {
            FText(_fidelityContent,"SocialGroupsHeading",UiText.Get(UiTextIds.UI_SOCIAL_0063),216,166,285,47,30,Jade);
            FText(_fidelityContent,"SocialGroupInfoHeading",UiText.Get(UiTextIds.UI_SOCIAL_0164),1400,166,220,44,29,Jade);
            FImage(_fidelityContent,"list_paper",164,272,404,410);
            var search=FInput(_fidelityContent,"SocialGroupSearch",UiText.Get(UiTextIds.UI_SOCIAL_0065),_groupSearch,208,214,305,45,false,24);
            search.textComponent.fontSize=22;
            if(search.placeholder is TMP_Text searchHint)searchHint.fontSize=22;
            search.onValueChanged.AddListener(value=>{_groupSearch=value;Render();});
            FHit(_fidelityContent,"SocialGroupCreate","",193,692,341,68,ShowCreate,State.IsPreview);
            FText(_fidelityContent,"SocialGroupCreateLabel",UiText.Get(UiTextIds.UI_SOCIAL_0062),348,702,164,46,27,State.IsPreview?Ink:Muted);
            if(!State.IsPreview)
            {
                search.interactable=false;
                FText(_fidelityContent,"SocialGroupsUnavailable",UiText.Get(UiTextIds.UI_SOCIAL_0060),648,381,631,66,34,Jade,align:TextAlignmentOptions.Center);
                FText(_fidelityContent,"SocialGroupsUnavailableCopy",UiText.Get(UiTextIds.UI_SOCIAL_0165),650,453,630,66,25,Muted,true,TextAlignmentOptions.Center);
                return;
            }

            FPageScroll(_fidelityContent,"SocialGroupList",164,272,404,410,out var list);
            var groups=State.Groups.Where(group=>string.IsNullOrEmpty(_groupSearch)||group.Name.Contains(_groupSearch))
                .OrderByDescending(group=>group.Pinned).ThenBy(group=>group.Id).ToArray();
            float y=0;
            foreach(var group in groups)
            {
                var captured=group;
                var row=QdaoUguiFactory.CreateRect("SocialGroupRow_"+group.Id,list,0,y,404,112);
                bool selected=State.SelectedGroupId==group.Id;
                string rowKey=selected?"group_row_selected":"group_row_normal";
                if(!selected&&group==State.Groups.LastOrDefault()&&State.Groups.Count>2&&Resources.Load<Sprite>(FidelityResources+"group_row_lotus")!=null)
                    rowKey="group_row_lotus";
                FImage(row,rowKey,0,0,404,112);
                FText(row,"GroupName",group.Name,116,17,group.Pinned?112:214,39,25,Jade);
                FText(row,"GroupTime",group.Messages.LastOrDefault()?.TimeLabel??"",329,14,65,30,18,Muted,align:TextAlignmentOptions.MidlineRight);
                var last=group.Messages.LastOrDefault();
                string snippet=last==null?UiText.Get(UiTextIds.UI_SOCIAL_0045):UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT,State.Person(last.Sender).Name,last.Text);
                FText(row,"GroupLastMessage",snippet,116,62,274,37,20,Muted);
                if(group.Pinned)FImage(row,"exact_pinned_badge",233,23,57,31).name="GroupPinned";
                if(group.Unread>0)FText(row,"GroupUnread",group.Unread.ToString(),353,53,36,32,20,QdaoUguiTheme.Html("#A95C3E"),align:TextAlignmentOptions.Center);
                FHit(row,"SocialGroupSelect_"+group.Id,"",0,0,404,112,()=>{_forceBottom=true;State.SelectGroup(captured.Id);});
                y+=122;
            }
            if(groups.Length==0)FText(list,"SocialGroupsEmptySearch",UiText.Get(UiTextIds.UI_SOCIAL_0066),20,84,364,102,24,Muted,true,TextAlignmentOptions.Center);
            list.sizeDelta=new Vector2(404,Mathf.Max(410,y));
            var current=State.SelectedGroup;
            if(current==null)
            {
                FText(_fidelityContent,"SocialGroupsEmpty",UiText.Get(UiTextIds.UI_SOCIAL_0069),649,377,628,69,34,Jade,align:TextAlignmentOptions.Center);
                FText(_fidelityContent,"SocialGroupsEmptyCopy",UiText.Get(UiTextIds.UI_SOCIAL_0070),645,448,635,78,25,Muted,true,TextAlignmentOptions.Center);
                return;
            }
            FText(_fidelityContent,"SocialSelectedGroupName",current.Name,725,168,240,43,28,Jade);
            int online=current.Members.Count(id=>State.Person(id).Online);
            FText(_fidelityContent,"SocialSelectedGroupOnline",UiText.Format(UiTextIds.UI_SOCIAL_0166,current.Members.Count,online),964,175,280,30,20,Muted);
            FText(_fidelityContent,"SocialSelectedGroupAnnouncement",UiText.Get(UiTextIds.UI_SOCIAL_0168)+current.Announcement,776,216,527,37,21,Ink);
            FHit(_fidelityContent,"SocialGroupMore","···",1254,164,58,45,ShowEdit,current.Owner==State.PlayerId,30,Jade);
            _chatScroll=FPageScroll(_fidelityContent,"SocialGroupChatScroll",602,273,727,425,out var messages);
            FMessages(messages,current.Messages,727);
            FGroupComposer();

            FHit(_fidelityContent,"SocialGroupEdit",UiText.Get(UiTextIds.UI_SOCIAL_0073),1677,169,74,38,ShowEdit,current.Owner==State.PlayerId,22,Ink);
            FText(_fidelityContent,"GroupNameLabel",UiText.Get(UiTextIds.UI_SOCIAL_0169),1377,224,105,39,23,Ink);
            FText(_fidelityContent,"GroupNameValue",current.Name,1484,224,264,39,24,Jade);
            FText(_fidelityContent,"GroupAnnouncementLabel",UiText.Get(UiTextIds.UI_SOCIAL_0170),1377,272,105,39,23,Ink);
            FText(_fidelityContent,"GroupAnnouncementValue",current.Announcement,1484,272,264,55,22,Ink,true);
            FText(_fidelityContent,"GroupMembersLabel",UiText.Get(UiTextIds.UI_SOCIAL_0171),1377,325,105,39,23,Ink);
            FText(_fidelityContent,"GroupMembersValue",current.Members.Count+"/50",1491,326,234,38,22,Muted);
            FImage(_fidelityContent,"list_paper",1392,359,369,218);
            FPageScroll(_fidelityContent,"SocialGroupMembers",1392,359,369,218,out var members);
            int index=0;
            foreach(ulong id in current.Members)
            {
                var person=State.Person(id);
                float mx=(index%2)*202,my=(index/2)*116;
                FPortrait(members,id,mx,my,94);
                FText(members,"GroupMemberName_"+id,person.Name,mx+104,my+32,94,32,21,Jade);
                FText(members,"GroupMemberStatus_"+id,person.Online?UiText.Get(UiTextIds.UI_JIANGHU_0048):UiText.Get(UiTextIds.UI_JIANGHU_0049),mx+104,my+66,94,28,18,
                    person.Online?QdaoUguiTheme.Html("#2B8A49"):Muted);
                if(id==current.Owner)FImage(members,"exact_owner_plaque",mx+5,my+78,85,30).name="GroupOwner_"+id;
                index++;
            }
            members.sizeDelta=new Vector2(369,Mathf.Max(218,((index+1)/2)*116));
            FText(_fidelityContent,"SocialGroupPinLabel",UiText.Get(UiTextIds.UI_SOCIAL_0172),1437,596,254,40,22,Ink);
            FHit(_fidelityContent,"SocialGroupPin","",1374,589,388,52,()=>State.SetGroupPinned(!current.Pinned));
            FText(_fidelityContent,"SocialGroupAlertsLabel",UiText.Get(UiTextIds.UI_SOCIAL_0173),1437,646,254,40,22,Ink);
            FHit(_fidelityContent,"SocialGroupAlerts","",1374,641,388,51,()=>State.SetGroupAlerts(!current.Alerts));
            if(!current.Pinned)FImage(_fidelityContent,"input_field",1718,602,27,27);
            if(!current.Alerts)FImage(_fidelityContent,"input_field",1718,653,27,27);
            FHit(_fidelityContent,"SocialGroupInvite",UiText.Get(UiTextIds.UI_SOCIAL_0174),1433,702,133,58,ShowInvite,size:26,color:Cream);
            FHit(_fidelityContent,"SocialGroupLeave",UiText.Get(UiTextIds.UI_SOCIAL_0083),1643,702,119,58,ShowLeave,size:25,color:Ink);
        }

        private void FGroupComposer()
        {
            _composer=FInput(_fidelityContent,"SocialComposer",UiText.Get(UiTextIds.UI_SOCIAL_0175),State.SelectedGroup?.Draft,765,711,398,49,true);
            _composer.interactable=State.IsPreview&&State.SelectedGroup!=null;
            _counter=FText(_fidelityContent,"SocialCharacterCount","0/120",1075,683,87,24,16,Muted,align:TextAlignmentOptions.MidlineRight);
            _counter.gameObject.SetActive(false); // The approved group composer has no visible character counter.
            _send=FHit(_fidelityContent,"SocialSend",UiText.Get(UiTextIds.UI_BATTLE_0407),1180,710,141,56,()=>SendComposer(true),size:29,color:Cream);
            FHit(_fidelityContent,"SocialEmoji","",609,709,65,59,ShowEmoji,State.IsPreview);
            FHit(_fidelityContent,"SocialShare","",681,709,65,59,ShowShare,false);
            _composer.onValueChanged.AddListener(value=>{if(State.SelectedGroup!=null)State.SelectedGroup.Draft=value;UpdateComposer(true);});
            var keys=_composer.gameObject.AddComponent<SocialComposerKeyboard>();keys.Field=_composer;keys.Send=()=>SendComposer(true);
            UpdateComposer(true);
        }

        private void RenderFidelityRumors()
        {
            FText(_fidelityContent,"SocialRumorCategoriesHeading",UiText.Get(UiTextIds.UI_SOCIAL_0176),222,131,211,54,34,Jade);
            FText(_fidelityContent,"SocialRumorHeading",UiText.Get(UiTextIds.UI_SOCIAL_0177),515,140,100,43,32,Jade);
            FText(_fidelityContent,"SocialRumorSubheading",UiText.Get(UiTextIds.UI_SOCIAL_0178),619,147,504,33,22,Ink);
            FText(_fidelityContent,"SocialRumorReadonlyNotice",UiText.Get(UiTextIds.UI_SOCIAL_0179),581,192,1078,40,25,Ink);
            FImage(_fidelityContent,"list_paper",484,246,1277,486);
            int filterIndex=0;
            foreach(RumorCategory category in Enum.GetValues(typeof(RumorCategory)))
            {
                var captured=category;
                string label=category==RumorCategory.All?UiText.Get(UiTextIds.UI_SOCIAL_0180):category==RumorCategory.Beast?UiText.Get(UiTextIds.GAME_SOCIAL_0101):category==RumorCategory.Treasure?UiText.Get(UiTextIds.GAME_SOCIAL_0104):UiText.Get(UiTextIds.GAME_SOCIAL_0106);
                float filterY=196+filterIndex*84;
                if(State.RumorFilter!=RumorCategory.All)
                    FImage(_fidelityContent,State.RumorFilter==category?"button_selected":"button_normal",175,filterY,262,70);
                FHit(_fidelityContent,"SocialRumorFilter_"+category,label,258,filterY+5,151,57,
                    ()=>State.FilterRumors(captured,State.RumorSearch),State.IsPreview,29,State.RumorFilter==category?Cream:Ink);
                filterIndex++;
            }
            if(!State.IsPreview)
            {
                FHit(_fidelityContent,"SocialRumorRefresh",UiText.Get(UiTextIds.UI_SOCIAL_0040),1582,147,169,40,null,false,22,Muted);
                FText(_fidelityContent,"SocialRumorUnavailable",UiText.Get(UiTextIds.UI_SOCIAL_0086),694,401,848,69,34,Jade,align:TextAlignmentOptions.Center);
                FText(_fidelityContent,"SocialRumorUnavailableCopy",UiText.Get(UiTextIds.UI_SOCIAL_0181),694,471,848,65,25,Muted,true,TextAlignmentOptions.Center);
                return;
            }
            var search=FInput(_fidelityContent,"SocialRumorSearch",UiText.Get(UiTextIds.UI_SOCIAL_0088),State.RumorSearch,1176,147,385,36,false,40);
            search.textComponent.fontSize=21;
            if(search.placeholder is TMP_Text placeholder)placeholder.fontSize=21;
            search.onValueChanged.AddListener(value=>State.FilterRumors(State.RumorFilter,value));
            var scroll=FPageScroll(_fidelityContent,"SocialRumorScroll",484,246,1277,486,out var content);
            FHit(_fidelityContent,"SocialRumorLatest",UiText.Get(UiTextIds.UI_SOCIAL_0040),1582,147,169,40,()=>scroll.verticalNormalizedPosition=1,size:22,color:Jade);
            float y=0;
            foreach(var rumor in State.FilteredRumors())
            {
                var captured=rumor;
                float height=rumor.Ended?86:129;
                var row=QdaoUguiFactory.CreateRect("SocialRumor_"+rumor.Id,content,0,y,1277,height);
                FImage(row,rumor.Ended?"rumor_row_ended":"rumor_row",0,0,1277,height);
                string category=rumor.Category==RumorCategory.Beast?UiText.Get(UiTextIds.GAME_SOCIAL_0101):rumor.Category==RumorCategory.Treasure?UiText.Get(UiTextIds.GAME_SOCIAL_0104):UiText.Get(UiTextIds.GAME_SOCIAL_0106);
                FText(row,"RumorSeal",UiText.Get(UiTextIds.UI_SOCIAL_0182),19,rumor.Ended?8:16,44,63,25,Cream,align:TextAlignmentOptions.Center);
                FText(row,"RumorTime",FPageTime(rumor.TimeMs),16,rumor.Ended?64:91,74,26,18,Muted,align:TextAlignmentOptions.Center);
                FText(row,"RumorCategory",category,314,8,116,34,21,Ink,align:TextAlignmentOptions.Center);
                string icon=rumor.Ended?"rumor_ended":rumor.Category==RumorCategory.Beast?"rumor_beast":rumor.Category==RumorCategory.Treasure?"rumor_treasure":"rumor_victory";
                FImage(row,icon,rumor.Category==RumorCategory.Victory?108:132,6,
                    rumor.Category==RumorCategory.Victory?205:150,rumor.Ended?73:116);
                string headline=rumor.Text??rumor.Title??UiText.Get(UiTextIds.UI_SOCIAL_0183);
                int split=headline.IndexOfAny(new[]{'，',','});
                if(split>0)headline=headline.Substring(0,split);
                FText(row,"RumorHeadline",headline,452,4,620,38,28,Jade);
                FText(row,"RumorText",rumor.Text,452,42,807,38,23,Ink);
                if(!rumor.Ended)
                {
                    if(!string.IsNullOrEmpty(rumor.Place))
                    {
                        FImage(row,"exact_rumor_location",452,78,258,42);
                        FText(row,"RumorPlace_"+rumor.Id,UiText.Format(UiTextIds.COMMON_NAME_NOTE_FMT,rumor.Place,rumor.Coordinates),501,83,202,33,20,Jade);
                        FHit(row,"SocialRumorLocation_"+rumor.Id,"",452,78,258,42,()=>ShowRumor(captured));
                    }
                    bool numeric=rumor.AppearsAtMs>0;
                    float timerX=string.IsNullOrEmpty(rumor.Place)?452:722;
                    if(numeric)
                    {
                        FImage(row,"exact_countdown_chip",timerX,78,211,42);
                        var timer=FText(row,"SocialRumorArtCountdown_"+rumor.Id,FRumorStateLabel(rumor,true),
                            timerX+118,82,83,34,22,QdaoUguiTheme.Html("#AD2118"));
                        _countdowns.Add(new KeyValuePair<TMP_Text,SocialRumor>(timer,rumor));
                    }
                    else
                    {
                        string notice=FRumorNoticeLabel(rumor);
                        float noticeWidth=Mathf.Clamp(SocialState.TextLength(notice)*22+57,167,418);
                        FImage(row,"exact_notice_chip",452,78,noticeWidth,42);
                        if(!string.IsNullOrEmpty(rumor.Icon))Art(row,rumor.Icon,460,84,29,29,true);
                        FText(row,"RumorRelatedNotice_"+rumor.Id,notice,498,83,noticeWidth-54,34,21,QdaoUguiTheme.Html("#693B16"));
                        FHit(row,"SocialRumorNotice_"+rumor.Id,"",452,78,noticeWidth,42,()=>ShowRumor(captured));
                    }
                }
                string action=rumor.Ended?UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0125):rumor.Category==RumorCategory.Beast?UiText.Get(UiTextIds.UI_SOCIAL_0184):rumor.Category==RumorCategory.Treasure?UiText.Get(UiTextIds.UI_SOCIAL_0185):UiText.Get(UiTextIds.UI_SOCIAL_0186);
                FHit(row,"SocialRumorDetail_"+rumor.Id,action,1082,rumor.Ended?15:55,177,58,
                    ()=>ShowRumor(captured),!rumor.Ended,25,rumor.Ended?Cream:Ink);
                y+=height+5;
            }
            if(y==0)
            {
                FText(content,"SocialRumorEmpty",UiText.Get(UiTextIds.UI_SOCIAL_0089),140,123,990,66,34,Jade,align:TextAlignmentOptions.Center);
                FText(content,"SocialRumorEmptyCopy",UiText.Get(UiTextIds.UI_SOCIAL_0090),140,194,990,62,25,Muted,align:TextAlignmentOptions.Center);
                FImage(content,"button_normal",450,280,370,60);
                FHit(content,"SocialRumorClear",UiText.Get(UiTextIds.UI_SOCIAL_0091),450,280,370,60,()=>State.FilterRumors(RumorCategory.All,""),size:25,color:Ink);
            }
            content.sizeDelta=new Vector2(1277,Mathf.Max(486,y));
            FText(_fidelityContent,"SocialRumorFooter",UiText.Get(UiTextIds.UI_SOCIAL_0187),538,735,672,36,21,Muted);
            _channelClock=FText(_fidelityContent,"SocialChannelClock",UiText.Get(UiTextIds.UI_SOCIAL_0030)+FPageTime(State.NowMs),1550,735,207,36,20,Muted,align:TextAlignmentOptions.MidlineRight);
        }

        private static ScrollRect FPageScroll(UnityEngine.Transform parent,string name,float x,float y,float width,float height,out RectTransform content)
        {
            var rect=QdaoUguiFactory.CreateRect(name,parent,x,y,width,height);
            var hit=rect.gameObject.AddComponent<Image>();hit.color=new Color(1,1,1,.001f);hit.raycastTarget=true;
            var viewport=QdaoUguiFactory.CreateStretch("Viewport",rect,Vector4.zero);viewport.gameObject.AddComponent<RectMask2D>();
            content=QdaoUguiFactory.CreateRect("Content",viewport,0,0,width,height);
            var scroll=rect.gameObject.AddComponent<ScrollRect>();scroll.viewport=viewport;scroll.content=content;
            scroll.horizontal=false;scroll.vertical=true;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=40;
            return scroll;
        }
        private string FRumorNoticeLabel(SocialRumor rumor)
        {
            // Display only related names explicitly present in the actual message text.
            string text=rumor.Text??"";
            string quoted=FQuoted(text,'「','」')??FQuoted(text,'"','"'); // 英文文案的引号是直引号
            if(quoted!=null)return quoted;
            if(rumor.Category==RumorCategory.Victory)
            {
                string marker=UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0008);
                int start=text.IndexOf(marker,StringComparison.Ordinal);
                if(start>=0)
                {
                    start+=marker.Length;
                    int end=text.IndexOfAny(new[]{'，','。',',','！','!'},start);
                    if(end>start)return text.Substring(start,end-start);
                }
            }
            return FRumorStateLabel(rumor);
        }
        private static string FQuoted(string text,char open,char close)
        {
            int start=text.IndexOf(open);
            int end=start>=0?text.IndexOf(close,start+1):-1;
            return end>start+1?text.Substring(start+1,end-start-1):null;
        }
        private string FRumorStateLabel(SocialRumor rumor,bool numeric=false)
        {
            if(numeric&&!rumor.Ended&&rumor.AppearsAtMs>0)
            {
                long seconds=Math.Max(0,(rumor.AppearsAtMs-State.NowMs+999)/1000);
                return (seconds/60).ToString("00")+":"+(seconds%60).ToString("00");
            }
            // Icons are source sprites; native text never depends on unavailable symbol glyphs.
            return rumor.StateLabel(State.NowMs).TrimStart('\u2713','\u25F7',' ');
        }
        private static string FPageTime(long milliseconds)
        {
            try{return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).ToLocalTime().ToString("HH:mm");}
            catch{return UiText.Get(UiTextIds.GAME_SOCIAL_0044);}
        }
    }
}
