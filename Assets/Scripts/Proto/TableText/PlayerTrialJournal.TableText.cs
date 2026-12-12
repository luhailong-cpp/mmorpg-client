// scene/player_trial_journal.proto：服务端只发配置表行 ID，展示文字在这里按 ID 查客户端自己的配置表。
// 切语种时 TableLocalizationApplier 会就地改写表行，所以每次读到的都是当前语种；查不到返回空串，由调用方兜底。
// 说明见服务端仓库 docs/design/localization-ui-text-system.md 第八、九节。
using System.Linq;
using MmorpgClient.Table;

public sealed partial class TrialJournalSealView
{
    public string Title => TrialJournalSealTableManager.Instance.FindById(SealId)?.Title ?? string.Empty;
    public string Desc => TrialJournalSealTableManager.Instance.FindById(SealId)?.Desc ?? string.Empty;
}

public sealed partial class TrialJournalEntryView
{
    public string RuleVersionName => TrialJournalEntryTableManager.Instance.FindById(EntryId)?.RuleVersionName ?? string.Empty;
    public string DisplayName => TrialJournalEntryTableManager.Instance.FindById(EntryId)?.DisplayName ?? string.Empty;
    public string Desc => TrialJournalEntryTableManager.Instance.FindById(EntryId)?.Desc ?? string.Empty;
}

public sealed partial class TrialJournalChapterView
{
    /// <summary>章名写在该章每个条目的行上，取第一行。</summary>
    public string ChapterName => TrialJournalEntryTableManager.Instance.GetByChapterId(ChapterId).FirstOrDefault()?.ChapterName ?? string.Empty;
}

public sealed partial class TrialJournalMilestoneView
{
    public string Title => TrialJournalMilestoneTableManager.Instance.FindById(MilestoneId)?.Title ?? string.Empty;
    public string Desc => TrialJournalMilestoneTableManager.Instance.FindById(MilestoneId)?.Desc ?? string.Empty;
    public string BadgeName => TrialJournalMilestoneTableManager.Instance.FindById(MilestoneId)?.BadgeName ?? string.Empty;
    public string CommentaryTitle => TrialJournalMilestoneTableManager.Instance.FindById(MilestoneId)?.CommentaryTitle ?? string.Empty;
    public string CommentaryBody => TrialJournalMilestoneTableManager.Instance.FindById(MilestoneId)?.CommentaryBody ?? string.Empty;
    public string GrantPetCosmeticName => PetCosmeticTableManager.Instance.FindById(GrantPetCosmeticId)?.Name ?? string.Empty;
    public string GrantSkillVfxName => SkillVfxCosmeticTableManager.Instance.FindById(GrantSkillVfxId)?.Name ?? string.Empty;
    /// <summary>奖励形象用外观字符串 ID 标识，不是行 ID。</summary>
    public string GrantAppearanceName => string.IsNullOrEmpty(GrantAppearanceId)
        ? string.Empty
        : CharacterAppearanceTableManager.Instance.FindAll().FirstOrDefault(row => row.AppearanceId == GrantAppearanceId)?.Name ?? string.Empty;
}

public sealed partial class TrialRedeemableArtifactOption
{
    public string Name => EquipArtifactTableManager.Instance.FindById(ArtifactEffectId)?.Name ?? string.Empty;
    public string Description => EquipArtifactTableManager.Instance.FindById(ArtifactEffectId)?.Description ?? string.Empty;
}
