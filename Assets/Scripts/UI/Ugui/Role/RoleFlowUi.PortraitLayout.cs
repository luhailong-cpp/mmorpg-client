using MmorpgClient.UI.Viewport;
using TMPro;
using UnityEngine;

namespace MmorpgClient.UI.Ugui.Role
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 选角与创角流程（RoleFlowUi）原生 1080×1920 竖屏重排扩展：
    /// - 横屏恢复原始 2560×1080 三栏坐标（左选角/门派卷轴 + 中立绘 + 右详情卷轴）；
    /// - 竖屏重构为「上部角色立绘与换装展示 + 中部选角列表/2×2门派创角舱 + 底部大拇指返回/进入操作栏」，
    ///   并完全避让小游戏右上角原生胶囊与底部 Home 条。
    /// </summary>
    public sealed partial class RoleFlowUi
    {
        private readonly PortraitLayoutSnapshot _portraitSnapshot = new PortraitLayoutSnapshot();
        private bool _isPortraitLayout;

        public bool IsPortraitMode => _isPortraitLayout;

        public void ApplyViewportLayout(ViewportSnapshot snapshot)
        {
            if (_designRoot == null) return;
            _isPortraitLayout = snapshot.IsPortrait;

            if (!snapshot.IsPortrait)
            {
                _portraitSnapshot.RestoreAll();
                var rightShell = _designRoot.Find("RoleRightTeamShell");
                if (rightShell != null) rightShell.gameObject.SetActive(true);
                if (_creating) ApplyCreationDetails();
                else ApplySelectionDetails();
                ReflowRoleCardsForOrientation();
                return;
            }

            var band = UiSafeFrame.ComputeTopHeaderSafeBand(snapshot);
            float designW = snapshot.DesignWidthPx;
            float designH = snapshot.DesignHeightPx;
            float topY = Mathf.Max(20f, band.BelowCapsuleTopPx + 8f);
            float bottomLimit = designH - snapshot.LogicalSafeBottomInsetPx - 20f;

            // 1. 满屏山水底图（覆盖至 21:9 长竖屏零黑边）
            var bg = _designRoot.Find("RoleOriginalShell") as RectTransform;
            if (bg != null)
            {
                float coverH = Mathf.Max(designH + 640f, 2560f);
                float coverW = coverH * (2560f / 1080f);
                _portraitSnapshot.PlaceTopLeft(bg, (designW - coverW) * 0.5f, (designH - coverH) * 0.5f, coverW, coverH);
            }

            // 2. 上部角色立绘与换装区
            float heroW = 456f;
            float heroH = 488f;
            float heroY = topY + 56f;
            if (_hero != null)
                _portraitSnapshot.PlaceTopLeft(_hero.rectTransform, (designW - heroW) * 0.5f, heroY, heroW, heroH);

            if (_previousAppearanceButton != null)
            {
                _portraitSnapshot.PlaceTopLeft(_previousAppearanceButton.Rect, 36f, heroY + 190f, 208f, 84f);
                _portraitSnapshot.PlaceTopLeft(_previousAppearanceButton.Label.rectTransform, 14f, 8f, 180f, 68f);
            }
            if (_nextAppearanceButton != null)
            {
                _portraitSnapshot.PlaceTopLeft(_nextAppearanceButton.Rect, designW - 244f, heroY + 190f, 208f, 84f);
                _portraitSnapshot.PlaceTopLeft(_nextAppearanceButton.Label.rectTransform, 14f, 8f, 180f, 68f);
            }

            var appCaption = _createRoot != null ? _createRoot.Find("AppearanceCaption") as RectTransform : null;
            if (appCaption != null)
                _portraitSnapshot.PlaceTopLeft(appCaption, (designW - 520f) * 0.5f, topY, 520f, 76f);
            if (_appearanceLabel != null)
                _portraitSnapshot.PlaceTopLeft(_appearanceLabel.rectTransform, (designW - 496f) * 0.5f, topY + 4f, 496f, 40f);
            if (_appearanceDetails != null)
                _portraitSnapshot.PlaceTopLeft(_appearanceDetails.rectTransform, (designW - 496f) * 0.5f, topY + 44f, 496f, 28f);

            // 3. 中下主宣纸舱（复用 RoleLeftTeamShell 作为 992px 宽主舱，隐藏右侧冗余空壳）
            float actionBarH = 104f;
            float actionY = bottomLimit - actionBarH;
            float chamberY = heroY + heroH + 34f;
            float chamberW = 992f;
            float chamberX = (designW - chamberW) * 0.5f;
            float chamberH = Mathf.Max(540f, actionY - chamberY - 14f);

            var leftShell = _designRoot.Find("RoleLeftTeamShell") as RectTransform;
            if (leftShell != null)
            {
                _portraitSnapshot.PlaceTopLeft(leftShell, chamberX, chamberY, chamberW, chamberH);
                var plaque = leftShell.Find("RoleLeftPlaque") as RectTransform;
                if (plaque != null)
                    _portraitSnapshot.PlaceTopLeft(plaque, (chamberW - 500f) * 0.5f, -52f, 500f, 92f);
            }
            var rightShellRt = _designRoot.Find("RoleRightTeamShell");
            if (rightShellRt != null) rightShellRt.gameObject.SetActive(false);

            if (_title != null)
                _portraitSnapshot.PlaceTopLeft(_title.rectTransform, (designW - 440f) * 0.5f, chamberY - 38f, 440f, 56f);
            if (_exactSelectionTitle != null)
                _portraitSnapshot.PlaceTopLeft(_exactSelectionTitle.rectTransform, (designW - 440f) * 0.5f, chamberY - 38f, 440f, 56f);
            if (_exactSelectionSeal != null)
                _portraitSnapshot.PlaceTopLeft(_exactSelectionSeal.rectTransform, chamberX + chamberW - 260f, chamberY + 12f, 220f, 42f);

            // 角色标题与门派印章条（舱内顶栏）
            float innerX = chamberX + 40f;
            float innerW = chamberW - 80f; // 912px
            float headerRowY = chamberY + 42f;
            if (_classBadge != null)
                _portraitSnapshot.PlaceTopLeft(_classBadge.rectTransform, innerX, headerRowY, 64f, 64f);
            if (_previewTitle != null)
            {
                _portraitSnapshot.PlaceTopLeft(_previewTitle.rectTransform, innerX + 76f, headerRowY, 380f, 64f);
                _previewTitle.enableAutoSizing = true;
                _previewTitle.fontSizeMin = 26f;
                _previewTitle.fontSizeMax = 44f;
            }
            if (_classValue != null)
                _portraitSnapshot.PlaceTopLeft(_classValue.rectTransform, innerX + innerW - 180f, headerRowY + 8f, 180f, 48f);
            if (_listHint != null)
                _portraitSnapshot.PlaceTopLeft(_listHint.rectTransform, innerX + 460f, headerRowY + 14f, 260f, 36f);

            // 4. 选角模式与创角模式内容区
            if (_selectRoot != null)
            {
                _portraitSnapshot.PlaceTopLeft(_selectRoot, 0f, 0f, designW, designH);
                var cardsViewport = _selectRoot.Find("RoleCardsViewport") as RectTransform;
                float listY = headerRowY + 76f;
                float listH = Mathf.Max(220f, chamberY + chamberH - listY - 178f);
                if (cardsViewport != null)
                    _portraitSnapshot.PlaceTopLeft(cardsViewport, innerX, listY, innerW, listH);

                var toggleDetails = _selectRoot.Find("ToggleRoleDetails") as RectTransform;
                if (toggleDetails != null)
                    _portraitSnapshot.PlaceTopLeft(toggleDetails, innerX + innerW - 240f, chamberY + chamberH - 160f, 240f, 48f);

                var backBtn = _selectRoot.Find("BackToServers") as RectTransform;
                if (backBtn != null)
                    _portraitSnapshot.PlaceTopLeft(backBtn, chamberX, actionY, 320f, actionBarH);
                if (_enterButton != null)
                {
                    _portraitSnapshot.PlaceTopLeft(_enterButton.Rect, chamberX + 340f, actionY, chamberW - 340f, actionBarH);
                    _portraitSnapshot.PlaceTopLeft(_enterButton.Label.rectTransform, 32f, 4f, chamberW - 404f, actionBarH - 8f);
                }
            }

            if (_createRoot != null)
            {
                _portraitSnapshot.PlaceTopLeft(_createRoot, 0f, 0f, designW, designH);
                float cY = headerRowY + 78f;
                float colGap = 16f;
                float colW = (innerW - colGap) * 0.5f; // 448px
                for (int i = 0; i < _classButtons.Count; i++)
                {
                    var cb = _classButtons[i];
                    if (cb == null) continue;
                    int col = i % 2;
                    int row = i / 2;
                    _portraitSnapshot.PlaceTopLeft(cb.Rect, innerX + col * (colW + colGap), cY + row * 102f, colW, 92f);
                    var badge = cb.Rect.Find("ClassBadge") as RectTransform;
                    if (badge != null) _portraitSnapshot.PlaceTopLeft(badge, 22f, 15f, 62f, 62f);
                    _portraitSnapshot.PlaceTopLeft(cb.Label.rectTransform, 94f, 14f, colW - 110f, 64f);
                }
                cY += 214f;

                var genderLbl = _createRoot.Find("GenderLabel") as RectTransform;
                if (genderLbl != null)
                    _portraitSnapshot.PlaceTopLeft(genderLbl, innerX, cY + 18f, 156f, 48f);
                float gBtnW = (innerW - 172f - 16f) * 0.5f;
                if (_maleButton != null)
                {
                    _portraitSnapshot.PlaceTopLeft(_maleButton.Rect, innerX + 172f, cY, gBtnW, 84f);
                    _portraitSnapshot.PlaceTopLeft(_maleButton.Label.rectTransform, 20f, 12f, gBtnW - 40f, 60f);
                }
                if (_femaleButton != null)
                {
                    _portraitSnapshot.PlaceTopLeft(_femaleButton.Rect, innerX + 172f + gBtnW + 16f, cY, gBtnW, 84f);
                    _portraitSnapshot.PlaceTopLeft(_femaleButton.Label.rectTransform, 20f, 12f, gBtnW - 40f, 60f);
                }
                cY += 98f;

                if (_nameInput != null)
                    _portraitSnapshot.PlaceTopLeft((RectTransform)_nameInput.transform, innerX, cY, innerW - 184f, 78f);
                var randomBtn = _createRoot.Find("RandomRoleName") as RectTransform;
                if (randomBtn != null)
                {
                    _portraitSnapshot.PlaceTopLeft(randomBtn, innerX + innerW - 168f, cY, 168f, 78f);
                    var rLbl = randomBtn.Find("Label") as RectTransform;
                    if (rLbl != null) _portraitSnapshot.PlaceTopLeft(rLbl, 12f, 0f, 144f, 78f);
                }

                if (_createBackButton != null)
                {
                    _portraitSnapshot.PlaceTopLeft(_createBackButton.Rect, chamberX, actionY, 320f, actionBarH);
                    _portraitSnapshot.PlaceTopLeft(_createBackButton.Label.rectTransform, 20f, 0f, 280f, actionBarH);
                }
                if (_confirmCreateButton != null)
                {
                    _portraitSnapshot.PlaceTopLeft(_confirmCreateButton.Rect, chamberX + 340f, actionY, chamberW - 340f, actionBarH);
                    _portraitSnapshot.PlaceTopLeft(_confirmCreateButton.Label.rectTransform, 28f, 0f, chamberW - 396f, actionBarH);
                    _confirmCreateButton.Label.fontSize = 40f;
                }
            }

            if (_previewHint != null)
                _portraitSnapshot.PlaceTopLeft(_previewHint.rectTransform, innerX, chamberY + chamberH - 46f, innerW, 36f);

            ApplyPortraitDetailsIfNeeded();
            ReflowRoleCardsForOrientation();
        }

        private void ApplyPortraitDetailsIfNeeded()
        {
            if (!_isPortraitLayout || _designRoot == null) return;
            var leftShell = _designRoot.Find("RoleLeftTeamShell") as RectTransform;
            if (leftShell == null) return;
            float chamberX = leftShell.anchoredPosition.x;
            float chamberY = -leftShell.anchoredPosition.y;
            float chamberW = leftShell.sizeDelta.x;
            float chamberH = leftShell.sizeDelta.y;
            float innerX = chamberX + 40f;
            float innerW = chamberW - 80f;

            if (_creating)
            {
                // 创角页底部两列紧凑展示区服与修行方向，隐藏冗余行避免挤压输入框
                PlacePortraitDetailPair("Zone", innerX, chamberY + chamberH - 102f, innerW * 0.48f, 24f);
                PlacePortraitDetailPair("Direction", innerX + innerW * 0.52f, chamberY + chamberH - 102f, innerW * 0.48f, 24f);
                SetDetailVisible("Gender", false);
                SetDetailVisible("Identity", false);
            }
            else
            {
                float summaryY = chamberY + chamberH - 154f;
                PlacePortraitDetailPair("Level", innerX, summaryY, 310f, 26f);
                PlacePortraitDetailPair("Zone", innerX + 332f, summaryY, 320f, 26f);
                if (_selectExtraDetails != null)
                {
                    _portraitSnapshot.PlaceTopLeft(_selectExtraDetails, 0f, 0f, 1080f, 1920f);
                    float extraY = summaryY + 52f;
                    PlacePortraitDetailPair("RoleName", innerX, extraY, 440f, 22f);
                    PlacePortraitDetailPair("Direction", innerX + 464f, extraY, 440f, 22f);
                    SetDetailVisible("Gender", false);
                    SetDetailVisible("Identity", false);
                }
            }
        }

        private void PlacePortraitDetailPair(string name, float x, float y, float totalW, float fontSize)
        {
            var lbl = DetailRect(name + "Label");
            var val = DetailRect(name + "Value");
            var rule = DetailRect(name + "Rule");
            float lblW = Mathf.Min(136f, totalW * 0.40f);
            if (lbl != null)
            {
                lbl.gameObject.SetActive(true);
                _portraitSnapshot.PlaceTopLeft(lbl, x, y, lblW, 42f);
                var t = lbl.GetComponent<TMP_Text>();
                if (t != null) t.fontSize = fontSize;
            }
            if (val != null)
            {
                val.gameObject.SetActive(true);
                _portraitSnapshot.PlaceTopLeft(val, x + lblW, y, totalW - lblW, 42f);
                var t = val.GetComponent<TMP_Text>();
                if (t != null) t.fontSize = fontSize;
            }
            if (rule != null)
            {
                rule.gameObject.SetActive(true);
                _portraitSnapshot.PlaceTopLeft(rule, x, y + 44f, totalW, 1f);
            }
        }

        private void SetDetailVisible(string name, bool visible)
        {
            foreach (string s in new[] { "Label", "Value", "Rule" })
            {
                var r = DetailRect(name + s);
                if (r != null) r.gameObject.SetActive(visible);
            }
        }

        private void ReflowRoleCardsForOrientation()
        {
            if (_rowContainer == null) return;
            float cardW = _isPortraitLayout ? 912f : 532f;
            float cardH = _isPortraitLayout ? 156f : 224f;
            float gap = _isPortraitLayout ? 12f : 18f;
            float pitch = cardH + gap;

            for (int i = 0; i < _roleCards.Count; i++)
            {
                var card = _roleCards[i];
                if (card?.Plate == null) continue;
                var rt = card.Plate.rectTransform;
                rt.anchoredPosition = new Vector2(0f, -(i * pitch));
                rt.sizeDelta = new Vector2(cardW, cardH);

                var rim = card.Plate.transform.Find("PortraitRim") as RectTransform;
                if (rim != null)
                {
                    float pSize = _isPortraitLayout ? 128f : 204f;
                    rim.anchoredPosition = new Vector2(24f, -(cardH - pSize) * 0.5f);
                    rim.sizeDelta = new Vector2(pSize, pSize);
                }
                if (card.Name != null)
                {
                    card.Name.rectTransform.anchoredPosition = new Vector2(_isPortraitLayout ? 176f : 254f, _isPortraitLayout ? -24f : -40f);
                    card.Name.rectTransform.sizeDelta = new Vector2(cardW - (_isPortraitLayout ? 270f : 306f), _isPortraitLayout ? 56f : 69f);
                }
                if (card.Detail != null)
                {
                    card.Detail.rectTransform.anchoredPosition = new Vector2(_isPortraitLayout ? 176f : 254f, _isPortraitLayout ? -90f : -140f);
                    card.Detail.rectTransform.sizeDelta = new Vector2(cardW - (_isPortraitLayout ? 270f : 306f), 44f);
                }
                if (card.Check != null)
                    card.Check.rectTransform.anchoredPosition = new Vector2(cardW - 84f, -(cardH - 75f) * 0.5f);
            }

            int count = _roleCards.Count;
            if (_gotoCreateButton != null)
            {
                float createH = _isPortraitLayout ? 136f : 208f;
                _gotoCreateButton.Rect.anchoredPosition = new Vector2(0f, -(count * pitch));
                _gotoCreateButton.Rect.sizeDelta = new Vector2(cardW, createH);
            }

            int slots = count + (count < MaxRows ? 1 : 0);
            var viewport = _rowContainer.parent as RectTransform;
            float minH = viewport != null && viewport.sizeDelta.y > 10f ? viewport.sizeDelta.y : 714f;
            float totalH = slots > 0 ? (slots - 1) * pitch + (count < MaxRows ? (_isPortraitLayout ? 136f : 208f) : cardH) : minH;
            _rowContainer.sizeDelta = new Vector2(cardW, Mathf.Max(minH, totalH));
        }
    }
}
