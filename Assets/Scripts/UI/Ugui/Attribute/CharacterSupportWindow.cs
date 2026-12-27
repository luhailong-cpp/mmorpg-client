using System;
using MmorpgClient.UI.Ugui.Skills;
using MmorpgClient.UI.Ugui.TeamStyle;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Attribute
{
    using Transform = UnityEngine.Transform;
    using Vector2 = UnityEngine.Vector2;
    /// <summary>04/05/06动态人物页。独立控件按已交付render坐标重建,窗外不加场景或遮罩。</summary>
    public sealed class CharacterSupportWindow
    {
        private static readonly Color Ink = QdaoTeamWindowShell.Ink, Green = QdaoUguiTheme.Html("#1E5640"),
            Muted = QdaoTeamWindowShell.MutedInk, Cream = QdaoTeamWindowShell.Ivory;
        private readonly AttributeUiRoot _owner;
        private readonly RectTransform _root, _overview, _effects, _details, _popup, _sourceRows, _renamePopup;
        private readonly TMP_Text _title, _overviewName, _overviewLevel, _overviewExpText, _detailName, _detailLevel, _skillName, _skillCategory;
        private readonly TMP_Text[] _values = new TMP_Text[6], _detailValues = new TMP_Text[4], _detailLabels = new TMP_Text[4];
        private readonly TMP_Text _healing, _shield, _rules, _rulesSecond, _status, _sourceTitle, _sourceTotal, _renameStatus;
        private readonly Image _overviewPortrait, _detailPortrait, _overviewPortraitRing, _detailPortraitRing, _skillIcon, _overviewExpFill;
        private readonly Button _healChoice, _shieldChoice;
        private readonly Button _allocation, _allocationTab, _renameButton, _renameConfirmButton;
        private readonly TMP_InputField _renameInput;
        private AttributePanelInfo _panel;
        private SkillBookViewState _lastBook;
        private BagInfo _lastEquipment;
        private SupportEffectSummary _lastSupport;
        private string _identity, _appearance, _equippedFrameKey, _equippedTitleKey;
        private uint _skillId;
        private bool _sourceOpen, _sourceShield, _renameOpen;
        private bool _battleReadOnly;
        public RectTransform Root => _root;
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;

        public CharacterSupportWindow(AttributeUiRoot owner, Transform parent)
        {
            _owner = owner;
            _root = Rect("CharacterSupportWindow", parent, 0, 0, 2560, 1080);
            var mainWinFrame = Picture("WindowFrame", _root, 133, 94, 2294, 921, "window_frame", true, true);
            Attribute.CharacterAttributeVisuals.DecorateTeamWindow(mainWinFrame.rectTransform, 1f);
            _root.gameObject.AddComponent<MmorpgClient.World.Tianyong.GameplayInputBlocker>();
            Picture("TitlePlate", _root, 912.5f, 14f, 735f, 136f, "title_plate");
            var taiji = Picture("Taiji", _root, 1252, 23, 56, 56, "round_badge_taiji");
            taiji.gameObject.SetActive(false);
            _title = Label("Title", _root, 1038, 60, 484, 58, UiText.Get(UiTextIds.UI_ATTRIBUTE_0053), 44, QdaoTeamWindowShell.Ivory, TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypography(_title, QdaoUiTypographyRole.Title);
            var trTassel = QdaoTeamWindowShell.LoadCommon("win_close_tassel");
            if (trTassel != null)
                QdaoUguiFactory.CreateImage("CloseTassel", _root, 2407f, 129f, 62f, 142f, trTassel, false).preserveAspect = true;
            Action("Close", _root, 2351, 33, 108, 112, "", "close-jade", Hide, false);

            _overview = Rect("OverviewPage", _root, 0, 0, 2560, 1080);
            Picture("BaseCard", _overview, 179, 182, 799, 695, "application_card", true);
            Plate(_overview, UiText.Get(UiTextIds.UI_ATTRIBUTE_0093), 168, 160);
            _overviewPortrait = Portrait(_overview, 218, 217, 133, out _overviewPortraitRing);
            _overviewName = Label("RoleName", _overview, 380, 238, 390, 52, "—", 40, Ink);
            _renameButton = Action("RenameRole", _overview, 782, 236, 152, 54, UiText.Get(UiTextIds.UI_ATTRIBUTE_0094), "button_secondary", OpenRenamePopup);
            _overviewLevel = Label("RoleLevel", _overview, 382, 294, 500, 34, UiText.Get(UiTextIds.UI_ATTRIBUTE_0052), 25, Muted);
            var expTrack = Rect("RoleExpTrack", _overview, 382, 332, 460, 8).gameObject.AddComponent<Image>();
            expTrack.color = new Color(0.76f, 0.78f, 0.70f, 0.90f); expTrack.raycastTarget = false;
            _overviewExpFill = Rect("RoleExpFill", _overview, 382, 332, 0, 8).gameObject.AddComponent<Image>();
            _overviewExpFill.color = Green; _overviewExpFill.raycastTarget = false; _overviewExpFill.enabled = false;
            _overviewExpText = Label("RoleExpText", _overview, 382, 342, 550, 26, UiText.Get(UiTextIds.UI_ATTRIBUTE_0095), 20, Muted);
            string[] names = { UiText.Get(UiTextIds.UI_ATTRIBUTE_0096), UiText.Get(UiTextIds.UI_ATTRIBUTE_0097), UiText.Get(UiTextIds.UI_ATTRIBUTE_0098), UiText.Get(UiTextIds.UI_ATTRIBUTE_0099), UiText.Get(UiTextIds.UI_ATTRIBUTE_0100), UiText.Get(UiTextIds.UI_ATTRIBUTE_0101) };
            for (int i = 0; i < names.Length; ++i)
            {
                float x = 215 + i % 2 * 364, y = 371 + i / 2 * 122;
                Picture("AttributeRow" + i, _overview, x, y, 339, 101, "mail_row_normal", true);
                Label("AttributeName" + i, _overview, x + 24, y + 12, 291, 36, names[i], 28, Ink);
                _values[i] = Label("AttributeValue" + i, _overview, x + 24, y + 51, 291, 36, "—", 27, Green);
            }
            _allocation = Action("Allocation", _overview, 215, 779, 218, 57, UiText.Get(UiTextIds.UI_ATTRIBUTE_0102), "button_secondary", OpenAllocation);
            Action("SwitchAppearance", _overview, 455, 779, 218, 57, UiText.Get(UiTextIds.UI_ATTRIBUTE_0103), "button_secondary", OpenAppearancePanel);
            _effects = Rect("SupportEffects", _overview, 0, 0, 2560, 1080);
            Picture("EffectsCard", _effects, 1008, 182, 1369, 695, "application_card", true);
            Plate(_effects, UiText.Get(UiTextIds.UI_ATTRIBUTE_0104), 997, 160);
            _healing = EffectRow(false, 235);
            _shield = EffectRow(true, 386);
            Label("HealingExplanation", _effects, 1067, 568, 1240, 34, UiText.Get(UiTextIds.UI_ATTRIBUTE_0105), 25, Muted);
            Label("ShieldExplanation", _effects, 1067, 615, 1240, 34, UiText.Get(UiTextIds.UI_ATTRIBUTE_0106), 25, Muted);
            Label("SourceExplanation", _effects, 1067, 662, 1240, 62, UiText.Get(UiTextIds.UI_ATTRIBUTE_0107), 25, Muted);

            _details = Rect("SupportSkillDetails", _root, 0, 0, 2560, 1080);
            Picture("SkillListCard", _details, 172, 178, 535, 706, "application_card", true);
            Plate(_details, UiText.Get(UiTextIds.UI_ATTRIBUTE_0108), 163, 154);
            Picture("SkillDetailCard", _details, 732, 178, 1526, 706, "application_card", true);
            Plate(_details, UiText.Get(UiTextIds.UI_ATTRIBUTE_0109), 723, 154);
            Picture("IdentityCard", _details, 188, 215, 503, 146, "mail_row_normal", true);
            _detailPortrait = Portrait(_details, 202, 223, 130, out _detailPortraitRing);
            _detailName = Label("DetailRoleName", _details, 356, 237, 310, 44, "—", 34, Green);
            _detailLevel = Label("DetailRoleLevel", _details, 356, 292, 310, 34, UiText.Get(UiTextIds.UI_ATTRIBUTE_0052), 24, Muted);
            Label("SkillListTitle", _details, 211, 392, 420, 40, UiText.Get(UiTextIds.UI_ATTRIBUTE_0109), 30, Green);
            _healChoice = SkillChoice(false, 443);
            _shieldChoice = SkillChoice(true, 586);
            Action("AttributeTab", _details, 2277, 204, 112, 94, UiText.Get(UiTextIds.UI_ATTRIBUTE_0031), "mail_tab_normal", ShowOverview);
            _allocationTab = Action("AllocationTab", _details, 2277, 320, 112, 94, UiText.Get(UiTextIds.UI_ATTRIBUTE_0110), "mail_tab_normal", OpenAllocation);
            Action("SkillBookTab", _details, 2277, 436, 112, 94, UiText.Get(UiTextIds.GAME_SKILLS_0088), "mail_tab_selected", () => { Hide(); SkillUiRoot.Open(); });
            _skillIcon = Picture("SkillIcon", _details, 785, 220, 144, 144, null);
            _skillName = Label("SkillName", _details, 962, 220, 960, 56, "—", 43, Green);
            _skillCategory = Label("SkillCategory", _details, 965, 281, 960, 38, "—", 27, Muted);
            Action("EffectSources", _details, 1972, 237, 214, 60, UiText.Get(UiTextIds.UI_ATTRIBUTE_0111), "button_secondary", () => ShowSource(_skillId == CharacterSupportModel.ShieldSkillId));
            for (int i = 0; i < 4; ++i)
            {
                float y = 395 + i * 75;
                Picture("SkillDetailRow" + i, _details, 783, y, 1406, 63, "mail_row_normal", true, false, .85f);
                _detailLabels[i] = Label("SkillDetailLabel" + i, _details, 810, y + 16, 450, 35, "—", 25, Muted);
                _detailValues[i] = Label("SkillDetailValue" + i, _details, 1285, y + 15, 875, 38, "—", 27, Ink);
            }
            Plate(_details, UiText.Get(UiTextIds.UI_ATTRIBUTE_0112), 775, 718);
            _rules = Label("PrimaryRule", _details, 806, 784, 1400, 42, "", 28, Green);
            _rulesSecond = Label("SecondaryRule", _details, 806, 830, 1400, 38, "", 25, Ink);
            _status = Label("Status", _root, 805, 925, 1500, 52, "", 25, Muted);

            _popup = Rect("EffectSourcePopup", _root, 0, 0, 2560, 1080);
            Picture("SourceFrame", _popup, 1020, 209, 1315, 635, "window_frame", true, true, .66f);
            Picture("SourceTitlePlate", _popup, 1447, 170, 468, 79, "title_plate");
            Label("SourceHeading", _popup, 1447, 189, 468, 43, UiText.Get(UiTextIds.UI_ATTRIBUTE_0111), 32, QdaoUguiTheme.GuildTitleCream, TextAlignmentOptions.Top);
            Action("CloseSources", _popup, 2260, 230, 45, 53, "", "close-jade", CloseSource, false);
            _sourceTitle = Label("SourceEffectName", _popup, 1093, 284, 1000, 48, "", 36, Ink);
            Label("ContributionLabel", _popup, 2030, 296, 199, 32, UiText.Get(UiTextIds.UI_ATTRIBUTE_0113), 23, Muted, TextAlignmentOptions.TopRight);
            var viewport = Rect("SourceViewport", _popup, 1093, 344, 1153, 300);
            var hit = viewport.gameObject.AddComponent<Image>(); hit.color = new Color(1, 1, 1, 0.001f);
            viewport.gameObject.AddComponent<RectMask2D>();
            _sourceRows = Rect("SourceRows", viewport, 0, 0, 1153, 300);
            var scroll = viewport.gameObject.AddComponent<ScrollRect>(); scroll.viewport = viewport; scroll.content = _sourceRows;
            scroll.horizontal = false; scroll.vertical = true; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 45;
            Picture("TotalBackground", _popup, 1093, 658, 1153, 61, "mail_tab_selected", true);
            Label("TotalLabel", _popup, 1121, 670, 700, 40, UiText.Get(UiTextIds.UI_ATTRIBUTE_0114), 29, Cream);
            _sourceTotal = Label("SourceTotal", _popup, 1900, 670, 322, 40, "—", 29, Cream, TextAlignmentOptions.TopRight);
            Label("SourceNote", _popup, 1121, 744, 1090, 65, UiText.Get(UiTextIds.UI_ATTRIBUTE_0115), 21, Muted);

            _renamePopup = Rect("RoleRenamePopup", _root, 0, 0, 2560, 1080);
            var renameScrim = _renamePopup.gameObject.AddComponent<Image>();
            renameScrim.color = new Color(0.02f, 0.04f, 0.03f, 0.56f);
            Picture("RenameFrame", _renamePopup, 830, 310, 900, 440, "window_frame", true, true, .66f);
            Picture("RenameTitlePlate", _renamePopup, 1046, 271, 468, 79, "title_plate");
            Label("RenameHeading", _renamePopup, 1046, 290, 468, 43, UiText.Get(UiTextIds.UI_ATTRIBUTE_0116), 32, QdaoUguiTheme.GuildTitleCream, TextAlignmentOptions.Top);
            Action("CloseRename", _renamePopup, 1656, 331, 45, 53, "", "close-jade", HideRenamePopup, false);
            Label("RenameRuleHint", _renamePopup, 900, 376, 760, 62,
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0117), 23, Muted);
            _renameInput = QdaoUguiFactory.CreateInputField("RoleRenameInput", _renamePopup, 900, 456, 760, 74,
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0118), 32, CharacterPetArt.Get("mail_row_normal"));
            var renameBg = _renameInput.GetComponent<Image>();
            if (renameBg != null) { renameBg.type = Image.Type.Sliced; renameBg.pixelsPerUnitMultiplier = 1.15f; }
            _renameInput.textComponent.fontSize = 30f;
            _renameStatus = Label("RenameStatus", _renamePopup, 900, 548, 760, 54, string.Empty, 23, Green);
            _renameConfirmButton = Action("ConfirmRoleRename", _renamePopup, 950, 624, 300, 62, UiText.Get(UiTextIds.UI_ATTRIBUTE_0119), "button_primary", SubmitRoleRename);
            Action("CancelRoleRename", _renamePopup, 1310, 624, 300, 62, UiText.Get(UiTextIds.UI_ATTRIBUTE_0120), "button_secondary", HideRenamePopup);
            Hide();
        }

        public void ShowOverview() { _skillId = 0; _sourceOpen = false; _renameOpen = false; Open(); }
        public void ShowSkill(uint id)
        {
            if (id != CharacterSupportModel.HealingSkillId && id != CharacterSupportModel.ShieldSkillId) return;
            _skillId = id; _sourceOpen = false; _renameOpen = false; Open();
            var source = _owner?.SkillSource;
            if (source != null && !(source.State?.IsBusy ?? false)) source.Refresh(SkillBookContext.Character());
        }
        public void ShowSource(bool shield)
        {
            _sourceShield = shield; _sourceOpen = true; _renameOpen = false; Open();
            _owner?.FeatureSource?.RequestEquipment();
        }
        private void Open()
        {
            _owner?.HideLegacyPanel();
            CityPanelRegistry.HideOthers(_owner);
            _root.gameObject.SetActive(true);
            RefreshView();
        }
        private void OpenAllocation() { if (_owner?.BattleReadOnly == true) return; Hide(); _owner?.OpenPanel(true); }
        private void OpenAppearancePanel() { Hide(); MmorpgClient.UI.Ugui.Gameplay.AppearanceUiRoot.Instance?.ShowPanel(); }
        public void Hide() { _sourceOpen = false; _renameOpen = false; _root.gameObject.SetActive(false); }
        public void Back() { if (_renameOpen) HideRenamePopup(); else if (_sourceOpen) CloseSource(); else Hide(); }
        private void CloseSource() { _sourceOpen = false; RefreshView(); }
        public void ResetSession() { _panel = null; _lastBook = null; _lastEquipment = null; _lastSupport = null; _identity = _appearance = _equippedFrameKey = _equippedTitleKey = null; _renameOpen = false; Hide(); }
        private void OpenRenamePopup()
        {
            if (_battleReadOnly || string.IsNullOrEmpty(_identity)) return;
            _renameOpen = true;
            _renameInput.SetTextWithoutNotify(_identity);
            _renameStatus.color = Muted;
            _renameStatus.text = string.Empty;
            _renameConfirmButton.interactable = true;
            RefreshView();
            _renameInput.ActivateInputField();
        }
        private void HideRenamePopup()
        {
            _renameOpen = false;
            RefreshView();
        }
        private void SubmitRoleRename()
        {
            if (_owner == null) return;
            _renameConfirmButton.interactable = false;
            bool sent = _owner.TryRequestRoleRename(_renameInput.text, (ok, msg) =>
            {
                _renameStatus.color = ok ? Green : Muted;
                _renameStatus.text = msg ?? string.Empty;
                if (!ok) _renameConfirmButton.interactable = true;
            });
            if (!sent) _renameConfirmButton.interactable = true;
        }
        public void HandleRoleRenameOutcome(bool succeeded, string message)
        {
            if (_renameConfirmButton != null) _renameConfirmButton.interactable = !_battleReadOnly;
            if (_renameStatus != null)
            {
                _renameStatus.color = succeeded ? Green : Muted;
                _renameStatus.text = message ?? string.Empty;
            }
            if (succeeded)
            {
                _renameOpen = false;
                RefreshView();
            }
            SetStatus(message);
        }
        public void ApplyPanel(AttributePanelInfo panel) { _panel = panel; if (IsVisible) RefreshView(); }
        public void SetStatus(string message) { _status.text = message ?? string.Empty; }
        public void RefreshState()
        {
            if (!IsVisible) return;
            string identity = _owner?.RoleName, appearance = _owner?.RoleAppearanceId;
            var tpState = MmorpgClient.UI.AppBootstrap.Instance?.GameClient?.TravelPass?.State;
            string frameKey = tpState?.EquippedFrameKey ?? string.Empty;
            string titleKey = tpState?.EquippedTitleKey ?? string.Empty;
            var book = _owner?.SkillSource?.State;
            var equipment = _owner?.FeatureSource?.Equipment;
            var support = _owner?.BattleReadOnly == true ? _owner.BattleSupportEffects : _panel?.SupportEffects;
            if (!ReferenceEquals(_lastSupport, support) || _battleReadOnly != (_owner?.BattleReadOnly == true) || _identity != identity || _appearance != appearance || _equippedFrameKey != frameKey || _equippedTitleKey != titleKey || !ReferenceEquals(_lastBook, book) || !ReferenceEquals(_lastEquipment, equipment))
                RefreshView();
        }
        private void RefreshView()
        {
            _battleReadOnly = _owner?.BattleReadOnly == true;
            _lastSupport = _battleReadOnly ? _owner?.BattleSupportEffects : _panel?.SupportEffects;
            _allocation.interactable = _allocationTab.interactable = !_battleReadOnly;
            _lastBook = _owner?.SkillSource?.State;
            var features = _owner?.FeatureSource;
            _lastEquipment = features != null && features.SnapshotPlayerId == _owner?.Client?.MyPlayerId ? features.Equipment : null;
            _identity = _owner?.RoleName; _appearance = _owner?.RoleAppearanceId;
            var tpState = MmorpgClient.UI.AppBootstrap.Instance?.GameClient?.TravelPass?.State;
            _equippedFrameKey = tpState?.EquippedFrameKey ?? string.Empty;
            _equippedTitleKey = tpState?.EquippedTitleKey ?? string.Empty;
            _overviewName.text = _detailName.text = string.IsNullOrWhiteSpace(_identity) ? "—" : _identity;
            string levelLine = _panel == null ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0052) : UiText.Format(UiTextIds.UI_ATTRIBUTE_0051, CharacterSupportModel.Number(_panel.Level));
            if (!string.IsNullOrWhiteSpace(_equippedTitleKey))
                levelLine += " · " + UiText.Format(UiTextIds.COMMON_QUOTED_FMT, MmorpgClient.Game.TravelPass.TravelPassModels.ResolveCosmeticName(tpState, _equippedTitleKey));
            _overviewLevel.text = _detailLevel.text = levelLine;
            var expSnap = MmorpgClient.Game.CoreLoop.PlayerProgressionModels.BuildExpSnapshot(_panel);
            _overviewExpText.text = expSnap == null ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0095) : expSnap.ExpProgressText;
            float expFillW = expSnap == null ? 0f : 460f * Mathf.Clamp01((float)expSnap.ProgressRatio);
            _overviewExpFill.rectTransform.sizeDelta = new Vector2(expFillW, 8f);
            _overviewExpFill.enabled = expFillW > 0f;
            var portrait = string.IsNullOrEmpty(_appearance)
                ? null
                : (MmorpgClient.World.QdaoCharacterCatalog.LoadIcon(_appearance) ?? MmorpgClient.World.QdaoCharacterCatalog.LoadPortrait(_appearance));
            _overviewPortrait.sprite = _detailPortrait.sprite = portrait;
            _overviewPortrait.enabled = _detailPortrait.enabled = portrait != null;
            Sprite frameSprite = (!string.IsNullOrWhiteSpace(_equippedFrameKey)
                ? Resources.Load<Sprite>(MmorpgClient.UI.Ugui.TravelPass.TravelPassWindow.SkinRoot + _equippedFrameKey) : null)
                ?? CharacterPetArt.Get("portrait_frame");
            _overviewPortraitRing.sprite = _detailPortraitRing.sprite = frameSprite;
            _overviewPortraitRing.enabled = _detailPortraitRing.enabled = frameSprite != null;
            var values = CharacterSupportModel.Attributes(_panel);
            for (int i = 0; i < values.Length; ++i) _values[i].text = values[i];
            _healing.text = CharacterSupportModel.TotalBonus(_panel, false, _lastSupport, _battleReadOnly);
            _shield.text = CharacterSupportModel.TotalBonus(_panel, true, _lastSupport, _battleReadOnly);
            bool detail = _skillId != 0 && !_sourceOpen;
            _title.text = detail ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0108) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0053);
            _overview.gameObject.SetActive(!detail); _effects.gameObject.SetActive(!_sourceOpen);
            _details.gameObject.SetActive(detail); _popup.gameObject.SetActive(_sourceOpen);
            _renamePopup.gameObject.SetActive(_renameOpen);
            _renameButton.interactable = !_battleReadOnly && !string.IsNullOrEmpty(_identity);
            if (_battleReadOnly && _renameOpen) { _renameOpen = false; _renamePopup.gameObject.SetActive(false); }
            if (detail) RefreshSkill();
            if (_sourceOpen) RefreshSources();
            _status.text = _battleReadOnly ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0121) : _panel == null ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0122) : detail ?
                (CharacterSupportModel.FindSkill(_lastBook, _skillId) == null ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0123) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0124)) : string.Empty;
        }
        private void RefreshSkill()
        {
            bool shield = _skillId == CharacterSupportModel.ShieldSkillId;
            var entry = CharacterSupportModel.FindSkill(_lastBook, _skillId);
            _skillName.text = entry?.Definition?.name ?? (shield ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0125) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0126));
            _skillCategory.text = shield ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0127) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0128);
            _skillIcon.sprite = CharacterPetArt.Skill(_skillId, 256); _skillIcon.enabled = _skillIcon.sprite != null;
            var labels = shield ? new[] { UiText.Get(UiTextIds.UI_ATTRIBUTE_0129), UiText.Get(UiTextIds.UI_ATTRIBUTE_0130), UiText.Get(UiTextIds.UI_ATTRIBUTE_0131), UiText.Get(UiTextIds.UI_ATTRIBUTE_0132) } :
                new[] { UiText.Get(UiTextIds.UI_ATTRIBUTE_0129), UiText.Get(UiTextIds.UI_ATTRIBUTE_0130), UiText.Get(UiTextIds.UI_ATTRIBUTE_0133), UiText.Get(UiTextIds.UI_ATTRIBUTE_0134) };
            var values = CharacterSupportModel.SkillValues(_lastBook, _skillId, _lastSupport, _battleReadOnly);
            for (int i = 0; i < 4; ++i) { _detailLabels[i].text = labels[i]; _detailValues[i].text = values[i]; }
            SelectChoice(_healChoice, !shield); SelectChoice(_shieldChoice, shield);
            _rules.text = shield ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0135) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0136);
            _rulesSecond.text = shield ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0137) :
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0138);
        }
        private void RefreshSources()
        {
            _sourceTitle.text = _sourceShield ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0139) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0140);
            _sourceTotal.text = CharacterSupportModel.TotalBonus(_panel, _sourceShield, _lastSupport, _battleReadOnly);
            for (int i = _sourceRows.childCount - 1; i >= 0; --i)
            { var child = _sourceRows.GetChild(i); child.gameObject.SetActive(false); UnityEngine.Object.Destroy(child.gameObject); }
            var sources = CharacterSupportModel.Sources(_panel, _lastEquipment, _sourceShield, _lastSupport, _battleReadOnly);
            float y = 0;
            for (int i = 0; i < sources.Count; ++i)
            {
                bool detailed = !string.IsNullOrEmpty(sources[i].Detail);
                float height = detailed ? 91 : 58;
                Picture("SourceRow" + i, _sourceRows, 0, y, 1153, height - 3, "mail_row_normal", true);
                Label("SourceName" + i, _sourceRows, 28, y + 12, 870, 34, sources[i].Name, 25, Ink);
                Label("SourceValue" + i, _sourceRows, 920, y + 11, 209, 34, sources[i].Value, 25, Green, TextAlignmentOptions.TopRight);
                if (detailed) Label("SourceReason" + i, _sourceRows, 28, y + 48, 1095, 34, sources[i].Detail, 21, Muted);
                y += height;
            }
            _sourceRows.sizeDelta = new Vector2(1153, Mathf.Max(300, y));
        }
        private TMP_Text EffectRow(bool shield, float y)
        {
            Action(shield ? "ShieldDetail" : "HealingDetail", _effects, 1036, y, 1315, 127, "", "mail_row_normal",
                () => ShowSkill(shield ? CharacterSupportModel.ShieldSkillId : CharacterSupportModel.HealingSkillId));
            Label(shield ? "ShieldLabel" : "HealingLabel", _effects, 1071, y + 44, 620, 44,
                shield ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0139) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0140), 34, Ink);
            var value = Label(shield ? "ShieldBonus" : "HealingBonus", _effects, 1690, y + 40, 260, 49, "—", 38, Green, TextAlignmentOptions.TopRight);
            Action(shield ? "ShieldSources" : "HealingSources", _effects, 2041, y + 34, 253, 58, UiText.Get(UiTextIds.UI_ATTRIBUTE_0141), "button_primary", () => ShowSource(shield));
            return value;
        }
        private Button SkillChoice(bool shield, float y)
        {
            uint id = shield ? CharacterSupportModel.ShieldSkillId : CharacterSupportModel.HealingSkillId;
            var button = Action(shield ? "ShieldSkill" : "HealSkill", _details, 188, y, 503, 124, "", "mail_row_normal", () => ShowSkill(id));
            var icon = Picture("Icon", button.transform, 19, 14, 96, 96, null); icon.sprite = CharacterPetArt.Skill(id, 128); icon.enabled = icon.sprite != null;
            Label("Name", button.transform, 138, 20, 340, 41, shield ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0125) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0126), 30, Green);
            Label("Category", button.transform, 138, 67, 340, 34, shield ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0127) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0128), 24, Muted);
            return button;
        }
        private static void SelectChoice(Button button, bool selected)
        {
            button.image.sprite = CharacterPetArt.Get(selected ? "pet_card_selected" : "mail_row_normal");
            foreach (var label in button.GetComponentsInChildren<TMP_Text>())
            {
                label.color = selected ? Cream : label.name == "Name" ? Green : Muted;
                QdaoUguiTheme.ApplyTypographyAuto(label);
            }
        }
        private static Image Portrait(Transform parent, float x, float y, float size, out Image ring)
        {
            var clip = Rect("PortraitClip", parent, x + 5, y + 5, size - 10, size - 10);
            clip.gameObject.AddComponent<CanvasRenderer>();
            clip.gameObject.AddComponent<CharacterSupportPortraitMask>();
            clip.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var portrait = Picture("Portrait", clip, 0, 0, size - 10, size - 10, null);
            portrait.preserveAspect = true;
            ring = Picture("PortraitRing", parent, x, y, size, size, "portrait_frame");
            ring.preserveAspect = true;
            return portrait;
        }
        private static void Plate(Transform parent, string text, float x, float y)
        {
            Picture(text + "Plate", parent, x, y, 320, 54, "section_plate", sliced: true);
            var h = Label(text + "Heading", parent, x + 46, y + 6, 228, 42, text, 26, Cream, TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypography(h, QdaoUiTypographyRole.Primary);
        }
        private static RectTransform Rect(string name, Transform parent, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform)); var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(w, h); return rect;
        }
        private static Image Picture(string name, Transform parent, float x, float y, float w, float h, string key, bool sliced = false, bool raycast = false, float borderScale = 1f)
        {
            var image = Rect(name, parent, x, y, w, h).gameObject.AddComponent<Image>();
            image.sprite = key == null ? null : CharacterPetArt.Get(key);
            bool hasBorder = image.sprite != null && image.sprite.border.sqrMagnitude > 0f;
            image.type = (sliced || hasBorder) ? Image.Type.Sliced : Image.Type.Simple;
            image.preserveAspect = image.type == Image.Type.Simple && key == "close-jade";
            image.pixelsPerUnitMultiplier = 1f;
            image.raycastTarget = raycast;
            image.enabled = image.sprite != null;
            return image;
        }
        private static TMP_Text Label(string name, Transform parent, float x, float y, float w, float h, string text, int size, Color color, TextAlignmentOptions alignment = TextAlignmentOptions.TopLeft)
        {
            var label = QdaoUguiFactory.CreateText(name, parent, x, y, w, h, text, size, color, alignment);
            label.richText = false; label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.Normal; label.overflowMode = TextOverflowModes.Truncate;
            label.enableAutoSizing = true; label.fontSizeMin = Mathf.Max(16f, size - 8f); label.fontSizeMax = size;
            QdaoUguiTheme.ApplyTypographyAuto(label);
            return label;
        }
        private static Button Action(string name, Transform parent, float x, float y, float w, float h, string caption, string key, UnityEngine.Events.UnityAction callback, bool sliced = true)
        {
            var image = Picture(name, parent, x, y, w, h, key, sliced, true);
            image.pixelsPerUnitMultiplier = 1f;
            var button = image.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            QdaoTeamWindowShell.ConfigureButtonFeedback(button);
            bool isPrimary = key == "button_primary" || key == "mail_tab_selected";
            button.onClick.AddListener(callback);
            if (!string.IsNullOrEmpty(caption))
            {
                var lbl = Label("Label", button.transform, 12, 0, Mathf.Max(16f, w - 24), h, caption, 26,
                    isPrimary ? Cream : Ink, TextAlignmentOptions.Center);
                QdaoUguiTheme.ApplyTypography(lbl, isPrimary ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            }
            return button;
        }
    }

    /// <summary>原生圆形头像裁剪,不把预览人物或背景烘焙进控件。</summary>
    internal sealed class CharacterSupportPortraitMask : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); var bounds = rectTransform.rect; var center = bounds.center;
            mesh.AddVert(center, Color.white, new Vector2(.5f, .5f));
            const int segments = 64;
            for (int i = 0; i <= segments; ++i)
            {
                float angle = i * Mathf.PI * 2 / segments;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                mesh.AddVert(center + Vector2.Scale(direction, bounds.size * .5f), Color.white, direction * .5f + Vector2.one * .5f);
                if (i > 0) mesh.AddTriangle(0, i, i + 1);
            }
        }
    }
}
