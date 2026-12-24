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
            // 三栏金线宣纸卡（还原 groups_skin 左群列 / 中群聊 / 右群信息）
            FImage(_fidelityContent, "inner_card", 154f, 154f, 424f, 608f).raycastTarget = false;
            FImage(_fidelityContent, "inner_card", 590f, 154f, 750f, 608f).raycastTarget = false;
            FImage(_fidelityContent, "inner_card", 1352f, 154f, 424f, 608f).raycastTarget = false;

            var leftHead = FImage(_fidelityContent, "section_plaque", 174f, 162f, 240f, 42f);
            leftHead.raycastTarget = false;
            FText(_fidelityContent,"SocialGroupsHeading",UiText.Get(UiTextIds.UI_SOCIAL_0063),184,162,220,42,24,Cream,align:TextAlignmentOptions.Center);

            var rightHead = FImage(_fidelityContent, "section_plaque", 1372f, 162f, 224f, 42f);
            rightHead.raycastTarget = false;
            FText(_fidelityContent,"SocialGroupInfoHeading",UiText.Get(UiTextIds.UI_SOCIAL_0164),1382,162,204,42,23,Cream,align:TextAlignmentOptions.Center);

            FImage(_fidelityContent,"list_paper",168,268,396,412).raycastTarget = false;
            var search=FInput(_fidelityContent,"SocialGroupSearch",UiText.Get(UiTextIds.UI_SOCIAL_0065),_groupSearch,186,214,358,42,false,24);
            search.textComponent.fontSize=21;
            if(search.placeholder is TMP_Text searchHint)searchHint.fontSize=21;
            search.onValueChanged.AddListener(value=>{_groupSearch=value;Render();});

            FPillButton(_fidelityContent, "SocialGroupCreate", "+ " + UiText.Get(UiTextIds.UI_SOCIAL_0062),
                186f, 692f, 360f, 54f, ShowCreate, primary: false, enabled: State.IsPreview, size: 24f);
            if(!State.IsPreview)
            {
                search.interactable=false;
                FImage(_fidelityContent, "row_selected", 626f, 356f, 678f, 178f).raycastTarget = false;
                FText(_fidelityContent,"SocialGroupsUnavailable",UiText.Get(UiTextIds.UI_SOCIAL_0060),648,376,634,64,31,Jade,align:TextAlignmentOptions.Center);
                FText(_fidelityContent,"SocialGroupsUnavailableCopy",UiText.Get(UiTextIds.UI_SOCIAL_0165),650,446,630,66,22,Muted,true,TextAlignmentOptions.Center);
                return;
            }

            var groupScroll=FPageScroll(_fidelityContent,"SocialGroupList",168,268,396,412,out var list);
            var groups=State.Groups.Where(group=>string.IsNullOrEmpty(_groupSearch)||group.Name.Contains(_groupSearch))
                .OrderByDescending(group=>group.Pinned).ThenBy(group=>group.Id).ToArray();
            if(groups.Length==0)
            {
                FText(list,"SocialGroupsEmptySearch",UiText.Get(UiTextIds.UI_SOCIAL_0066),20,84,356,102,23,Muted,true,TextAlignmentOptions.Center);
                list.sizeDelta=new Vector2(396,412);
            }
            else
            {
                bool hasLotusRow=State.Groups.Count>2&&Resources.Load<Sprite>(FidelityResources+"group_row_lotus")!=null;
                var lastGlobalGroup=State.Groups.LastOrDefault();
                _groupListVirtual=new VirtualDynamicList(groupScroll,list);
                _groupListVirtual.SetFixed(groups.Length,112f,10f,0f,10f,396f,412f,(rowRoot,idx)=>
                {
                    var group=groups[idx];
                    var row=QdaoUguiFactory.CreateRect("SocialGroupRow_"+group.Id,rowRoot,0,0,396,112);
                    bool selected=State.SelectedGroupId==group.Id;
                    string rowKey=selected?"group_row_selected":"group_row_normal";
                    if(!selected&&group==lastGlobalGroup&&hasLotusRow) rowKey="group_row_lotus";
                    FImage(row,rowKey,0,0,396,112);
                    FText(row,"GroupName",group.Name,22,16,group.Pinned?196:286,38,24,Jade);
                    var last=group.Messages.LastOrDefault();
                    FText(row,"GroupTime",last?.TimeLabel??"",318,14,64,30,17,Muted,align:TextAlignmentOptions.MidlineRight);
                    string snippet=last==null?UiText.Get(UiTextIds.UI_SOCIAL_0045):UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT,State.Person(last.Sender).Name,last.Text);
                    FText(row,"GroupLastMessage",snippet,22,60,318,36,19,Muted);
                    if(group.Pinned)FImage(row,"exact_pinned_badge",228,20,57,31).name="GroupPinned";
                    if(group.Unread>0)FText(row,"GroupUnread",group.Unread.ToString(),346,54,36,32,19,QdaoUguiTheme.Html("#A95C3E"),align:TextAlignmentOptions.Center);
                    FHit(row,"SocialGroupSelect_"+group.Id,"",0,0,396,112,()=>{_forceBottom=true;State.SelectGroup(group.Id);});
                });
            }
            var current=State.SelectedGroup;
            if(current==null)
            {
                FText(_fidelityContent,"SocialGroupsEmpty",UiText.Get(UiTextIds.UI_SOCIAL_0069),649,377,628,69,32,Jade,align:TextAlignmentOptions.Center);
                FText(_fidelityContent,"SocialGroupsEmptyCopy",UiText.Get(UiTextIds.UI_SOCIAL_0070),645,448,635,78,23,Muted,true,TextAlignmentOptions.Center);
                return;
            }
            FText(_fidelityContent,"SocialSelectedGroupName",current.Name,610,164,280,42,27,Jade);
            int online=current.Members.Count(id=>State.Person(id).Online);
            FText(_fidelityContent,"SocialSelectedGroupOnline",UiText.Format(UiTextIds.UI_SOCIAL_0166,current.Members.Count,online),900,170,290,32,19,Muted);
            FImage(_fidelityContent, "row_selected", 604f, 212f, 722f, 44f).raycastTarget = false;
            FText(_fidelityContent,"SocialSelectedGroupAnnouncement",UiText.Get(UiTextIds.UI_SOCIAL_0168)+current.Announcement,620,215,690,38,20,Ink);
            FPillButton(_fidelityContent,"SocialGroupMore","···",1254,164,68,40,ShowEdit,primary:false,enabled:current.Owner==State.PlayerId,size:24f);
            FHairline(_fidelityContent, "GroupComposerTopRule", 604f, 688f, 722f);
            _chatScroll=FPageScroll(_fidelityContent,"SocialGroupChatScroll",604,264,722,418,out var messages);
            FMessages(_chatScroll,messages,current.Messages,722);
            FGroupComposer();

            FPillButton(_fidelityContent,"SocialGroupEdit",UiText.Get(UiTextIds.UI_SOCIAL_0073),1670,164,88,40,ShowEdit,primary:false,enabled:current.Owner==State.PlayerId,size:20f);
            FText(_fidelityContent,"GroupNameLabel",UiText.Get(UiTextIds.UI_SOCIAL_0169),1374,218,105,36,21,Muted);
            FText(_fidelityContent,"GroupNameValue",current.Name,1482,218,274,36,22,Jade);
            FHairline(_fidelityContent, "GroupInfoRule1", 1372f, 258f, 384f);
            FText(_fidelityContent,"GroupAnnouncementLabel",UiText.Get(UiTextIds.UI_SOCIAL_0170),1374,264,105,36,21,Muted);
            FText(_fidelityContent,"GroupAnnouncementValue",current.Announcement,1482,264,274,52,20,Ink,true);
            FHairline(_fidelityContent, "GroupInfoRule2", 1372f, 320f, 384f);
            FText(_fidelityContent,"GroupMembersLabel",UiText.Get(UiTextIds.UI_SOCIAL_0171),1374,324,105,34,21,Muted);
            FText(_fidelityContent,"GroupMembersValue",current.Members.Count+"/50",1482,324,234,34,20,Muted);
            FImage(_fidelityContent,"list_paper",1374,360,382,216).raycastTarget = false;
            var memberScroll=FPageScroll(_fidelityContent,"SocialGroupMembers",1374,360,382,216,out var members);
            var memberIds=current.Members;
            int memberRows=(memberIds.Count+1)/2;
            _groupMembersVirtual=new VirtualDynamicList(memberScroll,members);
            _groupMembersVirtual.SetFixed(memberRows,112f,0f,0f,0f,382f,216f,(rowRoot,rowIndex)=>
            {
                for(int col=0;col<2;col++)
                {
                    int idx=rowIndex*2+col;
                    if(idx>=memberIds.Count)break;
                    ulong id=memberIds[idx];
                    var person=State.Person(id);
                    float mx=col*190f + 4f;
                    FPortrait(rowRoot,id,mx,4f,88);
                    FText(rowRoot,"GroupMemberName_"+id,person.Name,mx+94,26,92,32,20,Jade);
                    FText(rowRoot,"GroupMemberStatus_"+id,person.Online?UiText.Get(UiTextIds.UI_JIANGHU_0048):UiText.Get(UiTextIds.UI_JIANGHU_0049),mx+94,58,92,26,17,
                        person.Online?QdaoUguiTheme.Html("#2B8A49"):Muted);
                    if(id==current.Owner)FImage(rowRoot,"exact_owner_plaque",mx+3,72,82,28).name="GroupOwner_"+id;
                }
            });
            FImage(_fidelityContent, "inner_card", 1374f, 586f, 382f, 46f).raycastTarget = false;
            FText(_fidelityContent,"SocialGroupPinLabel",UiText.Get(UiTextIds.UI_SOCIAL_0172),1392,589,280,40,21,Ink);
            Gameplay.EquipUiSkin.Art(_fidelityContent, current.Pinned ? "checkbox_on" : "checkbox_off", 1712f, 595f, 28f, 28f, Gold).raycastTarget = false;
            FHit(_fidelityContent,"SocialGroupPin","",1374,586,382,46,()=>State.SetGroupPinned(!current.Pinned));

            FImage(_fidelityContent, "inner_card", 1374f, 638f, 382f, 46f).raycastTarget = false;
            FText(_fidelityContent,"SocialGroupAlertsLabel",UiText.Get(UiTextIds.UI_SOCIAL_0173),1392,641,280,40,21,Ink);
            Gameplay.EquipUiSkin.Art(_fidelityContent, current.Alerts ? "checkbox_on" : "checkbox_off", 1712f, 647f, 28f, 28f, Gold).raycastTarget = false;
            FHit(_fidelityContent,"SocialGroupAlerts","",1374,638,382,46,()=>State.SetGroupAlerts(!current.Alerts));

            FPillButton(_fidelityContent,"SocialGroupInvite",UiText.Get(UiTextIds.UI_SOCIAL_0174),1374,694,198,54,ShowInvite,primary:true,size:24f);
            FPillButton(_fidelityContent,"SocialGroupLeave",UiText.Get(UiTextIds.UI_SOCIAL_0083),1584,694,172,54,ShowLeave,primary:false,size:23f);
        }

        private void FGroupComposer()
        {
            FPillButton(_fidelityContent,"SocialEmoji",UiText.Get(UiTextIds.UI_SOCIAL_0057),604,696,74,50,ShowEmoji,primary:false,enabled:State.IsPreview,size:19f);
            FPillButton(_fidelityContent,"SocialShare",UiText.Get(UiTextIds.UI_GAMEPLAY_0317),684,696,74,50,ShowShare,primary:false,enabled:false,size:19f);
            _composer=FInput(_fidelityContent,"SocialComposer",UiText.Get(UiTextIds.UI_SOCIAL_0175),State.SelectedGroup?.Draft,780,700,384,42,true);
            _composer.interactable=State.IsPreview&&State.SelectedGroup!=null;
            _counter=FText(_fidelityContent,"SocialCharacterCount","0/120",1075,683,87,24,16,Muted,align:TextAlignmentOptions.MidlineRight);
            _counter.gameObject.SetActive(false); // The approved group composer has no visible character counter.
            _send=FPillButton(_fidelityContent,"SocialSend",UiText.Get(UiTextIds.UI_BATTLE_0407),1190,695,136,52,()=>SendComposer(true),primary:true,size:25f);
            _composer.onValueChanged.AddListener(value=>{if(State.SelectedGroup!=null)State.SelectedGroup.Draft=value;UpdateComposer(true);});
            var keys=_composer.gameObject.AddComponent<SocialComposerKeyboard>();keys.Field=_composer;keys.Send=()=>SendComposer(true);
            UpdateComposer(true);
        }

        private void RenderFidelityRumors()
        {
            // 双栏金线宣纸卡（还原 rumor_skin 左四档分类栏 + 右传闻列表区）
            FImage(_fidelityContent, "inner_card", 154f, 154f, 308f, 608f).raycastTarget = false;
            FImage(_fidelityContent, "inner_card", 476f, 154f, 1300f, 608f).raycastTarget = false;

            var leftHead = FImage(_fidelityContent, "section_plaque", 174f, 162f, 268f, 44f);
            leftHead.raycastTarget = false;
            FText(_fidelityContent,"SocialRumorCategoriesHeading",UiText.Get(UiTextIds.UI_SOCIAL_0176),184,162,248,44,24,Cream,align:TextAlignmentOptions.Center);

            FText(_fidelityContent,"SocialRumorHeading",UiText.Get(UiTextIds.UI_SOCIAL_0177),504,160,110,40,28,Jade);
            FText(_fidelityContent,"SocialRumorSubheading",UiText.Get(UiTextIds.UI_SOCIAL_0178),618,164,510,34,20,Muted);
            FImage(_fidelityContent, "row_selected", 496f, 204f, 1260f, 40f).raycastTarget = false;
            FText(_fidelityContent,"SocialRumorReadonlyNotice",UiText.Get(UiTextIds.UI_SOCIAL_0179),516,206,1220,36,20,Ink);
            FImage(_fidelityContent,"list_paper",496,252,1260,470).raycastTarget = false;

            int filterIndex=0;
            foreach(RumorCategory category in Enum.GetValues(typeof(RumorCategory)))
            {
                var captured=category;
                string label=category==RumorCategory.All?UiText.Get(UiTextIds.UI_SOCIAL_0180):category==RumorCategory.Beast?UiText.Get(UiTextIds.GAME_SOCIAL_0101):category==RumorCategory.Treasure?UiText.Get(UiTextIds.GAME_SOCIAL_0104):UiText.Get(UiTextIds.GAME_SOCIAL_0106);
                float filterY=222+filterIndex*72;
                bool active = State.RumorFilter == category;
                FPillButton(_fidelityContent, "SocialRumorFilter_" + category, label,
                    176f, filterY, 264f, 58f,
                    () => State.FilterRumors(captured, State.RumorSearch),
                    primary: active, enabled: State.IsPreview, size: 25f);
                filterIndex++;
            }
            var taijiBadge = Art(_fidelityContent, "round_badge_taiji", 256f, 566f, 104f, 104f, true);
            taijiBadge.raycastTarget = false;
            taijiBadge.color = new Color(1f, 1f, 1f, 0.92f);

            if(!State.IsPreview)
            {
                FPillButton(_fidelityContent,"SocialRumorRefresh",UiText.Get(UiTextIds.UI_SOCIAL_0040),1584,161,168,36,null,primary:false,enabled:false,size:19f);
                FText(_fidelityContent,"SocialRumorUnavailable",UiText.Get(UiTextIds.UI_SOCIAL_0086),694,396,848,66,31,Jade,align:TextAlignmentOptions.Center);
                FText(_fidelityContent,"SocialRumorUnavailableCopy",UiText.Get(UiTextIds.UI_SOCIAL_0181),694,466,848,64,22,Muted,true,TextAlignmentOptions.Center);
                return;
            }
            var search=FInput(_fidelityContent,"SocialRumorSearch",UiText.Get(UiTextIds.UI_SOCIAL_0088),State.RumorSearch,1180,162,370,34,false,40);
            search.textComponent.fontSize=20;
            if(search.placeholder is TMP_Text placeholder)placeholder.fontSize=20;
            search.onValueChanged.AddListener(value=>State.FilterRumors(State.RumorFilter,value));
            var scroll=FPageScroll(_fidelityContent,"SocialRumorScroll",496,252,1260,470,out var content);
            var rumors=State.FilteredRumors().ToArray();
            FPillButton(_fidelityContent,"SocialRumorLatest",UiText.Get(UiTextIds.UI_SOCIAL_0040),1584,161,168,36,()=>{scroll.verticalNormalizedPosition=1;_rumorVirtualList?.SyncNow();},primary:false,size:19f);
            if(rumors.Length==0)
            {
                FText(content,"SocialRumorEmpty",UiText.Get(UiTextIds.UI_SOCIAL_0089),140,123,980,66,32,Jade,align:TextAlignmentOptions.Center);
                FText(content,"SocialRumorEmptyCopy",UiText.Get(UiTextIds.UI_SOCIAL_0090),140,194,980,62,23,Muted,align:TextAlignmentOptions.Center);
                FPillButton(content,"SocialRumorClear",UiText.Get(UiTextIds.UI_SOCIAL_0091),445,280,370,58,()=>State.FilterRumors(RumorCategory.All,""),primary:false,size:24f);
                content.sizeDelta=new Vector2(1260,470);
            }
            else
            {
                var tops=new float[rumors.Length];
                var heights=new float[rumors.Length];
                float y=0;
                for(int i=0;i<rumors.Length;i++)
                {
                    tops[i]=y;
                    heights[i]=rumors[i].Ended?86f:129f;
                    y+=heights[i]+6f;
                }
                _rumorVirtualList=new VirtualDynamicList(scroll,content);
                _rumorVirtualList.SetVariable(tops,heights,y,1260f,470f,(rowRoot,idx)=>
                {
                    var rumor=rumors[idx];
                    float height=rumor.Ended?86f:129f;
                    var row=QdaoUguiFactory.CreateRect("SocialRumor_"+rumor.Id,rowRoot,0,0,1260,height);
                    FImage(row,rumor.Ended?"rumor_row_ended":"rumor_row",0,0,1260,height);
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
                    FText(row,"RumorHeadline",headline,452,4,610,38,27,Jade);
                    FText(row,"RumorText",rumor.Text,452,42,790,38,22,Ink);
                    if(!rumor.Ended)
                    {
                        if(!string.IsNullOrEmpty(rumor.Place))
                        {
                            FImage(row,"exact_rumor_location",452,78,258,42);
                            FText(row,"RumorPlace_"+rumor.Id,UiText.Format(UiTextIds.COMMON_NAME_NOTE_FMT,rumor.Place,rumor.Coordinates),501,83,202,33,20,Jade);
                            FHit(row,"SocialRumorLocation_"+rumor.Id,"",452,78,258,42,()=>ShowRumor(rumor));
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
                            FHit(row,"SocialRumorNotice_"+rumor.Id,"",452,78,noticeWidth,42,()=>ShowRumor(rumor));
                        }
                    }
                    string action=rumor.Ended?UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0125):rumor.Category==RumorCategory.Beast?UiText.Get(UiTextIds.UI_SOCIAL_0184):rumor.Category==RumorCategory.Treasure?UiText.Get(UiTextIds.UI_SOCIAL_0185):UiText.Get(UiTextIds.UI_SOCIAL_0186);
                    FPillButton(row,"SocialRumorDetail_"+rumor.Id,action,1068,rumor.Ended?15:56,174,56,
                        ()=>ShowRumor(rumor),primary:!rumor.Ended,enabled:!rumor.Ended,size:23f);
                });
            }
            FText(_fidelityContent,"SocialRumorFooter",UiText.Get(UiTextIds.UI_SOCIAL_0187),504,724,672,32,19,Muted);
            _channelClock=FText(_fidelityContent,"SocialChannelClock",UiText.Get(UiTextIds.UI_SOCIAL_0030)+FPageTime(State.NowMs),1538,724,216,32,19,Muted,align:TextAlignmentOptions.MidlineRight);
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
