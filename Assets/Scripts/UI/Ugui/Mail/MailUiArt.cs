using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.Mail
{
    public static class MailUiArt
    {
        public const string Root = "UI/Ugui/MailV1/";
        private const string TeamCommonRoot = "UI/Ugui/TeamStyleCommon/";
        public static readonly Color Ink = QdaoUguiTheme.Html("#1C2622"), Muted = QdaoUguiTheme.Html("#4E4A3E"),
            Jade = QdaoUguiTheme.Html("#2E6650"), Cream = QdaoUguiTheme.Html("#FAF3E3"),
            Gold = QdaoUguiTheme.Html("#B59A64"), Line = QdaoUguiTheme.Html("#C7B58B");
        public static TMP_FontAsset BodyFont => QdaoUguiTheme.ResolveFont();
        public static Sprite Load(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Contains("/") || key.Contains("\\") || key.Contains("..") || key.Contains(":")) return null;
            string teamKey = key switch
            {
                "window_frame" or "mail_empty_frame" => "win_frame_9slice",
                "content_panel" or "mail_system_letter_frame" or "mail_row_normal" => "win_card_9slice",
                "mail_row_selected" => "win_card_selected_9slice",
                "button_primary" or "mail_button_all" or "mail_button_claim" or "mail_tab_selected" => "win_btn_primary",
                "button_secondary" or "mail_button_clean" or "mail_button_delete" or "mail_button_event" or "mail_tab_normal" => "win_btn_secondary",
                "close_button" or "mail_close" => "win_close_btn",
                "close_tassel" => "win_close_tassel",
                _ => null
            };
            if (teamKey != null)
            {
                var ts = QdaoUguiTheme.LoadSprite(TeamCommonRoot + teamKey);
                if (ts != null) return ts;
            }
            return Resources.Load<Sprite>(Root + key);
        }
        public static Image Art(UnityEngine.Transform parent,string key,float x,float y,float w,float h,bool aspect=false)
        {
            var image=QdaoUguiFactory.CreateImage(key,parent,x,y,w,h,Load(key));
            image.type=!aspect&&image.sprite!=null&&image.sprite.border.sqrMagnitude>0?Image.Type.Sliced:Image.Type.Simple;
            image.preserveAspect=aspect; image.raycastTarget=false; return image;
        }
        public static TextMeshProUGUI Label(UnityEngine.Transform parent,string name,string value,float x,float y,float w,float h,
            float size=28,Color? color=null,bool wrap=false,bool title=false,TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft)
        {
            var text=QdaoUguiFactory.CreateText(name,parent,x,y,w,Mathf.Max(h,size*1.6f),value,size,color??Ink,align);
            if(title) QdaoUguiTheme.ApplyTypography(text, size>=38f && text.color.r+text.color.g>1.4f ? QdaoUiTypographyRole.Title : QdaoUiTypographyRole.Heading);
            else QdaoUguiTheme.ApplyTypographyAuto(text);
            text.richText=false;
            text.textWrappingMode=wrap?TextWrappingModes.Normal:TextWrappingModes.NoWrap;
            text.overflowMode=wrap?TextOverflowModes.Overflow:TextOverflowModes.Ellipsis; return text;
        }
        public static Button Button(UnityEngine.Transform parent,string name,string label,float x,float y,float w,float h,
            Action click,bool primary=false,float size=28,string key=null)
        {
            key??=primary?"button_primary":"button_secondary";
            var button=QdaoUguiFactory.CreateArtButton(name,parent,x,y,w,h,Load(key),out var image);
            image.type=image.sprite!=null&&image.sprite.border.sqrMagnitude>0?Image.Type.Sliced:Image.Type.Simple;
            button.navigation=new Navigation {mode=Navigation.Mode.Automatic};
            var colors=button.colors;colors.highlightedColor=new Color(1,.96f,.82f);
            colors.selectedColor=new Color(1,.93f,.68f);colors.disabledColor=primary?new Color(.82f,.88f,.84f,.88f):new Color(.88f,.87f,.84f,.80f);button.colors=colors;
            if(click!=null)button.onClick.AddListener(()=>click());
            if(!string.IsNullOrEmpty(label)){
                var caption=Label(button.transform,"ButtonLabel",label,14,(h-size*1.6f)/2,w-28,size*1.6f,size,
                    primary?Cream:QdaoUguiTheme.GuildRichInk,align:TextAlignmentOptions.Center);
                QdaoUguiTheme.ApplyTypography(caption, primary?QdaoUiTypographyRole.Primary:QdaoUiTypographyRole.Heading);
            }
            return button;
        }
        public static void SetLabel(Button button,string value)
        {var text=button.GetComponentInChildren<TMP_Text>();if(text!=null)text.text=value;}
        public static Image Solid(UnityEngine.Transform parent,string name,float x,float y,float w,float h,Color color,bool hit=false)
        {var image=QdaoUguiFactory.CreateImage(name,parent,x,y,w,h,null,hit);image.color=color;return image;}
        public static void Clear(UnityEngine.Transform parent)
        {
            for(int i=parent.childCount-1;i>=0;i--){var child=parent.GetChild(i).gameObject;child.SetActive(false);
                if(Application.isPlaying)UnityEngine.Object.Destroy(child);else UnityEngine.Object.DestroyImmediate(child);}
        }
        public static ScrollRect Scroll(UnityEngine.Transform parent,string name,float x,float y,float w,float h,out RectTransform content)
        {
            var outer=QdaoUguiFactory.CreateRect(name,parent,x,y,w,h);
            var hit=outer.gameObject.AddComponent<Image>();hit.color=new Color(1,1,1,.001f);
            var scroll=outer.gameObject.AddComponent<ScrollRect>();scroll.horizontal=false;scroll.vertical=true;
            scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=42;
            var viewport=QdaoUguiFactory.CreateRect("Viewport",outer,0,0,w-18,h);viewport.gameObject.AddComponent<RectMask2D>();
            content=QdaoUguiFactory.CreateRect("Content",viewport,0,0,w-22,h);
            scroll.viewport=viewport;scroll.content=content;
            var track=QdaoUguiFactory.CreateRect("Scrollbar",outer,w-12,0,9,h);track.gameObject.AddComponent<Image>().color=new Color(.45f,.42f,.3f,.13f);
            var bar=track.gameObject.AddComponent<Scrollbar>();bar.direction=Scrollbar.Direction.BottomToTop;
            var handle=QdaoUguiFactory.CreateStretch("Handle",track,Vector4.zero);var image=handle.gameObject.AddComponent<Image>();image.color=Gold;
            bar.targetGraphic=image;bar.handleRect=handle;scroll.verticalScrollbar=bar;
            scroll.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;return scroll;
        }
    }
}
