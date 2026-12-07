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
        private uint _materialBatch, _materialCraft, _materialStone;
        private bool _materialSelectionReady;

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

        private void AdjustMaterial(bool crafting, bool add) => AdjustMaterialBy(crafting, add ? 1 : -1);

        private void AdjustMaterialBy(bool crafting, int delta)
        {
            var snapshot = _client?.EquipmentMaterialReward;
            if (!MaterialChoiceEditable(snapshot) || !_materialSelectionReady || snapshot.Revision != _materialRevision ||
                snapshot.BatchUnits != _materialBatch || delta == 0) return;
            uint selected = crafting ? _materialCraft : _materialStone;
            uint other = crafting ? _materialStone : _materialCraft;
            uint maxForThis = other <= _materialBatch ? _materialBatch - other : 0u;
            long target = (long)selected + delta;
            if (target < 0L) target = 0L;
            if (target > maxForThis) target = maxForThis;
            if ((uint)target == selected) return;
            if (crafting) _materialCraft = (uint)target; else _materialStone = (uint)target;
            Render();
        }

        private void ClaimMaterials()
        {
            var snapshot = _client?.EquipmentMaterialReward;
            if (!MaterialChoiceEditable(snapshot) || !_materialSelectionReady || snapshot.Revision != _materialRevision ||
                snapshot.BatchUnits != _materialBatch || (ulong)_materialCraft + _materialStone != _materialBatch) return;
            _client.ClaimEquipmentMaterialReward(_materialCraft, _materialStone);
        }

        private void RenderMaterials()
        {
            var snapshot = _client?.EquipmentMaterialReward;
            bool pending = _client?.HasPendingMaterialReward == true;
            bool loading = _client?.MaterialRewardLoading == true;
            if (snapshot != null && (!_materialSelectionReady || snapshot.Revision != _materialRevision || snapshot.BatchUnits != _materialBatch))
            {
                _materialRevision = snapshot.Revision; _materialBatch = snapshot.BatchUnits;
                _materialCraft = _materialStone = 0; _materialSelectionReady = true;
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
                    uint tradableLimit = snapshot.TradableLifetimeLimit > 0u ? snapshot.TradableLifetimeLimit : 60u;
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

                RenderMaterialCard(snapshot.CraftingMaterial, true, _materialCraft, 810, editable);
                RenderMaterialCard(snapshot.EnhancementStone, false, _materialStone, 2130, editable);
            }
            Label(_modalLayer, "MaterialChoiceAllocated", pending ? UiText.Get(UiTextIds.UI_GAMEPLAY_0698) :
                UiText.Format(UiTextIds.UI_GAMEPLAY_0699,(ulong)_materialCraft + _materialStone,snapshot?.BatchUnits ?? 0), 1210, 1094, 1700, 76, 48, color: Jade);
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
            bool canClaimNow = editable && _materialSelectionReady && (ulong)_materialCraft + _materialStone == _materialBatch;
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

        private void RenderMaterialCard(EquipmentCraftMaterial material, bool crafting, uint count, float x, bool editable)
        {
            if (material == null) return;
            Icon(_modalLayer, new BagItemInfo { ConfigId = material.ConfigId, Name = material.Name, IconKey = material.IconKey }, x + 25, 582, 196);
            string prefix = crafting ? "MaterialCraft" : "MaterialStone";
            Label(_modalLayer, prefix + "Name", material.Name + UiText.Get(UiTextIds.UI_GAMEPLAY_0705) + material.Owned, x + 245, 582, 820, 84, 44, true);
            Label(_modalLayer, prefix + "Usage", crafting ? UiText.Get(UiTextIds.UI_GAMEPLAY_0706) : UiText.Get(UiTextIds.UI_GAMEPLAY_0707), x + 245, 672, 820, 108, 37, true, Muted);
            bool canSub = editable && count > 0;
            bool canAdd = editable && (ulong)_materialCraft + _materialStone < _materialBatch;
            Button(_modalLayer, prefix + "Minus5", "−5", x, 792, 355, () => AdjustMaterialBy(crafting, -5), enabled: canSub);
            Button(_modalLayer, prefix + "Plus5", "+5", x + 720, 792, 355, () => AdjustMaterialBy(crafting, 5), enabled: canAdd);
            Button(_modalLayer, prefix + "Minus", "−", x, 942, 355, () => AdjustMaterial(crafting, false), enabled: canSub);
            Label(_modalLayer, prefix + "Count", count.ToString(), x + 425, 962, 260, 100, 60, color: Jade);
            Button(_modalLayer, prefix + "Plus", "+", x + 720, 942, 355, () => AdjustMaterial(crafting, true), enabled: canAdd);
        }
    }
}
