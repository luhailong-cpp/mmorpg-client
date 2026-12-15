using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Google.Protobuf;
using MmorpgClient.Game.PlayerFeatures;
using TradePb = Trade;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Skills
{
    public enum ProxyStallSortMode { Reputation = 0, SupremeCount = 1, LowestFee = 2, HotRank = 3 }
    public enum ProxyStallFilterMode { All = 0, ForgeMaster = 1, ScrollMaster = 2, TeamFree = 3 }

    /// <summary>
    /// 典籍制书、未学书架与主城名匠代打摊位的纯 C# 展示与资格推导模型（不依赖 UnityEngine，可直接无头单测）。
    /// 仅基于服务端下发的 SkillCraftingStateSnapshot / CraftProxyStallInfo 推导按钮可用态与文案，不本地扣费或改快照。
    /// </summary>
    public static class SkillCraftModels
    {
        public const ulong ProxyFeeMinGold = 50;
        public const ulong ProxyFeeMaxGold = 100;
        public const uint MasterTier = 3;
        public const uint SealedSkillBookConfigId = 3414;
        public const uint MaxShowcaseTag = 4;
        public const uint MaxBatchDismantleCount = 20;
        public const ulong WantedOrderMinGold = 100;
        public const ulong WantedOrderMaxGold = 50000;
        public const int MaxActiveWantedOrders = 3;

        public static string FormatMastery(SkillCraftMasterySnapshot mastery, bool isScroll)
        {
            string title = isScroll ? UiText.Get(UiTextIds.UI_SKILLS_0055) : UiText.Get(UiTextIds.UI_SKILLS_0056);
            if (mastery == null || mastery.Tier == 0) return UiText.Format(UiTextIds.UI_SKILLS_0057,title);
            string tierName = string.IsNullOrWhiteSpace(mastery.TierName) ? UiText.Format(UiTextIds.UI_GAMEPLAY_0480,mastery.Tier) : UiText.ResolveServerText(mastery.TierName);
            string rateLabel = isScroll ? UiText.Get(UiTextIds.UI_SKILLS_0058) : UiText.Get(UiTextIds.UI_SKILLS_0059);
            string progress = mastery.NextTierExp == 0 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0481) : $"{mastery.Exp}/{mastery.NextTierExp}";
            return UiText.Format(UiTextIds.COMMON_NAME_NOTE_FMT, $"{title} · {tierName}",
                $"{rateLabel} {EquipDisplay.FormatSuccessRate(mastery.BonusRateBps)} · {progress}");
        }

        public static bool CanCraftRegularRandom(SkillCraftingStateSnapshot state, SkillScrollCatalogInfo scroll,
            ulong proxyFeeGold, out string reason)
        {
            reason = string.Empty;
            if (state == null || scroll == null) { reason = UiText.Get(UiTextIds.UI_SKILLS_0060); return false; }
            if (scroll.RarityTier != 0) { reason = UiText.Get(UiTextIds.UI_SKILLS_0061); return false; }
            if (state.FragmentOwned < scroll.RandomFragmentCount)
            { reason = UiText.Format(UiTextIds.UI_SKILLS_0062,scroll.RandomFragmentCount,state.FragmentOwned); return false; }
            ulong totalGold = scroll.RandomGoldCost + proxyFeeGold;
            if (state.GoldBalance < totalGold)
            { reason = UiText.Format(UiTextIds.UI_SKILLS_0063,totalGold,state.GoldBalance); return false; }
            return true;
        }

        public static bool CanCraftRegularTargeted(SkillCraftingStateSnapshot state, SkillScrollCatalogInfo scroll,
            uint targetSkillId, ulong proxyFeeGold, out string reason)
        {
            reason = string.Empty;
            if (state == null || scroll == null) { reason = UiText.Get(UiTextIds.UI_SKILLS_0060); return false; }
            if (scroll.RarityTier != 0) { reason = UiText.Get(UiTextIds.UI_SKILLS_0064); return false; }
            if (targetSkillId == 0 || !scroll.SkillTableIds.Contains(targetSkillId))
            { reason = UiText.Get(UiTextIds.UI_SKILLS_0065); return false; }
            if (state.FragmentOwned < scroll.TargetedFragmentCount)
            { reason = UiText.Format(UiTextIds.UI_SKILLS_0062,scroll.TargetedFragmentCount,state.FragmentOwned); return false; }
            ulong totalGold = scroll.TargetedGoldCost + proxyFeeGold;
            if (state.GoldBalance < totalGold)
            { reason = UiText.Format(UiTextIds.UI_SKILLS_0063,totalGold,state.GoldBalance); return false; }
            return true;
        }

        public static bool CanCraftRareTargeted(SkillCraftingStateSnapshot state, SkillScrollCatalogInfo scroll,
            uint targetSkillId, ulong proxyFeeGold, out string reason)
        {
            reason = string.Empty;
            if (state == null || scroll == null) { reason = UiText.Get(UiTextIds.UI_SKILLS_0060); return false; }
            if (scroll.RarityTier != 1) { reason = UiText.Get(UiTextIds.UI_SKILLS_0066); return false; }
            if (targetSkillId == 0 || !scroll.SkillTableIds.Contains(targetSkillId))
            { reason = UiText.Get(UiTextIds.UI_SKILLS_0067); return false; }
            if (state.RareScrollOwned < scroll.RareScrollCount)
            { reason = UiText.Format(UiTextIds.UI_SKILLS_0068,scroll.RareScrollCount,state.RareScrollOwned); return false; }
            if (state.RareInkOwned < scroll.RareInkCount)
            { reason = UiText.Format(UiTextIds.UI_SKILLS_0069,scroll.RareInkCount,state.RareInkOwned); return false; }
            ulong totalGold = scroll.RareGoldCost + proxyFeeGold;
            if (state.GoldBalance < totalGold)
            { reason = UiText.Format(UiTextIds.UI_SKILLS_0063,totalGold,state.GoldBalance); return false; }
            return true;
        }

        public static bool CanDismantleBook(CraftedSkillBookEntry book) => book != null && book.RarityTier == 0;

        public static bool CanSealBook(CraftedSkillBookEntry book) => book != null && book.RarityTier == 0 && !book.Bound;

        public static string DescribeSealedBook(BagItemInfo item, Func<uint, string> skillNameResolver = null)
        {
            var sealedInfo = item?.SealedSkillBook;
            if (sealedInfo == null) return string.Empty;
            string skillName = !string.IsNullOrWhiteSpace(sealedInfo.SkillName)
                ? sealedInfo.SkillName
                : skillNameResolver?.Invoke(sealedInfo.SkillTableId);
            if (string.IsNullOrWhiteSpace(skillName)) skillName = UiText.Format(UiTextIds.UI_GAMEPLAY_0445,sealedInfo.SkillTableId);
            string scrollName = !string.IsNullOrWhiteSpace(sealedInfo.ScrollName)
                ? sealedInfo.ScrollName
                : (sealedInfo.ScrollId != 0 ? UiText.Format(UiTextIds.UI_SKILLS_0070,sealedInfo.ScrollId.ToString(CultureInfo.InvariantCulture)) : UiText.Get(UiTextIds.UI_GAMEPLAY_0446));
            string bind = item.Bound ? UiText.Get(UiTextIds.UI_GAMEPLAY_0743) : UiText.Get(UiTextIds.UI_CORELOOP_0094);
            string signer = sealedInfo.CrafterPlayerId == 0 ? string.Empty
                : UiText.Format(UiTextIds.UI_SKILLS_0071,CrafterSignature(sealedInfo.CrafterTitleId, sealedInfo.CrafterName, sealedInfo.CrafterPlayerId));
            return UiText.Format(UiTextIds.UI_SKILLS_0072,skillName,scrollName,bind,signer);
        }

        /// <summary>宗师称呼：戴了雅号是「雅号·名字」，没戴只有名字；服务端取不到名字时用「宗师#ID」。</summary>
        public static string MasterDisplayName(uint titleId, string name, ulong playerId)
        {
            string who = string.IsNullOrWhiteSpace(name) ? UiText.Format(UiTextIds.UI_SKILLS_0097,playerId) : name;
            return titleId == 0 ? who : $"{CraftTitleName(titleId)}·{who}";
        }

        /// <summary>宗师署名：没戴雅号时补「宗师·」前缀。有没有署名看 crafter_player_id。</summary>
        public static string CrafterSignature(uint titleId, string name, ulong playerId)
            => titleId == 0 && !string.IsNullOrWhiteSpace(name)
                ? UiText.Format(UiTextIds.UI_SKILLS_0073,name)
                : MasterDisplayName(titleId, name, playerId);

        public static string ShowcaseTagName(uint tag) => tag switch
        {
            1 => UiText.Get(UiTextIds.UI_SKILLS_0074),
            2 => UiText.Get(UiTextIds.UI_SKILLS_0075),
            3 => UiText.Get(UiTextIds.UI_SKILLS_0076),
            4 => UiText.Get(UiTextIds.UI_SKILLS_0077),
            _ => UiText.Get(UiTextIds.UI_SKILLS_0078),
        };

        public static string CraftTitleName(uint titleId) => titleId switch
        {
            1 => UiText.Get(UiTextIds.UI_SKILLS_0079),
            2 => UiText.Get(UiTextIds.UI_SKILLS_0080),
            3 => UiText.Get(UiTextIds.UI_SKILLS_0081),
            4 => UiText.Get(UiTextIds.UI_SKILLS_0082),
            5 => UiText.Get(UiTextIds.UI_SKILLS_0083),
            6 => UiText.Get(UiTextIds.UI_SKILLS_0084),
            _ => UiText.Get(UiTextIds.UI_SKILLS_0085),
        };

        public static bool CanOpenProxyStall(SkillCraftingStateSnapshot state) => state != null &&
            ((state.ForgeMastery?.Tier ?? 0) >= MasterTier || (state.ScrollMastery?.Tier ?? 0) >= MasterTier);

        public static bool IsValidProxyFee(ulong feeGold) => feeGold >= ProxyFeeMinGold && feeGold <= ProxyFeeMaxGold;

        public static bool IsValidWantedRewardGold(ulong gold) => gold >= WantedOrderMinGold && gold <= WantedOrderMaxGold;

        public static string ScrollNameOf(SkillCraftingStateSnapshot state, uint scrollId)
        {
            if (scrollId == 0) return string.Empty;
            var scroll = state?.Scrolls.FirstOrDefault(s => s != null && s.ScrollId == scrollId);
            if (scroll != null && !string.IsNullOrWhiteSpace(scroll.Name)) return scroll.Name;
            return UiText.Format(UiTextIds.UI_SKILLS_0070,scrollId.ToString(CultureInfo.InvariantCulture));
        }

        public static uint DismantleRefundOf(SkillCraftingStateSnapshot state, CraftedSkillBookEntry book)
        {
            if (book == null || book.RarityTier != 0) return 0;
            var scroll = state?.Scrolls.FirstOrDefault(s => s != null && s.ScrollId == book.ScrollId);
            return scroll?.DismantleFragmentCount ?? 16u;
        }

        public static string DescribeBook(CraftedSkillBookEntry book, SkillCraftingStateSnapshot state,
            Func<uint, string> skillNameResolver = null)
        {
            if (book == null) return string.Empty;
            string skillName = skillNameResolver?.Invoke(book.SkillTableId);
            if (string.IsNullOrWhiteSpace(skillName)) skillName = UiText.Format(UiTextIds.UI_GAMEPLAY_0445,book.SkillTableId);
            string scrollName = ScrollNameOf(state, book.ScrollId);
            string rarity = book.RarityTier == 1 ? UiText.Get(UiTextIds.UI_SKILLS_0086) : UiText.Get(UiTextIds.UI_SKILLS_0087);
            string bind = book.Bound ? UiText.Get(UiTextIds.UI_GAMEPLAY_0743) : UiText.Get(UiTextIds.UI_CORELOOP_0094);
            string signer = book.CrafterPlayerId == 0 ? string.Empty
                : UiText.Format(UiTextIds.UI_SKILLS_0071,CrafterSignature(book.CrafterTitleId, book.CrafterName, book.CrafterPlayerId));
            return UiText.Format(UiTextIds.COMMON_NAME_NOTE_FMT, skillName, $"{scrollName} · {rarity} · {bind}{signer}");
        }

        public static List<CraftProxyStallInfo> SortAndFilterProxyStalls(IEnumerable<CraftProxyStallInfo> stalls,
            ProxyStallSortMode sortMode, ProxyStallFilterMode filterMode)
        {
            if (stalls == null) return new List<CraftProxyStallInfo>();
            var filtered = stalls.Where(s => s != null && s.MasterPlayerId != 0 && filterMode switch
            {
                ProxyStallFilterMode.ForgeMaster => s.ForgeMasteryTier >= MasterTier && s.ProxyForgeFeeGold > 0,
                ProxyStallFilterMode.ScrollMaster => s.ScrollMasteryTier >= MasterTier && s.ProxyScrollFeeGold > 0,
                ProxyStallFilterMode.TeamFree => s.ViewerGetsFreeProxy || s.TeamFreeProxy,
                _ => true,
            });
            return sortMode switch
            {
                ProxyStallSortMode.HotRank => filtered
                    .OrderBy(s => s.HotRank > 0 && s.HotRank <= 3 ? s.HotRank : uint.MaxValue)
                    .ThenByDescending(s => HotRankScore(s))
                    .ThenByDescending(s => s.Recent24HSupreme)
                    .ThenByDescending(s => s.SupremeForgedCount)
                    .ThenByDescending(s => s.ProxyOrdersCompleted)
                    .ThenBy(s => s.MasterPlayerId).ToList(),
                ProxyStallSortMode.SupremeCount => filtered
                    .OrderByDescending(s => s.SupremeForgedCount)
                    .ThenByDescending(s => s.ProxyOrdersCompleted)
                    .ThenBy(s => s.MasterPlayerId).ToList(),
                ProxyStallSortMode.LowestFee => filtered
                    .OrderBy(s => s.ViewerGetsFreeProxy ? 0UL : MinActiveFee(s))
                    .ThenByDescending(s => s.ProxyOrdersCompleted)
                    .ThenBy(s => s.MasterPlayerId).ToList(),
                _ => filtered
                    .OrderByDescending(s => s.ViewerGetsFreeProxy)
                    .ThenByDescending(s => s.ProxyOrdersCompleted)
                    .ThenByDescending(s => s.SupremeForgedCount)
                    .ThenBy(s => s.MasterPlayerId).ToList(),
            };
        }

        public static ulong HotRankScore(CraftProxyStallInfo s)
            => s == null ? 0UL : (ulong)s.Recent24HSupreme * 3UL + s.Recent24HOrders;

        public static List<CraftProxyStallInfo> TopHotStalls(IEnumerable<CraftProxyStallInfo> stalls)
        {
            if (stalls == null) return new List<CraftProxyStallInfo>();
            return stalls
                .Where(s => s != null && s.MasterPlayerId != 0 && s.HotRank >= 1 && s.HotRank <= 3)
                .OrderBy(s => s.HotRank)
                .ThenBy(s => s.MasterPlayerId)
                .Take(3)
                .ToList();
        }

        public static string HotRankLabel(uint rank) => rank switch
        {
            1 => UiText.Get(UiTextIds.UI_SKILLS_0088),
            2 => UiText.Get(UiTextIds.UI_SKILLS_0089),
            3 => UiText.Get(UiTextIds.UI_SKILLS_0090),
            _ => string.Empty,
        };

        public static List<string> DecodeUnlockedTitleNames(uint newlyUnlockedTitleMask)
        {
            var names = new List<string>();
            for (uint id = 1; id <= 6; ++id)
            {
                if ((newlyUnlockedTitleMask & (1u << (int)(id - 1))) != 0u)
                    names.Add(CraftTitleName(id));
            }
            return names;
        }

        public static string FormatDigestLines(CraftProxyDigestSummary digest)
        {
            if (digest == null) return UiText.Get(UiTextIds.UI_SKILLS_0091);
            var lines = new List<string>
            {
                UiText.Format(UiTextIds.UI_SKILLS_0092,digest.OrdersCompleted),
                UiText.Format(UiTextIds.UI_SKILLS_0093,digest.SupremeForgedCount,digest.RareBooksCraftedCount),
                UiText.Format(UiTextIds.UI_SKILLS_0094,digest.NetGoldEarned),
            };
            if (!string.IsNullOrWhiteSpace(digest.LastBuyerName))
                lines.Add(UiText.Format(UiTextIds.UI_SKILLS_0095,digest.LastBuyerName));
            var titles = DecodeUnlockedTitleNames(digest.NewlyUnlockedTitleMask);
            if (titles.Count > 0)
                lines.Add(UiText.Format(UiTextIds.UI_SKILLS_0096,string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR), titles)));
            return string.Join("\n", lines);
        }

        private static ulong MinActiveFee(CraftProxyStallInfo s)
        {
            ulong min = ulong.MaxValue;
            if (s.ForgeMasteryTier >= MasterTier && s.ProxyForgeFeeGold > 0) min = Math.Min(min, s.ProxyForgeFeeGold);
            if (s.ScrollMasteryTier >= MasterTier && s.ProxyScrollFeeGold > 0) min = Math.Min(min, s.ProxyScrollFeeGold);
            return min == ulong.MaxValue ? 0UL : min;
        }

        public static string DescribeProxyStall(CraftProxyStallInfo stall)
        {
            if (stall == null) return string.Empty;
            string displayName = MasterDisplayName(stall.EquippedCraftTitleId, stall.MasterName, stall.MasterPlayerId);
            var parts = new List<string>();
            if (stall.HotRank >= 1 && stall.HotRank <= 3) parts.Add(UiText.Format(UiTextIds.UI_SKILLS_0098,HotRankLabel(stall.HotRank)));
            parts.Add(UiText.Format(UiTextIds.COMMON_NAME_TAG_FMT, displayName, ShowcaseTagName(stall.MasterShowcaseTag)));
            if (stall.ViewerGetsFreeProxy) parts.Add(UiText.Get(UiTextIds.UI_SKILLS_0099));
            else if (stall.TeamFreeProxy) parts.Add(UiText.Get(UiTextIds.UI_SKILLS_0100));
            string repPart = UiText.Format(UiTextIds.UI_SKILLS_0101,stall.ProxyOrdersCompleted,stall.SupremeForgedCount,stall.RareBooksCraftedCount);
            if (stall.Recent24HOrders > 0) repPart += UiText.Format(UiTextIds.UI_SKILLS_0102,stall.Recent24HOrders,stall.Recent24HSupreme);
            parts.Add(repPart);
            if (stall.ForgeMasteryTier >= MasterTier && stall.ProxyForgeFeeGold > 0)
            {
                string feeText = stall.ViewerGetsFreeProxy ? UiText.Get(UiTextIds.UI_SKILLS_0103) : UiText.Format(UiTextIds.UI_GAMEPLAY_0776,stall.ProxyForgeFeeGold);
                parts.Add(UiText.Format(UiTextIds.UI_SKILLS_0104,EquipDisplay.FormatSuccessRate(stall.TopQualityRateBps),feeText));
            }
            if (stall.ScrollMasteryTier >= MasterTier && stall.ProxyScrollFeeGold > 0)
            {
                string feeText = stall.ViewerGetsFreeProxy ? UiText.Get(UiTextIds.UI_SKILLS_0103) : UiText.Format(UiTextIds.UI_GAMEPLAY_0776,stall.ProxyScrollFeeGold);
                parts.Add(UiText.Format(UiTextIds.UI_SKILLS_0105,EquipDisplay.FormatSuccessRate(stall.ScrollBonusRateBps),feeText));
            }
            return string.Join(" | ", parts);
        }

        // ── V4 典籍藏经阁：里程碑位图、批量安全拆页与 6 大流派缺书体检 ──
        public static bool HasBit(ByteString bits, uint bitIndex)
        {
            if (bits == null || bits.Length == 0) return false;
            int byteIdx = (int)(bitIndex / 8u);
            if (byteIdx < 0 || byteIdx >= bits.Length) return false;
            return (bits[byteIdx] & (1 << (int)(bitIndex % 8u))) != 0;
        }

        public static uint ScrollHalfThreshold(uint totalSkills) => totalSkills == 0 ? 0u : (totalSkills + 1u) / 2u;

        public readonly struct ScrollMilestoneStatus
        {
            public readonly uint ScrollId;
            public readonly uint UnlockedCount;
            public readonly uint TotalCount;
            public readonly uint HalfThreshold;
            public readonly bool HalfClaimed;
            public readonly bool FullClaimed;
            public bool HalfClaimable => TotalCount > 0 && !HalfClaimed && UnlockedCount >= HalfThreshold;
            public bool FullClaimable => TotalCount > 0 && !FullClaimed && UnlockedCount >= TotalCount;

            public ScrollMilestoneStatus(uint scrollId, uint unlockedCount, uint totalCount, uint halfThreshold,
                bool halfClaimed, bool fullClaimed)
            {
                ScrollId = scrollId;
                UnlockedCount = unlockedCount;
                TotalCount = totalCount;
                HalfThreshold = halfThreshold;
                HalfClaimed = halfClaimed;
                FullClaimed = fullClaimed;
            }
        }

        public static ScrollMilestoneStatus GetScrollMilestoneStatus(SkillCraftingStateSnapshot state, SkillScrollCatalogInfo scroll)
        {
            if (state == null || scroll == null || scroll.ScrollId == 0)
                return new ScrollMilestoneStatus(0, 0, 0, 0, false, false);
            var unlockedSet = new HashSet<uint>(state.BookUnlockedSkillIds);
            uint total = (uint)scroll.SkillTableIds.Count;
            uint unlocked = 0;
            foreach (uint sid in scroll.SkillTableIds)
                if (unlockedSet.Contains(sid)) ++unlocked;
            uint halfBit = (scroll.ScrollId - 1u) * 2u;
            uint fullBit = halfBit + 1u;
            return new ScrollMilestoneStatus(scroll.ScrollId, unlocked, total, ScrollHalfThreshold(total),
                HasBit(state.ClaimedScrollMilestoneBits, halfBit),
                HasBit(state.ClaimedScrollMilestoneBits, fullBit));
        }

        /// <summary>V4 安全一键勾选可拆常规书：仅选已习得或书架多余重复的常规书，永不误选孤本未学书或稀世绝学。</summary>
        public static List<ulong> SelectSafeBatchDismantleBookIds(SkillCraftingStateSnapshot state)
        {
            var result = new List<ulong>();
            if (state == null || state.SkillBooks.Count == 0) return result;
            var unlocked = new HashSet<uint>(state.BookUnlockedSkillIds);
            var keptUnlearned = new HashSet<uint>();
            foreach (var book in state.SkillBooks.OrderBy(b => b.BookId))
            {
                if (book == null || book.RarityTier != 0) continue;
                if (unlocked.Contains(book.SkillTableId) || !keptUnlearned.Add(book.SkillTableId))
                {
                    result.Add(book.BookId);
                    if (result.Count >= MaxBatchDismantleCount) break;
                }
            }
            return result;
        }

        public sealed class BuildBookArchetype
        {
            public readonly string Name;
            public readonly string Summary;
            public readonly uint[] SkillIds;
            public BuildBookArchetype(string name, string summary, params uint[] skillIds)
            { Name = name; Summary = summary; SkillIds = skillIds; }
        }

        private static readonly UiLocalizationCache<BuildBookArchetype[]> __BuildArchetypesLocCache = new UiLocalizationCache<BuildBookArchetype[]>(() => new BuildBookArchetype[] {
            new BuildBookArchetype(UiText.Get(UiTextIds.UI_SKILLS_0106), UiText.Get(UiTextIds.UI_SKILLS_0107), 10002u, 10039u, 12001u, 12020u, 12024u),
            new BuildBookArchetype(UiText.Get(UiTextIds.UI_SKILLS_0108), UiText.Get(UiTextIds.UI_SKILLS_0109), 10008u, 10041u, 12002u, 12021u, 12019u),
            new BuildBookArchetype(UiText.Get(UiTextIds.UI_SKILLS_0110), UiText.Get(UiTextIds.UI_SKILLS_0111), 10014u, 10036u, 12003u, 12009u, 12022u, 12023u),
            new BuildBookArchetype(UiText.Get(UiTextIds.UI_SKILLS_0112), UiText.Get(UiTextIds.UI_SKILLS_0113), 10019u, 10029u, 10030u, 10031u, 12025u),
            new BuildBookArchetype(UiText.Get(UiTextIds.UI_SKILLS_0114), UiText.Get(UiTextIds.UI_SKILLS_0115), 10010u, 10012u, 10040u, 10026u, 12005u, 12027u),
            new BuildBookArchetype(UiText.Get(UiTextIds.UI_SKILLS_0116), UiText.Get(UiTextIds.UI_SKILLS_0117), 10021u, 10022u, 10033u, 10034u, 12026u),
        });
        public static BuildBookArchetype[] BuildArchetypes => __BuildArchetypesLocCache.Value;

        public readonly struct MissingSkillTarget
        {
            public readonly uint SkillId;
            public readonly uint ScrollId;
            public MissingSkillTarget(uint skillId, uint scrollId) { SkillId = skillId; ScrollId = scrollId; }
        }

        public sealed class BuildBookAdvice
        {
            public readonly BuildBookArchetype Archetype;
            public readonly int UnlockedCount;
            public readonly List<MissingSkillTarget> MissingSkills;
            public BuildBookAdvice(BuildBookArchetype archetype, int unlockedCount, List<MissingSkillTarget> missing)
            { Archetype = archetype; UnlockedCount = unlockedCount; MissingSkills = missing; }
        }

        public static List<BuildBookAdvice> EvaluateBuildBookAdvisor(SkillCraftingStateSnapshot state)
        {
            var unlocked = state != null ? new HashSet<uint>(state.BookUnlockedSkillIds) : new HashSet<uint>();
            var skillToScroll = new Dictionary<uint, uint>();
            if (state != null)
            {
                foreach (var sc in state.Scrolls)
                {
                    if (sc == null) continue;
                    foreach (uint sid in sc.SkillTableIds) skillToScroll[sid] = sc.ScrollId;
                }
            }
            var list = new List<BuildBookAdvice>(BuildArchetypes.Length);
            foreach (var arch in BuildArchetypes)
            {
                int own = 0;
                var missing = new List<MissingSkillTarget>();
                foreach (uint sid in arch.SkillIds)
                {
                    if (unlocked.Contains(sid)) ++own;
                    else missing.Add(new MissingSkillTarget(sid, skillToScroll.TryGetValue(sid, out uint scId) ? scId : 0u));
                }
                list.Add(new BuildBookAdvice(arch, own, missing));
            }
            return list;
        }

        // ── V5 西市悬赏求书板(trade 求购单):文案与匹配交卷来源检索 ──
        // 揭榜净得用服务端给的 seller_net_gold,客户端不自己算税。
        public static string DescribeWantedOrder(TradePb.WantedSkillBookOrderView order, Func<uint, string> skillNameResolver = null)
        {
            if (order == null) return string.Empty;
            string skill = ResolveWantedSkillName(order, skillNameResolver);
            string sig = order.RequireMasterSignature ? UiText.Get(UiTextIds.UI_SKILLS_0118) : string.Empty;
            string poster = string.IsNullOrWhiteSpace(order.PosterName) ? UiText.Format(UiTextIds.UI_SKILLS_0119,order.PosterPlayerId) : order.PosterName;
            return UiText.Format(UiTextIds.UI_SKILLS_0120,skill,sig,order.RewardGold,order.SellerNetGold,poster);
        }

        public static string ResolveWantedSkillName(TradePb.WantedSkillBookOrderView order, Func<uint, string> skillNameResolver = null)
            => order == null ? string.Empty
                : (skillNameResolver?.Invoke(order.SkillTableId) ?? UiText.Format(UiTextIds.UI_GAMEPLAY_0445,order.SkillTableId));

        /// <summary>求购单阶段文案(服务端按合同状态推导的 WantedSkillBookOrderPhase)。</summary>
        public static string DescribeWantedPhase(TradePb.WantedSkillBookOrderPhase phase) => phase switch
        {
            TradePb.WantedSkillBookOrderPhase.Escrowing => UiText.Get(UiTextIds.UI_SKILLS_0121),
            TradePb.WantedSkillBookOrderPhase.Open => UiText.Get(UiTextIds.UI_SKILLS_0122),
            TradePb.WantedSkillBookOrderPhase.Fulfilling => UiText.Get(UiTextIds.UI_SKILLS_0123),
            TradePb.WantedSkillBookOrderPhase.Delivering => UiText.Get(UiTextIds.UI_SKILLS_0124),
            TradePb.WantedSkillBookOrderPhase.Settled => UiText.Get(UiTextIds.UI_SKILLS_0125),
            TradePb.WantedSkillBookOrderPhase.Cancelling => UiText.Get(UiTextIds.UI_SKILLS_0126),
            TradePb.WantedSkillBookOrderPhase.Cancelled => UiText.Get(UiTextIds.UI_SKILLS_0127),
            TradePb.WantedSkillBookOrderPhase.Manual => UiText.Get(UiTextIds.UI_SKILLS_0128),
            _ => UiText.Get(UiTextIds.UI_SKILLS_0129),
        };

        /// <summary>只有托管中与挂榜中可撤;有人交书(交易中)或交付中撤不了。</summary>
        public static bool CanCancelWantedOrder(TradePb.WantedSkillBookOrderView order)
            => order != null && (order.Phase == TradePb.WantedSkillBookOrderPhase.Escrowing
                                 || order.Phase == TradePb.WantedSkillBookOrderPhase.Open);

        public readonly struct WantedFulfillMatch
        {
            public readonly ulong SealedItemId;
            public readonly ulong BookshelfBookId;
            public bool Found => SealedItemId != 0 || BookshelfBookId != 0;
            public WantedFulfillMatch(ulong sealedItemId, ulong bookshelfBookId)
            { SealedItemId = sealedItemId; BookshelfBookId = bookshelfBookId; }
        }

        /// <summary>检索玩家当前可用于揭榜的未绑定匹配技能书（优先匹配背包 3414 封卷道籍，其次书架未绑定常规书）。</summary>
        public static WantedFulfillMatch FindMatchingFulfillSource(TradePb.WantedSkillBookOrderView order,
            SkillCraftingStateSnapshot state, BagInfo characterBag)
        {
            if (order == null || order.SkillTableId == 0) return default;
            if (characterBag != null)
            {
                foreach (var it in characterBag.Items)
                {
                    if (it == null || it.ItemId == 0 || it.Count == 0 || it.Bound) continue;
                    if (it.ConfigId != SealedSkillBookConfigId || it.SealedSkillBook == null) continue;
                    var sb = it.SealedSkillBook;
                    if (sb.RarityTier != 0 || sb.SkillTableId != order.SkillTableId) continue;
                    if (order.RequireMasterSignature && sb.CrafterPlayerId == 0) continue;
                    return new WantedFulfillMatch(it.ItemId, 0);
                }
            }
            if (state != null)
            {
                foreach (var book in state.SkillBooks)
                {
                    if (book == null || book.BookId == 0 || book.Bound || book.RarityTier != 0) continue;
                    if (book.SkillTableId != order.SkillTableId) continue;
                    if (order.RequireMasterSignature && book.CrafterPlayerId == 0) continue;
                    return new WantedFulfillMatch(0, book.BookId);
                }
            }
            return default;
        }
    }
}
