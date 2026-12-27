using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;
namespace MmorpgClient.UI.Ugui.Attribute
{
    public sealed partial class AttributePanel
    {
        private TMP_Text _identityName, _identityLevel, _overviewExpLabel;

        // Account metadata can arrive independently of an attribute response. Refresh just these
        // labels while visible; no attribute rebuild, requests, or pending allocation mutations.
        internal void RefreshIdentity()
        {
            if (_identityName == null || _identityLevel == null) return;
            string name = _owner?.RoleName;
            name = string.IsNullOrWhiteSpace(name) ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0050) : name.Trim();
            if (_identityName.text != name) _identityName.text = name;
            string profession = (_owner?.RoleClassId ?? 0) switch
            {
                1 => UiText.Get(UiTextIds.GAME_BATTLE_0131), 2 => UiText.Get(UiTextIds.GAME_BATTLE_0132), 3 => UiText.Get(UiTextIds.GAME_BATTLE_0133), 4 => UiText.Get(UiTextIds.GAME_BATTLE_0134), _ => string.Empty
            };
            string level = _panel != null && _panel.Level > 0 ? UiText.Format(UiTextIds.UI_ATTRIBUTE_0051,_panel.Level) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0052);
            string detail = string.IsNullOrEmpty(profession) ? level : profession + " · " + level;
            if (_identityLevel.text != detail) _identityLevel.text = detail;
            if (_overviewExpLabel != null)
            {
                var expSnap = MmorpgClient.Game.CoreLoop.PlayerProgressionModels.BuildExpSnapshot(_panel);
                string expText = expSnap != null ? expSnap.CompactExpText : level;
                if (_overviewExpLabel.text != expText) _overviewExpLabel.text = expText;
            }
        }

        private void ApplyFidelityLayout()
        {
            AttributeFidelityLayout.Header(_root,UiText.Get(UiTextIds.UI_ATTRIBUTE_0053));
            AttributeFidelityLayout.ObjectTabs(_root,false);
            EnsureSectionCard("ExactLeftOverviewCard",64f,124f,614f,706f);
            EnsureSectionCard("ExactRightAllocCard",756f,124f,1468f,706f);
            // Name/class come from the active account role; AttributePanelInfo remains the level source.
            _identityName=AttributeFidelityLayout.Text(_root,"ExactIdentityName",81.6f,145.6f,330,67.2f,UiText.Get(UiTextIds.UI_ATTRIBUTE_0050),44.8f,AttributeFidelityLayout.Ink);
            _identityName.richText=false;_identityName.enableAutoSizing=true;
            _identityName.fontSizeMin=25.6f;_identityName.fontSizeMax=44.8f;
            _identityName.overflowMode=TextOverflowModes.Ellipsis;
            var level=_panel!=null&&_panel.Level>0?UiText.Format(UiTextIds.UI_ATTRIBUTE_0051,_panel.Level):UiText.Get(UiTextIds.UI_ATTRIBUTE_0052);
            _identityLevel=AttributeFidelityLayout.Text(_root,"ExactIdentityLevel",417.6f,145.6f,238.4f,67.2f,level,20.8f,AttributeFidelityLayout.Muted,true);
            _identityLevel.richText=false;_identityLevel.alignment=TextAlignmentOptions.MidlineRight;
            _identityLevel.enableAutoSizing=true;_identityLevel.fontSizeMin=14f;_identityLevel.fontSizeMax=20.8f;
            AttributeFidelityLayout.Rule(_root,"ExactIdentityRule",81.6f,224,574.4f);
            var overviewHeading=AttributeFidelityLayout.Text(_root,"V10OverviewHeading",81.6f,254.4f,300,43.2f,UiText.Get(UiTextIds.UI_ATTRIBUTE_0054),33.6f,AttributeFidelityLayout.Ink);
            QdaoUguiTheme.ApplyEmphasisTypography(overviewHeading, true);
            _overviewExpLabel=AttributeFidelityLayout.Text(_root,"ExactOverviewLevel",360,254.4f,296,43.2f,level,20.8f,AttributeFidelityLayout.Muted,true);
            _overviewExpLabel.richText=false;_overviewExpLabel.alignment=TextAlignmentOptions.MidlineRight;
            _overviewExpLabel.enableAutoSizing=true;_overviewExpLabel.fontSizeMin=13f;_overviewExpLabel.fontSizeMax=20.8f;
            RefreshIdentity();
            for(int i=0;i<6;i++)
            {
                float y=318.4f+i*68.8f;
                AttributeFidelityLayout.Place(_root,$"Stat{i}Label",86.4f,y,104,56);
                AttributeFidelityLayout.Place(_root,$"Stat{i}ValuePlate",185.6f,y,470.4f,56);
                AttributeFidelityLayout.Place(_statValues[i].rectTransform,211.2f,y,419.2f,56);
                AttributeFidelityLayout.Font(_statValues[i],35.2f,AttributeFidelityLayout.Ink);
                AttributeFidelityLayout.Font(AttributeFidelityLayout.Find(_root,$"Stat{i}Label")?.GetComponent<TMP_Text>(),32,AttributeFidelityLayout.Muted);
            }
            AttributeFidelityLayout.Place(_root,"ColumnDivider",704,134.4f,20.8f,680);
            var divider=AttributeFidelityLayout.Find(_root,"ColumnDivider")?.GetComponent<Image>();if(divider!=null)divider.preserveAspect=false;
            AttributeFidelityLayout.Button(_schemeButton,1928,134.4f,268.8f,75.2f,32);
            AttributeFidelityLayout.Place(_schemeDropdown,1928,211.2f,268.8f,_schemeOptions.Count*75.2f);
            AttributeFidelityLayout.Place(_root,"SchemeArrow",232,28,25.6f,19.2f);
            for(int i=0;i<_schemeOptions.Count;i++)AttributeFidelityLayout.Button(_schemeOptions[i],0,i*75.2f,268.8f,72,29);
            AttributeFidelityLayout.Text(_root,"ExactElementLabel",81.6f,736,250,32,UiText.Get(UiTextIds.UI_ATTRIBUTE_0055),20.8f,AttributeFidelityLayout.Muted,true);
            AttributeFidelityLayout.Text(_root,"ExactElementValue",560,736,96,32,"—",20.8f,AttributeFidelityLayout.Value,true).alignment=TextAlignmentOptions.MidlineRight;
            AttributeFidelityLayout.Text(_root,"ExactDirectionLabel",81.6f,785.6f,250,32,UiText.Get(UiTextIds.UI_ATTRIBUTE_0056),20.8f,AttributeFidelityLayout.Muted,true);
            AttributeFidelityLayout.Text(_root,"ExactDirectionValue",560,785.6f,96,32,"—",20.8f,AttributeFidelityLayout.Value,true).alignment=TextAlignmentOptions.MidlineRight;
            AttributeFidelityLayout.Text(_root,"ExactSchemeLabel",1784,137.6f,128,75.2f,UiText.Get(UiTextIds.UI_ATTRIBUTE_0057),20.8f,AttributeFidelityLayout.Muted,true);
            AttributeFidelityLayout.Place(_allocationRoot,0,0,AttributeFidelityLayout.Width,AttributeFidelityLayout.Height);
            AttributeFidelityLayout.Button(_tabs[0],784,134.4f,328,78.4f,38.4f);
            AttributeFidelityLayout.Place(_root,"RemainNotice",784,258.4f,44.8f,44.8f);
            AttributeFidelityLayout.Place(_remainText.rectTransform,846.4f,246.4f,1134.4f,68.8f);AttributeFidelityLayout.Font(_remainText,33.6f,AttributeFidelityLayout.Ink);
            AttributeFidelityLayout.Summary(_root,_remainText,784,246.4f,1412.8f,
                ()=>{var pool=FindPool(_activePoolId);return pool!=null&&pool.Unlocked
                    ?UiText.Format(UiTextIds.UI_ATTRIBUTE_0058,(string.IsNullOrEmpty(pool.Name)?UiText.Get(UiTextIds.UI_ATTRIBUTE_0015):pool.Name),RemainingAfterPending())
                    :_remainText.text;},()=>PendingDelta(),()=>FindPool(_activePoolId)?.Unlocked??false);
            AttributeFidelityLayout.Place(_root,"PointsViewport",784,329.6f,1412.8f,337.6f);
            int active=0;for(int i=0;i<_rows.Length;i++){AttributeFidelityLayout.Point(_rows[i],0,i*86.4f,1412.8f);if(_rows[i].Rect.gameObject.activeSelf)active++;}
            _rowsRoot.sizeDelta=new Vector2(1412.8f,Mathf.Max(337.6f,active*86.4f-8));
            AttributeFidelityLayout.Place(_statusText.rectTransform,784,676.8f,1412.8f,38.4f);AttributeFidelityLayout.Font(_statusText,19.2f,null,true);
            if(string.IsNullOrEmpty(_statusText.text))_statusText.text=UiText.Get(UiTextIds.UI_ATTRIBUTE_0059);
            AttributeFidelityLayout.Button(_resetButton,784,731.2f,376.9f,84.8f,38.4f);
            AttributeFidelityLayout.Button(_autoButton,1189.7f,731.2f,414.6f,84.8f,38.4f);
            AttributeFidelityLayout.Button(_confirmButton,1633.1f,731.2f,563.7f,84.8f,38.4f);
            var menu=AttributeFidelityLayout.MoreMenu(_root,496);
            var navigation=new[]{_attributeNavigation,_allocationNavigation,_combatNavigation};
            for(int i=0;i<navigation.Length;i++)
            {bool selected=i==0?_page==PanelPage.Overview:i==1?_page==PanelPage.Allocation:_page==PanelPage.Combat;AttributeFidelityLayout.MenuAction(menu,navigation[i],i,selected);}
            AttributeFidelityLayout.MenuAction(_root,menu,"SkillTab",3);
            AttributeFidelityLayout.MenuAction(_root,menu,"EquipmentEntry",4);
            AttributeFidelityLayout.MenuAction(menu,_createSchemeButton,5);
            AttributeFidelityLayout.MenuAction(menu,_renameSchemeButton,6);
            AttributeFidelityLayout.Footer(_root,UiText.Get(UiTextIds.UI_ATTRIBUTE_0060),()=>SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0061)));
            AttributeFidelityLayout.Place(_overviewRoot,784,160,1412.8f,570);AttributeFidelityLayout.Place(_combatRoot,784,160,1412.8f,570);
            if(_renamePopup!=null&&_renamePopup.gameObject.activeSelf)_renamePopup.SetAsLastSibling();
            ApplyPortraitLayoutIfNeeded();
        }

        private void EnsureSectionCard(string name,float x,float y,float w,float h)
        {
            var rect=AttributeFidelityLayout.Find(_root,name);
            Image img;
            if(rect==null)
            {
                img=QdaoUguiFactory.CreateImage(name,_root,x,y,w,h,null,raycastTarget:false);
                rect=img.rectTransform;
            }
            else
            {
                img=rect.GetComponent<Image>()??rect.gameObject.AddComponent<Image>();
                AttributeFidelityLayout.Place(rect,x,y,w,h);
            }
            CharacterAttributeVisuals.Skin(img,"card");
            img.raycastTarget=false;
            rect.gameObject.SetActive(true);
            var mtn=_root.Find("TeamBottomMountain");
            int targetIdx=mtn!=null?mtn.GetSiblingIndex()+1:0;
            if(rect.GetSiblingIndex()>targetIdx)rect.SetSiblingIndex(targetIdx);
        }
    }
}
