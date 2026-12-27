using System;
using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Game.PlayerFeatures;
using MmorpgClient.Game.Skills;
using MmorpgClient.UI.Ugui.Skills;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Gameplay.EquipmentUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>
    /// 装备 5 档品相打磨、无损换词条重铸、防误绑二次确认与合规概率公示界面。
    /// 所有消耗、品相档位、保底进度、可交易/绑定态与名匠代打费用一律取自服务端权威快照。
    /// </summary>
    public sealed partial class EquipmentWindow
    {
        private ulong _polishItemId;
        private uint _polishSlot;
        private bool _polishUseCharm;
        private bool _polishAllowBound;
        private ulong _polishProxyMasterId;
        private uint _polishTargetTier; // V3：0=单次打磨，3=磨至上品，4=磨至珍品，5=磨至极品
        private uint _reforgeTargetAffixId;
        private bool _reforgeAllowBound;
        private bool _bindConfirmForReforge;
        private bool _bindConfirmAcknowledged;
        private ulong _enhanceBindItemId;
        private ulong _talismanTargetItemId;
        private bool _unsealLoadoutAck;
        private ulong _inheritSourceItemId;
        private ulong _upgradeTierItemId;
        private uint _upgradeTierTargetConfigId;

        public void OpenPolishForItem(ulong itemId = 0, ulong proxyMasterPlayerId = 0)
        {
            if (_disposed) return;
            if (!IsVisible) Show(EquipmentPage.Polish);
            else _page = EquipmentPage.Polish;
            _modal = Modal.None;
            _polishItemId = itemId;
            _polishUseCharm = false;
            _polishAllowBound = false;
            _polishTargetTier = 0;
            _reforgeAllowBound = false;
            _polishProxyMasterId = proxyMasterPlayerId;
            _craft.ClearSelection();
            SkillCraftClient.Instance?.RefreshProxyStalls();
            Render();
            if (_craft.Rules == null && !_craft.LoadingRules) _craft.RefreshRules();
        }

        private void RenderPolish()
        {
            var rules = _craft.Rules;
            var masterySprite = SeasonEconomyUiArt.LoadCraftControl(
                SeasonEconomyUiArt.MasteryBadgeKey(rules?.ForgeMastery?.Tier ?? 1u));
            float masteryLabelX = 180f;
            if (masterySprite != null)
            {
                var masteryImg = QdaoUguiFactory.CreateImage("PolishMasteryIcon", _body, 172, 274, 96, 96, masterySprite, false);
                masteryImg.preserveAspect = true;
                masteryLabelX = 282f;
            }
            Label(_body, "PolishMasteryBadge", EquipmentScreenModel.FormatForgeMastery(rules?.ForgeMastery),
                masteryLabelX, 272, 1650f - masteryLabelX, 60, 36, color: Jade);
            var items = OwnedEquipment().Where(i => i.FixedAffixSlots.Count > 0 && i.Artifact == null).ToList();
            var audit = EquipmentScreenModel.BuildQualityAudit(items);
            string auditText = audit.PolishableSlots == 0
                ? UiText.Get(UiTextIds.UI_GAMEPLAY_0735)
                : UiText.Format(UiTextIds.UI_GAMEPLAY_0736,audit.SupremeSlots,audit.PolishableSlots)
                    + (audit.ExemptSpeedSlots > 0 ? UiText.Format(UiTextIds.UI_GAMEPLAY_0737,audit.ExemptSpeedSlots) : string.Empty)
                    + (audit.WorstCaseSandNeeded > 0
                        ? UiText.Format(UiTextIds.UI_GAMEPLAY_0738,audit.WorstCaseSandNeeded,audit.WorstCaseGoldNeeded)
                        : UiText.Get(UiTextIds.UI_GAMEPLAY_0739));
            Label(_body, "PolishAuditSummary", auditText, 1660, 272, 1140, 62, 30, true,
                audit.WorstCaseSandNeeded == 0 && audit.PolishableSlots > 0 ? SeasonEconomyUiArt.GoldHighlight : Ink);
            if (audit.LowestItemId != 0)
            {
                Button(_body, "PolishJumpLowest", UiText.Get(UiTextIds.UI_GAMEPLAY_0740), 2810, 270, 450, () =>
                {
                    if (_craft.Busy || _craft.Pending) return;
                    _polishItemId = audit.LowestItemId;
                    _polishSlot = audit.LowestSlot;
                    _polishTargetTier = 0;
                    _polishUseCharm = false;
                    _polishAllowBound = false;
                    _craft.ClearSelection();
                    Render();
                }, false, !_craft.Busy && !_craft.Pending);
            }
            Button(_body, "PolishOddsButton", UiText.Get(UiTextIds.UI_GAMEPLAY_0741), 3280, 270, 500, () =>
            {
                _modal = Modal.PolishOdds;
                Render();
                if (_craft.Rules == null && !_craft.LoadingRules) _craft.RefreshRules();
            });

            Panel(_body, "PolishItemsPaper", 130, 415, 860, 965);
            Label(_body, "PolishItemsTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0742), 200, 465, 720, 70, 48, color: Jade);
            if (_polishItemId == 0 || !items.Any(i => i.ItemId == _polishItemId))
            {
                _polishItemId = items.FirstOrDefault()?.ItemId ?? 0;
                _polishSlot = 0;
            }
            VirtualScroll(_body, "PolishItemList", 190, 560, 740, 760, items.Count, 165f, (rowRoot, i) =>
            {
                var item = items[i];
                bool selected = item.ItemId == _polishItemId;
                var row = ChoiceRow(rowRoot, "PolishItem_" + item.ItemId, "", 5, 0, 695, 145, () =>
                {
                    if (_craft.Busy || _craft.Pending) return;
                    _polishItemId = item.ItemId;
                    _polishSlot = 0;
                    _polishAllowBound = false;
                    _polishUseCharm = false;
                    _craft.ClearSelection();
                    Render();
                }, selected, !_craft.Pending && !_craft.Busy);
                Icon(row.transform, item, 12, 12, 115);
                var tbBadge = SeasonEconomyUiArt.LoadTradeSlice(item.Bound ? "badge_item_bound_b" : "badge_item_tradable_t");
                if (tbBadge != null)
                {
                    var badgeImg = QdaoUguiFactory.CreateImage("PolishItemTradeBadge", row.transform, 620, 36, 56, 56, tbBadge, false);
                    badgeImg.preserveAspect = true;
                }
                string bindText = item.Bound ? UiText.Get(UiTextIds.UI_GAMEPLAY_0743) : UiText.Get(UiTextIds.UI_CORELOOP_0094);
                Label(row.transform, "PolishItemLabel", UiText.Format(UiTextIds.UI_GAMEPLAY_0744, Name(item), item.EquipLevel, bindText), 145, 15, tbBadge != null ? 465 : 530, 115, 36, true);
            });
            if (items.Count == 0)
                Label(_body, "PolishItemsEmpty", UiText.Get(UiTextIds.UI_GAMEPLAY_0745), 210, 680, 700, 160, 42, true, Muted);

            var current = items.FirstOrDefault(i => i.ItemId == _polishItemId);
            Panel(_body, "PolishSlotsPaper", 1030, 415, 1180, 965);
            Label(_body, "PolishSlotsTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0746), 1110, 465, 980, 70, 48, color: Jade);
            if (current == null)
            {
                Label(_body, "PolishNoItemHint", UiText.Get(UiTextIds.UI_GAMEPLAY_0747), 1110, 620, 1000, 260, 44, true, Muted);
                return;
            }

            Icon(_body, current, 1110, 550, 180);
            string header = UiText.Format(UiTextIds.UI_GAMEPLAY_0748,Name(current),current.EquipLevel,(current.Bound ? UiText.Get(UiTextIds.UI_GAMEPLAY_0743) : UiText.Get(UiTextIds.UI_CORELOOP_0094)));
            bool hasSignature = current.CrafterPlayerId != 0;
            Label(_body, "PolishCurrentItem", header, 1320, 556, 820, hasSignature ? 84 : 175, 40, true);
            if (hasSignature)
            {
                string sigText = EquipmentScreenModel.FormatCrafterLine(current);
                var sealSprite = SeasonEconomyUiArt.LoadCraftControl("seal_master_signature");
                if (sealSprite != null)
                {
                    SeasonEconomyUiArt.CreateSlicedOrSimple(_body, "PolishMasterSealBg", 1320, 648, 640, 72,
                        sealSprite, new Color(0.95f, 0.91f, 0.80f, 0.95f));
                    Label(_body, "PolishMasterSealText", sigText,
                        1386, 654, 520, 60, 34, false, Jade);
                }
                else
                {
                    Label(_body, "PolishMasterSealText", sigText,
                        1320, 648, 820, 72, 36, false, Jade);
                }
            }

            var slots = current.FixedAffixSlots.OrderBy(s => s.Slot).ToList();
            if (slots.All(s => s.Slot != _polishSlot)) _polishSlot = slots.FirstOrDefault()?.Slot ?? 0;
            for (int i = 0; i < slots.Count && i < 2; ++i)
            {
                var slot = slots[i];
                var affix = slot.Selected;
                bool selected = slot.Slot == _polishSlot;
                float y = 760 + i * 285;
                string summary = affix == null
                    ? UiText.Format(UiTextIds.UI_GAMEPLAY_0749,EquipmentScreenModel.PoolName(slot.Pool),slot.Slot)
                    : UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, EquipmentScreenModel.PoolName(slot.Pool),
                        $"{affix.Name} {EquipmentScreenModel.AffixValue(affix)}{EquipmentScreenModel.FormatAffixQualityTag(affix)}");
                if (affix != null)
                {
                    string pity = EquipmentScreenModel.FormatPolishPity(affix);
                    if (!string.IsNullOrEmpty(pity)) summary += "\n" + pity;
                    else if (affix.PolishExempt) summary += UiText.Get(UiTextIds.UI_GAMEPLAY_0750);
                    else if (affix.QualityTier >= 5) summary += UiText.Get(UiTextIds.UI_GAMEPLAY_0751);
                }
                ChoiceRow(_body, "PolishSlot_" + slot.Slot, summary, 1100, y, 1040, 165, () =>
                {
                    if (_craft.Busy || _craft.Pending) return;
                    _polishSlot = slot.Slot;
                    _polishAllowBound = false;
                    RequestPolishPreview(current, slot);
                    Render();
                }, selected, !_craft.Pending && !_craft.Busy);

                if (affix != null)
                {
                    string tagKey = SeasonEconomyUiArt.QualityTagKey(affix.QualityTier);
                    var tagSprite = !string.IsNullOrEmpty(tagKey) ? SeasonEconomyUiArt.LoadCraftControl(tagKey) : null;
                    if (tagSprite != null)
                    {
                        SeasonEconomyUiArt.CreateSlicedOrSimple(_body, "PolishQualityTag_" + slot.Slot,
                            1100, y + 178, 240, 64, tagSprite, Cream);
                        var tagLbl = Label(_body, "PolishQualityTagText_" + slot.Slot,
                            EquipmentScreenModel.QualityTierName(affix.QualityTier, affix.QualityName),
                            1140, y + 182, 160, 56, 32, false, affix.QualityTier >= 5 ? SeasonEconomyUiArt.GoldHighlight : Jade);
                        tagLbl.alignment = TMPro.TextAlignmentOptions.Center;
                    }
                    if (!affix.PolishExempt && affix.QualityTier < 5 && affix.PolishPityLimit > 0)
                    {
                        SeasonEconomyUiArt.DrawPolishPityBar(_body, "PolishSlotPityBar_" + slot.Slot,
                            1358, y + 188, 360, 44, affix.PolishPityCount, affix.PolishPityLimit);
                    }
                    Button(_body, "PolishReforgeBtn_" + slot.Slot, UiText.Get(UiTextIds.UI_GAMEPLAY_0752), 1740, y + 170, 400, () =>
                    {
                        if (WriteBlocked) return;
                        _polishSlot = slot.Slot;
                        _reforgeTargetAffixId = 0;
                        _reforgeAllowBound = false;
                        _craft.ClearSelection();
                        _modal = Modal.Reforge;
                        Render();
                    }, false, !WriteBlocked);
                }
            }

            var selectedSlot = slots.FirstOrDefault(s => s.Slot == _polishSlot);
            var selectedAffix = selectedSlot?.Selected;
            Panel(_body, "PolishDeskPaper", 2250, 415, 1580, 965);
            Label(_body, "PolishDeskTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0753), 2330, 465, 980, 70, 48, color: Jade);
            if (selectedAffix != null && selectedAffix.QualityTier > 0)
            {
                var deskTag = SeasonEconomyUiArt.LoadCraftControl(SeasonEconomyUiArt.QualityTagKey(selectedAffix.QualityTier));
                if (deskTag != null)
                {
                    SeasonEconomyUiArt.CreateSlicedOrSimple(_body, "PolishDeskQualityTag", 3500, 466, 250, 68, deskTag, Cream);
                    var deskTagLbl = Label(_body, "PolishDeskQualityText",
                        EquipmentScreenModel.QualityTierName(selectedAffix.QualityTier, selectedAffix.QualityName),
                        3540, 470, 170, 60, 34, false, selectedAffix.QualityTier >= 5 ? SeasonEconomyUiArt.GoldHighlight : Jade);
                    deskTagLbl.alignment = TMPro.TextAlignmentOptions.Center;
                }
            }
            Label(_body, "PolishTierLadder", UiText.Get(UiTextIds.UI_GAMEPLAY_0754),
                2330, 542, 1420, 92, 34, true, Muted);
            if (selectedAffix != null && !selectedAffix.PolishExempt && selectedAffix.QualityTier < 5 && selectedAffix.PolishPityLimit > 0)
            {
                SeasonEconomyUiArt.DrawPolishPityBar(_body, "PolishDeskPityBar", 2330, 636, 700, 44,
                    selectedAffix.PolishPityCount, selectedAffix.PolishPityLimit);
                Label(_body, "PolishDeskPityText", EquipmentScreenModel.FormatPolishPity(selectedAffix),
                    3050, 636, 700, 46, 30, false,
                    selectedAffix.PolishPityCount + 1 >= selectedAffix.PolishPityLimit ? SeasonEconomyUiArt.GoldHighlight : Jade);
            }

            if (selectedAffix == null)
            {
                Label(_body, "PolishSlotEmptyHint", UiText.Get(UiTextIds.UI_GAMEPLAY_0755), 2330, 710, 1420, 120, 42, true, Muted);
                return;
            }
            if (selectedAffix.PolishExempt)
            {
                Label(_body, "PolishExemptHint", UiText.Get(UiTextIds.UI_GAMEPLAY_0756), 2330, 710, 1420, 120, 42, true, Jade);
                return;
            }
            if (selectedAffix.QualityTier >= 5)
            {
                Label(_body, "PolishMaxHint", UiText.Get(UiTextIds.UI_GAMEPLAY_0757),
                    2330, 710, 1420, 160, 42, true, Jade);
                return;
            }

            // 首次进入或切换参数后自动向服务端拉取权威预览，不本地猜测消耗。
            if (_polishUseCharm || (_polishTargetTier != 0 && _polishTargetTier <= selectedAffix.QualityTier))
                _polishTargetTier = 0;
            uint effectiveMaxAttempts = _polishTargetTier != 0 ? 8u : 0u;
            var choice = _craft.Choice;
            bool matchingChoice = choice?.Operation == EquipmentCraftChoice.Types.Operation.PolishAffix
                && choice.ItemId == current.ItemId && choice.AffixSlot == selectedSlot.Slot
                && choice.UseGuaranteeCharm == _polishUseCharm && choice.AllowBoundMaterials == _polishAllowBound
                && choice.ProxyMasterPlayerId == _polishProxyMasterId
                && choice.TargetQualityTier == _polishTargetTier && choice.MaxPolishAttempts == effectiveMaxAttempts;
            if (!matchingChoice && !_craft.LoadingPreview && !_craft.Busy && !_craft.Pending && string.IsNullOrEmpty(_craft.Error))
            {
                RequestPolishPreview(current, selectedSlot);
            }

            bool hasCharm = EquipmentScreenModel.OwnedCount(_client?.CharacterBag, _client?.Equipment,
                MmorpgClient.Game.SpiritShop.SpiritShopModels.ItemStarGuaranteeCharm) > 0;
            float charmBtnWidth = hasCharm ? 1420f : 960f;
            var charmBtn = Button(_body, "PolishCharmToggle", _polishUseCharm ? UiText.Get(UiTextIds.UI_GAMEPLAY_0758) : UiText.Get(UiTextIds.UI_GAMEPLAY_0759),
                2330, 684, charmBtnWidth, () =>
                {
                    if (_craft.Busy || _craft.Pending) return;
                    _polishUseCharm = !_polishUseCharm;
                    if (_polishUseCharm) _polishTargetTier = 0;
                    _polishAllowBound = false;
                    RequestPolishPreview(current, selectedSlot);
                    Render();
                }, _polishUseCharm, !_craft.Busy && !_craft.Pending);
            var charmIcon = SeasonEconomyUiArt.LoadCraftIcon("item_star_guarantee_charm");
            if (charmIcon != null)
            {
                var charmImg = QdaoUguiFactory.CreateImage("PolishCharmIcon", charmBtn.transform, 52, 26, 88, 88, charmIcon, false);
                charmImg.preserveAspect = true;
            }
            if (!hasCharm)
            {
                Button(_body, "PolishBuyCharmShortcut", UiText.Get(UiTextIds.UI_GAMEPLAY_0760), 3310, 684, 440, () =>
                {
                    Hide();
                    MmorpgClient.UI.Ugui.SpiritShop.SpiritShopUiRoot.Instance?.OpenTab(
                        MmorpgClient.Game.SpiritShop.SpiritShopModels.TabAdvancement,
                        MmorpgClient.Game.SpiritShop.SpiritShopModels.GoodsStarGuaranteeCharm);
                });
            }

            // V3 智能定档连磨目标选择行（定星符开启时自动锁定单次）
            var batchIcon = SeasonEconomyUiArt.LoadCraftIcon("icon_batch_polish");
            float modeStartX = 2330f;
            if (batchIcon != null)
            {
                var bImg = QdaoUguiFactory.CreateImage("PolishBatchIcon", _body, 2330, 816, 68, 68, batchIcon, false);
                bImg.preserveAspect = true;
                modeStartX = 2408f;
            }
            (uint tier, string label)[] batchModes = { (0u, UiText.Get(UiTextIds.UI_GAMEPLAY_0761)), (3u, UiText.Get(UiTextIds.UI_GAMEPLAY_0762)), (4u, UiText.Get(UiTextIds.UI_GAMEPLAY_0763)), (5u, UiText.Get(UiTextIds.UI_GAMEPLAY_0764)) };
            float pillW = (3750f - modeStartX - 36f) / 4f;
            for (int m = 0; m < batchModes.Length; ++m)
            {
                uint targetTier = batchModes[m].tier;
                bool validTarget = targetTier == 0 || (!_polishUseCharm && targetTier > selectedAffix.QualityTier);
                Button(_body, "PolishMode_" + targetTier, batchModes[m].label,
                    modeStartX + m * (pillW + 12f), 800, pillW, () =>
                    {
                        if (_craft.Busy || _craft.Pending) return;
                        _polishTargetTier = targetTier;
                        _polishAllowBound = false;
                        RequestPolishPreview(current, selectedSlot);
                        Render();
                    }, _polishTargetTier == targetTier, validTarget && !_craft.Busy && !_craft.Pending);
            }

            var forgeMasters = ActiveForgeMasters();
            var selectedForgeMaster = _polishProxyMasterId != 0
                ? forgeMasters.FirstOrDefault(m => m.MasterPlayerId == _polishProxyMasterId)
                : null;
            if (selectedForgeMaster?.ViewerGetsFreeProxy == true)
            {
                var freeBadge = SeasonEconomyUiArt.LoadCraftControl("badge_team_free_proxy");
                if (freeBadge != null)
                {
                    SeasonEconomyUiArt.CreateSlicedOrSimple(_body, "PolishFreeProxyBadge",
                        3248, 472, 236, 56, freeBadge, Color.white);
                    var freeLbl = Label(_body, "PolishFreeProxyBadgeText",
                        UiText.Get(UiTextIds.UI_GAMEPLAY_0765), 3272, 472, 188, 56, 28, false, SeasonEconomyUiArt.GoldText);
                    QdaoUguiTheme.ApplyEmphasisTypography(freeLbl, true);
                    freeLbl.alignment = TMPro.TextAlignmentOptions.Center;
                }
            }
            string masterLabel = _polishProxyMasterId == 0
                ? UiText.Get(UiTextIds.UI_GAMEPLAY_0766)
                : FormatSelectedForgeMaster(forgeMasters, _polishProxyMasterId);
            Button(_body, "PolishProxyCycle", masterLabel, 2330, 915, 700, () =>
            {
                if (_craft.Busy || _craft.Pending) return;
                CycleForgeMaster(forgeMasters);
                RequestPolishPreview(current, selectedSlot);
                Render();
            }, _polishProxyMasterId != 0, !_craft.Busy && !_craft.Pending);
            Button(_body, "PolishProxyRefresh", UiText.Get(UiTextIds.UI_GAMEPLAY_0767), 3045, 915, 350, () =>
            {
                SkillCraftClient.Instance?.RefreshProxyStalls();
                Render();
            });
            Button(_body, "PolishOpenStalls", UiText.Get(UiTextIds.UI_GAMEPLAY_0768), 3405, 915, 350, () =>
            {
                Hide();
                SkillUiRoot.OpenProxyStalls();
            });

            var preview = _craft.Preview;
            string previewText = EquipmentScreenModel.FormatCraftPreviewSummary(preview);
            if (preview != null && !preview.Available && preview.UnavailableTip != 0)
                previewText += "\n" + PlayerFeaturesClient.DescribeEquipTip(UiText.Get(UiTextIds.UI_GAMEPLAY_0769), new TipInfoMessage { Id = preview.UnavailableTip });
            string lastRecap = EquipmentScreenModel.FormatPolishReceiptSummary(_craft.LastApplied);
            if (!string.IsNullOrEmpty(lastRecap))
                previewText += "\n" + lastRecap;
            Label(_body, "PolishPreviewCost", previewText, 2330, 1030, 1420, 175, 32, true,
                preview?.Available == true ? Jade : Danger);

            if (_craft.RequiresBindConfirmation)
            {
                Button(_body, "PolishBindConfirmOpen", UiText.Get(UiTextIds.UI_GAMEPLAY_0770), 2330, 1215, 840, () =>
                {
                    _bindConfirmForReforge = false;
                    _bindConfirmAcknowledged = false;
                    _modal = Modal.BindConfirm;
                    Render();
                }, true, !WriteBlocked);
            }
            bool canPolish = _craft.CanCommit && !WriteBlocked && matchingChoice;
            string commitLabel = _craft.Busy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0771) : (_polishTargetTier != 0
                ? UiText.Format(UiTextIds.UI_GAMEPLAY_0772,EquipmentScreenModel.QualityTierName(_polishTargetTier)) : UiText.Get(UiTextIds.UI_GAMEPLAY_0773));
            Button(_body, "PolishCommit", commitLabel, 3190, 1215, 560,
                () => { if (canPolish) _craft.Commit(); }, true, canPolish);
        }

        private void RequestPolishPreview(BagItemInfo item, EquipFixedAffixSlotInfo slot)
        {
            var affix = slot?.Selected;
            if (item == null || slot == null || affix == null || affix.PolishExempt || affix.QualityTier >= 5) return;
            uint targetTier = _polishUseCharm || _polishTargetTier <= affix.QualityTier ? 0u : _polishTargetTier;
            uint maxAttempts = targetTier != 0 ? 8u : 0u;
            _craft.SelectPolishAffix(item.ItemId, slot.Slot, _polishUseCharm, _polishAllowBound,
                _polishProxyMasterId, affix.PolishPityCount, targetTier, maxAttempts);
        }

        private static List<CraftProxyStallInfo> ActiveForgeMasters()
        {
            var stalls = SkillCraftClient.Instance?.ProxyStalls;
            if (stalls == null) return new List<CraftProxyStallInfo>();
            return stalls.Where(s => s != null && s.ForgeMasteryTier >= SkillCraftModels.MasterTier && s.ProxyForgeFeeGold > 0).ToList();
        }

        private void CycleForgeMaster(List<CraftProxyStallInfo> masters)
        {
            if (masters.Count == 0) { _polishProxyMasterId = 0; return; }
            if (_polishProxyMasterId == 0) { _polishProxyMasterId = masters[0].MasterPlayerId; return; }
            int idx = masters.FindIndex(m => m.MasterPlayerId == _polishProxyMasterId);
            _polishProxyMasterId = idx < 0 || idx + 1 >= masters.Count ? 0 : masters[idx + 1].MasterPlayerId;
        }

        private static string FormatSelectedForgeMaster(List<CraftProxyStallInfo> masters, ulong id)
        {
            var found = masters.FirstOrDefault(m => m.MasterPlayerId == id);
            if (found == null) return UiText.Format(UiTextIds.UI_GAMEPLAY_0774,id);
            string feeLabel = found.ViewerGetsFreeProxy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0775) : UiText.Format(UiTextIds.UI_GAMEPLAY_0776,found.ProxyForgeFeeGold);
            return UiText.Format(UiTextIds.UI_GAMEPLAY_0777,SkillCraftModels.MasterDisplayName(0, found.MasterName, found.MasterPlayerId),EquipDisplay.FormatSuccessRate(found.TopQualityRateBps),feeLabel);
        }

        private void RenderPolishOddsModal()
        {
            Label(_modalLayer, "PolishOddsTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0778), 750, 210, 2380, 100, 62, color: Jade);
            TextLines(_modalLayer, "PolishOddsLines", EquipmentScreenModel.FormatQualityOddsLines(_craft.Rules),
                750, 350, 2400, 860, 42);
            Button(_modalLayer, "PolishOddsClose", UiText.Get(UiTextIds.UI_GAMEPLAY_0779), 1620, 1280, 700, CloseModal, true);
        }

        private void RenderReforgeModal()
        {
            var item = FindItem(_polishItemId);
            var position = item?.FixedAffixSlots.FirstOrDefault(s => s.Slot == _polishSlot);
            var currentAffix = position?.Selected;
            Label(_modalLayer, "ReforgeTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0780), 750, 195, 2380, 90, 60, color: Jade);
            Label(_modalLayer, "ReforgeBanner",
                currentAffix == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_0781) :
                UiText.Format(UiTextIds.UI_GAMEPLAY_0782,currentAffix.Name,EquipmentScreenModel.AffixValue(currentAffix),EquipmentScreenModel.FormatAffixQualityTag(currentAffix)),
                750, 300, 2400, 80, 38, true, Jade);

            var candidates = _craft.Rules?.Affixes
                .Where(a => a.Pool == position?.Pool)
                .OrderBy(a => a.AffixId).ToList() ?? new List<EquipFixedAffixInfo>();
            VirtualScroll(_modalLayer, "ReforgeCandidateList", 740, 410, 1250, 740, candidates.Count, 155f, (rowRoot, i) =>
            {
                var affix = candidates[i];
                bool occupied = item != null && item.FixedAffixSlots.Any(s => s.Selected?.AffixId == affix.AffixId);
                string label = $"{affix.Name}  {EquipmentScreenModel.AffixValue(affix)}" + (occupied ? UiText.Get(UiTextIds.UI_GAMEPLAY_0783) : "");
                ChoiceRow(rowRoot, "ReforgeOption_" + affix.AffixId, label, 5, 0, 1190, 138, () =>
                {
                    if (_craft.Busy || _craft.Pending) return;
                    _reforgeTargetAffixId = affix.AffixId;
                    _reforgeAllowBound = false;
                    _craft.SelectReforgeAffix(_polishItemId, _polishSlot, affix.AffixId, false);
                    Render();
                }, _reforgeTargetAffixId == affix.AffixId, !occupied && currentAffix != null && !_craft.Busy && !_craft.Pending);
            });

            var preview = _craft.Preview;
            string costText = EquipmentScreenModel.FormatCraftPreviewSummary(preview);
            if (preview != null && !preview.Available && preview.UnavailableTip != 0)
                costText += "\n" + PlayerFeaturesClient.DescribeEquipTip(UiText.Get(UiTextIds.UI_GAMEPLAY_0784), new TipInfoMessage { Id = preview.UnavailableTip });
            Label(_modalLayer, "ReforgePreviewCost", costText, 2080, 430, 1080, 520, 38, true,
                preview?.Available == true ? Jade : Danger);

            if (_craft.RequiresBindConfirmation)
            {
                Button(_modalLayer, "ReforgeBindConfirmOpen", UiText.Get(UiTextIds.UI_GAMEPLAY_0770), 2080, 1020, 1020, () =>
                {
                    _bindConfirmForReforge = true;
                    _bindConfirmAcknowledged = false;
                    _modal = Modal.BindConfirm;
                    Render();
                }, true, !WriteBlocked);
            }

            bool canCommit = _craft.CanCommit && !WriteBlocked
                && preview?.Choice?.Operation == EquipmentCraftChoice.Types.Operation.ReforgeAffix
                && preview.Choice.ItemId == _polishItemId && preview.Choice.AffixSlot == _polishSlot
                && preview.Choice.AffixId == _reforgeTargetAffixId
                && preview.Choice.AllowBoundMaterials == _reforgeAllowBound;
            Button(_modalLayer, "ReforgeCancel", UiText.Get(UiTextIds.COMMON_CANCEL), 870, 1280, 700, CloseModal);
            Button(_modalLayer, "ReforgeCommit", _craft.Busy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0785) : UiText.Get(UiTextIds.UI_GAMEPLAY_0786), 2280, 1280, 850,
                () => { if (canCommit) _craft.Commit(); }, true, canCommit);
        }

        private void RenderBindConfirmModal()
        {
            Label(_modalLayer, "BindConfirmTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0787), 750, 190, 2380, 90, 64, color: Danger);
            var alertBanner = SeasonEconomyUiArt.LoadTradeSlice("diff_alert_banner");
            if (alertBanner != null)
                SeasonEconomyUiArt.CreateSlicedOrSimple(_modalLayer, "BindConfirmAlertBanner", 760, 286, 2380, 96,
                    alertBanner, new Color(0.98f, 0.90f, 0.84f, 0.95f));
            var badgeT = SeasonEconomyUiArt.LoadTradeSlice("badge_item_tradable_t");
            var badgeB = SeasonEconomyUiArt.LoadTradeSlice("badge_item_bound_b");
            if (badgeT != null && badgeB != null)
            {
                var tImg = QdaoUguiFactory.CreateImage("BindConfirmFromT", _modalLayer, 1520, 296, 76, 76, badgeT, false);
                tImg.preserveAspect = true;
                var arrow = Label(_modalLayer, "BindConfirmArrow", UiText.Get(UiTextIds.UI_GAMEPLAY_0788), 1620, 306, 620, 56, 38, false, Danger);
                arrow.alignment = TMPro.TextAlignmentOptions.Center;
                var bImg = QdaoUguiFactory.CreateImage("BindConfirmToB", _modalLayer, 2260, 296, 76, 76, badgeB, false);
                bImg.preserveAspect = true;
            }
            Label(_modalLayer, "BindConfirmBody",
                UiText.Get(UiTextIds.UI_GAMEPLAY_0789),
                760, 404, 1500, 320, 42, true, Ink);

            // 右侧官方小额「解封剥离符」边界明示卡片（不洗白 B 材料）
            Panel(_modalLayer, "BindConfirmUnsealCard", 2300, 404, 840, 320);
            var unsealSprite = SeasonEconomyUiArt.LoadTradeSlice("icon_unseal_talisman");
            if (unsealSprite != null)
            {
                var uImg = QdaoUguiFactory.CreateImage("BindConfirmUnsealIcon", _modalLayer, 2336, 444, 150, 150, unsealSprite, false);
                uImg.preserveAspect = true;
            }
            Label(_modalLayer, "BindConfirmUnsealTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0790), 2506, 434, 600, 58, 40, false, Jade);
            Label(_modalLayer, "BindConfirmUnsealDesc",
                UiText.Get(UiTextIds.UI_GAMEPLAY_0791),
                2506, 496, 600, 210, 32, true, Muted);

            Button(_modalLayer, "BindConfirmToggle",
                _bindConfirmAcknowledged ? UiText.Get(UiTextIds.UI_GAMEPLAY_0792) : UiText.Get(UiTextIds.UI_GAMEPLAY_0793),
                760, 770, 2380, () =>
                {
                    _bindConfirmAcknowledged = !_bindConfirmAcknowledged;
                    Render();
                }, _bindConfirmAcknowledged);

            // 错位防手滑布局：左侧取消，右侧「长按 2 秒确认绑定」轨道
            Button(_modalLayer, "BindConfirmCancel", UiText.Get(UiTextIds.UI_GAMEPLAY_0794), 820, 1180, 680, () =>
            {
                _modal = _bindConfirmForReforge ? Modal.Reforge : Modal.None;
                Render();
            });

            const float holdW = 1040f;
            const float holdH = 160f;
            var holdRoot = QdaoUguiFactory.CreateRect("BindConfirmHoldProceed", _modalLayer, 2060, 1170, holdW, holdH);
            var trackSprite = SeasonEconomyUiArt.LoadTradeSlice("hold_confirm_button_track");
            var trackImg = holdRoot.gameObject.AddComponent<Image>();
            trackImg.sprite = trackSprite;
            trackImg.color = trackSprite != null ? Color.white : new Color(0.84f, 0.72f, 0.52f, 1f);
            trackImg.type = Image.Type.Simple;
            trackImg.raycastTarget = true;

            float padX = 28f;
            float padY = 22f;
            float innerW = holdW - padX * 2f;
            float innerH = holdH - padY * 2f;
            var fillClip = QdaoUguiFactory.CreateRect("HoldProgressClip", holdRoot, padX, padY, 0f, innerH);
            fillClip.gameObject.AddComponent<RectMask2D>();
            var fillBar = QdaoUguiFactory.CreateImage("HoldProgressFill", fillClip, 0f, 0f, innerW, innerH, null, false);
            fillBar.color = new Color(0.76f, 0.30f, 0.20f, 0.72f);

            var holdLabel = Label(holdRoot, "HoldConfirmLabel",
                _bindConfirmAcknowledged ? UiText.Get(UiTextIds.UI_GAMEPLAY_0795) : UiText.Get(UiTextIds.UI_GAMEPLAY_0796),
                30f, 0f, holdW - 60f, holdH, 42, false, Ink);
            holdLabel.alignment = TMPro.TextAlignmentOptions.Center;

            var holdBehaviour = holdRoot.gameObject.AddComponent<HoldToConfirmButtonBehaviour>();
            holdBehaviour.Configure(
                fillClip,
                innerW,
                holdLabel,
                trackImg,
                idleLabel: UiText.Get(UiTextIds.UI_GAMEPLAY_0795),
                disabledLabel: UiText.Get(UiTextIds.UI_GAMEPLAY_0796),
                interactable: _bindConfirmAcknowledged,
                onCompleted: () =>
                {
                    if (!_bindConfirmAcknowledged) return;
                    if (_bindConfirmForReforge)
                    {
                        _reforgeAllowBound = true;
                        _modal = Modal.Reforge;
                        _craft.SelectReforgeAffix(_polishItemId, _polishSlot, _reforgeTargetAffixId, true);
                    }
                    else
                    {
                        _polishAllowBound = true;
                        _modal = Modal.None;
                        var item = FindItem(_polishItemId);
                        var slot = item?.FixedAffixSlots.FirstOrDefault(s => s.Slot == _polishSlot);
                        RequestPolishPreview(item, slot);
                    }
                    Render();
                });

            Label(_modalLayer, "BindConfirmHoldHint", UiText.Get(UiTextIds.UI_GAMEPLAY_0797),
                2060, 1344, holdW, 56, 30, false, Muted).alignment = TMPro.TextAlignmentOptions.Center;
        }

        private void OpenEnhanceBindConfirm(ulong itemId)
        {
            if (WriteBlocked || itemId == 0) return;
            _enhanceBindItemId = itemId;
            _bindConfirmAcknowledged = false;
            _modal = Modal.EnhanceBindConfirm;
            Render();
        }

        private void OpenUnsealConfirm(ulong itemId)
        {
            if (WriteBlocked || itemId == 0) return;
            _talismanTargetItemId = itemId;
            _unsealLoadoutAck = false;
            _craft.SelectUnsealToTradable(itemId);
            _modal = Modal.UnsealConfirm;
            Render();
        }

        private void OpenInheritEnhance(ulong targetItemId)
        {
            if (WriteBlocked || targetItemId == 0) return;
            _talismanTargetItemId = targetItemId;
            _inheritSourceItemId = 0;
            _craft.ClearSelection();
            var target = FindItem(targetItemId);
            var firstSource = OwnedEquipment().FirstOrDefault(src =>
                target != null && src.ItemId != target.ItemId &&
                src.EquipKind == target.EquipKind && src.EquipProfile == target.EquipProfile &&
                src.EquipLevel == target.EquipLevel && src.EnhanceLevel > target.EnhanceLevel);
            if (firstSource != null)
            {
                _inheritSourceItemId = firstSource.ItemId;
                _craft.SelectInheritEnhance(_talismanTargetItemId, _inheritSourceItemId);
            }
            _modal = Modal.InheritEnhance;
            Render();
        }

        private void RenderEnhanceBindConfirmModal()
        {
            var item = FindItem(_enhanceBindItemId);
            Label(_modalLayer, "EnhanceBindTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0798), 750, 190, 2380, 90, 62, color: Danger);
            var alertBanner = SeasonEconomyUiArt.LoadTradeSlice("diff_alert_banner");
            if (alertBanner != null)
                SeasonEconomyUiArt.CreateSlicedOrSimple(_modalLayer, "EnhanceBindAlertBanner", 760, 286, 2380, 96,
                    alertBanner, new Color(0.98f, 0.90f, 0.84f, 0.95f));
            var badgeT = SeasonEconomyUiArt.LoadTradeSlice("badge_item_tradable_t");
            var badgeB = SeasonEconomyUiArt.LoadTradeSlice("badge_item_bound_b");
            if (badgeT != null && badgeB != null)
            {
                QdaoUguiFactory.CreateImage("EnhanceBindFromT", _modalLayer, 1520, 296, 76, 76, badgeT, false).preserveAspect = true;
                var arrow = Label(_modalLayer, "EnhanceBindArrow", UiText.Get(UiTextIds.UI_GAMEPLAY_0799), 1620, 306, 620, 56, 38, false, Danger);
                arrow.alignment = TMPro.TextAlignmentOptions.Center;
                QdaoUguiFactory.CreateImage("EnhanceBindToB", _modalLayer, 2260, 296, 76, 76, badgeB, false).preserveAspect = true;
            }
            ulong tradableStone = item?.EnhanceNext?.TradableMaterialAvailable ?? 0;
            uint needStone = item?.EnhanceNext?.MaterialCount ?? 0;
            Label(_modalLayer, "EnhanceBindBody",
                UiText.Format(UiTextIds.UI_GAMEPLAY_0800,Name(item),tradableStone,needStone)
                + UiText.Get(UiTextIds.UI_GAMEPLAY_0801),
                760, 412, 2380, 320, 42, true, Ink);

            Button(_modalLayer, "EnhanceBindToggle",
                _bindConfirmAcknowledged ? UiText.Get(UiTextIds.UI_GAMEPLAY_0802) : UiText.Get(UiTextIds.UI_GAMEPLAY_0803),
                760, 776, 2380, () => { _bindConfirmAcknowledged = !_bindConfirmAcknowledged; Render(); }, _bindConfirmAcknowledged);

            Button(_modalLayer, "EnhanceBindCancel", UiText.Get(UiTextIds.UI_GAMEPLAY_0794), 820, 1180, 680, CloseModal);

            const float holdW = 1040f;
            const float holdH = 160f;
            var holdRoot = QdaoUguiFactory.CreateRect("EnhanceBindHoldProceed", _modalLayer, 2060, 1170, holdW, holdH);
            var trackSprite = SeasonEconomyUiArt.LoadTradeSlice("hold_confirm_button_track");
            var trackImg = holdRoot.gameObject.AddComponent<Image>();
            trackImg.sprite = trackSprite;
            trackImg.color = trackSprite != null ? Color.white : new Color(0.84f, 0.72f, 0.52f, 1f);
            trackImg.type = Image.Type.Simple;
            trackImg.raycastTarget = true;

            float padX = 28f, padY = 22f, innerW = holdW - padX * 2f, innerH = holdH - padY * 2f;
            var fillClip = QdaoUguiFactory.CreateRect("EnhanceHoldClip", holdRoot, padX, padY, 0f, innerH);
            fillClip.gameObject.AddComponent<RectMask2D>();
            var fillBar = QdaoUguiFactory.CreateImage("EnhanceHoldFill", fillClip, 0f, 0f, innerW, innerH, null, false);
            fillBar.color = new Color(0.76f, 0.30f, 0.20f, 0.72f);

            var holdLabel = Label(holdRoot, "EnhanceHoldLabel",
                _bindConfirmAcknowledged ? UiText.Get(UiTextIds.UI_GAMEPLAY_0804) : UiText.Get(UiTextIds.UI_GAMEPLAY_0796),
                30f, 0f, holdW - 60f, holdH, 42, false, Ink);
            holdLabel.alignment = TMPro.TextAlignmentOptions.Center;

            holdRoot.gameObject.AddComponent<HoldToConfirmButtonBehaviour>().Configure(
                fillClip, innerW, holdLabel, trackImg,
                idleLabel: UiText.Get(UiTextIds.UI_GAMEPLAY_0804),
                disabledLabel: UiText.Get(UiTextIds.UI_GAMEPLAY_0796),
                interactable: _bindConfirmAcknowledged && !WriteBlocked,
                onCompleted: () =>
                {
                    if (!_bindConfirmAcknowledged || WriteBlocked) return;
                    _modal = Modal.None;
                    _forge.Enhance(allowBoundMaterials: true);
                    Render();
                });
            Label(_modalLayer, "EnhanceBindHoldHint", UiText.Get(UiTextIds.UI_GAMEPLAY_0797),
                2060, 1344, holdW, 56, 30, false, Muted).alignment = TMPro.TextAlignmentOptions.Center;
        }

        private void RenderUnsealConfirmModal()
        {
            var item = FindItem(_talismanTargetItemId);
            Label(_modalLayer, "UnsealTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0805), 750, 195, 2380, 90, 60, color: Jade);
            var unsealIcon = SeasonEconomyUiArt.LoadTradeSlice("icon_unseal_talisman");
            if (unsealIcon != null)
                QdaoUguiFactory.CreateImage("UnsealIconArt", _modalLayer, 760, 320, 220, 220, unsealIcon, false).preserveAspect = true;
            var loadoutSchemes = EquipLoadoutModel.ReferencedSchemesOf(_client?.EquipLoadouts, _talismanTargetItemId);
            string loadoutWarn = loadoutSchemes.Count == 0
                ? string.Empty
                : "\n· " + EquipLoadoutModel.FormatItemProtectionWarning(loadoutSchemes, UiText.Get(UiTextIds.UI_GAMEPLAY_0806));
            Label(_modalLayer, "UnsealDesc",
                UiText.Format(UiTextIds.UI_GAMEPLAY_0807,Name(item),item?.EnhanceLevel ?? 0)
                + UiText.Get(UiTextIds.UI_GAMEPLAY_0808)
                + UiText.Get(UiTextIds.UI_GAMEPLAY_0809)
                + UiText.Get(UiTextIds.UI_GAMEPLAY_0810)
                + UiText.Get(UiTextIds.UI_GAMEPLAY_0811) + loadoutWarn,
                1020, 315, 2100, 440, 40, true, Ink);

            var preview = _craft.Preview;
            string costText = EquipmentScreenModel.FormatCraftPreviewSummary(preview);
            if (preview != null && !preview.Available && preview.UnavailableTip != 0)
                costText += "\n" + PlayerFeaturesClient.DescribeEquipTip(UiText.Get(UiTextIds.UI_GAMEPLAY_0812), new TipInfoMessage { Id = preview.UnavailableTip });
            Label(_modalLayer, "UnsealPreview", costText, 760, 770, 2360, 210, 38, true, preview?.Available == true ? Jade : Danger);

            if (loadoutSchemes.Count > 0)
            {
                string ackText = (_unsealLoadoutAck ? "✓ " : "□ ")
                    + UiText.Format(UiTextIds.UI_GAMEPLAY_0813,string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR), loadoutSchemes));
                ChoiceRow(_modalLayer, "UnsealLoadoutAck", ackText, 760, 1015, 2360, 118,
                    () => { _unsealLoadoutAck = !_unsealLoadoutAck; Render(); },
                    selected: _unsealLoadoutAck);
            }

            bool canCommit = _craft.CanCommit && !WriteBlocked
                && (loadoutSchemes.Count == 0 || _unsealLoadoutAck)
                && preview?.Choice?.Operation == EquipmentCraftChoice.Types.Operation.UnsealToTradable
                && preview.Choice.ItemId == _talismanTargetItemId;
            ulong ownedUnseal = preview?.Material?.Available
                ?? (ulong)EquipmentScreenModel.OwnedCount(_client?.CharacterBag, _client?.Equipment, 3409u);
            Button(_modalLayer, "UnsealCancel", UiText.Get(UiTextIds.UI_GAMEPLAY_0794), 860, 1220, 720, CloseModal);
            var spiritShop = MmorpgClient.UI.Ugui.SpiritShop.SpiritShopUiRoot.Instance;
            if (ownedUnseal == 0 && spiritShop?.Client?.IsSupported == true)
            {
                Button(_modalLayer, "UnsealBuyInShop", UiText.Get(UiTextIds.UI_GAMEPLAY_0814), 1640, 1220, 480, () =>
                {
                    CloseModal();
                    Hide();
                    spiritShop.OpenTab(MmorpgClient.Game.SpiritShop.SpiritShopModels.TabAdvancement,
                        MmorpgClient.Game.SpiritShop.SpiritShopModels.GoodsUnsealTalisman);
                }, primary: false, enabled: !WriteBlocked);
            }
            Button(_modalLayer, "UnsealCommit", _craft.Busy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0815) : UiText.Get(UiTextIds.UI_GAMEPLAY_0816), 2160, 1220, 960,
                () => { if (canCommit) _craft.Commit(); }, true, canCommit);
        }

        private void RenderInheritEnhanceModal()
        {
            var target = FindItem(_talismanTargetItemId);
            var sources = OwnedEquipment().Where(src =>
                target != null && src.ItemId != target.ItemId &&
                src.EquipKind == target.EquipKind && src.EquipProfile == target.EquipProfile &&
                src.EquipLevel == target.EquipLevel && src.EnhanceLevel > target.EnhanceLevel).ToList();

            var selectedSource = sources.FirstOrDefault(s => s.ItemId == _inheritSourceItemId);
            if (selectedSource == null && sources.Count > 0)
            {
                selectedSource = sources[0];
                _inheritSourceItemId = selectedSource.ItemId;
                if (_craft.Choice?.Operation != EquipmentCraftChoice.Types.Operation.InheritEnhance
                    || _craft.Choice.ItemId != _talismanTargetItemId
                    || _craft.Choice.SourceItemId != _inheritSourceItemId)
                {
                    _craft.SelectInheritEnhance(_talismanTargetItemId, _inheritSourceItemId);
                }
            }

            var preview = _craft.Preview;
            var panelSprite = SeasonEconomyUiArt.LoadTradeV2Slice("panel_09_equip_inherit");
            var talismanSprite = SeasonEconomyUiArt.LoadTradeV2Slice("icon_inherit_talisman");
            bool canCommit = _craft.CanCommit && !WriteBlocked
                && preview?.Choice?.Operation == EquipmentCraftChoice.Types.Operation.InheritEnhance
                && preview.Choice.ItemId == _talismanTargetItemId
                && preview.Choice.SourceItemId == _inheritSourceItemId;

            if (panelSprite != null)
            {
                // 按 MANIFEST 1932×814 原图画布等比映射至模态层 (340, 130, 3280, 1382)，保持原图槽位与按钮对齐
                const float x0 = 340f, y0 = 130f, w = 3280f, h = 1382f, s = w / 1932f;
                var frameImg = QdaoUguiFactory.CreateImage("InheritPanel09Art", _modalLayer, x0, y0, w, h, panelSprite, false);
                frameImg.preserveAspect = true;

                var titleLbl = Label(_modalLayer, "InheritTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0425),
                    x0 + 680f * s, y0 + 22f * s, 572f * s, 74f * s, 56f, false, Cream);
                titleLbl.alignment = TMPro.TextAlignmentOptions.Center;

                // 右侧关闭按钮热区对齐原图 (1736, 162)
                var closeHotspot = QdaoUguiFactory.CreateRect("InheritCloseHotspot", _modalLayer,
                    x0 + 1692f * s, y0 + 118f * s, 88f * s, 88f * s);
                var closeImg = closeHotspot.gameObject.AddComponent<Image>();
                closeImg.color = new Color(1f, 1f, 1f, 0f);
                var closeBtn = closeHotspot.gameObject.AddComponent<Button>();
                closeBtn.transition = Selectable.Transition.None;
                closeBtn.onClick.AddListener(CloseModal);

                // 左槽：源装备（中心 494, 356）
                Label(_modalLayer, "InheritSrcHeading", UiText.Get(UiTextIds.UI_GAMEPLAY_0817), x0 + 304f * s, y0 + 190f * s, 260f * s, 44f * s, 40f, false, Jade);
                if (sources.Count > 1)
                {
                    int curIdx = Math.Max(0, sources.FindIndex(sItem => sItem.ItemId == _inheritSourceItemId));
                    Button(_modalLayer, "InheritSrcCycle", UiText.Format(UiTextIds.UI_GAMEPLAY_0818,curIdx + 1,sources.Count),
                        x0 + 470f * s, y0 + 186f * s, 240f * s, () =>
                        {
                            if (_craft.Busy || _craft.Pending) return;
                            var next = sources[(curIdx + 1) % sources.Count];
                            _inheritSourceItemId = next.ItemId;
                            _craft.SelectInheritEnhance(_talismanTargetItemId, _inheritSourceItemId);
                            Render();
                        }, false, !_craft.Busy && !_craft.Pending);
                }
                if (selectedSource != null)
                {
                    Icon(_modalLayer, selectedSource, x0 + 422f * s, y0 + 284f * s, 144f * s);
                    string srcPity = selectedSource.EnhanceNext?.PityLimit > 0
                        ? UiText.Format(UiTextIds.UI_GAMEPLAY_0819,selectedSource.EnhancePityCount,selectedSource.EnhanceNext.PityLimit)
                        : (selectedSource.Bound ? UiText.Get(UiTextIds.UI_CORELOOP_0095) : UiText.Get(UiTextIds.UI_CORELOOP_0094));
                    Label(_modalLayer, "InheritSrcFooter", $"{Name(selectedSource)} +{selectedSource.EnhanceLevel}  ·  {srcPity}",
                        x0 + 278f * s, y0 + 476f * s, 434f * s, 48f * s, 32f, false, Ink);
                }
                else
                {
                    var emptyLbl = Label(_modalLayer, "InheritSrcEmpty", UiText.Get(UiTextIds.UI_GAMEPLAY_0820),
                        x0 + 360f * s, y0 + 312f * s, 270f * s, 100f * s, 32f, true, Muted);
                    emptyLbl.alignment = TMPro.TextAlignmentOptions.Center;
                }

                // 中央符箓消耗槽（中心 966, 390）
                if (talismanSprite != null)
                {
                    var tImg = QdaoUguiFactory.CreateImage("InheritTalismanIcon", _modalLayer,
                        x0 + 912f * s, y0 + 336f * s, 108f * s, 108f * s, talismanSprite, false);
                    tImg.preserveAspect = true;
                }
                ulong ownedTalisman = preview?.Material?.Available
                    ?? (ulong)EquipmentScreenModel.OwnedCount(_client?.CharacterBag, _client?.Equipment, 3410u);
                string consumeText = UiText.Format(UiTextIds.UI_GAMEPLAY_0821,ownedTalisman);
                if (preview != null && !preview.Available && preview.UnavailableTip != 0)
                    consumeText += "\n" + PlayerFeaturesClient.DescribeEquipTip(UiText.Get(UiTextIds.UI_GAMEPLAY_0822), new TipInfoMessage { Id = preview.UnavailableTip });
                var midLbl = Label(_modalLayer, "InheritConsumableLabel", consumeText,
                    x0 + 756f * s, y0 + 452f * s, 420f * s, 100f * s, 28f, true,
                    preview?.Available == true ? Ink : Danger);
                midLbl.alignment = TMPro.TextAlignmentOptions.Center;

                // 右槽：目标副套（中心 1420, 356）
                Label(_modalLayer, "InheritDstHeading", UiText.Get(UiTextIds.UI_GAMEPLAY_0823), x0 + 1230f * s, y0 + 190f * s, 340f * s, 44f * s, 40f, false, Jade);
                if (target != null)
                {
                    Icon(_modalLayer, target, x0 + 1348f * s, y0 + 284f * s, 144f * s);
                    uint dstAfter = selectedSource != null ? selectedSource.EnhanceLevel : target.EnhanceLevel;
                    uint dstPity = selectedSource != null ? selectedSource.EnhancePityCount : target.EnhancePityCount;
                    uint dstPityLimit = selectedSource?.EnhanceNext?.PityLimit ?? target.EnhanceNext?.PityLimit ?? 0u;
                    string dstPityText = dstPityLimit > 0 ? UiText.Format(UiTextIds.UI_GAMEPLAY_0819,dstPity,dstPityLimit) : UiText.Get(UiTextIds.UI_GAMEPLAY_0824);
                    Label(_modalLayer, "InheritDstFooter", $"{Name(target)} +{target.EnhanceLevel} → +{dstAfter}  ·  {dstPityText}",
                        x0 + 1204f * s, y0 + 476f * s, 434f * s, 48f * s, 32f, false, Ink);
                }

                // 底部永久绑定警示区 (x=259..1673, y=557..640，避让左侧锁形图标)
                Label(_modalLayer, "InheritBoundWarning",
                    UiText.Get(UiTextIds.UI_GAMEPLAY_0825),
                    x0 + 392f * s, y0 + 564f * s, 1250f * s, 72f * s, 32f, true, Danger);

                // 右下双按钮 (y=655..717)
                var inheritShop = MmorpgClient.UI.Ugui.SpiritShop.SpiritShopUiRoot.Instance;
                if (ownedTalisman == 0 && inheritShop?.Client?.IsSupported == true)
                {
                    Button(_modalLayer, "InheritBuyInShop", UiText.Get(UiTextIds.UI_GAMEPLAY_0826), x0 + 756f * s, y0 + 650f * s, 286f * s, () =>
                    {
                        CloseModal();
                        Hide();
                        inheritShop.OpenTab(MmorpgClient.Game.SpiritShop.SpiritShopModels.TabAdvancement,
                            MmorpgClient.Game.SpiritShop.SpiritShopModels.GoodsInheritTalisman);
                    }, primary: false, enabled: !WriteBlocked);
                }
                Button(_modalLayer, "InheritCancel", UiText.Get(UiTextIds.COMMON_CANCEL), x0 + 1068f * s, y0 + 650f * s, 240f * s, CloseModal);
                Button(_modalLayer, "InheritCommit", _craft.Busy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0827) : UiText.Get(UiTextIds.UI_GAMEPLAY_0828),
                    x0 + 1336f * s, y0 + 650f * s, 332f * s, () => { if (canCommit) _craft.Commit(); }, true, canCommit);
                return;
            }

            // 兜底纯代码排版（仅当 panel_09_equip_inherit 资源缺失时生效）
            Label(_modalLayer, "InheritTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0829), 750, 195, 2380, 90, 60, color: Jade);
            Label(_modalLayer, "InheritBanner",
                UiText.Format(UiTextIds.UI_GAMEPLAY_0830,Name(target),target?.EnhanceLevel ?? 0),
                750, 296, 2380, 80, 36, true, Jade);
            if (sources.Count == 0)
            {
                var emptyList = Scroll(_modalLayer, "InheritSourceList", 750, 396, 1260, 740, 740);
                Label(emptyList, "InheritSourceEmpty", UiText.Get(UiTextIds.UI_GAMEPLAY_0831), 24, 48, 1180, 120, 40, true, Muted);
            }
            else
            {
                VirtualScroll(_modalLayer, "InheritSourceList", 750, 396, 1260, 740, sources.Count, 155f, (rowRoot, i) =>
                {
                    var src = sources[i];
                    string label = UiText.Format(UiTextIds.COMMON_NAME_NOTE_FMT, $"{Name(src)}  +{src.EnhanceLevel}",
                        UiText.Get(src.Bound ? UiTextIds.UI_CORELOOP_0095 : UiTextIds.UI_CORELOOP_0094));
                    ChoiceRow(rowRoot, "InheritSource_" + src.ItemId, label, 5, 0, 1200, 138, () =>
                    {
                        if (_craft.Busy || _craft.Pending) return;
                        _inheritSourceItemId = src.ItemId;
                        _craft.SelectInheritEnhance(_talismanTargetItemId, _inheritSourceItemId);
                        Render();
                    }, _inheritSourceItemId == src.ItemId, !_craft.Busy && !_craft.Pending);
                });
            }
            string previewText = _inheritSourceItemId == 0
                ? UiText.Get(UiTextIds.UI_GAMEPLAY_0832)
                : EquipmentScreenModel.FormatCraftPreviewSummary(preview);
            if (preview != null && !preview.Available && preview.UnavailableTip != 0)
                previewText += "\n" + PlayerFeaturesClient.DescribeEquipTip(UiText.Get(UiTextIds.UI_GAMEPLAY_0822), new TipInfoMessage { Id = preview.UnavailableTip });
            Label(_modalLayer, "InheritPreview", previewText, 2060, 420, 1080, 560, 38, true,
                preview?.Available == true ? Jade : Danger);
            Button(_modalLayer, "InheritCancel", UiText.Get(UiTextIds.COMMON_CANCEL), 860, 1240, 720, CloseModal);
            Button(_modalLayer, "InheritCommit", _craft.Busy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0827) : UiText.Get(UiTextIds.UI_GAMEPLAY_0833), 2160, 1240, 960,
                () => { if (canCommit) _craft.Commit(); }, true, canCommit);
        }

        private void OpenUpgradeTier(ulong itemId)
        {
            if (WriteBlocked || itemId == 0) return;
            _upgradeTierItemId = itemId;
            _upgradeTierTargetConfigId = 0;
            _craft.ClearSelection();
            _modal = Modal.UpgradeTier;
            if (_craft.Rules == null && !_craft.LoadingRules) _craft.RefreshRules();
            Render();
        }

        private void RenderUpgradeTierModal()
        {
            var item = FindItem(_upgradeTierItemId);
            var targets = EquipmentScreenModel.FindUpgradeTierTargets(item, _craft.Rules);
            uint playerLevel = _panel?.Level ?? 0u;
            var selectedTarget = targets.FirstOrDefault(t => t.ConfigId == _upgradeTierTargetConfigId);
            if (selectedTarget == null && targets.Count > 0)
            {
                selectedTarget = EquipmentScreenModel.PickDefaultUpgradeTarget(targets, playerLevel);
                _upgradeTierTargetConfigId = selectedTarget?.ConfigId ?? 0u;
            }
            if (item != null && selectedTarget != null && !_craft.LoadingPreview && !_craft.Busy && !_craft.Pending)
            {
                var cur = _craft.Choice;
                if (cur?.Operation != EquipmentCraftChoice.Types.Operation.UpgradeTier
                    || cur.ItemId != item.ItemId || cur.ConfigId != selectedTarget.ConfigId)
                {
                    _craft.SelectUpgradeTier(item.ItemId, selectedTarget.ConfigId);
                }
            }

            Label(_modalLayer, "UpgradeTierTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0834), 750, 195, 2400, 90, 58, color: Jade);
            string currentSummary = item == null
                ? UiText.Get(UiTextIds.UI_GAMEPLAY_0835)
                : UiText.Format(UiTextIds.UI_GAMEPLAY_0837,Name(item),item.EquipLevel,item.EnhanceLevel,(item.Bound ? UiText.Get(UiTextIds.UI_GAMEPLAY_0836) : UiText.Get(UiTextIds.UI_GAMEPLAY_0414)));
            Label(_modalLayer, "UpgradeTierBanner",
                currentSummary + UiText.Get(UiTextIds.UI_GAMEPLAY_0838),
                750, 294, 2400, 118, 34, true, Jade);

            if (targets.Count == 0)
            {
                var emptyList = Scroll(_modalLayer, "UpgradeTierList", 750, 428, 1220, 740, 740);
                string emptyHint = _craft.LoadingRules ? UiText.Get(UiTextIds.UI_GAMEPLAY_0842) : UiText.Get(UiTextIds.UI_GAMEPLAY_0843);
                Label(emptyList, "UpgradeTierEmpty", emptyHint, 24, 48, 1140, 120, 40, true, Muted);
            }
            else
            {
                VirtualScroll(_modalLayer, "UpgradeTierList", 750, 428, 1220, 740, targets.Count, 155f, (rowRoot, i) =>
                {
                    var target = targets[i];
                    bool overLevel = playerLevel > 0 && target.EquipLevel > playerLevel;
                    string label = UiText.Format(UiTextIds.UI_GAMEPLAY_0839, Name(target), target.EquipLevel) + (overLevel ? UiText.Get(UiTextIds.UI_GAMEPLAY_0840) : UiText.Get(UiTextIds.UI_GAMEPLAY_0841));
                    ChoiceRow(rowRoot, "UpgradeTierTarget_" + target.ConfigId, label, 5, 0, 1160, 138, () =>
                    {
                        if (_craft.Busy || _craft.Pending || item == null) return;
                        _upgradeTierTargetConfigId = target.ConfigId;
                        _craft.SelectUpgradeTier(item.ItemId, target.ConfigId);
                        Render();
                    }, _upgradeTierTargetConfigId == target.ConfigId, !_craft.Busy && !_craft.Pending);
                });
            }

            var preview = _craft.Preview;
            string previewText = _craft.LoadingPreview
                ? UiText.Get(UiTextIds.UI_GAMEPLAY_0844)
                : preview == null
                    ? UiText.Get(UiTextIds.UI_GAMEPLAY_0845)
                    : EquipmentScreenModel.FormatCraftPreviewSummary(preview);
            if (preview != null && !preview.Available && preview.UnavailableTip != 0)
                previewText += "\n" + PlayerFeaturesClient.DescribeEquipTip(UiText.Get(UiTextIds.UI_GAMEPLAY_0846), new TipInfoMessage { Id = preview.UnavailableTip });
            Label(_modalLayer, "UpgradeTierCost", previewText, 2040, 434, 1120, 220, 38, true,
                preview?.Available == true ? Jade : Danger);

            if (item != null && preview?.Result != null)
            {
                Label(_modalLayer, "UpgradeTierDiffTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0847), 2040, 668, 1120, 56, 40, color: Jade);
                TextLines(_modalLayer, "UpgradeTierDiffLines", EquipmentScreenModel.CompareLines(item, preview.Result),
                    2040, 730, 1120, 440, 36);
            }

            bool canCommit = _craft.CanCommit && !WriteBlocked && item != null
                && preview?.Choice?.Operation == EquipmentCraftChoice.Types.Operation.UpgradeTier
                && preview.Choice.ItemId == item.ItemId
                && preview.Choice.ConfigId == _upgradeTierTargetConfigId;
            Button(_modalLayer, "UpgradeTierCancel", UiText.Get(UiTextIds.COMMON_CANCEL), 860, 1260, 720, CloseModal);
            Button(_modalLayer, "UpgradeTierCommit", _craft.Busy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0848) : UiText.Get(UiTextIds.UI_GAMEPLAY_0849), 2160, 1260, 960,
                () => { if (canCommit) _craft.Commit(); }, true, canCommit);
        }
    }
}
