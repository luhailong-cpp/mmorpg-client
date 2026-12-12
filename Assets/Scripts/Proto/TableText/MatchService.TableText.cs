// match/match_service.proto：服务端只发配置表行 ID 或枚举码，展示文字在这里按 ID / 码查客户端本地化表。
// 切语种时 TableLocalizationApplier 与 UiText 实时反映当前语种；查不到返回空串，由调用方兜底。
// 说明见服务端仓库 docs/design/localization-ui-text-system.md 第八、九节。
using MmorpgClient.Game.TacticalPuzzle;
using MmorpgClient.Game.Tournament;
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
        public string TagLabel => TournamentFormatting.HighlightTagDisplayName(Tag);
    }

    public sealed partial class TacticalPuzzleProfileView
    {
        public string HonorTitle => TacticalPuzzleModels.DeriveHonorTitle(HonorTier, string.Empty);
    }
}
