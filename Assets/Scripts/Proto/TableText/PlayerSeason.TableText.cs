// scene/player_season.proto：服务端只发配置表行 ID，展示文字在这里按 ID 查客户端自己的配置表。
// 切语种时 TableLocalizationApplier 会就地改写表行，所以每次读到的都是当前语种；查不到返回空串，由调用方兜底。
// 说明见服务端仓库 docs/design/localization-ui-text-system.md 第八、九节。
using MmorpgClient.Table;

public sealed partial class SeasonSealOption
{
    public string Name => SeasonSealTableManager.Instance.FindById(SealId)?.Name ?? string.Empty;
    public string Description => SeasonSealTableManager.Instance.FindById(SealId)?.Description ?? string.Empty;
    public string ResonanceDesc => SeasonSealTableManager.Instance.FindById(SealId)?.ResonanceDesc ?? string.Empty;
}

public sealed partial class SeasonSkillSummary
{
    public string Name => SkillTableManager.Instance.FindById(SkillTableId)?.Name ?? string.Empty;
    public string Description => SkillTableManager.Instance.FindById(SkillTableId)?.Description ?? string.Empty;
}

public sealed partial class SeasonHonorView
{
    public string SeasonName => SeasonRuleTableManager.Instance.FindById(SeasonId)?.Name ?? string.Empty;
    public string HonorTitleName => SeasonRuleTableManager.Instance.FindById(SeasonId)?.HonorTitleName ?? string.Empty;
}

public sealed partial class SeasonStateSnapshot
{
    public string SeasonName => SeasonRuleTableManager.Instance.FindById(SeasonId)?.Name ?? string.Empty;
}
