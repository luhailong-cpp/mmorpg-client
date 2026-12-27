using System;
using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Game.Skills;
using UnityEngine;
using static MmorpgClient.UI.Ugui.Gameplay.EquipmentUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    public sealed partial class EquipmentWindow
    {
        private bool _craftOwnedMode;
        private ulong _affixProxyMasterId;
        private bool _starterWeaponAutoSelectPending;
        private uint _starterPreferredWeaponConfigId;

        public void OpenStarterWeaponCraft(uint preferredRecipeConfigId = 0u)
        {
            _craftOwnedMode = false;
            _recipeKind = MmorpgClient.Game.Onboarding.StarterOnboardingModels.WeaponEquipKind;
            _recipeConfig = 0u;
            _starterWeaponAutoSelectPending = true;
            _starterPreferredWeaponConfigId = preferredRecipeConfigId;
            Show(EquipmentPage.Craft);
            TryAutoSelectStarterWeaponRecipe();
        }

        private void TryAutoSelectStarterWeaponRecipe()
        {
            if (!_starterWeaponAutoSelectPending || _page != EquipmentPage.Craft || _craftOwnedMode)
                return;
            if (_craft.Busy || _craft.Pending || _craft.Rules == null)
                return;
            uint targetId = _starterPreferredWeaponConfigId != 0u
                ? _starterPreferredWeaponConfigId
                : MmorpgClient.Game.Onboarding.StarterOnboardingModels.ResolveStarterWeaponRecipe(_craft.Rules, out _);
            if (targetId == 0u)
                return;
            _starterWeaponAutoSelectPending = false;
            _starterPreferredWeaponConfigId = 0u;
            _recipeKind = MmorpgClient.Game.Onboarding.StarterOnboardingModels.WeaponEquipKind;
            _recipeConfig = targetId;
            _craft.SelectRecipe(targetId);
        }

        private void RenderCraft()
        {
            TryAutoSelectStarterWeaponRecipe();
            var rules = _craft.Rules;
            Panel(_body, "CraftCategoryPaper", 130, 310, 630, 1030);
            Label(_body, "CraftCategoryTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0546), 240, 375, 420, 80, 52, color: Jade);
            string[] names = { UiText.Get(UiTextIds.GAME_JUBAOZHAI_0131), UiText.Get(UiTextIds.UI_GAMEPLAY_0372), UiText.Get(UiTextIds.UI_GAMEPLAY_0373), UiText.Get(UiTextIds.GAME_JUBAOZHAI_0151), UiText.Get(UiTextIds.GAME_JUBAOZHAI_0135) };
            for (int i = 0; i < names.Length; ++i)
            {
                uint kind = (uint)i + 11;
                bool exists = rules?.Recipes.Any(r => r.Product?.EquipKind == kind) == true;
                Button(_body, "CraftKind_" + kind, names[i], 220, 490 + i * 155, 440, () =>
                { if (_craft.Busy || _craft.Pending) return; _recipeKind = kind; _recipeConfig = 0; _craft.ClearSelection(); _scroll.Clear(); Render(); }, _recipeKind == kind, exists && !_craft.Pending && !_craft.Busy);
            }
            Panel(_body, "CraftRecipePaper", 790, 310, 760, 1030);
            Label(_body, "CraftRecipeTitle", _craftOwnedMode ? UiText.Get(UiTextIds.UI_GAMEPLAY_0547) : UiText.Get(UiTextIds.UI_GAMEPLAY_0548), 900, 375, 530, 80, 52, color: Jade);
            var recipes = EquipmentScreenModel.RecipeList(rules, _recipeKind);
            var owned = OwnedEquipment().Where(i => i.EquipProfile != 0 && i.EquipKind == _recipeKind).ToList();
            int count = _craftOwnedMode ? owned.Count : recipes.Count;
            bool ownedMode = _craftOwnedMode;
            VirtualScroll(_body, "CraftRecipeList", 880, 490, 590, 730, count, 170f, (rowRoot, i) =>
            {
                var item = ownedMode ? owned[i] : recipes[i].Product;
                bool selected = ownedMode ? _selectedItem == item.ItemId : _recipeConfig == item.ConfigId;
                var button = ChoiceRow(rowRoot, "CraftSelection_" + (ownedMode ? item.ItemId : item.ConfigId), "", 5, 0, 545, 150, () =>
                {
                    if (_craft.Busy || _craft.Pending) return;
                    if (ownedMode) { _selectedItem = item.ItemId; _craft.ClearSelection(); }
                    else { _recipeConfig = item.ConfigId; _craft.SelectRecipe(item.ConfigId); }
                    Render();
                }, selected, !_craft.Pending && !_craft.Busy);
                Icon(button.transform, item, 10, 15, 110);
                Label(button.transform, "CraftSelectionLabel", UiText.Format(UiTextIds.UI_GAMEPLAY_0549, item.EquipLevel, Name(item)), 145, 20, 370, 110, 38, true);
            });
            if (count == 0) Label(_body, "CraftRecipeEmpty", _craft.LoadingRules ? UiText.Get(UiTextIds.GAME_JUBAOZHAI_0009) : _craftOwnedMode ? UiText.Get(UiTextIds.UI_GAMEPLAY_0550) : UiText.Get(UiTextIds.UI_GAMEPLAY_0551), 930, 620, 450, 220, 44, true, Muted);
            Button(_body, "CraftMode", _craftOwnedMode ? UiText.Get(UiTextIds.UI_GAMEPLAY_0552) : UiText.Get(UiTextIds.UI_GAMEPLAY_0553), 170, 1350, 1350, () =>
            { _craftOwnedMode = !_craftOwnedMode; _craft.ClearSelection(); _scroll.Clear(); Render(); }, enabled: !_craft.Pending);
            Panel(_body, "CraftPreviewPaper", 1600, 310, 2230, 1030);
            var preview = _craft.Preview;
            var product = _craftOwnedMode ? owned.FirstOrDefault(i => i.ItemId == _selectedItem) :
                preview?.Choice?.ConfigId == _recipeConfig ? preview.Result : recipes.FirstOrDefault(r => r.Product.ConfigId == _recipeConfig)?.Product;
            Label(_body, "CraftPreviewTitle", _craftOwnedMode ? UiText.Get(UiTextIds.UI_GAMEPLAY_0554) : UiText.Get(UiTextIds.UI_GAMEPLAY_0555), 1740, 375, 620, 90, 60, color: Jade);
            uint masteryTier = rules?.ForgeMastery?.Tier ?? 1u;
            var craftMasterySprite = (masteryTier >= 3u ? SeasonEconomyUiArt.LoadTradeV2Slice("icon_master_seal") : null)
                ?? SeasonEconomyUiArt.LoadCraftControl(SeasonEconomyUiArt.MasteryBadgeKey(masteryTier));
            float craftMasteryX = 2400f;
            if (craftMasterySprite != null)
            {
                var badge = QdaoUguiFactory.CreateImage("CraftMasteryIcon", _body, 2390, 372, 84, 84, craftMasterySprite, false);
                badge.preserveAspect = true;
                craftMasteryX = 2486f;
            }
            Label(_body, "CraftMasterySummary", EquipmentScreenModel.FormatForgeMastery(rules?.ForgeMastery),
                craftMasteryX, 384, 3770f - craftMasteryX, 72, 34, color: Jade);
            if (product == null)
            {
                Label(_body, "CraftSelectHint", UiText.Get(UiTextIds.UI_GAMEPLAY_0556), 1810, 600, 1730, 300, 52, true, Muted);
                return;
            }
            Icon(_body, product, 1740, 520, 360);
            Label(_body, "CraftProductName", Name(product) + " · " + UiText.Format(UiTextIds.UI_ATTRIBUTE_0051, product.EquipLevel), 2160, 510, 1480, 100, 56);
            bool highEnhanceUnlocked = EquipBagModel.IsHighEnhanceUnlocked(
                _client?.Equipment, _client?.CharacterBag, _client?.EquipmentMaterialReward);
            TextLines(_body, "CraftProductDetails", EquipmentScreenModel.DetailLines(product, highEnhanceUnlocked), 2160, 650, 1450, 470, 42);
            if (_craftOwnedMode)
            {
                int index = 0;
                foreach (var slot in product.FixedAffixSlots.OrderBy(s => s.Slot))
                {
                    var selected = slot;
                    Button(_body, "CraftOwnedAffix_" + slot.Slot, UiText.Format(slot.Selected == null ? UiTextIds.UI_GAMEPLAY_0557 : UiTextIds.UI_GAMEPLAY_0558, EquipmentScreenModel.PoolName(slot.Pool)),
                        1730 + index++ * 990, 1150, 930, () => OpenAffix(product.ItemId, selected.Slot), slot.Selected == null, slot.Selected == null && !WriteBlocked);
                }
                if (product.FixedAffixSlots.Count == 0) Label(_body, "CraftNoAffix", UiText.Get(UiTextIds.UI_GAMEPLAY_0559), 1750, 1180, 1820, 80, 42, color: Muted);
            }
            else
            {
                Label(_body, "CraftSeparateSteps", UiText.Get(UiTextIds.UI_GAMEPLAY_0560), 1740, 1150, 1840, 130, 40, true, Muted);
                RenderMaterialCost(_body, preview, 1660, 1330, 1380);
                Button(_body, "CraftCommit", _craft.Busy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0166) : UiText.Get(UiTextIds.UI_GAMEPLAY_0561), 3100, 1350, 660, () => CommitRecipe(false), true, CanCommitRecipe(false));
            }
        }

        private List<BagItemInfo> OwnedEquipment()
        {
            var all = new List<BagItemInfo>();
            if (_client?.Equipment != null) all.AddRange(_client.Equipment.Items);
            if (_client?.CharacterBag != null) all.AddRange(_client.CharacterBag.Items);
            return all.Where(i => i.ItemId != 0 && i.Count != 0 && i.EquipKind != 0).GroupBy(i => i.ItemId).Select(g => g.First()).ToList();
        }

        private void RenderMaterialCost(UnityEngine.Transform parent, EquipmentCraftPreview preview, float x, float y, float width)
        {
            var material = preview?.Material;
            bool shortStarterMaterial = material != null && material.Available < material.Count
                && (material.ConfigId == MmorpgClient.Game.SpiritShop.SpiritShopModels.ItemCraftMaterial
                    || material.ConfigId == MmorpgClient.Game.SpiritShop.SpiritShopModels.ItemRefineStone);
            string text = material == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_0562) :
                UiText.Format(UiTextIds.UI_GAMEPLAY_0563,material.Name,material.Count,material.Owned,material.Available) +
                (material.Available < material.Count ? UiText.Format(UiTextIds.UI_GAMEPLAY_0564,material.Count - material.Available) : "");
            if (preview != null && !preview.Available) text += "\n" + UnavailableText(preview);
            float labelWidth = shortStarterMaterial && width > 560f ? width - 430f : width;
            Label(parent, "EquipmentMaterialCost", text, x, y, labelWidth, 145, 38, true, preview?.Available == true ? Jade : Muted);
            if (shortStarterMaterial && width > 560f)
            {
                Button(parent, "CraftingStarterPackBtn", UiText.Get(UiTextIds.UI_GAMEPLAY_0565), x + width - 410f, y + 12f, 400f, () =>
                {
                    Hide();
                    MmorpgClient.UI.Ugui.SpiritShop.SpiritShopUiRoot.Instance?.OpenTab(
                        MmorpgClient.Game.SpiritShop.SpiritShopModels.TabStarterPacks,
                        MmorpgClient.Game.SpiritShop.SpiritShopModels.GoodsStarterPack60);
                });
            }
        }

        private static string UnavailableText(EquipmentCraftPreview preview)
        {
            if (preview.Material != null && preview.Material.Available < preview.Material.Count) return UiText.Get(UiTextIds.UI_GAMEPLAY_0566);
            // Keep unknown future server errors human-readable; do not expose numeric protocol IDs.
            return UiText.Get(UiTextIds.UI_GAMEPLAY_0567);
        }

        private void OpenAffix(ulong itemId, uint slot)
        {
            var item = FindItem(itemId);
            var position = item?.FixedAffixSlots.FirstOrDefault(s => s.Slot == slot);
            if (position == null || position.Selected != null || WriteBlocked) return;
            _affixItem = itemId; _affixSlot = slot; _affixProxyMasterId = 0; _craft.ClearSelection(); _modal = Modal.Affix; _scroll.Clear();
            SkillCraftClient.Instance?.RefreshProxyStalls();
            Render();
            if (_craft.Rules == null && !_craft.LoadingRules) _craft.RefreshRules();
        }

        private bool CanCommitRecipe(bool artifact)
        {
            var choice = _craft.Preview?.Choice;
            return _craft.CanCommit && !WriteBlocked && (artifact || !_craftOwnedMode) &&
                choice?.Operation == EquipmentCraftChoice.Types.Operation.CreateItem && choice.ConfigId == (artifact ? _artifactConfig : _recipeConfig);
        }
        private void CommitRecipe(bool artifact) { if (CanCommitRecipe(artifact)) _craft.Commit(); }
        private bool CanInstallAffix()
        {
            var item = FindItem(_affixItem);
            var position = item?.FixedAffixSlots.FirstOrDefault(s => s.Slot == _affixSlot);
            var choice = _craft.Preview?.Choice;
            return item != null && position != null && position.Selected == null && _craft.CanCommit && !WriteBlocked &&
                choice?.Operation == EquipmentCraftChoice.Types.Operation.InstallAffix && choice.ItemId == _affixItem && choice.AffixSlot == _affixSlot &&
                !item.FixedAffixSlots.Any(s => s.Selected?.AffixId == choice.AffixId);
        }
        private void CommitAffix() { if (CanInstallAffix()) _craft.Commit(); }

        private void RenderAffixPicker()
        {
            var item = FindItem(_affixItem);
            var position = item?.FixedAffixSlots.FirstOrDefault(s => s.Slot == _affixSlot);
            var candidates = _craft.Rules?.Affixes.Where(a => a.Pool == position?.Pool).OrderBy(a => a.AffixId).ToList() ?? new List<EquipFixedAffixInfo>();
            Label(_modalLayer, "AffixPickerTitle", UiText.Format(UiTextIds.UI_GAMEPLAY_1252, EquipmentScreenModel.PoolName(position?.Pool ?? 0)), 750, 210, 2380, 100, 64, color: Jade);
            Label(_modalLayer, "AffixPickerContext", Name(item) + UiText.Get(UiTextIds.UI_GAMEPLAY_0569), 760, 325, 2350, 90, 40, color: Muted);
            var choice = _craft.Choice;
            VirtualScroll(_modalLayer, "AffixCandidateList", 740, 440, 1250, 735, candidates.Count, 160f, (rowRoot, i) =>
            {
                var affix = candidates[i];
                bool duplicate = item.FixedAffixSlots.Any(s => s.Selected?.AffixId == affix.AffixId);
                string text = affix.Name + "  " + EquipmentScreenModel.AffixValue(affix) + (duplicate ? UiText.Get(UiTextIds.UI_GAMEPLAY_0570) : "");
                ChoiceRow(rowRoot, "AffixOption_" + affix.AffixId, text, 5, 0, 1190, 140, () =>
                    _craft.SelectAffix(_affixItem, _affixSlot, affix.AffixId, false, _affixProxyMasterId), choice?.AffixId == affix.AffixId,
                    !duplicate && position?.Selected == null && !_craft.Pending && !_craft.Busy);
            });
            var selected = candidates.FirstOrDefault(a => a.AffixId == choice?.AffixId);
            Label(_modalLayer, "AffixSelectedHeading", selected?.Name ?? UiText.Get(UiTextIds.UI_GAMEPLAY_0571), 2110, 450, 1050, 90, 52, color: Jade);
            if (selected != null)
            {
                TextLines(_modalLayer, "AffixDescription", new[] { EquipmentScreenModel.AffixValue(selected), selected.Description,
                    UiText.Get(UiTextIds.UI_GAMEPLAY_0572), UiText.Get(UiTextIds.UI_GAMEPLAY_0573) }, 2110, 550, 1060, 350, 42);
            }
            var forgeMasters = ActiveForgeMasters();
            string affixMasterLabel = _affixProxyMasterId == 0
                ? UiText.Get(UiTextIds.UI_GAMEPLAY_0574)
                : FormatSelectedForgeMaster(forgeMasters, _affixProxyMasterId);
            Button(_modalLayer, "AffixProxyCycle", affixMasterLabel, 2110, 915, 1050, () =>
            {
                if (_craft.Busy || _craft.Pending) return;
                if (forgeMasters.Count == 0) _affixProxyMasterId = 0;
                else if (_affixProxyMasterId == 0) _affixProxyMasterId = forgeMasters[0].MasterPlayerId;
                else
                {
                    int idx = forgeMasters.FindIndex(m => m.MasterPlayerId == _affixProxyMasterId);
                    _affixProxyMasterId = idx < 0 || idx + 1 >= forgeMasters.Count ? 0 : forgeMasters[idx + 1].MasterPlayerId;
                }
                if (selected != null)
                    _craft.SelectAffix(_affixItem, _affixSlot, selected.AffixId, false, _affixProxyMasterId);
                Render();
            }, _affixProxyMasterId != 0, !_craft.Busy && !_craft.Pending);
            if (candidates.Count == 0) Label(_modalLayer, "AffixPickerEmpty", _craft.LoadingRules ? UiText.Get(UiTextIds.UI_GAMEPLAY_0575) : UiText.Get(UiTextIds.UI_GAMEPLAY_0576), 850, 630, 1000, 200, 46, true, Muted);
            if (_affixProxyMasterId != 0 && _craft.Preview != null)
            {
                string proxySummary = EquipmentScreenModel.FormatCraftPreviewSummary(_craft.Preview);
                if (!_craft.Preview.Available && _craft.Preview.UnavailableTip != 0)
                    proxySummary += "\n" + MmorpgClient.Game.PlayerFeatures.PlayerFeaturesClient.DescribeEquipTip(UiText.Get(UiTextIds.UI_GAMEPLAY_0577), new TipInfoMessage { Id = _craft.Preview.UnavailableTip });
                Label(_modalLayer, "EquipmentMaterialCost", proxySummary, 2110, 1075, 1050, 175, 34, true,
                    _craft.Preview.Available ? Jade : Danger);
            }
            else
            {
                RenderMaterialCost(_modalLayer, _craft.Preview, 2110, 1090, 1050);
            }
            Button(_modalLayer, "AffixCancel", UiText.Get(UiTextIds.COMMON_CANCEL), 870, 1290, 700, CloseModal);
            Button(_modalLayer, "AffixCommit", _craft.Busy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0578) : UiText.Get(UiTextIds.UI_GAMEPLAY_0579), 2280, 1290, 850, CommitAffix, true, CanInstallAffix());
        }

        private void RenderArtifacts()
        {
            var recipes = EquipmentScreenModel.RecipeList(_craft.Rules).Where(r => r.Product?.Artifact != null).ToList();
            var positions = EquipBagModel.Slots(_client?.Equipment).Where(s =>
                EquipBagModel.FindEquipSlot(_client?.Equipment, s.Slot)?.EquipKind == 16).ToList();
            for (int i = 0; i < positions.Count && i < 2; i++)
            {
                var slot = positions[i];
                Button(_body, "ArtifactEquippedSlot_" + slot.Slot, slot.Name + " · " + Name(slot.Item), 230 + i * 1770, 310, 1680, () =>
                { _page = EquipmentPage.Overview; _targetSlot = slot.Slot; _selectedItem = slot.Item?.ItemId ?? 0; _craft.ClearSelection(); Render(); });
            }
            int artifactRowCount = (recipes.Count + 3) / 4;
            VirtualScroll(_body, "ArtifactCatalog", 190, 490, 3570, 800, artifactRowCount, 400f, (rowRoot, gridRow) =>
            {
                for (int col = 0; col < 4; col++)
                {
                    int idx = gridRow * 4 + col;
                    if (idx >= recipes.Count) break;
                    var recipe = recipes[idx]; var product = recipe.Product;
                    int owned = EquipmentScreenModel.OwnedCount(_client?.CharacterBag, _client?.Equipment, product.ConfigId);
                    int worn = EquipmentScreenModel.EquippedCount(_client?.Equipment, product.ConfigId);
                    var card = ChoiceRow(rowRoot, "ArtifactRecipe_" + product.ConfigId, "", col * 875 + 5, 5, 840, 370, () =>
                    { if (_craft.Busy || _craft.Pending) return; _artifactConfig = product.ConfigId; _craft.SelectRecipe(product.ConfigId); Render(); }, _artifactConfig == product.ConfigId, !_craft.Pending && !_craft.Busy);
                    Icon(card.transform, product, 20, 20, 200);
                    Label(card.transform, "ArtifactName", Name(product), 245, 25, 560, 65, 52, color: Jade);
                    Label(card.transform, "ArtifactCount", UiText.Format(UiTextIds.UI_GAMEPLAY_0580, owned, worn), 245, 115, 565, 65, 36);
                    Label(card.transform, "ArtifactRecipeCost", UiText.Get(UiTextIds.UI_GAMEPLAY_0581) + recipe.MaterialCount + UiText.Get(UiTextIds.UI_GAMEPLAY_0582), 245, 185, 565, 65, 36, color: Muted);
                    // A dedicated click target opens the full restrictions, never truncating the only copy of the effect.
                    Button(card.transform, "ArtifactDetails_" + product.ConfigId, UiText.Get(UiTextIds.UI_GAMEPLAY_0583), 320, 230, 490, () =>
                    { _detailProduct = product.Clone(); _modal = Modal.Detail; Render(); });
                }
            });
            if (recipes.Count == 0) Label(_body, "ArtifactCatalogEmpty", _craft.LoadingRules ? UiText.Get(UiTextIds.UI_GAMEPLAY_0584) : UiText.Get(UiTextIds.UI_GAMEPLAY_0585), 700, 650, 2600, 180, 56, true, Muted);
            var preview = _craft.Preview;
            RenderMaterialCost(_body, preview, 230, 1340, 2450);
            bool ownedSelected = EquipmentScreenModel.OwnedCount(_client?.CharacterBag, _client?.Equipment, _artifactConfig) > 0;
            Button(_body, "ArtifactExchange", _craft.Busy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0586) : ownedSelected ? UiText.Get(UiTextIds.UI_GAMEPLAY_0587) : UiText.Get(UiTextIds.UI_GAMEPLAY_0588), 2850, 1345, 900,
                () => CommitRecipe(true), true, CanCommitRecipe(true) && preview?.Result?.Artifact != null);
        }
    }
}
