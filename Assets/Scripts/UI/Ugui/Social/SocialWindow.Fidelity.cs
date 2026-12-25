using System;
using System.Collections.Generic;
using MmorpgClient.Game.Share;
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
        private TMP_Text _fidelityStatus, _friendsLabel;
        private int _friendRequestCount;
        private TMP_Text _measureText;
        private readonly Dictionary<SocialPage,Button> _fidelityTabs = new();
        private readonly Dictionary<string,float> _messageHeightCache = new();
        private VirtualDynamicList _chatVirtualList, _groupListVirtual, _groupMembersVirtual, _rumorVirtualList;
        private RectTransform _worldChatContent;
        private TMP_Text _worldEmptyText;
        private Button _worldRefreshButton, _worldEmojiButton;
        private bool _hasRenderedFidelityPage, _renderedWorldSupported, _renderedIsPreview;
        private SocialPage _renderedFidelityPage;
        private SocialChannel _renderedWorldChannel;
        private int _renderedChatCount;
        private string _renderedChatLastId = "";
        private string _renderedChatFirstId = "";

        private static bool _cachedCardSpritesLoaded;
        private static Sprite _cachedTrialCardBg, _cachedTrialReplay, _cachedTrialAccept, _cachedPuzzleCardBg, _cachedPuzzleIcon;

        private sealed class FidelityMessageItem
        {
            public SocialMessage Message;
            public string DisplayText;
            public bool HasTrialCard;
            public ulong TrialCardId;
            public bool HasPuzzleCard;
            public ulong PuzzleCardId;
            public bool HasBattleReportCard;
            public ulong BattleReportShareId;
            public bool HasOpenDuelCard;
            public ulong OpenDuelChallengeId;
            public float BubbleWidth;
            public float TextHeight;
            public float CardHeight;
            public float RowHeight;
        }

        private FidelityMessageItem[] _activeMessageItems = Array.Empty<FidelityMessageItem>();
        private float _activeMessageWidth;

        private void DisposeFidelityVirtualLists()
        {
            _chatVirtualList?.Dispose(); _chatVirtualList = null;
            _groupListVirtual?.Dispose(); _groupListVirtual = null;
            _groupMembersVirtual?.Dispose(); _groupMembersVirtual = null;
            _rumorVirtualList?.Dispose(); _rumorVirtualList = null;
            _worldChatContent = null;
            _worldEmptyText = null;
            _worldRefreshButton = null;
            _worldEmojiButton = null;
            _activeMessageItems = Array.Empty<FidelityMessageItem>();
            _renderedChatCount = 0;
            _renderedChatFirstId = "";
            _renderedChatLastId = "";
        }

        private bool CanPatchWorldChatInPlace()
        {
            return _fidelityRoot != null && _fidelityRoot.gameObject.activeSelf &&
                _hasRenderedFidelityPage &&
                _renderedFidelityPage == SocialPage.World && State.Page == SocialPage.World &&
                _renderedWorldChannel == State.Channel &&
                _renderedWorldSupported == State.Supports(State.Channel) &&
                _renderedIsPreview == State.IsPreview &&
                _renderedWorldSupported &&
                _chatScroll != null && _chatVirtualList != null && _worldChatContent != null;
        }

        private void PatchFidelityWorldInPlace()
        {
            if (_fidelityStatus != null) _fidelityStatus.text = State.Status;
            if (_worldRefreshButton != null)
                _worldRefreshButton.interactable = !State.IsPreview && State.IsReady && !State.Busy && !State.RequiresReconnect;
            if (_worldEmojiButton != null)
                _worldEmojiButton.interactable = State.CanSend(State.Channel);
            if (_composer != null)
            {
                _composer.interactable = State.CanSend(State.Channel);
                string draft = State.Draft(State.Channel) ?? "";
                if (_composer.text != draft) _composer.SetTextWithoutNotify(draft);
                UpdateComposer(false);
            }
            BindFidelityMessages(_chatScroll, _worldChatContent, State.Messages(State.Channel), 1224f, ref _worldEmptyText, allowPreserve: true);
        }

        private float MeasureFidelityTextHeight(string displayText, float maxWidth)
        {
            int widthBucket = Mathf.RoundToInt(maxWidth);
            string key = widthBucket + "|" + displayText;
            if (_messageHeightCache.TryGetValue(key, out float cached)) return cached;
            if (_measureText == null && _fidelityRoot != null)
            {
                _measureText = FText(_fidelityRoot, "SocialHiddenMeasure", "", 0, 0, maxWidth, 100, 24, wrap: true);
                _measureText.enabled = false;
                _measureText.raycastTarget = false;
            }
            float h = _measureText != null
                ? Mathf.Max(32f, _measureText.GetPreferredValues(displayText, maxWidth, float.PositiveInfinity).y)
                : 32f;
            if (_messageHeightCache.Count >= 512) _messageHeightCache.Clear();
            _messageHeightCache[key] = h;
            return h;
        }

        private static void EnsureCardSpritesLoaded()
        {
            if (_cachedCardSpritesLoaded) return;
            _cachedCardSpritesLoaded = true;
            _cachedTrialCardBg = Resources.Load<Sprite>("UI/Ugui/TrialJournalV3/challenge_card_panel");
            _cachedTrialReplay = Resources.Load<Sprite>("UI/Ugui/TrialJournalV3/btn_watch_replay") ?? Load("button_secondary");
            _cachedTrialAccept = Resources.Load<Sprite>("UI/Ugui/TrialJournalV3/btn_accept_challenge") ?? Load("button_primary");
            _cachedPuzzleCardBg = Resources.Load<Sprite>("UI/Ugui/TacticalPuzzleV1/puzzle_chat_card_bg");
            _cachedPuzzleIcon = Resources.Load<Sprite>("UI/Ugui/TacticalPuzzleV1/hud_entry_puzzle");
        }

        private void RenderFidelityPage()
        {
            if (_fidelityRoot == null)
            {
                _fidelityRoot = QdaoUguiFactory.CreateCenteredRect("SocialDesign1931", _root, 1931, 814);
                QdaoMaster1to1.AttachSafeFit(_fidelityRoot, 1931f, 814f, 1732f, 814f);
                _fidelityControls = _fidelityRoot.gameObject.AddComponent<CanvasGroup>();
                Tweening.UiInteractiveFeedback.AttachPopupReveal(_fidelityRoot);
                _fidelitySkin = FImage(_fidelityRoot, "world_skin", 128, 75, 1674, 717);
                Attribute.CharacterAttributeVisuals.DecorateTeamWindow(_fidelitySkin.rectTransform, 1674f, 717f);
                var plaqueSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque");
                if (plaqueSp != null)
                    QdaoUguiFactory.CreateImage("TeamTitlePlaque", _fidelityRoot, (1931f - 480f) * 0.5f, 2f, 480f, 88f, plaqueSp, false).preserveAspect = true;
                var closeTasselSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_tassel");
                if (closeTasselSp != null)
                    QdaoUguiFactory.CreateImage("CloseTassel", _fidelityRoot, 1794f, 108f, 62f, 142f, closeTasselSp, false).preserveAspect = true;
                _fidelityContent = QdaoUguiFactory.CreateRect("SocialNativeContent", _fidelityRoot, 0, 0, 1931, 814);
            }
            _frame.gameObject.SetActive(false);
            _fidelityRoot.gameObject.SetActive(true);
            Clear(_fidelityContent); _fidelityTabs.Clear();
            _hasRenderedFidelityPage = true;
            _renderedFidelityPage = State.Page;
            _renderedWorldChannel = State.Channel;
            _renderedWorldSupported = State.Supports(State.Channel);
            _renderedIsPreview = State.IsPreview;
            _fidelitySkin.sprite = FSprite("world_skin");
            _fidelitySkin.type = _fidelitySkin.sprite != null && _fidelitySkin.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            var sTitle = FText(_fidelityContent, "SocialTitle", UiText.Get(UiTextIds.UI_SOCIAL_0152), 816, 27, 299, 46, 35, Cream, align: TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypography(sTitle, QdaoUiTypographyRole.Title);
            float[] tx = { 666, 874, 1082 };
            int n = 0;
            foreach (SocialPage page in Enum.GetValues(typeof(SocialPage)))
            {
                var selected = page;
                bool active = State.Page == page;
                var tabBtn = FPillButton(_fidelityContent, "SocialTab_" + page, PageName(page), tx[n++], 94, 184, 44,
                    () => Show(selected), primary: active, enabled: true, size: 24f);
                _fidelityTabs[page] = tabBtn;
            }
            var closeSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_btn");
            if (closeSp != null)
            {
                var closeBtn = QdaoUguiFactory.CreateArtButton("SocialClose", _fidelityContent, 1748, 20, 108, 112, closeSp, out var cImg);
                cImg.preserveAspect = true;
                TeamStyle.QdaoTeamWindowShell.ConfigureButtonFeedback(closeBtn);
                closeBtn.onClick.AddListener(Hide);
            }
            else
            {
                FHit(_fidelityContent, "SocialClose", "", 1753, 51, 75, 73, Hide);
            }
            _friendsLabel = FPillButton(_fidelityContent, "SocialFriends", FriendsLabel, 1590, 94, 172, 44,
                () => FriendsRequested?.Invoke(), primary: false, enabled: !State.IsPreview, size: 22f).GetComponentInChildren<TMP_Text>();
            FHairline(_fidelityContent, "SocialTopHeaderRule", 154f, 145f, 1622f);
            if(State.Page==SocialPage.World)RenderFidelityWorld();
            else if(State.Page==SocialPage.Groups)RenderFidelityGroups();
            else RenderFidelityRumors();
            _fidelityStatus=FText(_fidelityContent,"SocialStatus",State.Status,164,96,480,40,16,Muted);
        }

        private string FriendsLabel => FriendWindow.RequestsLabel(FriendClient.ListName(FriendLists.Friends), _friendRequestCount);
        /// <summary>好友按钮上的待处理申请数。聊天页只做局部刷新，不会重画页头，所以数变了直接改字。</summary>
        public void ShowFriendRequestCount(int count)
        {
            _friendRequestCount = count;
            if (_friendsLabel != null) _friendsLabel.text = FriendsLabel;
        }
        private Button ActivePageTab(SocialPage page) => _fidelityTabs.TryGetValue(page,out var tab) ? tab : _tabs[page];
        private static Sprite FSprite(string key)
        {
            string teamKey = key switch
            {
                "world_skin" or "groups_skin" or "rumor_skin" => "win_frame_9slice",
                "inner_card" or "card" or "row_normal" or "list_paper" or "group_row_normal" or "group_row_lotus" => "win_card_9slice",
                "row_selected" or "group_row_selected" => "win_card_selected_9slice",
                "button_selected" or "send_button" => "win_btn_primary",
                "button_normal" => "win_btn_secondary",
                "input_plate" => "win_input_field",
                "section_plaque" => "win_section_header",
                "mountain_strip" => "win_mountain_strip",
                _ => null
            };
            if (teamKey != null)
            {
                var ts = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/" + teamKey);
                if (ts != null) return ts;
            }
            return QdaoUguiTheme.RequireSprite(FidelityResources + key);
        }
        private static void FHairline(UnityEngine.Transform parent, string name, float x, float y, float w, float h = 1.5f)
        {
            var img = QdaoUguiFactory.CreateImage(name, parent, x, y, w, h, null, false);
            img.color = TeamStyle.QdaoTeamWindowShell.HairlineGold;
        }
        private Button FPillButton(UnityEngine.Transform parent, string name, string label, float x, float y, float w, float h,
            Action clicked, bool primary = false, bool enabled = true, float size = 24f)
        {
            var sp = FSprite(primary ? "button_selected" : "button_normal");
            var btn = QdaoUguiFactory.CreateArtButton(name, parent, x, y, w, h, sp, out var img);
            img.type = sp != null && sp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            img.pixelsPerUnitMultiplier = 1f;
            img.color = Color.white;
            TeamStyle.QdaoTeamWindowShell.ConfigureButtonFeedback(btn);
            btn.interactable = enabled;
            btn.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            if (clicked != null) btn.onClick.AddListener(() => clicked());
            if (!string.IsNullOrEmpty(label))
            {
                float padX = Mathf.Min(16f, w * 0.12f);
                var txt = FText(btn.transform, "Label", label, padX, 0f, Mathf.Max(16f, w - padX * 2f), h, size,
                    enabled ? (primary ? Cream : Ink) : Muted, align: TextAlignmentOptions.Center);
                txt.enableAutoSizing = true;
                txt.fontSizeMin = Mathf.Max(13f, size - 7f);
                txt.fontSizeMax = size;
            }
            return btn;
        }
        private Image FImage(UnityEngine.Transform parent,string key,float x,float y,float w,float h)
        {
            var sp = FSprite(key);
            var image=QdaoUguiFactory.CreateImage(key,parent,x,y,w,h,sp);
            image.type=image.sprite != null && image.sprite.border.sqrMagnitude>0?Image.Type.Sliced:Image.Type.Simple;
            image.pixelsPerUnitMultiplier = 1f;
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
            float x,float y,float w,float h,bool multiline=false,int limit=0,float boxExtraRight=0f)
        {
            var plate = FImage(parent, "input_plate", x - 14f, y - 3f, w + 28f + boxExtraRight, h + 6f);
            plate.name = name + "_InputPlate";
            plate.raycastTarget = false;
            var input=QdaoUguiFactory.CreateInputField(name,parent,x,y,w,h,hint,limit);
            input.lineType=multiline?TMP_InputField.LineType.MultiLineNewline:TMP_InputField.LineType.SingleLine;
            input.textComponent.fontSize=23;
            input.textComponent.color=Ink;input.textComponent.richText=false;
            input.textComponent.textWrappingMode=multiline?TextWrappingModes.Normal:TextWrappingModes.NoWrap;
            input.textComponent.alignment=multiline?TextAlignmentOptions.TopLeft:TextAlignmentOptions.MidlineLeft;
            QdaoUguiTheme.ApplyTypographyAuto(input.textComponent);
            if(input.placeholder is TMP_Text hintText){hintText.fontSize=22;hintText.color=Muted;hintText.richText=false;QdaoUguiTheme.ApplyTypographyAuto(hintText);}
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
        private void FMessages(ScrollRect scroll,RectTransform content,IReadOnlyList<SocialMessage> messages,float width)
        {
            TMP_Text empty = null;
            BindFidelityMessages(scroll, content, messages, width, ref empty, allowPreserve: false);
        }

        private void BindFidelityMessages(
            ScrollRect scroll,
            RectTransform content,
            IReadOnlyList<SocialMessage> messages,
            float width,
            ref TMP_Text emptyText,
            bool allowPreserve)
        {
            EnsureCardSpritesLoaded();
            if (_chatVirtualList == null)
                _chatVirtualList = new VirtualDynamicList(scroll, content);

            int count = messages?.Count ?? 0;
            string firstId = count > 0 ? (messages[0].Id ?? "") : "";
            string lastId = count > 0 ? (messages[count - 1].Id ?? "") : "";
            bool preserveExisting = allowPreserve && count >= _renderedChatCount &&
                _renderedChatCount > 0 && string.Equals(firstId, _renderedChatFirstId, StringComparison.Ordinal) &&
                string.Equals(messages[_renderedChatCount - 1].Id ?? "", _renderedChatLastId, StringComparison.Ordinal) &&
                Mathf.Approximately(_activeMessageWidth, width);

            var items = new FidelityMessageItem[count];
            var tops = new float[count];
            var heights = new float[count];
            float y = 4f;
            for (int i = 0; i < count; i++)
            {
                var message = messages[i];
                bool hasTrialCard = TrialJournalModels.TryParseChallengeCardId(message.Text, out ulong trialCardId);
                ulong puzzleCardId = 0ul;
                bool hasPuzzleCard = !hasTrialCard && TacticalPuzzleModels.TryParsePuzzleCardId(message.Text, out puzzleCardId);
                ulong brShareId = 0ul;
                bool hasBrCard = !hasTrialCard && !hasPuzzleCard && MiniGameDeepLinkModels.TryParseBattleReportShareId(message.Text, out brShareId);
                ulong openDuelId = 0ul;
                bool hasDuelCard = !hasTrialCard && !hasPuzzleCard && !hasBrCard && MiniGameDeepLinkModels.TryParseOpenDuelChallengeId(message.Text, out openDuelId);
                string displayText = hasTrialCard
                    ? TrialJournalModels.StripChallengeCardTag(message.Text)
                    : hasPuzzleCard
                        ? TacticalPuzzleModels.StripPuzzleCardTag(message.Text)
                        : (hasBrCard || hasDuelCard)
                            ? MiniGameDeepLinkModels.StripShareToken(message.Text)
                            : message.Text;
                if (hasTrialCard && string.IsNullOrEmpty(displayText)) displayText = UiText.Get(UiTextIds.UI_SOCIAL_0048);
                else if (hasPuzzleCard && string.IsNullOrEmpty(displayText)) displayText = UiText.Get(UiTextIds.UI_SOCIAL_0153);
                else if (hasBrCard && string.IsNullOrEmpty(displayText)) displayText = UiText.Get(UiTextIds.GAME_SHARE_CHAT_REPLAY_BTN);
                else if (hasDuelCard && string.IsNullOrEmpty(displayText)) displayText = UiText.Get(UiTextIds.GAME_SHARE_CHAT_ACCEPT_DUEL_BTN);
                bool hasActionCard = hasTrialCard || hasPuzzleCard || hasBrCard || hasDuelCard;
                float bubble = Mathf.Min(width - 126f, Mathf.Max(220f, SocialState.TextLength(displayText) * 23f + 36f));
                if (hasActionCard) bubble = Mathf.Max(bubble, 430f);
                else if (!string.IsNullOrEmpty(message.Card)) bubble = Mathf.Max(bubble, 350f);
                float textHeight = MeasureFidelityTextHeight(displayText, bubble - 32f);
                float cardHeight = hasActionCard ? 72f : (string.IsNullOrEmpty(message.Card) ? 0f : message.Card == "bamboo" ? 61f : 86f);
                float rowHeight = Mathf.Max(98f, 39f + textHeight + cardHeight + 18f);
                items[i] = new FidelityMessageItem
                {
                    Message = message,
                    DisplayText = displayText,
                    HasTrialCard = hasTrialCard,
                    TrialCardId = trialCardId,
                    HasPuzzleCard = hasPuzzleCard,
                    PuzzleCardId = puzzleCardId,
                    HasBattleReportCard = hasBrCard,
                    BattleReportShareId = brShareId,
                    HasOpenDuelCard = hasDuelCard,
                    OpenDuelChallengeId = openDuelId,
                    BubbleWidth = bubble,
                    TextHeight = textHeight,
                    CardHeight = cardHeight,
                    RowHeight = rowHeight,
                };
                tops[i] = y;
                heights[i] = rowHeight;
                y += rowHeight + 10f;
            }

            _activeMessageItems = items;
            _activeMessageWidth = width;
            _renderedChatCount = count;
            _renderedChatFirstId = firstId;
            _renderedChatLastId = lastId;

            if (count == 0)
            {
                _chatVirtualList.ClearActiveRows();
                if (emptyText == null)
                    emptyText = FText(content, "SocialEmptyMessages", UiText.Get(UiTextIds.UI_SOCIAL_0045), 40, 160, width - 80, 60, 28, Muted, align: TextAlignmentOptions.Center);
                emptyText.gameObject.SetActive(true);
                float minH = content.parent is RectTransform rect && rect.rect.height > 1f ? rect.rect.height : 490f;
                content.sizeDelta = new Vector2(width, minH);
                return;
            }

            if (emptyText != null) emptyText.gameObject.SetActive(false);
            float viewMinH = content.parent is RectTransform parentRect && parentRect.rect.height > 1f ? parentRect.rect.height : 490f;
            _chatVirtualList.SetVariable(tops, heights, y, width, viewMinH, BuildFidelityMessageRow, preserveExistingRows: preserveExisting);
        }

        private void BuildFidelityMessageRow(RectTransform rowContainer, int index)
        {
            if (index < 0 || index >= _activeMessageItems.Length) return;
            var item = _activeMessageItems[index];
            var message = item.Message;
            float width = _activeMessageWidth;
            float bubble = item.BubbleWidth;
            float textHeight = item.TextHeight;
            float cardHeight = item.CardHeight;
            float rowHeight = item.RowHeight;
            string displayText = item.DisplayText;
            bool self = message.Sender == State.PlayerId;
            var person = State.Person(message.Sender);

            var row = QdaoUguiFactory.CreateRect("SocialMessage_" + message.Id, rowContainer, 0, 0, width, rowHeight);
            float avatarX = self ? width - 100 : 0, bubbleX = self ? width - 116 - bubble : 117;
            FPortrait(row, message.Sender, avatarX, 0, 98);
            float nameWidth = Mathf.Min(Mathf.Max(80, SocialState.TextLength(person.Name) * 23), bubble - 90);
            FText(row, "Sender", person.Name, bubbleX, 0, nameWidth, 32, 23, Jade);
            float levelWidth = bubble - 85 - nameWidth - 14;
            if (person.Level > 0 && levelWidth >= 65)
                FText(row, "Level", UiText.Format(UiTextIds.UI_ATTRIBUTE_0051, person.Level) + (levelWidth >= 160 ? " · " + (person.Title ?? "") : ""), bubbleX + nameWidth + 14, 0, levelWidth, 32, 18, Muted);
            bool canReport = !self && !message.Local && !State.IsPreview && message.TimeMs > 0 && State.Page == SocialPage.World;
            FText(row, "Time", message.TimeLabel, bubbleX + bubble - (canReport ? 135 : 75), 0, 75, 32, 17, Muted, align: TextAlignmentOptions.MidlineRight);
            if (canReport)
            {
                var capturedMsg = message;
                FHit(row, "SocialReport_" + message.Id, UiText.Get(UiTextIds.UI_SOCIAL_0154), bubbleX + bubble - 54, 0, 54, 32, () => ShowReportModal(State.Channel, capturedMsg), size: 17, color: Muted);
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
            FText(row, "MessageText", displayText, bubbleX + 18, 39, bubble - 36, textHeight + 4, 24, Ink, true, TextAlignmentOptions.TopLeft);
            var shareCardSkin = message.ShareCardSkinId != 0u
                ? MmorpgClient.UI.Ugui.Gameplay.AppearanceUiArt.LoadShowcaseById(message.ShareCardSkinId)
                : null;
            if (item.HasTrialCard)
            {
                ulong capturedCardId = item.TrialCardId;
                float cardY = 43 + textHeight;
                var v3Panel = shareCardSkin ?? _cachedTrialCardBg;
                if (v3Panel != null)
                {
                    var cardBg = QdaoUguiFactory.CreateImage("SocialTrialCardBg_" + message.Id, row, bubbleX + 14, cardY, bubble - 28, 56, v3Panel);
                    cardBg.type = v3Panel.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
                }
                else
                {
                    FImage(row, "exact_location_card", bubbleX + 14, cardY, bubble - 28, 56);
                }
                var replaySprite = _cachedTrialReplay;
                var replayBg = QdaoUguiFactory.CreateImage("SocialTrialReplayBg_" + message.Id, row, bubbleX + 24, cardY + 6, 148, 44, replaySprite);
                replayBg.type = replaySprite != null && replaySprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
                var replayBtn = FHit(row, "SocialTrialReplay_" + message.Id, UiText.Get(UiTextIds.UI_SOCIAL_0050), bubbleX + 24, cardY + 6, 148, 44,
                    () => HandleWatchSharedTrialReplay(capturedCardId), !State.IsPreview, size: 20, color: Ink);
                replayBtn.targetGraphic = replayBg;

                var acceptSprite = _cachedTrialAccept;
                var acceptBg = QdaoUguiFactory.CreateImage("SocialTrialChallengeBg_" + message.Id, row, bubbleX + 184, cardY + 6, 184, 44, acceptSprite);
                acceptBg.type = acceptSprite != null && acceptSprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
                var acceptBtn = FHit(row, "SocialTrialChallenge_" + message.Id, UiText.Get(UiTextIds.UI_SOCIAL_0051), bubbleX + 184, cardY + 6, 184, 44,
                    () => HandleAcceptTrialChallengeCard(capturedCardId), !State.IsPreview, size: 20, color: Cream);
                acceptBtn.targetGraphic = acceptBg;
            }
            else if (item.HasPuzzleCard)
            {
                ulong capturedPuzzleId = item.PuzzleCardId;
                float cardY = 43 + textHeight;
                var puzzleCardBg = shareCardSkin ?? _cachedPuzzleCardBg;
                if (puzzleCardBg != null)
                {
                    var cardBg = QdaoUguiFactory.CreateImage("SocialPuzzleCardBg_" + message.Id, row, bubbleX + 14, cardY, bubble - 28, 64, puzzleCardBg);
                    cardBg.type = puzzleCardBg.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
                }
                else
                {
                    FImage(row, "exact_location_card", bubbleX + 14, cardY, bubble - 28, 64);
                }
                var puzzleIcon = _cachedPuzzleIcon;
                if (puzzleIcon != null)
                {
                    var ic = QdaoUguiFactory.CreateImage("SocialPuzzleIcon_" + message.Id, row, bubbleX + 24, cardY + 12, 40, 40, puzzleIcon);
                    ic.preserveAspect = true;
                }
                var solSprite = Load("button_secondary");
                var solBg = QdaoUguiFactory.CreateImage("SocialPuzzleSolBg_" + message.Id, row, bubbleX + 74, cardY + 10, 148, 44, solSprite);
                solBg.type = solSprite != null && solSprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
                var solBtn = FHit(row, "SocialPuzzleSol_" + message.Id, UiText.Get(UiTextIds.UI_SOCIAL_0155), bubbleX + 74, cardY + 10, 148, 44,
                    () => HandleWatchTacticalPuzzleSolutionCard(capturedPuzzleId), !State.IsPreview, size: 19, color: Ink);
                solBtn.targetGraphic = solBg;

                var chalSprite = Load("button_primary");
                var chalBg = QdaoUguiFactory.CreateImage("SocialPuzzleChalBg_" + message.Id, row, bubbleX + 232, cardY + 10, 164, 44, chalSprite);
                chalBg.type = chalSprite != null && chalSprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
                var chalBtn = FHit(row, "SocialPuzzleChal_" + message.Id, UiText.Get(UiTextIds.UI_SOCIAL_0156), bubbleX + 232, cardY + 10, 164, 44,
                    () => HandleChallengeTacticalPuzzleCard(capturedPuzzleId), !State.IsPreview, size: 19, color: Cream);
                chalBtn.targetGraphic = chalBg;
            }
            else if (item.HasBattleReportCard || item.HasOpenDuelCard)
            {
                bool isReport = item.HasBattleReportCard;
                ulong capturedId = isReport ? item.BattleReportShareId : item.OpenDuelChallengeId;
                float cardY = 43 + textHeight;
                var v3Panel = shareCardSkin ?? _cachedTrialCardBg;
                if (v3Panel != null)
                {
                    var cardBg = QdaoUguiFactory.CreateImage("SocialShareCardBg_" + message.Id, row, bubbleX + 14, cardY, bubble - 28, 56, v3Panel);
                    cardBg.type = v3Panel.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
                }
                else
                {
                    FImage(row, "exact_location_card", bubbleX + 14, cardY, bubble - 28, 56);
                }
                var btnSprite = isReport ? _cachedTrialReplay : _cachedTrialAccept;
                var btnBg = QdaoUguiFactory.CreateImage("SocialShareActionBg_" + message.Id, row, bubbleX + 24, cardY + 6, 200, 44, btnSprite);
                btnBg.type = btnSprite != null && btnSprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
                string btnLabel = UiText.Get(isReport ? UiTextIds.GAME_SHARE_CHAT_REPLAY_BTN : UiTextIds.GAME_SHARE_CHAT_ACCEPT_DUEL_BTN);
                var actionBtn = FHit(row, "SocialShareAction_" + message.Id, btnLabel, bubbleX + 24, cardY + 6, 200, 44,
                    () =>
                    {
                        if (isReport) HandleWatchSharedBattleReportCard(capturedId);
                        else HandleAcceptOpenDuelShareCard(capturedId);
                    }, !State.IsPreview, size: 20, color: isReport ? Ink : Cream);
                actionBtn.targetGraphic = btnBg;
            }
            else if (cardHeight > 0)
            {
                var card = message.Card;
                float cardY = 43 + textHeight;
                if (card == "bamboo")
                {
                    FImage(row, "exact_location_card", bubbleX + 16, cardY, 296, 47);
                    FText(row, "SocialCardLabel_" + message.Id, UiText.Get(UiTextIds.UI_SOCIAL_0053), bubbleX + 68, cardY + 6, 214, 35, 21, Ink);
                    FHit(row, "SocialCard_" + message.Id, "", bubbleX + 16, cardY, 296, 47, () => ShowCard(card));
                }
                else
                {
                    FImage(row, "exact_item_card", bubbleX + 16, cardY, 251, 78);
                    Art(row, card == "talisman" ? "icon-talisman" : "round_badge_taiji", bubbleX + 26, cardY + 10, 62, 59, true);
                    FText(row, "SocialCardLabel_" + message.Id, card == "talisman" ? UiText.Get(UiTextIds.UI_SOCIAL_0101) : UiText.Get(UiTextIds.UI_SOCIAL_0102), bubbleX + 104, cardY + 8, 132, 33, 22, Ink);
                    FHit(row, "SocialCard_" + message.Id, "", bubbleX + 16, cardY, 251, 78, () => ShowCard(card));
                }
            }
        }
        private void RenderFidelityWorld()
        {
            // 左栏：聊天频道侧栏金线卡（还原 world_skin 独立左栏、频道胶囊、太极徽与文明言谈铭牌）
            var leftCard = FImage(_fidelityContent, "inner_card", 154f, 154f, 308f, 608f);
            leftCard.name = "WorldLeftChannelCard";
            leftCard.raycastTarget = false;
            var leftHeadPlaque = FImage(_fidelityContent, "section_plaque", 174f, 162f, 268f, 44f);
            leftHeadPlaque.raycastTarget = false;
            FText(_fidelityContent,"ChannelHeading",UiText.Get(UiTextIds.UI_SOCIAL_0157),184,162,248,44,24,Cream,align:TextAlignmentOptions.Center);

            int index=0;
            foreach(var channel in SocialState.ChatChannels)
            {
                var captured=channel;
                bool active = State.Channel == channel;
                FPillButton(_fidelityContent, "SocialChannel_" + channel, SocialState.ChannelName(channel),
                    176f, 222f + index * 72f, 264f, 58f, () =>
                    {
                        _forceBottom = true;
                        State.SelectChannel(captured);
                        if (!State.IsPreview && State.Supports(captured)) RefreshRequested?.Invoke(captured);
                    }, primary: active, enabled: true, size: 26f);
                index++;
            }

            var taijiBadge = Art(_fidelityContent, "round_badge_taiji", 256f, 548f, 104f, 104f, true);
            taijiBadge.raycastTarget = false;
            taijiBadge.color = new Color(1f, 1f, 1f, 0.92f);
            var noticePlate = FImage(_fidelityContent, "inner_card", 172f, 696f, 272f, 50f);
            noticePlate.raycastTarget = false;
            FText(_fidelityContent,"CommunityNotice",UiText.Get(UiTextIds.UI_SOCIAL_0160),180,696,256,50,20,Ink,align:TextAlignmentOptions.Center);

            // 右栏：世界聊天主内容金线卡（顶栏频道说明 + 淡墨山水宣纸底 + 底部内凹输入框/表情/分享/发送）
            var rightCard = FImage(_fidelityContent, "inner_card", 476f, 154f, 1300f, 608f);
            rightCard.name = "WorldRightChatCard";
            rightCard.raycastTarget = false;
            FHairline(_fidelityContent, "WorldSubHeaderRule", 496f, 204f, 1260f);
            FHairline(_fidelityContent, "WorldComposerTopRule", 496f, 686f, 1260f);

            var mtnWatermark = FImage(_fidelityContent, "mountain_strip", 492f, 578f, 1268f, 102f);
            mtnWatermark.raycastTarget = false;
            mtnWatermark.color = new Color(1f, 1f, 1f, 0.34f);

            FText(_fidelityContent,"WorldHeading",UiText.Format(UiTextIds.UI_SOCIAL_0158,SocialState.ChannelName(State.Channel)),504,161,168,40,27,Jade);
            FText(_fidelityContent,"WorldDescription",UiText.Get(UiTextIds.UI_SOCIAL_0159),674,163,676,36,20,Muted);

            if(!State.Supports(State.Channel))
            {
                var emptyPlate = FImage(_fidelityContent, "row_selected", 620f, 350f, 1012f, 148f);
                emptyPlate.raycastTarget = false;
                FText(_fidelityContent,"SocialUnavailable",UiText.Get(UiTextIds.UI_SOCIAL_0161),650,360,952,128,27,Jade,true,TextAlignmentOptions.Center);
                return;
            }
            _chatScroll=Scroll(_fidelityContent,"SocialChatScroll",504,210,1240,470,out var content);
            _worldChatContent=content;
            _worldEmptyText=null;
            BindFidelityMessages(_chatScroll,content,State.Messages(State.Channel),1224f,ref _worldEmptyText,allowPreserve:false);
            _chatScroll.onValueChanged.AddListener(_=>UpdateLatest());

            FPillButton(_fidelityContent, "SocialPasteCode", UiText.Get(UiTextIds.GAME_SHARE_PASTE_CODE_BTN),
                1360f, 162f, 120f, 36f, HandlePasteDeepLinkCode,
                primary: false, enabled: !State.IsPreview, size: 18f);

            var latest = FPillButton(_fidelityContent, "SocialLatest", UiText.Get(UiTextIds.UI_SOCIAL_0042),
                1488f, 162f, 158f, 36f, () =>
                {
                    _chatScroll.verticalNormalizedPosition = 0;
                    _chatVirtualList?.SyncNow();
                    State.MarkRead(State.Channel);
                    UpdateLatest();
                    if (!State.IsPreview && State.IsReady && !State.Busy && !State.RequiresReconnect) RefreshRequested?.Invoke(State.Channel);
                }, primary: false, enabled: true, size: 19f);
            _latestLabel=latest.GetComponentInChildren<TMP_Text>();

            _worldRefreshButton = FPillButton(_fidelityContent, "SocialRefresh", UiText.Get(UiTextIds.UI_BATTLE_0456),
                1654f, 162f, 102f, 36f, () => RefreshRequested?.Invoke(State.Channel),
                primary: false, enabled: !State.IsPreview && State.IsReady && !State.Busy && !State.RequiresReconnect, size: 19f);

            _worldEmojiButton = FPillButton(_fidelityContent, "SocialEmoji", UiText.Get(UiTextIds.UI_SOCIAL_0057),
                496f, 696f, 86f, 52f, ShowEmoji, primary: false, enabled: State.CanSend(State.Channel), size: 21f);
            FPillButton(_fidelityContent, "SocialShare", UiText.Get(UiTextIds.UI_GAMEPLAY_0317),
                590f, 696f, 86f, 52f, ShowShare, primary: false, enabled: State.IsPreview, size: 21f);

            _composer=FInput(_fidelityContent,"SocialComposer",UiText.Format(UiTextIds.UI_SOCIAL_0162,SocialState.ChannelName(State.Channel)),State.Draft(State.Channel),
                700,700,720,44,true,0,boxExtraRight:96f);
            _composer.interactable=State.CanSend(State.Channel);
            _counter=FText(_fidelityContent,"SocialCharacterCount","0/120",1424,701,88,42,20,Muted,align:TextAlignmentOptions.MidlineRight);

            _send = FPillButton(_fidelityContent, "SocialSend", UiText.Get(UiTextIds.UI_BATTLE_0407),
                1544f, 693f, 212f, 58f, () => SendComposer(false), primary: true, enabled: true, size: 28f);

            _composer.onValueChanged.AddListener(value=>{State.SetDraft(State.Channel,value);UpdateComposer(false);});
            var keys=_composer.gameObject.AddComponent<SocialComposerKeyboard>();keys.Field=_composer;keys.Send=()=>SendComposer(false);
            UpdateComposer(false);
        }
    }
}
