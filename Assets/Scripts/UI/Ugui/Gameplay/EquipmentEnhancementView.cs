using System;
using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Game.PlayerFeatures;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>总装备窗口的强化页。只呈现业务快照，选择、状态订阅和生命周期由窗口管理。</summary>
    public static class EquipmentEnhancementView
    {
        private const float PanelTop = 330;
        private const float PanelHeight = 1000;
        private const float ListRowHeight = 174;

        public static void Render(RectTransform parent, PlayerFeaturesClient client, EquipForgeUiState forge,
            Action<ulong> selectItem, bool blocked,
            Action<ulong> onRequestEnhanceBindConfirm = null,
            Action<ulong> onOpenUnseal = null,
            Action<ulong> onOpenInherit = null,
            Action<ulong> onOpenUpgradeTier = null,
            Action onOpenRefineTalismanShop = null)
        {
            var candidates = Candidates(client);
            var view = forge?.View ?? EquipForgeView.Closed;
            var selected = candidates.FirstOrDefault(item => item.ItemId == view.ItemId);
            var left = EquipmentUiArt.Panel(parent, "EnhancementInventory", 150, PanelTop, 1120, PanelHeight).transform;
            var center = EquipmentUiArt.Panel(parent, "EnhancementSelected", 1310, PanelTop, 1060, PanelHeight).transform;
            var right = EquipmentUiArt.Panel(parent, "EnhancementPreview", 2410, PanelTop, 1406, PanelHeight).transform;

            RenderCandidates(left, client, candidates, selected?.ItemId ?? 0, selectItem);
            RenderSelected(center, selected, view, candidates, blocked, onOpenUnseal, onOpenInherit, onOpenUpgradeTier);
            RenderPreview(right, selected, view);

            bool writeBlocked = WriteBlocked(client, blocked);
            bool canEnhance = selected != null && view.Stage == EquipForgeStage.Ready
                && view.EnhanceButton.Enabled && !writeBlocked;
            bool willBindOnEnhance = selected != null && view.HasNextLevel && selected.EnhanceNext?.WillBindOnEnhance == true;
            bool pityGuaranteed = selected != null && view.Stage == EquipForgeStage.Ready
                && view.HasNextLevel && selected.EnhanceNext?.PityGuaranteedNext == true;
            bool highEnhanceUnlocked = EquipBagModel.IsHighEnhanceUnlocked(
                client?.Equipment, client?.CharacterBag, client?.EquipmentMaterialReward);
            bool showBuyRefineTalisman = selected != null && view.Stage == EquipForgeStage.Ready
                && view.HasNextLevel
                && EquipBagModel.NeedsRefineTalisman(selected, client?.CharacterBag, highEnhanceUnlocked)
                && onOpenRefineTalismanShop != null;
            EquipmentUiArt.Button(parent, "EnhancementRefresh", UiText.Get(UiTextIds.UI_BATTLE_0456), 150, 1350, 420,
                () => forge?.Refresh(), enabled: forge != null && view.RefreshButton.Enabled);
            if (showBuyRefineTalisman)
            {
                EquipmentUiArt.Button(parent, "EnhancementBuyRefineTalisman", UiText.Get(UiTextIds.UI_GAMEPLAY_0814), 2640, 1350, 480,
                    onOpenRefineTalismanShop, primary: false, enabled: !writeBlocked);
            }
            string commitLabel = willBindOnEnhance
                ? UiText.Get(UiTextIds.UI_GAMEPLAY_0410)
                : (pityGuaranteed ? view.EnhanceButton.Label + UiText.Get(UiTextIds.UI_GAMEPLAY_0411) : view.EnhanceButton.Label);
            var commitBtn = EquipmentUiArt.Button(parent, "EnhancementCommit", commitLabel, 3216, 1350, 600,
                () =>
                {
                    // 控件创建后状态仍可能改变；业务层会再次校验，窗口也不把旧选择发给新目标。
                    if (selected == null || forge == null || forge.TargetItemId != selected.ItemId || WriteBlocked(client, blocked))
                        return;
                    if (willBindOnEnhance && onRequestEnhanceBindConfirm != null)
                        onRequestEnhanceBindConfirm(selected.ItemId);
                    else
                        forge.Enhance();
                }, primary: true, enabled: canEnhance);
            if (pityGuaranteed)
            {
                var goldSprite = SeasonEconomyUiArt.LoadControl("btn_primary_gold");
                var commitImg = commitBtn.GetComponent<Image>();
                if (goldSprite != null && commitImg != null)
                {
                    SeasonEconomyUiArt.ApplyHorizontalSlice(commitImg, goldSprite, 140f);
                    var commitText = commitBtn.GetComponentInChildren<TMPro.TMP_Text>();
                    if (commitText != null) commitText.color = SeasonEconomyUiArt.GoldButtonInk;
                }
            }

            string status = WriteBlockReason(client, blocked);
            if (status.Length == 0) status = view.StatusText;
            if (status.Length == 0 && selected != null && !view.EnhanceButton.Enabled) status = view.EnhanceButton.Hint;
            if (status.Length == 0 && view.Stage != EquipForgeStage.Ready && view.Stage != EquipForgeStage.Closed)
                status = view.StageText;
            EquipmentUiArt.Label(parent, "EnhancementStatus", status, 620, 1356, showBuyRefineTalisman ? 1980 : 2500, 126, 42, true);
        }

        private static List<BagItemInfo> Candidates(PlayerFeaturesClient client)
        {
            var result = new List<BagItemInfo>();
            var seen = new HashSet<ulong>();
            void Add(BagInfo bag)
            {
                if (bag == null) return;
                foreach (var item in bag.Items)
                    if (item.ItemId != 0 && seen.Add(item.ItemId) && item.Count != 0
                        && item.EquipProfile == 1 && item.EnhanceMaxLevel > 0) result.Add(item);
            }
            // 两份读取快照可能短暂重叠；与 Forge.FindTarget 使用同一份实例，不能混用其下一级字段。
            Add(client?.CharacterBag);
            Add(client?.Equipment);
            return result;
        }

        private static void RenderCandidates(UnityEngine.Transform parent, PlayerFeaturesClient client, List<BagItemInfo> candidates,
            ulong selectedId, Action<ulong> selectItem)
        {
            var heading = EquipmentUiArt.Label(parent, "EnhancementInventoryTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0412), 40, 28, 1040, 72, 48);
            var kinds = candidates.Select(item => item.EquipKind).Distinct().ToList();
            var filters = new List<uint?> { null };
            filters.AddRange(kinds.Select(kind => (uint?)kind));
            int filterRows = (filters.Count + 2) / 3;
            float listTop = 116 + filterRows * 154;
            float listHeight = PanelHeight - listTop - 44;
            var content = EquipmentUiArt.Scroll(parent, "EnhancementInventoryScroll", 40, listTop, 1040, listHeight,
                Math.Max(listHeight, candidates.Count * ListRowHeight));
            var scroll = content.parent.GetComponent<ScrollRect>();
            var virtualList = new VirtualDynamicList(scroll, content);
            var buttons = new List<Button>();
            var worn = new HashSet<ulong>(client?.Equipment?.Items.Select(item => item.ItemId) ?? Enumerable.Empty<ulong>());
            if (client?.CharacterBag != null)
                foreach (var item in client.CharacterBag.Items) worn.Remove(item.ItemId);

            string emptyText = client == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_0415) :
                client.CharacterBag == null || client.Equipment == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_0416) : UiText.Get(UiTextIds.UI_GAMEPLAY_0417);
            var emptyLabel = EquipmentUiArt.Label(content, "EnhancementInventoryEmpty", candidates.Count == 0 ? emptyText : string.Empty,
                40, 52, 960, 160, 44, true);

            void Filter(int index)
            {
                uint? kind = filters[index];
                var filtered = new List<BagItemInfo>();
                for (int i = 0; i < candidates.Count; ++i)
                {
                    if (!kind.HasValue || candidates[i].EquipKind == kind.Value)
                        filtered.Add(candidates[i]);
                }
                emptyLabel.gameObject.SetActive(filtered.Count == 0);
                content.anchoredPosition = Vector2.zero;
                virtualList.SetFixed(filtered.Count, ListRowHeight, 0f, 0f, 0f, 1040f, listHeight, (rowRoot, i) =>
                {
                    var item = filtered[i];
                    var row = QdaoUguiFactory.CreateRect("EnhancementItem_" + item.ItemId, rowRoot, 0, 0, 1040, ListRowHeight);
                    EquipmentUiArt.Icon(row, item, 0, 8, 128);
                    var tbBadge = SeasonEconomyUiArt.LoadTradeSlice(item.Bound ? "badge_item_bound_b" : "badge_item_tradable_t");
                    if (tbBadge != null)
                    {
                        var badgeImg = QdaoUguiFactory.CreateImage("EnhancementItemTradeBadge_" + item.ItemId, row, 976, 36, 56, 56, tbBadge, false);
                        badgeImg.preserveAspect = true;
                    }
                    string name = EquipDisplay.NameWithEnhance(EquipDisplay.ItemNameOr(item.Name, item.ConfigId), item.EnhanceLevel);
                    EquipmentUiArt.Button(row, "EnhancementChoose_" + item.ItemId, name, 148, 0, tbBadge != null ? 816 : 892,
                        () => selectItem?.Invoke(item.ItemId), primary: item.ItemId == selectedId, enabled: selectItem != null);
                    string location = worn.Contains(item.ItemId) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0337) : UiText.Get(UiTextIds.UI_GAMEPLAY_0338);
                    string tradeTag = item.Bound ? UiText.Get(UiTextIds.UI_GAMEPLAY_0413) : UiText.Get(UiTextIds.UI_GAMEPLAY_0414);
                    EquipmentUiArt.Label(row, "EnhancementItemLocation", location + " · " + KindName(client, item.EquipKind) + " · " + tradeTag,
                        162, 140, 862, 30, 28);
                });
                heading.text = UiText.Get(UiTextIds.UI_GAMEPLAY_0418) + (kind.HasValue ? KindName(client, kind.Value) : UiText.Get(UiTextIds.UI_BATTLE_0091));
                for (int i = 0; i < buttons.Count; ++i) buttons[i].interactable = i != index;
            }

            for (int i = 0; i < filters.Count; ++i)
            {
                int index = i;
                string name = filters[i].HasValue ? KindName(client, filters[i].Value) : UiText.Get(UiTextIds.UI_BATTLE_0091);
                buttons.Add(EquipmentUiArt.Button(parent, "EnhancementFilter_" + i, name, 15 + i % 3 * 367,
                    110 + i / 3 * 154, 355, () => Filter(index)));
            }
            Filter(0);
        }

        private static void RenderSelected(UnityEngine.Transform parent, BagItemInfo item, EquipForgeView view,
            List<BagItemInfo> candidates, bool blocked, Action<ulong> onOpenUnseal, Action<ulong> onOpenInherit,
            Action<ulong> onOpenUpgradeTier)
        {
            if (item == null)
            {
                EquipmentUiArt.Label(parent, "EnhancementSelectedEmpty", UiText.Get(UiTextIds.UI_GAMEPLAY_0419), 100, 360, 860, 220, 52, true);
                return;
            }
            bool canUpgradeTier = EquipmentScreenModel.CanUpgradeTier(item) && onOpenUpgradeTier != null;
            EquipmentUiArt.Label(parent, "EnhancementSelectedName", view.Title, 60, 40, 940, 140, 54, true);
            EquipmentUiArt.Label(parent, "EnhancementSelectedLocation", view.LocationText, 60, 192, 940, 62, 42);
            EquipmentUiArt.Icon(parent, item, canUpgradeTier ? 220 : 260, 280, canUpgradeTier ? 400 : 460);
            var selectedBadge = SeasonEconomyUiArt.LoadTradeSlice(item.Bound ? "badge_item_bound_b" : "badge_item_tradable_t");
            if (selectedBadge != null)
            {
                var badge = QdaoUguiFactory.CreateImage("EnhancementSelectedTradeBadge", parent, 60, 266, 84, 84, selectedBadge, false);
                badge.preserveAspect = true;
            }
            bool isMaxEnhanced = view.EnhanceMaxLevel > 0 && item.EnhanceLevel >= view.EnhanceMaxLevel;
            if (isMaxEnhanced)
            {
                var crownSprite = SeasonEconomyUiArt.LoadIcon("badge_plus11_crown");
                if (crownSprite != null)
                {
                    var crown = QdaoUguiFactory.CreateImage("EnhancementMaxCrown", parent, 700, 260, 140, 140, crownSprite, false);
                    crown.preserveAspect = true;
                }
                EquipmentUiArt.Label(parent, "EnhancementMaxStamp", UiText.Format(UiTextIds.UI_GAMEPLAY_0420,item.EnhanceLevel),
                    650, 404, 260, 52, 38, false, SeasonEconomyUiArt.GoldHighlight);
            }
            if (canUpgradeTier)
            {
                EquipmentUiArt.Button(parent, "EnhancementUpgradeTierBtn", UiText.Get(UiTextIds.UI_GAMEPLAY_0421), 645, 520, 355,
                    () => onOpenUpgradeTier(item.ItemId), primary: true, enabled: !blocked);
            }
            EquipmentUiArt.Label(parent, "EnhancementSelectedLevel", view.EnhanceLevelText, 60, 748, 940, 60, 44);
            bool canUnseal = EquipmentScreenModel.CanUnseal(item);
            string isolationRule = UiText.Get(!item.Bound ? UiTextIds.UI_GAMEPLAY_0423
                : canUnseal ? UiTextIds.UI_GAMEPLAY_0422 : UiTextIds.UI_GAMEPLAY_1260);
            EquipmentUiArt.Label(parent, "EnhancementTradeIsolationRule", isolationRule,
                60, 808, 940, 46, 26, true, item.Bound ? SeasonEconomyUiArt.SoftWarnText : EquipmentUiArt.Jade);

            bool hasHigherSource = candidates != null && candidates.Any(src =>
                src.ItemId != item.ItemId && src.EquipKind == item.EquipKind &&
                src.EquipProfile == item.EquipProfile && src.EquipLevel == item.EquipLevel &&
                src.EnhanceLevel > item.EnhanceLevel);
            if (canUnseal && onOpenUnseal != null)
            {
                EquipmentUiArt.Button(parent, "EnhancementUnsealBtn", UiText.Get(UiTextIds.UI_GAMEPLAY_0424), 60, 862, 445,
                    () => onOpenUnseal(item.ItemId), primary: false, enabled: !blocked);
            }
            if (hasHigherSource && onOpenInherit != null)
            {
                EquipmentUiArt.Button(parent, "EnhancementInheritBtn", UiText.Get(UiTextIds.UI_GAMEPLAY_0425), canUnseal ? 535 : 60, 862, 465,
                    () => onOpenInherit(item.ItemId), primary: false, enabled: !blocked);
            }
        }

        private static void RenderPreview(UnityEngine.Transform parent, BagItemInfo item, EquipForgeView view)
        {
            EquipmentUiArt.Label(parent, "EnhancementPreviewTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0426), 48, 28, 1310, 72, 48);
            if (item == null || view.Stage != EquipForgeStage.Ready)
            {
                string text = view.Stage == EquipForgeStage.Loading || view.Stage == EquipForgeStage.Missing
                    ? view.StageText : UiText.Get(UiTextIds.UI_GAMEPLAY_0427);
                EquipmentUiArt.Label(parent, "EnhancementPreviewEmpty", text, 64, 170, 1278, 220, 46, true);
                return;
            }

            EquipmentUiArt.Label(parent, "EnhancementLevelLimit", view.EnhanceLevelText, 48, 118, 1310, 64, 46);
            float previewTop;
            IReadOnlyList<string> lines;
            if (view.HasNextLevel)
            {
                bool hasPity = item.EnhanceNext.PityLimit > 0;
                string pitySuffix = hasPity
                    ? (item.EnhanceNext.PityGuaranteedNext
                        ? UiText.Format(UiTextIds.UI_GAMEPLAY_0428,item.EnhanceNext.CurrentPityCount,item.EnhanceNext.PityLimit)
                        : UiText.Format(UiTextIds.UI_GAMEPLAY_0429,item.EnhanceNext.CurrentPityCount,item.EnhanceNext.PityLimit))
                    : (item.EnhanceNext.SuccessRate == 10000 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0430) : string.Empty);
                string rate = view.SuccessRateText + pitySuffix;
                if (hasPity)
                {
                    EquipmentUiArt.Label(parent, "EnhancementSuccessRate", rate, 48, 192, 1310, 56, 44,
                        color: item.EnhanceNext.PityGuaranteedNext ? SeasonEconomyUiArt.GoldHighlight : (Color?)null);
                    SeasonEconomyUiArt.DrawPityBar(parent, "EnhancementPityBar", 48, 256, 660, 96,
                        item.EnhanceNext.CurrentPityCount, item.EnhanceNext.PityLimit, item.EnhanceNext.PityGuaranteedNext);
                    string pityRuleText = item.EnhanceNext.PityGuaranteedNext
                        ? UiText.Format(UiTextIds.UI_GAMEPLAY_0431,item.EnhanceNext.CurrentPityCount,item.EnhanceNext.PityLimit)
                        : UiText.Format(UiTextIds.UI_GAMEPLAY_0432,item.EnhanceNext.CurrentPityCount,item.EnhanceNext.PityLimit);
                    EquipmentUiArt.Label(parent, "EnhancementPityDetail", pityRuleText, 728, 262, 630, 88, 36, true,
                        item.EnhanceNext.PityGuaranteedNext ? SeasonEconomyUiArt.GoldHighlight : EquipmentUiArt.Jade);
                    EquipmentUiArt.Label(parent, "EnhancementCost", view.CostText, 48, 368, 1310, 94, 42, true);
                    EquipmentUiArt.Label(parent, "EnhancementOwned", view.OwnedText, 48, 468, 1310, 94, 42, true);
                    EquipmentUiArt.Label(parent, "EnhancementFailureRule", view.FailRuleText, 48, 568, 1310, 52, 38);
                    EquipmentUiArt.Label(parent, "EnhancementAttributesTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0433) + item.EnhanceNext.NextLevel,
                        48, 628, 1310, 56, 42);
                    previewTop = 694;
                }
                else
                {
                    EquipmentUiArt.Label(parent, "EnhancementSuccessRate", rate, 48, 200, 1310, 60, 46);
                    EquipmentUiArt.Label(parent, "EnhancementCost", view.CostText, 48, 280, 1310, 110, 44, true);
                    EquipmentUiArt.Label(parent, "EnhancementOwned", view.OwnedText, 48, 400, 1310, 110, 44, true);
                    EquipmentUiArt.Label(parent, "EnhancementFailureRule", view.FailRuleText, 48, 520, 1310, 60, 40);
                    EquipmentUiArt.Label(parent, "EnhancementAttributesTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0433) + item.EnhanceNext.NextLevel,
                        48, 600, 1310, 62, 44);
                    previewTop = 686;
                }
                var merged = new List<string>(view.PreviewLines);
                merged.AddRange(EquipmentScreenModel.EnhanceAffixBenefitLines(item));
                lines = merged;
            }
            else
            {
                bool isMax = view.EnhanceMaxLevel > 0 && item.EnhanceLevel >= view.EnhanceMaxLevel;
                float textX = 48f;
                if (isMax)
                {
                    var crownSprite = SeasonEconomyUiArt.LoadIcon("badge_plus11_crown");
                    if (crownSprite != null)
                    {
                        var crown = QdaoUguiFactory.CreateImage("EnhancementPreviewMaxCrown", parent, 48, 210, 108, 108, crownSprite, false);
                        crown.preserveAspect = true;
                        textX = 172f;
                    }
                }
                string reason = isMax ? UiText.Format(UiTextIds.UI_GAMEPLAY_0434,item.EnhanceLevel) : view.EnhanceButton.Hint;
                EquipmentUiArt.Label(parent, "EnhancementNoNextLevel", reason, textX, 220, 1358f - textX, 120, 46, true,
                    isMax ? SeasonEconomyUiArt.GoldHighlight : (Color?)null);
                EquipmentUiArt.Label(parent, "EnhancementAttributesTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0435), 48, 382, 1310, 62, 44);
                previewTop = 472;
                var currentLines = item.BaseAttrs.OrderBy(line => line.Seq).Select(EquipDisplay.FormatLine).ToList();
                currentLines.AddRange(EquipmentScreenModel.EnhanceAffixBenefitLines(item));
                lines = currentLines;
            }
            float height = PanelHeight - previewTop - 44;
            var content = EquipmentUiArt.Scroll(parent, "EnhancementAttributesScroll", 48, previewTop, 1310, height,
                Math.Max(height, lines.Count * 88));
            for (int i = 0; i < lines.Count; ++i)
                EquipmentUiArt.Label(content, "EnhancementAttribute_" + i, lines[i], 0, i * 88, 1280, 80, 44, true);
        }

        private static string KindName(PlayerFeaturesClient client, uint kind)
        {
            var slot = client?.Equipment?.Layout?.EquipSlots.FirstOrDefault(definition => definition.EquipKind == kind);
            return string.IsNullOrWhiteSpace(slot?.Name) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0436) + kind : slot.Name;
        }

        private static bool WriteBlocked(PlayerFeaturesClient client, bool blocked)
            => blocked || client == null || client.HasPendingEquipmentCraft || client.BusyEquipmentCraft
                || client.HasPendingActivityReward || client.BusyActivityReward || client.BusyTemporary || client.HasPendingMaterialReward;

        private static string WriteBlockReason(PlayerFeaturesClient client, bool blocked)
        {
            if (client == null) return UiText.Get(UiTextIds.UI_GAMEPLAY_0437);
            if (client.HasPendingEquipmentCraft) return PlayerFeaturesClient.EquipmentCraftPendingText;
            if (client.BusyEquipmentCraft) return UiText.Get(UiTextIds.UI_GAMEPLAY_0438);
            if (client.HasPendingMaterialReward) return PlayerFeaturesClient.MaterialRewardPendingText;
            if (client.HasPendingActivityReward || client.BusyActivityReward) return UiText.Get(UiTextIds.UI_GAMEPLAY_0439);
            if (client.BusyTemporary) return UiText.Get(UiTextIds.UI_GAMEPLAY_0440);
            return blocked ? UiText.Get(UiTextIds.UI_GAMEPLAY_0441) : string.Empty;
        }
    }
}
