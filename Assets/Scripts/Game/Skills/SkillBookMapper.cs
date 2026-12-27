using System;
using Ui = MmorpgClient.UI.Ugui.Skills;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Skills
{
    /// <summary>
    /// 技能书协议 → 技能 UI 展示模型的纯映射(服务端 docs/design/class-skills.md §4)。
    ///
    /// 只做翻译,不推算:等级、上限、价格、能否修习、余额全部原样取服务端 ListSkillsResponse。
    /// 本地图鉴(<see cref="Ui.SkillCatalog"/>)只补服务端不下发的纯展示字段(职业名、图鉴图片路径),
    /// 不授予技能、不改任何数值。不引用 UnityEngine 之外的运行时状态,EditMode 可直接喂协议对象测。
    /// </summary>
    public static class SkillBookMapper
    {
        public static string CharacterTitle => UiText.Get(UiTextIds.GAME_SKILLS_0054);

        /// <summary>服务端 target_team(1 敌方 / 2 友方 / 3 自身)→ UI 元数据写法;认不出的给空串(UI 显示"—")。</summary>
        public static string TargetTeamName(uint targetTeam) => targetTeam switch
        {
            1 => "enemy",
            2 => "ally",
            3 => "self",
            _ => string.Empty,
        };

        /// <summary>
        /// icon_key 统一成 Unity Resources 相对键:去掉 Assets/Resources/ 前缀与扩展名、反斜杠换正斜杠;
        /// 服务端没给就用约定的 UI/Skills/{id}。
        /// </summary>
        public static string NormalizeIconKey(string iconKey, uint skillId)
        {
            var manifestIcon = CharacterPetArt.SkillPath(skillId);
            if (manifestIcon != null) return manifestIcon;
            if (string.IsNullOrWhiteSpace(iconKey)) return "UI/Skills/" + skillId;
            string key = iconKey.Trim().Replace('\\', '/');
            const string resourcesPrefix = "Assets/Resources/";
            if (key.StartsWith(resourcesPrefix, StringComparison.OrdinalIgnoreCase)) key = key.Substring(resourcesPrefix.Length);
            int slash = key.LastIndexOf('/');
            int dot = key.LastIndexOf('.');
            if (dot > slash) key = key.Substring(0, dot);
            return key;
        }

        /// <summary>
        /// 整份技能书 → 一次性替换用的快照。服务端已经过滤人物/宝宝资格，客户端按 id 升序展示。
        /// presentation 取本地图鉴的展示元数据;传 null 用 <see cref="Ui.SkillCatalog.Find"/>。
        /// </summary>
        public static Ui.SkillBookSnapshot ToSnapshot(ListSkillsResponse response,
            Func<uint, Ui.SkillDefinition> presentation = null)
        {
            if (response == null) return null;
            presentation ??= id => Ui.SkillCatalog.Find(id);
            var snapshot = new Ui.SkillBookSnapshot
            {
                ClassId = response.ClassId,
                PlayerLevel = response.PlayerLevel,
                CurrencyBalance = response.CurrencyBalance,
                Title = CharacterTitle,
                Loadout = ToLoadoutView(response.Loadout),
            };
            foreach (var row in response.Catalog)
            {
                if (row == null || row.SkillTableId == 0) continue;
                var local = presentation(row.SkillTableId);
                snapshot.Entries.Add(new Ui.SkillEntryState
                {
                    Id = row.SkillTableId,
                    Rank = row.Rank,
                    RankLimit = row.RankLimit,
                    NextRankCost = row.NextRankCost,
                    LockedReason = row.UpgradeBlockTipId == 0 ? null : DescribeTip(row.UpgradeBlockTipId),
                    SeasonId = row.SeasonId,
                    ScrollId = row.ScrollId,
                    RarityTier = row.RarityTier,
                    CraftUnlockRequired = row.CraftUnlockRequired,
                    UnlockedByBook = row.UnlockedByBook,
                    Equipped = row.Equipped,
                    Definition = new Ui.SkillDefinition
                    {
                        id = row.SkillTableId,
                        classId = row.ClassId,
                        className = local?.className,
                        name = row.Name,
                        type = row.Passive ? "passive" : "active",
                        originLabel = OriginLabel(row.AbilityKind),
                        actionTags = row.ActionTags,
                        unlockLevel = row.UnlockLevel,
                        maxRank = row.MaxRank,
                        targetTeam = TargetTeamName(row.TargetTeam),
                        allowDeadTarget = row.AllowDeadTarget,
                        maxTargets = row.MaxTargets,
                        manaPercent = row.ManaPercent,
                        cooldownRounds = row.CooldownRounds,
                        durationRounds = row.DurationRounds,
                        supportPreview = row.SupportPreview?.Clone(),
                        description = row.Description,
                        iconPath = local?.iconPath,
                        iconResource = NormalizeIconKey(row.IconKey, row.SkillTableId),
                        scrollId = row.ScrollId,
                        rarityTier = row.RarityTier,
                        abilityKind = row.AbilityKind,
                        secondaryTargetPolicy = row.SecondaryTargetPolicy,
                        exclusiveGroup = row.ExclusiveGroup,
                    },
                });
            }
            snapshot.Entries.Sort((a, b) => a.Id.CompareTo(b.Id));
            return snapshot;
        }

        private static string OriginLabel(uint abilityKind) =>
            abilityKind == 3 ? UiText.Get(UiTextIds.GAME_SKILLS_0055) : abilityKind == 4 ? UiText.Get(UiTextIds.GAME_SKILLS_0056) : null;

        /// <summary>
        /// 切语种后把快照里从配置表拷来的文字（技能名、描述、来源角标）换成新语种；其余字段是服务端数据，不动。
        /// 与 <see cref="ToSnapshot"/> 同源：回包里的技能名、描述本来就按 id 读 Skill 配置表。
        /// </summary>
        public static void RelocalizeTableText(Ui.SkillDefinition definition)
        {
            if (definition == null) return;
            var row = MmorpgClient.Table.SkillTableManager.Instance.FindById(definition.id);
            definition.name = row?.Name ?? string.Empty;
            definition.description = row?.Description ?? string.Empty;
            definition.originLabel = OriginLabel(definition.abilityKind);
        }

        private static Ui.SkillLoadoutView ToLoadoutView(SkillLoadoutSnapshot proto)
        {
            if (proto == null || proto.StateVersion == 0) return null;
            var view = new Ui.SkillLoadoutView
            {
                CustomEnabled = proto.CustomEnabled,
                ActiveSchemeId = proto.ActiveSchemeId,
                StateVersion = proto.StateVersion,
                MaxPassiveSlots = proto.MaxPassiveSlots > 0 ? proto.MaxPassiveSlots : 3u,
                MaxPursuitSlots = proto.MaxPursuitSlots > 0 ? proto.MaxPursuitSlots : 1u,
                MaxOpeningSlots = proto.MaxOpeningSlots > 0 ? proto.MaxOpeningSlots : 1u,
                UnlockedSchemes = proto.UnlockedSchemes > 0 ? proto.UnlockedSchemes : 2u,
                MaxSchemes = proto.MaxSchemes > 0 ? proto.MaxSchemes : 7u,
                FreeSchemes = proto.FreeSchemes > 0 ? proto.FreeSchemes : 2u,
                LightCardBonusSchemes = proto.LightCardBonusSchemes,
                RentedExtraSlots = proto.RentedExtraSlots,
                RentExpiresAtSec = proto.RentExpiresAtSec,
                ServerNowSec = proto.ServerNowSec,
                RentUnitPriceDiamond = proto.RentUnitPriceDiamond,
                RentPeriodDays = proto.RentPeriodDays,
                RentMaxRemainingDays = proto.RentMaxRemainingDays,
                DiamondBalance = proto.DiamondBalance,
                AttributeResetCostGold = proto.AttributeResetCostGold,
                AttributeSwitchCooldownUntil = proto.AttributeSwitchCooldownUntil,
                ActiveAttributeSchemeId = proto.ActiveAttributeSchemeId > 0 ? proto.ActiveAttributeSchemeId : 1u,
                LastRequestId = proto.LastRequestId,
            };
            foreach (var scheme in proto.Schemes)
            {
                if (scheme == null || scheme.SchemeId == 0) continue;
                var item = new Ui.SkillLoadoutSchemeView
                {
                    SchemeId = scheme.SchemeId,
                    Name = !string.IsNullOrEmpty(scheme.Name)
                        ? UiText.ResolveServerText(scheme.Name)
                        : Ui.SkillLoadoutView.DefaultSchemeName(scheme.SchemeId),
                    RoleTag = scheme.RoleTag,
                    AttributeRemaining = scheme.AttributeRemaining,
                    AttributeTotalPoints = scheme.AttributeTotalPoints,
                    WuxingElement = scheme.WuxingElement,
                    YinyangStance = scheme.YinyangStance,
                };
                item.PassiveSkillIds.AddRange(scheme.PassiveSkillIds);
                item.PursuitSkillIds.AddRange(scheme.PursuitSkillIds);
                item.OpeningSkillIds.AddRange(scheme.OpeningSkillIds);
                foreach (var kv in scheme.AttributeAllocated)
                    item.AttributeAllocated[kv.Key] = kv.Value;
                view.Schemes.Add(item);
            }
            view.Schemes.Sort((a, b) => a.SchemeId.CompareTo(b.SchemeId));
            return view;
        }

        /// <summary>
        /// 技能书 / 修习的 tip 文案。按生成的 skill_error / common_error 枚举映射(文案逐字镜像 data/tip/Tip.xlsx,
        /// 表改了要同步这里),不写数字;未收录的退回全仓既有口径 "tip=N"。
        /// </summary>
        public static string DescribeTip(uint tipId) => tipId switch
        {
            (uint)skill_error.KSkillNotInClass => UiText.Get(UiTextIds.GAME_SKILLS_0057),
            (uint)skill_error.KSkillRankChanged => UiText.Get(UiTextIds.GAME_SKILLS_0058),
            (uint)skill_error.KSkillUpgradeCountInvalid => UiText.Get(UiTextIds.GAME_SKILLS_0006),
            (uint)skill_error.KSkillLevelNotEnough => UiText.Get(UiTextIds.GAME_SKILLS_0059),
            (uint)skill_error.KSkillMaxRankReached => UiText.Get(UiTextIds.GAME_SKILLS_0060),
            (uint)skill_error.KSkillGoldNotEnough => UiText.Get(UiTextIds.GAME_ATTRIBUTE_0022),
            (uint)skill_error.KSkillUpgradeBusy => UiText.Get(UiTextIds.GAME_SKILLS_0061),
            (uint)skill_error.KSkillScrollInvalid => UiText.Get(UiTextIds.GAME_SKILLS_0062),
            (uint)skill_error.KSkillBookNotFound => UiText.Get(UiTextIds.GAME_SKILLS_0063),
            (uint)skill_error.KSkillBookNotDismantlable => UiText.Get(UiTextIds.GAME_SKILLS_0064),
            (uint)skill_error.KSkillCraftMaterialNotEnough => UiText.Get(UiTextIds.GAME_SKILLS_0065),
            (uint)skill_error.KSkillCraftRevisionChanged => UiText.Get(UiTextIds.GAME_SKILLS_0066),
            (uint)skill_error.KSkillCraftBookRequired => UiText.Get(UiTextIds.GAME_SKILLS_0067),
            (uint)skill_error.KSkillAlreadyBookUnlocked => UiText.Get(UiTextIds.GAME_SKILLS_0068),
            (uint)skill_error.KSkillProxyStallRequiresMaster => UiText.Get(UiTextIds.GAME_SKILLS_0069),
            (uint)skill_error.KSkillProxyFeeInvalid => UiText.Get(UiTextIds.GAME_SKILLS_0070),
            (uint)skill_error.KSkillLoadoutSlotLimitReached => UiText.Get(UiTextIds.GAME_SKILLS_0071),
            (uint)skill_error.KSkillLoadoutConflict => UiText.Get(UiTextIds.GAME_SKILLS_0072),
            (uint)skill_error.KSkillLoadoutNotLearned => UiText.Get(UiTextIds.GAME_SKILLS_0073),
            (uint)skill_error.KSkillLoadoutSchemeInvalid => UiText.Get(UiTextIds.GAME_SKILLS_0074),
            (uint)skill_error.KSkillLoadoutVersionChanged => UiText.Get(UiTextIds.GAME_SKILLS_0075),
            (uint)skill_error.KSkillLoadoutNameInvalid => UiText.Get(UiTextIds.GAME_SKILLS_0076),
            (uint)skill_error.KSkillLoadoutRentPriceChanged => UiText.Get(UiTextIds.GAME_SKILLS_0077),
            (uint)skill_error.KSkillLoadoutRentDiamondNotEnough => UiText.Get(UiTextIds.GAME_SKILLS_0078),
            (uint)skill_error.KSkillLoadoutRentStackLimit => UiText.Get(UiTextIds.GAME_SKILLS_0079),
            (uint)skill_error.KSkillLoadoutRentSlotsInvalid => UiText.Get(UiTextIds.GAME_SKILLS_0080),
            (uint)skill_error.KSkillLoadoutAttributeInvalid => UiText.Get(UiTextIds.GAME_SKILLS_0081),
            (uint)skill_error.KSkillLoadoutAttributeResetRequired => UiText.Get(UiTextIds.GAME_SKILLS_0082),
            (uint)attribute_error.KAttributeGoldNotEnough => UiText.Get(UiTextIds.GAME_SKILLS_0083),
            (uint)equip_error.KEquipProxyMasterUnavailable => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0121),
            (uint)equip_error.KEquipProxyFeeChanged => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0186),
            (uint)season_error.KSeasonSkillNoUpgrade => UiText.Get(UiTextIds.GAME_SKILLS_0084),
            (uint)common_error.KInvalidTableId => UiText.Get(UiTextIds.GAME_SKILLS_0085),
            (uint)common_error.KServiceUnavailable => UiText.Get(UiTextIds.GAME_SKILLS_0086),
            (uint)common_error.KEntityIsNull => UiText.Get(UiTextIds.GAME_SKILLS_0087),
            // 扣银两失败透传的资产段码(冻结 / 余额被并发花掉)客户端没有生成枚举,按全仓口径显示编号,不手抄数字
            _ => $"tip={tipId}",
        };

        public static string DescribeTip(string what, TipInfoMessage tip)
        {
            if (tip == null || tip.Id == 0) return what;
            return $"{what}:{DescribeTip(tip.Id)}";
        }

        /// <summary>修习结果的一句话:实际修成几重;少于请求次数时带上停止原因。</summary>
        public static string DescribeUpgrade(string skillName, uint upgradedCount, uint stopTipId)
        {
            string name = string.IsNullOrEmpty(skillName) ? UiText.Get(UiTextIds.GAME_SKILLS_0088) : UiText.Format(UiTextIds.COMMON_BRACKETED_NAME_FMT, skillName);
            string done = UiText.Format(UiTextIds.GAME_SKILLS_0089,name,upgradedCount);
            return stopTipId == 0 ? done : UiText.Format(UiTextIds.GAME_SKILLS_0090,done,DescribeTip(stopTipId));
        }
    }
}
