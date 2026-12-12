// scene/player_spirit_shop.proto：服务端只发配置表行 ID，展示文字在这里按 ID 查客户端自己的配置表。
// 切语种时 TableLocalizationApplier 会就地改写表行，所以每次读到的都是当前语种；查不到返回空串，由调用方兜底。
// 说明见服务端仓库 docs/design/localization-ui-text-system.md 第八、九节。
using MmorpgClient.Table;

public sealed partial class SpiritShopLimitGroupView
{
    public string Name => SpiritShopLimitGroupTableManager.Instance.FindById(GroupId)?.Name ?? string.Empty;
}

public sealed partial class SpiritShopGoodsView
{
    private SpiritShopGoodsTable Goods => SpiritShopGoodsTableManager.Instance.FindById(GoodsId);
    private ItemTable FirstItem => Items.Count > 0 ? ItemTableManager.Instance.FindById(Items[0].ItemConfigId) : null;

    /// <summary>商品表没写名字时用第一件道具的名字。</summary>
    public string Name => FirstNonEmpty(Goods?.Name, FirstItem?.Name);
    public string Description => FirstNonEmpty(Goods?.Description, FirstItem?.Description);
    public string BadgeText => Goods?.BadgeText ?? string.Empty;

    private static string FirstNonEmpty(string first, string second) => string.IsNullOrEmpty(first) ? second ?? string.Empty : first;
}
