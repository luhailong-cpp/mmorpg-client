using System;
using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Game.Mail;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Mail.MailFidelityArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Mail
{
    /// <summary>Native mail view. Both lists scroll independently; all reward actions remain outside scroll masks.</summary>
    public sealed class MailWindow : IDisposable
    {
        public MailUiState State { get; }
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public bool DialogIsOpen => _dialog != null;
        public RectTransform Root => _root;
        public RectTransform Frame { get; }
        public ScrollRect ListScroll { get; }
        public ScrollRect BodyScroll { get; }
        public ScrollRect RewardScroll { get; }
        public event Action<string> ActivityRequested;
        public event Action Closed;
        private sealed class MailRowSlot
        {
            public int PoolIndex;
            public string MailId;
            public Button RowButton;
            public RectTransform Rect;
            public Image Envelope;
            public Image UnreadDot;
            public TMP_Text Title;
            public TMP_Text Meta;
            public TMP_Text StateText;
            public Image GiftIcon;
        }

        private readonly RectTransform _root,_listContent,_bodyContent,_rewards;
        private readonly VirtualFixedList<MailRowSlot> _listVirtual;
        private readonly TMP_Text _listEmpty;
        private IReadOnlyList<MailMessage> _visibleMessages=Array.Empty<MailMessage>();
        private readonly TMP_Text _summary,_title,_meta,_status,_expiry,_footer,_attachmentHeading;
        private readonly Button _close,_claim,_all,_delete,_clean,_event,_refresh;
        private readonly Button[] _tabs=new Button[4];
        private readonly CanvasGroup _frameGroup;
        private RectTransform _dialog;
        private GameObject _returnFocus,_dialogReturnFocus;
        private string _renderedId,_notice="";
        private bool _disposed;
        private readonly TMP_Text _unreadCount, _inboxCount;
        private readonly Image _systemLetterFrame;

        public MailWindow(UnityEngine.Transform parent,MailUiState state=null)
        {
            State=state??new MailUiState();
            _root=QdaoUguiFactory.CreateStretch("MailWindow",parent,Vector4.zero);
            _root.gameObject.SetActive(false);
            var shade=_root.gameObject.AddComponent<Image>();shade.color=new Color(.03f,.10f,.075f,.65f);shade.raycastTarget=true;
            _root.gameObject.AddComponent<GameplayInputBlocker>();
            // All measurements below are native skin pixels (1932×814, opaque width 1653px); lock 1:1 on >=1920px viewports.
            Frame=QdaoUguiFactory.CreateCenteredRect("MailFrame",_root,1932,814);
            QdaoMaster1to1.AttachSafeFit(Frame,1932f,814f,1660f,814f);
            _frameGroup=Frame.gameObject.AddComponent<CanvasGroup>();
            Tweening.UiInteractiveFeedback.AttachPopupReveal(Frame);
            var mailShell = Art(Frame,"mail_empty_frame",166,46,1600,746);
            Attribute.CharacterAttributeVisuals.DecorateTeamWindow(mailShell.rectTransform, 1600f, 746f);
            var plaqueSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque");
            if (plaqueSp != null)
                QdaoUguiFactory.CreateImage("TeamTitlePlaque", Frame, (1932f - 520f) * 0.5f, -10f, 520f, 96f, plaqueSp, false).preserveAspect = true;
            var closeTasselSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_tassel");
            if (closeTasselSp != null)
                QdaoUguiFactory.CreateImage("CloseTassel", Frame, 1746f, 80f, 62f, 142f, closeTasselSp, false).preserveAspect = true;
            Label(Frame,"MailTitle",UiText.Get(UiTextIds.UI_MAIL_0006),837,12,258,48,36,Cream,title:true,align:TextAlignmentOptions.Center);
            Label(Frame,"MailSubtitle",UiText.Get(UiTextIds.UI_MAIL_0007),875,58,182,22,14,Cream,title:true,align:TextAlignmentOptions.Center);

            // 左右双栏金线宣纸内框与分隔线（1:1 还原 mail_empty_frame 收件列表框、信笺阅读框与附件云线）
            var mailCardSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_card_9slice");
            if (mailCardSp != null)
            {
                var leftInboxCard = QdaoUguiFactory.CreateImage("MailLeftInboxCard", Frame, 198f, 146f, 562f, 546f, mailCardSp, false);
                leftInboxCard.type = Image.Type.Sliced;
                var rightLetterCard = QdaoUguiFactory.CreateImage("MailRightLetterCard", Frame, 770f, 102f, 964f, 676f, mailCardSp, false);
                rightLetterCard.type = Image.Type.Sliced;
            }
            QdaoUguiFactory.CreateImage("MailInboxHeaderRule", Frame, 212f, 195f, 534f, 1.5f, null, false).color = TeamStyle.QdaoTeamWindowShell.HairlineGold;
            QdaoUguiFactory.CreateImage("MailDetailTopRule", Frame, 790f, 201f, 924f, 1.5f, null, false).color = TeamStyle.QdaoTeamWindowShell.HairlineGold;
            QdaoUguiFactory.CreateImage("MailAttachRuleLeft", Frame, 794f, 570f, 372f, 1.5f, null, false).color = TeamStyle.QdaoTeamWindowShell.HairlineGold;
            QdaoUguiFactory.CreateImage("MailAttachRuleRight", Frame, 1304f, 570f, 408f, 1.5f, null, false).color = TeamStyle.QdaoTeamWindowShell.HairlineGold;
            QdaoUguiFactory.CreateImage("MailDetailFooterRule", Frame, 790f, 704f, 924f, 1.5f, null, false).color = TeamStyle.QdaoTeamWindowShell.HairlineGold;
            _close=Button(Frame,"CloseMail","",1694,-10,108,112,Hide,key:"mail_close");
            _close.GetComponent<Image>().preserveAspect = true;
            string[] names={UiText.Get(UiTextIds.UI_BATTLE_0091),UiText.Get(UiTextIds.GAME_SOCIAL_0054),UiText.Get(UiTextIds.UI_GAMEPLAY_0869),UiText.Get(UiTextIds.UI_MAIL_0008)};
            float[] tabX={226,374,499,625};
            float[] tabW={147,124,125,128};
            for(int i=0;i<4;i++)
            {
                var category=(MailCategory)i;
                _tabs[i]=Button(Frame,"MailCategory_"+category,names[i],tabX[i],89,tabW[i],56,
                    ()=>{if(DialogIsOpen)return;_notice="";State.SetCategory(category);},
                    size:24,key:"mail_tab_normal");
                var label=_tabs[i].GetComponentInChildren<TMP_Text>();
                label.rectTransform.anchoredPosition=new Vector2(i==0?53:37,-5);
                label.rectTransform.sizeDelta=new Vector2(tabW[i]-(i==0?59:42),46);
                string[] icons={"mail_category_all","mail_category_system","mail_category_event","mail_category_reward"};
                Art(_tabs[i].transform,icons[i],i==0?17:12,12,30,32,true);
            }
            Art(Frame,"mail_envelope_read",237,163,32,25,true).name="MailInboxGlyph";
            _summary=Label(Frame,"MailSummary",UiText.Get(UiTextIds.UI_MAIL_0009),276,151,65,40,24,Ink);
            _unreadCount=Label(Frame,"MailUnreadCount","",337,151,52,40,26,QdaoUguiTheme.Html("#B33324"));
            _inboxCount=Label(Frame,"MailInboxCount","",553,153,176,36,23,Ink,align:TextAlignmentOptions.MidlineRight);
            ListScroll=Scroll(Frame,"MailListScroll",211,200,542,486,out _listContent);
            _listEmpty=Label(_listContent,"MailListEmpty",UiText.Get(UiTextIds.UI_MAIL_0016),30,202,470,55,24,Muted,align:TextAlignmentOptions.Center);
            _listEmpty.gameObject.SetActive(false);
            _listVirtual=new VirtualFixedList<MailRowSlot>(
                ListScroll,_listContent,
                itemHeight:80f,spacing:0f,topPadding:0f,bottomPadding:0f,
                rowX:0f,contentWidth:_listContent.sizeDelta.x,minViewportHeight:486f,
                createSlot:CreateMailRowSlot,
                bindSlot:BindMailRowSlot,
                recycleSlot:RecycleMailRowSlot,
                getSlotRect:slot=>slot.Rect);
            _all=Button(Frame,"MailClaimAll",UiText.Get(UiTextIds.UI_MAIL_0010),232,696,297,70,
                ()=>{if(DialogIsOpen)return;_notice="";State.ClaimAll();},true,27,key:"mail_button_all");
            SetCaptionArea(_all,110,175);
            _clean=Button(Frame,"MailClearRead",UiText.Get(UiTextIds.UI_MAIL_0011),542,698,191,66,ConfirmClean,size:24,key:"mail_button_clean");
            SetCaptionArea(_clean,54,130);
            _title=Label(Frame,"MailDetailTitle","",797,115,883,55,33,Ink,title:true);
            _meta=Label(Frame,"MailDetailMeta","",798,169,660,37,20,Ink);
            _status=Label(Frame,"MailDetailStatus","",1467,174,241,31,17,Muted,align:TextAlignmentOptions.MidlineRight);
            _systemLetterFrame=Art(Frame,"mail_system_letter_frame",783,205,933,319);
            BodyScroll=Scroll(Frame,"MailBodyScroll",783,205,938,354,out _bodyContent);
            _attachmentHeading=Label(Frame,"AttachmentHeading",UiText.Get(UiTextIds.UI_MAIL_0012),1180,555,112,32,17,Muted,align:TextAlignmentOptions.Center);
            _expiry=Label(Frame,"MailExpiry","",838,729,306,41,22,Ink);
            var rewardScrollRoot=QdaoUguiFactory.CreateRect("MailRewardScroll",Frame,813,585,830,122);
            rewardScrollRoot.gameObject.AddComponent<Image>().color=new Color(1,1,1,.001f);
            RewardScroll=rewardScrollRoot.gameObject.AddComponent<ScrollRect>();
            RewardScroll.horizontal=true;RewardScroll.vertical=false;
            RewardScroll.movementType=ScrollRect.MovementType.Clamped;RewardScroll.scrollSensitivity=42;
            var viewport=QdaoUguiFactory.CreateRect("Viewport",rewardScrollRoot,0,0,830,122);
            viewport.gameObject.AddComponent<RectMask2D>();
            _rewards=QdaoUguiFactory.CreateRect("MailRewards",viewport,0,0,830,122);
            RewardScroll.content=_rewards;RewardScroll.viewport=viewport;
            _event=Button(Frame,"MailOpenActivity",UiText.Get(UiTextIds.UI_MAIL_0013),1156,716,168,56,OpenActivity,size:23,key:"mail_button_event");
            _claim=Button(Frame,"MailClaimSelected",UiText.Get(UiTextIds.UI_MAIL_0014),1326,709,234,66,
                ()=>{if(DialogIsOpen)return;_notice="";State.ClaimSelected();},true,27,key:"mail_button_claim");
            _delete=Button(Frame,"MailDelete",UiText.Get(UiTextIds.UI_BATTLE_0135),1560,716,154,56,ConfirmDelete,size:23,key:"mail_button_delete");
            SetCaptionArea(_delete,50,96);
            _footer=Label(Frame,"MailFooter","",795,773,917,25,14,Muted);
            _refresh=Button(Frame,"MailRefresh",UiText.Get(UiTextIds.UI_BATTLE_0456),665,156,66,31,
                ()=>{if(!DialogIsOpen)State.Refresh();},size:17,key:"mail_tab_normal");
            State.Changed+=Changed;
        }
        private static void SetCaptionArea(Button button,float left,float width)
        {
            var text=button.GetComponentInChildren<TMP_Text>();
            text.rectTransform.anchoredPosition=new Vector2(left,-4);
            text.rectTransform.sizeDelta=new Vector2(width,button.GetComponent<RectTransform>().rect.height-8);
        }

        public void Show()
        {
            if(_disposed)return;
            bool opening=!IsVisible;if(opening)_returnFocus=EventSystem.current?.currentSelectedGameObject;
            _root.gameObject.SetActive(true);State.MarkSelectedRead();Render();
            if(opening&&EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(_close.gameObject);
        }
        public void Hide()
        {
            if(_root==null)return;bool wasVisible=IsVisible;CloseDialog(false);_root.gameObject.SetActive(false);
            if(wasVisible&&EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(_returnFocus!=null&&_returnFocus.activeInHierarchy?_returnFocus:null);
            _returnFocus=null;if(wasVisible)Closed?.Invoke();
        }
        public void Back(){if(DialogIsOpen)CloseDialog();else Hide();}
        public void ResetSession(){Hide();_notice="";_renderedId=null;State.Reset();}
        public void Tick()=>State.Tick();
        private void Changed(){if(IsVisible)Render();}
        private void Render()
        {
            float listPosition=ListScroll.verticalNormalizedPosition;
            float bodyPosition=BodyScroll.verticalNormalizedPosition;
            float rewardPosition=RewardScroll.horizontalNormalizedPosition;
            var focused=EventSystem.current?.currentSelectedGameObject;
            string restore=focused!=null&&focused.transform.IsChildOf(_listContent)?focused.name:null;
            Clear(_bodyContent);Clear(_rewards);
            foreach(var tab in _tabs)
            {
                bool active=tab.name=="MailCategory_"+State.Category;
                tab.image.sprite=Load(active?"mail_tab_selected":"mail_tab_normal");
                var text=tab.GetComponentInChildren<TMP_Text>();if(text!=null)text.color=active?Cream:Ink;
                var allGlyph=tab.transform.Find("mail_category_all");
                if(allGlyph!=null)allGlyph.gameObject.SetActive(active);
            }
            _summary.text=UiText.Get(UiTextIds.UI_MAIL_0009);_unreadCount.text=State.UnreadCount.ToString();
            _inboxCount.text=UiText.Get(UiTextIds.UI_MAIL_0015)+State.Messages.Count;
            var messages=State.VisibleMessages;
            _visibleMessages=messages;
            _listEmpty.gameObject.SetActive(messages.Count==0);
            _listVirtual.Refresh(messages.Count,rebindVisible:true);
            var mail=State.Selected;
            bool changed=mail?.Id!=_renderedId;_renderedId=mail?.Id;
            _title.text=mail?.Title??UiText.Get(UiTextIds.UI_MAIL_0017);
            _meta.text=mail==null?"":UiText.Format(UiTextIds.UI_MAIL_0018,mail.Sender,Date(mail.SentAt));
            _status.text=mail==null?"":Status(mail);
            _expiry.text=mail==null?"":Expiry(mail);
            _claim.gameObject.SetActive(mail?.Rewards.Count>0);
            _claim.interactable=State.CanClaimSelected;
            SetLabel(_claim,mail==null?UiText.Get(UiTextIds.UI_MAIL_0014):mail.RequiresManual?UiText.Get(UiTextIds.UI_MAIL_0019):mail.DeliveryPending?UiText.Get(UiTextIds.UI_MAIL_0020):State.IsExpired(mail)?UiText.Get(UiTextIds.UI_MAIL_0021):mail.Claimed?UiText.Get(UiTextIds.UI_CORELOOP_0292):UiText.Get(UiTextIds.UI_MAIL_0014));
            _event.gameObject.SetActive(mail!=null&&!string.IsNullOrEmpty(mail.ActivityId));
            _event.interactable=mail!=null&&!State.IsExpired(mail)&&(State.IsDemo||ActivityRequested!=null);
            _delete.gameObject.SetActive(mail!=null);
            _delete.interactable=State.CanAct&&mail!=null;
            _all.interactable=State.CanAct&&State.ClaimableCount>0;
            _clean.interactable=State.CanAct&&State.CleanableCount>0;
            _refresh.gameObject.SetActive(!State.IsDemo);_refresh.interactable=State.CanRefresh;
            // Capacity is not exposed by MailUiState; never invent the original art's example "6/50".
            _inboxCount.rectTransform.anchoredPosition=new Vector2(553,-153);
            if(_refresh.gameObject.activeSelf)_inboxCount.rectTransform.sizeDelta=new Vector2(100,36);
            else _inboxCount.rectTransform.sizeDelta=new Vector2(176,36);
            _attachmentHeading.text=mail?.Rewards.Count>7?UiText.Get(UiTextIds.UI_MAIL_0022):mail?.Rewards.Count>0?UiText.Get(UiTextIds.UI_MAIL_0012):UiText.Get(UiTextIds.UI_MAIL_0023);
            ConfigureLetterLayout(mail);
            if(mail!=null){RenderBody(mail);RenderRewards(mail);}
            else
            {
                Label(_bodyContent,"MailUnavailableTitle",State.ServiceAvailable||State.IsDemo?UiText.Get(UiTextIds.UI_MAIL_0024):UiText.Get(UiTextIds.UI_MAIL_0025),
                    50,105,800,65,32,Ink,title:true,align:TextAlignmentOptions.Center);
                Label(_bodyContent,"MailUnavailableHint",State.ServiceAvailable||State.IsDemo?UiText.Get(UiTextIds.UI_MAIL_0026):UiText.Get(UiTextIds.UI_MAIL_0027),
                    50,184,800,54,22,Muted,align:TextAlignmentOptions.Center);
                _bodyContent.sizeDelta=new Vector2(_bodyContent.sizeDelta.x,354);
            }
            _footer.text=!string.IsNullOrEmpty(_notice)?_notice:!string.IsNullOrEmpty(State.Status)?State.Status:UiText.Get(UiTextIds.UI_MAIL_0028);
            _listVirtual.SetVerticalNormalizedPosition(listPosition);
            BodyScroll.verticalNormalizedPosition=changed?1:bodyPosition;
            RewardScroll.horizontalNormalizedPosition=changed?0:rewardPosition;
            if(restore!=null&&!DialogIsOpen&&EventSystem.current!=null)
            {
                var next=_listContent.GetComponentsInChildren<Button>().FirstOrDefault(b=>b.name==restore);
                EventSystem.current.SetSelectedGameObject(next!=null?next.gameObject:_close.gameObject);
            }
            else if(focused!=null&&!DialogIsOpen&&focused.transform.IsChildOf(Frame)&&
                (!focused.activeInHierarchy||focused.GetComponent<Button>()?.interactable==false)&&EventSystem.current!=null)
                EventSystem.current.SetSelectedGameObject(_close.gameObject);
        }
        private MailRowSlot CreateMailRowSlot(RectTransform parent,int poolIndex)
        {
            var slot=new MailRowSlot{PoolIndex=poolIndex};
            var row=Button(parent,"MailRow_Pool_"+poolIndex,"",0,0,538,80,
                ()=>{if(DialogIsOpen||string.IsNullOrEmpty(slot.MailId))return;_notice="";State.Select(slot.MailId);},
                key:"mail_row_normal");
            slot.RowButton=row;
            slot.Rect=(RectTransform)row.transform;
            slot.Envelope=Art(row.transform,"mail_envelope_read",28,9,88,66,true);
            slot.UnreadDot=QdaoUguiFactory.CreateImage("UnreadDot",row.transform,100,10,14,14,
                QdaoUguiTheme.LoadSprite(QdaoUguiTheme.StatusDotSpritePath));
            slot.UnreadDot.color=QdaoUguiTheme.Html("#C63229");
            slot.Title=Label(row.transform,"MailRowTitle","",128,7,354,39,22,Ink,title:true);
            slot.Meta=Label(row.transform,"MailRowMeta","",129,46,113,29,17,Muted);
            slot.StateText=Label(row.transform,"MailRowState","",250,46,260,29,17,Muted,align:TextAlignmentOptions.MidlineRight);
            slot.GiftIcon=Art(row.transform,"mail_gift",488,10,28,30,true);
            return slot;
        }
        private void BindMailRowSlot(MailRowSlot slot,int index)
        {
            if(slot==null||index<0||index>=_visibleMessages.Count)return;
            var mail=_visibleMessages[index];
            slot.MailId=mail.Id;
            slot.RowButton.name="MailRow_"+mail.Id;
            bool selected=mail.Id==State.SelectedId;
            slot.RowButton.image.sprite=Load(selected?"mail_row_selected":"mail_row_normal");
            slot.Envelope.sprite=Load(mail.IsRead?"mail_envelope_read":"mail_envelope_unread");
            slot.UnreadDot.gameObject.SetActive(!mail.IsRead);
            slot.Title.text=mail.Title;
            slot.Meta.text=Date(mail.SentAt,true);
            slot.StateText.text=Status(mail);
            slot.StateText.color=State.HasValidAttachments(mail)?QdaoUguiTheme.Html("#A04428"):Muted;
            slot.GiftIcon.gameObject.SetActive(mail.Rewards.Count>0);
        }
        private static void RecycleMailRowSlot(MailRowSlot slot)
        {
            if(slot==null)return;
            slot.MailId=null;
            if(slot.RowButton!=null)
            {
                slot.RowButton.name="MailRow_Pool_"+slot.PoolIndex;
                slot.RowButton.gameObject.SetActive(false);
            }
        }
        private static bool HasActivityArtwork(MailMessage mail)=>mail!=null&&mail.Category==MailCategory.Event&&
            !string.IsNullOrEmpty(mail.BannerKey)&&Load(mail.BannerKey)!=null;
        private void ConfigureLetterLayout(MailMessage mail)
        {
            bool plain=mail!=null&&!HasActivityArtwork(mail);
            _systemLetterFrame.gameObject.SetActive(plain);
            float bodyHeight=plain?319:354;
            ((RectTransform)BodyScroll.transform).sizeDelta=new Vector2(938,bodyHeight);
            BodyScroll.viewport.sizeDelta=new Vector2(938,bodyHeight);
            if(BodyScroll.transform.Find("Scrollbar") is RectTransform bar)bar.sizeDelta=new Vector2(3,bodyHeight);
            _attachmentHeading.rectTransform.anchoredPosition=new Vector2(1180,-(plain?521:555));
            ((RectTransform)RewardScroll.transform).anchoredPosition=new Vector2(813,-(plain?555:585));
            ((RectTransform)RewardScroll.transform).sizeDelta=new Vector2(830,plain?138:122);
            RewardScroll.viewport.sizeDelta=new Vector2(830,plain?138:122);
            var claimRect=(RectTransform)_claim.transform;
            claimRect.anchoredPosition=new Vector2(plain?1308:1326,-(plain?705:709));
            claimRect.sizeDelta=new Vector2(plain?247:234,66);
            var claimLabel=_claim.GetComponentInChildren<TMP_Text>();
            if(claimLabel!=null)claimLabel.rectTransform.sizeDelta=new Vector2(claimRect.sizeDelta.x-28,claimLabel.rectTransform.sizeDelta.y);
            ((RectTransform)_delete.transform).anchoredPosition=new Vector2(1560,-(plain?711:716));
        }
        private void RenderPlainLetter(MailMessage mail)
        {
            // The approved system paper is a fixed frame. True message text scrolls inside it.
            var paragraphs=(mail.Body??"").Replace("\r\n","\n").Split(new[]{"\n\n"},StringSplitOptions.None);
            int start=0,end=paragraphs.Length;
            string greeting="",signature="";
            if(end>0&&paragraphs[0].Length<=40&&(paragraphs[0].EndsWith("：",StringComparison.Ordinal)||paragraphs[0].EndsWith(":",StringComparison.Ordinal)))
                greeting=paragraphs[start++];
            // 只认句末落款词（「仙盟司礼 敬上」）另起右对齐；英文落款词在句首（"Sincerely,\nName"），按西文书信习惯留在正文末尾左对齐。
            if(end>start&&paragraphs[end-1].Length<=48&&(paragraphs[end-1].EndsWith(UiText.Get(UiTextIds.UI_MAIL_0029),StringComparison.Ordinal)||paragraphs[end-1].EndsWith(UiText.Get(UiTextIds.UI_MAIL_0030),StringComparison.Ordinal)||paragraphs[end-1].EndsWith(UiText.Get(UiTextIds.UI_MAIL_0031),StringComparison.Ordinal)))
                signature=paragraphs[--end];
            float top=string.IsNullOrEmpty(greeting)?32:85;
            if(!string.IsNullOrEmpty(greeting))Label(_bodyContent,"MailLetterGreeting",greeting,40,28,832,45,27,Ink,title:true);
            string message=string.Join("\n\n",paragraphs.Skip(start).Take(end-start));
            var body=Label(_bodyContent,"MailBodyText",message,88,top,760,70,25,Ink,true,title:true,align:TextAlignmentOptions.TopLeft);
            body.margin=Vector4.zero;body.lineSpacing=6;body.paragraphSpacing=4;body.ForceMeshUpdate();
            float height=body.GetPreferredValues(message,760,float.PositiveInfinity).y+8;
            body.rectTransform.sizeDelta=new Vector2(760,Mathf.Max(35,height));
            float bottom=top+height;
            if(!string.IsNullOrEmpty(signature))
            {
                float signatureTop=Mathf.Max(260,bottom+18);
                Label(_bodyContent,"MailLetterSignature",signature,610,signatureTop,286,43,25,Ink,title:true,align:TextAlignmentOptions.MidlineRight);
                bottom=signatureTop+43;
            }
            // The approved red stamp belongs to this actual sender; never apply it to other senders.
            if(string.Equals(mail.Sender,UiText.Get(UiTextIds.UI_MAIL_0032),StringComparison.Ordinal))
                Art(_bodyContent,"mail_tianji_seal",848,192,37,56);
            _bodyContent.sizeDelta=new Vector2(_bodyContent.sizeDelta.x,Mathf.Max(319,bottom+16));
        }
        private void RenderBody(MailMessage mail)
        {
            if(!HasActivityArtwork(mail)){RenderPlainLetter(mail);return;}
            float top=0;
            if(HasActivityArtwork(mail))
            {
                bool approvedOriginal=mail.BannerKey=="event-midautumn";
                var sprite=Load(approvedOriginal?"mail_banner":mail.BannerKey);
                var crop=QdaoUguiFactory.CreateRect("MailEventBanner",_bodyContent,0,0,933,267);
                crop.gameObject.AddComponent<RectMask2D>();
                QdaoUguiFactory.CreateAspectFillImage("ActivityArtwork",crop,sprite,sprite.rect.width/sprite.rect.height);
                Label(crop,"MailEventTitle",mail.Title,32,65,520,132,43,Cream,true,true);
                top=278;
            }
            var body=Label(_bodyContent,"MailBodyText",mail.Body,14,top,887,70,21,Ink,true,align:TextAlignmentOptions.TopLeft);
            body.margin=Vector4.zero;body.ForceMeshUpdate();
            float height=body.GetPreferredValues(mail.Body,887,float.PositiveInfinity).y+22;
            body.rectTransform.sizeDelta=new Vector2(887,Mathf.Max(70,height));
            _bodyContent.sizeDelta=new Vector2(_bodyContent.sizeDelta.x,Mathf.Max(354,top+height+12));
        }
        private void RenderRewards(MailMessage mail)
        {
            bool plain=!HasActivityArtwork(mail);
            float step=plain?171:145;
            float required=mail.Rewards.Count*step;
            _rewards.sizeDelta=new Vector2(Mathf.Max(830,required),plain?138:122);
            if(mail.Rewards.Count==0)
            {
                Label(_rewards,"MailNoAttachments",UiText.Get(UiTextIds.UI_MAIL_0033),20,24,790,54,21,Muted,align:TextAlignmentOptions.Center);
                return;
            }
            float start=required<=830?(830-required)*.5f:0;
            for(int i=0;i<mail.Rewards.Count;i++)
            {
                var r=mail.Rewards[i];float x=start+i*step;
                Art(_rewards,plain?"mail_system_reward_slot":"mail_reward_slot",x+13,0,plain?126:116,plain?107:98);
                var icon=Art(_rewards,r.IconKey,x+22,7,plain?108:98,plain?94:85,true);
                if(State.IsExpired(mail))icon.color=new Color(.68f,.68f,.65f,.75f);
                Label(_rewards,"RewardName_"+i,r.Name+" ×"+r.Count,x-2,plain?107:97,plain?157:147,25,plain?19:17,Ink,align:TextAlignmentOptions.Center);
                if(mail.Claimed)Art(_rewards,"mail_category_all",x+12,-4,34,34,true).name="RewardClaimed_"+i;
            }
        }
        private string Status(MailMessage mail)=>mail.RequiresManual?UiText.Get(UiTextIds.UI_MAIL_0034):mail.DeliveryPending?UiText.Get(UiTextIds.UI_MAIL_0035):State.IsExpired(mail)?UiText.Get(UiTextIds.UI_MAIL_0021):mail.Claimed?UiText.Get(UiTextIds.UI_CORELOOP_0292):mail.Rewards.Count>0?UiText.Get(UiTextIds.UI_MAIL_0036):UiText.Get(UiTextIds.UI_MAIL_0037);
        private static string CategoryLabel(MailCategory category)=>category switch{MailCategory.Event=>UiText.Get(UiTextIds.UI_GAMEPLAY_0869),MailCategory.Reward=>UiText.Get(UiTextIds.UI_MAIL_0008),_=>UiText.Get(UiTextIds.GAME_SOCIAL_0054)};
        private static string Date(long unix,bool dayOnly=false)
        {try{return DateTimeOffset.FromUnixTimeSeconds(unix).ToLocalTime().ToString(dayOnly?"MM-dd":"MM-dd HH:mm");}catch{return UiText.Get(UiTextIds.UI_MAIL_0038);}}
        private string Expiry(MailMessage mail)=>mail.ExpiresAt<=0?UiText.Get(UiTextIds.UI_MAIL_0039):State.IsExpired(mail)?UiText.Get(UiTextIds.UI_MAIL_0040):
            Math.Ceiling((mail.ExpiresAt-State.Now)/86400d)+UiText.Get(UiTextIds.UI_MAIL_0041);
        private void ConfirmDelete()
        {
            if(DialogIsOpen)return;var mail=State.Selected;if(mail==null)return;
            if(State.HasValidAttachments(mail)){_notice=UiText.Get(UiTextIds.GAME_MAIL_0048);Render();return;}
            string id=mail.Id;ShowDialog(UiText.Get(UiTextIds.UI_MAIL_0042),UiText.Get(UiTextIds.UI_MAIL_0043)+mail.Title+UiText.Get(UiTextIds.UI_MAIL_0044),()=>{
                if(State.SelectedId!=id||!State.CanDeleteSelected){_notice=UiText.Get(UiTextIds.UI_MAIL_0045);Render();return;}
                _notice="";State.DeleteSelected();
            });
        }
        private void ConfirmClean()
        {
            if(DialogIsOpen||!State.CanAct)return;
            var ids=State.Messages.Where(m=>m.IsRead&&!State.HasValidAttachments(m)).Select(m=>m.Id).OrderBy(x=>x).ToArray();
            if(ids.Length==0)return;ShowDialog(UiText.Get(UiTextIds.UI_MAIL_0011),UiText.Format(UiTextIds.UI_MAIL_0046,ids.Length),()=>{
                var latest=State.Messages.Where(m=>m.IsRead&&!State.HasValidAttachments(m)).Select(m=>m.Id).OrderBy(x=>x);
                if(!ids.SequenceEqual(latest)){_notice=UiText.Get(UiTextIds.UI_MAIL_0045);Render();return;}
                _notice="";State.ClearRead();
            });
        }
        public void OpenActivity()
        {
            var mail=State.Selected;if(DialogIsOpen||mail==null||State.IsExpired(mail))return;
            if(!State.IsDemo){ActivityRequested?.Invoke(mail.ActivityId);return;}
            ShowDialog(UiText.Get(UiTextIds.GAME_MAIL_0019),UiText.Get(UiTextIds.UI_MAIL_0047),null,mail.BannerKey);
        }
        private void ShowDialog(string title,string message,Action confirm,string banner=null)
        {
            _dialogReturnFocus=EventSystem.current?.currentSelectedGameObject;
            _frameGroup.interactable=false;_frameGroup.blocksRaycasts=false;
            _dialog=QdaoUguiFactory.CreateStretch("MailDialog",_root,Vector4.zero);var dim=_dialog.gameObject.AddComponent<Image>();dim.color=new Color(.03f,.1f,.07f,.66f);
            bool activity=!string.IsNullOrEmpty(banner);float height=activity?745:460;
            var panel=QdaoUguiFactory.CreateCenteredRect("MailDialogPanel",_dialog,1100,height);
            QdaoWindowShellV3.CreatePaperCard(panel,"MailDialogPaper",0,0,1100,height,Cream,raycast:true);
            QdaoUguiFactory.CreateImage("MailDialogHeaderRule",panel,56,112,988,2,null).color=Line;
            Tweening.UiInteractiveFeedback.AttachPopupReveal(panel);
            Label(panel,"MailDialogTitle",title,78,44,915,69,40,Jade,title:true);
            Button(panel,"MailDialogClose","",998,21,66,66,()=>CloseDialog(),key:"close_button");
            float top=128;
            if(activity){var crop=QdaoUguiFactory.CreateRect("MailDialogActivityArt",panel,78,126,944,295);crop.gameObject.AddComponent<RectMask2D>();
                var sprite=Load(banner);if(sprite!=null)QdaoUguiFactory.CreateAspectFillImage("ActivityArtwork",crop,sprite,sprite.rect.width/sprite.rect.height);top=443;}
            Label(panel,"MailDialogMessage",message,84,top,932,activity?137:182,28,Ink,true,align:TextAlignmentOptions.TopLeft);
            if(activity)Label(panel,"MailActivityPreviewNotice",UiText.Get(UiTextIds.UI_MAIL_0048),84,620,925,43,22,Muted);
            var cancel=Button(panel,"MailDialogCancel",confirm==null?UiText.Get(UiTextIds.UI_MAIL_0049):UiText.Get(UiTextIds.COMMON_CANCEL),confirm==null?423:586,height-91,236,61,()=>CloseDialog(),confirm==null,28);
            if(confirm!=null)Button(panel,"MailDialogConfirm",UiText.Get(UiTextIds.UI_CORELOOP_0287),840,height-91,181,61,()=>{CloseDialog();confirm();},true,28);
            if(EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(cancel.gameObject);
        }
        private void CloseDialog(bool restore=true)
        {
            if(_dialog==null)return;var old=_dialog.gameObject;_dialog=null;old.SetActive(false);
            if(Application.isPlaying)UnityEngine.Object.Destroy(old);else UnityEngine.Object.DestroyImmediate(old);
            _frameGroup.interactable=true;_frameGroup.blocksRaycasts=true;
            if(restore&&EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(_dialogReturnFocus!=null&&_dialogReturnFocus.activeInHierarchy?_dialogReturnFocus:_close.gameObject);
            _dialogReturnFocus=null;
        }
        public void Dispose(){if(_disposed)return;_disposed=true;State.Changed-=Changed;_listVirtual?.Dispose();Hide();
            if(_root!=null){if(Application.isPlaying)UnityEngine.Object.Destroy(_root.gameObject);else UnityEngine.Object.DestroyImmediate(_root.gameObject);}}
    }
}
