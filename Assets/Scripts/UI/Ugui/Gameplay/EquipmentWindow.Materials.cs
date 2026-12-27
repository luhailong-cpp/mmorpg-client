using System;
using TMPro;
using UnityEngine;
using static MmorpgClient.UI.Ugui.Gameplay.EquipmentUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    public sealed partial class EquipmentWindow
    {
        private ulong _materialRevision;
        private uint _materialBatch, _materialCraft, _materialStone, _materialTalisman;
        private bool _materialSelectionReady;

        private ulong MaterialSelectedTotal => (ulong)_materialCraft + _materialStone + _materialTalisman;

        private static bool HasRefineTalismanOption(EquipmentMaterialRewardSnapshot snapshot) =>
            snapshot != null && snapshot.WeeklyPhaseActive
            && snapshot.RefineTalisman != null && snapshot.RefineTalisman.ConfigId != 0;

        public void OpenMaterialRewardModal()
        {
            Show();
            OpenMaterials();
        }

        private void OpenMaterials()
        {
            _modal = Modal.Materials;
            _notice = string.Empty;
            _materialSelectionReady = false;
            Render();
            _client?.RequestEquipmentMaterialReward();
        }

        private void OnMaterialRewardClaimed(ClaimEquipmentMaterialRewardResponse response)
        {
            _materialSelectionReady = false;
            _notice = UiText.Get(UiTextIds.UI_GAMEPLAY_0685);
            Render();
        }

        private bool MaterialChoiceEditable(EquipmentMaterialRewardSnapshot snapshot) =>
            snapshot != null && snapshot.Available && snapshot.CanClaim && snapshot.BatchUnits > 0 &&
            _client != null && !_client.MaterialRewardLoading && !WriteBlocked;

        private void AdjustMaterial(int slot, bool add) => AdjustMaterialBy(slot, add ? 1 : -1);

        private void AdjustMaterialBy(int slot, int delta)
        {
            var snapshot = _client?.EquipmentMaterialReward;
            if (!MaterialChoiceEditable(snapshot) || !_materialSelectionReady || snapshot.Revision != _materialRevision ||
                snapshot.BatchUnits != _materialBatch || delta == 0) return;
            if (slot == 2 && !HasRefineTalismanOption(snapshot)) return;
            uint selected = slot == 0 ? _materialCraft : (slot == 1 ? _materialStone : _materialTalisman);
            ulong other = MaterialSelectedTotal - selected;
            uint maxForThis = other <= _materialBatch ? (uint)(_materialBatch - other) : 0u;
            long target = (long)selected + delta;
            if (target < 0L) target = 0L;
            if (target > maxForThis) target = maxForThis;
            if ((uint)target == selected) return;
            if (slot == 0) _materialCraft = (uint)target;
            else if (slot == 1) _materialStone = (uint)target;
            else _materialTalisman = (uint)target;
            Render();
        }

        private void FillMaterialRatio1To19()
        {
            var snapshot = _client?.EquipmentMaterialReward;
            if (!MaterialChoiceEditable(snapshot) || !_materialSelectionReady || snapshot.Revision != _materialRevision ||
                snapshot.BatchUnits != _materialBatch || !HasRefineTalismanOption(snapshot)) return;
            uint stone = (_materialBatch + 10u) / 20u;
            if (stone > _materialBatch) stone = _materialBatch;
            _materialCraft = 0u;
            _materialStone = stone;
            _materialTalisman = _materialBatch - stone;
            Render();
        }

        private void FillAllCraftingMaterial()
        {
            var snapshot = _client?.EquipmentMaterialReward;
            if (!MaterialChoiceEditable(snapshot) || !_materialSelectionReady || snapshot.Revision != _materialRevision ||
                snapshot.BatchUnits != _materialBatch) return;
            _materialCraft = _materialBatch;
            _materialStone = 0u;
            _materialTalisman = 0u;
            Render();
        }

        private void ClaimMaterials()
        {
            var snapshot = _client?.EquipmentMaterialReward;
            if (!MaterialChoiceEditable(snapshot) || !_materialSelectionReady || snapshot.Revision != _materialRevision ||
                snapshot.BatchUnits != _materialBatch || MaterialSelectedTotal != _materialBatch) return;
            _client.ClaimEquipmentMaterialReward(_materialCraft, _materialStone, _materialTalisman);
        }

        private void RenderMaterials()
        {
            var snapshot = _client?.EquipmentMaterialReward;
            bool pending = _client?.HasPendingMaterialReward == true;
            bool loading = _client?.MaterialRewardLoading == true;
            if (snapshot != null && (!_materialSelectionReady || snapshot.Revision != _materialRevision || snapshot.BatchUnits != _materialBatch))
            {
                _materialRevision = snapshot.Revision; _materialBatch = snapshot.BatchUnits;
                _materialCraft = _materialStone = _materialTalisman = 0; _materialSelectionReady = true;
            }
            bool editable = MaterialChoiceEditable(snapshot);
            Label(_modalLayer, "EquipmentMaterialsTitle", UiText.Get(UiTextIds.UI_GAMEPLAY_0686), 1100, 210, 1800, 100, 66, color: Jade);
            string status = !string.IsNullOrEmpty(_client?.MaterialRewardError) ? _client.MaterialRewardError :
                pending ? UiText.Get(UiTextIds.UI_GAMEPLAY_0687) : loading ? UiText.Get(UiTextIds.UI_GAMEPLAY_0688) :
                snapshot == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_0689) : !snapshot.Available ? UiText.ResolveServerText(snapshot.UnavailableReason) :
                snapshot.BatchUnits == 0 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0690) :
                UiText.Format(UiTextIds.UI_GAMEPLAY_0691,snapshot.BatchUnits,snapshot.AvailableUnits);
            Label(_modalLayer, "MaterialChoiceStatus", status, 810, 332, 2350, 108, 42, true, Muted);
            if (snapshot != null && snapshot.Available)
            {
                bool weekly = snapshot.WeeklyPhaseActive;
                uint ledgerEarned = weekly ? snapshot.EarnedThisWeek : snapshot.LifetimeEarned;
                uint ledgerLimit = weekly
                    ? (snapshot.WeeklyLimit > 0u ? snapshot.WeeklyLimit : 150u)
                    : (snapshot.LifetimeLimit > 0u ? snapshot.LifetimeLimit : 660u);
                SeasonEconomyUiArt.DrawPityBar(_modalLayer, "MaterialLedgerBar", 810, 452, 660, 92,
                    ledgerEarned, ledgerLimit, ledgerEarned >= ledgerLimit);

                uint batchTradable = Math.Min(snapshot.BatchUnits, snapshot.BatchTradableUnits);
                uint batchBound = snapshot.BatchUnits - batchTradable;
                string batchSplit = UiText.Format(UiTextIds.UI_GAMEPLAY_0692,batchTradable,batchBound);
                string softPillText;
                string quotaText;
                if (weekly)
                {
                    string remaining = SeasonEconomyUiArt.FormatWeeklyResetRemaining(
                        snapshot.NextWeekResetAtMs, (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    softPillText = string.IsNullOrEmpty(remaining) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0693) : UiText.Get(UiTextIds.UI_GAMEPLAY_0694) + remaining;
                    quotaText = UiText.Format(UiTextIds.UI_GAMEPLAY_0695,ledgerEarned,ledgerLimit) + batchSplit;
                }
                else
                {
                    uint tradableLimit = snapshot.TradableLifetimeLimit;
                    softPillText = UiText.Get(UiTextIds.UI_GAMEPLAY_0696);
                    quotaText = UiText.Format(UiTextIds.UI_GAMEPLAY_0697,ledgerEarned,ledgerLimit,snapshot.TradableEarnedTotal,tradableLimit) + batchSplit;
                }

                SeasonEconomyUiArt.CreateSlicedOrSimple(_modalLayer, "MaterialPhasePill", 1490, 458, 540, 80,
                    SeasonEconomyUiArt.LoadControl("notice_banner_soft"), new Color(0.94f, 0.91f, 0.82f, 0.96f));
                var pillLabel = Label(_modalLayer, "MaterialPhasePillText", softPillText, 1540, 464, 440, 68, 32, false, Jade);
                pillLabel.alignment = TextAlignmentOptions.Center;
                pillLabel.enableAutoSizing = true;
                pillLabel.fontSizeMin = 22;
                pillLabel.fontSizeMax = 32;

                float dailyX = 2055f;
                if (batchTradable > 0u)
                {
                    var tradableSprite = SeasonEconomyUiArt.LoadIcon("badge_tradable_tag");
                    if (tradableSprite != null)
                    {
                        var tradableImg = QdaoUguiFactory.CreateImage("MaterialTradableBadge", _modalLayer, 2050, 464, 68, 68, tradableSprite, false);
                        tradableImg.preserveAspect = true;
                        dailyX = 2130f;
                    }
                }
                Label(_modalLayer, "MaterialChoiceDaily", quotaText, dailyX, 448, 3165f - dailyX, 114, 31, true, Muted);

                bool threeCards = HasRefineTalismanOption(snapshot);
                if (threeCards)
                {
                    RenderMaterialCard(snapshot.CraftingMaterial, 0, _materialCraft, 810, editable, true);
                    RenderMaterialCard(snapshot.EnhancementStone, 1, _materialStone, 1606, editable, true);
                    RenderMaterialCard(snapshot.RefineTalisman, 2, _materialTalisman, 2402, editable, true);
                }
                else
                {
                    RenderMaterialCard(snapshot.CraftingMaterial, 0, _materialCraft, 810, editable, false);
                    RenderMaterialCard(snapshot.EnhancementStone, 1, _materialStone, 2130, editable, false);
                }
            }
            bool showRatioButton = HasRefineTalismanOption(snapshot) && editable && _materialSelectionReady;
            bool showFillAllCraftButton = !showRatioButton && editable && _materialSelectionReady;
            bool hasQuickFillButton = showRatioButton || showFillAllCraftButton;
            Label(_modalLayer, "MaterialChoiceAllocated", pending ? UiText.Get(UiTextIds.UI_GAMEPLAY_0698) :
                UiText.Format(UiTextIds.UI_GAMEPLAY_0699, MaterialSelectedTotal, snapshot?.BatchUnits ?? 0),
                hasQuickFillButton ? 810 : 1210, 1094, hasQuickFillButton ? 1650 : 1700, 76, 48, color: Jade);
            if (showRatioButton)
                Button(_modalLayer, "MaterialChoiceRatio119", "1:19", 2520, 1074, 620, FillMaterialRatio1To19, enabled: editable);
            else if (showFillAllCraftButton)
                Button(_modalLayer, "MaterialChoiceFillAllCraft", UiText.Get(UiTextIds.GAME_ONBOARD_BTN_FILL_ALL_CRAFT), 2520, 1074, 620,
                    FillAllCraftingMaterial, primary: _materialCraft < _materialBatch, enabled: editable);
            string reason = pending ? UiText.Get(UiTextIds.UI_GAMEPLAY_0700) :
                !string.IsNullOrEmpty(_notice) ? _notice :
                snapshot?.Available == true && !snapshot.CanClaim ? UiText.ResolveServerText(snapshot.UnavailableReason) :
                WriteBlocked ? WriteReason : UiText.Get(UiTextIds.UI_GAMEPLAY_0701) +
                (snapshot?.WeeklyPhaseActive == true ? UiText.Get(UiTextIds.UI_GAMEPLAY_0702) : string.Empty);
            Label(_modalLayer, "MaterialChoiceReason", reason, 810, 1175, 2350, 90, 36, true, Muted);
            Button(_modalLayer, "MaterialChoiceBack", UiText.Get(UiTextIds.UI_GAMEPLAY_0140), 790, 1290, 580, CloseModal);
            if (pending)
                Button(_modalLayer, "MaterialChoiceRecover", UiText.Get(UiTextIds.UI_GAMEPLAY_0610), 1440, 1290, 760, () => _client.RetryPendingMaterialReward(), enabled: !_client.BusyMaterialReward);
            else
                Button(_modalLayer, "MaterialChoiceRefresh", UiText.Get(UiTextIds.UI_BATTLE_0456), 1440, 1290, 650, () => _client?.RequestEquipmentMaterialReward(), enabled: !loading && _client != null);
            bool canClaimNow = editable && _materialSelectionReady && MaterialSelectedTotal == _materialBatch;
            var claimBtn = Button(_modalLayer, "MaterialChoiceClaim", pending ? UiText.Get(UiTextIds.UI_GAMEPLAY_0703) : UiText.Get(UiTextIds.UI_GAMEPLAY_0704), 2280, 1290, 850, ClaimMaterials,
                true, canClaimNow);
            if (canClaimNow)
            {
                var goldSprite = SeasonEconomyUiArt.LoadControl("btn_primary_gold");
                var claimImg = claimBtn.GetComponent<UnityEngine.UI.Image>();
                if (goldSprite != null && claimImg != null)
                {
                    SeasonEconomyUiArt.ApplyHorizontalSlice(claimImg, goldSprite, 140f);
                    var claimText = claimBtn.GetComponentInChildren<TMP_Text>();
                    if (claimText != null) claimText.color = SeasonEconomyUiArt.GoldButtonInk;
                }
            }
        }

        private void RenderMaterialCard(EquipmentCraftMaterial material, int slot, uint count, float x, bool editable, bool compact)
        {
            if (material == null) return;
            float iconSize = compact ? 144f : 196f;
            float iconX = x + (compact ? 12f : 25f);
            float textX = x + (compact ? 170f : 245f);
            float textW = compact ? 580f : 820f;
            float btnW = compact ? 240f : 355f;
            float plusX = x + (compact ? 510f : 720f);
            float countX = x + (compact ? 255f : 425f);
            float countW = compact ? 240f : 260f;
            Icon(_modalLayer, new BagItemInfo { ConfigId = material.ConfigId, IconKey = material.IconKey }, iconX, 582, iconSize);
            string prefix = slot == 0 ? "MaterialCraft" : (slot == 1 ? "MaterialStone" : "MaterialTalisman");
            Label(_modalLayer, prefix + "Name", material.Name + UiText.Get(UiTextIds.UI_GAMEPLAY_0705) + material.Owned, textX, 582, textW, 84, compact ? 36 : 44, true);
            Label(_modalLayer, prefix + "Usage", slot == 0 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0706) : UiText.Get(UiTextIds.UI_GAMEPLAY_0707), textX, 672, textW, 108, compact ? 30 : 37, true, Muted);
            bool canSub = editable && count > 0;
            bool canAdd = editable && MaterialSelectedTotal < _materialBatch;
            Button(_modalLayer, prefix + "Minus5", "−5", x, 792, btnW, () => AdjustMaterialBy(slot, -5), enabled: canSub);
            Button(_modalLayer, prefix + "Plus5", "+5", plusX, 792, btnW, () => AdjustMaterialBy(slot, 5), enabled: canAdd);
            Button(_modalLayer, prefix + "Minus", "−", x, 942, btnW, () => AdjustMaterial(slot, false), enabled: canSub);
            Label(_modalLayer, prefix + "Count", count.ToString(), countX, 962, countW, 100, compact ? 52 : 60, color: Jade);
            Button(_modalLayer, prefix + "Plus", "+", plusX, 942, btnW, () => AdjustMaterial(slot, true), enabled: canAdd);
        }
    }
}
