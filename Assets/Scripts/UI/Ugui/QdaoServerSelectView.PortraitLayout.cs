using MmorpgClient.Net;
using MmorpgClient.UI.Viewport;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 登录与选服界面（QdaoServerSelectView）原生 1080×1920 竖屏重排扩展：
    /// - 横屏 100% 恢复烘焙 Prefab 原始 2560×1080 像素坐标与底图，零影响既有原图验收；
    /// - 竖屏切换为满屏山水铺底 + 右上公告/设置避让小游戏胶囊 + 底部拇指区选服/进入游戏/切换账号
    ///   + 996px 宽双列区服卡片选区页 + 0.85x 高可读性合规弹窗（Apple/Google 按钮保持 ≥44pt）。
    /// </summary>
    public sealed partial class QdaoServerSelectView
    {
        private readonly PortraitLayoutSnapshot _portraitSnapshot = new PortraitLayoutSnapshot();
        private bool _isPortraitLayout;
        private bool _landingWasShowing = true;
        private Sprite _savedLandingAccountSprite;
        private bool _capturedLandingOverrides;
        private bool _origEnterLabelActive;
        private bool _origSwitchAccountLabelActive;

        public bool IsPortraitMode => _isPortraitLayout;

        public void ApplyViewportLayout(ViewportSnapshot snapshot)
        {
            if (_contentRoot == null) return;
            _isPortraitLayout = snapshot.IsPortrait;

            if (!snapshot.IsPortrait)
            {
                _portraitSnapshot.RestoreAll();
                RestoreLandingButtonVisualOverrides();
                UpdateScreenArtworkForMode(_landingRoot != null && _landingRoot.gameObject.activeSelf);
                RefreshPassportUiState(!_busy);
                return;
            }

            var band = UiSafeFrame.ComputeTopHeaderSafeBand(snapshot);
            float designW = snapshot.DesignWidthPx;
            float designH = snapshot.DesignHeightPx;
            float safeBottom = snapshot.LogicalSafeBottomInsetPx;

            // 1. 满屏铺底背景（EnvelopeParent 等比覆盖长竖屏至 21:9，聚焦仙山楼阁中心零黑边）
            if (_screenArtImage != null)
            {
                float coverH = Mathf.Max(designH + 640f, 2560f);
                float coverW = coverH * (2560f / 1080f);
                _portraitSnapshot.PlaceTopLeft(
                    _screenArtImage.rectTransform,
                    (designW - coverW) * 0.5f,
                    (designH - coverH) * 0.5f,
                    coverW,
                    coverH);
                UpdateScreenArtworkForMode(_landingRoot != null && _landingRoot.gameObject.activeSelf);
            }

            // 2. 登录首页（LandingPage）：右上工具按钮避让胶囊，主交互沉入底部大拇指黄金热区
            if (_landingRoot != null)
            {
                _portraitSnapshot.PlaceTopLeft(_landingRoot, 0f, 0f, designW, designH);
                float topY = Mathf.Max(28f, band.BelowCapsuleTopPx + 10f);
                float rightEdge = band.FullSafeRightPx;
                if (_landingAnnouncement != null)
                    _portraitSnapshot.PlaceTopLeft((RectTransform)_landingAnnouncement.transform, rightEdge - 252f, topY, 118f, 122f);
                if (_landingSettings != null)
                    _portraitSnapshot.PlaceTopLeft((RectTransform)_landingSettings.transform, rightEdge - 120f, topY, 118f, 122f);

                ApplyLandingButtonVisualOverridesForPortrait();

                float bottomBase = designH - safeBottom - 36f;
                if (_landingServers != null)
                {
                    float barW = 920f;
                    float barH = 108f;
                    _portraitSnapshot.PlaceTopLeft((RectTransform)_landingServers.transform, (designW - barW) * 0.5f, bottomBase - 468f, barW, barH);
                    if (_landingServerText != null)
                        _portraitSnapshot.PlaceTopLeft(_landingServerText.rectTransform, 64f, 0f, 430f, barH);
                    if (_landingServerDot != null)
                        _portraitSnapshot.PlaceTopLeft(_landingServerDot.rectTransform, 512f, 44f, 20f, 20f);
                    if (_landingAvailability != null)
                        _portraitSnapshot.PlaceTopLeft(_landingAvailability.rectTransform, 546f, 0f, 220f, barH);
                }

                if (_landingEnter != null)
                {
                    float enterW = 740f;
                    float enterH = 156f;
                    _portraitSnapshot.PlaceTopLeft((RectTransform)_landingEnter.transform, (designW - enterW) * 0.5f, bottomBase - 332f, enterW, enterH);
                    var enterText = _landingEnter.GetComponentInChildren<TMP_Text>(true);
                    if (enterText != null)
                        _portraitSnapshot.PlaceTopLeft(enterText.rectTransform, 48f, 0f, enterW - 96f, enterH);
                }

                if (_landingAccount != null)
                {
                    float accW = 460f;
                    float accH = 92f;
                    _portraitSnapshot.PlaceTopLeft((RectTransform)_landingAccount.transform, (designW - accW) * 0.5f, bottomBase - 156f, accW, accH);
                    var accText = _landingAccount.GetComponentInChildren<TMP_Text>(true);
                    if (accText != null)
                        _portraitSnapshot.PlaceTopLeft(accText.rectTransform, 24f, 0f, accW - 48f, accH);
                }

                if (_landingStatusText != null)
                    _portraitSnapshot.PlaceTopLeft(_landingStatusText.rectTransform, 70f, bottomBase - 54f, designW - 140f, 48f);
            }

            // 3. 选服页（ServerPage）：996px 宽原生竖卷轴（搜索 + 3×2 分类 + 2×4 区服卡 + 底部返回/进入拇指栏）
            LayoutServerPagePortrait(band, designW, designH, safeBottom);

            // 4. 账号登录、实名认证、公告、设置、注销确认、隐私协议、通行证等待等模态子面板
            LayoutUtilityDialogsPortrait(snapshot, designW, designH);
        }

        private void ApplyLandingButtonVisualOverridesForPortrait()
        {
            var enterLabel = _landingEnter != null ? _landingEnter.GetComponentInChildren<TMP_Text>(true) : null;
            var switchLabel = _landingAccount != null ? _landingAccount.transform.Find("SwitchAccountText")?.GetComponent<TMP_Text>() : null;
            var switchImg = _landingAccount != null ? _landingAccount.GetComponent<Image>() : null;

            if (!_capturedLandingOverrides)
            {
                _origEnterLabelActive = enterLabel != null && enterLabel.gameObject.activeSelf;
                _origSwitchAccountLabelActive = switchLabel != null && switchLabel.gameObject.activeSelf;
                _savedLandingAccountSprite = switchImg != null ? switchImg.sprite : null;
                _capturedLandingOverrides = true;
            }

            // 竖屏脱离原 login_shell 烘焙底字，显式打开「进入游戏 / 切换账号」多语言原生文字与按钮底板
            if (enterLabel != null)
            {
                enterLabel.gameObject.SetActive(true);
                enterLabel.fontSize = 54f;
                enterLabel.color = QdaoCoreFidelityArt.Ivory;
            }
            if (switchLabel != null)
            {
                switchLabel.gameObject.SetActive(true);
                switchLabel.fontSize = 32f;
                switchLabel.color = QdaoCoreFidelityArt.Ink;
            }
            if (switchImg != null)
            {
                var tabSp = QdaoCoreFidelityArt.Load("clean_tab");
                if (tabSp != null)
                {
                    switchImg.sprite = tabSp;
                    switchImg.color = Color.white;
                    switchImg.type = tabSp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                }
            }
        }

        private void RestoreLandingButtonVisualOverrides()
        {
            if (!_capturedLandingOverrides) return;
            var enterLabel = _landingEnter != null ? _landingEnter.GetComponentInChildren<TMP_Text>(true) : null;
            var switchLabel = _landingAccount != null ? _landingAccount.transform.Find("SwitchAccountText")?.GetComponent<TMP_Text>() : null;
            var switchImg = _landingAccount != null ? _landingAccount.GetComponent<Image>() : null;

            if (enterLabel != null) enterLabel.gameObject.SetActive(_origEnterLabelActive);
            if (switchLabel != null) switchLabel.gameObject.SetActive(_origSwitchAccountLabelActive);
            if (switchImg != null)
            {
                switchImg.sprite = _savedLandingAccountSprite;
                if (_savedLandingAccountSprite == null)
                    switchImg.color = Color.clear;
            }
        }

        private void UpdateScreenArtworkForMode(bool landingShowing)
        {
            _landingWasShowing = landingShowing;
            if (_screenArtImage == null) return;
            if (_isPortraitLayout)
            {
                // 竖屏统一使用无烘焙左侧按钮底字的纯净仙山底图，避免原 2560×1080 烘焙字残留重影
                _screenArtImage.sprite = Resources.Load<Sprite>(QdaoRefreshArt.Root + "sanctuary_background")
                    ?? QdaoCoreFidelityArt.Load("server_shell")
                    ?? QdaoCoreFidelityArt.Load("login_shell");
                return;
            }
            _screenArtImage.sprite = landingShowing
                ? QdaoCoreFidelityArt.Load("login_shell")
                : (Resources.Load<Sprite>(QdaoRefreshArt.Root + "sanctuary_background") ?? QdaoCoreFidelityArt.Load("server_shell"));
        }

        private void LayoutServerPagePortrait(TopHeaderSafeBand band, float designW, float designH, float safeBottom)
        {
            if (_serverRoot == null) return;
            ApplyExactServerPresentation();
            _portraitSnapshot.PlaceTopLeft(_serverRoot, 0f, 0f, designW, designH);

            float shellW = 996f;
            float shellX = (designW - shellW) * 0.5f;
            float shellY = Mathf.Max(132f, band.BelowCapsuleTopPx + 66f);
            float shellH = Mathf.Clamp(designH - safeBottom - shellY - 24f, 1180f, 1520f);

            var teamShell = _serverRoot.Find("TeamServerShell") as RectTransform;
            if (teamShell != null)
            {
                _portraitSnapshot.PlaceTopLeft(teamShell, shellX, shellY, shellW, shellH);
                var plaque = teamShell.Find("TeamServerPlaque") as RectTransform;
                if (plaque != null)
                {
                    _portraitSnapshot.PlaceTopLeft(plaque, (shellW - 600f) * 0.5f, -64f, 600f, 112f);
                    var pTitle = plaque.Find("TeamServerPlaqueTitle") as RectTransform;
                    if (pTitle != null)
                        _portraitSnapshot.PlaceTopLeft(pTitle, 80f, 36f, 440f, 48f);
                }
            }

            float innerX = shellX + 44f;
            float innerW = shellW - 88f; // 908px
            float y = shellY + 56f;

            if (_searchInput != null)
                _portraitSnapshot.PlaceTopLeft((RectTransform)_searchInput.transform, innerX, y, innerW - 188f, 68f);
            if (_refreshButton != null)
            {
                _portraitSnapshot.PlaceTopLeft((RectTransform)_refreshButton.transform, innerX + innerW - 172f, y, 172f, 68f);
                if (_refreshText != null)
                    _portraitSnapshot.PlaceTopLeft(_refreshText.rectTransform, 12f, 0f, 148f, 68f);
            }
            y += 84f;

            // 6 个分类过滤芯片：3 列 × 2 行
            if (_categoryButtons != null)
            {
                float catGap = 14f;
                float catW = Mathf.Floor((innerW - catGap * 2f) / 3f);
                float catH = 64f;
                for (int i = 0; i < _categoryButtons.Length; i++)
                {
                    var btn = _categoryButtons[i];
                    if (btn == null) continue;
                    int col = i % 3;
                    int row = i / 3;
                    _portraitSnapshot.PlaceTopLeft((RectTransform)btn.transform,
                        innerX + col * (catW + catGap),
                        y + row * (catH + 10f),
                        catW,
                        catH);
                    if (_categoryTexts != null && i < _categoryTexts.Length && _categoryTexts[i] != null)
                        _portraitSnapshot.PlaceTopLeft(_categoryTexts[i].rectTransform, 28f, 0f, catW - 44f, catH);
                    if (_categorySelectionMarks != null && i < _categorySelectionMarks.Length && _categorySelectionMarks[i] != null)
                        _portraitSnapshot.PlaceTopLeft(_categorySelectionMarks[i].rectTransform, 10f, catH * 0.5f - 8f, 16f, 16f);
                }
            }
            y += 160f;

            // 8 张区服卡片：2 列 × 4 行
            float cardGapX = 16f;
            float cardW = Mathf.Floor((innerW - cardGapX) * 0.5f); // 446px
            float footerBlockH = 228f;
            float gridAvailH = Mathf.Max(460f, (shellY + shellH - footerBlockH) - y);
            float cardGapY = 12f;
            float cardH = Mathf.Clamp(Mathf.Floor((gridAvailH - cardGapY * 3f) / 4f), 108f, 142f);

            if (_serverButtons != null)
            {
                for (int i = 0; i < _serverButtons.Length; i++)
                {
                    var btn = _serverButtons[i];
                    if (btn == null) continue;
                    int col = i % 2;
                    int row = i / 2;
                    _portraitSnapshot.PlaceTopLeft((RectTransform)btn.transform,
                        innerX + col * (cardW + cardGapX),
                        y + row * (cardH + cardGapY),
                        cardW,
                        cardH);
                    if (_serverNames != null && i < _serverNames.Length && _serverNames[i] != null)
                    {
                        _portraitSnapshot.PlaceTopLeft(_serverNames[i].rectTransform, 44f, 10f, cardW - 134f, 48f);
                        _serverNames[i].enableAutoSizing = true;
                        _serverNames[i].fontSizeMin = 20f;
                        _serverNames[i].fontSizeMax = 32f;
                    }
                    if (_serverDots != null && i < _serverDots.Length && _serverDots[i] != null)
                        _portraitSnapshot.PlaceTopLeft(_serverDots[i].rectTransform, 46f, cardH - 42f, 16f, 16f);
                    if (_serverSubtitles != null && i < _serverSubtitles.Length && _serverSubtitles[i] != null)
                        _portraitSnapshot.PlaceTopLeft(_serverSubtitles[i].rectTransform, 70f, cardH - 50f, 180f, 32f);
                    if (_serverChecks != null && i < _serverChecks.Length && _serverChecks[i] != null)
                        _portraitSnapshot.PlaceTopLeft(_serverChecks[i].rectTransform, 10f, (cardH - 24f) * 0.5f, 24f, 24f);
                    if (_serverBadges != null && i < _serverBadges.Length && _serverBadges[i] != null)
                        _portraitSnapshot.PlaceTopLeft(_serverBadges[i].rectTransform, cardW - 84f, (cardH - 72f) * 0.5f, 72f, 72f);
                    if (_serverRecommendations != null && i < _serverRecommendations.Length && _serverRecommendations[i] != null)
                        _portraitSnapshot.PlaceTopLeft(_serverRecommendations[i].rectTransform, cardW - 168f, 8f, 80f, 32f);
                }
            }

            if (_emptyListText != null)
                _portraitSnapshot.PlaceTopLeft(_emptyListText.rectTransform, innerX + 20f, y + 120f, innerW - 40f, 180f);

            float pageY = shellY + shellH - 214f;
            if (_prevPageButton != null)
                _portraitSnapshot.PlaceTopLeft((RectTransform)_prevPageButton.transform, innerX, pageY, 92f, 54f);
            if (_pageText != null)
                _portraitSnapshot.PlaceTopLeft(_pageText.rectTransform, innerX + 100f, pageY, 156f, 54f);
            if (_nextPageButton != null)
                _portraitSnapshot.PlaceTopLeft((RectTransform)_nextPageButton.transform, innerX + 264f, pageY, 92f, 54f);
            if (_lastLoginText != null)
                _portraitSnapshot.PlaceTopLeft(_lastLoginText.rectTransform, innerX + 372f, pageY + 6f, innerW - 372f, 42f);

            float selY = pageY + 62f;
            if (_selectedText != null)
                _portraitSnapshot.PlaceTopLeft(_selectedText.rectTransform, innerX, selY, innerW, 40f);

            float actionY = selY + 46f;
            if (_backButton != null)
                _portraitSnapshot.PlaceTopLeft((RectTransform)_backButton.transform, innerX, actionY, 276f, 84f);
            if (_enterButton != null)
            {
                float enterW = innerW - 296f;
                _portraitSnapshot.PlaceTopLeft((RectTransform)_enterButton.transform, innerX + 296f, actionY, enterW, 84f);
                if (_enterText != null)
                    _portraitSnapshot.PlaceTopLeft(_enterText.rectTransform, 24f, 0f, enterW - 48f, 84f);
            }
            if (_statusText != null)
                _portraitSnapshot.PlaceTopLeft(_statusText.rectTransform, shellX, shellY + shellH + 2f, shellW, 32f);
        }

        private void LayoutUtilityDialogsPortrait(ViewportSnapshot snapshot, float designW, float designH)
        {
            var safeFrame = UiSafeFrame.ComputeCanvasModalSafeFrame(snapshot, designW, designH, marginX: 20f, marginY: 16f);
            // 原对话框主体位于 2560×1080 的 (690, 235, 1180, 650)，中心点恰为 (1280, 560)
            float dialogScale = Mathf.Clamp(safeFrame.SafeTopLeftRect.width / 1210f, 0.72f, 0.86f);
            RectTransform[] dialogs =
            {
                _credentialPanel,
                _announcementPanel,
                _settingsPanel,
                _accountDialog,
                _privacyDialog,
                _passportWaitingDialog
            };

            for (int i = 0; i < dialogs.Length; i++)
            {
                var dlg = dialogs[i];
                if (dlg == null) continue;
                _portraitSnapshot.PlaceCentered(dlg, 2560f, 1080f, safeFrame.CenterOffset.x, safeFrame.CenterOffset.y + 40f, dialogScale);
                var blocker = dlg.Find(dlg.name + "Blocker") as RectTransform
                    ?? (dlg == _credentialPanel && _credentialBlockerImage != null ? _credentialBlockerImage.rectTransform : null);
                if (blocker != null)
                    _portraitSnapshot.PlaceTopLeft(blocker, -1200f, -1200f, 4960f, 3600f);
            }

            // 账号历史记录面板从右侧 (x=1895) 移到账号框下方居中，避免超出 1180px 模态宽度
            if (_accountHistoryPanel != null)
                _portraitSnapshot.PlaceTopLeft(_accountHistoryPanel, 740f, 1046f, 1080f, 480f);

            ApplyChannelButtonsPortraitLayout();
        }

        private void ApplyChannelButtonsPortraitLayout()
        {
            if (!_isPortraitLayout) return;
            // 竖屏下模态缩放约 0.847x，按钮高度设为 106px 可确保物理触控高度 106 * 0.847 ≈ 90px (>= 44pt Apple HIG 硬红线)，
            // 且双渠道并存时改为上下垂直排列，绝不超出 1180px 对话框左右边界。
            bool showPassport = _passportSignInButton != null && _passportSignInButton.gameObject.activeSelf;
            bool showApple = _appleSignInButton != null && _appleSignInButton.gameObject.activeSelf;
            bool showGoogle = _googleSignInButton != null && _googleSignInButton.gameObject.activeSelf;

            float y = 896f;
            if (showPassport)
            {
                _portraitSnapshot.PlaceTopLeft((RectTransform)_passportSignInButton.transform, 950f, y, 660f, 106f);
                if (_passportHintText != null)
                    _portraitSnapshot.PlaceTopLeft(_passportHintText.rectTransform, 950f, y + 108f, 660f, 34f);
                y += 148f;
            }
            if (showApple)
                _portraitSnapshot.PlaceTopLeft((RectTransform)_appleSignInButton.transform, 950f, y, 660f, 106f);
            if (showGoogle)
                _portraitSnapshot.PlaceTopLeft((RectTransform)_googleSignInButton.transform, 950f, y, 660f, 106f);
        }
    }
}
