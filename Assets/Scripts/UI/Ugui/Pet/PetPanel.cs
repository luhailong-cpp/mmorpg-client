using System.Collections.Generic;
using MmorpgClient.Game.Pet;
using MmorpgClient.UI.Ugui.Attribute;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Pet
{
    /// <summary>
    /// 宝宝属性窗：原生头像列表、两列六属性、两列数字加点控件。
    /// 服务器保有全部数值和分配规则；本地只保存待确认增量。
    /// 美术使用已交付的无字边框与独立肖像，整屏效果图不参与运行时绘制。
    /// </summary>
    public sealed partial class PetPanel
    {
        private const float RowHeight = 74f;
        private const int MaxRows = 6;
        private readonly PetUiRoot _owner;
        private readonly RectTransform _root;
        private readonly List<UiTextButton> _petItems = new();
        private readonly List<ulong> _petItemIds = new();
        private readonly List<Image> _petPortraits = new();
        private readonly List<TMP_Text> _petLevels = new();
        private readonly List<TMP_Text> _petDescriptions = new();
        private readonly List<TMP_Text> _petStates = new();
        private RectTransform _rosterContent;
        private TMP_Text _carryText;
        private TMP_Text _emptyText;
        private UiTextButton _summonButton;
        private readonly TMP_Text[] _statValues = new TMP_Text[6];
        private TMP_Text _levelValue;
        private TMP_Text _growthValue;
        private TMP_Text _remainText;
        private UiTextButton _autoButton;
        private readonly UiPointRow[] _rows = new UiPointRow[MaxRows];
        private UiTextButton _resetButton;
        private UiTextButton _discardButton;
        private UiTextButton _confirmButton;
        private TMP_Text _statusText;
        private RectTransform _detailsRoot;
        private RectTransform _squadPresetsRoot;
        private RectTransform _squadPresetsList;
        private PetArchivePreview _archivePreview;
        private PetShopPanel _shop;
        private TMP_Text _detailText;
        private TMP_InputField _renameInput;
        private UiTextButton _renameConfirm;
        private readonly RectTransform _tooltip;
        private readonly TMP_Text _tooltipText;
        private PetListInfo _list;
        private ulong _selectedPetId;
        private bool _reopenDetailsAfterRefresh;
        private uint _requestedPetTableId;

        public bool IsVisible => _root != null && _root.gameObject.activeSelf;

        public PetPanel(PetUiRoot owner, UnityEngine.Transform parent)
        {
            _owner = owner;
            var window = CreatePaintedPanel("PetWindow", parent, FidelityPetGeometry.WindowX,
                FidelityPetGeometry.WindowY, FidelityPetGeometry.WindowW, FidelityPetGeometry.WindowH, "window_frame");
            window.raycastTarget = true;
            _root = window.rectTransform;
            Tweening.UiInteractiveFeedback.AttachPopupReveal(_root);

            CreatePaintedPanel("TitlePlate", _root, 630f, -70f, 780f, 131f, "title_plate");
            QdaoUguiFactory.CreateImage("Title", _root, 885f, -32f, 270f, 60f,
                LoadPainted("title_pet")).preserveAspect = true;
            var close = CreateAction("Close", _root,
                FidelityPetGeometry.WindowW - 34f, -14f, 82f, 82f, string.Empty, false);
            SkinPainted(close.Plate, "close_button");
            QdaoUguiFactory.CreateImage("CloseTassel", _root, FidelityPetGeometry.WindowW + 34f,
                28f, 28f, 70f, LoadPainted("close_tassel")).preserveAspect = true;
            close.Button.onClick.AddListener(Hide);

            BuildLeftColumn();
            BuildMidColumn();
            BuildRightColumn();
            BuildTabs();
            BuildDetails();
            BuildSquadPresetsModal();
            var archiveRoot = QdaoUguiFactory.CreateRect("PetArchiveGallery", _root, 40f, 46f, 1920f, 840f);
            _archivePreview = archiveRoot.gameObject.AddComponent<PetArchivePreview>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _archivePreview.Build(OnArchiveAcquireClicked, ArchiveAcquireBlockedReason, id => FindOwnedArchivePet(id) != null);
#else
            _archivePreview.Build();
#endif
            _shop = new PetShopPanel(_root, () => _owner.Client, () => SetStatus(string.Empty));

            _tooltip = QdaoUguiFactory.CreateRect("Tooltip", _root, 0f, 0f, 650f, 88f);
            var tooltipPlate = _tooltip.gameObject.AddComponent<Image>();
            tooltipPlate.color = PetUiStyle.TooltipPlate;
            tooltipPlate.raycastTarget = false;
            _tooltipText = BattleUiWidgets.CreateWrappedText("TooltipText", _tooltip,
                18f, 6f, 614f, 76f, string.Empty, 26f, PetUiStyle.TooltipText);
            _tooltip.gameObject.SetActive(false);
            Hide();
            RefreshActionButtons();
            ApplyFidelityLayout();
        }

        private void BuildLeftColumn()
        {
            _carryText = QdaoUguiFactory.CreateText("CarryCount", _root, FidelityPetGeometry.LeftX,
                66f, FidelityPetGeometry.LeftW, 48f, UiText.Get(UiTextIds.UI_PET_0174), 36f,
                PetUiStyle.FieldLabel, TextAlignmentOptions.Center);
            var viewport = QdaoUguiFactory.CreateRect("PetRosterViewport", _root,
                FidelityPetGeometry.LeftX, 124f, FidelityPetGeometry.LeftW, FidelityPetGeometry.RosterHeight);
            var hit = viewport.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0.001f);
            hit.raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            _rosterContent = QdaoUguiFactory.CreateRect("PetRosterContent", viewport,
                0f, 0f, FidelityPetGeometry.LeftW, FidelityPetGeometry.RosterHeight);
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = _rosterContent;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 70f;
            _emptyText = BattleUiWidgets.CreateWrappedText("EmptyRoster", _root,
                FidelityPetGeometry.LeftX + 30f, 344f, FidelityPetGeometry.LeftW - 60f, 160f,
                UiText.Get(UiTextIds.UI_PET_0175), 32f, PetUiStyle.HintText);
            _emptyText.alignment = TextAlignmentOptions.Center;

            var help = CreateAction("CultivationHelp", _root, FidelityPetGeometry.LeftX,
                806f, 168f, 76f, UiText.Get(UiTextIds.UI_PET_0176), false);
            help.Button.onClick.AddListener(ShowDetails);
            var squadBtn = CreateAction("PetSquadPresetsBtn", _root, FidelityPetGeometry.LeftX + 176f,
                806f, 168f, 76f, UiText.Get(UiTextIds.UI_PET_0177), false);
            var squadIcon = MmorpgClient.UI.Ugui.Gameplay.AppearanceUiArt.LoadPetSquadPresetIcon();
            if (squadIcon != null)
            {
                var ic = QdaoUguiFactory.CreateImage("SquadIcon", squadBtn.Rect, 12f, 18f, 40f, 40f, squadIcon);
                ic.preserveAspect = true;
                ic.raycastTarget = false;
            }
            squadBtn.Button.onClick.AddListener(ShowSquadPresets);
            _summonButton = CreateAction("Summon", _root, FidelityPetGeometry.LeftX + 352f,
                806f, 178f, 76f, UiText.Get(UiTextIds.UI_PET_0178), true);
            _summonButton.Button.onClick.AddListener(OnSummonClicked);

            QdaoUguiFactory.CreateImage("RosterDivider", _root, 626f, 102f,
                42f, 780f, LoadPainted("divider")).preserveAspect = true;
        }

        private void EnsurePetItems(int count)
        {
            while (_petItems.Count < count)
            {
                int index = _petItems.Count;
                var item = CreateAction($"PetItem{index}", _rosterContent, 0f,
                    index * (FidelityPetGeometry.PetItemHeight + FidelityPetGeometry.PetItemGap),
                    FidelityPetGeometry.LeftW, FidelityPetGeometry.PetItemHeight, string.Empty, false);
                SkinPainted(item.Plate, "pet_card_normal");
                item.Button.onClick.AddListener(() => OnPetItemClicked(index));
                CreatePaintedPanel("PortraitFrame", item.Rect,
                    22f, 15f, 146f, 138f, "portrait_frame");
                var portrait = QdaoUguiFactory.CreateImage("Portrait", item.Rect,
                    31f, 24f, 128f, 120f, QdaoRefreshArt.Load("round_badge_taiji"));
                portrait.preserveAspect = true;
                var level = QdaoUguiFactory.CreateText("Level", item.Rect,
                    30f, 19f, 88f, 38f, string.Empty, 29f, QdaoRefreshArt.Ivory);
                BattleUiWidgets.ApplyOutline(level, 0.2f, new Color32(50, 48, 35, 255));
                Place(item.Label.rectTransform, 190f, 25f, 290f, 50f);
                item.Label.alignment = TextAlignmentOptions.MidlineLeft;
                item.Label.fontSize = 38f;
                var desc = QdaoUguiFactory.CreateText("Description", item.Rect,
                    190f, 88f, 238f, 40f, string.Empty, 27f, PetUiStyle.HintText);
                var state = QdaoUguiFactory.CreateText("BattleState", item.Rect,
                    420f, 96f, 92f, 40f, string.Empty, 26f, PetUiStyle.HintText,
                    TextAlignmentOptions.Center);
                state.rectTransform.localEulerAngles = new UnityEngine.Vector3(0f, 0f, 8f);
                _petItems.Add(item);
                _petItemIds.Add(0);
                _petPortraits.Add(portrait);
                _petLevels.Add(level);
                _petDescriptions.Add(desc);
                _petStates.Add(state);
            }
        }

        private void BuildMidColumn()
        {
            string[] labels = { UiText.Get(UiTextIds.UI_ATTRIBUTE_0008), UiText.Get(UiTextIds.UI_ATTRIBUTE_0009), UiText.Get(UiTextIds.UI_ATTRIBUTE_0010), UiText.Get(UiTextIds.UI_ATTRIBUTE_0011), UiText.Get(UiTextIds.UI_ATTRIBUTE_0012), UiText.Get(UiTextIds.UI_ATTRIBUTE_0013) };
            int[] positions = { 0, 2, 1, 3, 4, 5 };
            for (int i = 0; i < labels.Length; i++)
            {
                int position = positions[i];
                float x = FidelityPetGeometry.MidX + position % 2 * 592f;
                float y = 108f + position / 2 * 82f;
                QdaoUguiFactory.CreateText($"Stat{i}Label", _root, x, y, 150f, 64f,
                    labels[i], 40f, PetUiStyle.FieldLabel);
                CreateValuePlate($"Stat{i}Plate", _root, x + 154f, y, 364f, 64f);
                _statValues[i] = QdaoUguiFactory.CreateText($"Stat{i}Value", _root,
                    x + 174f, y, 324f, 64f, "—", 36f, PetUiStyle.FieldValue);
                _statValues[i].enableAutoSizing = true;
                _statValues[i].fontSizeMin = 24f;
                _statValues[i].fontSizeMax = 36f;
            }
            _levelValue = QdaoUguiFactory.CreateText("PetLevel", _root,
                FidelityPetGeometry.MidX, 354f, 420f, 40f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0052), 27f, PetUiStyle.HintText);
            _growthValue = QdaoUguiFactory.CreateText("PetGrowth", _root,
                FidelityPetGeometry.MidX + 592f, 354f, 500f, 40f, UiText.Get(UiTextIds.UI_PET_0179), 27f, PetUiStyle.HintText);
        }

        private void BuildRightColumn()
        {
            var watermark = QdaoUguiFactory.CreateImage("TaijiWatermark", _root,
                1480f, 596f, 360f, 320f, QdaoRefreshArt.Load("round_badge_taiji"));
            watermark.preserveAspect = true;
            watermark.color = new Color(0.45f, 0.48f, 0.4f, 0.04f);
            CreatePaintedPanel("PointsHeading", _root, 1010f, 398f,
                570f, 64f, "section_header");
            QdaoUguiFactory.CreateText("PointsTitle", _root, 1030f, 398f,
                530f, 64f, UiText.Get(UiTextIds.UI_PET_0180), 38f, PetUiStyle.FieldLabel, TextAlignmentOptions.Center);

            for (int i = 0; i < MaxRows; i++)
            {
                _rows[i] = CreatePointStepper($"Row{i}", FidelityPetGeometry.MidX + i % 2 * 592f,
                    490f + i / 2 * 92f);
                _rows[i].Bind(OnRowChanged);
                AttachRowTooltip(_rows[i]);
                _rows[i].Rect.gameObject.SetActive(false);
            }
            _remainText = QdaoUguiFactory.CreateText("Remain", _root, FidelityPetGeometry.MidX,
                666f, 700f, 58f, UiText.Get(UiTextIds.UI_PET_0181), 36f, PetUiStyle.RemainText);
            _resetButton = CreateAction("Reset", _root, FidelityPetGeometry.MidX,
                730f, 316f, 72f, UiText.Get(UiTextIds.UI_PET_0182), false);
            _resetButton.Button.onClick.AddListener(OnResetClicked);
            _discardButton = CreateAction("Discard", _root, FidelityPetGeometry.MidX + 344f,
                730f, 316f, 72f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0018), false);
            _discardButton.Button.onClick.AddListener(OnDiscardClicked);
            _confirmButton = CreateAction("Confirm", _root, FidelityPetGeometry.MidX + 744f,
                730f, 378f, 72f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0019), true);
            _confirmButton.Button.onClick.AddListener(OnConfirmClicked);
            var resistance = CreateAction("Resistance", _root, FidelityPetGeometry.MidX,
                814f, 316f, 72f, UiText.Get(UiTextIds.UI_PET_0183), false);
            resistance.SetInteractable(false);
            var resistanceHover = resistance.Rect.gameObject.AddComponent<UiPointerHoverRelay>();
            resistanceHover.OnEnter = () => SetStatus(UiText.Get(UiTextIds.UI_PET_0184));
            _autoButton = CreateAction("Auto", _root, FidelityPetGeometry.MidX + 744f,
                814f, 378f, 72f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0017), true);
            _autoButton.Button.onClick.AddListener(OnAutoClicked);
            _statusText = BattleUiWidgets.CreateWrappedText("Status", _root,
                FidelityPetGeometry.MidX + 334f, 814f, 396f, 72f, string.Empty, 24f, PetUiStyle.HintText);
        }

        private UiPointRow CreatePointStepper(string name,float x,float y)
        {
            // Same UiPointRow pending/committed model and callbacks; expose the v10 slider presentation.
            return CharacterAttributeVisuals.PointRow(name,_root,x,y,1088,78.4f);
        }

        private static UiTextButton CreateStep(string name, UnityEngine.Transform parent, float x, string text)
        {
            var step = CreateAction(name, parent, x, 0f, 68f, 74f, text, false);
            step.Label.fontSize = 48f;
            step.Label.color = PetUiStyle.FieldValue;
            SkinPainted(step.Plate, "step_plate");
            return step;
        }

        private void BuildTabs()
        {
            string[] names = { UiText.Get(UiTextIds.UI_ATTRIBUTE_0031), UiText.Get(UiTextIds.UI_ATTRIBUTE_0110), UiText.Get(UiTextIds.GAME_SKILLS_0088), UiText.Get(UiTextIds.UI_PET_0185), UiText.Get(UiTextIds.UI_PET_0186), UiText.Get(UiTextIds.UI_BATTLE_0003) };
            for (int i = 0; i < names.Length; i++)
            {
                string label = names[i];
                bool selected = i == 1;
                // 页签随后由 ApplyFidelityLayout 收进「更多」菜单横排显示，所以直接用完整名字（英文名不能只取前两个字母）。
                var tab = CreateAction("Tab" + label, _root,
                    FidelityPetGeometry.WindowW - 6f, 124f + i * 158f, 106f, 150f,
                    label, selected);
                tab.Label.fontSize = 39f;
                SkinPainted(tab.Plate, selected ? "tab_vertical_selected" : "tab_vertical_normal");
                if (i == 0) tab.Button.onClick.AddListener(ShowDetails);
                else if (i == 1) tab.Button.onClick.AddListener(() =>
                {
                    _detailsRoot.gameObject.SetActive(false);
                    _squadPresetsRoot.gameObject.SetActive(false);
                    _archivePreview.gameObject.SetActive(false);
                    _shop?.Hide();
                });
                else if (i == 2) tab.Button.onClick.AddListener(OpenSkills);
                else if (i == 3) tab.Button.onClick.AddListener(OpenShop);
                else if (i == 4) tab.Button.onClick.AddListener(ShowArchive);
                else if (i == 5) tab.Button.onClick.AddListener(StartWildCapture);
                else
                {
                    tab.SetInteractable(false);
                    var hover = tab.Rect.gameObject.AddComponent<UiPointerHoverRelay>();
                    hover.OnEnter = () => SetStatus(UiText.Format(UiTextIds.UI_PET_0187, label));
                }
            }
        }

        private void OpenSkills()
        {
            var pet = FindPet(_selectedPetId);
            if (pet == null) { SetStatus(UiText.Get(UiTextIds.UI_PET_0188), true); return; }
            Skills.SkillUiRoot.OpenPet(pet.PetId, pet.DisplayName);
        }

        private void OpenShop()
        {
            if (PendingDelta() > 0) { SetStatus(UiText.Get(UiTextIds.UI_PET_0189), true); return; }
            _archivePreview.gameObject.SetActive(false);
            _detailsRoot.gameObject.SetActive(false);
            if (_squadPresetsRoot != null) _squadPresetsRoot.gameObject.SetActive(false);
            _shop.Show();
        }

        private void ShowArchive()
        {
            if (_archivePreview == null) return;
            _detailsRoot.gameObject.SetActive(false);
            if (_squadPresetsRoot != null) _squadPresetsRoot.gameObject.SetActive(false);
            _shop?.Hide();
            _archivePreview.gameObject.SetActive(true);
            _archivePreview.transform.SetAsLastSibling();
        }

        private void StartWildCapture()
        {
            if (PendingDelta() > 0) { SetStatus(UiText.Get(UiTextIds.UI_PET_0189), true); return; }
            var pets = _owner.Client;
            if (pets?.IsReady != true || !pets.HasList) { SetStatus(UiText.Get(UiTextIds.UI_PET_0190), true); return; }
            if (pets.Busy || pets.HasPendingPurchase) { SetStatus(UiText.Get(UiTextIds.UI_PET_0191), true); return; }
            if (pets.Pets.Pets.Count >= pets.Pets.MaxPets) { SetStatus(UiText.Get(UiTextIds.UI_PET_0192), true); return; }
            var battle = BattleUiRoot.Instance?.Client;
            if (battle == null || battle.Phase != MmorpgClient.Game.Battle.BattlePhase.None)
            { SetStatus(UiText.Get(UiTextIds.UI_PET_0193), true); return; }
            battle.JoinQueue(Match.MatchMode.PveSolo, 4);
            if (battle.Phase != MmorpgClient.Game.Battle.BattlePhase.None) Hide();
        }

        public void RefreshShop() => _shop?.Refresh();

        public void ApplyPurchased(ulong petId)
        {
            if (FindPet(petId) == null) return;
            _selectedPetId = petId;
            _shop.Hide();
            ApplyList(_owner.Client.Pets);
            SetStatus(UiText.Get(UiTextIds.UI_PET_0194));
        }

        private void BuildSquadPresetsModal()
        {
            _squadPresetsRoot = CreatePaintedPanel("PetSquadPresetsModal", _root, 580f, 148f,
                1240f, 640f, "window_frame").rectTransform;
            _squadPresetsRoot.GetComponent<Image>().raycastTarget = true;
            QdaoUguiFactory.CreateText("SquadTitle", _squadPresetsRoot, 52f, 34f,
                860f, 54f, UiText.Get(UiTextIds.UI_PET_0195), 28f, PetUiStyle.FieldLabel);
            var close = CreateAction("SquadClose", _squadPresetsRoot, 1028f, 28f, 160f, 62f, UiText.Get(UiTextIds.UI_PET_0196), false);
            close.Button.onClick.AddListener(() => _squadPresetsRoot.gameObject.SetActive(false));
            _squadPresetsList = QdaoUguiFactory.CreateRect("SquadPresetsList", _squadPresetsRoot, 48f, 108f, 1144f, 492f);
            _squadPresetsRoot.gameObject.SetActive(false);
        }

        private void ShowSquadPresets()
        {
            if (_squadPresetsRoot == null) return;
            _detailsRoot.gameObject.SetActive(false);
            _archivePreview.gameObject.SetActive(false);
            _shop?.Hide();
            RenderSquadPresets();
            _squadPresetsRoot.gameObject.SetActive(true);
            _squadPresetsRoot.SetAsLastSibling();
        }

        private void RenderSquadPresets()
        {
            if (_squadPresetsList == null) return;
            for (int i = _squadPresetsList.childCount - 1; i >= 0; --i)
            {
                var child = _squadPresetsList.GetChild(i).gameObject;
                if (Application.isPlaying) UnityEngine.Object.Destroy(child);
                else UnityEngine.Object.DestroyImmediate(child);
            }
            uint unlocked = _list != null && _list.UnlockedSquadPresetSlots > 0u ? _list.UnlockedSquadPresetSlots : 2u;
            uint effective = _list != null && _list.EffectiveSquadPresetSlots > 0u ? _list.EffectiveSquadPresetSlots : unlocked;
            uint maxSlots = _list != null && _list.MaxSquadPresetSlots > 0u ? _list.MaxSquadPresetSlots : 5u;
            bool allowIap = MmorpgClient.Game.RewardedAd.ClientDistributionPolicy.Current.IapEnabled;
            ulong nextSlotPrice = _list?.NextSquadSlotPriceDiamond ?? 0ul; // 0 = 已到上限或当前不卖

            for (uint slot = 1u; slot <= maxSlots; slot++)
            {
                uint capturedSlot = slot;
                float y = (slot - 1u) * 94f;
                var row = CreatePaintedPanel($"SquadRow_{slot}", _squadPresetsList, 0f, y, 1144f, 84f, "pet_card_normal").rectTransform;
                PetSquadPresetInfo preset = null;
                if (_list != null)
                {
                    for (int k = 0; k < _list.SquadPresets.Count; ++k)
                        if (_list.SquadPresets[k].SlotId == slot) { preset = _list.SquadPresets[k]; break; }
                }
                bool isAvailable = slot <= effective;
                bool isLightCardTemp = slot > unlocked && slot <= effective;
                string summary = !isAvailable ? UiText.Get(UiTextIds.UI_PET_0197)
                    : preset != null && preset.PetIds.Count > 0 ? UiText.Format(UiTextIds.UI_PET_0198,preset.PetIds.Count,preset.PetIds[0])
                    : (isLightCardTemp ? UiText.Get(UiTextIds.UI_PET_0199) : UiText.Get(UiTextIds.UI_PET_0200));
                QdaoUguiFactory.CreateText("SlotLabel", row, 22f, 18f, 640f, 48f,
                    UiText.Format(UiTextIds.UI_PET_0201,slot,summary), 24f, PetUiStyle.FieldLabel);

                if (isAvailable)
                {
                    var saveBtn = CreateAction($"SaveSquad_{slot}", row, 678f, 14f, 210f, 56f, UiText.Get(UiTextIds.UI_PET_0202), false);
                    saveBtn.Button.onClick.AddListener(() =>
                    {
                        if (_selectedPetId == 0ul) { SetStatus(UiText.Get(UiTextIds.UI_PET_0203), true); return; }
                        _owner.Client?.SaveSquadPreset(capturedSlot, 0u, new[] { _selectedPetId }, summonFirst: false);
                    });
                    var applyBtn = CreateAction($"ApplySquad_{slot}", row, 902f, 14f, 220f, 56f, UiText.Get(UiTextIds.UI_PET_0204), true);
                    applyBtn.Button.onClick.AddListener(() =>
                    {
                        var ids = preset != null && preset.PetIds.Count > 0
                            ? (IReadOnlyList<ulong>)preset.PetIds
                            : (_selectedPetId != 0ul ? new[] { _selectedPetId } : System.Array.Empty<ulong>());
                        if (ids.Count == 0) { SetStatus(UiText.Get(UiTextIds.UI_PET_0205), true); return; }
                        _owner.Client?.SaveSquadPreset(capturedSlot, preset?.Tag ?? 0u, ids, summonFirst: true);
                    });
                }
                else if (allowIap && nextSlotPrice != 0ul && slot == unlocked + 1u)
                {
                    uint capturedUnlocked = unlocked;
                    var unlockBtn = CreateAction($"UnlockSquad_{slot}", row, 840f, 14f, 282f, 56f, UiText.Format(UiTextIds.UI_PET_0206, nextSlotPrice), true);
                    unlockBtn.Button.onClick.AddListener(() => _owner.Client?.UnlockSquadPresetSlot(capturedUnlocked, nextSlotPrice));
                }
            }
        }

        private void BuildDetails()
        {
            _detailsRoot = CreatePaintedPanel("PetDetails", _root, 726f, 230f,
                1120f, 530f, "window_frame").rectTransform;
            _detailsRoot.GetComponent<Image>().raycastTarget = true;
            QdaoUguiFactory.CreateText("DetailsTitle", _detailsRoot, 52f, 36f,
                920f, 58f, UiText.Get(UiTextIds.UI_PET_0049), 40f, PetUiStyle.FieldLabel);
            var close = CreateAction("DetailsClose", _detailsRoot, 910f, 30f,
                170f, 64f, UiText.Get(UiTextIds.UI_PET_0196), false);
            close.Button.onClick.AddListener(() => _detailsRoot.gameObject.SetActive(false));
            var morphBtn = CreateAction("DetailsMorph", _detailsRoot, 720f, 30f,
                170f, 64f, UiText.Get(UiTextIds.UI_PET_0207), false);
            morphBtn.Button.onClick.AddListener(() =>
            {
                if (_selectedPetId == 0) return;
                _detailsRoot.gameObject.SetActive(false);
                MmorpgClient.UI.Ugui.Gameplay.AppearanceUiRoot.Instance?.OpenPetCosmetics(_selectedPetId);
            });
            _detailText = BattleUiWidgets.CreateWrappedText("DetailsText", _detailsRoot,
                54f, 112f, 1000f, 220f, string.Empty, 31f, PetUiStyle.FieldLabel);
            _renameInput = QdaoUguiFactory.CreateInputField("RenameInput", _detailsRoot,
                54f, 358f, 634f, 76f, UiText.Get(UiTextIds.UI_PET_0208), 20, LoadPainted("stat_field"));
            SkinPainted(_renameInput.GetComponent<Image>(), "stat_field");
            _renameInput.textComponent.fontSize = 34f;
            _renameConfirm = CreateAction("RenameConfirm", _detailsRoot, 712f, 358f,
                346f, 76f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0094), true);
            _renameConfirm.Button.onClick.AddListener(OnRenameConfirmed);
            _detailsRoot.gameObject.SetActive(false);
        }

        private void ShowDetails()
        {
            if (_archivePreview != null) _archivePreview.gameObject.SetActive(false);
            if (_squadPresetsRoot != null) _squadPresetsRoot.gameObject.SetActive(false);
            _shop?.Hide();
            var pet = FindPet(_selectedPetId);
            if (pet == null) { SetStatus(UiText.Get(UiTextIds.UI_PET_0188), true); return; }
            _detailText.text = UiText.Format(UiTextIds.UI_PET_0209,pet.DisplayName,pet.Level,pet.Growth / 100f) +
                pet.Desc + UiText.Get(UiTextIds.UI_PET_0210);
            _renameInput.SetTextWithoutNotify(pet.Name);
            _renameConfirm.SetText(_list.RenameCostGold > 0 ? UiText.Format(UiTextIds.UI_PET_0211,_list.RenameCostGold) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0094));
            _detailsRoot.gameObject.SetActive(true);
            _detailsRoot.SetAsLastSibling();
        }

        private void OnRenameConfirmed()
        {
            if (_owner.Client == null || (_owner.Client.Busy) || _selectedPetId == 0) return;
            if (!CanRefreshSelectedPet()) return;
            string name = (_renameInput.text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(name)) { SetStatus(UiText.Get(UiTextIds.UI_PET_0212), true); return; }
            _owner.Client.Rename(_selectedPetId, name);
            _detailsRoot.gameObject.SetActive(false);
            SetStatus(UiText.Get(UiTextIds.UI_PET_0213));
        }

        private void OnDiscardClicked()
        {
            RebuildRows();
            RefreshActionButtons();
            SetStatus(UiText.Get(UiTextIds.UI_PET_0214));
        }

        private static void CreateValuePlate(string name, UnityEngine.Transform parent,
            float x, float y, float width, float height)
        {
            CreatePaintedPanel(name, parent, x, y, width, height, "stat_field");
        }

        private static UiTextButton CreateAction(string name, UnityEngine.Transform parent,
            float x, float y, float width, float height, string text, bool primary)
        {
            var button = new UiTextButton
            {
                Plate = CreatePaintedPanel(name + "Plate", parent, x, y, width, height,
                    primary ? "button_primary" : "button_secondary")
            };
            button.Rect = button.Plate.rectTransform;
            button.Plate.raycastTarget = true;
            button.Button = button.Plate.gameObject.AddComponent<Button>();
            BattleUiWidgets.ConfigureButtonVisual(button.Button, button.Plate);
            button.Label = QdaoUguiFactory.CreateText(name + "Text", button.Rect,
                0f, 0f, width, height, text, 35f,
                primary ? PetUiStyle.TitleText : PetUiStyle.FieldLabel, TextAlignmentOptions.Center);
            return button;
        }

        private static Sprite LoadPainted(string name)
            => QdaoUguiTheme.RequireSprite("UI/Ugui/AttributesPaintedV2/" + name);

        private static Image CreatePaintedPanel(string name, UnityEngine.Transform parent,
            float x, float y, float width, float height, string asset)
        {
            var image = QdaoUguiFactory.CreateImage(name, parent, x, y, width, height, LoadPainted(asset));
            SkinPainted(image, asset);
            return image;
        }

        private static void SkinPainted(Image image, string asset)
        {
            var sprite = LoadPainted(asset);
            image.sprite = sprite;
            image.color = Color.white;
            image.type = sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            image.preserveAspect = image.type == Image.Type.Simple;
            // 精确切图的边距随显示高度等比缩放，仅九宫格中心伸缩。
            image.pixelsPerUnitMultiplier = Mathf.Max(0.01f,
                sprite.rect.height / Mathf.Max(1f, image.rectTransform.rect.height));
        }

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        /// <summary>给一行挂 hover 事件:显示服务器下发的维度说明。</summary>
        private void AttachRowTooltip(UiPointRow row)
        {
            if (row.Hover == null) return;
            row.Hover.OnEnter = () => ShowTooltipFor(row);
            row.Hover.OnExit = HideTooltip;
        }

        // ── 显隐 ────────────────────────────────────────────

        /// <summary>从新版培养页进入原有商店、图鉴等功能时保留正在查看的宝宝实例。</summary>
        public void ShowForPet(ulong petId)
        {
            _selectedPetId = petId;
            Show();
            if (_owner.Client?.HasList == true) ApplyList(_owner.Client.Pets);
        }

        public void Show()
        {
            CityPanelRegistry.HideOthers(_owner);
            if (_root != null) _root.gameObject.SetActive(true);
            HideTooltip();
            SetStatus(string.Empty);
            _owner.Client?.RequestList();
        }

        public void Hide()
        {
            _shop?.Hide();
            _reopenDetailsAfterRefresh = false;
            _requestedPetTableId = 0;
            HideTooltip();
            if (_archivePreview != null) _archivePreview.gameObject.SetActive(false);
            if (_detailsRoot != null) _detailsRoot.gameObject.SetActive(false);
            if (_squadPresetsRoot != null) _squadPresetsRoot.gameObject.SetActive(false);
            if (_root != null) _root.gameObject.SetActive(false);
        }

        /// <summary>技能页返回时恢复所选宝宝，并打开指定的属性或加点内容。</summary>
        public void ShowSection(bool allocation)
        {
            _reopenDetailsAfterRefresh = !allocation;
            Show();
            if (allocation)
            {
                _detailsRoot.gameObject.SetActive(false);
                _archivePreview.gameObject.SetActive(false);
            }
            else ShowDetails();
        }

        public void Toggle()
        {
            if (IsVisible) Hide();
            else Show();
        }

        public void SetStatus(string value, bool warn = false)
        {
            _shop?.SetNotice(value, warn);
            _archivePreview?.SetNotice(value, warn);
            if (_statusText == null) return;
            _statusText.text = value ?? string.Empty;
            _statusText.color = warn ? PetUiStyle.WarnText : PetUiStyle.HintText;
        }

        public void ApplyError(string message)
        {
            _requestedPetTableId = 0;
            SetStatus(message, true);
        }

        // ── 数据应用 ────────────────────────────────────────

        /// <summary>服务器列表到达:整体重建界面状态,丢弃所有未提交增量。</summary>
        public void ApplyList(PetListInfo list)
        {
            if (list == null) return;
            bool restoreDetails = _reopenDetailsAfterRefresh && IsVisible;
            _reopenDetailsAfterRefresh = false;
            _list = list;
            HideTooltip();
            _detailsRoot.gameObject.SetActive(false);
            if (_squadPresetsRoot != null && _squadPresetsRoot.gameObject.activeSelf)
                RenderSquadPresets();

            if (_requestedPetTableId != 0)
            {
                foreach (var pet in list.Pets)
                {
                    if (pet.PetTableId != _requestedPetTableId || QdaoPetCatalog.Resolve(pet.PetTableId, pet.ModelId) == null) continue;
                    _selectedPetId = pet.PetId;
                    _requestedPetTableId = 0;
                    _archivePreview.gameObject.SetActive(false);
                    SetStatus(UiText.Get(UiTextIds.UI_PET_0215));
                    break;
                }
            }

            // 选中项失效(第一次打开 / 宝宝被换掉)时优先选出战中的那只,否则选第一只
            if (_selectedPetId == 0 || FindPet(_selectedPetId) == null)
            {
                _selectedPetId = list.ActivePetId != 0 && FindPet(list.ActivePetId) != null
                    ? list.ActivePetId
                    : (list.Pets.Count > 0 ? list.Pets[0].PetId : 0);
            }

            RefreshPetItems();
            RefreshDerived();
            RebuildRows();
            RefreshActionButtons();
            if (restoreDetails && FindPet(_selectedPetId) != null) ShowDetails();
        }

        /// <summary>在途状态变化:按钮与加点行一起进 / 出 Busy(失败回包后必须解锁)。</summary>
        public void ApplyBusy(bool busy)
        {
            _shop?.Refresh();
            if (_owner.Client?.HasList != true) _requestedPetTableId = 0;
            RefreshRowRanges();
            RefreshActionButtons();
        }

        /// <summary>自动加点建议:只填本地待提交值,玩家点「确认」才落。</summary>
        public void ApplyAutoSuggestion(ulong petId, IReadOnlyDictionary<uint, uint> suggested)
        {
            if (petId != _selectedPetId) return;
            // 推荐是按服务器权威状态算的:先把本地未提交增量全部回落(否则各行滑条还留着上一次
            // 互相挤占后的旧上界,推荐值会被夹成错的),再从 committed 起写入
            RebuildRows();
            foreach (var row in ActiveRows())
            {
                if (suggested.TryGetValue(row.DimensionId, out uint target))
                {
                    row.SetPending(target);
                }
            }
            RefreshRowRanges();
            RefreshRemainText();
            RefreshActionButtons();
            SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0028));
        }

        private void RefreshPetItems()
        {
            EnsurePetItems(_list.Pets.Count);
            _carryText.text = UiText.Format(UiTextIds.UI_PET_0216,_list.Pets.Count,_list.MaxPets);
            _emptyText.gameObject.SetActive(_list.Pets.Count == 0);
            _rosterContent.sizeDelta = new Vector2(FidelityPetGeometry.LeftW,
                Mathf.Max(FidelityPetGeometry.RosterHeight, _list.Pets.Count *
                    (FidelityPetGeometry.PetItemHeight + FidelityPetGeometry.PetItemGap) - FidelityPetGeometry.PetItemGap));
            for (int i = 0; i < _petItems.Count; i++)
            {
                bool visible = i < _list.Pets.Count;
                _petItems[i].SetVisible(visible);
                if (!visible) { _petItemIds[i] = 0; continue; }
                var pet = _list.Pets[i];
                _petItemIds[i] = pet.PetId;
                bool selected = pet.PetId == _selectedPetId;
                _petItems[i].SetText(pet.DisplayName);
                SkinPainted(_petItems[i].Plate, selected ? "pet_card_selected" : "pet_card_normal");
                _petItems[i].Label.color = selected ? QdaoRefreshArt.Ivory : PetUiStyle.FieldLabel;
                _petLevels[i].text = pet.Level.ToString();
                _petPortraits[i].sprite = PortraitAsset(pet);
                _petStates[i].text = UiText.Get(pet.IsActive ? UiTextIds.UI_PET_0261 : UiTextIds.UI_PET_0262);
                _petStates[i].color = selected ? QdaoRefreshArt.Ivory : PetUiStyle.HintText;
                _petDescriptions[i].text = UiText.Format(UiTextIds.UI_PET_0217,pet.Growth / 100f);
                _petDescriptions[i].color = selected ? QdaoRefreshArt.Ivory : PetUiStyle.HintText;
            }
        }

        private static Sprite PortraitAsset(PetInfo pet)
        {
            if (pet != null && !string.IsNullOrEmpty(pet.CosmeticArtKey))
            {
                var cosmetic = MmorpgClient.World.QdaoPetCatalog.LoadPortrait(pet.CosmeticArtKey);
                if (cosmetic != null) return cosmetic;
            }
            var entry = MmorpgClient.World.QdaoPetCatalog.Resolve(pet.PetTableId, pet.ModelId);
            var delivered = MmorpgClient.World.QdaoPetCatalog.LoadPortrait(entry?.id);
            return delivered ?? QdaoRefreshArt.Load("round_badge_taiji");
        }

        private void RefreshDerived()
        {
            var pet = FindPet(_selectedPetId);
            if (pet == null)
            {
                _levelValue.text = UiText.Get(UiTextIds.UI_ATTRIBUTE_0052);
                _growthValue.text = UiText.Get(UiTextIds.UI_PET_0179);
                for (int i = 0; i < _statValues.Length; i++) SetStat(i, "-");
                return;
            }
            _levelValue.text = UiText.Format(UiTextIds.UI_PET_0218,pet.Level);
            // 成长率是万分比(10000 = 100%),服务器算好给,这里只做展示换算
            _growthValue.text = UiText.Format(UiTextIds.UI_PET_0219,pet.Growth / 100f);

            var derived = pet.Derived;
            if (derived == null)
            {
                for (int i = 0; i < _statValues.Length; i++) SetStat(i, "—");
                return;
            }
            // 气血/法力显示「当前/上限」,其余单值(与角色面板同排布)
            SetStat(0, $"{derived.Health}/{derived.MaxHealth}");
            SetStat(1, $"{derived.Mana}/{derived.MaxMana}");
            SetStat(2, derived.PhysicalAttack.ToString());
            SetStat(3, derived.MagicAttack.ToString());
            SetStat(4, derived.Speed.ToString());
            SetStat(5, derived.Defense.ToString());
        }

        private void SetStat(int index, string value)
        {
            if (index >= 0 && index < _statValues.Length && _statValues[index] != null)
            {
                _statValues[index].text = value;
            }
        }

        private void RebuildRows()
        {
            var pet = FindPet(_selectedPetId);
            bool interactable = pet != null && !(_owner.Client?.Busy ?? false);
            int index = 0;
            if (pet != null)
            {
                foreach (var dimension in pet.Dimensions)
                {
                    if (index >= MaxRows) break;
                    var row = _rows[index];
                    row.Rect.gameObject.SetActive(true);
                    row.SetFromServer(dimension.DimensionId, dimension.Name, dimension.Value,
                        dimension.Allocated, dimension.Cap, pet.RemainingPoints, interactable);
                    row.Rect.name = $"Row_{dimension.Name}";
                    index++;
                }
            }
            for (int i = index; i < MaxRows; i++)
            {
                _rows[i].Rect.gameObject.SetActive(false);
            }
            float rowSpacing = index > 4 ? 60f : 92f;
            for (int i = 0; i < index; i++)
            {
                Place(_rows[i].Rect, FidelityPetGeometry.MidX + i % 2 * 592f,
                    (index > 4 ? 474f : 490f) + i / 2 * rowSpacing, 530f, RowHeight);
                _rows[i].Rect.localScale = index > 4 ? new UnityEngine.Vector3(1f, 0.8f, 1f) : UnityEngine.Vector3.one;
            }
            RefreshRemainText();
            ApplyFidelityLayout();
        }

        private IEnumerable<UiPointRow> ActiveRows()
        {
            foreach (var row in _rows)
            {
                if (row.Rect != null && row.Rect.gameObject.activeSelf) yield return row;
            }
        }

        private uint PendingDelta()
        {
            uint delta = 0;
            foreach (var row in ActiveRows())
            {
                delta += row.Pending - row.Committed;
            }
            return delta;
        }

        private uint RemainingAfterPending()
        {
            var pet = FindPet(_selectedPetId);
            if (pet == null) return 0;
            uint delta = PendingDelta();
            return pet.RemainingPoints > delta ? pet.RemainingPoints - delta : 0;
        }

        private void RefreshRowRanges()
        {
            var pet = FindPet(_selectedPetId);
            if (pet == null) return;
            uint left = RemainingAfterPending();
            bool interactable = !(_owner.Client?.Busy ?? false);
            foreach (var row in ActiveRows())
            {
                row.ApplyRange(FindCap(row.DimensionId), left, interactable);
            }
        }

        private void RefreshRemainText()
        {
            if (_remainText == null) return;
            var pet = FindPet(_selectedPetId);
            if (pet == null)
            {
                _remainText.text = UiText.Get(UiTextIds.UI_PET_0181);
                return;
            }
            uint left = RemainingAfterPending();
            uint delta = PendingDelta();
            _remainText.text = delta > 0
                ? UiText.Format(UiTextIds.UI_PET_0220,left,delta)
                : UiText.Format(UiTextIds.UI_PET_0221,left);
        }

        private void RefreshActionButtons()
        {
            var pet = FindPet(_selectedPetId);
            bool busy = _owner.Client?.Busy ?? false;
            bool hasPet = pet != null;
            uint delta = PendingDelta();

            _confirmButton?.SetInteractable(!busy && hasPet && delta > 0);
            _autoButton?.SetInteractable(!busy && hasPet && (pet?.RemainingPoints ?? 0) > 0);
            _resetButton?.SetInteractable(!busy && hasPet);
            _resetButton?.SetText(pet != null && pet.ResetCostGold > 0 ? UiText.Format(UiTextIds.UI_PET_0222,pet.ResetCostGold) : UiText.Get(UiTextIds.UI_PET_0182));
            _discardButton?.SetInteractable(!busy && delta > 0);
            _renameConfirm?.SetInteractable(!busy && hasPet);
            if (_renameInput != null) _renameInput.interactable = !busy && hasPet;
            foreach (var item in _petItems) item.SetInteractable(!busy);

            // 出战按钮在"出战 / 收回"之间切:选中的就是出战中那只时按钮变收回
            bool selectedIsActive = pet != null && pet.IsActive;
            _summonButton?.SetText(selectedIsActive ? UiText.Get(UiTextIds.UI_PET_0223) : UiText.Get(UiTextIds.UI_PET_0178));
            _summonButton?.SetInteractable(!busy && hasPet);
        }

        private PetInfo FindPet(ulong petId)
        {
            if (_list == null) return null;
            foreach (var pet in _list.Pets)
            {
                if (pet.PetId == petId) return pet;
            }
            return null;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private PetInfo FindOwnedArchivePet(string id)
        {
            var list = _owner.Client?.Pets;
            if (list == null) return null;
            foreach (var pet in list.Pets)
                if (QdaoPetCatalog.Resolve(pet.PetTableId, pet.ModelId)?.id == id) return pet;
            return null;
        }

        private string ArchiveAcquireBlockedReason(string id)
        {
            var client = _owner.Client;
            if (client == null || !client.IsReady) return UiText.Get(UiTextIds.UI_PET_0224);
            if (!client.HasList) return UiText.Get(UiTextIds.UI_PET_0190);
            if (client.Busy) return UiText.Get(UiTextIds.UI_PET_0045);
            if (PendingDelta() > 0) return UiText.Get(UiTextIds.UI_PET_0225);
            var entry = QdaoPetCatalog.Find(id);
            if (entry?.petTableIds == null || entry.petTableIds.Length != 1 ||
                entry.modelIds == null || entry.modelIds.Length != 1 ||
                QdaoPetCatalog.Resolve(entry.petTableIds[0], entry.modelIds[0]) != entry)
                return UiText.Get(UiTextIds.UI_PET_0226);
            if (FindOwnedArchivePet(id) == null && client.Pets.Pets.Count >= client.Pets.MaxPets)
                return UiText.Get(UiTextIds.UI_PET_0227);
            return null;
        }

        private void OnArchiveAcquireClicked(string id)
        {
            string reason = ArchiveAcquireBlockedReason(id);
            if (!string.IsNullOrEmpty(reason)) { SetStatus(reason, true); return; }
            var owned = FindOwnedArchivePet(id);
            if (owned != null)
            {
                _selectedPetId = owned.PetId;
                ApplyList(_owner.Client.Pets);
                _archivePreview.gameObject.SetActive(false);
                SetStatus(UiText.Get(UiTextIds.UI_PET_0228));
                return;
            }
            _requestedPetTableId = QdaoPetCatalog.Find(id).petTableIds[0];
            SetStatus(UiText.Get(UiTextIds.UI_PET_0229));
            _owner.Client.GmGrantPet(_requestedPetTableId);
        }
#endif

        private uint FindCap(uint dimensionId)
        {
            var pet = FindPet(_selectedPetId);
            if (pet == null) return 0;
            foreach (var dimension in pet.Dimensions)
            {
                if (dimension.DimensionId == dimensionId) return dimension.Cap;
            }
            return 0;
        }

        private string FindDesc(uint dimensionId)
        {
            var pet = FindPet(_selectedPetId);
            if (pet == null) return string.Empty;
            foreach (var dimension in pet.Dimensions)
            {
                if (dimension.DimensionId == dimensionId)
                {
                    // 资质是宝宝独有的一条信息,直接并进 tooltip:玩家最想知道的就是
                    // "这一点加下去,我这只宝宝比别人多长多少"
                    return dimension.Aptitude > 0
                        ? UiText.Format(UiTextIds.UI_PET_0230,dimension.Desc,dimension.Aptitude / 100f)
                        : dimension.Desc;
                }
            }
            return string.Empty;
        }

        // ── 交互 ────────────────────────────────────────────

        private void OnRowChanged(UiPointRow row)
        {
            RefreshRowRanges();
            RefreshRemainText();
            RefreshActionButtons();
        }

        private void OnPetItemClicked(int index)
        {
            if (index < 0 || index >= _petItemIds.Count) return;
            ulong petId = _petItemIds[index];
            if (petId == 0 || petId == _selectedPetId) return;
            if (PendingDelta() > 0)
            {
                SetStatus(UiText.Get(UiTextIds.UI_PET_0231), true);
                return;
            }
            _selectedPetId = petId;
            HideTooltip();
            _detailsRoot.gameObject.SetActive(false);
            SetStatus(string.Empty);
            RefreshPetItems();
            RefreshDerived();
            RebuildRows();
            RefreshActionButtons();
        }

        // 改名和出战/收回的成功回包都会刷新整份列表，提交前保护尚未确认的加点。
        private bool CanRefreshSelectedPet()
        {
            if (PendingDelta() == 0) return true;
            SetStatus(UiText.Get(UiTextIds.UI_PET_0225), true);
            return false;
        }

        private void OnSummonClicked()
        {
            var client = _owner.Client;
            if (client == null) { SetStatus(UiText.Get(UiTextIds.UI_PET_0232), true); return; }
            var pet = FindPet(_selectedPetId);
            if (pet == null) { SetStatus(UiText.Get(UiTextIds.UI_PET_0233), true); return; }
            if (!CanRefreshSelectedPet()) return;
            if (pet.IsActive)
            {
                client.Recall();
                SetStatus(UiText.Get(UiTextIds.UI_PET_0234));
                return;
            }
            client.Summon(_selectedPetId);
            SetStatus(UiText.Get(UiTextIds.UI_PET_0235));
        }

        private void OnConfirmClicked()
        {
            var client = _owner.Client;
            if (client == null) { SetStatus(UiText.Get(UiTextIds.UI_PET_0232), true); return; }
            var target = new Dictionary<uint, uint>();
            foreach (var row in ActiveRows())
            {
                if (row.Pending != row.Committed)
                {
                    target[row.DimensionId] = row.Pending;
                }
            }
            if (target.Count == 0)
            {
                SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0043), true);
                return;
            }
            client.Allocate(_selectedPetId, target);
            SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0044));
        }

        private void OnResetClicked()
        {
            var client = _owner.Client;
            if (client == null) { SetStatus(UiText.Get(UiTextIds.UI_PET_0232), true); return; }
            if (_selectedPetId == 0) { SetStatus(UiText.Get(UiTextIds.UI_PET_0188), true); return; }
            client.ResetPoints(_selectedPetId);
            SetStatus(UiText.Get(UiTextIds.UI_PET_0236));
        }

        private void OnAutoClicked()
        {
            var client = _owner.Client;
            if (client == null) { SetStatus(UiText.Get(UiTextIds.UI_PET_0232), true); return; }
            if (_selectedPetId == 0) { SetStatus(UiText.Get(UiTextIds.UI_PET_0233), true); return; }
            client.AutoAllocate(_selectedPetId);
            SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0047));
        }

        private void ShowTooltipFor(UiPointRow row)
        {
            string desc = FindDesc(row.DimensionId);
            if (string.IsNullOrEmpty(desc) || _tooltip == null) return;
            _tooltipText.text = desc;
            // 贴在该行下方偏左
            var anchored = (Vector2)_root.InverseTransformPoint(row.Rect.TransformPoint(UnityEngine.Vector3.zero));
            _tooltip.anchoredPosition = new Vector2(anchored.x + 60f, anchored.y - RowHeight + 4f);
            _tooltip.SetAsLastSibling();
            _tooltip.gameObject.SetActive(true);
        }

        private void HideTooltip()
        {
            if (_tooltip != null) _tooltip.gameObject.SetActive(false);
        }
    }
}
