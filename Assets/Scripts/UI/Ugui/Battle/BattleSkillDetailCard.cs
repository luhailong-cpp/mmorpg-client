using System;
using MmorpgClient.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 战斗内技能详细介绍浮卡（同源 1:1 `gpt-image-2.6-sunburst max` 母图切图 + `layout.json` 坐标驱动）：
    /// - 点击可施放技能进入选目标时同步展示，附「返回列表」直达上一层技能列表；
    /// - 在技能列表内点击冷却/法力不足/禁用/被动技能，或取消施法返回列表时停靠在列表旁展示；
    /// - 严格遵循 `QdaoUguiTheme.ApplyTypography` 排版管线，不覆盖材质，不依赖鼠标悬停。
    /// </summary>
    public sealed class BattleSkillDetailCard
    {
        public const string ArtRoot = "UI/Ugui/Battle/SkillDetail";
        public const float NativeWidth = 768f;
        public const float NativeHeight = 448f;

        /// <summary>横屏（2560×1080）敌方目标选目标态停靠区：右中非敌方侧，零遮挡全部 10 敌方槽位+宠物位、命令环、角色卡、化劲防御与底栏。</summary>
        public static readonly Rect LandscapeEnemyTargetRect = new Rect(1284f, 472f, NativeWidth, NativeHeight);
        /// <summary>横屏（2560×1080）友方/自身选目标态停靠区：左中非友方侧，零遮挡全部 10 我方槽位+宠物位、投降/召唤/标点条与底栏。</summary>
        public static readonly Rect LandscapeAllyTargetRect = new Rect(280f, 412f, NativeWidth, NativeHeight);
        /// <summary>横屏（2560×1080）技能列表伴随态停靠区：紧邻技能列表左侧（830），留 16px 呼吸间距。</summary>
        public static readonly Rect LandscapePanelDockRect = new Rect(46f, 356f, NativeWidth, NativeHeight);

        private readonly RectTransform _root;
        private readonly Image _shellImage;
        private readonly Image _iconImage;
        private readonly Image _iconBanStamp;
        private readonly RectTransform _seasonCornerBadge;
        private readonly TMP_Text _titleText;
        private readonly TMP_Text _nameText;
        private readonly Image _categoryPill;
        private readonly TMP_Text _categoryText;
        private readonly Image _statusPill;
        private readonly TMP_Text _statusText;
        private readonly TMP_Text[] _statLabels = new TMP_Text[3];
        private readonly TMP_Text[] _statValues = new TMP_Text[3];
        private readonly TMP_Text _descHeadingText;
        private readonly RectTransform _descViewport;
        private readonly RectTransform _descContent;
        private readonly TMP_Text _descText;
        private readonly ScrollRect _descScroll;
        private readonly TMP_Text _hintText;
        private readonly Button _backButton;
        private readonly Button _castButton;
        private readonly Button _closeButton;
        private readonly Rect _hintRect;
        private readonly Rect _backRect;
        private readonly Rect _castRect;
        private readonly Sprite _statusReadySprite;
        private readonly Sprite _statusBlockedSprite;

        private readonly Action _onReturnToSkillList;
        private readonly Action<uint> _onCastSkill;
        private uint _currentSkillId;
        private bool _inTargetMode;
        private BattleSkillDetailTargetSide _targetSide;
        private bool _portraitMode;
        private float _safeTopOffset;
        private float _safeBottomLift;

        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public uint CurrentSkillId => _currentSkillId;
        public RectTransform Root => _root;

        public BattleSkillDetailCard(
            UnityEngine.Transform parent,
            Action onReturnToSkillList,
            Action<uint> onCastSkill)
        {
            _onReturnToSkillList = onReturnToSkillList;
            _onCastSkill = onCastSkill;

            var shellSprite = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_frame_9slice")
                ?? QdaoMaster1to1.LoadOptionalSprite(ArtRoot, "shell_empty");
            _root = QdaoUguiFactory.CreateRect("BattleSkillDetailCard", parent,
                LandscapeEnemyTargetRect.x, LandscapeEnemyTargetRect.y, NativeWidth, NativeHeight);
            _shellImage = QdaoUguiFactory.CreateImage("BattleSkillDetailShell", _root,
                28f, 18f, NativeWidth - 56f, NativeHeight - 30f, shellSprite, raycastTarget: true);
            if (shellSprite != null)
            {
                _shellImage.type = shellSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                _shellImage.pixelsPerUnitMultiplier = 1f;
                _shellImage.preserveAspect = false;
                _shellImage.color = Color.white;
                Attribute.CharacterAttributeVisuals.DecorateTeamWindow(_shellImage.rectTransform, NativeWidth - 56f, NativeHeight - 30f, 0.72f);
            }
            else
            {
                _shellImage.color = SeasonEconomyUiArt.BattleArenaPaper;
                BattleRoundCounter.ApplyNineSlice(_shellImage, "panel_9slice");
            }
            var plaqueSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque");
            if (plaqueSp != null)
                QdaoUguiFactory.CreateImage("TeamTitlePlaque", _root, (NativeWidth - 420f) * 0.5f, -20f, 420f, 78f, plaqueSp, false).preserveAspect = true;

            // 1. 顶部匾额标题 + 右上关闭钮
            var titleRect = RectOf("titleLabel", new Rect(260f, 8f, 248f, 40f));
            _titleText = QdaoMaster1to1.CreateStyledText(
                _root, "SkillDetailTitle", UiText.Get(UiTextIds.UI_ATTRIBUTE_0109),
                (NativeWidth - 280f) * 0.5f, 8f, 280f, 40f,
                24f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 18f);

            var closeSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_btn");
            if (closeSp != null)
            {
                _closeButton = QdaoUguiFactory.CreateArtButton("SkillDetailClose", _root, NativeWidth - 88f, -14f, 74f, 76f, closeSp, out var cImg);
                cImg.preserveAspect = true;
                _closeButton.onClick.AddListener(Hide);
            }
            else
            {
                var closeRect = RectOf("closeHit", new Rect(694f, 26f, 54f, 54f));
                _closeButton = QdaoUguiFactory.CreateHitButton("SkillDetailClose", _root,
                    closeRect.x, closeRect.y, closeRect.width, closeRect.height);
                _closeButton.onClick.AddListener(Hide);
                if (shellSprite == null)
                {
                    QdaoMaster1to1.CreateStyledText(_closeButton.transform, "CloseFallback", "×",
                        0f, 0f, closeRect.width, closeRect.height, 26f,
                        SeasonEconomyUiArt.BattleArenaInk, QdaoUiTypographyRole.Heading,
                        TextAlignmentOptions.Center);
                }
            }

            // 2. 左上技能图标槽 + 图标 + 禁用戳/赛季角标
            var iconSlotRect = RectOf("iconSlot", new Rect(78f, 82f, 96f, 96f));
            var iconSlotSprite = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_slot_normal")
                ?? QdaoMaster1to1.LoadOptionalSprite(ArtRoot, "icon_slot");
            var slotImg = QdaoUguiFactory.CreateImage("SkillDetailIconSlot", _root,
                iconSlotRect.x, iconSlotRect.y, iconSlotRect.width, iconSlotRect.height,
                iconSlotSprite, raycastTarget: false);
            if (iconSlotSprite == null) slotImg.color = new Color(0.86f, 0.80f, 0.68f, 0.85f);

            var iconRect = RectOf("skillIcon", new Rect(iconSlotRect.x + 11f, iconSlotRect.y + 11f,
                iconSlotRect.width - 22f, iconSlotRect.height - 22f));
            _iconImage = QdaoUguiFactory.CreateImage("SkillDetailIcon", _root,
                iconRect.x, iconRect.y, iconRect.width, iconRect.height, null, raycastTarget: false);
            _iconImage.preserveAspect = true;

            var banStampSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("skill_banned_stamp");
            _iconBanStamp = QdaoUguiFactory.CreateImage("SkillDetailBanStamp", _iconImage.transform,
                0f, 0f, iconRect.width, iconRect.height, banStampSprite, raycastTarget: false);
            _iconBanStamp.preserveAspect = true;
            _iconBanStamp.gameObject.SetActive(false);

            _seasonCornerBadge = SeasonV1UiArt.CreateSeasonCornerBadge(_iconImage.transform,
                "SkillDetailSeasonBadge", Mathf.Max(0f, iconRect.width - 24f), 2f, 22f);
            _seasonCornerBadge.gameObject.SetActive(false);

            // 3. 标题行：技能名 + 分类胶囊 + 当前状态胶囊
            var nameRect = RectOf("nameLabel", new Rect(188f, 82f, 200f, 36f));
            _nameText = QdaoMaster1to1.CreateStyledText(_root, "SkillDetailName", string.Empty,
                nameRect.x, nameRect.y, nameRect.width, nameRect.height,
                26f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 18f);

            var catRect = RectOf("categoryPill", new Rect(394f, 84f, 146f, 32f));
            var catSprite = QdaoMaster1to1.LoadOptionalSprite(ArtRoot, "pill_category");
            _categoryPill = CreatePill(_root, "SkillDetailCategoryPill", catRect, catSprite,
                new Color(0.85f, 0.91f, 0.84f, 0.95f));
            _categoryText = QdaoMaster1to1.CreateStyledText(_categoryPill.transform, "SkillDetailCategoryText",
                string.Empty, 8f, 0f, catRect.width - 16f, catRect.height,
                16f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

            var statusRect = RectOf("statusPill", new Rect(546f, 84f, 144f, 32f));
            _statusReadySprite = QdaoMaster1to1.LoadOptionalSprite(ArtRoot, "pill_status_ready");
            _statusBlockedSprite = QdaoMaster1to1.LoadOptionalSprite(ArtRoot, "pill_status_blocked");
            _statusPill = CreatePill(_root, "SkillDetailStatusPill", statusRect, _statusReadySprite,
                new Color(0.20f, 0.50f, 0.36f, 0.92f));
            _statusText = QdaoMaster1to1.CreateStyledText(_statusPill.transform, "SkillDetailStatusText",
                string.Empty, 8f, 0f, statusRect.width - 16f, statusRect.height,
                16f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Primary,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

            // 4. 三项结构化参数槽：法力消耗 / 冷却回合 / 作用目标
            var chipSprite = QdaoMaster1to1.LoadOptionalSprite(ArtRoot, "stat_chip");
            uint[] statTitleIds =
            {
                UiTextIds.UI_SKILLS_0403,
                UiTextIds.UI_SKILLS_0405,
                UiTextIds.UI_ATTRIBUTE_0130,
            };
            Rect[] fallbackChips =
            {
                new Rect(188f, 126f, 162f, 52f),
                new Rect(358f, 126f, 162f, 52f),
                new Rect(528f, 126f, 162f, 52f),
            };
            for (int i = 0; i < 3; i++)
            {
                var r = RectOf($"statChip{i}", fallbackChips[i]);
                var chip = CreatePill(_root, $"SkillDetailStat{i}", r, chipSprite,
                    new Color(0.95f, 0.90f, 0.80f, 0.96f));
                _statLabels[i] = QdaoMaster1to1.CreateStyledText(chip.transform, "Label",
                    UiText.Get(statTitleIds[i]), 8f, 3f, r.width - 16f, r.height * 0.44f,
                    14f, BattleFidelityArt.Muted, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 11f);
                _statValues[i] = QdaoMaster1to1.CreateStyledText(chip.transform, "Value",
                    string.Empty, 8f, r.height * 0.44f, r.width - 16f, r.height * 0.52f,
                    17f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);
            }

            // 5. 中部「效果 / 详情」与可滚动正文视口
            var headRect = RectOf("descHeading", new Rect(98f, 194f, 180f, 28f));
            _descHeadingText = QdaoMaster1to1.CreateStyledText(_root, "SkillDetailDescHeading",
                UiText.Get(UiTextIds.UI_PET_0126),
                headRect.x, headRect.y, headRect.width, headRect.height,
                19f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 14f);

            var descRect = RectOf("descViewport", new Rect(92f, 228f, 574f, 122f));
            _descViewport = QdaoUguiFactory.CreateRect("SkillDetailDescViewport", _root,
                descRect.x, descRect.y, descRect.width, descRect.height);
            var hitBg = _descViewport.gameObject.AddComponent<Image>();
            hitBg.color = new Color(0f, 0f, 0f, 0.001f);
            hitBg.raycastTarget = true;
            _descViewport.gameObject.AddComponent<RectMask2D>();

            _descContent = QdaoUguiFactory.CreateRect("SkillDetailDescContent", _descViewport,
                0f, 0f, descRect.width, descRect.height);
            _descText = QdaoMaster1to1.CreateStyledText(_descContent, "SkillDetailDescText",
                string.Empty, 6f, 4f, descRect.width - 12f, descRect.height - 8f,
                20f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.TopLeft, wrap: true);
            _descText.overflowMode = TextOverflowModes.Overflow;

            _descScroll = _descViewport.gameObject.AddComponent<ScrollRect>();
            _descScroll.viewport = _descViewport;
            _descScroll.content = _descContent;
            _descScroll.horizontal = false;
            _descScroll.vertical = true;
            _descScroll.movementType = ScrollRect.MovementType.Clamped;
            _descScroll.scrollSensitivity = 36f;

            var scrollRect = RectOf("scrollTrack", new Rect(672f, 228f, 16f, 122f));
            BuildScrollbar(_root, _descScroll, scrollRect);

            // 6. 底部指引文案 + 「返回列表」次钮 / 「选择目标后施放」主钮
            _hintRect = RectOf("actionHint", new Rect(98f, 367f, 264f, 36f));
            _hintText = QdaoMaster1to1.CreateStyledText(_root, "SkillDetailHint", string.Empty,
                _hintRect.x, _hintRect.y, _hintRect.width, _hintRect.height,
                16f, BattleFidelityArt.Muted, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.MidlineLeft, wrap: true, autoSize: true, minFontSize: 12f);

            _backRect = RectOf("btnSecondary", new Rect(370f, 364f, 143f, 42f));
            _backButton = QdaoMaster1to1.CreateMasterButton(_root, "SkillDetailBackBtn",
                UiText.Get(UiTextIds.UI_BATTLE_0111),
                _backRect.x, _backRect.y, _backRect.width, _backRect.height,
                ArtRoot, "btn_secondary", () => _onReturnToSkillList?.Invoke(),
                primary: false, fontSize: 18f);

            _castRect = RectOf("btnPrimary", new Rect(513f, 356f, 182f, 51f));
            _castButton = QdaoMaster1to1.CreateMasterButton(_root, "SkillDetailCastBtn",
                UiText.Get(UiTextIds.UI_BATTLE_0308),
                _castRect.x, _castRect.y, _castRect.width, _castRect.height,
                ArtRoot, "btn_primary", () =>
                {
                    if (_currentSkillId != 0u) _onCastSkill?.Invoke(_currentSkillId);
                },
                primary: true, fontSize: 18f);

            _root.gameObject.SetActive(false);
        }

        public void Show(
            BattleSkillDetailSnapshot snapshot,
            Sprite iconSprite,
            bool inTargetMode,
            BattleSkillDetailTargetSide targetSide = BattleSkillDetailTargetSide.None)
        {
            if (_root == null || snapshot == null) return;
            _currentSkillId = snapshot.SkillId;
            _inTargetMode = inTargetMode;
            _targetSide = inTargetMode ? targetSide : BattleSkillDetailTargetSide.None;

            // 运行期语种热切后刷新固定标签
            _titleText.text = UiText.Get(UiTextIds.UI_ATTRIBUTE_0109);
            _descHeadingText.text = UiText.Get(UiTextIds.UI_PET_0126);
            _statLabels[0].text = UiText.Get(UiTextIds.UI_SKILLS_0403);
            _statLabels[1].text = UiText.Get(UiTextIds.UI_SKILLS_0405);
            _statLabels[2].text = UiText.Get(UiTextIds.UI_ATTRIBUTE_0130);

            _iconImage.sprite = iconSprite != null ? iconSprite : QdaoRefreshArt.Load("round_badge_taiji");
            _iconImage.color = snapshot.IsRuleBan ? new Color(0.55f, 0.55f, 0.55f, 0.88f) : Color.white;
            if (_iconBanStamp != null) _iconBanStamp.gameObject.SetActive(snapshot.IsRuleBan && _iconBanStamp.sprite != null);
            if (_seasonCornerBadge != null) _seasonCornerBadge.gameObject.SetActive(snapshot.IsSeasonal);

            _nameText.text = snapshot.Name;
            _categoryText.text = snapshot.CategoryBadge;
            _statusText.text = snapshot.StatusBadge;
            ApplyStatusStyle(snapshot.StatusSeverity);

            _statValues[0].text = snapshot.ManaCostValue;
            _statValues[1].text = snapshot.CooldownValue;
            _statValues[2].text = snapshot.TargetValue;

            _descText.text = snapshot.Description;
            float textWidth = Mathf.Max(40f, _descViewport.rect.width > 1f ? _descViewport.rect.width - 12f : _descViewport.sizeDelta.x - 12f);
            float viewHeight = Mathf.Max(40f, _descViewport.rect.height > 1f ? _descViewport.rect.height : _descViewport.sizeDelta.y);
            float prefHeight = Mathf.Max(viewHeight, _descText.GetPreferredValues(_descText.text, textWidth, 0f).y + 12f);
            _descText.rectTransform.sizeDelta = new Vector2(textWidth, prefHeight);
            _descContent.sizeDelta = new Vector2(textWidth + 12f, prefHeight);
            _descContent.anchoredPosition = Vector2.zero;
            _descScroll.velocity = Vector2.zero;
            _descScroll.verticalNormalizedPosition = 1f;

            _hintText.text = snapshot.ActionHint;
            bool showCast = !inTargetMode && snapshot.IsCastable;
            if (_backButton != null)
            {
                var backLabel = _backButton.GetComponentInChildren<TMP_Text>(true);
                if (backLabel != null) backLabel.text = UiText.Get(UiTextIds.UI_BATTLE_0111);
                _backButton.gameObject.SetActive(inTargetMode);
                // 选目标态仅显示「返回列表」时右对齐到底栏右缘，留出更宽敞的底部操作指引区
                float backX = inTargetMode ? (_castRect.xMax - _backRect.width) : _backRect.x;
                var br = (RectTransform)_backButton.transform;
                br.anchoredPosition = new Vector2(backX, -_backRect.y);
                br.sizeDelta = new Vector2(_backRect.width, _backRect.height);
            }
            if (_castButton != null)
            {
                var castLabel = _castButton.GetComponentInChildren<TMP_Text>(true);
                if (castLabel != null) castLabel.text = UiText.Get(UiTextIds.UI_BATTLE_0308);
                _castButton.gameObject.SetActive(showCast);
                _castButton.interactable = showCast;
            }
            if (_hintText != null)
            {
                float rightBound = inTargetMode ? (_castRect.xMax - _backRect.width - 14f)
                    : showCast ? (_castRect.x - 14f)
                    : _castRect.xMax;
                float hintW = Mathf.Max(_hintRect.width, rightBound - _hintRect.x);
                _hintText.rectTransform.anchoredPosition = new Vector2(_hintRect.x, -_hintRect.y);
                _hintText.rectTransform.sizeDelta = new Vector2(hintW, _hintRect.height);
            }

            ApplyPlacement();
            _root.gameObject.SetActive(true);
            _root.SetAsLastSibling();
        }

        public void Hide()
        {
            _currentSkillId = 0u;
            if (_root != null && _root.gameObject.activeSelf)
                _root.gameObject.SetActive(false);
        }

        public void ApplyOrientation(bool portrait, float safeTopOffset, float safeBottomLift)
        {
            _portraitMode = portrait;
            _safeTopOffset = safeTopOffset;
            _safeBottomLift = safeBottomLift;
            ApplyPlacement();
        }

        public Rect CurrentTargetRect()
        {
            if (_portraitMode)
            {
                if (!_inTargetMode)
                {
                    var dock = BattlePortraitProfile.SkillDetailPanelDockRect;
                    float dockY = Mathf.Min(dock.y + _safeTopOffset, BattlePortraitProfile.SkillPanelRect.y - 12f - dock.height);
                    return new Rect(dock.x, dockY, dock.width, dock.height);
                }
                if (_targetSide == BattleSkillDetailTargetSide.Enemy)
                {
                    var enemyRect = BattlePortraitProfile.SkillDetailEnemyTargetRect;
                    // 永远停靠在竖屏敌方全部 10 槽+宠物位（yMax≤705）下方，并随底部安全区上移避让确认条。
                    float enemyY = Mathf.Max(720f, enemyRect.y - _safeBottomLift);
                    return new Rect(enemyRect.x, enemyY, enemyRect.width, enemyRect.height);
                }
                var allyRect = BattlePortraitProfile.SkillDetailAllyTargetRect;
                // 永远停靠在竖屏我方全部 10 槽+宠物位（yMin≥744）上方。
                float allyY = Mathf.Min(allyRect.y + _safeTopOffset, 736f - allyRect.height);
                return new Rect(allyRect.x, allyY, allyRect.width, allyRect.height);
            }
            if (!_inTargetMode) return LandscapePanelDockRect;
            return _targetSide == BattleSkillDetailTargetSide.Ally
                ? LandscapeAllyTargetRect
                : LandscapeEnemyTargetRect;
        }

        private void ApplyPlacement()
        {
            if (_root == null) return;
            var rect = CurrentTargetRect();
            _root.anchoredPosition = new Vector2(rect.x, -rect.y);
            _root.sizeDelta = new Vector2(rect.width, rect.height);
        }

        private void ApplyStatusStyle(BattleSkillDetailStatusSeverity severity)
        {
            bool ready = severity == BattleSkillDetailStatusSeverity.Ready;
            var sprite = ready ? _statusReadySprite : _statusBlockedSprite;
            if (_statusPill != null)
            {
                if (sprite != null)
                {
                    _statusPill.sprite = sprite;
                    _statusPill.type = sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                    _statusPill.preserveAspect = false;
                    _statusPill.color = Color.white;
                }
                else
                {
                    _statusPill.color = severity switch
                    {
                        BattleSkillDetailStatusSeverity.Ready => new Color(0.18f, 0.49f, 0.35f, 0.94f),
                        BattleSkillDetailStatusSeverity.Cooldown => new Color(0.95f, 0.87f, 0.72f, 0.96f),
                        BattleSkillDetailStatusSeverity.Blocked => new Color(0.96f, 0.84f, 0.81f, 0.96f),
                        _ => new Color(0.89f, 0.86f, 0.79f, 0.95f),
                    };
                }
            }
            if (_statusText != null)
            {
                _statusText.color = severity switch
                {
                    BattleSkillDetailStatusSeverity.Ready => QdaoUguiTheme.GuildTabCream,
                    BattleSkillDetailStatusSeverity.Cooldown => QdaoUguiTheme.Html("#8E5B16"),
                    BattleSkillDetailStatusSeverity.Blocked => SeasonEconomyUiArt.BattleArenaVermilion,
                    _ => QdaoUguiTheme.GuildRichInk,
                };
                QdaoUguiTheme.ApplyTypography(_statusText, ready ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            }
        }

        private static Rect RectOf(string key, Rect fallback) =>
            QdaoMaster1to1.TryGetLayoutRect(ArtRoot, key, out var rect) ? rect : fallback;

        private static Image CreatePill(UnityEngine.Transform parent, string name, Rect rect, Sprite sprite, Color fallbackColor)
        {
            var img = QdaoUguiFactory.CreateImage(name, parent, rect.x, rect.y, rect.width, rect.height, sprite, raycastTarget: false);
            if (sprite != null)
            {
                img.type = sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                img.preserveAspect = false;
                img.color = Color.white;
            }
            else
            {
                img.color = fallbackColor;
            }
            return img;
        }

        private static void BuildScrollbar(UnityEngine.Transform parent, ScrollRect scroll, Rect rect)
        {
            var trackSprite = QdaoMaster1to1.LoadOptionalSprite(ArtRoot, "scroll_track");
            var thumbSprite = QdaoMaster1to1.LoadOptionalSprite(ArtRoot, "scroll_thumb");
            var track = QdaoUguiFactory.CreateImage("SkillDetailScrollbar", parent,
                rect.x, rect.y, rect.width, rect.height, trackSprite, raycastTarget: true);
            if (trackSprite != null)
            {
                track.type = trackSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                track.color = Color.white;
            }
            else
            {
                track.color = new Color(0.49f, 0.39f, 0.22f, 0.16f);
            }

            var handle = QdaoUguiFactory.CreateImage("Handle", track.transform,
                0f, 0f, rect.width, rect.height, thumbSprite, raycastTarget: true);
            handle.rectTransform.anchorMin = Vector2.zero;
            handle.rectTransform.anchorMax = Vector2.one;
            handle.rectTransform.offsetMin = Vector2.zero;
            handle.rectTransform.offsetMax = Vector2.zero;
            if (thumbSprite != null)
            {
                handle.type = thumbSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                handle.color = Color.white;
            }
            else
            {
                handle.color = new Color(0.24f, 0.52f, 0.40f, 0.85f);
            }

            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle.rectTransform;
            bar.targetGraphic = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }
    }
}
