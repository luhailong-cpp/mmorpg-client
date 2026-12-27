using System;
using System.Collections.Generic;
using System.Globalization;
using MmorpgClient.Net.Generated;
using MmorpgClient.Table;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Season
{
    /// <summary>赛季技能、赛季印、五行阵法、五行幻境与配装收藏夹客户端消息号（proto/scene/player_season.proto）。</summary>
    public readonly struct SeasonMessageIds
    {
        public uint GetState { get; }
        public uint EquipSeal { get; }
        public uint CatchupSeal { get; }
        public uint EquipWuxingFormation { get; }
        public uint GetWuxingTowerState { get; }
        public uint StartWuxingTowerRun { get; }
        public uint PickWuxingTowerSigil { get; }
        public uint AbandonWuxingTowerRun { get; }
        public uint SaveBattleBuildBookmark { get; }
        public uint DeleteBattleBuildBookmark { get; }
        public uint SetRetroHonorTarget { get; }
        public uint ChooseWuxingRealmBranch { get; }
        public uint ResolveWuxingRealmEvent { get; }
        public uint ExpandSavedBuildSlots { get; }
        public uint ConfigureWuxingAffinity { get; }

        public bool IsSupported => GetState != 0 && EquipSeal != 0 && CatchupSeal != 0;

        public SeasonMessageIds(
            uint getState,
            uint equipSeal,
            uint catchupSeal,
            uint equipWuxingFormation = 0u,
            uint getWuxingTowerState = 0u,
            uint startWuxingTowerRun = 0u,
            uint pickWuxingTowerSigil = 0u,
            uint abandonWuxingTowerRun = 0u,
            uint saveBattleBuildBookmark = 0u,
            uint deleteBattleBuildBookmark = 0u,
            uint setRetroHonorTarget = 0u,
            uint chooseWuxingRealmBranch = 0u,
            uint resolveWuxingRealmEvent = 0u,
            uint expandSavedBuildSlots = 0u,
            uint configureWuxingAffinity = 0u)
        {
            GetState = getState;
            EquipSeal = equipSeal;
            CatchupSeal = catchupSeal;
            EquipWuxingFormation = equipWuxingFormation;
            GetWuxingTowerState = getWuxingTowerState;
            StartWuxingTowerRun = startWuxingTowerRun;
            PickWuxingTowerSigil = pickWuxingTowerSigil;
            AbandonWuxingTowerRun = abandonWuxingTowerRun;
            SaveBattleBuildBookmark = saveBattleBuildBookmark;
            DeleteBattleBuildBookmark = deleteBattleBuildBookmark;
            SetRetroHonorTarget = setRetroHonorTarget;
            ChooseWuxingRealmBranch = chooseWuxingRealmBranch;
            ResolveWuxingRealmEvent = resolveWuxingRealmEvent;
            ExpandSavedBuildSlots = expandSavedBuildSlots;
            ConfigureWuxingAffinity = configureWuxingAffinity;
        }

        public static SeasonMessageIds Generated => new SeasonMessageIds(
            SceneSeasonClientPlayerRpc.GetSeasonStateMessageId,
            SceneSeasonClientPlayerRpc.EquipSeasonSealMessageId,
            SceneSeasonClientPlayerRpc.CatchupSeasonSealMessageId,
            SceneSeasonClientPlayerRpc.EquipWuxingFormationMessageId,
            SceneSeasonClientPlayerRpc.GetWuxingTowerStateMessageId,
            SceneSeasonClientPlayerRpc.StartWuxingTowerRunMessageId,
            SceneSeasonClientPlayerRpc.PickWuxingTowerSigilMessageId,
            SceneSeasonClientPlayerRpc.AbandonWuxingTowerRunMessageId,
            SceneSeasonClientPlayerRpc.SaveBattleBuildBookmarkMessageId,
            SceneSeasonClientPlayerRpc.DeleteBattleBuildBookmarkMessageId,
            SceneSeasonClientPlayerRpc.SetRetroHonorTargetMessageId,
            SceneSeasonClientPlayerRpc.ChooseWuxingRealmBranchMessageId,
            SceneSeasonClientPlayerRpc.ResolveWuxingRealmEventMessageId,
            SceneSeasonClientPlayerRpc.ExpandSavedBuildSlotsMessageId,
            SceneSeasonClientPlayerRpc.ConfigureWuxingAffinityMessageId);
    }

    /// <summary>赛季印进度追赶成功回执（不可变值对象，跨模块事件传递安全）。</summary>
    public readonly struct SeasonSealCatchupEvent
    {
        public uint SeasonId { get; }
        public uint AddedPoints { get; }
        public ulong SpentCurrency { get; }
        public bool Replayed { get; }

        public SeasonSealCatchupEvent(uint seasonId, uint addedPoints, ulong spentCurrency, bool replayed)
        {
            SeasonId = seasonId;
            AddedPoints = addedPoints;
            SpentCurrency = spentCurrency;
            Replayed = replayed;
        }
    }

    /// <summary>赛季印进度追赶报价（纯 C# 只读值对象，金额严格来自服务端快照）。</summary>
    public readonly struct SeasonCatchupQuote
    {
        public uint SeasonId { get; }
        public uint PointsToBuy { get; }
        public uint RequestPoints { get; }
        public uint CurrencyType { get; }
        public ulong TotalPrice { get; }
        public uint ProgressBefore { get; }
        public uint ProgressAfter { get; }
        public uint MaxPoints { get; }
        public bool IsFullFill { get; }

        public SeasonCatchupQuote(
            uint seasonId,
            uint pointsToBuy,
            uint requestPoints,
            uint currencyType,
            ulong totalPrice,
            uint progressBefore,
            uint progressAfter,
            uint maxPoints,
            bool isFullFill)
        {
            SeasonId = seasonId;
            PointsToBuy = pointsToBuy;
            RequestPoints = requestPoints;
            CurrencyType = currencyType;
            TotalPrice = totalPrice;
            ProgressBefore = progressBefore;
            ProgressAfter = progressAfter;
            MaxPoints = maxPoints;
            IsFullFill = isFullFill;
        }
    }

    /// <summary>
    /// 赛季技能与赛季印纯 C# 文案与只读推导（零 UnityEngine 依赖，WebGL2/IL2CPP 安全）。
    /// 所有赛季开启态、印记进度、追赶定价与是否已装备严格以服务端 <see cref="global::SeasonStateSnapshot"/> 为唯一真相。
    /// </summary>
    public static class SeasonModels
    {
        /// <summary>将服务端 season_error 与通用错误码转换为中文提示。</summary>
        public static string DescribeTip(uint tipId) => tipId switch
        {
            (uint)season_error.KSeasonNotOpen => UiText.Get(UiTextIds.GAME_SEASON_0044),
            (uint)season_error.KSeasonMismatch => UiText.Get(UiTextIds.GAME_SEASON_0045),
            (uint)season_error.KSeasonSealInvalid => UiText.Get(UiTextIds.GAME_SEASON_0046),
            (uint)season_error.KSeasonSealAlreadyEquipped => UiText.Get(UiTextIds.GAME_SEASON_0047),
            (uint)season_error.KSeasonSealAlreadyMax => UiText.Get(UiTextIds.GAME_SEASON_0048),
            (uint)season_error.KSeasonCatchupDisabled => UiText.Get(UiTextIds.GAME_SEASON_0049),
            (uint)season_error.KSeasonCatchupPriceChanged => UiText.Get(UiTextIds.GAME_SEASON_0050),
            (uint)season_error.KSeasonCatchupCurrencyNotEnough => UiText.Get(UiTextIds.GAME_SEASON_0051),
            (uint)season_error.KSeasonFrozen => UiText.Get(UiTextIds.GAME_SEASON_0052),
            (uint)season_error.KSeasonInBattle => UiText.Get(UiTextIds.GAME_SEASON_0053),
            (uint)season_error.KSeasonSkillNoUpgrade => UiText.Get(UiTextIds.GAME_SEASON_0054),
            (uint)season_error.KSeasonUnavailable => UiText.Get(UiTextIds.GAME_SEASON_0055),
            (uint)season_error.KSeasonHonorAlreadyUnlocked => UiText.Get(UiTextIds.GAME_SEASON_0056),
            (uint)season_error.KSeasonHonorTargetInvalid => UiText.Get(UiTextIds.GAME_SEASON_0057),
            (uint)season_error.KSeasonBuildBookmarkPriceChanged => UiText.GetTip(tipId),
            (uint)attribute_error.KAttributeGoldNotEnough => UiText.Get(UiTextIds.GAME_ATTRIBUTE_0022),
            (uint)common_error.KRateLimitExceeded => UiText.Get(UiTextIds.GAME_AFKPASS_0028),
            (uint)common_error.KServiceUnavailable => UiText.Get(UiTextIds.GAME_AFKPASS_0029),
            (uint)common_error.KInvalidParameter => UiText.Get(UiTextIds.GAME_APPEARANCE_0111),
            _ => UiText.Format(UiTextIds.GAME_SEASON_0058,tipId),
        };

        /// <summary>万分比转展示百分比（600 -> "6%"，450 -> "4.5%"）。</summary>
        public static string FormatBpsPercent(uint bps)
        {
            if (bps % 100u == 0u) return (bps / 100u).ToString(CultureInfo.InvariantCulture) + "%";
            return (bps / 100.0).ToString("0.##", CultureInfo.InvariantCulture) + "%";
        }

        public static string CurrencyName(uint currencyType) => MmorpgClient.Game.Common.CurrencyLabels.Name(currencyType);

        public static global::SeasonSealOption FindEquippedSeal(global::SeasonStateSnapshot state)
        {
            if (state?.Seals == null || state.EquippedSealId == 0) return null;
            for (int i = 0; i < state.Seals.Count; i++)
            {
                var seal = state.Seals[i];
                if (seal != null && seal.SealId == state.EquippedSealId) return seal;
            }
            return null;
        }

        public static uint RemainingCatchupPoints(global::SeasonStateSnapshot state)
        {
            if (state == null || state.ProgressPoints >= state.MaxPoints) return 0u;
            return state.MaxPoints - state.ProgressPoints;
        }

        /// <summary>万分比转一位小数百分比（150 -> "1.5%"，300 -> "3.0%"，对齐效果图展示口径）。</summary>
        public static string FormatBpsOneDecimal(uint bps)
            => (bps / 100.0).ToString("0.0", CultureInfo.InvariantCulture) + "%";

        /// <summary>按服务端墙钟格式化赛季剩余时间；endsAtMs == 0 表示首测常开。</summary>
        public static string FormatSeasonTimeLabel(ulong endsAtMs, ulong serverNowMs)
        {
            if (endsAtMs == 0UL) return UiText.Get(UiTextIds.GAME_SEASON_0059);
            if (endsAtMs <= serverNowMs) return UiText.Get(UiTextIds.GAME_SEASON_0060);
            ulong remainingSec = (endsAtMs - serverNowMs) / 1000UL;
            ulong days = remainingSec / 86400UL;
            ulong hours = (remainingSec % 86400UL) / 3600UL;
            ulong minutes = (remainingSec % 3600UL) / 60UL;
            if (days > 0UL) return hours > 0UL ? UiText.Format(UiTextIds.GAME_SEASON_0061,days,hours) : UiText.Format(UiTextIds.GAME_SEASON_0062,days);
            if (hours > 0UL) return UiText.Format(UiTextIds.GAME_SEASON_0063,hours);
            return UiText.Format(UiTextIds.GAME_SEASON_0064,Math.Max(1UL, minutes));
        }

        public static string DescribeProgressBreakdown(global::SeasonStateSnapshot state)
            => state == null ? string.Empty : UiText.Format(UiTextIds.GAME_SEASON_0065,state.BattlePoints,state.CatchupPoints);

        public static string DescribeSourceRuleLine(global::SeasonStateSnapshot state)
            => state == null
                ? string.Empty
                : UiText.Format(UiTextIds.GAME_SEASON_0066,state.PvpWinPoints,state.PvpOtherPoints,state.PveWinPoints);

        /// <summary>将表内 icon_key 规范化为 Unity Resources 相对路径，阻断越界路径。</summary>
        public static string NormalizeIconResource(string iconKey, string fallbackPrefix, uint id)
        {
            if (!string.IsNullOrWhiteSpace(iconKey))
            {
                string key = iconKey.Trim().Replace('\\', '/');
                if (!key.Contains("..") && !key.Contains(":"))
                {
                    const string prefix = "Assets/Resources/";
                    if (key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        key = key.Substring(prefix.Length);
                    int slash = key.LastIndexOf('/');
                    int dot = key.LastIndexOf('.');
                    if (dot > slash) key = key.Substring(0, dot);
                    if (key.Length > 0) return key;
                }
            }
            return id == 0u || string.IsNullOrEmpty(fallbackPrefix) ? string.Empty : fallbackPrefix + id;
        }

        /// <summary>
        /// 按服务端快照构造追赶确认报价；requestedPoints == 0 表示一键补满，> 0 表示精确补点。
        /// 严禁在本地估算或覆盖服务端单价与剩余总价。
        /// </summary>
        public static bool TryBuildCatchupQuote(
            global::SeasonStateSnapshot state,
            uint requestedPoints,
            out SeasonCatchupQuote quote)
        {
            quote = default;
            if (state == null || !state.Available || state.SeasonId == 0u || !state.CanCatchup)
                return false;
            uint remaining = RemainingCatchupPoints(state);
            if (remaining == 0u || state.CatchupPricePerPoint == 0UL)
                return false;

            bool fullFill = requestedPoints == 0u || requestedPoints >= remaining;
            uint points = fullFill ? remaining : requestedPoints;
            ulong totalPrice = fullFill && state.CatchupRemainingTotalPrice != 0UL
                ? state.CatchupRemainingTotalPrice
                : state.CatchupPricePerPoint * points;
            if (totalPrice == 0UL) return false;

            quote = new SeasonCatchupQuote(
                state.SeasonId,
                points,
                fullFill ? 0u : points,
                state.CatchupCurrencyType,
                totalPrice,
                state.ProgressPoints,
                state.ProgressPoints + points,
                state.MaxPoints,
                fullFill);
            return true;
        }

        /// <summary>按当前快照动态判别技能是否属于本季免费赛季技能（只存 id、现查表，不缓存行引用）。</summary>
        public static bool IsSeasonalSkill(uint skillTableId)
        {
            if (skillTableId == 0u) return false;
            var row = SkillTableManager.Instance?.FindById(skillTableId);
            return row != null && row.SeasonId > 0u;
        }

        /// <summary>按服务端无限期号快照格式化赛季横幅标题（单季常开 / 无限循环期号轮次）。</summary>
        public static string FormatSeasonTermBanner(global::SeasonStateSnapshot state)
        {
            if (state == null || string.IsNullOrWhiteSpace(state.SeasonName)) return UiText.Get(UiTextIds.GAME_SEASON_0067);
            if (state.CyclePoolSize > 0u && state.SeasonTerm > 0u)
                return UiText.Format(UiTextIds.GAME_SEASON_0068,Math.Max(1u, state.CycleIndex),state.SeasonTerm,state.SeasonName);
            if (state.SeasonTerm > 1u)
                return UiText.Format(UiTextIds.GAME_SEASON_0069,state.SeasonTerm,state.SeasonName);
            return UiText.Format(UiTextIds.GAME_SEASON_0070,state.SeasonName);
        }

        /// <summary>格式化战斗内赛季印触发飘字/战报短句（现查 SeasonSealTable，缺表优雅降级）。</summary>
        public static string FormatSeasonSealTriggerText(uint seasonSealId, uint effectId, long value,
            Func<uint, string> sealNameLookup = null)
        {
            string sealName = sealNameLookup != null
                ? sealNameLookup(seasonSealId)
                : SeasonSealTableManager.Instance?.FindById(seasonSealId)?.Name;
            if (string.IsNullOrWhiteSpace(sealName)) sealName = UiText.Get(UiTextIds.GAME_CORELOOP_0251);
            return effectId switch
            {
                1u or 2u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0071,sealName,value) : UiText.Format(UiTextIds.GAME_SEASON_0072,sealName),
                4u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0073,sealName,value) : UiText.Format(UiTextIds.GAME_SEASON_0074,sealName),
                5u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0075,sealName,value) : UiText.Format(UiTextIds.GAME_SEASON_0076,sealName),
                6u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0077,sealName,value) : UiText.Format(UiTextIds.GAME_SEASON_0078,sealName),
                7u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0079,sealName,value) : UiText.Format(UiTextIds.GAME_SEASON_0080,sealName),
                101u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0081,sealName,value) : UiText.Format(UiTextIds.GAME_SEASON_0082,sealName),
                102u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0083,sealName,value) : UiText.Format(UiTextIds.GAME_SEASON_0084,sealName),
                103u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0085,sealName,value) : UiText.Format(UiTextIds.GAME_SEASON_0086,sealName),
                104u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0087,sealName,value) : UiText.Format(UiTextIds.GAME_SEASON_0088,sealName),
                105u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0089,sealName,value) : UiText.Format(UiTextIds.GAME_SEASON_0090,sealName),
                106u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0091,sealName,value) : UiText.Format(UiTextIds.GAME_SEASON_0092,sealName),
                107u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0093,sealName,value) : UiText.Format(UiTextIds.GAME_SEASON_0094,sealName),
                108u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0095,sealName,value) : UiText.Format(UiTextIds.GAME_SEASON_0096,sealName),
                _ => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0097,sealName,value) : UiText.Format(UiTextIds.GAME_SEASON_0098,sealName),
            };
        }

        /// <summary>优先读取服务端表驱动共鸣说明，零客户端硬编码；仅当热更未下发且为 S1 时兼容兜底。</summary>
        public static string DescribeSealResonance(global::SeasonSealOption seal, uint seasonId)
        {
            if (seal == null) return string.Empty;
            if (seal.ResonanceKind == 0u && seal.ResonanceSkillId != 0u) return string.Empty;
            if (!string.IsNullOrWhiteSpace(seal.ResonanceDesc)) return seal.ResonanceDesc;
            return DescribeSealResonance(seasonId, seal.SealId);
        }

        /// <summary>返回 S1 兜底「技印共鸣」一句说明（非 S1 或新季请优先使用表驱动重载）。</summary>
        public static string DescribeSealResonance(uint seasonId, uint sealId)
        {
            if (seasonId != 1u) return string.Empty;
            return sealId switch
            {
                101u => UiText.Get(UiTextIds.GAME_SEASON_0099),
                102u => UiText.Get(UiTextIds.GAME_SEASON_0100),
                103u => UiText.Get(UiTextIds.GAME_SEASON_0101),
                104u => UiText.Get(UiTextIds.GAME_SEASON_0102),
                _ => string.Empty,
            };
        }

        /// <summary>将战后结算包中的单槽赛季印实战统计格式化为一句功劳摘要（零触发返回空串）。</summary>
        public static string FormatSettlementContributionLine(
            uint sealId,
            ulong contributionValue,
            uint triggerCount,
            uint resonanceCount,
            Func<uint, string> sealNameLookup = null)
        {
            if (sealId == 0u || (contributionValue == 0UL && triggerCount == 0u && resonanceCount == 0u))
                return string.Empty;
            string sealName = sealNameLookup != null
                ? sealNameLookup(sealId)
                : SeasonSealTableManager.Instance?.FindById(sealId)?.Name;
            if (string.IsNullOrWhiteSpace(sealName)) sealName = UiText.Get(UiTextIds.GAME_CORELOOP_0251);
            uint effectId = SeasonSealTableManager.Instance?.FindById(sealId)?.EffectId ?? 0u;
            string metric = (effectId, sealId) switch
            {
                (1u or 2u, _) or (_, 101u or 102u) => contributionValue > 0UL
                    ? UiText.Format(UiTextIds.GAME_SEASON_0103,contributionValue.ToString("N0", CultureInfo.InvariantCulture))
                    : UiText.Format(UiTextIds.GAME_SEASON_0104,triggerCount),
                (4u, _) => contributionValue > 0UL
                    ? UiText.Format(UiTextIds.GAME_SEASON_0105,contributionValue.ToString("N0", CultureInfo.InvariantCulture))
                    : UiText.Format(UiTextIds.GAME_SEASON_0106,triggerCount),
                (5u, _) => contributionValue > 0UL
                    ? UiText.Format(UiTextIds.GAME_SEASON_0107,contributionValue.ToString("N0", CultureInfo.InvariantCulture))
                    : UiText.Format(UiTextIds.GAME_SEASON_0108,triggerCount),
                (6u, _) or (_, 103u) => contributionValue > 0UL
                    ? UiText.Format(UiTextIds.GAME_SEASON_0109,contributionValue.ToString("N0", CultureInfo.InvariantCulture))
                    : UiText.Format(UiTextIds.GAME_SEASON_0110,triggerCount),
                (7u, _) or (_, 104u) => contributionValue > 0UL
                    ? UiText.Format(UiTextIds.GAME_SEASON_0111,contributionValue.ToString("N0", CultureInfo.InvariantCulture))
                    : UiText.Format(UiTextIds.GAME_SEASON_0112,triggerCount),
                _ => contributionValue > 0UL
                    ? UiText.Format(UiTextIds.GAME_SEASON_0113,contributionValue.ToString("N0", CultureInfo.InvariantCulture))
                    : UiText.Format(UiTextIds.GAME_SEASON_0114,triggerCount),
            };
            return resonanceCount > 0u
                ? UiText.Format(UiTextIds.GAME_SEASON_0115,sealName,metric,resonanceCount)
                : UiText.Format(UiTextIds.GAME_SEASON_0116,sealName,metric);
        }

        /// <summary>格式化战斗内永久法宝触发飘字/战报短句。</summary>
        public static string FormatArtifactTriggerText(uint artifactEffectId, long value)
            => artifactEffectId switch
            {
                1u or 2u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0117,value) : UiText.Get(UiTextIds.GAME_SEASON_0118),
                6u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0119,value) : UiText.Get(UiTextIds.GAME_SEASON_0120),
                7u => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0121,value) : UiText.Get(UiTextIds.GAME_SEASON_0122),
                _ => value > 0 ? UiText.Format(UiTextIds.GAME_SEASON_0123,value) : UiText.Get(UiTextIds.GAME_SEASON_0124),
            };

        /// <summary>按权威周词缀编号返回名称（0 = 无）。服务端只发编号，战斗 HUD、赛季面板、排位大厅共用这一份。</summary>
        public static string DescribeWeeklyAffixShort(uint affixId) => affixId switch
        {
            1u => UiText.Get(UiTextIds.GAME_SEASON_0125),
            2u => UiText.Get(UiTextIds.GAME_SEASON_0126),
            3u => UiText.Get(UiTextIds.GAME_SEASON_0127),
            4u => UiText.Get(UiTextIds.GAME_SEASON_0128),
            _ => string.Empty,
        };

        /// <summary>按权威周词缀编号返回全员对称效果简述（战斗 HUD 与赛季面板共用）。</summary>
        public static string DescribeWeeklyAffixDetail(uint affixId) => affixId switch
        {
            1u => UiText.Get(UiTextIds.GAME_SEASON_0129),
            2u => UiText.Get(UiTextIds.GAME_SEASON_0130),
            3u => UiText.Get(UiTextIds.GAME_SEASON_0131),
            4u => UiText.Get(UiTextIds.GAME_SEASON_0132),
            _ => string.Empty,
        };

        /// <summary>从战后 BattleEndS2C 与当前赛季快照构建结算页「赛季印进度与实战功劳」只读视图。</summary>
        public static SeasonSettlementProgressView BuildSettlementProgressView(
            global::BattleEndS2C end,
            global::SeasonStateSnapshot snapshot = null,
            Func<uint, (string seasonName, string honorTitle)> ruleLookup = null)
        {
            if (end == null) return null;
            string contributionLine = string.Empty;
            var settlement = end.Settlement;
            if (settlement != null && settlement.FinalSeasonSealId != 0u)
            {
                uint finalSealId = settlement.FinalSeasonSealId;
                Func<uint, string> sealNameFromSnap = id =>
                {
                    if (snapshot?.Seals != null)
                    {
                        for (int i = 0; i < snapshot.Seals.Count; i++)
                        {
                            var s = snapshot.Seals[i];
                            if (s != null && s.SealId == id && !string.IsNullOrWhiteSpace(s.Name))
                                return s.Name;
                        }
                    }
                    return SeasonSealTableManager.Instance?.FindById(id)?.Name;
                };
                contributionLine = FormatSettlementContributionLine(
                    finalSealId,
                    settlement.SeasonSealContributionValue,
                    settlement.SeasonSealTriggerCount,
                    settlement.SeasonSealResonanceCount,
                    sealNameFromSnap);
            }
            bool hasRetro = end.RetroHonorSeasonId != 0u && end.RetroHonorPointsAdded > 0u;
            if (end.SeasonSealMaxPoints == 0u && string.IsNullOrEmpty(contributionLine) && !hasRetro) return null;
            uint seasonId = end.SeasonId != 0u ? end.SeasonId : (snapshot?.SeasonId ?? 0u);
            string seasonName = snapshot != null && snapshot.SeasonId == seasonId && !string.IsNullOrWhiteSpace(snapshot.SeasonName)
                ? snapshot.SeasonName
                : null;
            string honorTitle = null;
            string honorBadgeIconKey = null;
            if (snapshot?.Honors != null)
            {
                for (int i = 0; i < snapshot.Honors.Count; i++)
                {
                    var h = snapshot.Honors[i];
                    if (h != null && h.SeasonId == seasonId)
                    {
                        if (string.IsNullOrWhiteSpace(seasonName)) seasonName = h.SeasonName;
                        honorTitle = h.HonorTitleName;
                        honorBadgeIconKey = h.HonorBadgeIconKey;
                        break;
                    }
                }
            }
            if (string.IsNullOrWhiteSpace(seasonName) || string.IsNullOrWhiteSpace(honorTitle) || string.IsNullOrWhiteSpace(honorBadgeIconKey))
            {
                if (ruleLookup != null)
                {
                    var pair = ruleLookup(seasonId);
                    if (string.IsNullOrWhiteSpace(seasonName)) seasonName = pair.seasonName;
                    if (string.IsNullOrWhiteSpace(honorTitle)) honorTitle = pair.honorTitle;
                }
                else
                {
                    var row = SeasonRuleTableManager.Instance?.FindById(seasonId);
                    if (row != null)
                    {
                        if (string.IsNullOrWhiteSpace(seasonName)) seasonName = row.Name;
                        if (string.IsNullOrWhiteSpace(honorTitle)) honorTitle = row.HonorTitleName;
                        if (string.IsNullOrWhiteSpace(honorBadgeIconKey)) honorBadgeIconKey = row.HonorBadgeIconKey;
                    }
                }
            }
            if (string.IsNullOrWhiteSpace(seasonName)) seasonName = UiText.Get(UiTextIds.GAME_SEASON_0133);

            string retroSeasonName = string.Empty;
            string retroTitleName = string.Empty;
            if (hasRetro)
            {
                uint rsid = end.RetroHonorSeasonId;
                if (snapshot?.Honors != null)
                {
                    for (int i = 0; i < snapshot.Honors.Count; i++)
                    {
                        var h = snapshot.Honors[i];
                        if (h != null && h.SeasonId == rsid)
                        {
                            retroSeasonName = h.SeasonName ?? string.Empty;
                            retroTitleName = h.HonorTitleName ?? string.Empty;
                            break;
                        }
                    }
                }
                if (string.IsNullOrWhiteSpace(retroSeasonName) || string.IsNullOrWhiteSpace(retroTitleName))
                {
                    if (ruleLookup != null)
                    {
                        var pair = ruleLookup(rsid);
                        if (string.IsNullOrWhiteSpace(retroSeasonName)) retroSeasonName = pair.seasonName ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(retroTitleName)) retroTitleName = pair.honorTitle ?? string.Empty;
                    }
                    else
                    {
                        var rRow = SeasonRuleTableManager.Instance?.FindById(rsid);
                        if (rRow != null)
                        {
                            if (string.IsNullOrWhiteSpace(retroSeasonName)) retroSeasonName = rRow.Name ?? string.Empty;
                            if (string.IsNullOrWhiteSpace(retroTitleName)) retroTitleName = rRow.HonorTitleName ?? string.Empty;
                        }
                    }
                }
                if (string.IsNullOrWhiteSpace(retroSeasonName)) retroSeasonName = UiText.Format(UiTextIds.GAME_SEASON_0134,rsid);
            }

            return new SeasonSettlementProgressView(
                seasonId,
                seasonName,
                end.SeasonSealPointsAdded,
                end.SeasonSealProgressAfter,
                end.SeasonSealMaxPoints,
                end.SeasonHonorNewlyUnlocked,
                honorTitle ?? string.Empty,
                honorBadgeIconKey ?? string.Empty,
                contributionLine,
                hasRetro ? end.RetroHonorSeasonId : 0u,
                retroSeasonName,
                retroTitleName,
                hasRetro ? end.RetroHonorPointsAdded : 0u,
                hasRetro ? end.RetroHonorProgressAfter : 0u,
                hasRetro ? end.RetroHonorMaxPoints : 0u,
                hasRetro && end.RetroHonorNewlyUnlocked);
        }

        /// <summary>
        /// 按服务端当前赛季快照动态组装至多 3 套「本季推荐流派（一键切印 + 免费技能搭配）」，
        /// 并自动标亮契合本周对称环境词缀的流派（适配 S1 / S2 及后续赛季）。
        /// </summary>
        public static IReadOnlyList<SeasonBuildPresetView> BuildRecommendedLoadouts(global::SeasonStateSnapshot state)
        {
            if (state == null || !state.Available || state.Seals == null || state.Seals.Count == 0)
                return Array.Empty<SeasonBuildPresetView>();

            var recommended = new HashSet<uint>();
            if (state.WeeklyAffix?.RecommendedSealIds != null)
            {
                for (int i = 0; i < state.WeeklyAffix.RecommendedSealIds.Count; i++)
                    recommended.Add(state.WeeklyAffix.RecommendedSealIds[i]);
            }

            global::SeasonSealOption offenseSeal = null;
            global::SeasonSealOption guardSeal = null;
            global::SeasonSealOption manaSeal = null;
            for (int i = 0; i < state.Seals.Count; i++)
            {
                var seal = state.Seals[i];
                if (seal == null) continue;
                if ((seal.EffectId == 1u || seal.EffectId == 2u) &&
                    (offenseSeal == null || (recommended.Contains(seal.SealId) && !recommended.Contains(offenseSeal.SealId))))
                    offenseSeal = seal;
                else if ((seal.EffectId == 6u || seal.EffectId == 5u) &&
                    (guardSeal == null || (recommended.Contains(seal.SealId) && !recommended.Contains(guardSeal.SealId))))
                    guardSeal = seal;
                else if ((seal.EffectId == 7u || seal.EffectId == 4u) &&
                    (manaSeal == null || (recommended.Contains(seal.SealId) && !recommended.Contains(manaSeal.SealId))))
                    manaSeal = seal;
            }

            string offenseSkills = JoinSkillNamesByTarget(state, targetTeam: 1u, fallback: UiText.Get(UiTextIds.GAME_SEASON_0135));
            string supportSkills = JoinSkillNamesByTarget(state, targetTeam: 2u, fallback: UiText.Get(UiTextIds.GAME_SEASON_0136));

            var list = new List<SeasonBuildPresetView>(3);
            if (offenseSeal != null)
            {
                list.Add(new SeasonBuildPresetView(
                    "breaker",
                    UiText.Get(UiTextIds.GAME_SEASON_0137),
                    offenseSeal.SealId,
                    offenseSeal.Name,
                    offenseSkills,
                    recommended.Contains(offenseSeal.SealId),
                    offenseSeal.SealId == state.EquippedSealId));
            }
            if (guardSeal != null)
            {
                list.Add(new SeasonBuildPresetView(
                    "guard",
                    UiText.Get(UiTextIds.GAME_SEASON_0138),
                    guardSeal.SealId,
                    guardSeal.Name,
                    supportSkills,
                    recommended.Contains(guardSeal.SealId),
                    guardSeal.SealId == state.EquippedSealId));
            }
            if (manaSeal != null)
            {
                list.Add(new SeasonBuildPresetView(
                    "sustain",
                    UiText.Get(UiTextIds.GAME_SEASON_0139),
                    manaSeal.SealId,
                    manaSeal.Name,
                    supportSkills,
                    recommended.Contains(manaSeal.SealId),
                    manaSeal.SealId == state.EquippedSealId));
            }
            return list;
        }

        public static global::SeasonHonorView FindCurrentHonor(global::SeasonStateSnapshot state)
        {
            if (state?.Honors == null) return null;
            for (int i = 0; i < state.Honors.Count; i++)
            {
                var h = state.Honors[i];
                if (h != null && (h.IsCurrentSeason || (state.SeasonId != 0u && h.SeasonId == state.SeasonId)))
                    return h;
            }
            return null;
        }

        public static int CountUnlockedHonors(global::SeasonStateSnapshot state)
        {
            if (state?.Honors == null) return 0;
            int count = 0;
            for (int i = 0; i < state.Honors.Count; i++)
                if (state.Honors[i] != null && state.Honors[i].Unlocked) ++count;
            return count;
        }

        private static string JoinSkillNamesByTarget(global::SeasonStateSnapshot state, uint targetTeam, string fallback)
        {
            if (state?.SeasonSkills == null || state.SeasonSkills.Count == 0) return fallback;
            var names = new List<string>(2);
            for (int i = 0; i < state.SeasonSkills.Count && names.Count < 2; i++)
            {
                var sk = state.SeasonSkills[i];
                if (sk != null && sk.TargetTeam == targetTeam && !string.IsNullOrWhiteSpace(sk.Name))
                    names.Add(sk.Name);
            }
            return names.Count > 0 ? string.Join(" + ", names) : fallback;
        }
    }

    /// <summary>战后结算窗口「赛季印进度、往季追忆与本场功劳」只读视图（零 UnityEngine 依赖）。</summary>
    public sealed class SeasonSettlementProgressView
    {
        public uint SeasonId { get; }
        public string SeasonName { get; }
        public uint PointsAdded { get; }
        public uint ProgressAfter { get; }
        public uint MaxPoints { get; }
        public bool HonorNewlyUnlocked { get; }
        public string HonorTitleName { get; }
        public string HonorBadgeIconKey { get; }
        public string ContributionLine { get; }
        public uint RetroHonorSeasonId { get; }
        public string RetroHonorSeasonName { get; }
        public string RetroHonorTitleName { get; }
        public uint RetroHonorPointsAdded { get; }
        public uint RetroHonorProgressAfter { get; }
        public uint RetroHonorMaxPoints { get; }
        public bool RetroHonorNewlyUnlocked { get; }
        public bool HasRetroHonor => RetroHonorSeasonId != 0u && RetroHonorPointsAdded > 0u;
        public bool IsMaxed => MaxPoints > 0u && ProgressAfter >= MaxPoints;

        public SeasonSettlementProgressView(
            uint seasonId,
            string seasonName,
            uint pointsAdded,
            uint progressAfter,
            uint maxPoints,
            bool honorNewlyUnlocked,
            string honorTitleName,
            string honorBadgeIconKey = "",
            string contributionLine = "",
            uint retroHonorSeasonId = 0u,
            string retroHonorSeasonName = "",
            string retroHonorTitleName = "",
            uint retroHonorPointsAdded = 0u,
            uint retroHonorProgressAfter = 0u,
            uint retroHonorMaxPoints = 0u,
            bool retroHonorNewlyUnlocked = false)
        {
            SeasonId = seasonId;
            SeasonName = seasonName;
            PointsAdded = pointsAdded;
            ProgressAfter = progressAfter;
            MaxPoints = maxPoints;
            HonorNewlyUnlocked = honorNewlyUnlocked;
            HonorTitleName = honorTitleName;
            HonorBadgeIconKey = honorBadgeIconKey ?? string.Empty;
            ContributionLine = contributionLine ?? string.Empty;
            RetroHonorSeasonId = retroHonorSeasonId;
            RetroHonorSeasonName = retroHonorSeasonName ?? string.Empty;
            RetroHonorTitleName = retroHonorTitleName ?? string.Empty;
            RetroHonorPointsAdded = retroHonorPointsAdded;
            RetroHonorProgressAfter = retroHonorProgressAfter;
            RetroHonorMaxPoints = retroHonorMaxPoints;
            RetroHonorNewlyUnlocked = retroHonorNewlyUnlocked;
        }
    }

    /// <summary>本季一键推荐流派视图（仅复用战外免费切印 RPC 454 + 本季免费技能引导）。</summary>
    public readonly struct SeasonBuildPresetView
    {
        public string PresetKey { get; }
        public string Title { get; }
        public uint SealId { get; }
        public string SealName { get; }
        public string PairedSkillsSummary { get; }
        public bool RecommendedThisWeek { get; }
        public bool IsCurrentlyEquipped { get; }

        public SeasonBuildPresetView(
            string presetKey,
            string title,
            uint sealId,
            string sealName,
            string pairedSkillsSummary,
            bool recommendedThisWeek,
            bool isCurrentlyEquipped)
        {
            PresetKey = presetKey;
            Title = title;
            SealId = sealId;
            SealName = sealName;
            PairedSkillsSummary = pairedSkillsSummary;
            RecommendedThisWeek = recommendedThisWeek;
            IsCurrentlyEquipped = isCurrentlyEquipped;
        }
    }
}
