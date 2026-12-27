using System;
using System.Collections.Generic;
using System.Text;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.CoreLoop
{
    /// <summary>免费道家五行阵法静态说明（与服务端 wuxing_expansion_rules.h 逐项一致，零数值付费）。</summary>
    public readonly struct WuxingFormationDef
    {
        public uint Id { get; }
        public string Name { get; }
        public uint Element { get; }
        public uint CountersId { get; }
        public string BonusSummary { get; }
        public string IconKey { get; }

        public WuxingFormationDef(uint id, string name, uint element, uint countersId, string bonusSummary, string iconKey)
        {
            Id = id;
            Name = name;
            Element = element;
            CountersId = countersId;
            BonusSummary = bonusSummary;
            IconKey = iconKey;
        }
    }

    /// <summary>五行幻境 15 枚局内五行符印静态说明（出塔清空，仅作展示与构筑预览）。</summary>
    public readonly struct WuxingTowerSigilDef
    {
        public uint Id { get; }
        public string Name { get; }
        public uint Element { get; }
        public uint Rarity { get; } // 1=凡品, 2=灵品, 3=仙品
        public string Description { get; }

        public WuxingTowerSigilDef(uint id, string name, uint element, uint rarity, string description)
        {
            Id = id;
            Name = name;
            Element = element;
            Rarity = rarity;
            Description = description;
        }
    }

    /// <summary>本命五行 × 阴阳攻守拨片（5 行 × 2 态 = 10 态）静态说明（与服务端 wuxing_expansion_rules.h 逐项一致）。</summary>
    public readonly struct WuxingAffinityStanceDef
    {
        public uint Element { get; }
        public uint Stance { get; }
        public string Name { get; }
        public string Description { get; }

        public WuxingAffinityStanceDef(uint element, uint stance, string name, string description)
        {
            Element = element;
            Stance = stance;
            Name = name;
            Description = description;
        }
    }

    /// <summary>
    /// 五行阵法 × 人宠五行相生 × 五行幻境 10 层爬塔 × 道友切磋坊 × 战报配装摘要的纯 C# 规则视图（零 UnityEngine 依赖）。
    /// </summary>
    public static class WuxingExpansionModels
    {
        public const uint ElementNone = 0u;
        public const uint ElementMetal = 1u;
        public const uint ElementWood = 2u;
        public const uint ElementWater = 3u;
        public const uint ElementFire = 4u;
        public const uint ElementEarth = 5u;

        public const uint StanceNone = 0u;
        public const uint StanceYang = 1u;
        public const uint StanceYin = 2u;
        public const uint AllElementsMask = 0x1Fu;
        public const uint UnlockFreeBelowLevel = 30u;
        public const ulong UnlockCostGold = 2000ul;
        public const uint CounterBonusPct = 5u;
        public const uint DrainReducePct = 3u;

        public const uint MaxFormationId = 5u;
        public const uint TowerMaxFloors = 10u;
        public const uint RealmV2Version = 2u;
        public const uint RealmV2MaxNodes = 6u;
        public const uint RealmV2ResonanceThreshold = 3u;
        public const int MaxSavedBuildBookmarks = 12;

        public const uint RealmNodeNeedBranch = 0u;
        public const uint RealmNodeNormal = 1u;
        public const uint RealmNodeElite = 2u;
        public const uint RealmNodeBoss = 3u;
        public const uint RealmNodeEvent = 4u;
        public const uint RealmNodeRest = 5u;

        public const uint RealmEventNone = 0u;
        public const uint RealmEventEncounter = 1u;
        public const uint RealmEventRest = 2u;

        public const uint RealmBranchElite = 1u;
        public const uint RealmBranchSpecial = 2u;

        public const uint DefaultFairCharPresetId = 101u;
        public const uint DefaultFairPetPresetId = 201u;

        /// <summary>五行幻境 V2 15 枚机制改造型五行奇策（号段 601..643，与服务端 wuxing_expansion_rules.h 逐项一致）。</summary>
        private static readonly UiLocalizationCache<WuxingTowerSigilDef[]> __RealmBoonsLocCache = new UiLocalizationCache<WuxingTowerSigilDef[]>(() => new WuxingTowerSigilDef[] {
            new WuxingTowerSigilDef(601u, UiText.Get(UiTextIds.GAME_CORELOOP_0279), ElementMetal, 1u, UiText.Get(UiTextIds.GAME_CORELOOP_0280)),
            new WuxingTowerSigilDef(602u, UiText.Get(UiTextIds.GAME_CORELOOP_0281), ElementMetal, 2u, UiText.Get(UiTextIds.GAME_CORELOOP_0282)),
            new WuxingTowerSigilDef(603u, UiText.Get(UiTextIds.GAME_CORELOOP_0283), ElementMetal, 3u, UiText.Get(UiTextIds.GAME_CORELOOP_0284)),

            new WuxingTowerSigilDef(611u, UiText.Get(UiTextIds.GAME_CORELOOP_0285), ElementWood,  1u, UiText.Get(UiTextIds.GAME_CORELOOP_0286)),
            new WuxingTowerSigilDef(612u, UiText.Get(UiTextIds.GAME_CORELOOP_0287), ElementWood,  2u, UiText.Get(UiTextIds.GAME_CORELOOP_0288)),
            new WuxingTowerSigilDef(613u, UiText.Get(UiTextIds.GAME_CORELOOP_0289), ElementWood,  3u, UiText.Get(UiTextIds.GAME_CORELOOP_0290)),

            new WuxingTowerSigilDef(621u, UiText.Get(UiTextIds.GAME_CORELOOP_0291), ElementWater, 1u, UiText.Get(UiTextIds.GAME_CORELOOP_0292)),
            new WuxingTowerSigilDef(622u, UiText.Get(UiTextIds.GAME_CORELOOP_0293), ElementWater, 2u, UiText.Get(UiTextIds.GAME_CORELOOP_0294)),
            new WuxingTowerSigilDef(623u, UiText.Get(UiTextIds.GAME_CORELOOP_0295), ElementWater, 3u, UiText.Get(UiTextIds.GAME_CORELOOP_0296)),

            new WuxingTowerSigilDef(631u, UiText.Get(UiTextIds.GAME_CORELOOP_0297), ElementFire,  1u, UiText.Get(UiTextIds.GAME_CORELOOP_0298)),
            new WuxingTowerSigilDef(632u, UiText.Get(UiTextIds.GAME_CORELOOP_0299), ElementFire,  2u, UiText.Get(UiTextIds.GAME_CORELOOP_0300)),
            new WuxingTowerSigilDef(633u, UiText.Get(UiTextIds.GAME_CORELOOP_0301), ElementFire,  3u, UiText.Get(UiTextIds.GAME_CORELOOP_0302)),

            new WuxingTowerSigilDef(641u, UiText.Get(UiTextIds.GAME_CORELOOP_0303), ElementEarth, 1u, UiText.Get(UiTextIds.GAME_CORELOOP_0304)),
            new WuxingTowerSigilDef(642u, UiText.Get(UiTextIds.GAME_CORELOOP_0305), ElementEarth, 2u, UiText.Get(UiTextIds.GAME_CORELOOP_0306)),
            new WuxingTowerSigilDef(643u, UiText.Get(UiTextIds.GAME_CORELOOP_0307), ElementEarth, 3u, UiText.Get(UiTextIds.GAME_CORELOOP_0308)),
        });
        public static WuxingTowerSigilDef[] RealmBoons => __RealmBoonsLocCache.Value;

        private static readonly UiLocalizationCache<WuxingFormationDef[]> __FormationsLocCache = new UiLocalizationCache<WuxingFormationDef[]>(() => new WuxingFormationDef[] {
            new WuxingFormationDef(1u, UiText.Get(UiTextIds.GAME_CORELOOP_0309), ElementMetal, 2u, UiText.Get(UiTextIds.GAME_CORELOOP_0310), "formation_1_tianfu"),
            new WuxingFormationDef(2u, UiText.Get(UiTextIds.GAME_CORELOOP_0311), ElementEarth, 3u, UiText.Get(UiTextIds.GAME_CORELOOP_0312), "formation_2_dizai"),
            new WuxingFormationDef(3u, UiText.Get(UiTextIds.GAME_CORELOOP_0313), ElementWood,  4u, UiText.Get(UiTextIds.GAME_CORELOOP_0314), "formation_3_fengyang"),
            new WuxingFormationDef(4u, UiText.Get(UiTextIds.GAME_CORELOOP_0315), ElementWater, 5u, UiText.Get(UiTextIds.GAME_CORELOOP_0316), "formation_4_yunchui"),
            new WuxingFormationDef(5u, UiText.Get(UiTextIds.GAME_CORELOOP_0317), ElementFire,  1u, UiText.Get(UiTextIds.GAME_CORELOOP_0318), "formation_5_huyi"),
        });
        public static WuxingFormationDef[] Formations => __FormationsLocCache.Value;

        private static readonly UiLocalizationCache<WuxingTowerSigilDef[]> __TowerSigilsLocCache = new UiLocalizationCache<WuxingTowerSigilDef[]>(() => new WuxingTowerSigilDef[] {
            new WuxingTowerSigilDef(101u, UiText.Get(UiTextIds.GAME_CORELOOP_0319), ElementMetal, 1u, UiText.Get(UiTextIds.GAME_CORELOOP_0320)),
            new WuxingTowerSigilDef(102u, UiText.Get(UiTextIds.GAME_CORELOOP_0321), ElementMetal, 2u, UiText.Get(UiTextIds.GAME_CORELOOP_0322)),
            new WuxingTowerSigilDef(103u, UiText.Get(UiTextIds.GAME_CORELOOP_0323), ElementMetal, 3u, UiText.Get(UiTextIds.GAME_CORELOOP_0324)),

            new WuxingTowerSigilDef(201u, UiText.Get(UiTextIds.GAME_CORELOOP_0325), ElementWood,  1u, UiText.Get(UiTextIds.GAME_CORELOOP_0326)),
            new WuxingTowerSigilDef(202u, UiText.Get(UiTextIds.GAME_CORELOOP_0327), ElementWood,  2u, UiText.Get(UiTextIds.GAME_CORELOOP_0328)),
            new WuxingTowerSigilDef(203u, UiText.Get(UiTextIds.GAME_CORELOOP_0329), ElementWood,  3u, UiText.Get(UiTextIds.GAME_CORELOOP_0330)),

            new WuxingTowerSigilDef(301u, UiText.Get(UiTextIds.GAME_CORELOOP_0331), ElementWater, 1u, UiText.Get(UiTextIds.GAME_CORELOOP_0332)),
            new WuxingTowerSigilDef(302u, UiText.Get(UiTextIds.GAME_CORELOOP_0333), ElementWater, 2u, UiText.Get(UiTextIds.GAME_CORELOOP_0334)),
            new WuxingTowerSigilDef(303u, UiText.Get(UiTextIds.GAME_CORELOOP_0335), ElementWater, 3u, UiText.Get(UiTextIds.GAME_CORELOOP_0336)),

            new WuxingTowerSigilDef(401u, UiText.Get(UiTextIds.GAME_CORELOOP_0337), ElementFire,  1u, UiText.Get(UiTextIds.GAME_CORELOOP_0338)),
            new WuxingTowerSigilDef(402u, UiText.Get(UiTextIds.GAME_CORELOOP_0339), ElementFire,  2u, UiText.Get(UiTextIds.GAME_CORELOOP_0340)),
            new WuxingTowerSigilDef(403u, UiText.Get(UiTextIds.GAME_CORELOOP_0341), ElementFire,  3u, UiText.Get(UiTextIds.GAME_CORELOOP_0342)),

            new WuxingTowerSigilDef(501u, UiText.Get(UiTextIds.GAME_CORELOOP_0343), ElementEarth, 1u, UiText.Get(UiTextIds.GAME_CORELOOP_0344)),
            new WuxingTowerSigilDef(502u, UiText.Get(UiTextIds.GAME_CORELOOP_0345), ElementEarth, 2u, UiText.Get(UiTextIds.GAME_CORELOOP_0346)),
            new WuxingTowerSigilDef(503u, UiText.Get(UiTextIds.GAME_CORELOOP_0347), ElementEarth, 3u, UiText.Get(UiTextIds.GAME_CORELOOP_0348)),
        });
        public static WuxingTowerSigilDef[] TowerSigils => __TowerSigilsLocCache.Value;

        private static readonly UiLocalizationCache<WuxingAffinityStanceDef[]> __AffinityStancesLocCache = new UiLocalizationCache<WuxingAffinityStanceDef[]>(() => new WuxingAffinityStanceDef[] {
            new WuxingAffinityStanceDef(ElementMetal, StanceYang, UiText.Get(UiTextIds.GAME_WUXING_STANCE_METAL_YANG_NAME), UiText.Get(UiTextIds.GAME_WUXING_STANCE_METAL_YANG_DESC)),
            new WuxingAffinityStanceDef(ElementMetal, StanceYin,  UiText.Get(UiTextIds.GAME_WUXING_STANCE_METAL_YIN_NAME),  UiText.Get(UiTextIds.GAME_WUXING_STANCE_METAL_YIN_DESC)),
            new WuxingAffinityStanceDef(ElementWood,  StanceYang, UiText.Get(UiTextIds.GAME_WUXING_STANCE_WOOD_YANG_NAME),  UiText.Get(UiTextIds.GAME_WUXING_STANCE_WOOD_YANG_DESC)),
            new WuxingAffinityStanceDef(ElementWood,  StanceYin,  UiText.Get(UiTextIds.GAME_WUXING_STANCE_WOOD_YIN_NAME),  UiText.Get(UiTextIds.GAME_WUXING_STANCE_WOOD_YIN_DESC)),
            new WuxingAffinityStanceDef(ElementWater, StanceYang, UiText.Get(UiTextIds.GAME_WUXING_STANCE_WATER_YANG_NAME), UiText.Get(UiTextIds.GAME_WUXING_STANCE_WATER_YANG_DESC)),
            new WuxingAffinityStanceDef(ElementWater, StanceYin,  UiText.Get(UiTextIds.GAME_WUXING_STANCE_WATER_YIN_NAME),  UiText.Get(UiTextIds.GAME_WUXING_STANCE_WATER_YIN_DESC)),
            new WuxingAffinityStanceDef(ElementFire,  StanceYang, UiText.Get(UiTextIds.GAME_WUXING_STANCE_FIRE_YANG_NAME),  UiText.Get(UiTextIds.GAME_WUXING_STANCE_FIRE_YANG_DESC)),
            new WuxingAffinityStanceDef(ElementFire,  StanceYin,  UiText.Get(UiTextIds.GAME_WUXING_STANCE_FIRE_YIN_NAME),  UiText.Get(UiTextIds.GAME_WUXING_STANCE_FIRE_YIN_DESC)),
            new WuxingAffinityStanceDef(ElementEarth, StanceYang, UiText.Get(UiTextIds.GAME_WUXING_STANCE_EARTH_YANG_NAME), UiText.Get(UiTextIds.GAME_WUXING_STANCE_EARTH_YANG_DESC)),
            new WuxingAffinityStanceDef(ElementEarth, StanceYin,  UiText.Get(UiTextIds.GAME_WUXING_STANCE_EARTH_YIN_NAME),  UiText.Get(UiTextIds.GAME_WUXING_STANCE_EARTH_YIN_DESC)),
        });
        public static WuxingAffinityStanceDef[] AffinityStances => __AffinityStancesLocCache.Value;

        public static string ElementName(uint element) => element switch
        {
            ElementMetal => UiText.Get(UiTextIds.GAME_CORELOOP_0011),
            ElementWood => UiText.Get(UiTextIds.GAME_CORELOOP_0017),
            ElementWater => UiText.Get(UiTextIds.GAME_CORELOOP_0023),
            ElementFire => UiText.Get(UiTextIds.GAME_CORELOOP_0029),
            ElementEarth => UiText.Get(UiTextIds.GAME_CORELOOP_0035),
            _ => UiText.Get(UiTextIds.GAME_BATTLE_0175),
        };

        public static string ElementIconKey(uint element) => element switch
        {
            ElementMetal => "element_metal",
            ElementWood => "element_wood",
            ElementWater => "element_water",
            ElementFire => "element_fire",
            ElementEarth => "element_earth",
            _ => string.Empty,
        };

        public static string RarityLabel(uint rarity) => rarity switch
        {
            1u => UiText.Get(UiTextIds.GAME_CORELOOP_0349),
            2u => UiText.Get(UiTextIds.GAME_CORELOOP_0350),
            3u => UiText.Get(UiTextIds.GAME_CORELOOP_0351),
            _ => UiText.Get(UiTextIds.GAME_CORELOOP_0352),
        };

        public static uint ElementOfClass(uint classId) => classId == 0u ? ElementNone : ((classId - 1u) % 5u) + 1u;

        /// <summary>创角门派自然本命五行：1 破军 → 5 土，2 玄霄 → 1 金，3 丹心 → 2 木，4 逐风 → 4 火。</summary>
        public static uint DefaultElementOfClass(uint classId) => classId switch
        {
            1u => ElementEarth,
            2u => ElementMetal,
            3u => ElementWood,
            4u => ElementFire,
            _ => ElementOfClass(classId),
        };

        public static bool IsValidElement(uint element) => element >= ElementMetal && element <= ElementEarth;

        public static bool IsValidStance(uint stance) => stance == StanceYang || stance == StanceYin;

        public static uint NormalizeStance(uint stance) => stance == StanceYin ? StanceYin : StanceYang;

        public static uint ElementBit(uint element) => IsValidElement(element) ? (1u << (int)(element - 1u)) : 0u;

        public static bool IsElementUnlocked(uint unlockedMask, uint element) =>
            IsValidElement(element) && (unlockedMask & ElementBit(element)) != 0u;

        public static uint ElementOfPet(uint petTableId) => petTableId == 0u ? ElementNone : ((petTableId - 1u) % 5u) + 1u;

        /// <summary>外圈 · 五行相克（直伤 +5%）：金克木 → 木克土 → 土克水 → 水克火 → 火克金。</summary>
        public static bool ElementCounters(uint attacker, uint defender) =>
            (attacker == ElementMetal && defender == ElementWood)
            || (attacker == ElementWood && defender == ElementEarth)
            || (attacker == ElementEarth && defender == ElementWater)
            || (attacker == ElementWater && defender == ElementFire)
            || (attacker == ElementFire && defender == ElementMetal);

        /// <summary>内圈 · 相生泄劲（受直伤 -3%）：守方五行由攻方五行所生（如火打土，火生土泄火劲）。</summary>
        public static bool ElementDrainsAttacker(uint attacker, uint defender) =>
            ElementGenerates(attacker, defender);

        public static uint CounterTargetOf(uint element) => element switch
        {
            ElementMetal => ElementWood,
            ElementWood => ElementEarth,
            ElementEarth => ElementWater,
            ElementWater => ElementFire,
            ElementFire => ElementMetal,
            _ => ElementNone,
        };

        public static uint GeneratedTargetOf(uint element) => element switch
        {
            ElementMetal => ElementWater,
            ElementWater => ElementWood,
            ElementWood => ElementFire,
            ElementFire => ElementEarth,
            ElementEarth => ElementMetal,
            _ => ElementNone,
        };

        public static uint DrainedAttackerOf(uint element) => element switch
        {
            ElementMetal => ElementEarth,
            ElementWood => ElementWater,
            ElementWater => ElementMetal,
            ElementFire => ElementWood,
            ElementEarth => ElementFire,
            _ => ElementNone,
        };

        public static bool TryFindAffinityStance(uint element, uint stance, out WuxingAffinityStanceDef def)
        {
            if (IsValidElement(element))
            {
                uint norm = NormalizeStance(stance);
                int index = (int)((element - 1u) * 2u + (norm - 1u));
                var all = AffinityStances;
                if (index >= 0 && index < all.Length)
                {
                    def = all[index];
                    return true;
                }
            }
            def = default;
            return false;
        }

        public static string StanceShortLabel(uint stance) =>
            stance == StanceYin ? UiText.Get(UiTextIds.GAME_WUXING_STANCE_YIN_SHORT) : UiText.Get(UiTextIds.GAME_WUXING_STANCE_YANG_SHORT);

        public static string StanceDialLabel(uint stance) =>
            stance == StanceYin ? UiText.Get(UiTextIds.GAME_WUXING_STANCE_YIN_LABEL) : UiText.Get(UiTextIds.GAME_WUXING_STANCE_YANG_LABEL);

        public static string StanceFullName(uint element, uint stance) =>
            TryFindAffinityStance(element, stance, out var def) ? def.Name : ElementName(element);

        public static string StanceDescription(uint element, uint stance) =>
            TryFindAffinityStance(element, stance, out var def) ? def.Description : string.Empty;

        public static string FormatDualCycleSummary(uint element)
        {
            if (!IsValidElement(element)) return string.Empty;
            uint countered = CounterTargetOf(element);
            uint drained = DrainedAttackerOf(element);
            uint generated = GeneratedTargetOf(element);
            return UiText.Format(
                UiTextIds.GAME_WUXING_CYCLE_SUMMARY_FMT,
                ElementName(countered),
                ElementName(drained),
                ElementName(drained),
                ElementName(generated));
        }

        public static bool ElementGenerates(uint producer, uint receiver) =>
            (producer == ElementMetal && receiver == ElementWater)
            || (producer == ElementWater && receiver == ElementWood)
            || (producer == ElementWood && receiver == ElementFire)
            || (producer == ElementFire && receiver == ElementEarth)
            || (producer == ElementEarth && receiver == ElementMetal);

        public static bool AreElementsMutuallyGenerating(uint first, uint second) =>
            ElementGenerates(first, second) || ElementGenerates(second, first);

        public static string DescribeSynergyForElement(uint ownerElem, uint petTableId)
        {
            uint petElem = ElementOfPet(petTableId);
            if (ownerElem == ElementNone || petElem == ElementNone)
                return UiText.Get(UiTextIds.GAME_CORELOOP_0353);
            if (ElementGenerates(ownerElem, petElem))
                return UiText.Format(UiTextIds.GAME_CORELOOP_0354, ElementName(ownerElem), ElementName(petElem));
            if (ElementGenerates(petElem, ownerElem))
                return UiText.Format(UiTextIds.GAME_CORELOOP_0354, ElementName(petElem), ElementName(ownerElem));
            return UiText.Format(UiTextIds.GAME_CORELOOP_0355, ElementName(ownerElem), ElementName(petElem));
        }

        public static string DescribeSynergy(uint classId, uint petTableId, uint activeWuxingElement = 0u)
        {
            uint ownerElem = IsValidElement(activeWuxingElement) ? activeWuxingElement : DefaultElementOfClass(classId);
            return DescribeSynergyForElement(ownerElem, petTableId);
        }

        public static bool TryFindFormation(uint formationId, out WuxingFormationDef def)
        {
            if (formationId >= 1u && formationId <= Formations.Length)
            {
                def = Formations[formationId - 1];
                return true;
            }
            def = default;
            return false;
        }

        public static string FormationName(uint formationId) =>
            TryFindFormation(formationId, out var def) ? def.Name : UiText.Get(UiTextIds.GAME_CORELOOP_0356);

        public static string FormationCounterLabel(uint myFormationId, uint enemyFormationId)
        {
            if (!TryFindFormation(myFormationId, out var mine) || !TryFindFormation(enemyFormationId, out var enemy))
                return string.Empty;
            if (mine.CountersId == enemy.Id) return UiText.Get(UiTextIds.GAME_CORELOOP_0357);
            if (enemy.CountersId == mine.Id) return UiText.Get(UiTextIds.GAME_CORELOOP_0358);
            return string.Empty;
        }

        public static bool TryFindRealmBoon(uint boonId, out WuxingTowerSigilDef def)
        {
            for (int i = 0; i < RealmBoons.Length; ++i)
            {
                if (RealmBoons[i].Id == boonId)
                {
                    def = RealmBoons[i];
                    return true;
                }
            }
            def = default;
            return false;
        }

        public static bool IsRealmBoonId(uint boonId) => TryFindRealmBoon(boonId, out _);

        public static bool TryFindSigil(uint sigilId, out WuxingTowerSigilDef def)
        {
            if (TryFindRealmBoon(sigilId, out def)) return true;
            for (int i = 0; i < TowerSigils.Length; ++i)
            {
                if (TowerSigils[i].Id == sigilId)
                {
                    def = TowerSigils[i];
                    return true;
                }
            }
            def = default;
            return false;
        }

        public static uint ComputeActiveResonanceElement(IEnumerable<uint> boonIds)
        {
            if (boonIds == null) return ElementNone;
            var counts = new uint[6];
            foreach (uint id in boonIds)
            {
                if (TryFindRealmBoon(id, out var def) && def.Element >= 1u && def.Element <= 5u)
                    counts[def.Element] += 1u;
            }
            for (uint elem = 1u; elem <= 5u; ++elem)
            {
                if (counts[elem] >= RealmV2ResonanceThreshold) return elem;
            }
            return ElementNone;
        }

        public static string ResonanceName(uint element) => element switch
        {
            ElementMetal => UiText.Get(UiTextIds.GAME_CORELOOP_0359),
            ElementWood => UiText.Get(UiTextIds.GAME_CORELOOP_0360),
            ElementWater => UiText.Get(UiTextIds.GAME_CORELOOP_0361),
            ElementFire => UiText.Get(UiTextIds.GAME_CORELOOP_0362),
            ElementEarth => UiText.Get(UiTextIds.GAME_CORELOOP_0363),
            _ => string.Empty,
        };

        public static string ResonanceDescription(uint element) => element switch
        {
            ElementMetal => UiText.Get(UiTextIds.GAME_CORELOOP_0364),
            ElementWood => UiText.Get(UiTextIds.GAME_CORELOOP_0365),
            ElementWater => UiText.Get(UiTextIds.GAME_CORELOOP_0366),
            ElementFire => UiText.Get(UiTextIds.GAME_CORELOOP_0367),
            ElementEarth => UiText.Get(UiTextIds.GAME_CORELOOP_0368),
            _ => string.Empty,
        };

        public static string FormatResonanceProgressHint(IEnumerable<uint> boonIds)
        {
            if (boonIds == null) return UiText.Get(UiTextIds.GAME_CORELOOP_0369);
            var counts = new uint[6];
            foreach (uint id in boonIds)
            {
                if (TryFindRealmBoon(id, out var def) && def.Element >= 1u && def.Element <= 5u)
                    counts[def.Element] += 1u;
            }
            for (uint elem = 1u; elem <= 5u; ++elem)
            {
                if (counts[elem] >= RealmV2ResonanceThreshold)
                    return UiText.Format(UiTextIds.GAME_CORELOOP_0370,ElementName(elem),ResonanceName(elem),ResonanceDescription(elem));
            }
            uint bestElem = ElementNone;
            uint bestCount = 0u;
            for (uint elem = 1u; elem <= 5u; ++elem)
            {
                if (counts[elem] > bestCount)
                {
                    bestCount = counts[elem];
                    bestElem = elem;
                }
            }
            if (bestElem == ElementNone) return UiText.Get(UiTextIds.GAME_CORELOOP_0369);
            uint need = RealmV2ResonanceThreshold - bestCount;
            return UiText.Format(UiTextIds.GAME_CORELOOP_0371,need,ElementName(bestElem),ResonanceName(bestElem));
        }

        public static bool CanUpgradeBoon(uint boonId, IEnumerable<uint> owned)
        {
            if (!TryFindRealmBoon(boonId, out var cur) || cur.Rarity >= 3u) return false;
            var ownedSet = owned != null ? new HashSet<uint>(owned) : new HashSet<uint>();
            for (int i = 0; i < RealmBoons.Length; ++i)
            {
                var candidate = RealmBoons[i];
                if (candidate.Element == cur.Element && candidate.Rarity > cur.Rarity && !ownedSet.Contains(candidate.Id))
                    return true;
            }
            return false;
        }

        public static string RealmNodeKindLabel(uint nodeKind) => nodeKind switch
        {
            RealmNodeNeedBranch => UiText.Get(UiTextIds.GAME_CORELOOP_0372),
            RealmNodeNormal => UiText.Get(UiTextIds.GAME_CORELOOP_0373),
            RealmNodeElite => UiText.Get(UiTextIds.GAME_CORELOOP_0374),
            RealmNodeBoss => UiText.Get(UiTextIds.GAME_CORELOOP_0375),
            RealmNodeEvent => UiText.Get(UiTextIds.GAME_CORELOOP_0376),
            RealmNodeRest => UiText.Get(UiTextIds.GAME_CORELOOP_0377),
            _ => UiText.Get(UiTextIds.GAME_CORELOOP_0378),
        };

        public static string FairCharacterPresetName(uint presetId) => presetId switch
        {
            101u => UiText.Get(UiTextIds.BATTLE_CHALLENGE_CHAR_PRESET_101),
            102u => UiText.Get(UiTextIds.BATTLE_CHALLENGE_CHAR_PRESET_102),
            103u => UiText.Get(UiTextIds.BATTLE_CHALLENGE_CHAR_PRESET_103),
            _ => UiText.Get(UiTextIds.BATTLE_CHALLENGE_CHAR_PRESET_101),
        };

        public static string FairPetPresetName(uint presetId) => presetId switch
        {
            201u => UiText.Get(UiTextIds.BATTLE_CHALLENGE_PET_PRESET_201),
            202u => UiText.Get(UiTextIds.BATTLE_CHALLENGE_PET_PRESET_202),
            203u => UiText.Get(UiTextIds.BATTLE_CHALLENGE_PET_PRESET_203),
            _ => UiText.Get(UiTextIds.BATTLE_CHALLENGE_PET_PRESET_201),
        };

        public static int CountClearedNodes(uint weeklyClearedMask, uint maxNodes = RealmV2MaxNodes)
        {
            int limit = (int)Math.Min(maxNodes > 0u ? maxNodes : RealmV2MaxNodes, 31u);
            int count = 0;
            for (int bit = 0; bit < limit; ++bit)
            {
                if ((weeklyClearedMask & (1u << bit)) != 0u) ++count;
            }
            return count;
        }

        public static bool IsNodeCleared(uint weeklyClearedMask, uint nodeIndex, uint maxNodes = RealmV2MaxNodes) =>
            nodeIndex >= 1u && nodeIndex <= maxNodes && (weeklyClearedMask & (1u << (int)(nodeIndex - 1u))) != 0u;

        public static int CountClearedFloors(uint weeklyClearedMask)
        {
            int count = 0;
            for (int bit = 0; bit < TowerMaxFloors; ++bit)
            {
                if ((weeklyClearedMask & (1u << bit)) != 0u) ++count;
            }
            return count;
        }

        public static bool IsFloorCleared(uint weeklyClearedMask, uint floor) =>
            floor >= 1u && floor <= TowerMaxFloors && (weeklyClearedMask & (1u << (int)(floor - 1u))) != 0u;

        public static string FormatCustomDuelRulesSummary(global::CustomDuelRules rules)
        {
            if (rules == null) return UiText.Get(UiTextIds.GAME_CORELOOP_0379);
            var tags = new List<string>(5)
            {
                rules.UseFreePreset ? UiText.Get(UiTextIds.GAME_CORELOOP_0380) : UiText.Get(UiTextIds.GAME_CORELOOP_0381),
            };
            if (rules.EnablePolarityRotation) tags.Add(UiText.Get(UiTextIds.GAME_CORELOOP_0382));
            if (rules.RoundLimitOverride > 0u) tags.Add(UiText.Format(UiTextIds.GAME_CORELOOP_0383,rules.RoundLimitOverride));
            if (rules.BanControlSkills) tags.Add(UiText.Get(UiTextIds.GAME_CORELOOP_0384));
            if (rules.SkillBanSlotsPerTeam > 0u) tags.Add(UiText.Format(UiTextIds.GAME_CORELOOP_0385,rules.SkillBanSlotsPerTeam));
            if (rules.SkillCloneRule != global::SkillCloneRuleKind.SkillCloneNone)
                tags.Add(UiText.Format(UiTextIds.GAME_CORELOOP_0403, MmorpgClient.Game.Battle.BattleSkillBanModels.SkillCloneRuleTitle(rules.SkillCloneRule)));
            if (rules.AllowPublicSpectate) tags.Add(UiText.Get(UiTextIds.GAME_CORELOOP_0386));
            return string.Join(" · ", tags);
        }

        public static string FormatBuildSummary(global::BattleActorBuildSummary build)
        {
            if (build == null) return string.Empty;
            var sb = new StringBuilder();
            string name = string.IsNullOrWhiteSpace(build.Name) ? UiText.Format(UiTextIds.COMMON_PLAYER_FALLBACK_FMT,build.PlayerId) : build.Name;
            string elemLabel = IsValidElement(build.WuxingElement) && build.YinyangStance != 0u
                ? StanceFullName(build.WuxingElement, build.YinyangStance)
                : ElementName(build.WuxingElement);
            sb.Append(UiText.Format(UiTextIds.GAME_CORELOOP_0387,elemLabel,FormationName(build.FormationId)));
            if (build.SeasonSealId > 0u) sb.Append(UiText.Format(UiTextIds.GAME_CORELOOP_0388,build.SeasonSealId));
            if (build.ActivePetTableId > 0u)
            {
                string petName = string.IsNullOrWhiteSpace(build.ActivePetName) ? UiText.Format(UiTextIds.GAME_CORELOOP_0389,build.ActivePetTableId) : build.ActivePetName;
                sb.Append(UiText.Format(UiTextIds.GAME_CORELOOP_0390,petName,ElementName(build.ActivePetElement)));
                if (AreElementsMutuallyGenerating(build.WuxingElement, build.ActivePetElement))
                    sb.Append(UiText.Get(UiTextIds.GAME_CORELOOP_0391));
            }
            if (build.UsedFreePreset) sb.Append(UiText.Get(UiTextIds.GAME_CORELOOP_0392));
            return UiText.Format(UiTextIds.COMMON_NAME_NOTE_FMT, name, sb.ToString());
        }
    }
}
