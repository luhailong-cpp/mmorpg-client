using MmorpgClient.UI.Viewport;
using UnityEngine;

namespace MmorpgClient.UI.Ugui.Team
{
    /// <summary>
    /// 组队主窗口（TeamWindow）原生 1080×1920 竖屏重排分部类：
    /// - 横屏 100% 恢复 1931×814 左右双栏原图坐标；
    /// - 竖屏重构为 996×1480 上下双舱（上舱保持 851×516 原生 1.0x 队员卡片区，下舱保持 619×399 原生 1.0x 申请/受邀区，底部两排大拇指操作栏）。
    /// </summary>
    public sealed partial class TeamWindow
    {
        private readonly PortraitLayoutSnapshot _portraitSnapshot = new PortraitLayoutSnapshot();
        private bool _isPortraitLayout;

        public bool IsPortraitMode => _isPortraitLayout;

        public void ApplyViewportLayout(ViewportSnapshot snapshot)
        {
            if (_frame == null) return;
            _isPortraitLayout = snapshot.IsPortrait;
            var fit = _frame.GetComponent<QdaoMaster1to1Fit>();

            if (!snapshot.IsPortrait)
            {
                _portraitSnapshot.RestoreAll();
                SetRuleVisibility(true);
                fit?.Configure(1931f, 814f, 1744f, 814f);
                return;
            }

            const float fw = 996f;
            const float fh = 1480f;
            _portraitSnapshot.PlaceCentered(_frame, fw, fh);
            fit?.Configure(fw, fh);
            SetRuleVisibility(false);

            var skin = _frame.Find("TeamSkin") as RectTransform;
            if (skin != null)
            {
                _portraitSnapshot.PlaceTopLeft(skin, 16f, 48f, fw - 32f, fh - 64f);
                var well = skin.Find("InnerChamberWell") as RectTransform;
                if (well != null) _portraitSnapshot.PlaceTopLeft(well, 18f, 30f, fw - 68f, fh - 112f);
                var grain = skin.Find("PaperGrainOverlay") as RectTransform;
                if (grain != null) _portraitSnapshot.PlaceTopLeft(grain, 16f, 16f, fw - 64f, fh - 96f);
            }

            var plaque = _frame.Find("TeamTitlePlaque") as RectTransform;
            if (plaque != null) _portraitSnapshot.PlaceTopLeft(plaque, (fw - 560f) * 0.5f, -14f, 560f, 102f);
            if (_close != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_close.transform, fw - 88f, -6f, 104f, 108f);
            var tassel = _frame.Find("CloseTassel") as RectTransform;
            if (tassel != null) _portraitSnapshot.PlaceTopLeft(tassel, fw - 28f, 80f, 62f, 142f);

            // 顶部队伍摘要行
            if (_summary != null) _portraitSnapshot.PlaceTopLeft(_summary.rectTransform, 56f, 86f, 520f, 38f);
            if (_teamNumber != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_teamNumber.transform, 56f, 84f, 520f, 42f);
            if (_leaderState != null) _portraitSnapshot.PlaceTopLeft(_leaderState.rectTransform, fw - 216f, 82f, 160f, 44f);

            // 上舱：队员列表（保留 851×516 原生 1:1 尺寸，零卡片压缩）
            var leftCard = _frame.Find("TeamMembersInnerCard") as RectTransform;
            if (leftCard != null) _portraitSnapshot.PlaceTopLeft(leftCard, 56f, 136f, 884f, 588f);
            if (_memberPrevious != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_memberPrevious.transform, 488f, 146f, 82f, 38f);
            if (_memberPageLabel != null) _portraitSnapshot.PlaceTopLeft(_memberPageLabel.rectTransform, 576f, 146f, 84f, 38f);
            if (_memberNext != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_memberNext.transform, 666f, 146f, 82f, 38f);
            if (_memberCount != null) _portraitSnapshot.PlaceTopLeft(_memberCount.rectTransform, 756f, 146f, 164f, 36f);
            if (_members != null) _portraitSnapshot.PlaceTopLeft(_members, 72f, 194f, 851f, 516f);

            // 下舱：申请与受邀列表（保留 619×399 原生 1:1 尺寸居中）
            var rightCard = _frame.Find("TeamApplicationsInnerCard") as RectTransform;
            if (rightCard != null) _portraitSnapshot.PlaceTopLeft(rightCard, 56f, 738f, 884f, 524f);
            if (_applicationTitle != null) _portraitSnapshot.PlaceTopLeft(_applicationTitle.rectTransform, 84f, 748f, 240f, 44f);
            var countBadge = _frame.Find("ApplicationCountBadge") as RectTransform;
            if (countBadge != null) _portraitSnapshot.PlaceTopLeft(countBadge, 332f, 748f, 46f, 44f);
            if (_applicationCount != null) _portraitSnapshot.PlaceTopLeft(_applicationCount.rectTransform, 334f, 748f, 42f, 44f);
            if (_applicationPrevious != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_applicationPrevious.transform, 672f, 752f, 72f, 38f);
            if (_applicationPageLabel != null) _portraitSnapshot.PlaceTopLeft(_applicationPageLabel.rectTransform, 748f, 752f, 68f, 38f);
            if (_applicationNext != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_applicationNext.transform, 820f, 752f, 72f, 38f);
            if (_applications != null) _portraitSnapshot.PlaceTopLeft(_applications, (fw - 619f) * 0.5f, 804f, 619f, 399f);
            if (_status != null) _portraitSnapshot.PlaceTopLeft(_status.rectTransform, 76f, 1212f, fw - 152f, 40f);

            // 底部两排操作与语音条
            if (_footerSync != null) _portraitSnapshot.PlaceTopLeft(_footerSync.rectTransform, 64f, 1278f, 240f, 46f);
            if (_voiceBar != null) _portraitSnapshot.PlaceTopLeft(_voiceBar, 320f, 1278f, 280f, 46f);
            if (_refresh != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_refresh.transform, fw - 244f, 1272f, 188f, 58f);

            const float actY = 1348f;
            const float actW = 210f;
            const float actH = 72f;
            if (_startMatch != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_startMatch.transform, 56f, actY, actW, actH);
            if (_invite != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_invite.transform, 282f, actY, actW, actH);
            if (_disband != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_disband.transform, 508f, actY, actW, actH);
            if (_create != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_create.transform, 508f, actY, actW, actH);
            if (_leave != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_leave.transform, 730f, actY, actW, actH);
            if (_apply != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_apply.transform, 730f, actY, actW, actH);
        }

        private void SetRuleVisibility(bool landscapeOnlyVisible)
        {
            if (_frame == null) return;
            for (int i = 0; i < _frame.childCount; i++)
            {
                var c = _frame.GetChild(i);
                if (c == null) continue;
                string n = c.name;
                if (n == "TeamApplyHintRuleL" || n == "TeamApplyHintRuleR" || n == "section_header" || n == "status_online")
                    c.gameObject.SetActive(landscapeOnlyVisible);
            }
        }
    }
}
