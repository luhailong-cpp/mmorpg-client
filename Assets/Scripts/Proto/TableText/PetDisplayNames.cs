// 灵宠名是玩家写的字：服务端只发玩家起的名，没起过为空。这里没起过名时按灵宠种类查 Pet 表取物种名，两者都没有返回空串。
// 玩家写的字不解析 @@i18n 令牌。说明见服务端仓库 docs/design/localization-ui-text-system.md 第九节。
using MmorpgClient.Table;

internal static class PetDisplayNames
{
    public static string Of(string customName, uint petTableId)
        => string.IsNullOrWhiteSpace(customName) ? PetTableManager.Instance.FindById(petTableId)?.Name ?? string.Empty : customName;
}

public sealed partial class PetInfo
{
    public string DisplayName => PetDisplayNames.Of(Name, PetTableId);
}

public sealed partial class EquipLoadoutLinkedPetOption
{
    public string DisplayName => PetDisplayNames.Of(Name, PetTableId);
}

public sealed partial class BattlePrepPetOption
{
    public string DisplayName => PetDisplayNames.Of(PetName, PetTableId);
}

public sealed partial class BattlePrepPlayerState
{
    public string SelectedPetDisplayName => PetDisplayNames.Of(SelectedPetName, SelectedPetTableId);
}

public sealed partial class BattleActorBuildSummary
{
    public string ActivePetDisplayName => PetDisplayNames.Of(ActivePetName, ActivePetTableId);
}

public sealed partial class SavedBattleBuildBookmarkView
{
    public string ActivePetDisplayName => PetDisplayNames.Of(ActivePetName, ActivePetTableId);
}
