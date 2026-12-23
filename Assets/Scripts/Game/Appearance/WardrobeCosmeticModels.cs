using System;
using System.Collections.Generic;
using System.Globalization;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Appearance
{
    public enum WardrobeCategoryTab
    {
        Character = 0,
        Pet = 1,
        SkillEffect = 2,
        Showcase = 3,
    }

    public enum WardrobeCosmeticRowState
    {
        BaseDefault = 0,
        Equipped = 1,
        Owned = 2,
        LockedPurchasable = 3,
        LockedUnavailable = 4,
    }

    public enum WardrobePrimaryActionKind
    {
        NoneDisabled = 0,
        EquipCosmetic = 1,
        RestoreDefault = 2,
        OpenPermanentWardrobeMall = 3,
        UnlockWithVoucher = 4,
        OpenSpiritShopVoucher = 5,
    }

    /// <summary>衣柜灵宠页目标灵宠快照（只读纯数据）。</summary>
    public sealed class WardrobePetTargetOption
    {
        public ulong PetId { get; }
        public uint PetTableId { get; }
        public uint ModelId { get; }
        public string Name { get; }
        public string BaseArtKey { get; }
        public uint EquippedCosmeticId { get; }

        public WardrobePetTargetOption(
            ulong petId,
            uint petTableId,
            uint modelId,
            string name,
            string baseArtKey,
            uint equippedCosmeticId)
        {
            PetId = petId;
            PetTableId = petTableId;
            ModelId = modelId;
            Name = name ?? string.Empty;
            BaseArtKey = baseArtKey ?? string.Empty;
            EquippedCosmeticId = equippedCosmeticId;
        }
    }

    /// <summary>衣柜技能特效页目标技能快照（只读纯数据）。</summary>
    public sealed class WardrobeSkillTargetOption
    {
        public uint SkillTableId { get; }
        public string Name { get; }
        public string IconKey { get; }
        public bool Usable { get; }
        public uint EquippedCosmeticId { get; }

        public WardrobeSkillTargetOption(
            uint skillTableId,
            string name,
            string iconKey,
            bool usable,
            uint equippedCosmeticId)
        {
            SkillTableId = skillTableId;
            Name = name ?? string.Empty;
            IconKey = iconKey ?? string.Empty;
            Usable = usable;
            EquippedCosmeticId = equippedCosmeticId;
        }
    }

    /// <summary>衣柜灵宠/特效列表单行只读视图模型。</summary>
    public sealed class WardrobeCosmeticRowView
    {
        public WardrobeCategoryTab Category { get; }
        public uint ConfigId { get; }
        public string Key { get; }
        public string Name { get; }
        public uint TargetPetTableId { get; }
        public uint VisualPetTableId { get; }
        public string VisualArtKey { get; }
        public uint SkillTableId { get; }
        public string FxId { get; }
        public string ProjectileFxId { get; }
        public string TelegraphFxId { get; }
        public string TintHex { get; }
        public WardrobeCosmeticRowState State { get; }
        public string StateLabel { get; }
        public ulong MallSkuId { get; }
        public string AcquireHint { get; }
        public string Description { get; }
        public uint CardItemId { get; }
        public uint CardItemCount { get; }
        public uint OwnedCardCount { get; }
        public uint SpiritShopGoodsId { get; }
        public uint SlotKind { get; }
        public string AssetKey { get; }
        public string SecondaryAssetKey { get; }
        /// <summary>送给好友的价（真实灵石，服务端下发）；0 = 现在不能送。</summary>
        public ulong GiftPriceDiamond { get; }

        public bool IsBaseDefault => ConfigId == 0u;
        public bool IsOwned => State == WardrobeCosmeticRowState.BaseDefault
            || State == WardrobeCosmeticRowState.Equipped
            || State == WardrobeCosmeticRowState.Owned;
        public bool CanUnlockWithHeldVoucher => !IsOwned && CardItemId != 0u && CardItemCount > 0u && OwnedCardCount >= CardItemCount;

        public WardrobeCosmeticRowView(
            WardrobeCategoryTab category,
            uint configId,
            string key,
            string name,
            uint targetPetTableId,
            uint visualPetTableId,
            string visualArtKey,
            uint skillTableId,
            string fxId,
            string projectileFxId,
            string telegraphFxId,
            string tintHex,
            WardrobeCosmeticRowState state,
            string stateLabel,
            ulong mallSkuId,
            string acquireHint,
            string description,
            uint cardItemId = 0u,
            uint cardItemCount = 0u,
            uint ownedCardCount = 0u,
            uint spiritShopGoodsId = 0u,
            uint slotKind = 0u,
            string assetKey = "",
            string secondaryAssetKey = "",
            ulong giftPriceDiamond = 0ul)
        {
            Category = category;
            ConfigId = configId;
            Key = key ?? string.Empty;
            Name = name ?? string.Empty;
            TargetPetTableId = targetPetTableId;
            VisualPetTableId = visualPetTableId;
            VisualArtKey = visualArtKey ?? string.Empty;
            SkillTableId = skillTableId;
            FxId = fxId ?? string.Empty;
            ProjectileFxId = projectileFxId ?? string.Empty;
            TelegraphFxId = telegraphFxId ?? string.Empty;
            TintHex = tintHex ?? string.Empty;
            State = state;
            StateLabel = stateLabel ?? string.Empty;
            MallSkuId = mallSkuId;
            AcquireHint = acquireHint ?? string.Empty;
            Description = description ?? string.Empty;
            CardItemId = cardItemId;
            CardItemCount = cardItemCount;
            OwnedCardCount = ownedCardCount;
            SpiritShopGoodsId = spiritShopGoodsId;
            SlotKind = slotKind;
            AssetKey = assetKey ?? string.Empty;
            SecondaryAssetKey = secondaryAssetKey ?? string.Empty;
            GiftPriceDiamond = giftPriceDiamond;
        }
    }

    /// <summary>衣柜灵宠/特效主操作按钮推导结论。</summary>
    public readonly struct WardrobePrimaryAction
    {
        public WardrobePrimaryActionKind Kind { get; }
        public string Label { get; }
        public bool Interactable { get; }
        public ulong MallSkuId { get; }
        public string DetailHint { get; }
        public uint SpiritShopGoodsId { get; }

        public WardrobePrimaryAction(
            WardrobePrimaryActionKind kind,
            string label,
            bool interactable,
            ulong mallSkuId = 0ul,
            string detailHint = "",
            uint spiritShopGoodsId = 0u)
        {
            Kind = kind;
            Label = label ?? string.Empty;
            Interactable = interactable;
            MallSkuId = mallSkuId;
            DetailHint = detailHint ?? string.Empty;
            SpiritShopGoodsId = spiritShopGoodsId;
        }
    }

    /// <summary>
    /// 衣柜「人物 / 灵宠 / 特效」三类别的纯 C# 规则与列表构造器（零 UnityEngine 依赖，EditMode 可直接单测）。
    /// 所有拥有与穿戴事实严格来自服务端 <see cref="global::PlayerAppearanceInfo"/>，
    /// 购买入口严格依据服务端在售 SKU 实时判定。
    /// </summary>
    public static class WardrobeCosmeticModels
    {
        public static uint FindEquippedPetCosmeticId(global::PlayerAppearanceInfo info, ulong petId)
        {
            if (info == null || petId == 0ul || info.EquippedPetCosmetics == null) return 0u;
            for (int i = 0; i < info.EquippedPetCosmetics.Count; i++)
            {
                var item = info.EquippedPetCosmetics[i];
                if (item != null && item.PetId == petId) return item.CosmeticId;
            }
            return 0u;
        }

        public static uint FindEquippedSkillVfxId(global::PlayerAppearanceInfo info, uint skillTableId)
        {
            if (info == null || skillTableId == 0u || info.EquippedSkillVfx == null) return 0u;
            return info.EquippedSkillVfx.TryGetValue(skillTableId, out uint id) ? id : 0u;
        }

        public static uint FindEquippedShowcaseCosmeticId(global::PlayerAppearanceInfo info, uint slotKind)
        {
            if (info == null || slotKind == 0u || info.EquippedShowcaseCosmetics == null) return 0u;
            return info.EquippedShowcaseCosmetics.TryGetValue(slotKind, out uint id) ? id : 0u;
        }

        public static string ShowcaseSlotName(uint slotKind) => slotKind switch
        {
            1u => UiText.Get(UiTextIds.GAME_APPEARANCE_0175),
            2u => UiText.Get(UiTextIds.GAME_APPEARANCE_0176),
            3u => UiText.Get(UiTextIds.GAME_APPEARANCE_0177),
            4u => UiText.Get(UiTextIds.GAME_APPEARANCE_0178),
            _ => UiText.Get(UiTextIds.GAME_APPEARANCE_0179),
        };

        public static bool IsPetSpeciesCompatible(uint targetPetTableId, uint petTableId)
            => targetPetTableId == 0u || petTableId == 0u || targetPetTableId == petTableId;

        public static bool TryParseTintHex(string hex, out float r, out float g, out float b)
        {
            r = g = b = 1f;
            if (string.IsNullOrWhiteSpace(hex)) return false;
            string s = hex.Trim();
            if (s.Length != 7 || s[0] != '#') return false;
            if (!byte.TryParse(s.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte rb)
                || !byte.TryParse(s.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte gb)
                || !byte.TryParse(s.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte bb))
                return false;
            r = rb / 255f;
            g = gb / 255f;
            b = bb / 255f;
            return true;
        }

        public static List<WardrobeCosmeticRowView> BuildPetRows(
            global::PlayerAppearanceInfo info,
            WardrobePetTargetOption targetPet,
            Func<ulong, bool> isSellableMallSku,
            bool isSpiritShopSupported = false)
        {
            var rows = new List<WardrobeCosmeticRowView>();
            if (info == null) return rows;

            uint equippedId = targetPet != null
                ? FindEquippedPetCosmeticId(info, targetPet.PetId)
                : 0u;
            if (equippedId == 0u && targetPet != null) equippedId = targetPet.EquippedCosmeticId;

            bool baseActive = targetPet != null && equippedId == 0u;
            rows.Add(new WardrobeCosmeticRowView(
                WardrobeCategoryTab.Pet,
                configId: 0u,
                key: "pet_base",
                name: UiText.Get(UiTextIds.GAME_APPEARANCE_0180),
                targetPetTableId: 0u,
                visualPetTableId: targetPet?.PetTableId ?? 0u,
                visualArtKey: targetPet?.BaseArtKey ?? string.Empty,
                skillTableId: 0u,
                fxId: string.Empty,
                projectileFxId: string.Empty,
                telegraphFxId: string.Empty,
                tintHex: string.Empty,
                state: baseActive ? WardrobeCosmeticRowState.Equipped : WardrobeCosmeticRowState.BaseDefault,
                stateLabel: baseActive ? UiText.Get(UiTextIds.GAME_APPEARANCE_0181) : UiText.Get(UiTextIds.GAME_APPEARANCE_0182),
                mallSkuId: 0ul,
                acquireHint: string.Empty,
                description: UiText.Get(UiTextIds.GAME_APPEARANCE_0183)));

            if (info.PetCosmetics == null) return rows;
            for (int i = 0; i < info.PetCosmetics.Count; i++)
            {
                var entry = info.PetCosmetics[i];
                if (entry == null) continue;
                if (targetPet != null && !IsPetSpeciesCompatible(entry.TargetPetTableId, targetPet.PetTableId))
                    continue;

                bool isEquipped = targetPet != null && equippedId == entry.ConfigId && entry.Owned;
                bool canVoucherUnlock = !entry.Owned && entry.CardItemId != 0u && entry.CardItemCount > 0u
                    && entry.OwnedCardCount >= entry.CardItemCount;
                bool spiritShopSellable = !entry.Owned && entry.CardItemId != 0u && entry.CardItemCount > 0u
                    && entry.SpiritShopGoodsId != 0u && isSpiritShopSupported;
                bool mallSellable = !entry.Owned && entry.MallSkuId != 0ul && (isSellableMallSku?.Invoke(entry.MallSkuId) == true);
                bool purchasable = canVoucherUnlock || spiritShopSellable || mallSellable;
                WardrobeCosmeticRowState state = isEquipped ? WardrobeCosmeticRowState.Equipped
                    : entry.Owned ? WardrobeCosmeticRowState.Owned
                    : purchasable ? WardrobeCosmeticRowState.LockedPurchasable
                    : WardrobeCosmeticRowState.LockedUnavailable;
                string badge = state switch
                {
                    WardrobeCosmeticRowState.Equipped => UiText.Get(UiTextIds.GAME_APPEARANCE_0181),
                    WardrobeCosmeticRowState.Owned => UiText.Get(UiTextIds.GAME_APPEARANCE_0184),
                    _ when canVoucherUnlock => UiText.Get(UiTextIds.GAME_APPEARANCE_0185),
                    _ => UiText.Get(UiTextIds.GAME_APPEARANCE_0186),
                };
                rows.Add(new WardrobeCosmeticRowView(
                    WardrobeCategoryTab.Pet,
                    entry.ConfigId,
                    entry.CosmeticKey,
                    entry.Name,
                    entry.TargetPetTableId,
                    entry.VisualPetTableId,
                    entry.VisualArtKey,
                    skillTableId: 0u,
                    fxId: string.Empty,
                    projectileFxId: string.Empty,
                    telegraphFxId: string.Empty,
                    tintHex: string.Empty,
                    state: state,
                    stateLabel: badge,
                    mallSkuId: entry.MallSkuId,
                    acquireHint: entry.AcquireHint,
                    description: string.IsNullOrWhiteSpace(entry.Desc) ? UiText.Get(UiTextIds.GAME_APPEARANCE_0187) : entry.Desc,
                    cardItemId: entry.CardItemId,
                    cardItemCount: entry.CardItemCount,
                    ownedCardCount: entry.OwnedCardCount,
                    spiritShopGoodsId: entry.SpiritShopGoodsId,
                    giftPriceDiamond: entry.GiftPriceDiamond));
            }
            return rows;
        }

        public static List<WardrobeCosmeticRowView> BuildSkillEffectRows(
            global::PlayerAppearanceInfo info,
            uint filterSkillTableId,
            Func<ulong, bool> isSellableMallSku,
            bool isSpiritShopSupported = false)
        {
            var rows = new List<WardrobeCosmeticRowView>();
            if (info == null) return rows;

            uint activeFilterSkillId = filterSkillTableId;
            if (activeFilterSkillId == 0u && info.SkillVfxCosmetics != null && info.SkillVfxCosmetics.Count > 0)
                activeFilterSkillId = info.SkillVfxCosmetics[0].SkillTableId;

            uint equippedForSkill = activeFilterSkillId != 0u ? FindEquippedSkillVfxId(info, activeFilterSkillId) : 0u;
            bool baseActive = activeFilterSkillId != 0u && equippedForSkill == 0u;

            rows.Add(new WardrobeCosmeticRowView(
                WardrobeCategoryTab.SkillEffect,
                configId: 0u,
                key: "skill_default",
                name: UiText.Get(UiTextIds.GAME_APPEARANCE_0188),
                targetPetTableId: 0u,
                visualPetTableId: 0u,
                visualArtKey: string.Empty,
                skillTableId: activeFilterSkillId,
                fxId: string.Empty,
                projectileFxId: string.Empty,
                telegraphFxId: string.Empty,
                tintHex: string.Empty,
                state: baseActive ? WardrobeCosmeticRowState.Equipped : WardrobeCosmeticRowState.BaseDefault,
                stateLabel: baseActive ? UiText.Get(UiTextIds.GAME_APPEARANCE_0181) : UiText.Get(UiTextIds.GAME_APPEARANCE_0189),
                mallSkuId: 0ul,
                acquireHint: string.Empty,
                description: UiText.Get(UiTextIds.GAME_APPEARANCE_0190)));

            if (info.SkillVfxCosmetics == null) return rows;
            for (int i = 0; i < info.SkillVfxCosmetics.Count; i++)
            {
                var entry = info.SkillVfxCosmetics[i];
                if (entry == null) continue;
                if (filterSkillTableId != 0u && entry.SkillTableId != filterSkillTableId) continue;

                uint skillEquipped = FindEquippedSkillVfxId(info, entry.SkillTableId);
                bool isEquipped = entry.Owned && skillEquipped == entry.ConfigId;
                bool canVoucherUnlock = !entry.Owned && entry.CardItemId != 0u && entry.CardItemCount > 0u
                    && entry.OwnedCardCount >= entry.CardItemCount;
                bool spiritShopSellable = !entry.Owned && entry.CardItemId != 0u && entry.CardItemCount > 0u
                    && entry.SpiritShopGoodsId != 0u && isSpiritShopSupported;
                bool mallSellable = !entry.Owned && entry.MallSkuId != 0ul && (isSellableMallSku?.Invoke(entry.MallSkuId) == true);
                bool purchasable = canVoucherUnlock || spiritShopSellable || mallSellable;
                WardrobeCosmeticRowState state = isEquipped ? WardrobeCosmeticRowState.Equipped
                    : entry.Owned ? WardrobeCosmeticRowState.Owned
                    : purchasable ? WardrobeCosmeticRowState.LockedPurchasable
                    : WardrobeCosmeticRowState.LockedUnavailable;
                string badge = state switch
                {
                    WardrobeCosmeticRowState.Equipped => UiText.Get(UiTextIds.GAME_APPEARANCE_0181),
                    WardrobeCosmeticRowState.Owned => UiText.Get(UiTextIds.GAME_APPEARANCE_0184),
                    _ when canVoucherUnlock => UiText.Get(UiTextIds.GAME_APPEARANCE_0185),
                    _ => UiText.Get(UiTextIds.GAME_APPEARANCE_0186),
                };
                rows.Add(new WardrobeCosmeticRowView(
                    WardrobeCategoryTab.SkillEffect,
                    entry.ConfigId,
                    entry.VfxKey,
                    entry.Name,
                    targetPetTableId: 0u,
                    visualPetTableId: 0u,
                    visualArtKey: string.Empty,
                    skillTableId: entry.SkillTableId,
                    fxId: entry.FxId,
                    projectileFxId: entry.ProjectileFxId,
                    telegraphFxId: entry.TelegraphFxId,
                    tintHex: entry.TintHex,
                    state: state,
                    stateLabel: badge,
                    mallSkuId: entry.MallSkuId,
                    acquireHint: entry.AcquireHint,
                    description: string.IsNullOrWhiteSpace(entry.Desc) ? UiText.Get(UiTextIds.GAME_APPEARANCE_0191) : entry.Desc,
                    cardItemId: entry.CardItemId,
                    cardItemCount: entry.CardItemCount,
                    ownedCardCount: entry.OwnedCardCount,
                    spiritShopGoodsId: entry.SpiritShopGoodsId,
                    giftPriceDiamond: entry.GiftPriceDiamond));
            }
            return rows;
        }

        public static WardrobePrimaryAction ResolvePetPrimaryAction(
            WardrobeCosmeticRowView selected,
            WardrobePetTargetOption targetPet,
            bool canSubmit,
            bool busy,
            bool previewOnly)
        {
            if (selected == null)
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0192), false);
            if (busy)
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0193), false);
            if (previewOnly)
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0194), false, detailHint: UiText.Get(UiTextIds.GAME_APPEARANCE_0195));

            if (selected.State == WardrobeCosmeticRowState.LockedPurchasable)
            {
                if (selected.CanUnlockWithHeldVoucher)
                {
                    if (targetPet == null)
                        return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0196), false, detailHint: UiText.Get(UiTextIds.GAME_APPEARANCE_0197));
                    return new WardrobePrimaryAction(
                        WardrobePrimaryActionKind.UnlockWithVoucher,
                        UiText.Format(UiTextIds.GAME_APPEARANCE_0198,selected.CardItemCount),
                        canSubmit,
                        detailHint: UiText.Format(UiTextIds.GAME_APPEARANCE_0199,selected.OwnedCardCount,selected.CardItemCount));
                }
                if (selected.SpiritShopGoodsId != 0u)
                {
                    string hint = string.IsNullOrWhiteSpace(selected.AcquireHint)
                        ? UiText.Get(UiTextIds.GAME_APPEARANCE_0200)
                        : selected.AcquireHint;
                    return new WardrobePrimaryAction(
                        WardrobePrimaryActionKind.OpenSpiritShopVoucher,
                        UiText.Get(UiTextIds.GAME_APPEARANCE_0201),
                        canSubmit,
                        detailHint: hint,
                        spiritShopGoodsId: selected.SpiritShopGoodsId);
                }
                return new WardrobePrimaryAction(
                    WardrobePrimaryActionKind.OpenPermanentWardrobeMall,
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0202),
                    canSubmit && selected.MallSkuId != 0ul,
                    selected.MallSkuId,
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0203));
            }
            if (selected.State == WardrobeCosmeticRowState.LockedUnavailable)
            {
                string hint = string.IsNullOrWhiteSpace(selected.AcquireHint) ? UiText.Get(UiTextIds.GAME_APPEARANCE_0204) : selected.AcquireHint;
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0204), false, detailHint: hint);
            }

            if (targetPet == null)
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0196), false, detailHint: UiText.Get(UiTextIds.GAME_APPEARANCE_0205));

            if (selected.IsBaseDefault)
            {
                bool hasMorph = selected.State != WardrobeCosmeticRowState.Equipped;
                return hasMorph
                    ? new WardrobePrimaryAction(WardrobePrimaryActionKind.RestoreDefault, UiText.Get(UiTextIds.GAME_APPEARANCE_0206), canSubmit)
                    : new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0207), false);
            }

            if (selected.State == WardrobeCosmeticRowState.Equipped)
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.RestoreDefault, UiText.Get(UiTextIds.GAME_APPEARANCE_0206), canSubmit);

            return new WardrobePrimaryAction(WardrobePrimaryActionKind.EquipCosmetic, UiText.Get(UiTextIds.GAME_APPEARANCE_0208), canSubmit);
        }

        public static WardrobePrimaryAction ResolveSkillPrimaryAction(
            WardrobeCosmeticRowView selected,
            WardrobeSkillTargetOption targetSkill,
            bool canSubmit,
            bool busy,
            bool previewOnly)
        {
            if (selected == null)
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0209), false);
            if (busy)
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0193), false);
            if (previewOnly)
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0194), false, detailHint: UiText.Get(UiTextIds.GAME_APPEARANCE_0195));

            if (selected.State == WardrobeCosmeticRowState.LockedPurchasable)
            {
                if (selected.CanUnlockWithHeldVoucher)
                {
                    if (targetSkill != null && !targetSkill.Usable)
                        return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0210), false, detailHint: UiText.Get(UiTextIds.GAME_APPEARANCE_0211));
                    return new WardrobePrimaryAction(
                        WardrobePrimaryActionKind.UnlockWithVoucher,
                        UiText.Format(UiTextIds.GAME_APPEARANCE_0212,selected.CardItemCount),
                        canSubmit,
                        detailHint: UiText.Format(UiTextIds.GAME_APPEARANCE_0213,selected.OwnedCardCount,selected.CardItemCount));
                }
                if (selected.SpiritShopGoodsId != 0u)
                {
                    string hint = string.IsNullOrWhiteSpace(selected.AcquireHint)
                        ? UiText.Get(UiTextIds.GAME_APPEARANCE_0214)
                        : selected.AcquireHint;
                    return new WardrobePrimaryAction(
                        WardrobePrimaryActionKind.OpenSpiritShopVoucher,
                        UiText.Get(UiTextIds.GAME_APPEARANCE_0201),
                        canSubmit,
                        detailHint: hint,
                        spiritShopGoodsId: selected.SpiritShopGoodsId);
                }
                return new WardrobePrimaryAction(
                    WardrobePrimaryActionKind.OpenPermanentWardrobeMall,
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0202),
                    canSubmit && selected.MallSkuId != 0ul,
                    selected.MallSkuId,
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0215));
            }
            if (selected.State == WardrobeCosmeticRowState.LockedUnavailable)
            {
                string hint = string.IsNullOrWhiteSpace(selected.AcquireHint) ? UiText.Get(UiTextIds.GAME_APPEARANCE_0204) : selected.AcquireHint;
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0204), false, detailHint: hint);
            }

            if (selected.IsBaseDefault)
            {
                bool hasOverride = selected.State != WardrobeCosmeticRowState.Equipped;
                return hasOverride
                    ? new WardrobePrimaryAction(WardrobePrimaryActionKind.RestoreDefault, UiText.Get(UiTextIds.GAME_APPEARANCE_0216), canSubmit)
                    : new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0217), false);
            }

            if (selected.State == WardrobeCosmeticRowState.Equipped)
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.RestoreDefault, UiText.Get(UiTextIds.GAME_APPEARANCE_0216), canSubmit);

            if (targetSkill != null && !targetSkill.Usable)
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0210), false, detailHint: UiText.Get(UiTextIds.GAME_APPEARANCE_0218));

            return new WardrobePrimaryAction(WardrobePrimaryActionKind.EquipCosmetic, UiText.Get(UiTextIds.GAME_APPEARANCE_0219), canSubmit);
        }

        public static List<WardrobeCosmeticRowView> BuildShowcaseRows(
            global::PlayerAppearanceInfo info,
            uint filterSlotKind,
            bool isSpiritShopSupported = false)
        {
            var rows = new List<WardrobeCosmeticRowView>();
            if (info == null) return rows;

            uint activeSlot = filterSlotKind;
            if (activeSlot == 0u && info.ShowcaseCosmetics != null && info.ShowcaseCosmetics.Count > 0)
                activeSlot = info.ShowcaseCosmetics[0].SlotKind;

            uint equippedForSlot = activeSlot != 0u ? FindEquippedShowcaseCosmeticId(info, activeSlot) : 0u;
            bool baseActive = activeSlot != 0u && equippedForSlot == 0u;

            rows.Add(new WardrobeCosmeticRowView(
                WardrobeCategoryTab.Showcase,
                configId: 0u,
                key: "showcase_default",
                name: UiText.Get(UiTextIds.GAME_APPEARANCE_0220),
                targetPetTableId: 0u,
                visualPetTableId: 0u,
                visualArtKey: string.Empty,
                skillTableId: 0u,
                fxId: string.Empty,
                projectileFxId: string.Empty,
                telegraphFxId: string.Empty,
                tintHex: string.Empty,
                state: baseActive ? WardrobeCosmeticRowState.Equipped : WardrobeCosmeticRowState.BaseDefault,
                stateLabel: baseActive ? UiText.Get(UiTextIds.GAME_APPEARANCE_0181) : UiText.Get(UiTextIds.GAME_APPEARANCE_0221),
                mallSkuId: 0ul,
                acquireHint: string.Empty,
                description: UiText.Get(UiTextIds.GAME_APPEARANCE_0222),
                slotKind: activeSlot));

            if (info.ShowcaseCosmetics == null) return rows;
            for (int i = 0; i < info.ShowcaseCosmetics.Count; i++)
            {
                var entry = info.ShowcaseCosmetics[i];
                if (entry == null) continue;
                if (filterSlotKind != 0u && entry.SlotKind != filterSlotKind) continue;

                uint slotEquipped = FindEquippedShowcaseCosmeticId(info, entry.SlotKind);
                bool isEquipped = entry.Owned && slotEquipped == entry.ConfigId;
                bool canVoucherUnlock = !entry.Owned && entry.CardItemId != 0u && entry.CardItemCount > 0u
                    && entry.OwnedCardCount >= entry.CardItemCount;
                bool spiritShopSellable = !entry.Owned && entry.CardItemId != 0u && entry.CardItemCount > 0u
                    && entry.SpiritShopGoodsId != 0u && isSpiritShopSupported;
                bool purchasable = canVoucherUnlock || spiritShopSellable;
                WardrobeCosmeticRowState state = isEquipped ? WardrobeCosmeticRowState.Equipped
                    : entry.Owned ? WardrobeCosmeticRowState.Owned
                    : purchasable ? WardrobeCosmeticRowState.LockedPurchasable
                    : WardrobeCosmeticRowState.LockedUnavailable;
                string badge = state switch
                {
                    WardrobeCosmeticRowState.Equipped => UiText.Get(UiTextIds.GAME_APPEARANCE_0181),
                    WardrobeCosmeticRowState.Owned => UiText.Get(UiTextIds.GAME_APPEARANCE_0184),
                    _ when canVoucherUnlock => UiText.Get(UiTextIds.GAME_APPEARANCE_0185),
                    _ => UiText.Get(UiTextIds.GAME_APPEARANCE_0186),
                };
                rows.Add(new WardrobeCosmeticRowView(
                    WardrobeCategoryTab.Showcase,
                    entry.ConfigId,
                    entry.CosmeticKey,
                    entry.Name,
                    targetPetTableId: 0u,
                    visualPetTableId: 0u,
                    visualArtKey: entry.AssetKey,
                    skillTableId: 0u,
                    fxId: string.Empty,
                    projectileFxId: string.Empty,
                    telegraphFxId: string.Empty,
                    tintHex: string.Empty,
                    state: state,
                    stateLabel: badge,
                    mallSkuId: 0ul,
                    acquireHint: entry.AcquireHint,
                    description: string.IsNullOrWhiteSpace(entry.Desc) ? UiText.Get(UiTextIds.GAME_APPEARANCE_0223) : entry.Desc,
                    cardItemId: entry.CardItemId,
                    cardItemCount: entry.CardItemCount,
                    ownedCardCount: entry.OwnedCardCount,
                    spiritShopGoodsId: entry.SpiritShopGoodsId,
                    slotKind: entry.SlotKind,
                    assetKey: entry.AssetKey,
                    secondaryAssetKey: entry.SecondaryAssetKey,
                    giftPriceDiamond: entry.GiftPriceDiamond));
            }
            return rows;
        }

        public static WardrobePrimaryAction ResolveShowcasePrimaryAction(
            WardrobeCosmeticRowView selected,
            bool canSubmit,
            bool busy,
            bool previewOnly)
        {
            if (selected == null)
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0224), false);
            if (busy)
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0193), false);
            if (previewOnly)
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0194), false, detailHint: UiText.Get(UiTextIds.GAME_APPEARANCE_0195));

            if (selected.State == WardrobeCosmeticRowState.LockedPurchasable)
            {
                if (selected.CanUnlockWithHeldVoucher)
                {
                    return new WardrobePrimaryAction(
                        WardrobePrimaryActionKind.UnlockWithVoucher,
                        UiText.Format(UiTextIds.GAME_APPEARANCE_0225,selected.CardItemCount),
                        canSubmit,
                        detailHint: UiText.Format(UiTextIds.GAME_APPEARANCE_0226,selected.OwnedCardCount,selected.CardItemCount));
                }
                if (selected.SpiritShopGoodsId != 0u)
                {
                    string hint = string.IsNullOrWhiteSpace(selected.AcquireHint)
                        ? UiText.Get(UiTextIds.GAME_APPEARANCE_0227)
                        : selected.AcquireHint;
                    return new WardrobePrimaryAction(
                        WardrobePrimaryActionKind.OpenSpiritShopVoucher,
                        UiText.Get(UiTextIds.GAME_APPEARANCE_0201),
                        canSubmit,
                        detailHint: hint,
                        spiritShopGoodsId: selected.SpiritShopGoodsId);
                }
            }
            if (selected.State == WardrobeCosmeticRowState.LockedUnavailable)
            {
                string hint = string.IsNullOrWhiteSpace(selected.AcquireHint) ? UiText.Get(UiTextIds.GAME_APPEARANCE_0228) : selected.AcquireHint;
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0229), false, detailHint: hint);
            }

            if (selected.IsBaseDefault)
            {
                bool hasOverride = selected.State != WardrobeCosmeticRowState.Equipped;
                return hasOverride
                    ? new WardrobePrimaryAction(WardrobePrimaryActionKind.RestoreDefault, UiText.Get(UiTextIds.GAME_APPEARANCE_0216), canSubmit)
                    : new WardrobePrimaryAction(WardrobePrimaryActionKind.NoneDisabled, UiText.Get(UiTextIds.GAME_APPEARANCE_0217), false);
            }

            if (selected.State == WardrobeCosmeticRowState.Equipped)
                return new WardrobePrimaryAction(WardrobePrimaryActionKind.RestoreDefault, UiText.Get(UiTextIds.GAME_APPEARANCE_0216), canSubmit);

            return new WardrobePrimaryAction(WardrobePrimaryActionKind.EquipCosmetic, UiText.Get(UiTextIds.GAME_APPEARANCE_0230), canSubmit);
        }
    }

    /// <summary>
    /// 衣柜三类别交互状态机（零 UnityEngine 依赖）：
    /// 保留当前会话内各类别选中项、滚动位置、灵宠目标与技能筛选；支持上下文跳转、对比原形与断线/换角复位。
    /// </summary>
    public sealed class WardrobeCosmeticTabState
    {
        public WardrobeCategoryTab ActiveCategory { get; private set; } = WardrobeCategoryTab.Character;
        public uint SelectedPetCosmeticId { get; private set; }
        public uint SelectedSkillVfxId { get; private set; }
        public uint SelectedShowcaseCosmeticId { get; private set; }
        public ulong SelectedPetId { get; private set; }
        public uint FilterSkillTableId { get; private set; }
        public uint FilterShowcaseSlotKind { get; private set; }
        public bool CompareOriginalPet { get; private set; }
        public bool CompactDetailOpen { get; private set; }
        public float PetScrollNormalized { get; private set; } = 1f;
        public float SkillScrollNormalized { get; private set; } = 1f;
        public float ShowcaseScrollNormalized { get; private set; } = 1f;

        public void OpenContextual(WardrobeCategoryTab category, ulong targetPetId = 0ul, uint targetSkillTableId = 0u)
        {
            ActiveCategory = category;
            CompareOriginalPet = false;
            CompactDetailOpen = false;
            if (category == WardrobeCategoryTab.Pet && targetPetId != 0ul)
                SelectedPetId = targetPetId;
            if (category == WardrobeCategoryTab.SkillEffect)
                FilterSkillTableId = targetSkillTableId;
        }

        public void SelectCategory(WardrobeCategoryTab category, float currentScrollNormalized)
        {
            SaveScroll(ActiveCategory, currentScrollNormalized);
            if (ActiveCategory == category) return;
            ActiveCategory = category;
            CompareOriginalPet = false;
            CompactDetailOpen = false;
        }

        public void SelectRow(WardrobeCategoryTab category, uint cosmeticId, float currentScrollNormalized, bool openCompactDetail)
        {
            SaveScroll(category, currentScrollNormalized);
            if (category == WardrobeCategoryTab.Pet)
            {
                if (SelectedPetCosmeticId != cosmeticId) CompareOriginalPet = false;
                SelectedPetCosmeticId = cosmeticId;
            }
            else if (category == WardrobeCategoryTab.SkillEffect)
            {
                SelectedSkillVfxId = cosmeticId;
            }
            else if (category == WardrobeCategoryTab.Showcase)
            {
                SelectedShowcaseCosmeticId = cosmeticId;
            }
            CompactDetailOpen = openCompactDetail;
        }

        public void CycleShowcaseSlotFilter()
        {
            FilterShowcaseSlotKind = (FilterShowcaseSlotKind + 1u) % 5u;
        }

        public void ExitCompactDetail()
        {
            CompactDetailOpen = false;
            CompareOriginalPet = false;
        }

        public void ToggleCompareOriginalPet() => CompareOriginalPet = !CompareOriginalPet;

        public void SelectPetTarget(ulong petId)
        {
            if (petId == 0ul || SelectedPetId == petId) return;
            SelectedPetId = petId;
            CompareOriginalPet = false;
        }

        public void CyclePetTarget(IReadOnlyList<WardrobePetTargetOption> pets)
        {
            if (pets == null || pets.Count <= 1) return;
            int idx = -1;
            for (int i = 0; i < pets.Count; i++)
            {
                if (pets[i].PetId == SelectedPetId) { idx = i; break; }
            }
            int next = (idx + 1) % pets.Count;
            SelectedPetId = pets[next].PetId;
            CompareOriginalPet = false;
        }

        public void SetFilterSkillTableId(uint skillTableId)
        {
            FilterSkillTableId = skillTableId;
        }

        public WardrobePetTargetOption SyncPetTarget(IReadOnlyList<WardrobePetTargetOption> pets, ulong activePetId)
        {
            if (pets == null || pets.Count == 0)
            {
                SelectedPetId = 0ul;
                CompareOriginalPet = false;
                return null;
            }
            for (int i = 0; i < pets.Count; i++)
                if (pets[i].PetId == SelectedPetId) return pets[i];
            if (activePetId != 0ul)
            {
                for (int i = 0; i < pets.Count; i++)
                    if (pets[i].PetId == activePetId) { SelectedPetId = activePetId; return pets[i]; }
            }
            SelectedPetId = pets[0].PetId;
            return pets[0];
        }

        public WardrobeCosmeticRowView SyncSelectedRow(WardrobeCategoryTab category, IReadOnlyList<WardrobeCosmeticRowView> rows)
        {
            if (rows == null || rows.Count == 0)
            {
                if (category == WardrobeCategoryTab.Pet) SelectedPetCosmeticId = 0u;
                else if (category == WardrobeCategoryTab.SkillEffect) SelectedSkillVfxId = 0u;
                else if (category == WardrobeCategoryTab.Showcase) SelectedShowcaseCosmeticId = 0u;
                return null;
            }
            uint current = category == WardrobeCategoryTab.Pet ? SelectedPetCosmeticId
                : (category == WardrobeCategoryTab.Showcase ? SelectedShowcaseCosmeticId : SelectedSkillVfxId);
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].ConfigId == current) return rows[i];

            // 优先定位到当前已生效项，其次首个非原形项，最后回落第 0 项。
            WardrobeCosmeticRowView picked = rows[0];
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].State == WardrobeCosmeticRowState.Equipped) { picked = rows[i]; break; }
            }
            if (picked.IsBaseDefault && rows.Count > 1) picked = rows[1];

            if (category == WardrobeCategoryTab.Pet) SelectedPetCosmeticId = picked.ConfigId;
            else if (category == WardrobeCategoryTab.SkillEffect) SelectedSkillVfxId = picked.ConfigId;
            else if (category == WardrobeCategoryTab.Showcase) SelectedShowcaseCosmeticId = picked.ConfigId;
            return picked;
        }

        public float SavedScroll(WardrobeCategoryTab category) => category switch
        {
            WardrobeCategoryTab.Pet => PetScrollNormalized,
            WardrobeCategoryTab.SkillEffect => SkillScrollNormalized,
            WardrobeCategoryTab.Showcase => ShowcaseScrollNormalized,
            _ => 1f,
        };

        public void SaveScroll(WardrobeCategoryTab category, float normalized)
        {
            float clamped = normalized < 0f ? 0f : (normalized > 1f ? 1f : normalized);
            if (category == WardrobeCategoryTab.Pet) PetScrollNormalized = clamped;
            else if (category == WardrobeCategoryTab.SkillEffect) SkillScrollNormalized = clamped;
            else if (category == WardrobeCategoryTab.Showcase) ShowcaseScrollNormalized = clamped;
        }

        public void ResetForClose()
        {
            CompareOriginalPet = false;
            CompactDetailOpen = false;
        }

        public void ResetForRoleChangeOrDisconnect()
        {
            ActiveCategory = WardrobeCategoryTab.Character;
            SelectedPetCosmeticId = 0u;
            SelectedSkillVfxId = 0u;
            SelectedShowcaseCosmeticId = 0u;
            SelectedPetId = 0ul;
            FilterSkillTableId = 0u;
            FilterShowcaseSlotKind = 0u;
            CompareOriginalPet = false;
            CompactDetailOpen = false;
            PetScrollNormalized = 1f;
            SkillScrollNormalized = 1f;
            ShowcaseScrollNormalized = 1f;
        }
    }
}
