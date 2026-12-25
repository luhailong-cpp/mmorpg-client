using System;
using System.Collections.Generic;
using System.Globalization;
using Match;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Tournament
{
    /// <summary>
    /// 全服赛季战队锦标赛《群仙问道赛》V1 纯 C# 只读展示与格式化辅助（不引用 UnityEngine，WebGL2/IL2CPP 安全）。
    /// </summary>
    public static class TournamentFormatting
    {
        public static string StageDisplayName(TournamentStage stage) => stage switch
        {
            TournamentStage.Registration => UiText.Get(UiTextIds.GAME_TOURNAMENT_0090),
            TournamentStage.Qualifier => UiText.Get(UiTextIds.GAME_TOURNAMENT_0091),
            TournamentStage.Knockout => UiText.Get(UiTextIds.GAME_TOURNAMENT_0092),
            TournamentStage.Settled => UiText.Get(UiTextIds.GAME_TOURNAMENT_0093),
            _ => UiText.Get(UiTextIds.GAME_TOURNAMENT_0094),
        };

        public static string SquadStateDisplayName(TournamentSquadState state) => state switch
        {
            TournamentSquadState.Draft => UiText.Get(UiTextIds.GAME_TOURNAMENT_0095),
            TournamentSquadState.Registered => UiText.Get(UiTextIds.GAME_TOURNAMENT_0096),
            TournamentSquadState.Eliminated => UiText.Get(UiTextIds.GAME_TOURNAMENT_0097),
            TournamentSquadState.Champion => UiText.Get(UiTextIds.GAME_TOURNAMENT_0098),
            TournamentSquadState.Disbanded => UiText.Get(UiTextIds.GAME_TOURNAMENT_0099),
            _ => UiText.Get(UiTextIds.GAME_TOURNAMENT_0100),
        };

        public static string MemberRoleDisplayName(TournamentMemberRole role) => role switch
        {
            TournamentMemberRole.Captain => UiText.Get(UiTextIds.GAME_TOURNAMENT_0101),
            TournamentMemberRole.Starter => UiText.Get(UiTextIds.GAME_TOURNAMENT_0102),
            TournamentMemberRole.Substitute => UiText.Get(UiTextIds.GAME_TOURNAMENT_0103),
            _ => UiText.Get(UiTextIds.GAME_TOURNAMENT_0104),
        };

        public static string MatchStateDisplayName(TournamentMatchState state) => state switch
        {
            TournamentMatchState.WaitingOpponent => UiText.Get(UiTextIds.GAME_TOURNAMENT_0105),
            TournamentMatchState.Ready => UiText.Get(UiTextIds.GAME_TOURNAMENT_0106),
            TournamentMatchState.InBattle => UiText.Get(UiTextIds.GAME_TOURNAMENT_0107),
            TournamentMatchState.Finished => UiText.Get(UiTextIds.GAME_TOURNAMENT_0108),
            TournamentMatchState.Bye => UiText.Get(UiTextIds.GAME_TOURNAMENT_0109),
            TournamentMatchState.Forfeit => UiText.Get(UiTextIds.GAME_TOURNAMENT_0110),
            TournamentMatchState.Intermission => UiText.Get(UiTextIds.GAME_TOURNAMENT_0111),
            _ => UiText.Get(UiTextIds.GAME_TOURNAMENT_0112),
        };

        /// <summary>V2 五行地脉展示元数据（文字说明与配色解耦，绝不单靠颜色区分）。</summary>
        public readonly struct TournamentLeylineInfo
        {
            public TournamentLeylineElement Element { get; }
            public string ShortName { get; }
            public string FullName { get; }
            public string EffectSummary { get; }
            public string SpriteKey { get; }

            public TournamentLeylineInfo(
                TournamentLeylineElement element,
                string shortName,
                string fullName,
                string effectSummary,
                string spriteKey)
            {
                Element = element;
                ShortName = shortName;
                FullName = fullName;
                EffectSummary = effectSummary;
                SpriteKey = spriteKey;
            }
        }

        private static readonly UiLocalizationCache<TournamentLeylineInfo[]> __AllLeylinesLocCache = new UiLocalizationCache<TournamentLeylineInfo[]>(() => new TournamentLeylineInfo[] {
            new TournamentLeylineInfo(TournamentLeylineElement.TournamentLeylineMetal, UiText.Get(UiTextIds.GAME_TOURNAMENT_0113), UiText.Get(UiTextIds.GAME_TOURNAMENT_0114), UiText.Get(UiTextIds.GAME_TOURNAMENT_0115), "v2-a-element-metal"),
            new TournamentLeylineInfo(TournamentLeylineElement.TournamentLeylineWood,  UiText.Get(UiTextIds.GAME_TOURNAMENT_0116), UiText.Get(UiTextIds.GAME_TOURNAMENT_0117), UiText.Get(UiTextIds.GAME_TOURNAMENT_0118), "v2-a-element-wood"),
            new TournamentLeylineInfo(TournamentLeylineElement.TournamentLeylineWater, UiText.Get(UiTextIds.GAME_TOURNAMENT_0119), UiText.Get(UiTextIds.GAME_TOURNAMENT_0120), UiText.Get(UiTextIds.GAME_TOURNAMENT_0121), "v2-a-element-water"),
            new TournamentLeylineInfo(TournamentLeylineElement.TournamentLeylineFire,  UiText.Get(UiTextIds.GAME_TOURNAMENT_0122), UiText.Get(UiTextIds.GAME_TOURNAMENT_0123), UiText.Get(UiTextIds.GAME_TOURNAMENT_0124), "v2-a-element-fire"),
            new TournamentLeylineInfo(TournamentLeylineElement.TournamentLeylineEarth, UiText.Get(UiTextIds.GAME_TOURNAMENT_0125), UiText.Get(UiTextIds.GAME_TOURNAMENT_0126), UiText.Get(UiTextIds.GAME_TOURNAMENT_0127), "v2-a-element-earth"),
        });
        public static TournamentLeylineInfo[] AllLeylines => __AllLeylinesLocCache.Value;

        public static TournamentLeylineInfo GetLeylineInfo(TournamentLeylineElement element) => element switch
        {
            TournamentLeylineElement.TournamentLeylineMetal => AllLeylines[0],
            TournamentLeylineElement.TournamentLeylineWood => AllLeylines[1],
            TournamentLeylineElement.TournamentLeylineWater => AllLeylines[2],
            TournamentLeylineElement.TournamentLeylineFire => AllLeylines[3],
            TournamentLeylineElement.TournamentLeylineEarth => AllLeylines[4],
            _ => new TournamentLeylineInfo(TournamentLeylineElement.TournamentLeylineUnspecified, UiText.Get(UiTextIds.GAME_TOURNAMENT_0128), UiText.Get(UiTextIds.GAME_TOURNAMENT_0129), UiText.Get(UiTextIds.GAME_TOURNAMENT_0130), string.Empty),
        };

        /// <summary>V2 观战预设喝彩条目（严格白名单 1..6，与服务端及 phrase-01..06 完整对应）。</summary>
        public readonly struct TournamentSpectateCheerPreset
        {
            public uint PhraseId { get; }
            public string Label { get; }
            public string SpriteKey { get; }
            public bool HasNativeFloatArt { get; }

            public TournamentSpectateCheerPreset(uint phraseId, string label, string spriteKey, bool hasNativeFloatArt)
            {
                PhraseId = phraseId;
                Label = label;
                SpriteKey = spriteKey;
                HasNativeFloatArt = hasNativeFloatArt;
            }
        }

        private static readonly UiLocalizationCache<TournamentSpectateCheerPreset[]> __SpectateCheerPresetsLocCache = new UiLocalizationCache<TournamentSpectateCheerPreset[]>(() => new TournamentSpectateCheerPreset[] {
            new TournamentSpectateCheerPreset(1u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0131), "v2-c-phrase-01", false),
            new TournamentSpectateCheerPreset(2u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0132), "v2-c-phrase-02", false),
            new TournamentSpectateCheerPreset(3u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0133), "v2-c-phrase-03", true),
            new TournamentSpectateCheerPreset(4u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0134), "v2-c-phrase-04", false),
            new TournamentSpectateCheerPreset(5u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0135), "v2-c-phrase-05", false),
            new TournamentSpectateCheerPreset(6u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0136), "v2-c-phrase-06", false),
        });
        public static TournamentSpectateCheerPreset[] SpectateCheerPresets => __SpectateCheerPresetsLocCache.Value;

        public static bool TryGetCheerPreset(uint phraseId, out TournamentSpectateCheerPreset preset)
        {
            if (phraseId >= 1u && phraseId <= (uint)SpectateCheerPresets.Length)
            {
                preset = SpectateCheerPresets[phraseId - 1u];
                return true;
            }
            preset = default;
            return false;
        }

        /// <summary>计算双方真实观战人气对推比例；总和为 0 时返回中性均衡态（绝不伪造领先）。</summary>
        public static (float ratioA, float ratioB, bool isNeutral) ComputePopularitySplit(ulong countA, ulong countB)
        {
            ulong total = countA + countB;
            if (total == 0UL) return (0.5f, 0.5f, true);
            float a = (float)((double)countA / total);
            return (a, 1f - a, false);
        }

        public static string FormatBo3Score(TournamentMatchView match)
        {
            if (match == null) return string.Empty;
            uint bestOf = match.BestOf == 0 ? 1u : match.BestOf;
            if (bestOf <= 1u) return string.Empty;
            return $"BO{bestOf} {match.WinsA}:{match.WinsB}";
        }

        public static string MatchPhaseDisplayName(TournamentMatchPhase phase) => phase switch
        {
            TournamentMatchPhase.Qualifier => UiText.Get(UiTextIds.GAME_TOURNAMENT_0137),
            TournamentMatchPhase.Knockout => UiText.Get(UiTextIds.GAME_TOURNAMENT_0138),
            TournamentMatchPhase.Warmup => UiText.Get(UiTextIds.GAME_TOURNAMENT_0139),
            _ => UiText.Get(UiTextIds.GAME_TOURNAMENT_0140),
        };

        /// <summary>
        /// 观战顶部横幅方括号里的赛程标签：热身、季军战、BO3 局分，或单局的赛程名。
        /// 战斗里的赛事上下文不带「海选还是淘汰赛」，单局时到总览里按 match_id 找这一场；
        /// 找不到（别队的海选、总览还没拉到）只说「激战中」，不猜成淘汰赛。
        /// </summary>
        public static string FormatBattleTag(TournamentBattleContext context, TournamentOverviewSnapshot overview)
        {
            if (context == null) return string.Empty;
            if (context.IsWarmup) return MatchPhaseDisplayName(TournamentMatchPhase.Warmup);
            if (context.IsThirdPlace)
                return context.BestOf >= 3u
                    ? UiText.Format(UiTextIds.UI_TOURNAMENT_0019, context.BestOf, context.WinsA, context.WinsB)
                    : UiText.Get(UiTextIds.GAME_TOURNAMENT_0175);
            if (context.BestOf >= 3u)
                return UiText.Format(UiTextIds.UI_TOURNAMENT_0020, context.BestOf, context.WinsA, context.WinsB, Math.Max(1u, context.GameIndex));
            var match = overview?.FindMatch(context.MatchId);
            return match != null ? MatchPhaseDisplayName(match.Phase) : UiText.Get(UiTextIds.GAME_TOURNAMENT_0107);
        }

        /// <summary>总览主视觉卡上的阶段标签；countdown 是已经排好的倒计时文字。整页重画和每半秒的倒计时都用它，两处不会各写一份。</summary>
        public static string FormatStageTag(TournamentOverviewSnapshot overview, string countdown)
        {
            var season = overview?.Season;
            if (season == null) return string.Empty;
            switch (season.Stage)
            {
                case TournamentStage.Qualifier:
                    return overview.HasSquad
                        ? UiText.Format(UiTextIds.UI_TOURNAMENT_0061, overview.MySquad.QualifierPlayed,
                            season.QualifierMaxMatches == 0u ? 6u : season.QualifierMaxMatches)
                        : UiText.Format(UiTextIds.UI_TOURNAMENT_0062, countdown);
                case TournamentStage.Knockout:
                    return season.KnockoutTeamCount > 0u
                        ? UiText.Format(UiTextIds.UI_TOURNAMENT_0066, season.KnockoutTeamCount, countdown)
                        : UiText.Format(UiTextIds.UI_TOURNAMENT_0067, countdown);
                case TournamentStage.Settled:
                    return UiText.Format(UiTextIds.UI_TOURNAMENT_0071, countdown);
                default:
                    return UiText.Format(UiTextIds.UI_TOURNAMENT_0044, countdown);
            }
        }

        /// <summary>V3 官方预设 8 枚道家战队纹章元数据（严格白名单 1..8，零玩家自由上传图片）。</summary>
        public readonly struct TournamentEmblemInfo
        {
            public uint Id { get; }
            public string Name { get; }
            public string Glyph { get; }
            public string SpriteKey { get; }

            public TournamentEmblemInfo(uint id, string name, string glyph, string spriteKey)
            {
                Id = id;
                Name = name;
                Glyph = glyph;
                SpriteKey = spriteKey;
            }
        }

        private static readonly UiLocalizationCache<TournamentEmblemInfo[]> __AllEmblemsLocCache = new UiLocalizationCache<TournamentEmblemInfo[]>(() => new TournamentEmblemInfo[] {
            new TournamentEmblemInfo(1u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0141), UiText.Get(UiTextIds.GAME_JUBAOZHAI_0144), "v3-g-emblem-01"),
            new TournamentEmblemInfo(2u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0142), UiText.Get(UiTextIds.GAME_TOURNAMENT_0143), "v3-g-emblem-02"),
            new TournamentEmblemInfo(3u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0144), UiText.Get(UiTextIds.GAME_TOURNAMENT_0145), "v3-g-emblem-03"),
            new TournamentEmblemInfo(4u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0146), UiText.Get(UiTextIds.GAME_TOURNAMENT_0147), "v3-g-emblem-04"),
            new TournamentEmblemInfo(5u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0148), UiText.Get(UiTextIds.GAME_TOURNAMENT_0149), "v3-g-emblem-05"),
            new TournamentEmblemInfo(6u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0150), UiText.Get(UiTextIds.GAME_TOURNAMENT_0151), "v3-g-emblem-06"),
            new TournamentEmblemInfo(7u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0152), UiText.Get(UiTextIds.GAME_TOURNAMENT_0153), "v3-g-emblem-07"),
            new TournamentEmblemInfo(8u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0154), UiText.Get(UiTextIds.GAME_TOURNAMENT_0155), "v3-g-emblem-08"),
        });
        public static TournamentEmblemInfo[] AllEmblems => __AllEmblemsLocCache.Value;

        public static uint NormalizeEmblemId(uint emblemId) =>
            emblemId >= 1u && emblemId <= (uint)AllEmblems.Length ? emblemId : 1u;

        public static TournamentEmblemInfo GetEmblemInfo(uint emblemId) =>
            AllEmblems[NormalizeEmblemId(emblemId) - 1u];

        public static string PredictionResultDisplayName(uint resultState) => resultState switch
        {
            1u => UiText.Get(UiTextIds.GAME_TOURNAMENT_0156),
            2u => UiText.Get(UiTextIds.GAME_TOURNAMENT_0157),
            _ => UiText.Get(UiTextIds.GAME_TOURNAMENT_0158),
        };

        /// <summary>V4 模块 J：战队单赛季纯荣誉铭牌元数据（6 枚，对应 honor_bits bit0..5，零战力加成）。</summary>
        public readonly struct TournamentHonorInfo
        {
            public int BitIndex { get; }
            public uint BitMask { get; }
            public string Name { get; }
            public string ShortGlyph { get; }
            public string ConditionDesc { get; }
            public string SpriteKey { get; }

            public TournamentHonorInfo(int bitIndex, string name, string shortGlyph, string conditionDesc, string spriteKey)
            {
                BitIndex = bitIndex;
                BitMask = 1u << bitIndex;
                Name = name;
                ShortGlyph = shortGlyph;
                ConditionDesc = conditionDesc;
                SpriteKey = spriteKey;
            }
        }

        private static readonly UiLocalizationCache<TournamentHonorInfo[]> __AllHonorsLocCache = new UiLocalizationCache<TournamentHonorInfo[]>(() => new TournamentHonorInfo[] {
            new TournamentHonorInfo(0, UiText.Get(UiTextIds.GAME_SOCIAL_0079), UiText.Get(UiTextIds.GAME_TOURNAMENT_0159), UiText.Get(UiTextIds.GAME_TOURNAMENT_0160), "v4-j-honor-01"),
            new TournamentHonorInfo(1, UiText.Get(UiTextIds.GAME_TOURNAMENT_0161), UiText.Get(UiTextIds.GAME_JIANGHU_0062), UiText.Get(UiTextIds.GAME_TOURNAMENT_0162), "v4-j-honor-02"),
            new TournamentHonorInfo(2, UiText.Get(UiTextIds.GAME_TOURNAMENT_0163), UiText.Get(UiTextIds.GAME_TOURNAMENT_0164), UiText.Get(UiTextIds.GAME_TOURNAMENT_0165), "v4-j-honor-03"),
            new TournamentHonorInfo(3, UiText.Get(UiTextIds.GAME_TOURNAMENT_0135), UiText.Get(UiTextIds.GAME_TOURNAMENT_0166), UiText.Get(UiTextIds.GAME_TOURNAMENT_0167), "v4-j-honor-04"),
            new TournamentHonorInfo(4, UiText.Get(UiTextIds.GAME_TOURNAMENT_0168), UiText.Get(UiTextIds.GAME_TOURNAMENT_0169), UiText.Get(UiTextIds.GAME_TOURNAMENT_0170), "v4-j-honor-05"),
            new TournamentHonorInfo(5, UiText.Get(UiTextIds.GAME_TOURNAMENT_0171), UiText.Get(UiTextIds.GAME_TOURNAMENT_0155), UiText.Get(UiTextIds.GAME_TOURNAMENT_0172), "v4-j-honor-06"),
        });
        public static TournamentHonorInfo[] AllHonors => __AllHonorsLocCache.Value;

        public static bool HasHonorBit(uint honorBits, int bitIndex) =>
            bitIndex >= 0 && bitIndex < AllHonors.Length && (honorBits & (1u << bitIndex)) != 0u;

        public static int CountUnlockedHonors(uint honorBits)
        {
            int count = 0;
            for (int i = 0; i < AllHonors.Length; i++)
            {
                if ((honorBits & AllHonors[i].BitMask) != 0u) count++;
            }
            return count;
        }

        public static string HighlightTagDisplayName(TournamentHighlightTag tag) => Match.TournamentHighlightEntry.FormatTagLabel(tag);

        public static string FormatMvpMetrics(TournamentMatchView match)
        {
            if (match == null || match.MvpPlayerId == 0UL) return string.Empty;
            return string.Format(CultureInfo.InvariantCulture,
                UiText.Get(UiTextIds.GAME_TOURNAMENT_0178),
                match.MvpScore, match.MvpDamage, match.MvpHealing, match.MvpControls);
        }

        public static string RewardTierDisplayName(TournamentRewardTierKind tier) => tier switch
        {
            TournamentRewardTierKind.TournamentRewardTierChampion => UiText.Get(UiTextIds.GAME_TOURNAMENT_0098),
            TournamentRewardTierKind.TournamentRewardTierRunnerUp => UiText.Get(UiTextIds.GAME_TOURNAMENT_0179),
            TournamentRewardTierKind.TournamentRewardTierThirdPlace => UiText.Get(UiTextIds.GAME_TOURNAMENT_0180),
            TournamentRewardTierKind.TournamentRewardTierTop4 => UiText.Get(UiTextIds.GAME_TOURNAMENT_0181),
            TournamentRewardTierKind.TournamentRewardTierTop8 => UiText.Get(UiTextIds.GAME_TOURNAMENT_0182),
            TournamentRewardTierKind.TournamentRewardTierTop16 => UiText.Get(UiTextIds.GAME_TOURNAMENT_0183),
            TournamentRewardTierKind.TournamentRewardTierParticipant => UiText.Get(UiTextIds.GAME_TOURNAMENT_0184),
            TournamentRewardTierKind.TournamentRewardTierCheer => UiText.Get(UiTextIds.GAME_TOURNAMENT_0185),
            TournamentRewardTierKind.TournamentRewardTierPrediction => UiText.Get(UiTextIds.GAME_TOURNAMENT_0186),
            _ => UiText.Get(UiTextIds.GAME_TOURNAMENT_0187),
        };

        /// <summary>
        /// 奖励的称号与徽章一行，两样都没有时返回空串。title_code / badge_code 是服务端的稳定代码（如 tournament_champion），
        /// 不是给玩家看的字：这里只用它们判断有没有，名字按奖励档位取。
        /// </summary>
        public static string FormatHonorLine(TournamentRewardTierKind tier, string titleCode, string badgeCode)
        {
            bool hasTitle = !string.IsNullOrEmpty(titleCode);
            bool hasBadge = !string.IsNullOrEmpty(badgeCode);
            string name = RewardTierDisplayName(tier);
            if (hasTitle && hasBadge) return UiText.Format(UiTextIds.UI_TOURNAMENT_0314, name, name);
            if (hasTitle) return UiText.Format(UiTextIds.UI_TOURNAMENT_0315, name);
            return hasBadge ? UiText.Format(UiTextIds.UI_TOURNAMENT_0316, name) : string.Empty;
        }

        /// <summary>冠军战队的队长，城里冠军玉座上站的就是这一位；名单里没标队长时取第一名成员，没有名单返回 null。</summary>
        public static TournamentMemberView FindChampionCaptain(TournamentSeasonView season)
        {
            if (season == null || season.ChampionMembers.Count == 0) return null;
            for (int i = 0; i < season.ChampionMembers.Count; i++)
            {
                if (season.ChampionMembers[i].Role == TournamentMemberRole.Captain) return season.ChampionMembers[i];
            }
            return season.ChampionMembers[0];
        }

        /// <summary>城里冠军玉座的名牌：届数、战旗、队名，决赛问鼎之星有名字时另起一行。</summary>
        public static string FormatChampionNameplate(TournamentSeasonView season)
        {
            if (season == null) return string.Empty;
            string squadName = !string.IsNullOrEmpty(season.ChampionSquadName)
                ? season.ChampionSquadName
                : UiText.Format(UiTextIds.UI_TOURNAMENT_0006, season.ChampionSquadId);
            string mvpLine = season.FinalMvpPlayerId != 0UL && !string.IsNullOrEmpty(season.FinalMvpPlayerName)
                ? "\n" + UiText.Format(UiTextIds.UI_TOURNAMENT_0007, season.FinalMvpPlayerName).Trim()
                : string.Empty;
            return UiText.Format(UiTextIds.UI_TOURNAMENT_0008, season.SeasonId,
                GetEmblemInfo(season.ChampionEmblemId).Name, squadName, mvpLine);
        }

        public static string RewardDeliveryDisplayName(TournamentRewardDeliveryState state) => state switch
        {
            TournamentRewardDeliveryState.TournamentRewardDeliveryClaimable => UiText.Get(UiTextIds.GAME_TOURNAMENT_0188),
            TournamentRewardDeliveryState.TournamentRewardDeliveryClaimed => UiText.Get(UiTextIds.GAME_TOURNAMENT_0189),
            TournamentRewardDeliveryState.TournamentRewardDeliveryAbandoned => UiText.Get(UiTextIds.GAME_TOURNAMENT_0190),
            _ => UiText.Get(UiTextIds.GAME_TOURNAMENT_0191),
        };

        /// <summary>按淘汰赛总规模与当前轮次（1起）生成标准中文轮次名。</summary>
        public static string KnockoutRoundTitle(uint knockoutTeamCount, uint roundIndex)
        {
            if (knockoutTeamCount < 2 || roundIndex == 0) return UiText.Get(UiTextIds.GAME_TOURNAMENT_0138);
            uint remaining = knockoutTeamCount;
            for (uint r = 1; r < roundIndex && remaining > 2; r++) remaining /= 2u;
            return remaining switch
            {
                2u => UiText.Get(UiTextIds.GAME_TOURNAMENT_0192),
                4u => UiText.Get(UiTextIds.GAME_TOURNAMENT_0193),
                8u => UiText.Get(UiTextIds.GAME_TOURNAMENT_0194),
                16u => UiText.Get(UiTextIds.GAME_TOURNAMENT_0195),
                _ => UiText.Format(UiTextIds.GAME_TOURNAMENT_0196,roundIndex),
            };
        }

        public static string KnockoutMatchTitle(uint knockoutTeamCount, TournamentMatchView match)
        {
            if (match == null) return UiText.Get(UiTextIds.GAME_TOURNAMENT_0138);
            if (match.IsThirdPlace) return UiText.Get(UiTextIds.GAME_TOURNAMENT_0175);
            return KnockoutRoundTitle(knockoutTeamCount, match.RoundIndex);
        }

        /// <summary>将剩余毫秒数格式化为中文倒计时（不依赖本机系统时钟）。</summary>
        public static string FormatCountdown(ulong remainingMs)
        {
            ulong totalSec = remainingMs / 1000UL;
            ulong days = totalSec / 86400UL;
            ulong hours = (totalSec % 86400UL) / 3600UL;
            ulong minutes = (totalSec % 3600UL) / 60UL;
            ulong seconds = totalSec % 60UL;
            if (days > 0) return UiText.Format(UiTextIds.GAME_TOURNAMENT_0197,days,hours);
            if (hours > 0) return UiText.Format(UiTextIds.GAME_TOURNAMENT_0198,hours,minutes);
            return $"{minutes:00}:{seconds:00}";
        }

        public static string FormatRecord(TournamentSquadView squad)
        {
            if (squad == null) return UiText.Get(UiTextIds.GAME_TOURNAMENT_0199);
            return string.Format(CultureInfo.InvariantCulture,
                UiText.Get(UiTextIds.GAME_TOURNAMENT_0200),
                squad.QualifierWins, squad.QualifierDraws, squad.QualifierLosses, squad.QualifierPoints);
        }
    }

    /// <summary>RPC 465 GetTournamentOverview 的不可变只读快照，所有 Proto 对象均为独立副本。</summary>
    public sealed class TournamentOverviewSnapshot
    {
        public TournamentSeasonView Season { get; }
        public TournamentSquadView MySquad { get; }
        public IReadOnlyList<TournamentInviteView> PendingInvites { get; }
        public TournamentMatchView MyActiveMatch { get; }
        public IReadOnlyList<TournamentMatchView> FeaturedMatches { get; }
        public ulong MyCheeredSquadId { get; }
        public string MyCheeredSquadName { get; }
        public IReadOnlyList<TournamentRewardTierView> RewardTiers { get; }
        public IReadOnlyList<TournamentPlayerRewardView> MyRewards { get; }
        public IReadOnlyList<TournamentSeasonView> HallOfFame { get; }
        public ulong ServerTimeMs { get; }
        public float CapturedAtLocalSeconds { get; }

        public bool HasSeason => Season != null && Season.SeasonId != 0;
        public bool IsEnabled => Season != null && Season.Enabled;
        public bool HasSquad => MySquad != null && MySquad.SquadId != 0;
        public bool HasCheered => MyCheeredSquadId != 0;
        public bool HasPendingInvites => PendingInvites.Count > 0;

        public bool HasClaimableReward
        {
            get
            {
                for (int i = 0; i < MyRewards.Count; i++)
                {
                    if (MyRewards[i].DeliveryState == TournamentRewardDeliveryState.TournamentRewardDeliveryClaimable)
                        return true;
                }
                return false;
            }
        }

        public bool IsCaptain(ulong playerId) =>
            playerId != 0 && MySquad != null && MySquad.CaptainPlayerId == playerId;

        /// <summary>基于服务端下发 ServerTimeMs + 单调本地秒表估算当前权威毫秒时间。</summary>
        public ulong EstimateServerNowMs(float nowLocalSeconds)
        {
            if (ServerTimeMs == 0) return 0UL;
            float delta = nowLocalSeconds - CapturedAtLocalSeconds;
            if (delta <= 0f) return ServerTimeMs;
            return ServerTimeMs + (ulong)(delta * 1000.0);
        }

        /// <summary>
        /// 本队此刻可能被拉进一局：还没出局，赛季在海选或淘汰赛；或在报名期、人数够出战（可约热身）。
        /// 开局要求阵容全员的地域探测没过期（热身挂单时就查），界面层据此在后台续探测；
        /// 报名期人数不够的队与结算后不探测（一季 42 天报名期里白耗服务端）。
        /// 被动队员可能整局不开窗，快照停在报名期，所以报名期的快照按估算的服务端时刻判断海选是否已开始；
        /// 草稿队也算：海选开始时人数够的草稿队自动转为已报名。
        /// </summary>
        public bool SquadMayStartMatch(float nowLocalSeconds)
        {
            if (!HasSquad || !HasSeason) return false;
            if (MySquad.State != TournamentSquadState.Draft && MySquad.State != TournamentSquadState.Registered) return false;
            if (Season.Stage == TournamentStage.Qualifier || Season.Stage == TournamentStage.Knockout) return true;
            if (Season.Stage != TournamentStage.Registration) return false;
            return !SquadShortOfMembers
                || (Season.QualifierStartMs != 0UL && EstimateServerNowMs(nowLocalSeconds) >= Season.QualifierStartMs);
        }

        /// <summary>
        /// 报名期本队人数还不够出战。队长把人拉满时，不在操作的队员收不到通知（总览只靠拉取），
        /// 界面层据此隔一阵重拉总览，拉满以后才开始续探测（见 SquadMayStartMatch）。
        /// </summary>
        public bool SquadShortOfMembers =>
            HasSquad && HasSeason && Season.Stage == TournamentStage.Registration
            && (MySquad.State == TournamentSquadState.Draft || MySquad.State == TournamentSquadState.Registered)
            && MySquad.MemberCount < (Season.BattleTeamSize == 0u ? 3u : Season.BattleTeamSize);

        /// <summary>当前阶段剩余毫秒数（以服务端下发的四阶段边界为准）。</summary>
        public ulong CurrentStageRemainingMs(float nowLocalSeconds)
        {
            if (Season == null) return 0UL;
            ulong nowMs = EstimateServerNowMs(nowLocalSeconds);
            ulong targetMs = Season.Stage switch
            {
                TournamentStage.Registration => Season.QualifierStartMs,
                TournamentStage.Qualifier => Season.KnockoutStartMs,
                TournamentStage.Knockout => Season.SettleStartMs,
                TournamentStage.Settled => Season.EndMs,
                _ => 0UL,
            };
            return targetMs > nowMs ? targetMs - nowMs : 0UL;
        }

        /// <summary>V2：计算 BO3 局间换阵剩余毫秒数（以服务端 ServerTimeMs 校准本地单调时间，绝不使用系统壁钟）。</summary>
        public ulong IntermissionRemainingMs(TournamentMatchView match, float nowLocalSeconds)
        {
            if (match == null || match.IntermissionDeadlineMs == 0UL) return 0UL;
            ulong nowMs = EstimateServerNowMs(nowLocalSeconds);
            return match.IntermissionDeadlineMs > nowMs ? match.IntermissionDeadlineMs - nowMs : 0UL;
        }

        /// <summary>总览里带着的某一场：本队的活跃场次或公开对局；没有返回 null。</summary>
        public TournamentMatchView FindMatch(ulong matchId)
        {
            if (matchId == 0UL) return null;
            if (MyActiveMatch != null && MyActiveMatch.MatchId == matchId) return MyActiveMatch;
            for (int i = 0; i < FeaturedMatches.Count; i++)
            {
                if (FeaturedMatches[i].MatchId == matchId) return FeaturedMatches[i];
            }
            return null;
        }

        /// <summary>V2：查找最近一届已诞生总冠军的赛季视图（优先本季，其次历届冠军殿堂首项）。</summary>
        public TournamentSeasonView FindLatestChampionSeason()
        {
            if (Season != null && Season.ChampionSquadId != 0UL) return Season;
            for (int i = 0; i < HallOfFame.Count; i++)
            {
                if (HallOfFame[i] != null && HallOfFame[i].ChampionSquadId != 0UL)
                    return HallOfFame[i];
            }
            return null;
        }

        public TournamentOverviewSnapshot(
            TournamentSeasonView season,
            TournamentSquadView mySquad,
            IReadOnlyList<TournamentInviteView> pendingInvites,
            TournamentMatchView myActiveMatch,
            IReadOnlyList<TournamentMatchView> featuredMatches,
            ulong myCheeredSquadId,
            string myCheeredSquadName,
            IReadOnlyList<TournamentRewardTierView> rewardTiers,
            IReadOnlyList<TournamentPlayerRewardView> myRewards,
            IReadOnlyList<TournamentSeasonView> hallOfFame,
            ulong serverTimeMs,
            float capturedAtLocalSeconds)
        {
            Season = season;
            MySquad = mySquad;
            PendingInvites = FreezeList(pendingInvites);
            MyActiveMatch = myActiveMatch;
            FeaturedMatches = FreezeList(featuredMatches);
            MyCheeredSquadId = myCheeredSquadId;
            MyCheeredSquadName = myCheeredSquadName ?? string.Empty;
            RewardTiers = FreezeList(rewardTiers);
            MyRewards = FreezeList(myRewards);
            HallOfFame = FreezeList(hallOfFame);
            ServerTimeMs = serverTimeMs;
            CapturedAtLocalSeconds = capturedAtLocalSeconds;
        }

        private static IReadOnlyList<T> FreezeList<T>(IReadOnlyList<T> source)
        {
            if (source == null || source.Count == 0) return Array.AsReadOnly(Array.Empty<T>());
            // 一律拷贝:ReadOnlyCollection 只是只读包装,可能包着会变的 List,不能当作已冻结直接复用。
            var copy = new T[source.Count];
            for (int i = 0; i < source.Count; i++) copy[i] = source[i];
            return Array.AsReadOnly(copy);
        }

        public static TournamentOverviewSnapshot FromResponse(GetTournamentOverviewResponse resp, float localSeconds)
        {
            if (resp == null) return null;
            var invites = new List<TournamentInviteView>(resp.PendingInvites.Count);
            foreach (var inv in resp.PendingInvites) if (inv != null) invites.Add(inv.Clone());

            var featured = new List<TournamentMatchView>(resp.FeaturedMatches.Count);
            foreach (var m in resp.FeaturedMatches) if (m != null) featured.Add(m.Clone());

            var tiers = new List<TournamentRewardTierView>(resp.RewardTiers.Count);
            foreach (var t in resp.RewardTiers) if (t != null) tiers.Add(t.Clone());

            var rewards = new List<TournamentPlayerRewardView>(resp.MyRewards.Count);
            foreach (var r in resp.MyRewards) if (r != null) rewards.Add(r.Clone());

            var hof = new List<TournamentSeasonView>(resp.HallOfFame.Count);
            foreach (var s in resp.HallOfFame) if (s != null) hof.Add(s.Clone());

            return new TournamentOverviewSnapshot(
                resp.CurrentSeason?.Clone(),
                resp.MySquad?.Clone(),
                invites,
                resp.MyActiveMatch?.Clone(),
                featured,
                resp.MyCheeredSquadId,
                resp.MyCheeredSquadName,
                tiers,
                rewards,
                hof,
                resp.ServerTimeMs,
                localSeconds);
        }

        public TournamentOverviewSnapshot WithSquad(TournamentSquadView nextSquad, ulong removeInviteSquadId = 0UL)
        {
            IReadOnlyList<TournamentInviteView> invites = PendingInvites;
            if (removeInviteSquadId != 0UL && PendingInvites.Count > 0)
            {
                var filtered = new List<TournamentInviteView>(PendingInvites.Count);
                for (int i = 0; i < PendingInvites.Count; i++)
                {
                    if (PendingInvites[i].SquadId != removeInviteSquadId)
                        filtered.Add(PendingInvites[i]);
                }
                invites = filtered;
            }
            return new TournamentOverviewSnapshot(
                Season?.Clone(),
                nextSquad?.Clone(),
                invites,
                nextSquad == null ? null : MyActiveMatch?.Clone(),
                FeaturedMatches,
                MyCheeredSquadId,
                MyCheeredSquadName,
                RewardTiers,
                MyRewards,
                HallOfFame,
                ServerTimeMs,
                CapturedAtLocalSeconds);
        }

        public TournamentOverviewSnapshot WithActiveMatch(TournamentMatchView nextMatch) =>
            new TournamentOverviewSnapshot(
                Season?.Clone(),
                MySquad?.Clone(),
                PendingInvites,
                nextMatch?.Clone(),
                FeaturedMatches,
                MyCheeredSquadId,
                MyCheeredSquadName,
                RewardTiers,
                MyRewards,
                HallOfFame,
                ServerTimeMs,
                CapturedAtLocalSeconds);

        public TournamentOverviewSnapshot WithCheered(ulong squadId, string squadName) =>
            new TournamentOverviewSnapshot(
                Season?.Clone(),
                MySquad?.Clone(),
                PendingInvites,
                MyActiveMatch?.Clone(),
                FeaturedMatches,
                squadId,
                squadName ?? string.Empty,
                RewardTiers,
                MyRewards,
                HallOfFame,
                ServerTimeMs,
                CapturedAtLocalSeconds);

        public TournamentOverviewSnapshot WithClaimedRewards(IReadOnlyList<TournamentPlayerRewardView> claimed)
        {
            if (claimed == null || claimed.Count == 0) return this;
            var byKey = new Dictionary<(uint season, TournamentRewardTierKind tier), TournamentPlayerRewardView>(claimed.Count);
            for (int i = 0; i < claimed.Count; i++)
            {
                var c = claimed[i];
                if (c != null) byKey[(c.SeasonId, c.TierKind)] = c.Clone();
            }
            var updated = new List<TournamentPlayerRewardView>(MyRewards.Count);
            for (int i = 0; i < MyRewards.Count; i++)
            {
                var r = MyRewards[i];
                if (byKey.TryGetValue((r.SeasonId, r.TierKind), out var replacement))
                {
                    updated.Add(replacement);
                    byKey.Remove((r.SeasonId, r.TierKind));
                }
                else
                {
                    updated.Add(r.Clone());
                }
            }
            foreach (var leftover in byKey.Values) updated.Add(leftover);
            return new TournamentOverviewSnapshot(
                Season?.Clone(),
                MySquad?.Clone(),
                PendingInvites,
                MyActiveMatch?.Clone(),
                FeaturedMatches,
                MyCheeredSquadId,
                MyCheeredSquadName,
                RewardTiers,
                updated,
                HallOfFame,
                ServerTimeMs,
                CapturedAtLocalSeconds);
        }
    }

    /// <summary>V2 RPC 507/508 观战底部喝彩条的权威聚合快照（按 seq 增量合并，不本地臆造人气）。</summary>
    public sealed class TournamentSpectateCheerSnapshot
    {
        public const int MaxRetainedCheers = 32;

        public ulong BattleId { get; }
        public ulong CountA { get; }
        public ulong CountB { get; }
        public ulong CooldownUntilMs { get; }
        public IReadOnlyList<TournamentSpectateCheerItem> RecentCheers { get; }
        public ulong LatestSeq { get; }
        public ulong ServerTimeMs { get; }
        public float CapturedAtLocalSeconds { get; }

        public TournamentSpectateCheerSnapshot(
            ulong battleId,
            ulong countA,
            ulong countB,
            ulong cooldownUntilMs,
            IReadOnlyList<TournamentSpectateCheerItem> recentCheers,
            ulong serverTimeMs,
            float capturedAtLocalSeconds)
        {
            BattleId = battleId;
            CountA = countA;
            CountB = countB;
            CooldownUntilMs = cooldownUntilMs;
            RecentCheers = recentCheers ?? Array.Empty<TournamentSpectateCheerItem>();
            ulong maxSeq = 0UL;
            for (int i = 0; i < RecentCheers.Count; i++)
            {
                if (RecentCheers[i].Seq > maxSeq) maxSeq = RecentCheers[i].Seq;
            }
            LatestSeq = maxSeq;
            ServerTimeMs = serverTimeMs;
            CapturedAtLocalSeconds = capturedAtLocalSeconds;
        }

        public ulong EstimateServerNowMs(float nowLocalSeconds)
        {
            if (ServerTimeMs == 0UL) return 0UL;
            float delta = nowLocalSeconds - CapturedAtLocalSeconds;
            if (delta <= 0f) return ServerTimeMs;
            return ServerTimeMs + (ulong)(delta * 1000.0);
        }

        public ulong CooldownRemainingMs(float nowLocalSeconds)
        {
            if (CooldownUntilMs == 0UL) return 0UL;
            ulong nowMs = EstimateServerNowMs(nowLocalSeconds);
            return CooldownUntilMs > nowMs ? CooldownUntilMs - nowMs : 0UL;
        }

        public static TournamentSpectateCheerSnapshot Merge(
            TournamentSpectateCheerSnapshot previous,
            ulong battleId,
            ulong countA,
            ulong countB,
            ulong cooldownUntilMs,
            IList<TournamentSpectateCheerItem> incoming,
            ulong serverTimeMs,
            float localSeconds)
        {
            var merged = new List<TournamentSpectateCheerItem>();
            var seen = new HashSet<ulong>();
            if (previous != null && previous.BattleId == battleId)
            {
                // 人气只增不减：服务端每个副本各缓存约 1 秒，下一次轮询落到另一个副本时答回来的可能略旧
                countA = Math.Max(countA, previous.CountA);
                countB = Math.Max(countB, previous.CountB);
                for (int i = 0; i < previous.RecentCheers.Count; i++)
                {
                    var item = previous.RecentCheers[i];
                    if (item != null && seen.Add(item.Seq)) merged.Add(item);
                }
            }
            if (incoming != null)
            {
                for (int i = 0; i < incoming.Count; i++)
                {
                    var item = incoming[i];
                    if (item != null && seen.Add(item.Seq)) merged.Add(item.Clone());
                }
            }
            merged.Sort((a, b) => a.Seq.CompareTo(b.Seq));
            if (merged.Count > MaxRetainedCheers)
                merged.RemoveRange(0, merged.Count - MaxRetainedCheers);
            ulong effCooldown = cooldownUntilMs;
            if (effCooldown == 0UL && previous != null && previous.BattleId == battleId && previous.CooldownUntilMs > serverTimeMs)
                effCooldown = previous.CooldownUntilMs;
            return new TournamentSpectateCheerSnapshot(
                battleId, countA, countB, effCooldown, merged, serverTimeMs, localSeconds);
        }
    }

    /// <summary>
    /// 观战喝彩飘字的读取位置：进场后的第一份快照只记到哪一条，历史喝彩不一次全弹出来；之后每份快照只给出更新的几条。
    /// 「对齐过没有」单独记一个标志，不能用序号 0 代表：空房间的第一份快照序号就是 0，
    /// 那样写会把第一声喝彩当成历史吞掉，冷清的场次永远看不到飘字。
    /// </summary>
    public sealed class TournamentCheerFloatCursor
    {
        private bool _aligned;
        private ulong _seq;

        /// <summary>换了一场或离开观战时调用。</summary>
        public void Reset()
        {
            _aligned = false;
            _seq = 0UL;
        }

        public List<TournamentSpectateCheerItem> TakeNew(TournamentSpectateCheerSnapshot snapshot)
        {
            var fresh = new List<TournamentSpectateCheerItem>();
            if (snapshot == null) return fresh;
            if (_aligned)
            {
                for (int i = 0; i < snapshot.RecentCheers.Count; i++)
                {
                    if (snapshot.RecentCheers[i].Seq > _seq) fresh.Add(snapshot.RecentCheers[i]);
                }
            }
            _aligned = true;
            _seq = Math.Max(_seq, snapshot.LatestSeq);
            return fresh;
        }
    }

    /// <summary>RPC 472 ListTournamentStandings 的不可变只读快照（海选积分榜 + 淘汰赛对阵树）。</summary>
    public sealed class TournamentStandingsSnapshot
    {
        public TournamentSeasonView Season { get; }
        public IReadOnlyList<TournamentSquadView> Standings { get; }
        public TournamentSquadView MySquad { get; }
        public uint TotalSquads { get; }
        public IReadOnlyList<TournamentMatchView> KnockoutBracket { get; }
        public ulong ServerTimeMs { get; }
        public uint Page { get; }
        public uint PageSize { get; }

        public TournamentStandingsSnapshot(
            TournamentSeasonView season,
            IReadOnlyList<TournamentSquadView> standings,
            TournamentSquadView mySquad,
            uint totalSquads,
            IReadOnlyList<TournamentMatchView> knockoutBracket,
            ulong serverTimeMs,
            uint page,
            uint pageSize)
        {
            Season = season;
            Standings = standings;
            MySquad = mySquad;
            TotalSquads = totalSquads;
            KnockoutBracket = knockoutBracket;
            ServerTimeMs = serverTimeMs;
            Page = page;
            PageSize = pageSize;
        }

        public static TournamentStandingsSnapshot FromResponse(ListTournamentStandingsResponse resp, uint page, uint pageSize)
        {
            if (resp == null) return null;
            var standings = new List<TournamentSquadView>(resp.Standings.Count);
            foreach (var sq in resp.Standings) if (sq != null) standings.Add(sq.Clone());

            var bracket = new List<TournamentMatchView>(resp.KnockoutBracket.Count);
            foreach (var m in resp.KnockoutBracket) if (m != null) bracket.Add(m.Clone());

            return new TournamentStandingsSnapshot(
                resp.Season?.Clone(),
                standings,
                resp.MySquad?.Clone(),
                resp.TotalSquads,
                bracket,
                resp.ServerTimeMs,
                page == 0 ? 1u : page,
                pageSize == 0 ? 20u : pageSize);
        }

        /// <summary>是不是这一季的榜单。换赛季的请求没回来或失败时，手上还是上一份，画之前要认清是哪一季的。</summary>
        public bool IsOfSeason(uint seasonId) => (Season?.SeasonId ?? 0u) == seasonId;

        /// <summary>对阵树里的某一场；没有返回 null。</summary>
        public TournamentMatchView FindMatch(ulong matchId)
        {
            for (int i = 0; i < KnockoutBracket.Count; i++)
            {
                if (KnockoutBracket[i].MatchId == matchId) return KnockoutBracket[i];
            }
            return null;
        }

        /// <summary>按淘汰赛轮次（1起）分列，方便 UI 动态渲染 2 / 4 / 8 / 16 强列数。</summary>
        public IReadOnlyList<IReadOnlyList<TournamentMatchView>> GroupKnockoutByRound()
        {
            if (KnockoutBracket.Count == 0) return Array.Empty<IReadOnlyList<TournamentMatchView>>();
            var byRound = new SortedDictionary<uint, List<TournamentMatchView>>();
            for (int i = 0; i < KnockoutBracket.Count; i++)
            {
                var m = KnockoutBracket[i];
                if (!byRound.TryGetValue(m.RoundIndex, out var list))
                {
                    list = new List<TournamentMatchView>();
                    byRound[m.RoundIndex] = list;
                }
                list.Add(m);
            }
            var columns = new List<IReadOnlyList<TournamentMatchView>>(byRound.Count);
            foreach (var kv in byRound)
            {
                kv.Value.Sort((a, b) => a.SlotIndex.CompareTo(b.SlotIndex));
                columns.Add(kv.Value);
            }
            return columns;
        }

        public TournamentStandingsSnapshot WithCheerCount(ulong squadId, uint cheerCount)
        {
            var nextList = new List<TournamentSquadView>(Standings.Count);
            for (int i = 0; i < Standings.Count; i++)
            {
                var sq = Standings[i].Clone();
                if (sq.SquadId == squadId) sq.CheerCount = cheerCount;
                nextList.Add(sq);
            }
            var nextMine = MySquad?.Clone();
            if (nextMine != null && nextMine.SquadId == squadId) nextMine.CheerCount = cheerCount;
            return new TournamentStandingsSnapshot(
                Season?.Clone(),
                nextList,
                nextMine,
                TotalSquads,
                KnockoutBracket,
                ServerTimeMs,
                Page,
                PageSize);
        }

        /// <summary>V3：服务端确认免费竞猜后同步更新对阵树节点选中态与双方预测票数。</summary>
        public TournamentStandingsSnapshot WithMatchPrediction(
            ulong matchId, ulong predictedSquadId, uint predictCountA, uint predictCountB)
        {
            if (matchId == 0UL || KnockoutBracket.Count == 0) return this;
            var nextBracket = new List<TournamentMatchView>(KnockoutBracket.Count);
            for (int i = 0; i < KnockoutBracket.Count; i++)
            {
                var m = KnockoutBracket[i].Clone();
                if (m.MatchId == matchId)
                {
                    m.MyPredictedSquadId = predictedSquadId;
                    m.PredictCountA = predictCountA;
                    m.PredictCountB = predictCountB;
                }
                nextBracket.Add(m);
            }
            return new TournamentStandingsSnapshot(
                Season?.Clone(),
                Standings,
                MySquad?.Clone(),
                TotalSquads,
                nextBracket,
                ServerTimeMs,
                Page,
                PageSize);
        }

        /// <summary>V4 模块 H：服务端确认 BO3 灵脉禁选后同步更新对阵树中的对应对局快照（禁选应答不带竞猜，沿用这一场现有的）。</summary>
        public TournamentStandingsSnapshot WithUpdatedMatch(TournamentMatchView updated)
        {
            if (updated == null || updated.MatchId == 0UL || KnockoutBracket.Count == 0) return this;
            var nextBracket = new List<TournamentMatchView>(KnockoutBracket.Count);
            for (int i = 0; i < KnockoutBracket.Count; i++)
            {
                var cur = KnockoutBracket[i];
                if (cur.MatchId != updated.MatchId)
                {
                    nextBracket.Add(cur.Clone());
                    continue;
                }
                var next = updated.Clone();
                next.MyPredictedSquadId = cur.MyPredictedSquadId;
                next.PredictCountA = cur.PredictCountA;
                next.PredictCountB = cur.PredictCountB;
                nextBracket.Add(next);
            }
            return new TournamentStandingsSnapshot(
                Season?.Clone(),
                Standings,
                MySquad?.Clone(),
                TotalSquads,
                nextBracket,
                ServerTimeMs,
                Page,
                PageSize);
        }
    }

    /// <summary>V4 模块 I GetTournamentHighlights 的不可变只读快照（《本季名局录》Top 10）。</summary>
    public sealed class TournamentHighlightsSnapshot
    {
        public uint SeasonId { get; }
        public IReadOnlyList<TournamentHighlightEntry> Highlights { get; }
        public ulong ServerTimeMs { get; }

        public TournamentHighlightsSnapshot(
            uint seasonId,
            IReadOnlyList<TournamentHighlightEntry> highlights,
            ulong serverTimeMs)
        {
            SeasonId = seasonId;
            Highlights = highlights ?? Array.Empty<TournamentHighlightEntry>();
            ServerTimeMs = serverTimeMs;
        }

        public static TournamentHighlightsSnapshot FromResponse(GetTournamentHighlightsResponse resp)
        {
            if (resp == null) return null;
            var list = new List<TournamentHighlightEntry>(resp.Highlights.Count);
            for (int i = 0; i < resp.Highlights.Count; i++)
            {
                if (resp.Highlights[i] != null) list.Add(resp.Highlights[i].Clone());
            }
            return new TournamentHighlightsSnapshot(resp.SeasonId, list, resp.ServerTimeMs);
        }
    }

    /// <summary>V3 模块 E GetTournamentPredictionBoard 的不可变只读快照（《神机问道榜》）。</summary>
    public sealed class TournamentPredictionBoardSnapshot
    {
        public uint SeasonId { get; }
        public uint MinHitsForReward { get; }
        public uint MyHitCount { get; }
        public uint MyTotalPoints { get; }
        public uint MyRank { get; }
        public IReadOnlyList<TournamentPredictionEntryView> MyPredictions { get; }
        public IReadOnlyList<TournamentPredictionRankEntry> TopPredictors { get; }
        public ulong ServerTimeMs { get; }

        public TournamentPredictionBoardSnapshot(
            uint seasonId,
            uint minHitsForReward,
            uint myHitCount,
            uint myTotalPoints,
            uint myRank,
            IReadOnlyList<TournamentPredictionEntryView> myPredictions,
            IReadOnlyList<TournamentPredictionRankEntry> topPredictors,
            ulong serverTimeMs)
        {
            SeasonId = seasonId;
            MinHitsForReward = minHitsForReward;
            MyHitCount = myHitCount;
            MyTotalPoints = myTotalPoints;
            MyRank = myRank;
            MyPredictions = myPredictions ?? Array.Empty<TournamentPredictionEntryView>();
            TopPredictors = topPredictors ?? Array.Empty<TournamentPredictionRankEntry>();
            ServerTimeMs = serverTimeMs;
        }

        public static TournamentPredictionBoardSnapshot FromResponse(GetTournamentPredictionBoardResponse resp)
        {
            if (resp == null) return null;
            var mine = new List<TournamentPredictionEntryView>(resp.MyPredictions.Count);
            for (int i = 0; i < resp.MyPredictions.Count; i++)
                if (resp.MyPredictions[i] != null) mine.Add(resp.MyPredictions[i].Clone());
            var top = new List<TournamentPredictionRankEntry>(resp.TopPredictors.Count);
            for (int i = 0; i < resp.TopPredictors.Count; i++)
                if (resp.TopPredictors[i] != null) top.Add(resp.TopPredictors[i].Clone());
            return new TournamentPredictionBoardSnapshot(
                resp.SeasonId,
                resp.MinHitsForReward,
                resp.MyHitCount,
                resp.MyTotalPoints,
                resp.MyRank,
                mine,
                top,
                resp.ServerTimeMs);
        }
    }
}
