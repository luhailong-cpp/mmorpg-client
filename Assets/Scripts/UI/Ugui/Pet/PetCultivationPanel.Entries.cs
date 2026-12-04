using System;
using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Game.Pet;
using MmorpgClient.UI.Ugui.Guild;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Pet
{
    public sealed partial class PetCultivationPanel
    {
        private readonly Dictionary<uint, uint> _entryTarget = new();
        private PetEntriesInfo _entryBaseline, _entryPreview;
        private int _entryPreviewVersion;
        private bool _entrySaving;
        private readonly List<EntryRow> _entryRows = new();
        private readonly List<Button> _entryPresetButtons = new();
        private static readonly UiLocalizationCache<string[]> __EntryPresetNamesLocCache = new UiLocalizationCache<string[]>(() => new string[] { UiText.Get(UiTextIds.UI_ATTRIBUTE_0007), UiText.Get(UiTextIds.UI_PET_0120), UiText.Get(UiTextIds.UI_PET_0121) });
        private static string[] EntryPresetNames => __EntryPresetNamesLocCache.Value;
        private Button _entryTagButton, _entryClearAll;
        private TMP_Text _entryBudget;
        private RectTransform _entryDetailDialog, _entryTagDialog;

        private sealed class EntryRow
        {
            public PetEntryInfo Data;
            public TMP_Text Value, Benefit;
            public Button Minus, Plus;
        }

        private PetEntriesInfo EntryState => Selected?.Entries?.ConfigVersion > 0 ? Selected.Entries : null;
        private bool HasEntryDraft => _entryBaseline != null && _entryBaseline.Entries.Any(e => EntryTarget(e.Id) != e.Allocated);
        private uint EntryTarget(uint id) => _entryTarget.TryGetValue(id, out var value) ? value : _entryBaseline?.Entries.FirstOrDefault(e => e.Id == id)?.Allocated ?? EntryState?.Entries.FirstOrDefault(e => e.Id == id)?.Allocated ?? 0;
        private bool EntryConflict => _entryBaseline != null && (EntryState?.PetId != _entryBaseline.PetId || EntryState.StateVersion != _entryBaseline.StateVersion || EntryState.ConfigVersion != _entryBaseline.ConfigVersion);
        private ulong EntryUsed => (EntryState?.UnknownUsedPoints ?? 0) + (EntryState?.Entries.Aggregate<PetEntryInfo, ulong>(0, (sum, e) => sum + EntryTarget(e.Id)) ?? 0);
        private bool EntryEditable => CanWrite && !_entrySaving && EntryState != null && !EntryConflict && _client?.HasPendingEntries(_selectedPetId) != true && _client?.HasPendingPresetSwitch(_selectedPetId) != true;
        private uint ActiveEntryPresetSlot => EntryState?.ActivePresetSlot is >= 1 and <= 3 ? EntryState.ActivePresetSlot : 1u;
        private bool CanChangeEntryPreset => CanWrite && !_entrySaving && EntryState != null && !_client.HasPendingEntries(_selectedPetId);
        private bool CanClearEntries => CanChangeEntryPreset && !_client.HasPendingPresetSwitch(_selectedPetId) &&
            !EntryConflict && EntryState.RemainingPoints < EntryState.TotalPoints;

        private void ClearEntryDraft()
        {
            _entrySaving = false; _entryBaseline = null; _entryTarget.Clear(); _entryPreview = null; ++_entryPreviewVersion;
        }

        private void BuildEntryPoints(float x, float width)
        {
            _entryRows.Clear(); _entryPresetButtons.Clear(); _entryBudget = null; _entryTagButton = _entryClearAll = null;
            if (EntryState == null) { BuildUnavailableEntries(x, width); return; }

            Label("EntryPointsTitle", _body, x + 16f, 172f, 130f, 40f, UiText.Get(UiTextIds.UI_PET_0050), 30f, Green, role: QdaoUiTypographyRole.Heading);
            GuildUiArt.Line(_body, "EntryHeadingRule", x + 144f, 192f, 112f);
            _entryBudget = Label("EntryPointsBudget", _body, x + 260f, 176f, width - 264f, 34f, "", 21f, RichInk, TextAlignmentOptions.MidlineRight);

            // 顶部 3 套条目方案切换条：单一浅宣纸分段条 + 浅玉选中底 + 细金分隔（告别挤成一团的厚金框与过多深绿块）
            uint activeSlot = ActiveEntryPresetSlot;
            uint activeTag = FindPresetSummary(activeSlot)?.Tag ?? 0u;
            bool pendingSwitch = _client?.HasPendingPresetSwitch(_selectedPetId) == true;
            const float tagW = 166f;
            const float barY = 216f;
            const float barH = 40f;
            float segStripW = width - tagW - 12f; // 779px
            var strip = Art("EntryPresetStrip", _body, x, barY, segStripW, barH, "mail_row_normal").rectTransform;
            GuildUiArt.Line(strip, "EntryPresetTopRule", 0f, 0f, segStripW, 1.5f);
            GuildUiArt.Line(strip, "EntryPresetBottomRule", 0f, barH - 1.5f, segStripW, 1.5f);
            float presetW = segStripW / 3f;
            for (uint slot = 1; slot <= 3; slot++)
            {
                uint capturedSlot = slot;
                var summary = FindPresetSummary(slot);
                string tagText = PetClient.DescribePresetTag(summary?.Tag ?? 0u);
                uint usedPts = summary?.UsedPoints ?? (slot == activeSlot && EntryState.TotalPoints > EntryState.RemainingPoints
                    ? EntryState.TotalPoints - EntryState.RemainingPoints : 0u);
                bool isActive = slot == activeSlot;
                string label = UiText.Format(UiTextIds.UI_PET_0122,EntryPresetNames[slot - 1],tagText,usedPts);
                float segX = (slot - 1) * presetW;
                var plate = Rect("EntryPreset" + slot + "Plate", strip, segX, 1.5f, presetW, barH - 3f);
                var bg = plate.gameObject.AddComponent<Image>();
                bg.sprite = isActive ? Resources.Load<Sprite>(GuildUiArt.FidelityRoot + "guild_row_self") : null;
                bg.type = bg.sprite != null && bg.sprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
                bg.color = isActive ? Color.white : new Color(1f, 1f, 1f, 0.001f);
                bg.raycastTarget = true;
                var btn = plate.gameObject.AddComponent<Button>();
                btn.targetGraphic = bg;
                var colors = btn.colors;
                colors.highlightedColor = new Color(0.92f, 0.96f, 0.92f, 0.85f);
                colors.pressedColor = new Color(0.84f, 0.91f, 0.86f, 0.95f);
                colors.disabledColor = isActive ? Color.white : new Color(0.94f, 0.93f, 0.90f, 0.72f);
                btn.colors = colors;
                btn.onClick.AddListener(() => SwitchEntryPresetWithDraftGuard(capturedSlot, PetClient.KeepPresetTag));
                Label("EntryPreset" + slot + "Text", plate, 10f, 0f, presetW - 20f, barH - 4f, label, 20f,
                    isActive ? Green : RichInk, TextAlignmentOptions.Center, autoSize: true, minSize: 15f);
                if (isActive)
                {
                    var activeLine = GuildUiArt.Line(plate, "EntryPresetActiveLine" + slot, 24f, barH - 6f, presetW - 48f, 2.5f);
                    activeLine.color = FilterActiveRule;
                }
                if (slot > 1) GuildUiArt.Line(strip, "EntryPresetDiv" + slot, segX, 7f, 1.5f, barH - 14f);
                _entryPresetButtons.Add(btn);
            }
            _entryTagButton = ActionButton("EntryPresetTag", _body, x + width - tagW, barY, tagW, barH,
                pendingSwitch ? UiText.Get(UiTextIds.UI_PET_0123) : UiText.Format(UiTextIds.UI_PET_0124,PetClient.DescribePresetTag(activeTag)), false,
                pendingSwitch ? RetryEntryPreset : ShowEntryPresetTags, "stat_field", 19f, autoSize: true);

            // 轻下划线分类筛选条（取代第二排粗金框按钮，留足宣纸留白）
            string[] categories = { UiText.Get(UiTextIds.UI_BATTLE_0091), UiText.Get(UiTextIds.GAME_BATTLE_0166), UiText.Get(UiTextIds.UI_BATTLE_0176), UiText.Get(UiTextIds.GAME_BATTLE_0167) };
            BuildInlineFilterBar("EntryFilter", x, 264f, width, categories, _entryCategory, idx => { _entryCategory = idx; Render(); });

            // 拓宽右侧效果列，完整容纳服务器「+0百分点」且与「详情」留足呼吸间距
            float rowW = width, current = rowW * .39f, adjust = rowW * .60f;
            Art("EntryTableHeader", _body, x, 306f, rowW, 38f, "guild_table_header");
            Label("EntryDirectionHeader", _body, x + 64f, 306f, 240f, 38f, UiText.Get(UiTextIds.UI_PET_0104), 20f, Muted);
            Label("EntryCurrentHeader", _body, x + current - 80f, 306f, 160f, 38f, UiText.Get(UiTextIds.UI_PET_0125), 20f, Muted, TextAlignmentOptions.Center);
            Label("EntryDraftHeader", _body, x + adjust - 80f, 306f, 160f, 38f, UiText.Get(UiTextIds.UI_PET_0086), 20f, Muted, TextAlignmentOptions.Center);
            Label("EntryBenefitHeader", _body, x + rowW - 246f, 306f, 236f, 38f, UiText.Get(UiTextIds.UI_PET_0126), 20f, Muted, TextAlignmentOptions.Center);

            const float rowHeight = 52f, rowStride = 53f, viewportHeight = 320f;
            Scroll("PetEntries", _body, x, 346f, rowW, viewportHeight, out var content);
            var entries = EntryState.Entries.Where(e => _entryCategory == 0 || e.Category == _entryCategory).OrderBy(e => e.Sort).ThenBy(e => e.Id).ToArray();
            content.sizeDelta = new Vector2(rowW, Mathf.Max(viewportHeight, entries.Length == 0 ? viewportHeight : (entries.Length - 1) * rowStride + rowHeight));
            for (int i = 0; i < entries.Length; i++)
            {
                var e = entries[i];
                var row = Art("EntryRow" + e.Id, content, 0f, i * rowStride, rowW, rowHeight, "mail_row_normal").rectTransform;
                CreateCircularEntryIcon(row, "EntryIcon" + e.Id, 12f, 5f, 42f, "row_" + e.Icon);
                Label("EntryName" + e.Id, row, 64f, 8f, current - 120f, 36f, e.Cap == 0 ? e.Name + UiText.Get(UiTextIds.UI_PET_0127) : e.Name, 22f, RichInk);
                Label("EntryCurrent" + e.Id, row, current - 44f, 8f, 88f, 36f, e.Allocated.ToString(), 21f, Ink, TextAlignmentOptions.Center);
                var state = new EntryRow { Data = e };
                state.Minus = ActionButton("EntryMinus" + e.Id, row, adjust - 94f, 6f, 40f, 40f, "", false, () => ChangeEntry(e.Id, -1), "step-minus-normal");
                Art("EntryField" + e.Id, row, adjust - 46f, 8f, 74f, 36f, "stat_field");
                state.Value = Label("EntryValue" + e.Id, row, adjust - 46f, 8f, 74f, 36f, "", 21f, RichInk, TextAlignmentOptions.Center);
                state.Plus = ActionButton("EntryPlus" + e.Id, row, adjust + 36f, 6f, 40f, 40f, "", false, () => ChangeEntry(e.Id, 1), "step-plus-normal");
                state.Benefit = Label("EntryBenefit" + e.Id, row, rowW - 246f, 8f, 144f, 36f, "", 20f, Green, TextAlignmentOptions.MidlineRight, autoSize: true, minSize: 16f);
                ActionButton("EntryDetail" + e.Id, row, rowW - 88f, 9f, 78f, 34f, UiText.Get(UiTextIds.UI_BATTLE_0138), false,
                    () => ShowEntryDetail(e), "stat_field", 18f, autoSize: false);
                GuildUiArt.Line(row, "EntryRowRule" + e.Id, 4f, rowHeight - 1f, rowW - 8f);
                _entryRows.Add(state);
            }

            Label("EntryHelp", _body, x + 4f, 714f, 260f, 34f, UiText.Get(UiTextIds.UI_PET_0128), 18f, Muted);
            _entryClearAll = ActionButton("EntryClearAll", _body, x + width - 678f, FooterSecondaryY, 180f, FooterSecondaryHeight, UiText.Get(UiTextIds.UI_PET_0129), false, ClearAllEntries, null, 23f);
            _save = ActionButton("EntrySave", _body, x + width - 484f, FooterPrimaryY, 252f, FooterPrimaryHeight,
                _client?.HasPendingEntries(_selectedPetId) == true ? UiText.Get(UiTextIds.UI_PET_0130) : UiText.Get(UiTextIds.UI_PET_0113), true, SaveEntryDraft, null, 26f);
            _discard = ActionButton("EntryRestore", _body, x + width - 218f, FooterSecondaryY, 218f, FooterSecondaryHeight, UiText.Get(UiTextIds.UI_PET_0091), false,
                () => { if (!CanWrite || _client.HasPendingEntries(_selectedPetId)) return; ClearEntryDraft(); _message = UiText.Get(UiTextIds.UI_PET_0131); _client.RequestEntries(_selectedPetId); Render(); }, null, 23f);
            RefreshEntryFields();
        }

        private PetEntryPresetSummary FindPresetSummary(uint slotId)
        {
            if (EntryState?.Presets == null) return null;
            for (int i = 0; i < EntryState.Presets.Count; i++)
            {
                var p = EntryState.Presets[i];
                if (p != null && p.SlotId == slotId) return p;
            }
            return null;
        }

        private void SwitchEntryPresetWithDraftGuard(uint slotId, uint tag)
        {
            bool CanApply() => CanChangeEntryPreset && !_client.HasPendingPresetSwitch(_selectedPetId);
            if (!CanApply() || (tag == PetClient.KeepPresetTag && ActiveEntryPresetSlot == slotId)) return;
            if (HasEntryDraft) Navigate(() => ExecuteSwitchEntryPreset(slotId, tag), CanApply);
            else ExecuteSwitchEntryPreset(slotId, tag);
        }

        private void ShowEntryPresetTags()
        {
            if (!CanChangeEntryPreset || _client.HasPendingPresetSwitch(_selectedPetId)) return;
            if (_entryTagDialog != null) DestroyUi(_entryTagDialog.gameObject);
            _entryTagDialog = Rect("EntryPresetTags", _root, 0f, 0f, _width, 1080f);
            var dim = _entryTagDialog.gameObject.AddComponent<Image>();
            dim.color = ModalDim;
            dim.raycastTarget = true;
            const float boxWidth = 650f;
            var panel = Art("EntryPresetTagsFrame", _entryTagDialog, Mathf.Round((_width - boxWidth) * 0.5f), 392f, boxWidth, 295f, "guild_announcement", true).rectTransform;
            uint slot = ActiveEntryPresetSlot;
            uint activeTag = FindPresetSummary(slot)?.Tag ?? 0;
            Label("EntryPresetTagsTitle", panel, 40f, 26f, boxWidth - 80f, 52f, UiText.Format(UiTextIds.UI_PET_0132,EntryPresetNames[slot - 1]), 32f, Green, TextAlignmentOptions.Center);
            GuildUiArt.Line(panel, "EntryPresetTagsRule", 50f, 86f, boxWidth - 100f);
            for (uint tag = 0; tag < 4; ++tag)
            {
                uint selectedTag = tag;
                bool isActive = tag == activeTag;
                var button = ActionButton("EntryUseTag" + tag, panel, 50f + tag * 140f, 108f, 130f, 56f,
                    PetClient.DescribePresetTag(tag), isActive, () =>
                    {
                        _entryTagDialog.gameObject.SetActive(false);
                        if (slot == ActiveEntryPresetSlot) SwitchEntryPresetWithDraftGuard(slot, selectedTag);
                    }, isActive ? "mail_tab_selected" : "mail_tab_normal", 25f);
                button.interactable = !isActive;
                if (isActive)
                {
                    var colors = button.colors;
                    colors.disabledColor = Color.white;
                    button.colors = colors;
                }
            }
            ActionButton("EntryPresetTagsClose", panel, 230f, 202f, 190f, 54f, UiText.Get(UiTextIds.UI_GAMEPLAY_0140), false,
                () => _entryTagDialog.gameObject.SetActive(false), null, 24f);
        }

        private void RetryEntryPreset()
        {
            if (!CanChangeEntryPreset || !_client.HasPendingPresetSwitch(_selectedPetId)) return;
            ExecuteSwitchEntryPreset(ActiveEntryPresetSlot, PetClient.KeepPresetTag);
        }

        private void ExecuteSwitchEntryPreset(uint slotId, uint tag)
        {
            if (!CanChangeEntryPreset) return;
            var client = _client;
            ulong pet = _selectedPetId;
            bool isRetry = client.HasPendingPresetSwitch(pet);
            _entrySaving = true;
            _message = isRetry ? UiText.Get(UiTextIds.UI_PET_0133) : tag == PetClient.KeepPresetTag
                ? UiText.Format(UiTextIds.UI_PET_0134,EntryPresetNames[slotId - 1]) : UiText.Get(UiTextIds.UI_PET_0135);
            RefreshFields();
            client.SwitchEntryPreset(pet, slotId, tag, EntryState.StateVersion, EntryState.ConfigVersion,
                (success, _, error) =>
                {
                    if (_disposed || !ReferenceEquals(client, _client) || pet != _selectedPetId) return;
                    _entrySaving = false;
                    if (success)
                    {
                        ClearEntryDraft();
                        _message = isRetry ? UiText.Get(UiTextIds.UI_PET_0136) : tag == PetClient.KeepPresetTag
                            ? UiText.Format(UiTextIds.UI_PET_0137,EntryPresetNames[slotId - 1])
                            : UiText.Format(UiTextIds.UI_PET_0138,EntryPresetNames[slotId - 1],PetClient.DescribePresetTag(tag));
                    }
                    else _message = error ?? UiText.Get(UiTextIds.UI_PET_0139);
                    Render();
                });
        }

        private void ClearAllEntries()
        {
            if (!CanClearEntries) return;
            if (HasEntryDraft) Navigate(ExecuteClearAllEntries, () => CanClearEntries);
            else ExecuteClearAllEntries();
        }

        private void ExecuteClearAllEntries()
        {
            if (!CanClearEntries) return;
            var client = _client;
            ulong pet = _selectedPetId;
            var baseline = EntryState;
            _entrySaving = true;
            _message = UiText.Get(UiTextIds.UI_PET_0140);
            RefreshFields();
            client.SaveEntries(pet, baseline.StateVersion, baseline.ConfigVersion, new Dictionary<uint, uint>(),
                (success, authority, error) =>
                {
                    if (_disposed || !ReferenceEquals(client, _client) || pet != _selectedPetId) return;
                    _entrySaving = false;
                    if (success)
                    {
                        ClearEntryDraft();
                        _message = authority?.UnknownUsedPoints > 0
                            ? UiText.Get(UiTextIds.UI_PET_0141)
                            : UiText.Get(UiTextIds.UI_PET_0142);
                    }
                    else _message = error ?? UiText.Get(UiTextIds.UI_PET_0143);
                    Render();
                });
        }

        private void ShowEntryDetail(PetEntryInfo entry)
        {
            if (_entryDetailDialog != null) DestroyUi(_entryDetailDialog.gameObject);
            _entryDetailDialog = Rect("PetEntryDetailDialog", _root, 0f, 0f, _width, 1080f);
            var dim = _entryDetailDialog.gameObject.AddComponent<Image>();
            dim.color = ModalDim;
            dim.raycastTarget = true;
            var panel = Art("PetEntryDetailFrame", _entryDetailDialog, Mathf.Round((_width - 900f) * 0.5f), 265f, 900f, 550f, "guild_announcement", true).rectTransform;
            Label("PetEntryDetailTitle", panel, 60f, 36f, 780f, 56f, entry.Name, 34f, Green, TextAlignmentOptions.Center);
            string unit = entry.Channel == 5 || entry.Channel == 6 || entry.Channel >= 8 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0538) : "%";
            Label("PetEntryDetailParameters", panel, 65f, 106f, 770f, 48f,
                UiText.Format(UiTextIds.UI_PET_0144,entry.Cap,entry.PerPointBps / 100f,unit,entry.Allocated),
                24f, Green, TextAlignmentOptions.Center);
            Scroll("PetEntryDetailBody", panel, 70f, 174f, 760f, 244f, out var body);
            var description = Label("PetEntryDetailDescription", body, 0f, 0f, 760f, 244f, entry.Desc, 25f, Ink,
                TextAlignmentOptions.TopLeft, wrap: true);
            description.ForceMeshUpdate();
            float height = Mathf.Max(244f, description.GetPreferredValues(entry.Desc ?? "", 760f, float.PositiveInfinity).y + 16f);
            description.rectTransform.sizeDelta = new Vector2(760f, height);
            body.sizeDelta = new Vector2(760f, height);
            ActionButton("PetEntryDetailClose", panel, 335f, 448f, 230f, 58f, UiText.Get(UiTextIds.COMMON_CLOSE), true,
                () => _entryDetailDialog.gameObject.SetActive(false), null, 25f);
        }

        private void ChangeEntry(uint id, int delta)
        {
            if (!EntryEditable) return;
            var e = EntryState.Entries.FirstOrDefault(row => row.Id == id); if (e == null) return;
            uint current = EntryTarget(id);
            if (delta > 0 && (current >= e.Cap || EntryUsed >= EntryState.TotalPoints)) return;
            if (delta < 0 && current == 0) return;
            if (_entryBaseline == null) { _entryBaseline = EntryState.Clone(); foreach (var row in _entryBaseline.Entries) _entryTarget[row.Id] = row.Allocated; }
            _entryTarget[id] = delta > 0 ? current + 1 : current - 1; _entryPreview = null;
            if (!HasEntryDraft) { ClearEntryDraft(); _message = UiText.Get(UiTextIds.UI_PET_0145); RefreshFields(); return; }
            int revision = ++_entryPreviewVersion; ulong pet = _selectedPetId;
            _message = UiText.Get(UiTextIds.UI_PET_0146); RefreshFields();
            _client.PreviewEntries(pet, _entryBaseline.StateVersion, _entryBaseline.ConfigVersion, new Dictionary<uint, uint>(_entryTarget),
                (preview, error) =>
                {
                    if (_disposed || revision != _entryPreviewVersion || pet != _selectedPetId) return;
                    _entryPreview = preview; _message = error ?? UiText.Get(UiTextIds.UI_PET_0147); RefreshFields();
                });
        }

        private void SaveEntryDraft()
        {
            if (!CanWrite || _entrySaving || EntryState == null || _client.HasPendingPresetSwitch(_selectedPetId)) return;
            bool retry = _client.HasPendingEntries(_selectedPetId);
            if (!retry && (!HasEntryDraft || EntryConflict || _entryPreview == null)) return;
            var baseline = _entryBaseline ?? EntryState; ulong pet = _selectedPetId;
            _entrySaving = true; _message = UiText.Get(UiTextIds.UI_PET_0148); RefreshFields();
            _client.SaveEntries(pet, baseline.StateVersion, baseline.ConfigVersion, new Dictionary<uint, uint>(_entryTarget),
                (success, authority, error) =>
                {
                    if (_disposed || pet != _selectedPetId) return;
                    _entrySaving = false;
                    if (success) { ClearEntryDraft(); _message = UiText.Get(UiTextIds.UI_PET_0149); }
                    else _message = error ?? UiText.Get(UiTextIds.UI_PET_0150);
                    Render();
                });
        }

        private void RefreshEntryFields()
        {
            if (_page != PetCultivationPage.EntryPoints || EntryState == null) return;
            ulong used = EntryUsed;
            if (_entryBudget != null)
                _entryBudget.text = UiText.Format(UiTextIds.UI_PET_0151,EntryState.TotalPoints,used,(used <= EntryState.TotalPoints ? EntryState.TotalPoints - used : 0));
            foreach (var row in _entryRows)
            {
                uint value = EntryTarget(row.Data.Id);
                row.Value.text = value.ToString();
                row.Minus.interactable = EntryEditable && value > 0;
                row.Plus.interactable = EntryEditable && value < row.Data.Cap && used < EntryState.TotalPoints;
                var preview = (_entryPreview ?? (!HasEntryDraft ? EntryState : null))?.Entries.FirstOrDefault(e => e.Id == row.Data.Id);
                row.Benefit.text = row.Data.Cap == 0 ? UiText.Get(UiTextIds.UI_GUILD_0378) : preview == null ? UiText.Get(UiTextIds.UI_PET_0152) :
                    $"+{preview.EffectiveBps / 100f:0.##}{(row.Data.Channel == 5 || row.Data.Channel == 6 || row.Data.Channel >= 8 ? UiText.Get(UiTextIds.UI_PET_0153) : "%")}";
            }
            bool pendingSwitch = _client?.HasPendingPresetSwitch(_selectedPetId) == true;
            for (int i = 0; i < _entryPresetButtons.Count; i++)
                _entryPresetButtons[i].interactable = CanChangeEntryPreset && !pendingSwitch && ActiveEntryPresetSlot != (uint)(i + 1);
            if (_entryTagButton != null) _entryTagButton.interactable = CanChangeEntryPreset;
            if (_entryClearAll != null) _entryClearAll.interactable = CanClearEntries;
            if (_save != null)
            {
                bool saveReady = CanWrite && !_entrySaving && !pendingSwitch && (_client.HasPendingEntries(_selectedPetId) || (HasEntryDraft && !EntryConflict && _entryPreview != null));
                _save.interactable = saveReady;
                SyncSaveButtonStyle(_save, saveReady);
            }
            if (_discard != null) _discard.interactable = CanWrite && !_entrySaving && !_client.HasPendingEntries(_selectedPetId) && (HasEntryDraft || EntryConflict);
            if (pendingSwitch && CanChangeEntryPreset && _status != null) _status.text = UiText.Get(UiTextIds.UI_PET_0154);
            else if (EntryConflict && !BattleLocked && _status != null) _status.text = UiText.Get(UiTextIds.UI_PET_0155);
        }
    }
}
