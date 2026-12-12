// scene/player_activity.proto：服务端只发配置表行 ID，展示文字在这里按 ID 查客户端自己的配置表。
// 切语种时 TableLocalizationApplier 会就地改写表行，所以每次读到的都是当前语种；查不到返回空串，由调用方兜底。
// 说明见服务端仓库 docs/design/localization-ui-text-system.md 第八、九节。
using MmorpgClient.Table;

public sealed partial class PlayerActivityRewardItem
{
    public string Name => ItemTableManager.Instance.FindById(ItemConfigId)?.Name ?? string.Empty;
}

public sealed partial class TravelPassTierView
{
    public string FreeItemName => ItemTableManager.Instance.FindById(FreeItemId)?.Name ?? string.Empty;
    public string PremiumItemName => ItemTableManager.Instance.FindById(PremiumItemId)?.Name ?? string.Empty;
    public string FreeCosmeticName => TravelPassTierTableManager.Instance.FindById(TierId)?.FreeCosmeticName ?? string.Empty;
    public string PremiumCosmeticName => TravelPassTierTableManager.Instance.FindById(TierId)?.PremiumCosmeticName ?? string.Empty;
}

public sealed partial class TravelPassCatalogEntry
{
    public string Name => TravelPassSeasonTableManager.Instance.FindById(PassId)?.Name ?? string.Empty;
}

public sealed partial class TravelPassSnapshot
{
    public string Name => TravelPassSeasonTableManager.Instance.FindById(PassId)?.Name ?? string.Empty;
    public string Description => TravelPassSeasonTableManager.Instance.FindById(PassId)?.Description ?? string.Empty;
}
