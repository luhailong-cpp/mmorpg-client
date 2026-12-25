// scene/player_mission.proto：服务端只发配置表行 ID，展示文字在这里按 ID 查客户端自己的配置表。
// 切语种时 TableLocalizationApplier 会就地改写表行，所以每次读到的都是当前语种；查不到返回空串，由调用方兜底。
// 说明见服务端仓库 docs/design/localization-ui-text-system.md 第八、九节。
using MmorpgClient.Table;

public sealed partial class PlayerMissionInfo
{
    public string Name => MissionTableManager.Instance.FindById(MissionId)?.Name ?? string.Empty;
    public string Description => MissionTableManager.Instance.FindById(MissionId)?.Description ?? string.Empty;
}

public sealed partial class MissionObjectiveInfo
{
    public string Description => ConditionTableManager.Instance.FindById(ConditionId)?.Description ?? string.Empty;
}
