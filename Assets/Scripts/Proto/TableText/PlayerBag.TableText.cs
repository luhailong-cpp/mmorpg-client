// scene/player_bag.proto：服务端只发配置表行 ID，展示文字在这里按 ID 查客户端自己的配置表。
// 切语种时 TableLocalizationApplier 会就地改写表行，所以每次读到的都是当前语种；查不到返回空串，由调用方兜底。
// 说明见服务端仓库 docs/design/localization-ui-text-system.md 第八、九节。
using MmorpgClient.Table;

public sealed partial class EquipAttrLineInfo
{
    public string Name => EquipAttributeTableManager.Instance.FindById(AttrId)?.Name ?? string.Empty;
}

public sealed partial class EquipSlotInfo
{
    public string Name => EquipSlotTableManager.Instance.FindById(Slot)?.Name ?? string.Empty;
}

public sealed partial class EquipGemSocketInfo
{
    public string Name => EquipGemSocketTableManager.Instance.FindById(SocketConfigId)?.Name ?? string.Empty;
    public string GemName => ItemTableManager.Instance.FindById(GemConfigId)?.Name ?? string.Empty;
}

public sealed partial class EquipEnhancePreview
{
    public string MaterialName => ItemTableManager.Instance.FindById(MaterialConfigId)?.Name ?? string.Empty;
    public string ExtraMaterialName => ItemTableManager.Instance.FindById(ExtraMaterialConfigId)?.Name ?? string.Empty;
}

public sealed partial class SealedSkillBookInfo
{
    public string SkillName => SkillTableManager.Instance.FindById(SkillTableId)?.Name ?? string.Empty;
    public string ScrollName => SkillScrollCraftTableManager.Instance.FindById(ScrollId)?.Name ?? string.Empty;
}

public sealed partial class BagItemInfo
{
    public string Name => ItemTableManager.Instance.FindById(ConfigId)?.Name ?? string.Empty;
    public string Description => ItemTableManager.Instance.FindById(ConfigId)?.Description ?? string.Empty;
}

public sealed partial class EquipFixedAffixInfo
{
    public string Name => EquipV1AffixTableManager.Instance.FindById(AffixId)?.Name ?? string.Empty;
    public string Description => EquipV1AffixTableManager.Instance.FindById(AffixId)?.Description ?? string.Empty;
    public string QualityName => EquipAffixQualityTableManager.Instance.FindById(QualityTier)?.Name ?? string.Empty;
}

public sealed partial class EquipAffixQualityInfo
{
    public string Name => EquipAffixQualityTableManager.Instance.FindById(QualityTier)?.Name ?? string.Empty;
}

public sealed partial class EquipArtifactInfo
{
    public string Name => EquipArtifactTableManager.Instance.FindById(EffectId)?.Name ?? string.Empty;
    public string Description => EquipArtifactTableManager.Instance.FindById(EffectId)?.Description ?? string.Empty;
}

public sealed partial class EquipmentCraftMaterial
{
    public string Name => ItemTableManager.Instance.FindById(ConfigId)?.Name ?? string.Empty;
}

public sealed partial class EquipLoadoutSlotView
{
    public string SlotName => EquipSlotTableManager.Instance.FindById(Slot)?.Name ?? string.Empty;
}
