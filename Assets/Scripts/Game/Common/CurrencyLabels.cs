using System.Globalization;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Common
{
    /// <summary>
    /// 全客户端唯一货币显示名称与格式化工具（对齐服务端 {@code proto/common/base/currency_type.proto}）：
    /// 0 银两（可交易）、1 灵石（可交易）、2 绑定灵石（不可交易）、3 绑定银两（不可交易）。
    /// 文案统一经 <see cref="UiText"/> 与 <see cref="UiTextIds"/> 读取当前语种包。
    /// </summary>
    public static class CurrencyLabels
    {
        public const uint Gold = 0u;
        public const uint Diamond = 1u;
        public const uint BindDiamond = 2u;
        public const uint BindGold = 3u;
        public const string BindGoldIconResourcePath = "UI/Icons/icon_bind_gold";

        public static string Name(uint currencyType, string unknownFallback = null) => currencyType switch
        {
            Gold => UiText.Get(UiTextIds.CURRENCY_GOLD),
            Diamond => UiText.Get(UiTextIds.CURRENCY_DIAMOND),
            BindDiamond => UiText.Get(UiTextIds.CURRENCY_BIND_DIAMOND),
            BindGold => UiText.Get(UiTextIds.CURRENCY_BIND_GOLD),
            _ => unknownFallback ?? UiText.Get(UiTextIds.CURRENCY_UNKNOWN),
        };

        public static string Format(ulong amount, uint currencyType)
            => UiText.Format(
                UiTextIds.CURRENCY_AMOUNT_FMT,
                amount.ToString("#,0", CultureInfo.InvariantCulture),
                Name(currencyType));
    }
}
