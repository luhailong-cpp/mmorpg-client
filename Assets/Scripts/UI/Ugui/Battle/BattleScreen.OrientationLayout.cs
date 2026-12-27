using MmorpgClient.UI.Viewport;
using UnityEngine;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>回合战斗横/竖双视图几何排版策略接口（遵循 GoF Strategy 模式，隔离 2560×1080 横屏与 1080×1920 原生竖屏）。</summary>
    internal interface IBattleLayoutStrategy
    {
        bool IsPortrait { get; }
        void Apply(BattleScreen screen, ViewportSnapshot snapshot);
    }

    public sealed partial class BattleScreen
    {
        private static readonly IBattleLayoutStrategy LandscapeStrategy = new BattleLandscapeLayoutStrategy();
        private static readonly IBattleLayoutStrategy PortraitStrategy = new BattlePortraitLayoutStrategy();

        private bool _isPortraitLayout;
        private int _lastAppliedViewportGen = -1;
        private float _lastAppliedTopInsetPx = -1f;
        private float _lastAppliedBottomInsetPx = -1f;

        public bool IsPortraitLayout => _isPortraitLayout;

        /// <summary>
        /// 统一视口与安全区同步入口（取代旧版只认 2560 横屏坐标的 ApplyTopSafety）：
        /// 无论由 UiViewportHost 回调还是 Open / Tick 触发，一律走当前方向的 IBattleLayoutStrategy，
        /// 从根源杜绝 Tick 每帧把竖屏倒计时与顶部横幅写回 2560 横屏坐标。
        /// </summary>
        private void RefreshViewportLayout(bool force = false)
        {
            if (_root == null) return;
            var snapshot = ViewportProfileService.Current;
            float topInset = ResolveEffectiveLogicalTopInset(snapshot);
            float bottomInset = snapshot.IsPortrait ? Mathf.Max(0f, snapshot.LogicalSafeBottomInsetPx) : 0f;

            if (!force
                && _isPortraitLayout == snapshot.IsPortrait
                && _lastAppliedViewportGen == snapshot.Generation
                && Mathf.Abs(topInset - _lastAppliedTopInsetPx) < 0.5f
                && Mathf.Abs(bottomInset - _lastAppliedBottomInsetPx) < 0.5f)
            {
                return;
            }

            ApplyOrientationLayoutInternal(snapshot, topInset, bottomInset, rebuildUnitsIfIdle: _isPortraitLayout != snapshot.IsPortrait);
        }

        private float ResolveEffectiveLogicalTopInset(ViewportSnapshot snapshot)
        {
            float inset = Mathf.Max(0f, snapshot.LogicalSafeTopInsetPx);
            var canvas = _hudRoot != null ? _hudRoot.GetComponentInParent<Canvas>() : null;
            if (canvas != null)
            {
                canvas = canvas.rootCanvas;
                var pixels = canvas.pixelRect;
                if (pixels.width > 0f && pixels.height > 0f)
                {
                    float insetPixels = 0f;
                    if (canvas.targetDisplay == 0 && Screen.safeArea.width > 0f && Screen.safeArea.height > 0f)
                        insetPixels = Mathf.Max(0f, pixels.yMax - Mathf.Min(pixels.yMax, Screen.safeArea.yMax));
#if UNITY_WEBGL && !UNITY_EDITOR
                    if (!snapshot.HasMinigameCapsule)
                        insetPixels = Mathf.Max(insetPixels, 76f);
#endif
                    float scale = Mathf.Max(0.001f, canvas.scaleFactor);
                    inset = Mathf.Max(inset, insetPixels / scale);
                }
            }
            return inset;
        }

        private void ApplyOrientationLayoutInternal(
            ViewportSnapshot snapshot,
            float effectiveTopInset,
            float effectiveBottomInset,
            bool rebuildUnitsIfIdle)
        {
            bool modeChanged = _isPortraitLayout != snapshot.IsPortrait;
            _isPortraitLayout = snapshot.IsPortrait;
            _lastAppliedViewportGen = snapshot.Generation;
            _lastAppliedTopInsetPx = effectiveTopInset;
            _lastAppliedBottomInsetPx = effectiveBottomInset;
            _safeTopOffsetDesign = effectiveTopInset;

            var strategy = snapshot.IsPortrait ? PortraitStrategy : LandscapeStrategy;
            strategy.Apply(this, snapshot);

            if (modeChanged)
            {
                if (_skillPanel != null && _skillPanel.gameObject.activeSelf)
                    PopulateSkillPanel();
                if (_prepBanPanel != null && _prepBanPanel.gameObject.activeSelf)
                    RefreshPrepBanUi();
            }

            if (rebuildUnitsIfIdle && _state != null && !IsPresentingTurn)
                ApplyState(_state);
        }

        private void ApplyAllLayerSizes(float w, float h)
        {
            SetLayerSize(_root, w, h);
            SetLayerSize(_world, w, h);
            SetLayerSize(_stageRoot, w, h);
            SetLayerSize(_fxLayer, w, h);
            SetLayerSize(_plateLayer, w, h);
            SetLayerSize(_numberLayer, w, h);
            SetLayerSize(_overlayLayer, w, h);
            SetLayerSize(_hudRoot, w, h);
        }

        private void ResetWorldStageFraming()
        {
            if (_world == null) return;
            _world.localScale = UnityEngine.Vector3.one;
            _world.anchoredPosition = Vector2.zero;
        }

        /// <summary>
        /// 竖屏战场舞台自动安全取景框（Stage Framing）：
        /// 当机型带有深刘海/灵动岛 + 微信/抖音右上胶囊 + 底部 Home 条时，顶栏信息带下移、底部操作区上抬；
        /// 对 _world（舞台/特效/名牌/飘字同源父节点）统一计算一次居中微缩与垂直对齐，保证敌方后排头顶血条不碰顶栏、
        /// 我方后排脚下名字不碰底栏，且立绘、受击特效与血条飘字保持 100% 同坐标系零错位。
        /// </summary>
        private void ApplyPortraitStageFraming(float safeStageTopY, float safeStageBottomY)
        {
            if (_world == null) return;
            // 竖屏原始 10v10 包围范围：敌方后排脚底 422 - 头顶 204 = 218；我方后排脚底 1230 + 名字 44 = 1274
            const float rawTop = 218f;
            const float rawBottom = 1274f;
            const float rawSpanH = rawBottom - rawTop; // 1056
            const float rawMidY = (rawTop + rawBottom) * 0.5f;

            float availH = Mathf.Max(580f, safeStageBottomY - safeStageTopY);
            float scale = Mathf.Clamp(availH / rawSpanH, 0.78f, 1f);
            float targetMidY = (safeStageTopY + safeStageBottomY) * 0.5f;

            // _world 为左上锚点 (0,1), pivot=(0,1)：缩放后点 (x, -y) 映射到 (anchorX + x*scale, anchorY - y*scale)
            float anchorX = BattlePortraitProfile.DesignWidth * 0.5f * (1f - scale);
            float anchorY = -(targetMidY - rawMidY * scale);
            _world.localScale = new UnityEngine.Vector3(scale, scale, 1f);
            _world.anchoredPosition = new Vector2(anchorX, anchorY);
        }

        private void ApplySkillPanelInternalGeometry(Rect panelRect)
        {
            if (_skillPanel == null) return;
            PlaceRect(_skillPanel, panelRect);
            float innerW = Mathf.Max(320f, panelRect.width - 48f);
            float viewportH = Mathf.Max(180f, panelRect.height - 100f);

            var closeTf = _skillPanel.Find("SkillClosePlate") as RectTransform
                ?? _skillPanel.Find("SkillClose") as RectTransform;
            if (closeTf != null)
            {
                float closeW = Mathf.Max(58f, closeTf.sizeDelta.x);
                closeTf.anchoredPosition = new Vector2(panelRect.width - closeW - 12f, closeTf.anchoredPosition.y);
            }

            if (_skillEmptyText != null)
                _skillEmptyText.rectTransform.sizeDelta = new Vector2(innerW, 40f);
            if (_petSkillLimitText != null)
                _petSkillLimitText.rectTransform.sizeDelta = new Vector2(innerW, 29f);
            if (_skillViewport != null)
                _skillViewport.sizeDelta = new Vector2(innerW, viewportH);
            if (_skillContent != null)
                _skillContent.sizeDelta = new Vector2(innerW, Mathf.Max(viewportH, _skillContent.sizeDelta.y));
        }

        private void ApplyStatusPopupGeometry(float canvasW, float canvasH, Rect cardRect)
        {
            if (_statusPopup == null) return;
            var dismiss = _statusPopup.Find("DismissStatus") as RectTransform;
            if (dismiss != null)
            {
                dismiss.anchoredPosition = Vector2.zero;
                dismiss.sizeDelta = new Vector2(canvasW, canvasH);
            }
            var card = _statusPopup.Find("StatusCard") as RectTransform;
            if (card != null)
                PlaceRect(card, cardRect);
        }

        private void ApplyPrepPanelChildrenLayout(bool portrait, float bottomLift)
        {
            if (_prepPanel == null) return;
            if (!portrait)
            {
                PlaceRect(_prepPanel, PrepPanelRect);
                PlaceChild(_prepPanel, "PrepTitlePlaque", new Rect(680f, 0f, 600f, 92f));
                PlaceRect(_prepTitleText?.rectTransform, new Rect(680f, 26f, 600f, 58f));
                PlaceChild(_prepPanel, "PrepSubtitle", new Rect(34f, 52f, 610f, 28f));
                PlaceChild(_prepPanel, "PrepSubtitleNote", new Rect(34f, 80f, 610f, 24f));
                PlaceChild(_prepPanel, "PrepClockRing", new Rect(1450f, 50f, 40f, 40f));
                PlaceRect(_prepCountdownText?.rectTransform, new Rect(1494f, 46f, 136f, 44f));
                PlaceChild(_prepPanel, "PrepCountdownTrack", new Rect(1498f, 92f, 126f, 4f));
                PlaceChild(_prepPanel, "PrepReadyDivider", new Rect(1646f, 54f, 1f, 38f));
                PlaceRect(_prepTeamReadyText?.rectTransform, new Rect(1656f, 52f, 192f, 42f));
                for (int i = 0; i < _prepReadyDots.Length; i++)
                    if (_prepReadyDots[i] != null) PlaceRect(_prepReadyDots[i].rectTransform, new Rect(1854f + i * 15f, 65f, 11f, 16f));
                PlaceChild(_prepPanel, "PrepSealLabel", new Rect(30f, 112f, 126f, 34f));
                PlaceChild(_prepPanel, "PrepSealSubLabel", new Rect(30f, 146f, 126f, 24f));
                PlaceRect(_prepSealEmptyText?.rectTransform, new Rect(168f, 110f, 1752f, 64f));
                for (int i = 0; i < _prepSealSlots.Length; i++)
                    PlaceRect(_prepSealSlots[i]?.Button?.Rect, new Rect(168f + i * 438f, 110f, 426f, 64f));
                PlaceChild(_prepPanel, "PrepPetLabel", new Rect(30f, 192f, 126f, 34f));
                PlaceChild(_prepPanel, "PrepPetSubLabel", new Rect(30f, 228f, 126f, 24f));
                PlaceRect(_prepPetEmptyText?.rectTransform, new Rect(168f, 184f, 1752f, 86f));
                for (int i = 0; i < _prepPetSlots.Length; i++)
                    PlaceRect(_prepPetSlots[i]?.Button?.Rect, new Rect(168f + i * 294f, 184f, 282f, 86f));
                PlaceChild(_prepPanel, "PrepCoordDivider", new Rect(31f, 274f, 1518f, 1f));
                PlaceChild(_prepPanel, "PrepEnemyLabel", new Rect(31f, 275f, 114f, 26f));
                PlaceRect(_prepEnemySummaryText?.rectTransform, new Rect(168f, 275f, 1380f, 26f));
                PlaceRect(_prepRivalryTagRoot, new Rect(1288f, 256f, 260f, 44f));
                PlaceChild(_prepPanel, "PrepTeamLabel", new Rect(31f, 304f, 114f, 44f));
                PlaceChild(_prepPanel, "PrepTeamScroll", new Rect(168f, 300f, 1380f, 52f));
                PlaceRect(_prepLockHintText?.rectTransform, new Rect(1580f, 271f, 352f, 23f));
                PlaceRect(_prepLockButton?.Rect, new Rect(1580f, 294f, 352f, 62f));
            }
            else
            {
                PlaceRect(_prepPanel, OffsetY(BattlePortraitProfile.PrepPanelRect, -bottomLift));
                PlaceChild(_prepPanel, "PrepTitlePlaque", new Rect(248f, -4f, 520f, 78f));
                PlaceRect(_prepTitleText?.rectTransform, new Rect(248f, 16f, 520f, 52f));
                PlaceChild(_prepPanel, "PrepSubtitle", new Rect(24f, 74f, 580f, 26f));
                PlaceChild(_prepPanel, "PrepSubtitleNote", new Rect(24f, 100f, 580f, 22f));
                PlaceChild(_prepPanel, "PrepClockRing", new Rect(628f, 74f, 36f, 36f));
                PlaceRect(_prepCountdownText?.rectTransform, new Rect(668f, 70f, 124f, 40f));
                PlaceChild(_prepPanel, "PrepCountdownTrack", new Rect(672f, 112f, 118f, 4f));
                PlaceChild(_prepPanel, "PrepReadyDivider", new Rect(800f, 74f, 1f, 36f));
                PlaceRect(_prepTeamReadyText?.rectTransform, new Rect(808f, 72f, 120f, 38f));
                for (int i = 0; i < _prepReadyDots.Length; i++)
                    if (_prepReadyDots[i] != null) PlaceRect(_prepReadyDots[i].rectTransform, new Rect(934f + i * 13f, 84f, 10f, 15f));

                // 4 枚赛季印：2×2 网格（x=134..992 <= 1016，保持 424×64 原生可读尺寸）
                PlaceChild(_prepPanel, "PrepSealLabel", new Rect(20f, 146f, 106f, 32f));
                PlaceChild(_prepPanel, "PrepSealSubLabel", new Rect(20f, 180f, 106f, 22f));
                PlaceRect(_prepSealEmptyText?.rectTransform, new Rect(134f, 134f, 858f, 134f));
                for (int i = 0; i < _prepSealSlots.Length; i++)
                {
                    int col = i % 2;
                    int row = i / 2;
                    PlaceRect(_prepSealSlots[i]?.Button?.Rect, new Rect(134f + col * 434f, 134f + row * 70f, 424f, 64f));
                }

                // 6 只首发宠：3×2 网格（x=134..990 <= 1016，保持 280×86 原生尺寸）
                PlaceChild(_prepPanel, "PrepPetLabel", new Rect(20f, 314f, 106f, 32f));
                PlaceChild(_prepPanel, "PrepPetSubLabel", new Rect(20f, 348f, 106f, 22f));
                PlaceRect(_prepPetEmptyText?.rectTransform, new Rect(134f, 282f, 858f, 180f));
                for (int i = 0; i < _prepPetSlots.Length; i++)
                {
                    int col = i % 3;
                    int row = i / 3;
                    PlaceRect(_prepPetSlots[i]?.Button?.Rect, new Rect(134f + col * 288f, 282f + row * 94f, 280f, 86f));
                }

                PlaceChild(_prepPanel, "PrepCoordDivider", new Rect(24f, 478f, 968f, 1f));
                PlaceChild(_prepPanel, "PrepEnemyLabel", new Rect(20f, 488f, 108f, 26f));
                PlaceRect(_prepEnemySummaryText?.rectTransform, new Rect(134f, 488f, 594f, 26f));
                PlaceRect(_prepRivalryTagRoot, new Rect(734f, 480f, 260f, 44f));
                PlaceChild(_prepPanel, "PrepTeamLabel", new Rect(20f, 530f, 108f, 44f));
                PlaceChild(_prepPanel, "PrepTeamScroll", new Rect(134f, 526f, 858f, 52f));
                PlaceRect(_prepLockHintText?.rectTransform, new Rect(24f, 616f, 590f, 26f));
                PlaceRect(_prepLockButton?.Rect, new Rect(636f, 598f, 356f, 68f));
            }
        }

        private void ApplyPrepBanPanelChildrenLayout(bool portrait, float bottomLift)
        {
            if (_prepBanPanel == null) return;
            if (!portrait)
            {
                PlaceRect(_prepBanPanel, new Rect(300f, 248f, 1960f, 420f));
                PlaceRect(_prepBanTitleText?.rectTransform, new Rect(28f, 16f, 540f, 34f));
                PlaceRect(_prepBanCountText?.rectTransform, new Rect(28f, 52f, 540f, 26f));
                for (int i = 0; i < _prepBanSlots.Length; i++)
                    PlaceChild(_prepBanPanel, $"PrepBanSlot_{i}", new Rect(580f + i * 86f, 12f, 72f, 92f));
                PlaceRect(_prepProtectSlotRoot, new Rect(852f, 12f, 72f, 92f));
                for (int i = 0; i < _prepBanTabs.Length; i++)
                    PlaceRect(_prepBanTabs[i]?.Rect, new Rect(950f + i * 144f, 26f, 136f, 42f));
                PlaceRect(_prepBanModeButton?.Rect, new Rect(1544f, 26f, 196f, 42f));
                PlaceRect(_prepBanClearButton?.Rect, new Rect(1754f, 26f, 178f, 42f));
                PlaceChild(_prepBanPanel, "PrepBanDivider", new Rect(24f, 102f, 1912f, 1f));
                PlaceChild(_prepBanPanel, "PrepBanViewport", new Rect(24f, 108f, 1912f, 300f));
                if (_prepBanContent != null)
                    _prepBanContent.sizeDelta = new Vector2(1912f, Mathf.Max(300f, _prepBanContent.sizeDelta.y));
            }
            else
            {
                PlaceRect(_prepBanPanel, OffsetY(BattlePortraitProfile.PrepBanPanelRect, -bottomLift));
                PlaceRect(_prepBanTitleText?.rectTransform, new Rect(24f, 12f, 516f, 32f));
                PlaceRect(_prepBanCountText?.rectTransform, new Rect(24f, 46f, 516f, 24f));
                for (int i = 0; i < _prepBanSlots.Length; i++)
                    PlaceChild(_prepBanPanel, $"PrepBanSlot_{i}", new Rect(556f + i * 82f, 10f, 72f, 90f));
                PlaceRect(_prepProtectSlotRoot, new Rect(814f, 10f, 72f, 90f));
                for (int i = 0; i < _prepBanTabs.Length; i++)
                    PlaceRect(_prepBanTabs[i]?.Rect, new Rect(24f + i * 144f, 106f, 136f, 42f));
                PlaceRect(_prepBanModeButton?.Rect, new Rect(616f, 106f, 196f, 42f));
                PlaceRect(_prepBanClearButton?.Rect, new Rect(822f, 106f, 170f, 42f));
                PlaceChild(_prepBanPanel, "PrepBanDivider", new Rect(24f, 156f, 968f, 1f));
                PlaceChild(_prepBanPanel, "PrepBanViewport", new Rect(24f, 164f, 968f, 386f));
                if (_prepBanContent != null)
                    _prepBanContent.sizeDelta = new Vector2(968f, Mathf.Max(386f, _prepBanContent.sizeDelta.y));
            }
        }

        private static void PlaceChild(RectTransform parent, string childName, Rect rect)
        {
            if (parent == null) return;
            var child = parent.Find(childName) as RectTransform;
            if (child != null) PlaceRect(child, rect);
        }

        private sealed class BattleLandscapeLayoutStrategy : IBattleLayoutStrategy
        {
            public bool IsPortrait => false;

            public void Apply(BattleScreen s, ViewportSnapshot snapshot)
            {
                float w = QdaoUguiTheme.DesignWidth;
                float h = QdaoUguiTheme.DesignHeight;
                float offset = s._lastAppliedTopInsetPx;

                s.ApplyAllLayerSizes(w, h);
                s.ResetWorldStageFraming();
                s._commandRing?.ApplyOrientationLayout(false, 0f);

                s._roundCounter?.ApplyRect(new Rect(RoundCounterX, RoundCounterY + offset, BattleRoundCounter.Width, BattleRoundCounter.Height));
                PlaceRect(s._tacticalPuzzleBadgeRoot, new Rect(RoundCounterX + BattleRoundCounter.Width + 14f, RoundCounterY + 4f + offset, 440f, 62f));
                s._logPanel?.ApplyLayout(OffsetY(LogButtonRect, offset), OffsetY(BattleLogPanel.PanelRect, offset));
                s._orderBar?.ApplyOrientation(false, BattleActionOrderBar.Top + offset);
                PlaceRect(s._timerRoot, OffsetY(TimerRect, offset));
                PlaceRect(s._phaseText?.rectTransform, new Rect(40f, 98f + offset, 620f, 36f));
                PlaceRect(s._pendingText?.rectTransform, OffsetY(PendingTextRect, offset));
                PlaceRect(s._spectateText?.rectTransform, new Rect(40f, 170f + offset, 620f, 40f));
                PlaceRect(s._channelBanner?.rectTransform, OffsetY(ChannelBannerRect, offset));
                PlaceRect(s._reconnectButton?.Rect, OffsetY(ReconnectRect, offset));
                PlaceRect(s._spectatorPrepBanner, new Rect(920f, 122f + offset, 720f, 66f));
                PlaceRect(s._banStripRoot, new Rect((w - 560f) * 0.5f, 118f + offset, 560f, 56f));
                PlaceRect(s._banStripDetailRoot, new Rect((w - 820f) * 0.5f, 178f + offset, 820f, 82f));
                PlaceRect(s._banRevealRoot, new Rect((w - 880f) * 0.5f, 64f + offset, 880f, 200f));
                PlaceRect(s._winStreakBanner, new Rect(548f, 24f + offset, 320f, 64f));
                PlaceRect(s._showcaseBannerRoot, new Rect((w - 720f) * 0.5f, 126f + offset, 720f, 140f));

                float partyOffset = offset;
                if (snapshot.HasMinigameCapsule)
                    partyOffset = Mathf.Max(partyOffset, snapshot.LogicalCapsuleBottomFromTopPx + 12f);
#if UNITY_WEBGL && !UNITY_EDITOR
                partyOffset = Mathf.Max(partyOffset, 155f);
#endif
                s._partyCards?.ApplyOrientation(false, partyOffset);

                PlaceRect(s._targetHintText?.rectTransform, TargetHintRect);
                PlaceRect(s._confirmButton?.Rect, ConfirmRect);
                PlaceRect(s._cancelButton?.Rect, CancelRect);
                PlaceRect(s._hintText?.rectTransform, HintRect);
                PlaceRect(s._stopWatchButton?.Rect, StopWatchRect);
                PlaceRect(s._surrenderButton?.Rect, SurrenderButtonRect);
                PlaceRect(s._quickParryButton?.Rect, new Rect(1660f, 926f, 320f, 54f));
                PlaceRect(s._pingBarRoot, new Rect(40f, 868f, 420f, 84f));
                PlaceRect(s._surrenderConfirmStrip, new Rect(280f, 480f, 880f, 92f));
                PlaceRect(s._surrenderVoteStrip, new Rect(280f, 480f, 940f, 92f));

                s._spectateChatPanel?.ApplyLayout(SpectateChatButtonRect, BattleSpectateChatPanel.PanelRect);

                PlaceRect(s._replayPrevButton?.Rect, ReplayPrevRect);
                PlaceRect(s._replayPauseButton?.Rect, ReplayPauseRect);
                PlaceRect(s._replayNextButton?.Rect, ReplayNextRect);
                PlaceRect(s._replaySpeedButton?.Rect, ReplaySpeedRect);
                PlaceRect(s._replaySkipButton?.Rect, ReplaySkipRect);
                PlaceRect(s._replayJumpInputPlate, ReplayJumpInputRect);
                if (s._replayJumpInput != null) PlaceRect(s._replayJumpInput.GetComponent<RectTransform>(), new Rect(0f, 0f, ReplayJumpInputRect.width, ReplayJumpInputRect.height));
                PlaceRect(s._replayJumpButton?.Rect, ReplayJumpRect);
                PlaceRect(s._replayStatsButton?.Rect, ReplayStatsRect);
                s._replayOverlay?.ApplyOrientation(false, 0f);

                s.ApplySkillPanelInternalGeometry(new Rect(830f, 380f, 900f, 400f));
                s.ApplyStatusPopupGeometry(w, h, new Rect((w - 760f) * 0.5f, (h - 540f) * 0.5f, 760f, 540f));
                s.ApplyPrepPanelChildrenLayout(false, 0f);
                s.ApplyPrepBanPanelChildrenLayout(false, 0f);
                s._itemBagPanel?.ApplyOrientation();
                s._skillDetailCard?.ApplyOrientation(false, 0f, 0f);
            }
        }

        private sealed class BattlePortraitLayoutStrategy : IBattleLayoutStrategy
        {
            public bool IsPortrait => true;

            public void Apply(BattleScreen s, ViewportSnapshot snapshot)
            {
                float w = BattlePortraitProfile.DesignWidth;
                float h = BattlePortraitProfile.DesignHeight;
                var topBand = UiSafeFrame.ComputeTopHeaderSafeBand(snapshot);
                float row1Offset = Mathf.Max(s._lastAppliedTopInsetPx, topBand.TopPx);
                float bottomLift = s._lastAppliedBottomInsetPx;

                s.ApplyAllLayerSizes(w, h);
                s._commandRing?.ApplyOrientationLayout(true, bottomLift);

                // 顶栏第 1 行：严格位于胶囊左缘之内（Timer 右缘 585，胶囊左缘常在 ~780；极端宽胶囊时自动左移避让）
                Rect timerRect = OffsetY(BattlePortraitProfile.TimerRect, row1Offset);
                if (topBand.HasCapsule && timerRect.xMax > topBand.RightBeforeCapsulePx)
                    timerRect.x = Mathf.Max(416f, topBand.RightBeforeCapsulePx - timerRect.width);

                s._roundCounter?.ApplyRect(OffsetY(BattlePortraitProfile.RoundCounterRect, row1Offset));
                PlaceRect(s._timerRoot, timerRect);

                // 第 2 行起全部落在胶囊底边与第 1 行底边的较大值之下，100% 全宽安全
                float fullWidthStartTop = Mathf.Max(row1Offset + BattlePortraitProfile.OrderBarOffsetBelowRow1, topBand.BelowCapsuleTopPx + 4f);
                s._logPanel?.ApplyLayout(
                    OffsetY(BattlePortraitProfile.LogButtonRect, row1Offset),
                    new Rect(BattlePortraitProfile.LogPanelRect.x, fullWidthStartTop + 8f, BattlePortraitProfile.LogPanelRect.width, BattlePortraitProfile.LogPanelRect.height));
                PlaceRect(s._tacticalPuzzleBadgeRoot, new Rect(BattlePortraitProfile.TacticalPuzzleBadgeRect.x, fullWidthStartTop - 2f,
                    BattlePortraitProfile.TacticalPuzzleBadgeRect.width, BattlePortraitProfile.TacticalPuzzleBadgeRect.height));

                s._orderBar?.ApplyOrientation(true, fullWidthStartTop);
                float partyTopY = fullWidthStartTop + BattlePortraitProfile.PartyStripOffsetBelowOrderBar;
                s._partyCards?.ApplyOrientation(true, partyTopY);

                float statusBandTop = partyTopY + 70f;
                PlaceRect(s._phaseText?.rectTransform, new Rect(28f, statusBandTop, 500f, 32f));
                PlaceRect(s._pendingText?.rectTransform, new Rect(540f, statusBandTop, 512f, 30f));
                PlaceRect(s._spectateText?.rectTransform, new Rect(28f, statusBandTop + 32f, 500f, 32f));
                PlaceRect(s._winStreakBanner, new Rect(732f, fullWidthStartTop - 6f, 320f, 58f));

                // 自动把整个战场舞台框入顶栏状态行之下、底部辅助按钮带之上
                float safeStageTop = statusBandTop + 38f;
                float safeStageBottom = BattlePortraitProfile.SurrenderRect.y - bottomLift - 14f;
                s.ApplyPortraitStageFraming(safeStageTop, safeStageBottom);

                PlaceRect(s._channelBanner?.rectTransform, new Rect(28f, statusBandTop + 6f, 800f, 56f));
                PlaceRect(s._reconnectButton?.Rect, new Rect(840f, statusBandTop + 4f, 212f, 60f));
                PlaceRect(s._banStripRoot, new Rect((w - 560f) * 0.5f, statusBandTop + 4f, 560f, 56f));
                PlaceRect(s._banStripDetailRoot, new Rect((w - 820f) * 0.5f, statusBandTop + 64f, 820f, 82f));
                PlaceRect(s._banRevealRoot, new Rect((w - 880f) * 0.5f, statusBandTop + 12f, 880f, 200f));
                PlaceRect(s._spectatorPrepBanner, new Rect((w - 720f) * 0.5f, statusBandTop + 6f, 720f, 66f));
                PlaceRect(s._showcaseBannerRoot, new Rect((w - 720f) * 0.5f, statusBandTop + 8f, 720f, 140f));

                // 底部目标确认 / 辅助操作带 / 提示
                PlaceRect(s._targetHintText?.rectTransform, OffsetY(BattlePortraitProfile.TargetHintRect, -bottomLift));
                PlaceRect(s._confirmButton?.Rect, OffsetY(BattlePortraitProfile.ConfirmRect, -bottomLift));
                PlaceRect(s._cancelButton?.Rect, OffsetY(BattlePortraitProfile.CancelRect, -bottomLift));
                PlaceRect(s._hintText?.rectTransform, OffsetY(BattlePortraitProfile.HintRect, -bottomLift));
                PlaceRect(s._surrenderButton?.Rect, OffsetY(BattlePortraitProfile.SurrenderRect, -bottomLift));
                PlaceRect(s._quickParryButton?.Rect, OffsetY(BattlePortraitProfile.QuickParryRect, -bottomLift));
                PlaceRect(s._pingBarRoot, OffsetY(BattlePortraitProfile.PingBarRect, -bottomLift));
                PlaceRect(s._surrenderConfirmStrip, BattlePortraitProfile.SurrenderConfirmStripRect);
                PlaceRect(s._surrenderVoteStrip, BattlePortraitProfile.SurrenderVoteStripRect);

                s._spectateChatPanel?.ApplyLayout(
                    OffsetY(BattlePortraitProfile.SpectateChatButtonRect, -bottomLift),
                    OffsetY(BattlePortraitProfile.SpectateChatPanelRect, -bottomLift));

                // 战报回放双排大拇指控制台 + 退出观战/回放钮
                PlaceRect(s._replayPrevButton?.Rect, OffsetY(BattlePortraitProfile.ReplayControlRect(0), -bottomLift));
                PlaceRect(s._replayPauseButton?.Rect, OffsetY(BattlePortraitProfile.ReplayControlRect(1), -bottomLift));
                PlaceRect(s._replayNextButton?.Rect, OffsetY(BattlePortraitProfile.ReplayControlRect(2), -bottomLift));
                PlaceRect(s._replaySpeedButton?.Rect, OffsetY(BattlePortraitProfile.ReplayControlRect(3), -bottomLift));
                PlaceRect(s._replaySkipButton?.Rect, OffsetY(BattlePortraitProfile.ReplayControlRect(4), -bottomLift));
                Rect jumpInputRect = OffsetY(BattlePortraitProfile.ReplayControlRect(5), -bottomLift);
                PlaceRect(s._replayJumpInputPlate, jumpInputRect);
                if (s._replayJumpInput != null) PlaceRect(s._replayJumpInput.GetComponent<RectTransform>(), new Rect(0f, 0f, jumpInputRect.width, jumpInputRect.height));
                PlaceRect(s._replayJumpButton?.Rect, OffsetY(BattlePortraitProfile.ReplayControlRect(6), -bottomLift));
                PlaceRect(s._replayStatsButton?.Rect, OffsetY(BattlePortraitProfile.ReplayControlRect(7), -bottomLift));
                PlaceRect(s._stopWatchButton?.Rect, OffsetY(s._replay ? BattlePortraitProfile.ReplayControlRect(8) : BattlePortraitProfile.StopWatchRect, -bottomLift));
                s._replayOverlay?.ApplyOrientation(true, statusBandTop + 20f - BattlePortraitProfile.ReplayHighlightStripRect.y);

                // 全量子弹层原生竖版重排（localScale = 1.0）
                s.ApplySkillPanelInternalGeometry(OffsetY(BattlePortraitProfile.SkillPanelRect, -bottomLift));
                s.ApplyStatusPopupGeometry(w, h, BattlePortraitProfile.StatusCardRect);
                s.ApplyPrepPanelChildrenLayout(true, bottomLift);
                s.ApplyPrepBanPanelChildrenLayout(true, bottomLift);
                s._itemBagPanel?.ApplyOrientation();
                s._skillDetailCard?.ApplyOrientation(true, row1Offset, bottomLift);
            }
        }
    }
}
