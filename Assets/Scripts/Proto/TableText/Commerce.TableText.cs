// trade/commerce.proto：服务端只发配置表行 ID，展示文字在这里按 ID 查客户端自己的配置表。
// 切语种时 TableLocalizationApplier 会就地改写表行，所以每次读到的都是当前语种；查不到显示「道具#编号」。
// 说明见服务端仓库 docs/design/localization-ui-text-system.md 第八、九节。
using MmorpgClient.Localization;
using MmorpgClient.Table;

namespace Trade
{
    public sealed partial class TradeMarketView
    {
        public string Title => ResolveItemName(ItemConfigId);

        public static string ResolveItemName(uint itemConfigId)
        {
            var row = itemConfigId != 0 ? ItemTableManager.Instance.FindById(itemConfigId) : null;
            if (row != null && !string.IsNullOrWhiteSpace(row.Name)) return row.Name;
            return itemConfigId switch
            {
                3001u => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0035),
                3002u => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0036),
                3401u => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0037),
                3402u => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0038),
                3405u => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0039),
                3408u => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0040),
                3409u => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0041),
                3410u => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0042),
                3411u => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0043),
                3412u => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0044),
                3417u => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0045),
                3418u => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0046),
                3419u => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0047),
                3420u => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0048),
                3422u => UiText.Get(UiTextIds.GAME_CELEBRATION_0001),
                3423u => UiText.Get(UiTextIds.GAME_CELEBRATION_0002),
                3424u => UiText.Get(UiTextIds.GAME_CELEBRATION_0003),
                _ => UiText.Format(UiTextIds.GAME_JUBAOZHAI_0031, itemConfigId),
            };
        }
    }
}
