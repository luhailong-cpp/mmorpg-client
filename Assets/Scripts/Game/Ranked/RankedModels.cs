using System;
using System.Collections.Generic;
using System.Globalization;
using Match;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Ranked
{
    /// <summary>论剑排位首发 V1 纯 C# 只读展示与状态模型（不引用 UnityEngine）。</summary>
    public static class RankedFormatting
    {
        public const uint DefaultBattleConfigId = 5;
        public const uint DefaultCharacterPresetId = 101;
        public const uint DefaultPetPresetId = 201;
        public const uint DefaultTeamSize = 1;
        public const uint DefaultWaitPromptSeconds = 120;
        public const uint MilestoneAvatarMatches = 4;
        public const uint MilestoneCardMatches = 8;
        public const uint MilestoneTalismanMatches = 12;
        public const uint DefaultMilestoneWinMatches = 6;
        public const uint DefaultTierQingfengCenti = 152000;
        public const uint DefaultTierYunzhangCenti = 160000;
        public const uint DefaultTierTianshuCenti = 172000;
        public const uint DefaultTierWushuangCenti = 185000;

        /// <summary>
        /// 预设能否用在每侧 pvpTeamSize 人的对人局（RankedPreset.min_pvp_team_size：守心、护主只在 3 人及以上提供；0 = 打怪不限）。
        /// 服务端按同一规则校验，这里只管不把选不了的预设摆给玩家；查不到表行时照常显示，交服务端判。
        /// </summary>
        public static bool IsPresetOfferedForPvpTeamSize(uint presetId, uint pvpTeamSize)
        {
            var row = MmorpgClient.Table.RankedPresetTableManager.Instance?.FindById(presetId);
            return row == null || pvpTeamSize == 0 || row.MinPvpTeamSize <= pvpTeamSize;
        }

        /// <summary>
        /// 服务端段位枚举转中文名。客户端绝不自行按分数推算段位，始终展示服务端下发的段位枚举。
        /// </summary>
        public static string TierDisplayName(RankedTier tier, bool qualified = true)
        {
            if (!qualified || tier == RankedTier.Unspecified) return UiText.Get(UiTextIds.UI_RANKED_0077);
            return tier switch
            {
                RankedTier.Chushi => UiText.Get(UiTextIds.GAME_RANKED_0018),
                RankedTier.Qingfeng => UiText.Get(UiTextIds.GAME_RANKED_0019),
                RankedTier.Yunzhang => UiText.Get(UiTextIds.UI_RANKED_0128),
                RankedTier.Tianshu => UiText.Get(UiTextIds.UI_RANKED_0129),
                RankedTier.Wushuang => UiText.Get(UiTextIds.UI_RANKED_0130),
                _ => UiText.Get(UiTextIds.UI_RANKED_0077),
            };
        }

        /// <summary>段位徽章资源键（对应 Assets/Resources/UI/Ugui/LunjianV1/rank-1..5）。</summary>
        public static string TierBadgeKey(RankedTier tier) => tier switch
        {
            RankedTier.Chushi => "rank-1",
            RankedTier.Qingfeng => "rank-2",
            RankedTier.Yunzhang => "rank-3",
            RankedTier.Tianshu => "rank-4",
            RankedTier.Wushuang => "rank-5",
            _ => "rank-1",
        };

        /// <summary>百分制积分转整数展示（154000 -> "1540"）。</summary>
        public static string FormatRating(long ratingCenti)
            => (ratingCenti / 100L).ToString(CultureInfo.InvariantCulture);

        /// <summary>百分制积分变化转带符号整数（+1600 -> "+16"，-1400 -> "-14"，0 -> "0"）。</summary>
        public static string FormatRatingDelta(long deltaCenti)
        {
            long points = deltaCenti / 100L;
            if (points > 0) return "+" + points.ToString(CultureInfo.InvariantCulture);
            return points.ToString(CultureInfo.InvariantCulture);
        }

        public static string RewardKindName(RankedRewardKind kind) => kind switch
        {
            RankedRewardKind.RankedRewardAvatarPattern => UiText.Get(UiTextIds.GAME_RANKED_0020),
            RankedRewardKind.RankedRewardCardBackground => UiText.Get(UiTextIds.GAME_RANKED_0021),
            RankedRewardKind.RankedRewardTalisman => UiText.Get(UiTextIds.GAME_RANKED_0022),
            RankedRewardKind.RankedRewardTierBadge => UiText.Get(UiTextIds.GAME_RANKED_0023),
            RankedRewardKind.RankedRewardTierTitle => UiText.Get(UiTextIds.GAME_RANKED_0024),
            RankedRewardKind.RankedRewardChampionInscription => UiText.Get(UiTextIds.GAME_RANKED_0025),
            RankedRewardKind.RankedRewardWinMilestone => UiText.Get(UiTextIds.GAME_RANKED_0026),
            _ => UiText.Get(UiTextIds.GAME_RANKED_0027),
        };

        public static string OutcomeBannerText(eBattleOutcome outcome, uint playerTeamIndex, bool isVoid)
        {
            if (isVoid || outcome == eBattleOutcome.BattleOutcomeVoid) return UiText.Get(UiTextIds.GAME_BATTLE_0137);
            if (outcome == eBattleOutcome.BattleOutcomeDraw) return UiText.Get(UiTextIds.GAME_BATTLE_0110);
            bool won = (playerTeamIndex == 0 && outcome == eBattleOutcome.BattleOutcomeSideAWin)
                || (playerTeamIndex == 1 && outcome == eBattleOutcome.BattleOutcomeSideBWin);
            return won ? UiText.Get(UiTextIds.GAME_RANKED_0028) : UiText.Get(UiTextIds.GAME_RANKED_0029);
        }

        public static string PingDisplayName(BattlePingKind kind) => kind switch
        {
            BattlePingKind.BattlePingFocus => UiText.Get(UiTextIds.GAME_RANKED_0030),
            BattlePingKind.BattlePingControl => UiText.Get(UiTextIds.GAME_RANKED_0031),
            BattlePingKind.BattlePingProtect => UiText.Get(UiTextIds.GAME_RANKED_0032),
            BattlePingKind.BattlePingDispel => UiText.Get(UiTextIds.GAME_RANKED_0033),
            _ => string.Empty,
        };

        public static string PingAssetKey(BattlePingKind kind) => kind switch
        {
            BattlePingKind.BattlePingFocus => "ping_focus",
            BattlePingKind.BattlePingControl => "ping_control",
            BattlePingKind.BattlePingProtect => "ping_protect",
            BattlePingKind.BattlePingDispel => "ping_dispel",
            _ => string.Empty,
        };

        public static string HighlightDisplayName(BattleHighlightKind kind) => kind switch
        {
            BattleHighlightKind.BattleHighlightPrimaryFocus => UiText.Get(UiTextIds.GAME_RANKED_0034),
            BattleHighlightKind.BattleHighlightTacticalControl => UiText.Get(UiTextIds.GAME_RANKED_0035),
            BattleHighlightKind.BattleHighlightSaviorSupport => UiText.Get(UiTextIds.GAME_RANKED_0036),
            BattleHighlightKind.BattleHighlightIronGuard => UiText.Get(UiTextIds.GAME_RANKED_0037),
            BattleHighlightKind.BattleHighlightClutchComeback => UiText.Get(UiTextIds.GAME_RANKED_0038),
            BattleHighlightKind.BattleHighlightUnderdogReversal => UiText.Get(UiTextIds.GAME_UNDERDOG_BADGE_TITLE),
            _ => string.Empty,
        };

        public static string HighlightAssetKey(BattleHighlightKind kind) => kind switch
        {
            BattleHighlightKind.BattleHighlightPrimaryFocus => "highlight_focus",
            BattleHighlightKind.BattleHighlightTacticalControl => "highlight_control",
            BattleHighlightKind.BattleHighlightSaviorSupport => "highlight_support",
            BattleHighlightKind.BattleHighlightIronGuard => "highlight_guard",
            BattleHighlightKind.BattleHighlightClutchComeback => "highlight_comeback",
            BattleHighlightKind.BattleHighlightUnderdogReversal => "highlight_comeback",
            _ => string.Empty,
        };

        public static string UnderdogReversalStampText(uint deficitPct)
            => deficitPct >= 12u ? UiText.Format(UiTextIds.GAME_UNDERDOG_STAMP_FMT, deficitPct) : string.Empty;

        public static string WinStreakBannerText(uint streak)
            => streak >= 3u ? UiText.Format(UiTextIds.GAME_RANKED_0039,streak) : string.Empty;

        public static string StreakBreakBannerText(uint endedStreak)
            => endedStreak >= 3u ? UiText.Format(UiTextIds.GAME_RANKED_0040,endedStreak) : string.Empty;

        public static string PrepRivalryTagText(RankedRivalryEncounter encounter)
        {
            if (encounter == null || encounter.OpponentId == 0UL || (encounter.Wins + encounter.Losses) == 0u)
                return string.Empty;
            string name = string.IsNullOrEmpty(encounter.OpponentName) ? UiText.Get(UiTextIds.GAME_RANKED_0041) : encounter.OpponentName;
            string record = UiText.Format(UiTextIds.GAME_RANKED_0042,encounter.Wins,encounter.Losses);
            return encounter.RevengeTarget
                ? UiText.Format(UiTextIds.GAME_RANKED_0043,name,record)
                : UiText.Format(UiTextIds.GAME_RANKED_0044,name,record);
        }

        public static string RevengeStampText(bool revenged, string opponentName, uint winsAfter, uint lossesAfter)
        {
            if (!revenged) return string.Empty;
            if (string.IsNullOrEmpty(opponentName))
                return UiText.Get(UiTextIds.GAME_RANKED_0045);
            return (winsAfter + lossesAfter) > 0u
                ? UiText.Format(UiTextIds.GAME_RANKED_0046,opponentName,winsAfter,lossesAfter)
                : UiText.Format(UiTextIds.GAME_RANKED_0047,opponentName);
        }

        public static string FormatWinRatePercent(uint wins, uint appearances)
        {
            if (appearances == 0u) return "0%";
            uint pct = (uint)Math.Round(wins * 100.0 / appearances);
            if (pct > 100u) pct = 100u;
            return pct.ToString(CultureInfo.InvariantCulture) + "%";
        }

        /// <summary>按玩家当前真实拥有的赛季印与灵宠，纯只读计算「一键抄配招」可执行动作与差异说明。</summary>
        public static FeaturedBuildCopyPlan EvaluateFeaturedBuildCopyPlan(
            RankedFeaturedBuildView build,
            global::SeasonStateSnapshot season,
            global::PetListInfo pets,
            Func<uint, string> sealNameLookup = null,
            Func<uint, string> petNameLookup = null)
        {
            if (build == null)
                return new FeaturedBuildCopyPlan { SummaryMessage = UiText.Get(UiTextIds.GAME_RANKED_0048) };

            var plan = new FeaturedBuildCopyPlan();
            var notes = new List<string>(3);

            if (build.SeasonSealId != 0u)
            {
                string sealName = sealNameLookup?.Invoke(build.SeasonSealId);
                if (string.IsNullOrEmpty(sealName)) sealName = UiText.Format(UiTextIds.GAME_RANKED_0049,build.SeasonSealId);
                if (season == null)
                {
                    plan.MissingSeal = true;
                    notes.Add(UiText.Format(UiTextIds.GAME_RANKED_0050,sealName));
                }
                else if (season.EquippedSealId == build.SeasonSealId)
                {
                    plan.AlreadyEquippedSeal = true;
                    notes.Add(UiText.Format(UiTextIds.GAME_RANKED_0051,sealName));
                }
                else
                {
                    bool owned = false;
                    for (int i = 0; i < season.Seals.Count; i++)
                    {
                        var opt = season.Seals[i];
                        if (opt != null && opt.SealId == build.SeasonSealId)
                        {
                            owned = true;
                            if (!string.IsNullOrEmpty(opt.Name)) sealName = opt.Name;
                            break;
                        }
                    }
                    if (owned)
                    {
                        plan.CanEquipSeal = true;
                        plan.TargetSealId = build.SeasonSealId;
                        notes.Add(UiText.Format(UiTextIds.GAME_RANKED_0052,sealName));
                    }
                    else
                    {
                        plan.MissingSeal = true;
                        notes.Add(UiText.Format(UiTextIds.GAME_RANKED_0053,sealName));
                    }
                }
            }

            if (build.StarterPetTableId != 0u)
            {
                string speciesName = petNameLookup?.Invoke(build.StarterPetTableId);
                if (string.IsNullOrEmpty(speciesName)) speciesName = UiText.Format(UiTextIds.UI_BATTLE_0390,build.StarterPetTableId);
                if (pets == null)
                {
                    plan.MissingPet = true;
                    notes.Add(UiText.Format(UiTextIds.GAME_RANKED_0054,speciesName));
                }
                else
                {
                    global::PetInfo bestMatch = null;
                    for (int i = 0; i < pets.Pets.Count; i++)
                    {
                        var p = pets.Pets[i];
                        if (p == null || p.PetId == 0UL || p.PetTableId != build.StarterPetTableId) continue;
                        if (bestMatch == null
                            || p.PetId == pets.ActivePetId
                            || (bestMatch.PetId != pets.ActivePetId && (p.Level > bestMatch.Level || (p.Level == bestMatch.Level && p.PetId < bestMatch.PetId))))
                        {
                            bestMatch = p;
                        }
                    }
                    if (bestMatch == null)
                    {
                        plan.MissingPet = true;
                        notes.Add(UiText.Format(UiTextIds.GAME_RANKED_0055,speciesName));
                    }
                    else
                    {
                        string petLabel = !string.IsNullOrEmpty(bestMatch.Name) ? bestMatch.Name : speciesName;
                        if (bestMatch.PetId == pets.ActivePetId)
                        {
                            plan.AlreadyActivePet = true;
                            notes.Add(UiText.Format(UiTextIds.GAME_RANKED_0056,petLabel));
                        }
                        else
                        {
                            plan.CanSummonPet = true;
                            plan.TargetPetId = bestMatch.PetId;
                            notes.Add(UiText.Format(UiTextIds.GAME_RANKED_0057,petLabel));
                        }
                    }
                }
            }

            if (notes.Count == 0)
                plan.SummaryMessage = UiText.Get(UiTextIds.GAME_RANKED_0058);
            else
                plan.SummaryMessage = string.Join(" · ", notes);
            return plan;
        }

        /// <summary>论剑 V7：筛选并按赛事标记 / 最高分段 / 开局时间倒序排列正在进行的正式高段排位对局。</summary>
        public static List<BattleWatchSummary> FilterAndSortLiveRankedBattles(IReadOnlyList<BattleWatchSummary> battles)
        {
            var result = new List<BattleWatchSummary>();
            if (battles == null) return result;
            for (int i = 0; i < battles.Count; i++)
            {
                var b = battles[i];
                if (b == null || b.BattleId == 0UL || b.Mode != MatchMode.PvpTeam || b.RankedTeamSize == 0u)
                    continue;
                result.Add(b);
            }
            result.Sort((a, b) =>
            {
                int cmp = b.Featured.CompareTo(a.Featured);
                if (cmp != 0) return cmp;
                cmp = b.RankedPeakRatingCenti.CompareTo(a.RankedPeakRatingCenti);
                if (cmp != 0) return cmp;
                cmp = b.CreatedAtMs.CompareTo(a.CreatedAtMs);
                if (cmp != 0) return cmp;
                return b.BattleId.CompareTo(a.BattleId);
            });
            return result;
        }

        public static string FormatLiveRankedMatchSummary(BattleWatchSummary battle)
        {
            if (battle == null || battle.BattleId == 0UL) return string.Empty;
            string scale = battle.RankedTeamSize >= 1u && battle.RankedTeamSize <= 5u
                ? $"{battle.RankedTeamSize}V{battle.RankedTeamSize}"
                : UiText.Get(UiTextIds.UI_RANKED_0160);
            string rating = battle.RankedPeakRatingCenti > 0L
                ? UiText.Format(UiTextIds.GAME_RANKED_0059,FormatRating(battle.RankedPeakRatingCenti))
                : string.Empty;
            string matchup;
            if (battle.PlayerNames.Count == 2)
            {
                string n1 = string.IsNullOrEmpty(battle.PlayerNames[0]) ? UiText.Get(UiTextIds.GAME_RANKED_0060) : battle.PlayerNames[0];
                string n2 = string.IsNullOrEmpty(battle.PlayerNames[1]) ? UiText.Get(UiTextIds.GAME_RANKED_0061) : battle.PlayerNames[1];
                matchup = $" · {n1} vs {n2}";
            }
            else if (battle.PlayerNames.Count > 2)
            {
                string n1 = string.IsNullOrEmpty(battle.PlayerNames[0]) ? UiText.Get(UiTextIds.UI_RANKED_0159) : battle.PlayerNames[0];
                matchup = UiText.Format(UiTextIds.GAME_RANKED_0062,n1,battle.PlayerNames.Count);
            }
            else
            {
                matchup = UiText.Format(UiTextIds.GAME_RANKED_0063,battle.BattleId);
            }
            return $"{scale}{rating}{matchup}";
        }

        /// <summary>论剑 V7：构造 1V1 战后「不服再战」切磋规则（自养真阵容、公开可观战、零排位分、15 秒快速应答）。</summary>
        public static global::CustomDuelRules BuildRematchDuelRules(ulong sourceBattleId) => new global::CustomDuelRules
        {
            UseFreePreset = false,
            AllowPublicSpectate = true,
            RematchSourceBattleId = sourceBattleId,
        };

        public static string FormatElapsedClock(uint seconds)
        {
            uint mm = seconds / 60u;
            uint ss = seconds % 60u;
            return mm.ToString("00", CultureInfo.InvariantCulture) + ":" + ss.ToString("00", CultureInfo.InvariantCulture);
        }

        public static string NextMilestoneHint(uint validMatches)
        {
            if (validMatches < MilestoneAvatarMatches)
                return UiText.Format(UiTextIds.GAME_RANKED_0064,MilestoneAvatarMatches - validMatches);
            if (validMatches < MilestoneCardMatches)
                return UiText.Format(UiTextIds.GAME_RANKED_0065,MilestoneCardMatches - validMatches);
            if (validMatches < MilestoneTalismanMatches)
                return UiText.Format(UiTextIds.GAME_RANKED_0066,MilestoneTalismanMatches - validMatches);
            return UiText.Get(UiTextIds.GAME_RANKED_0067);
        }

        public static string WinMilestoneHint(uint wins, uint targetWins = DefaultMilestoneWinMatches)
        {
            if (targetWins == 0) targetWins = DefaultMilestoneWinMatches;
            if (wins >= targetWins)
                return UiText.Format(UiTextIds.GAME_RANKED_0068,targetWins);
            return UiText.Format(UiTextIds.GAME_RANKED_0069,targetWins - wins,wins,targetWins);
        }

        public static string NextTierHint(
            long ratingCenti,
            RankedTier currentTier,
            bool qualified,
            uint qingfengCenti = DefaultTierQingfengCenti,
            uint yunzhangCenti = DefaultTierYunzhangCenti,
            uint tianshuCenti = DefaultTierTianshuCenti,
            uint wushuangCenti = DefaultTierWushuangCenti)
        {
            if (!qualified || currentTier == RankedTier.Unspecified)
                return UiText.Get(UiTextIds.UI_CORELOOP_0149);
            long targetCenti;
            string nextName;
            switch (currentTier)
            {
                case RankedTier.Chushi:
                    targetCenti = qingfengCenti != 0 ? qingfengCenti : DefaultTierQingfengCenti;
                    nextName = UiText.Get(UiTextIds.GAME_RANKED_0019);
                    break;
                case RankedTier.Qingfeng:
                    targetCenti = yunzhangCenti != 0 ? yunzhangCenti : DefaultTierYunzhangCenti;
                    nextName = UiText.Get(UiTextIds.UI_RANKED_0128);
                    break;
                case RankedTier.Yunzhang:
                    targetCenti = tianshuCenti != 0 ? tianshuCenti : DefaultTierTianshuCenti;
                    nextName = UiText.Get(UiTextIds.UI_RANKED_0129);
                    break;
                case RankedTier.Tianshu:
                    targetCenti = wushuangCenti != 0 ? wushuangCenti : DefaultTierWushuangCenti;
                    nextName = UiText.Get(UiTextIds.UI_RANKED_0130);
                    break;
                default:
                    return UiText.Get(UiTextIds.GAME_RANKED_0070);
            }
            long gapCenti = targetCenti - ratingCenti;
            if (gapCenti <= 0)
                return UiText.Format(UiTextIds.GAME_RANKED_0071,nextName);
            long gapPoints = (gapCenti + 99L) / 100L;
            return UiText.Format(UiTextIds.GAME_RANKED_0072,nextName,gapPoints.ToString(CultureInfo.InvariantCulture));
        }

        public static string ActivePetWarning(ulong activePetId) =>
            activePetId == 0 ? UiText.Get(UiTextIds.GAME_RANKED_0073) : string.Empty;

        public static string FormatAllowedSizesLabel(IReadOnlyList<uint> allowedSizes)
        {
            if (allowedSizes == null || allowedSizes.Count == 0)
                return UiText.Get(UiTextIds.GAME_RANKED_0074);
            var parts = new string[allowedSizes.Count];
            for (int i = 0; i < allowedSizes.Count; i++)
                parts[i] = $"{allowedSizes[i]}V{allowedSizes[i]}";
            return string.Join(" / ", parts) + UiText.Get(UiTextIds.GAME_RANKED_0075);
        }

        public static string FormatLocalDateRange(ulong startMs, ulong endMs)
        {
            if (startMs == 0UL && endMs == 0UL) return string.Empty;
            string start = startMs > 0UL
                ? DateTimeOffset.FromUnixTimeMilliseconds((long)startMs).ToLocalTime().ToString("MM-dd", CultureInfo.InvariantCulture)
                : "--";
            string end = endMs > 0UL
                ? DateTimeOffset.FromUnixTimeMilliseconds((long)endMs).ToLocalTime().ToString("MM-dd", CultureInfo.InvariantCulture)
                : "--";
            return $"{start} ~ {end}";
        }

        public static string CharacterPresetTitle(uint presetId, string serverName) =>
            !string.IsNullOrEmpty(serverName) ? serverName : presetId switch
            {
                101 => UiText.Get(UiTextIds.GAME_RANKED_0076),
                102 => UiText.Get(UiTextIds.GAME_BATTLE_0165),
                103 => UiText.Get(UiTextIds.GAME_RANKED_0077),
                _ => UiText.Format(UiTextIds.GAME_RANKED_0078,presetId),
            };

        public static string PetPresetTitle(uint presetId, string serverName) =>
            !string.IsNullOrEmpty(serverName) ? serverName : presetId switch
            {
                201 => UiText.Get(UiTextIds.GAME_RANKED_0079),
                202 => UiText.Get(UiTextIds.GAME_RANKED_0080),
                203 => UiText.Get(UiTextIds.GAME_RANKED_0081),
                _ => UiText.Format(UiTextIds.GAME_RANKED_0082,presetId),
            };

        public static string PetDefaultSpeciesName(uint presetId) => presetId switch
        {
            201 => UiText.Get(UiTextIds.GAME_RANKED_0083),
            202 => UiText.Get(UiTextIds.GAME_RANKED_0084),
            203 => UiText.Get(UiTextIds.GAME_RANKED_0085),
            _ => UiText.Get(UiTextIds.GAME_RANKED_0086),
        };
    }

    public sealed class FeaturedBuildCopyPlan
    {
        public bool CanEquipSeal { get; set; }
        public bool AlreadyEquippedSeal { get; set; }
        public bool MissingSeal { get; set; }
        public uint TargetSealId { get; set; }
        public bool CanSummonPet { get; set; }
        public bool AlreadyActivePet { get; set; }
        public bool MissingPet { get; set; }
        public ulong TargetPetId { get; set; }
        public string SummaryMessage { get; set; } = string.Empty;
        public bool HasAnyWriteAction => CanEquipSeal || CanSummonPet;
    }

    /// <summary>RPC 448 GetRankedProfile 的只读客户端快照，所有对象均为独立副本。</summary>
    public sealed class RankedProfileSnapshot
    {
        public RankedSeasonInfo CurrentSeason { get; }
        public RankedPlayerSeasonSummary CurrentProgress { get; }
        public RankedPresetSelection SelectedPresets { get; }
        public RankedCosmeticLoadout CosmeticLoadout { get; }
        public IReadOnlyList<RankedPresetView> CharacterPresets { get; }
        public IReadOnlyList<RankedPresetView> PetPresets { get; }
        public IReadOnlyList<RankedRewardEntitlement> Entitlements { get; }
        public IReadOnlyList<RankedPlayerSeasonSummary> History { get; }
        public IReadOnlyList<RankedSeasonInfo> PastSeasons { get; }
        public IReadOnlyList<RankedFeaturedBuildView> FeaturedBuilds { get; }
        public IReadOnlyList<RankedRivalrySummary> TopRivals { get; }
        public IReadOnlyList<RankedUnderdogBattleView> UnderdogBattles { get; }
        public ulong ServerTimeMs { get; }

        public bool HasSeason => CurrentSeason != null && CurrentSeason.SeasonId != 0;
        public bool IsSeasonSettling => CurrentSeason != null && CurrentSeason.State == RankedSeasonState.Settling;
        public bool AnyPastSeasonSettling
        {
            get
            {
                if (IsSeasonSettling) return true;
                for (int i = 0; i < PastSeasons.Count; i++)
                {
                    if (PastSeasons[i].State == RankedSeasonState.Settling) return true;
                }
                return false;
            }
        }
        public uint RuleVersion => CurrentSeason != null && CurrentSeason.RuleVersion != 0 ? CurrentSeason.RuleVersion : 2u;
        public uint BattleConfigId => CurrentSeason != null && CurrentSeason.BattleConfigId != 0
            ? CurrentSeason.BattleConfigId : RankedFormatting.DefaultBattleConfigId;
        public uint WaitPromptSeconds => CurrentSeason != null && CurrentSeason.WaitPromptSeconds != 0
            ? CurrentSeason.WaitPromptSeconds : RankedFormatting.DefaultWaitPromptSeconds;
        public uint TierQingfengCenti => CurrentSeason != null && CurrentSeason.TierQingfengCenti != 0
            ? CurrentSeason.TierQingfengCenti : RankedFormatting.DefaultTierQingfengCenti;
        public uint TierYunzhangCenti => CurrentSeason != null && CurrentSeason.TierYunzhangCenti != 0
            ? CurrentSeason.TierYunzhangCenti : RankedFormatting.DefaultTierYunzhangCenti;
        public uint TierTianshuCenti => CurrentSeason != null && CurrentSeason.TierTianshuCenti != 0
            ? CurrentSeason.TierTianshuCenti : RankedFormatting.DefaultTierTianshuCenti;
        public uint TierWushuangCenti => CurrentSeason != null && CurrentSeason.TierWushuangCenti != 0
            ? CurrentSeason.TierWushuangCenti : RankedFormatting.DefaultTierWushuangCenti;
        public uint MilestoneWinMatches => CurrentSeason != null && CurrentSeason.MilestoneWinMatches != 0
            ? CurrentSeason.MilestoneWinMatches : RankedFormatting.DefaultMilestoneWinMatches;

        public string GetNextTierHint() => CurrentProgress == null
            ? RankedFormatting.NextTierHint(0, RankedTier.Unspecified, false)
            : RankedFormatting.NextTierHint(
                CurrentProgress.RatingCenti, CurrentProgress.CurrentTier, CurrentProgress.Qualified,
                TierQingfengCenti, TierYunzhangCenti, TierTianshuCenti, TierWushuangCenti);

        public string GetWinMilestoneHint() =>
            RankedFormatting.WinMilestoneHint(CurrentProgress?.Wins ?? 0u, MilestoneWinMatches);

        private static readonly IReadOnlyList<uint> s_defaultAllowedSizes = Array.AsReadOnly(new[] { 1u, 3u });
        private static readonly IReadOnlyList<uint> s_defaultPrimarySizes = Array.AsReadOnly(new[] { 1u, 3u, 5u });
        private static readonly IReadOnlyList<uint> s_defaultSpecialSizes = Array.AsReadOnly(new[] { 2u, 4u });

        /// <summary>服务端权威开放中的正式会武人数档（冷启动默认 1V1 / 3V3）。</summary>
        public IReadOnlyList<uint> AllowedTeamSizes { get; }

        /// <summary>常驻主力人数档（1V1 / 3V3 / 5V5）。</summary>
        public IReadOnlyList<uint> PrimaryTeamSizes { get; }

        /// <summary>特殊玩法人数档（2V2 / 4V4，仅活动/帮会开关开启时开放）。</summary>
        public IReadOnlyList<uint> SpecialTeamSizes { get; }

        /// <summary>正式人宠会武使用本人真实养成，免费人宠仅在娱乐轮换（护卫救援 / 物法易势 5V5）启用。</summary>
        public bool UsesOwnProgression => CurrentSeason == null || CurrentSeason.UsesOwnProgression;

        public uint DefaultOpenTeamSize => AllowedTeamSizes.Count > 0 ? AllowedTeamSizes[0] : RankedFormatting.DefaultTeamSize;

        public bool IsTeamSizeOpen(uint teamSize) => ContainsSize(AllowedTeamSizes, teamSize);
        public bool IsSpecialTeamSize(uint teamSize) => ContainsSize(SpecialTeamSizes, teamSize);

        private static bool ContainsSize(IReadOnlyList<uint> list, uint value)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == value) return true;
            }
            return false;
        }

        public RankedProfileSnapshot(
            RankedSeasonInfo currentSeason,
            RankedPlayerSeasonSummary currentProgress,
            RankedPresetSelection selectedPresets,
            RankedCosmeticLoadout cosmeticLoadout,
            IReadOnlyList<RankedPresetView> characterPresets,
            IReadOnlyList<RankedPresetView> petPresets,
            IReadOnlyList<RankedRewardEntitlement> entitlements,
            IReadOnlyList<RankedPlayerSeasonSummary> history,
            IReadOnlyList<RankedSeasonInfo> pastSeasons,
            ulong serverTimeMs,
            IReadOnlyList<RankedFeaturedBuildView> featuredBuilds = null,
            IReadOnlyList<RankedRivalrySummary> topRivals = null,
            IReadOnlyList<RankedUnderdogBattleView> underdogBattles = null)
        {
            CurrentSeason = currentSeason;
            CurrentProgress = currentProgress;
            SelectedPresets = selectedPresets ?? new RankedPresetSelection
            {
                CharacterPresetId = RankedFormatting.DefaultCharacterPresetId,
                PetPresetId = RankedFormatting.DefaultPetPresetId,
            };
            CosmeticLoadout = cosmeticLoadout ?? new RankedCosmeticLoadout();
            CharacterPresets = FreezeList(characterPresets);
            PetPresets = FreezeList(petPresets);
            Entitlements = FreezeList(entitlements);
            History = FreezeList(history);
            PastSeasons = FreezeList(pastSeasons);
            FeaturedBuilds = FreezeList(featuredBuilds);
            TopRivals = FreezeList(topRivals);
            UnderdogBattles = FreezeList(underdogBattles);
            AllowedTeamSizes = currentSeason != null && currentSeason.AllowedTeamSizes.Count > 0
                ? FreezeList(currentSeason.AllowedTeamSizes)
                : s_defaultAllowedSizes;
            PrimaryTeamSizes = currentSeason != null && currentSeason.PrimaryTeamSizes.Count > 0
                ? FreezeList(currentSeason.PrimaryTeamSizes)
                : s_defaultPrimarySizes;
            SpecialTeamSizes = currentSeason != null && currentSeason.SpecialTeamSizes.Count > 0
                ? FreezeList(currentSeason.SpecialTeamSizes)
                : s_defaultSpecialSizes;
            ServerTimeMs = serverTimeMs;
        }

        private static IReadOnlyList<T> FreezeList<T>(IReadOnlyList<T> source)
        {
            if (source == null || source.Count == 0) return Array.AsReadOnly(Array.Empty<T>());
            // 一律拷贝:ReadOnlyCollection 只是只读包装,可能包着会变的 List,不能当作已冻结直接复用。
            var copy = new T[source.Count];
            for (int i = 0; i < source.Count; i++) copy[i] = source[i];
            return Array.AsReadOnly(copy);
        }

        public static RankedProfileSnapshot FromResponse(GetRankedProfileResponse resp)
        {
            if (resp == null) return null;
            var chars = new List<RankedPresetView>();
            var pets = new List<RankedPresetView>();
            foreach (var preset in resp.Presets)
            {
                if (preset == null) continue;
                var clone = preset.Clone();
                if (clone.RoleKind == 1) chars.Add(clone);
                else if (clone.RoleKind == 2) pets.Add(clone);
            }
            chars.Sort((a, b) => a.Sort != b.Sort ? a.Sort.CompareTo(b.Sort) : a.PresetId.CompareTo(b.PresetId));
            pets.Sort((a, b) => a.Sort != b.Sort ? a.Sort.CompareTo(b.Sort) : a.PresetId.CompareTo(b.PresetId));

            var entitlements = new List<RankedRewardEntitlement>(resp.Entitlements.Count);
            foreach (var e in resp.Entitlements) if (e != null) entitlements.Add(e.Clone());

            var history = new List<RankedPlayerSeasonSummary>(resp.History.Count);
            foreach (var h in resp.History) if (h != null) history.Add(h.Clone());

            var past = new List<RankedSeasonInfo>(resp.PastSeasons.Count);
            foreach (var s in resp.PastSeasons) if (s != null) past.Add(s.Clone());

            var featured = new List<RankedFeaturedBuildView>(resp.FeaturedBuilds.Count);
            foreach (var b in resp.FeaturedBuilds) if (b != null) featured.Add(b.Clone());

            var rivals = new List<RankedRivalrySummary>(resp.TopRivals.Count);
            foreach (var r in resp.TopRivals) if (r != null) rivals.Add(r.Clone());

            var underdogs = new List<RankedUnderdogBattleView>(resp.UnderdogBattles.Count);
            foreach (var u in resp.UnderdogBattles) if (u != null) underdogs.Add(u.Clone());

            return new RankedProfileSnapshot(
                resp.CurrentSeason?.Clone(),
                resp.CurrentProgress?.Clone(),
                resp.SelectedPresets?.Clone(),
                resp.CosmeticLoadout?.Clone(),
                chars,
                pets,
                entitlements,
                history,
                past,
                resp.ServerTimeMs,
                featured,
                rivals,
                underdogs);
        }

        public RankedProfileSnapshot WithPresets(RankedPresetSelection selection)
            => new RankedProfileSnapshot(
                CurrentSeason?.Clone(),
                CurrentProgress?.Clone(),
                selection?.Clone(),
                CosmeticLoadout?.Clone(),
                CharacterPresets,
                PetPresets,
                Entitlements,
                History,
                PastSeasons,
                ServerTimeMs,
                FeaturedBuilds,
                TopRivals,
                UnderdogBattles);

        public RankedProfileSnapshot WithCosmetic(RankedCosmeticLoadout loadout)
            => new RankedProfileSnapshot(
                CurrentSeason?.Clone(),
                CurrentProgress?.Clone(),
                SelectedPresets?.Clone(),
                loadout?.Clone(),
                CharacterPresets,
                PetPresets,
                Entitlements,
                History,
                PastSeasons,
                ServerTimeMs,
                FeaturedBuilds,
                TopRivals,
                UnderdogBattles);

        public RankedRewardEntitlement FindEntitlement(RankedRewardKind kind)
        {
            for (int i = 0; i < Entitlements.Count; i++)
            {
                if (Entitlements[i].Kind == kind) return Entitlements[i];
            }
            return null;
        }

        public bool HasEntitlement(RankedRewardKind kind) => FindEntitlement(kind) != null;

        public RankedRewardEntitlement FindEquippableTitleEntitlement()
        {
            var winTitle = FindEntitlement(RankedRewardKind.RankedRewardWinMilestone);
            if (winTitle != null) return winTitle;
            return FindEntitlement(RankedRewardKind.RankedRewardTierTitle);
        }

        public string ResolveTitleDisplayName(string itemCode)
        {
            if (string.IsNullOrEmpty(itemCode)) return string.Empty;
            for (int i = 0; i < Entitlements.Count; i++)
            {
                if (string.Equals(Entitlements[i].ItemCode, itemCode, StringComparison.Ordinal))
                    return RankedFormatting.RewardKindName(Entitlements[i].Kind);
            }
            return UiText.Get(UiTextIds.GAME_RANKED_0024);
        }
    }

    /// <summary>
    /// 论剑单局结算视图：清晰拆分两条权威真源：
    /// 1) scene 终局/补查带来的「日常材料额度增量」（入材料账，领取后才入包）；
    /// 2) match RPC 451 带来的「积分、段位、有效参与、季场次与展示外观权益」。
    /// 任一条未确认前严格显示「待确认」，绝不推测或本地算分。
    /// </summary>
    public sealed class RankedBattleSettlementState
    {
        public ulong BattleId { get; set; }
        public uint SeasonId { get; set; }
        public uint TeamSize { get; set; }
        public eBattleOutcome Outcome { get; set; }
        public uint PlayerTeamIndex { get; set; }
        public uint TotalRounds { get; set; }
        public bool IsVoid { get; set; }
        public bool Surrendered { get; set; }
        public bool FromRecovery { get; set; }

        // Scene 权威材料额度增量（仅记入可自选额度账，玩家需走既有领取才入包）
        public bool MaterialCreditConfirmed { get; set; }
        public uint MaterialCreditUnitsAdded { get; set; }
        public uint MaterialTradableUnitsAdded { get; set; }
        public bool MaterialPvpLossIneligible { get; set; }

        // Scene 权威战斗成长结算（经验、银两、升级与周软上限衰减提示，纯展示快照）
        public MmorpgClient.Game.CoreLoop.SettlementProgressionView Progression { get; set; }

        // 论剑 V4 本局复盘高光统计与战术徽记（纯荣誉展示，来自权威 BattleSettlementData）
        public ulong TotalDamageDealt { get; set; }
        public ulong PrimaryFocusDamageDealt { get; set; }
        public ulong TotalSupportValue { get; set; }
        public uint ControlAndDispelCount { get; set; }
        public ulong DamageTaken { get; set; }
        public BattleHighlightKind HighlightKind { get; set; }
        public uint EndedOpponentStreak { get; set; }

        // 论剑 V6 宿敌雪耻复仇荣誉印章（合并战斗服现场与 match 权威结算）
        public bool RevengedRival { get; set; }
        public string RevengedOpponentName { get; set; } = string.Empty;
        public uint RevengedWinsAfter { get; set; }
        public uint RevengedLossesAfter { get; set; }

        // 以弱胜强方案 C：入场修为、敌方平均修为与跨修为反杀百分比
        public uint EntryPowerScore { get; set; }
        public uint OpponentAvgPowerScore { get; set; }
        public uint UnderdogDeficitPct { get; set; }

        public uint EffectiveUnderdogDeficitPct
        {
            get
            {
                if (IsVoid) return 0u;
                uint fromMatch = AuthoritativeView != null ? AuthoritativeView.UnderdogDeficitPct : 0u;
                return UnderdogDeficitPct >= fromMatch ? UnderdogDeficitPct : fromMatch;
            }
        }

        // 论剑 V7 正式 1V1 战后「不服再战」对手身份（仅现场 1V1 非作废局提供，走切磋不计排位分）
        public ulong RematchOpponentId { get; set; }
        public string RematchOpponentName { get; set; } = string.Empty;

        public bool CanOfferRematch =>
            !FromRecovery && !IsVoid && EffectiveTeamSize == 1u && RematchOpponentId != 0UL;

        public bool HasCombatHighlight =>
            !IsVoid && (HighlightKind != BattleHighlightKind.BattleHighlightNone
                || TotalDamageDealt > 0 || TotalSupportValue > 0 || DamageTaken > 0 || ControlAndDispelCount > 0);

        public uint EffectiveEndedOpponentStreak
        {
            get
            {
                uint fromMatch = AuthoritativeView != null ? AuthoritativeView.EndedOpponentStreak : 0u;
                return EndedOpponentStreak >= fromMatch ? EndedOpponentStreak : fromMatch;
            }
        }

        public bool EffectiveRevengedRival =>
            !IsVoid && (RevengedRival || (AuthoritativeView != null && AuthoritativeView.RevengedRival));

        public string EffectiveRevengedOpponentName =>
            AuthoritativeView != null && AuthoritativeView.RevengedRival && !string.IsNullOrEmpty(AuthoritativeView.RevengedOpponentName)
                ? AuthoritativeView.RevengedOpponentName
                : RevengedOpponentName;

        public uint EffectiveRevengedWinsAfter =>
            AuthoritativeView != null && AuthoritativeView.RevengedRival
                ? AuthoritativeView.RevengedWinsAfter
                : RevengedWinsAfter;

        public uint EffectiveRevengedLossesAfter =>
            AuthoritativeView != null && AuthoritativeView.RevengedRival
                ? AuthoritativeView.RevengedLossesAfter
                : RevengedLossesAfter;

        // Match RPC 451 权威结算结果
        public RankedBattleSettlementView AuthoritativeView { get; set; }
        public bool RatingLoading { get; set; }
        public string RatingError { get; set; } = string.Empty;

        public RankedMatchRatingStatus RatingStatus =>
            IsVoid ? RankedMatchRatingStatus.RankedMatchRatingVoid
            : AuthoritativeView != null ? AuthoritativeView.Status
            : RankedMatchRatingStatus.RankedMatchRatingPending;

        public bool IsRatingConfirmed => RatingStatus == RankedMatchRatingStatus.RankedMatchRatingConfirmed;
        public bool IsRatingPending => !IsVoid && RatingStatus == RankedMatchRatingStatus.RankedMatchRatingPending;
        public bool IsZeroRound => RatingStatus == RankedMatchRatingStatus.RankedMatchRatingZeroRound;

        public eBattleOutcome EffectiveOutcome =>
            AuthoritativeView != null && AuthoritativeView.Outcome != eBattleOutcome.BattleOutcomeOngoing
                ? AuthoritativeView.Outcome
                : Outcome;

        public uint EffectiveTeamSize =>
            AuthoritativeView != null && AuthoritativeView.TeamSize != 0
                ? AuthoritativeView.TeamSize
                : (TeamSize != 0 ? TeamSize : RankedFormatting.DefaultTeamSize);
    }
}
