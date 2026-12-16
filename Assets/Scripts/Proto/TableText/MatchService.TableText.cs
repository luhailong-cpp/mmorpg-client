// match/match_service.proto：服务端只发配置表行 ID 或枚举码，展示文字在这里按 ID / 码查客户端本地化表。
// 切语种时 TableLocalizationApplier 与 UiText 实时反映当前语种；查不到返回空串，由调用方兜底。
// 说明见服务端仓库 docs/design/localization-ui-text-system.md 第八、九节。
using MmorpgClient.Localization;
using MmorpgClient.Table;

namespace Match
{
    public sealed partial class RankedPresetView
    {
        public string Name => RankedPresetTableManager.Instance.FindById(PresetId)?.Name ?? string.Empty;
        public string RoleTag => RankedPresetTableManager.Instance.FindById(PresetId)?.RoleTag ?? string.Empty;
        public string Desc => RankedPresetTableManager.Instance.FindById(PresetId)?.Desc ?? string.Empty;
    }

    public sealed partial class RankedSeasonInfo
    {
        public string SeasonName => SeasonId == 0u ? string.Empty : UiText.Format(UiTextIds.GAME_TOURNAMENT_0257, SeasonId);
    }

    public sealed partial class TournamentSeasonView
    {
        public string SeasonName => SeasonId == 0u ? string.Empty : UiText.Format(UiTextIds.UI_TOURNAMENT_0058, SeasonId);
    }

    public sealed partial class TournamentRewardTierView
    {
        public string Desc => TournamentRewardTableManager.Instance.FindById(TierId)?.Desc ?? string.Empty;
    }

    public sealed partial class TournamentHighlightEntry
    {
        public string TagLabel => FormatTagLabel(Tag);

        public static string FormatTagLabel(TournamentHighlightTag tag) => tag switch
        {
            TournamentHighlightTag.Final => UiText.Get(UiTextIds.GAME_TOURNAMENT_0173),
            TournamentHighlightTag.Bo3Thriller => UiText.Get(UiTextIds.GAME_TOURNAMENT_0174),
            TournamentHighlightTag.ThirdPlace => UiText.Get(UiTextIds.GAME_TOURNAMENT_0175),
            TournamentHighlightTag.HighMvp => UiText.Get(UiTextIds.GAME_TOURNAMENT_0176),
            _ => UiText.Get(UiTextIds.GAME_TOURNAMENT_0177),
        };
    }

    public sealed partial class TacticalPuzzleProfileView
    {
        public string HonorTitle => FormatHonorTitle(HonorTier, string.Empty);

        public static string FormatHonorTitle(uint tier, string serverTitle = null)
        {
            if (!string.IsNullOrWhiteSpace(serverTitle)) return serverTitle.Trim();
            return tier switch
            {
                >= 3u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0099),
                2u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0100),
                1u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0101),
                _ => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0102),
            };
        }
    }
}
