// scene/player_appearance.proto：服务端只发配置表行 ID，展示文字在这里按 ID 查客户端自己的配置表。
// 切语种时 TableLocalizationApplier 会就地改写表行，所以每次读到的都是当前语种；查不到返回空串，由调用方兜底。
// 说明见服务端仓库 docs/design/localization-ui-text-system.md 第八、九节。
using MmorpgClient.Table;

public sealed partial class CharacterAppearanceEntry
{
    public string Name => CharacterAppearanceTableManager.Instance.FindById(ConfigId)?.Name ?? string.Empty;
}

public sealed partial class CharacterAppearanceSeriesProgress
{
    public string Name => AppearanceSeriesTableManager.Instance.FindById(SeriesId)?.Name ?? string.Empty;
    public string CompletionBadgeName => AppearanceSeriesTableManager.Instance.FindById(SeriesId)?.CompletionBadgeName ?? string.Empty;
    public string EpilogueTitle => AppearanceSeriesTableManager.Instance.FindById(SeriesId)?.EpilogueTitle ?? string.Empty;
}

public sealed partial class ShowcaseCosmeticEntry
{
    public string Name => CosmeticShowcaseTableManager.Instance.FindById(ConfigId)?.Name ?? string.Empty;
    public string AcquireHint => CosmeticShowcaseTableManager.Instance.FindById(ConfigId)?.AcquireHint ?? string.Empty;
    public string Desc => CosmeticShowcaseTableManager.Instance.FindById(ConfigId)?.Desc ?? string.Empty;
}

public sealed partial class PetCosmeticEntry
{
    public string Name => PetCosmeticTableManager.Instance.FindById(ConfigId)?.Name ?? string.Empty;
    public string AcquireHint => PetCosmeticTableManager.Instance.FindById(ConfigId)?.AcquireHint ?? string.Empty;
    public string Desc => PetCosmeticTableManager.Instance.FindById(ConfigId)?.Desc ?? string.Empty;
}

public sealed partial class SkillVfxCosmeticEntry
{
    public string Name => SkillVfxCosmeticTableManager.Instance.FindById(ConfigId)?.Name ?? string.Empty;
    public string AcquireHint => SkillVfxCosmeticTableManager.Instance.FindById(ConfigId)?.AcquireHint ?? string.Empty;
    public string Desc => SkillVfxCosmeticTableManager.Instance.FindById(ConfigId)?.Desc ?? string.Empty;
}
