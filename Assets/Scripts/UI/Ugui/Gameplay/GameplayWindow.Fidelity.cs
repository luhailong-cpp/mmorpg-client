using System;
using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Game.PlayerFeatures;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Gameplay.GameplayUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>Native coordinates from the approved designs, with live protocol data and real scrolling controls.</summary>
    public sealed partial class GameplayWindow
    {
        private const float NativeWidth = 1932, NativeHeight = 814;
        private const string NativeRoot = "UI/Ugui/GameplayFidelity20261016/";
        private readonly Image _nativeFrame, _nativeTitle;
        private float _bagScroll = 1, _missionScroll = 1, _activityScroll = 1;
        private bool _missionFilterMenu, _bagTools, _activityTools;
        private uint _activityDetails;
        private const int ExactBagPageSize = 20;
        // The approved fourth row is compact (80px); occupied icons fit inside it.
        private static readonly float[] ExactBagY = { 174, 320, 464, 608 };
        private static readonly float[] ExactBagH = { 138, 136, 135, 80 };

        private const string TeamCommonRoot = "UI/Ugui/TeamStyleCommon/";
        private static Sprite NativeSprite(string key)
        {
            string teamKey = key switch
            {
                "inventory-frame" or "quests-frame" or "activities-frame" => "win_frame_9slice",
                "bag-slot" => "win_slot_normal",
                "bag-slot-selected" => "win_slot_selected",
                "bag-tab-selected" or "bag-button-primary" or "mission-tab-selected" or "mission-button-primary"
                    or "activity-tab-selected" or "activity-button-primary" or "activity-nav-selected" or "activity-button" => "win_btn_primary",
                "bag-tab-normal" or "bag-button-normal" or "bag-sort" or "mission-tab" or "mission-button-normal"
                    or "activity-tab" or "activity-button-normal" or "activity-calendar-button" or "activity-nav" => "win_btn_secondary",
                "mission-row-selected" or "activity-card-selected" => "win_card_selected_9slice",
                "mission-row" or "mission-row-normal" or "activity-card" or "inner-card" => "win_card_9slice",
                "bag-item-badge" or "mission-badge" => "win_section_header",
                "input-field" => "win_input_field",
                "close-button" => "win_close_btn",
                _ => null
            };
            if (teamKey != null)
            {
                var ts = QdaoUguiTheme.LoadSprite(TeamCommonRoot + teamKey);
                if (ts != null) return ts;
            }
            return QdaoUguiTheme.RequireSprite(NativeRoot + key);
        }

        private static Image NativeArt(UnityEngine.Transform parent, string key, float x, float y, float w, float h)
        {
            var sp = NativeSprite(key);
            var img = QdaoUguiFactory.CreateImage(key, parent, x, y, w, h, sp);
            if (sp != null && sp.border.sqrMagnitude > 0f)
            {
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 1f;
            }
            return img;
        }

        private static TextMeshProUGUI NativeText(UnityEngine.Transform parent, string value,
            float x, float y, float w, float h, float size = 28, Color? color = null,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft, bool wrap = false,
            uint letteringTextId = UiTextIds.None)
        {
            var t = Text(parent, value, x, y, w, h, size, color, wrap, alignment);
            t.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            ApplyOriginalLettering(parent, t, letteringTextId, x, y, w, h, size, color ?? Ink, alignment);
            return t;
        }

        private static Button NativeHit(UnityEngine.Transform parent, string name, string label,
            float x, float y, float w, float h, Action click, bool enabled = true, float font = 29, Color? color = null,
            uint letteringTextId = UiTextIds.None)
        {
            var b = QdaoUguiFactory.CreateHitButton(name, parent, x, y, w, h);
            b.navigation = new Navigation { mode = Navigation.Mode.Automatic }; b.interactable = enabled;
            if (click != null) b.onClick.AddListener(() => click());
            if (!string.IsNullOrEmpty(label)) NativeText(b.transform, label, 4, 0, w - 8, h, font, color, TextAlignmentOptions.Center, letteringTextId: letteringTextId);
            return b;
        }

        private static Button NativeButton(UnityEngine.Transform parent, string name, string label, string skin,
            float x, float y, float w, float h, Action click, bool enabled = true, float font = 29, bool jade = false,
            uint letteringTextId = UiTextIds.None)
        {
            var sp = NativeSprite(skin);
            var b = QdaoUguiFactory.CreateArtButton(name, parent, x, y, w, h, sp, out var image);
            if (sp != null && sp.border.sqrMagnitude > 0f)
            {
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 1f;
            }
            if (skin == "bag-slot-selected") InventorySelectedLightControl.Apply(image);
            b.navigation = new Navigation { mode = Navigation.Mode.Automatic }; b.interactable = enabled;
            var c = b.colors; c.selectedColor = Color.white; c.highlightedColor = new Color(1, .97f, .90f); c.disabledColor = Color.white; b.colors = c;
            if (click != null) b.onClick.AddListener(() => click());
            if (!string.IsNullOrEmpty(label))
            {
                var text = NativeText(b.transform, label, 10, 0, w - 20, h, font, jade ? Cream : Ink, TextAlignmentOptions.Center, letteringTextId: letteringTextId);
                if (!enabled) text.color = jade ? new Color(Cream.r, Cream.g, Cream.b, .65f) : Muted;
            }
            return b;
        }

        private static RectTransform NativeScroll(UnityEngine.Transform parent, string name, float x, float y,
            float width, float height, float contentHeight, float position, Action<float> changed,
            bool horizontal = false, float contentWidth = 0)
        {
            var view = QdaoUguiFactory.CreateRect(name, parent, x, y, width, height);
            var hit = view.gameObject.AddComponent<Image>(); hit.color = new Color(1, 1, 1, .001f); hit.raycastTarget = true;
            view.gameObject.AddComponent<RectMask2D>();
            var content = QdaoUguiFactory.CreateRect(name + "Content", view, 0, 0,
                horizontal ? Math.Max(width, contentWidth) : width, Math.Max(height, contentHeight));
            var scroll = view.gameObject.AddComponent<ScrollRect>(); scroll.viewport = view; scroll.content = content;
            scroll.horizontal = horizontal; scroll.vertical = !horizontal; scroll.inertia = false;
            scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = horizontal ? 120 : 50;
            if (horizontal) scroll.horizontalNormalizedPosition = 1 - position; else scroll.verticalNormalizedPosition = position;
            scroll.onValueChanged.AddListener(v => changed(horizontal ? 1 - v.x : v.y));
            return content;
        }

        private static void NativeParagraph(UnityEngine.Transform parent, string value, float x, float y,
            float width, float height, float font = 26, Color? color = null)
        {
            var measure = NativeText(parent, value, 0, 0, width - 8, height, font, color, wrap: true);
            float actual = Math.Max(height, measure.GetPreferredValues(value, width - 8, float.PositiveInfinity).y + 8);
            float oneLine = measure.GetPreferredValues(UiText.Get(UiTextIds.UI_GAMEPLAY_0969), width - 8, float.PositiveInfinity).y;
            float advance = Math.Max(1, measure.GetPreferredValues(UiText.Get(UiTextIds.UI_GAMEPLAY_0970), width - 8, float.PositiveInfinity).y - oneLine);
            int visibleLines = Math.Max(1, Mathf.FloorToInt((height - oneLine) / advance) + 1);
            float viewportHeight = Math.Min(height, oneLine + (visibleLines - 1) * advance);
            measure.gameObject.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(measure.gameObject); else UnityEngine.Object.DestroyImmediate(measure.gameObject);
            var content = NativeScroll(parent, "DescriptionScroll", x, y, width, viewportHeight, actual, 1, _ => { });
            NativeText(content, value, 0, 0, width - 8, actual, font, color, wrap: true);
        }

        private void NativeStatus(string value, float x, float y, float width, bool error = false)
            => NativeText(_body, value, x, y, width, 35, 23, error ? QdaoUguiTheme.Html("#9A442D") : Muted);

        private void RenderBag()
        {
            // 左右双栏金线宣纸内框 + 中轴金丝竖线 + 底部货币胶囊槽（1:1 还原 inventory-frame 内层结构）
            NativeArt(_body, "inner-card", 164f, 166f, 1010f, 594f).raycastTarget = false;
            NativeArt(_body, "inner-card", 1216f, 92f, 566f, 668f).raycastTarget = false;
            QdaoUguiFactory.CreateImage("BagColumnRule", _body, 1195f, 96f, 1.5f, 660f, null, false).color = TeamStyle.QdaoTeamWindowShell.HairlineGold;

            // Keep approved primary categories. Protocol has no potion/material taxonomy.
            uint[] filterIds = { UiTextIds.UI_BATTLE_0091, UiTextIds.UI_ATTRIBUTE_0064, UiTextIds.UI_GAMEPLAY_0971, UiTextIds.UI_GAMEPLAY_0972 };
            for (int i = 0; i < filterIds.Length; ++i)
            {
                int f = i; bool selected = i < 2 && _bagFilter == i;
                NativeButton(_body, "BagCategory_" + i, UiText.Get(filterIds[i]), selected ? "bag-tab-selected" : "bag-tab-normal",
                    new float[]{190,444,684,924}[i], 93, new float[]{254,240,240,237}[i], 65,
                    () => { _bagFilter = f; _bagPage = 0; _bagScroll = 1; Render(); }, i < 2, 32, selected, letteringTextId: filterIds[i]);
            }
            NativeArt(_body, "input-field", 196f, 706f, 212f, 44f).raycastTarget = false;
            var coinSp = QdaoUguiTheme.TryLoadSprite("UI/Ugui/TeamStyleCommon/Icons/icon_drop_coin_v5");
            if (coinSp != null) QdaoUguiFactory.CreateImage("BagSilverCoinIcon", _body, 206f, 712f, 32f, 32f, coinSp, false).preserveAspect = true;
            NativeArt(_body, "input-field", 498f, 706f, 168f, 44f).raycastTarget = false;
            var jadeSp = QdaoUguiTheme.TryLoadSprite("UI/Ugui/TeamStyleCommon/Icons/icon_drop_crystal_v5");
            if (jadeSp != null) QdaoUguiFactory.CreateImage("BagJadeCoinIcon", _body, 508f, 712f, 32f, 32f, jadeSp, false).preserveAspect = true;
            for (int i = 0; i < 2; ++i)
            {
                string amount = _bag?.Currency != null && i < _bag.Currency.Values.Count ? _bag.Currency.Values[i].ToString("N0") : "—";
                NativeText(_body, amount, i == 0 ? 248 : 548, 706, i == 0 ? 148 : 108, 44, 25);
            }
            if (_bag?.Currency != null && _bag.Currency.Values.Count > PlayerFeaturesClient.BindGoldCurrencyIndex)
            {
                NativeArt(_body, "input-field", 684f, 706f, 142f, 44f).raycastTarget = false;
                var bindGoldSprite = SeasonEconomyUiArt.LoadBindGoldIcon();
                if (bindGoldSprite != null)
                {
                    var bindIcon = QdaoUguiFactory.CreateImage("BagBindGoldIcon", _body, 694, 713, 30, 30, bindGoldSprite, false);
                    bindIcon.preserveAspect = true;
                }
                string bindAmount = _bag.Currency.Values[PlayerFeaturesClient.BindGoldCurrencyIndex].ToString("N0");
                var bindLabel = NativeText(_body, bindAmount, 728, 706, 92, 44, 23);
                bindLabel.name = "BagBindGoldAmount";
                bindLabel.enableAutoSizing = true;
                bindLabel.fontSizeMin = 16;
                bindLabel.fontSizeMax = 23;
            }
            NativeArt(_body, "inner-card", 832f, 706f, 166f, 44f).raycastTarget = false;
            NativeButton(_body, "SortBag", _sorting ? UiText.Get(UiTextIds.UI_GAMEPLAY_0973) : UiText.Get(UiTextIds.UI_GAMEPLAY_0974), "bag-sort", 1005, 700, 158, 54,
                () => SortRequested?.Invoke(), !_bagLoading && !_sorting && !_equipBusy && _bag?.Layout != null && _bag.Layout.CanSort && _bag.Layout.BagType == 0, 30,
                letteringTextId: _sorting ? UiTextIds.None : UiTextIds.UI_GAMEPLAY_0974);
            // B3 背包/仓库切换与仓库扩容入口。加几格、多少灵石随仓库快照下发，价格 0 = 已到上限或当前不卖；渠道不允许付费时也不展示。
            bool isWarehouse = _bagType == 1u;
            NativeButton(_body, "ToggleWarehouseBag", isWarehouse ? UiText.Get(UiTextIds.UI_GAMEPLAY_0975) : UiText.Get(UiTextIds.UI_GAMEPLAY_0976), "bag-tab-normal", 1172, 700, 118, 54,
                () =>
                {
                    _bagType = isWarehouse ? 0u : 1u;
                    _bagPage = 0;
                    BagRequested?.Invoke(_bagType);
                    Render();
                }, !_bagLoading, 24);
            ulong expandPrice = _bag?.NextExpandPriceDiamond ?? 0ul;
            if (isWarehouse && expandPrice != 0ul && MmorpgClient.Game.RewardedAd.ClientDistributionPolicy.Current.IapEnabled)
            {
                uint capturedCap = _bag.Layout?.Capacity ?? 0u;
                var expandBtn = NativeButton(_body, "ExpandWarehouseBtn", UiText.Format(UiTextIds.UI_GAMEPLAY_0977, _bag.NextExpandSlots, expandPrice), "bag-button-primary", 1298, 700, 260, 54,
                    () => WarehouseExpandRequested?.Invoke(capturedCap, expandPrice), !_bagLoading, 20);
                var expIcon = AppearanceUiArt.LoadWarehouseExpandIcon();
                if (expIcon != null)
                {
                    var img = QdaoUguiFactory.CreateImage("WarehouseExpandIcon", expandBtn.transform, 6, 9, 36, 36, expIcon);
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                }
            }
            var worn = EquipBagModel.Slots(_equipment);
            var items = _bag?.Items.GroupBy(i => i.ItemId).ToDictionary(g => g.Key, g => g.First()) ?? new Dictionary<ulong, BagItemInfo>();
            var slots = _bag?.Layout?.Slots.OrderBy(s => s.Slot).Where(s => items.ContainsKey(s.ItemId)).ToList() ?? new List<BagSlotInfo>();
            bool filtered = _bagFilter != 0 || !string.IsNullOrWhiteSpace(_query);
            Func<BagItemInfo, bool> matches = item => string.IsNullOrWhiteSpace(_query) || ItemName(item).IndexOf(_query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0 || item.ConfigId.ToString().Contains(_query.Trim());
            var visible = slots.Where(s => matches(items[s.ItemId]) && (_bagFilter == 0 || (_bagFilter == 1 ? items[s.ItemId].EquipKind != 0 : _bagFilter == 2 && items[s.ItemId].EquipKind == 0))).ToList();
            var wornVisible = worn.Where(v => v.Item == null ? string.IsNullOrWhiteSpace(_query) : matches(v.Item)).ToList();
            int count = _bagFilter == 3 ? wornVisible.Count : filtered ? visible.Count : (int)Math.Min(_bag?.Layout?.Capacity ?? 0, int.MaxValue);
            _bagPage = Mathf.Clamp(_bagPage, 0, Math.Max(0, (count - 1) / ExactBagPageSize));
            ulong selectedId = EquipBagModel.ResolveSelection(_selectedItem, worn, visible.Select(s => s.ItemId), out bool selectedWorn);
            if (_bagFilter == 3 && !wornVisible.Any(v => v.Item != null && v.Item.ItemId == selectedId))
            { selectedId = wornVisible.Where(v => v.Item != null).Select(v => v.Item.ItemId).FirstOrDefault(); selectedWorn = true; }
            var bySlot = slots.GroupBy(s => s.Slot).ToDictionary(g => g.Key, g => g.First());
            // Page controls keep every server slot reachable without cutting a populated row.
            var content = NativeScroll(_body, "BagScroll", 178, 174, 981, 514, 514, 1, _ => { });
            content.GetComponentInParent<ScrollRect>().vertical = false;
            int first = _bagPage * ExactBagPageSize;
            for (int cell = 0; cell < Math.Min(ExactBagPageSize, count - first); ++cell)
            {
                int index = first + cell, row = cell / 5;
                BagSlotInfo slot = _bagFilter == 3 ? null : filtered ? visible[index] : bySlot.TryGetValue((uint)index, out var found) ? found : null;
                BagItemInfo item = _bagFilter == 3 ? wornVisible[index].Item : slot != null ? items[slot.ItemId] : null;
                ulong id = item?.ItemId ?? 0; bool selected = id != 0 && selectedId == id;
                float h = ExactBagH[row];
                var button = NativeButton(content, _bagFilter == 3 ? "EquipSlot_" + wornVisible[index].Slot : "BagSlot_" + (slot?.Slot ?? (uint)index), "",
                    selected ? "bag-slot-selected" : "bag-slot", cell % 5 * 196, ExactBagY[row] - 174, 190, h,
                    () => { if (id != 0) { _selectedItem = id; Render(); } });
                if (item == null)
                {
                    button.interactable = false; var colors = button.colors; colors.disabledColor = Color.white; button.colors = colors;
                    if (_bagFilter == 3) NativeText(button.transform, wornVisible[index].Name, 12, 8, 166, h - 16, 26, Muted, TextAlignmentOptions.Center);
                    continue;
                }
                float icon = row == 3 ? 68 : 126;
                ItemIcon(button.transform, item.IconKey, (190 - icon) / 2, 4, icon);
                NativeText(button.transform, item.Count > 1 ? item.Count.ToString() : "", 108, h - 37, 66, 34, 25, Ink, TextAlignmentOptions.MidlineRight);
            }
            NativeText(_body, _bagFilter == 3 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0978) + wornVisible.Count(v => v.Item != null) : UiText.Format(UiTextIds.UI_GAMEPLAY_0979,slots.Count,_bag?.Layout?.Capacity.ToString() ?? "—"), 836, 706, 158, 44, 23, Ink, TextAlignmentOptions.Center);
            string state = !string.IsNullOrEmpty(_bagError) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0961) : _bagLoading ? UiText.Get(UiTextIds.UI_GAMEPLAY_0980) :
                !string.IsNullOrEmpty(_equipError) ? _equipError : _equipBusy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0351) : _equipmentNotice;
            if (string.IsNullOrEmpty(state))
            {
                if (_bagFilter == 3 && _equipment?.Layout == null) NativeStatus(_equipLoading ? UiText.Get(UiTextIds.UI_GAMEPLAY_0718) : UiText.Get(UiTextIds.UI_GAMEPLAY_0981), 434, 400, 640);
                else if (_bag?.Layout == null && _bagFilter != 3) NativeStatus(UiText.Get(UiTextIds.UI_GAMEPLAY_0982), 434, 400, 640);
                else if (filtered && count == 0) NativeStatus(UiText.Get(UiTextIds.UI_GAMEPLAY_0983), 400, 400, 640);
                else if (slots.Count == 0 && _bagFilter != 3) NativeStatus(UiText.Get(UiTextIds.UI_GAMEPLAY_0984), 310, 400, 780);
            }
            BagItemInfo chosen = selectedWorn ? EquipBagModel.FindWorn(worn, selectedId) : items.TryGetValue(selectedId, out var held) ? held : null;
            if (!_bagTools) RenderExactBagTools(count);
            RenderNativeItem(chosen, selectedWorn);
            if (!string.IsNullOrEmpty(state)) NativeStatus(state, 1260, 622, 474, !string.IsNullOrEmpty(_bagError) || !string.IsNullOrEmpty(_equipError));
            // 临时格快满 / 已满的提醒(服务端 bag-rule-policy-layering.md §6.6 (5)):别的状态都没有时占这一行,用醒目色。
            // 原图没有这一状态,位置沿用状态行,视觉验收另算。
            else if (TemporaryBagModel.BagPageNotice(_temporary) is string temporaryNotice)
                NativeStatus(temporaryNotice, 1260, 622, 474, true);
            if (_bagTools) RenderExactBagTools(count);
        }

        private void RenderExactBagTools(int count)
        {
            NativeButton(_body, "BagTools", UiText.Get(UiTextIds.UI_GAMEPLAY_0985), "bag-tab-normal", 1682, 206, 82, 36, () => { _bagTools = !_bagTools; Render(); }, font: 20);
            int pages = Math.Max(1, (count + ExactBagPageSize - 1) / ExactBagPageSize);
            if (pages > 1)
            {
                NativeButton(_body, "BagPreviousPage", "‹", "bag-tab-normal", 740, 710, 34, 36, () => { --_bagPage; Render(); }, _bagPage > 0, 24);
                NativeText(_body, $"{_bagPage + 1}/{pages}", 774, 710, 56, 36, 19, Muted, TextAlignmentOptions.Center);
                NativeButton(_body, "BagNextPage", "›", "bag-tab-normal", 968, 710, 34, 36, () => { ++_bagPage; Render(); }, _bagPage + 1 < pages, 24);
            }
            _search.gameObject.SetActive(_bagTools);
            if (!_bagTools) return;
            Art(_body, "content_panel", 1238, 208, 451, 363);
            NativeText(_body, UiText.Get(UiTextIds.UI_GAMEPLAY_0986), 1260, 218, 405, 36, 28);
            NativeButton(_body, "RefreshBag", UiText.Get(UiTextIds.UI_BATTLE_0456), "bag-tab-normal", 1260, 302, 187, 47, Refresh, !_bagLoading && !_sorting && !_equipBusy, 23);
            NativeButton(_body, "WornEquipment", UiText.Get(UiTextIds.UI_GAMEPLAY_0337), "bag-tab-normal", 1460, 302, 187, 47, () => { _bagFilter = 3; _bagPage = 0; _bagTools = false; Render(); }, font: 23);
            NativeButton(_body, "OtherItems", UiText.Get(UiTextIds.UI_GAMEPLAY_0987), "bag-tab-normal", 1260, 355, 187, 47, () => { _bagFilter = 2; _bagPage = 0; _bagTools = false; Render(); }, font: 23);
            // 临时格入口(原图没有这一格,沿用工具栏的按钮皮肤,视觉验收另算):标题带占用,打开面板逐件或全部取回。
            NativeButton(_body, "TemporaryBag", TemporaryBagModel.OccupancyText(_temporary), "bag-tab-normal", 1460, 355, 187, 47,
                () => { _bagTools = false; Render(); OpenTemporaryBag(); }, font: 19);
            NativeText(_body, UiText.Get(UiTextIds.UI_GAMEPLAY_0988), 1260, 416, 405, 38, 21, Muted);
            NativeButton(_body, "CloseBagTools", UiText.Get(UiTextIds.UI_BATTLE_0139), "bag-tab-normal", 1460, 480, 187, 47, () => { _bagTools = false; Render(); }, font: 23);
            NativeButton(_body, "OpenEquipmentOverview", UiText.Get(UiTextIds.UI_GAMEPLAY_0989), "bag-tab-selected", 1260, 480, 187, 47,
                () => EquipmentOverviewRequested?.Invoke(), font: 23, jade: true);
        }

        private void RenderNativeItem(BagItemInfo item, bool worn)
        {
            if (item == null)
            {
                TeamStyle.QdaoTeamWindowShell.CreateSlot(_body, "BagEmptyPreviewSlot", 1399f, 224f, 200f);
                var taijiWatermark = QdaoUguiTheme.TryLoadSprite("UI/Ugui/TeamStyleCommon/Icons/icon_hub_wuxing_v5");
                if (taijiWatermark != null)
                {
                    var wm = QdaoUguiFactory.CreateImage("BagEmptyTaijiWatermark", _body, 1435f, 260f, 128f, 128f, taijiWatermark, false);
                    wm.preserveAspect = true;
                    wm.color = new Color(1f, 1f, 1f, 0.35f);
                }
                QdaoUguiFactory.CreateImage("BagEmptyRule1", _body, 1260f, 456f, 478f, 1.5f, null, false).color = TeamStyle.QdaoTeamWindowShell.HairlineGold;
                NativeText(_body, UiText.Get(UiTextIds.UI_GAMEPLAY_0990), 1260, 495, 480, 65, 26, Muted, TextAlignmentOptions.Center);
                NativeButton(_body, "SellItem", UiText.Get(UiTextIds.UI_GAMEPLAY_0991), "bag-button-normal", 1235, 678, 210, 68, null, false, 30, letteringTextId: UiTextIds.UI_GAMEPLAY_0991);
                NativeButton(_body, "EquipActionEmpty", UiText.Get(UiTextIds.UI_ATTRIBUTE_0064), "bag-button-primary", 1459, 673, 308, 81, null, false, 34, true, letteringTextId: UiTextIds.UI_ATTRIBUTE_0064);
                return;
            }
            bool equipment = worn || item.EquipKind != 0;
            var panel = QdaoUguiFactory.CreateRect(equipment ? "GameplayEquipmentDetails" : "GameplayItemDetails", _body, 0, 0, NativeWidth, NativeHeight);
            var itemName = NativeText(panel, EquipDisplay.NameWithEnhance(ItemName(item), item.EnhanceLevel), 1256, 98, 508, 58, 38, Ink, TextAlignmentOptions.Center);
            itemName.name = "TooltipName"; itemName.enableAutoSizing = true; itemName.fontSizeMin = 24; itemName.fontSizeMax = 38;
            NativeArt(panel, "bag-item-badge", 1423, 160, 159, 40);
            NativeText(panel, equipment ? worn ? UiText.Get(UiTextIds.UI_GAMEPLAY_0337) : UiText.Get(UiTextIds.UI_GAMEPLAY_0992) : UiText.Get(UiTextIds.UI_GAMEPLAY_0993), 1423, 160, 159, 40, 24, Cream, TextAlignmentOptions.Center).name = "TooltipState";
            TeamStyle.QdaoTeamWindowShell.CreateSlot(panel, "BagItemPreviewSlot", 1378f, 214f, 254f, selected: true);
            ItemIcon(panel, item.IconKey, 1390, 226, 230);
            QdaoUguiFactory.CreateImage("BagDetailTopRule", panel, 1260f, 474f, 478f, 1.5f, null, false).color = TeamStyle.QdaoTeamWindowShell.HairlineGold;
            var lines = new List<EquipDetailLine>();
            if (equipment)
            {
                foreach (var line in EquipDisplay.LinesOf(item)) lines.Add(new EquipDetailLine(EquipDisplay.FormatLine(line), EquipUiStyle.TierColor(EquipDisplay.TierOf(line.Tier))));
                foreach (var v1 in EquipmentScreenModel.BagTooltipV1Lines(item)) lines.Add(new EquipDetailLine(v1.Text, V1LineColor(v1.Tone)));
                foreach (var socket in EquipDisplay.SocketsOf(item)) lines.Add(new EquipDetailLine(EquipDisplay.FormatSocketLine(socket), socket.GemConfigId != 0 && socket.Attr != null ? EquipUiSkin.Green : Muted));
            }
            else
            {
                lines.Add(new EquipDetailLine(UiText.Get(UiTextIds.UI_GAMEPLAY_0994) + item.Count, Ink));
                lines.Add(new EquipDetailLine(UiText.Get(UiTextIds.UI_GAMEPLAY_0995) + item.MaxStack, Ink));
                foreach (var v1 in EquipmentScreenModel.BagTooltipV1Lines(item)) lines.Add(new EquipDetailLine(v1.Text, V1LineColor(v1.Tone)));
            }
            // 押在还没结算的战斗里的数量(人物背包快照的 held_items):说明这几件为什么暂时交易不了。穿在身上的不在人物背包里,不标。
            string heldLine = worn ? null : EquipBagModel.HeldLine(_bag, item);
            if (heldLine != null) lines.Add(new EquipDetailLine(heldLine, Muted));
            bool hasNotice = !string.IsNullOrEmpty(_bagError) || _bagLoading || !string.IsNullOrEmpty(_equipError) || _equipBusy || !string.IsNullOrEmpty(_equipmentNotice)
                || TemporaryBagModel.BagPageNotice(_temporary) != null;
            float detailsHeight = hasNotice ? 132 : 178;
            var details = NativeScroll(panel, "ItemDetailsScroll", 1276, 482, 467, detailsHeight, detailsHeight, 1, _ => { });
            float y = 0;
            if (equipment)
            {
                NativeText(details, EquipBagModel.LevelRequirement(item), 12, y, 439, 39, 28,
                    EquipBagModel.LevelUnmet(item, _characterLevel) ? EquipUiStyle.Unmet : EquipUiStyle.TooltipText).name = "TooltipLevel";
                y += 39;
                NativeText(details, EquipBagModel.ClassRequirement(item), 12, y, 439, 39, 28, EquipUiStyle.TooltipText).name = "TooltipClass";
                y += 39;
            }
            for (int i = 0; i < lines.Count; ++i)
            {
                var line = NativeText(details, lines[i].Text, 12, y, 439, 39, 28, lines[i].Color, wrap: true);
                line.name = "TooltipLine_" + i;
                float height = Math.Max(39, line.GetPreferredValues(line.text, 439, float.PositiveInfinity).y + 5);
                line.rectTransform.sizeDelta = new Vector2(439, height); y += height;
            }
            if (!string.IsNullOrWhiteSpace(item.Description))
            {
                y += 10;
                var description = NativeText(details, item.Description, 12, y, 439, EquipUiStyle.TooltipDescMinH, 24, EquipUiStyle.TooltipText, wrap: true);
                description.name = "TooltipDescription";
                float height = Math.Max(EquipUiStyle.TooltipDescMinH, description.GetPreferredValues(description.text, 439, float.PositiveInfinity).y + 5);
                description.rectTransform.sizeDelta = new Vector2(439, height); y += height;
            }
            details.sizeDelta = new Vector2(467, Math.Max(detailsHeight, y + 12));
            if (equipment)
            {
                ulong id = item.ItemId;
                NativeButton(panel, "SellItem", UiText.Get(UiTextIds.UI_GAMEPLAY_0991), "bag-button-normal", 1235, 678, 210, 68, null, false, 30, letteringTextId: UiTextIds.UI_GAMEPLAY_0991);
                NativeButton(panel, "EquipMore", UiText.Get(UiTextIds.UI_ATTRIBUTE_0002), "bag-tab-normal", 1682, 248, 82, 36, () => OpenEquipmentActions(id), font: 20);
                NativeButton(panel, "EquipAction", worn ? UiText.Get(UiTextIds.UI_GAMEPLAY_0714) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0064), "bag-button-primary", 1459, 673, 308, 81,
                    () => { _equipmentNotice = null; if (worn) UnequipRequested?.Invoke(id); else EquipRequested?.Invoke(id); }, !_equipBusy && !_sorting, 34, true,
                    letteringTextId: worn ? UiTextIds.None : UiTextIds.UI_ATTRIBUTE_0064);
                NativeButton(panel, "EquipShare", UiText.Get(UiTextIds.UI_GAMEPLAY_0317), "bag-tab-normal", 1682, 162, 82, 36, () => { var current = FindEquipment(id); if (current != null) EquipmentShareRequested?.Invoke(current.Clone()); }, font: 20);
            }
            else
            {
                NativeButton(panel, "SellItem", UiText.Get(UiTextIds.UI_GAMEPLAY_0991), "bag-button-normal", 1235, 678, 210, 68, null, false, 32, letteringTextId: UiTextIds.UI_GAMEPLAY_0991);
                if (item.ConfigId == MmorpgClient.UI.Ugui.Skills.SkillCraftModels.SealedSkillBookConfigId &&
                    item.SealedSkillBook != null && item.ItemId != 0)
                {
                    ulong sealedId = item.ItemId;
                    var craftClient = MmorpgClient.Game.Skills.SkillCraftClient.Instance;
                    bool canUnsealNow = craftClient != null && !craftClient.IsBusy && !craftClient.HasPendingWrite;
                    NativeButton(panel, "UnsealSkillBookAction", UiText.Get(UiTextIds.UI_GAMEPLAY_0996), "bag-button-primary", 1459, 673, 308, 81, () =>
                    {
                        var client = MmorpgClient.Game.Skills.SkillCraftClient.Instance;
                        if (client?.State != null) client.UnsealBook(sealedId);
                        else MmorpgClient.UI.Ugui.Skills.SkillUiRoot.OpenCrafting();
                    }, canUnsealNow, 36, true);
                }
                else
                {
                    NativeButton(panel, "ItemActionUnavailable", UiText.Get(UiTextIds.UI_GAMEPLAY_0997), "bag-button-primary", 1459, 673, 308, 81, null, false, 32, true);
                }
            }
        }

        private static Color V1LineColor(EquipmentScreenModel.TooltipLineTone tone) => tone switch
        {
            EquipmentScreenModel.TooltipLineTone.Supreme => EquipUiSkin.Gold,
            EquipmentScreenModel.TooltipLineTone.Precious => EquipUiStyle.TierPink,
            EquipmentScreenModel.TooltipLineTone.Rare => EquipUiStyle.TierBlue,
            EquipmentScreenModel.TooltipLineTone.Muted => Muted,
            _ => Ink,
        };

        private void RenderMissions()
        {
            // 左右双栏金线宣纸内框 + 任务章节分隔金线（还原 quests-frame 原画分栏层次）
            NativeArt(_body, "inner-card", 156f, 164f, 624f, 592f).raycastTarget = false;
            NativeArt(_body, "inner-card", 802f, 98f, 980f, 662f).raycastTarget = false;
            QdaoUguiFactory.CreateImage("MissionColumnRule", _body, 790f, 100f, 1.5f, 656f, null, false).color = TeamStyle.QdaoTeamWindowShell.HairlineGold;

            bool available = _missionFilter == 3;
            NativeButton(_body, "AcceptedMissions", UiText.Get(UiTextIds.UI_GAMEPLAY_0998), available ? "mission-tab" : "mission-tab-selected", 191, 93, 267, 65,
                () => { _missionFilter = 0; _missionScroll = 1; Render(); }, font: 32, jade: !available, letteringTextId: UiTextIds.UI_GAMEPLAY_0998);
            NativeButton(_body, "AvailableMissions", UiText.Get(UiTextIds.UI_GAMEPLAY_0999), available ? "mission-tab-selected" : "mission-tab", 464, 93, 264, 65,
                () => { _missionFilter = 3; _missionScroll = 1; Render(); }, font: 32, jade: available, letteringTextId: UiTextIds.UI_GAMEPLAY_0999);
            NativeButton(_body, "RefreshMissions", UiText.Get(UiTextIds.UI_GAMEPLAY_1000), "mission-tab", 1608, 113, 136, 38, Refresh, !_missionLoading && !_missionActionBusy, 20);
            var list = _missions?.Missions.Where(m => (_missionFilter == 0 && (int)m.Status != 0) || (_missionFilter == 1 && (int)m.Status == 1) ||
                (_missionFilter == 2 && ((int)m.Status == 2 || (int)m.Status == 3)) || (_missionFilter == 3 && (int)m.Status == 0)).OrderBy(m => m.MissionId).ToList() ?? new List<PlayerMissionInfo>();
            if (!list.Any(m => MissionKey(m) == _selectedMission)) _selectedMission = list.Count == 0 ? 0 : MissionKey(list[0]);
            var rows = NativeScroll(_body, "MissionListScroll", 166, 171, 603, 494, list.Count * 101, _missionScroll, p => _missionScroll = p);
            for (int i = 0; i < list.Count; ++i)
            {
                var m = list[i]; bool selected = MissionKey(m) == _selectedMission;
                var row = NativeButton(rows, "Mission_" + m.Scope + "_" + m.MissionId, "", selected ? "mission-row-selected" : "mission-row", 0, i * 101, 603, 94,
                    () => { _selectedMission = MissionKey(m); _missionObjectiveScroll = 1; Render(); });
                NativeText(row.transform, UiText.Get(UiTextIds.UI_GAMEPLAY_0868), 23, 23, 103, 49, 29, Ink, TextAlignmentOptions.Center);
                NativeText(row.transform, MissionName(m), 149, 14, 283, 61, 33, Ink);
                NativeText(row.transform, _missionTracking.IsTracked(MissionKey(m)) ? UiText.Get(UiTextIds.UI_GAMEPLAY_1001) : MissionStatus(m.Status), 422, 26, selected ? 91 : 157, 41, 26, Muted, TextAlignmentOptions.MidlineRight);
                if (selected) NativeArt(row.transform, "mission-selected-circle", 521, 18, 64, 62).name = "MissionSelectionMark";
            }
            NativeArt(_body, "mission-row-selected", 184f, 688f, 276f, 50f).raycastTarget = false;
            NativeText(_body, UiText.Get(UiTextIds.UI_GAMEPLAY_1002) + list.Count, 198, 688, 248, 50, 25, Ink, TextAlignmentOptions.Center);
            string[] statuses = { UiText.Get(UiTextIds.UI_GAMEPLAY_1003), UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0121), UiText.Get(UiTextIds.UI_GAMEPLAY_1004), UiText.Get(UiTextIds.UI_GAMEPLAY_0866) };
            NativeButton(_body, "MissionFilterMenu", UiText.Get(UiTextIds.UI_GAMEPLAY_1005) + statuses[_missionFilter], "mission-tab", 1467, 113, 133, 36,
                () => { _missionFilterMenu = !_missionFilterMenu; Render(); }, font: 20);
            if (_missionFilterMenu)
                for (int i = 0; i < statuses.Length; ++i)
                {
                    int filter = i;
                    NativeButton(_body, "MissionStatusFilter_" + i, statuses[i], _missionFilter == i ? "mission-tab-selected" : "mission-tab",
                        1467, 155 + i * 53, 270, 53, () => { _missionFilter = filter; _missionFilterMenu = false; _missionScroll = 1; Render(); }, font: 26, jade: _missionFilter == i);
                }
            if (list.Count == 0) NativeStatus(_missionLoading ? UiText.Get(UiTextIds.UI_GAMEPLAY_1006) : !string.IsNullOrEmpty(_missionError) ? UiText.Get(UiTextIds.UI_GAMEPLAY_1007) : UiText.Get(UiTextIds.UI_GAMEPLAY_1008), 207, 377, 540);
            var detail = list.FirstOrDefault(m => MissionKey(m) == _selectedMission);
            if (detail == null) return;
            var missionName = NativeText(_body, MissionName(detail), 841, 111, 740, 76, 46);
            missionName.enableAutoSizing = true; missionName.fontSizeMin = 30; missionName.fontSizeMax = 46;
            float badgeX = Math.Max(1106, Math.Min(1618, 841 + missionName.GetPreferredValues(MissionName(detail)).x + 24));
            NativeArt(_body, "mission-badge", badgeX, 127, 132, 48);
            var badgeText = NativeText(_body, MissionStatus(detail.Status), badgeX + 14, 129, 104, 44, 19, Cream, TextAlignmentOptions.Center);
            badgeText.enableAutoSizing = true; badgeText.fontSizeMin = 14; badgeText.fontSizeMax = 19;
            QdaoUguiFactory.CreateImage("MissionDescTopRule", _body, 842f, 192f, 896f, 1.5f, null, false).color = TeamStyle.QdaoTeamWindowShell.HairlineGold;
            NativeParagraph(_body, string.IsNullOrWhiteSpace(detail.Description) ? UiText.Get(UiTextIds.UI_GAMEPLAY_1009) : UiText.ResolveServerText(detail.Description), 852, 202, 872, 85, 27, Ink);
            QdaoUguiFactory.CreateImage("MissionObjTopRule", _body, 842f, 329f, 896f, 1.5f, null, false).color = TeamStyle.QdaoTeamWindowShell.HairlineGold;
            QdaoUguiFactory.CreateImage("MissionRewardTopRule", _body, 842f, 503f, 896f, 1.5f, null, false).color = TeamStyle.QdaoTeamWindowShell.HairlineGold;
            NativeText(_body, UiText.Get(UiTextIds.UI_GAMEPLAY_1010), 861, 286, 301, 45, 33, letteringTextId: UiTextIds.UI_GAMEPLAY_1010);
            var objectives = NativeScroll(_body, "MissionObjectivesScroll", 854, 337, 872, 108, 108, _missionObjectiveScroll, p => _missionObjectiveScroll = p);
            float goalY = 0;
            for (int i = 0; i < detail.Objectives.Count; ++i)
            {
                var goal = detail.Objectives[i];
                var stateArt = EquipUiSkin.Art(objectives, goal.Completed ? "checkbox_on" : "checkbox_off", 12, goalY + 7, 32, 32, Gold);
                stateArt.name = "MissionObjectiveState_" + goal.ObjectiveIndex;
                var goalText = NativeText(objectives, string.IsNullOrWhiteSpace(goal.Description) ? UiText.Format(UiTextIds.UI_GAMEPLAY_1011,(ulong)goal.ObjectiveIndex + 1) : UiText.ResolveServerText(goal.Description), 70, goalY, 610, 54, 29, wrap: true);
                float goalHeight = Math.Max(54, goalText.GetPreferredValues(goalText.text, 610, float.PositiveInfinity).y + 6);
                goalText.rectTransform.sizeDelta = new Vector2(610, goalHeight);
                NativeText(objectives, goal.Target > 0 ? $"{goal.Progress}/{goal.Target}" : goal.Completed ? UiText.Get(UiTextIds.UI_GAMEPLAY_1004) : UiText.Get(UiTextIds.UI_GAMEPLAY_1012), 691, goalY, 166, 50, 28, Ink, TextAlignmentOptions.MidlineRight);
                goalY += goalHeight;
            }
            objectives.sizeDelta = new Vector2(872, Math.Max(108, goalY));
            objectives.GetComponentInParent<ScrollRect>().verticalNormalizedPosition = _missionObjectiveScroll;
            if (detail.Objectives.Count == 0) NativeText(objectives, UiText.Get(UiTextIds.UI_GAMEPLAY_1013), 20, 0, 820, 55, 27, Muted);
            NativeText(_body, UiText.Get(UiTextIds.UI_GAMEPLAY_1014), 862, 455, 300, 44, 33, letteringTextId: UiTextIds.UI_GAMEPLAY_1014);
            NativeText(_body, MissionRewardText(detail.RewardId), 871, 516, 860, 47, 28, Muted);
            string reason = !string.IsNullOrWhiteSpace(_missionError) ? _missionError : _missionActionBusy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0880) :
                !string.IsNullOrWhiteSpace(detail.UnavailableReason) ? UiText.ResolveServerText(detail.UnavailableReason) : detail.CanClaim ? UiText.Get(UiTextIds.UI_GAMEPLAY_1017) : detail.CanAccept ? UiText.Get(UiTextIds.UI_GAMEPLAY_1018) : UiText.Get(UiTextIds.UI_GAMEPLAY_1019);
            NativeParagraph(_body, reason, 873, 573, 603, 79, 25, !string.IsNullOrWhiteSpace(_missionError) ? QdaoUguiTheme.Html("#9A442D") : Muted);
            bool tracked = _missionTracking.IsTracked(MissionKey(detail));
            var tracking = NativeHit(_body, "TrackMission", "", 858, 687, 210, 50,
                () => { _missionTracking.Toggle(detail); TrackingChanged?.Invoke(tracked ? null : detail); Render(); }, (int)detail.Status == 1 || (int)detail.Status == 3 || tracked);
            EquipUiSkin.Art(tracking.transform, tracked ? "checkbox_on" : "checkbox_off", 0, 0, 44, 44, Gold).name = "AutoTrackState";
            NativeText(tracking.transform, tracked ? UiText.Get(UiTextIds.UI_GAMEPLAY_1020) : UiText.Get(UiTextIds.UI_GAMEPLAY_1021), 60, 0, 150, 44, 31, letteringTextId: tracked ? UiTextIds.None : UiTextIds.UI_GAMEPLAY_1021);
            NativeButton(_body, "MissionMap", UiText.Get(UiTextIds.UI_GAMEPLAY_1022), "mission-button-normal", 1190, 678, 264, 71, null, false, 32, letteringTextId: UiTextIds.UI_GAMEPLAY_1022);
            bool claim = detail.CanClaim || (int)detail.Status == 3;
            bool action = claim || detail.CanAccept || (int)detail.Status == 0;
            NativeButton(_body, "MissionAction", _missionActionBusy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0166) : claim ? UiText.Get(UiTextIds.UI_GAMEPLAY_0908) : action ? UiText.Get(UiTextIds.UI_GAMEPLAY_1023) : UiText.Get(UiTextIds.UI_GAMEPLAY_1024), "mission-button-primary", 1462, 672, 316, 82,
                () => { if (claim) MissionClaimRequested?.Invoke(detail.Scope, detail.MissionId); else MissionAcceptRequested?.Invoke(detail.Scope, detail.MissionId); },
                action && !_missionActionBusy && !_missionLoading && (claim ? detail.CanClaim : detail.CanAccept), 36, true,
                letteringTextId: !_missionActionBusy && !claim && !action ? UiTextIds.UI_GAMEPLAY_1024 : UiTextIds.None);
        }

        // 奖励内容查客户端自己的奖励表；表里没有这一行时只说明完成后发放。
        private static string MissionRewardText(uint rewardId)
        {
            if (rewardId == 0) return UiText.Get(UiTextIds.UI_GAMEPLAY_1015);
            var reward = MmorpgClient.Table.RewardTableManager.Instance.FindById(rewardId);
            return reward == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_1016) : string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR),
                reward.Reward.Where(r => r.RewardCount > 0).Select(r => MmorpgClient.Game.SpiritShop.SpiritShopModels.ResolveItemName(r.RewardItem) + "×" + r.RewardCount));
        }

    }
}
