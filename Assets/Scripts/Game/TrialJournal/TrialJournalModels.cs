using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.TrialJournal
{
    /// <summary>试炼志「前往挑战」跳转目标类型。</summary>
    public enum TrialJumpKind
    {
        None = 0,
        BossTrial = 1,
        Polarity5v5 = 2,
        RankedPvp = 3,
    }

    /// <summary>解析自 TrialJournalEntry.jump_target 的结构化挑战入口。</summary>
    public readonly struct TrialJumpTarget
    {
        public TrialJumpKind Kind { get; }
        public uint DungeonConfigId { get; }
        public uint Difficulty { get; }
        public string VariantKey { get; }
        public string DisplayHint { get; }
        /// <summary>卷四三境明雷绑定的野外地图场景配置 ID（6=沧澜港 / 4=青岚镇 / 3=月汐湾；其余为 0）。</summary>
        public uint RequiredSceneConfigId { get; }

        public bool IsValid => Kind != TrialJumpKind.None && DungeonConfigId != 0;

        public TrialJumpTarget(TrialJumpKind kind, uint dungeonConfigId, uint difficulty, string variantKey, string displayHint,
            uint requiredSceneConfigId = 0u)
        {
            Kind = kind;
            DungeonConfigId = dungeonConfigId;
            Difficulty = difficulty;
            VariantKey = variantKey ?? "";
            DisplayHint = displayHint ?? "";
            RequiredSceneConfigId = requiredSceneConfigId;
        }
    }

    /// <summary>已解锁的留灯院试炼跋/评语只读快照（严格以服务端 Claimed 里程碑为准）。</summary>
    public sealed class TrialJournalCommentary
    {
        public uint MilestoneId { get; }
        public string Key { get; }
        public string Title { get; }
        public string Body { get; }

        public TrialJournalCommentary(uint milestoneId, string key, string title, string body)
        {
            MilestoneId = milestoneId;
            Key = key ?? "";
            Title = title ?? "";
            Body = body ?? "";
        }
    }

    /// <summary>
    /// 五行试炼志 V2 的纯 C# 推导与文案模型（零 UnityEngine 依赖，WebGL2/IL2CPP 安全，可直接被 EditMode 单测与 uGUI 层调用）。
    /// 所有点亮状态、最佳回合、里程碑达标/已领与拓印余额严格以服务端 <see cref="global::TrialJournalSnapshot"/> 为唯一真相。
    /// </summary>
    public static class TrialJournalModels
    {
        public const uint ScopeAllPermanent = 0u;
        public const uint ChapterBreakthrough = 1u;
        public const uint ChapterThreeRealms = 2u;
        public const uint ChapterSeasonal = 3u;
        public const uint ChapterWildRealms = 4u;

        // 五行试炼志 V3 自选试炼誓约位掩码（与服务端 trial_journal_rules.h 逐位一致）
        public const uint VowNone = 0u;
        public const uint VowBanControl = 1u << 0;
        public const uint VowSingleArtifact = 1u << 1;
        public const uint VowNoPet = 1u << 2;
        public const uint VowTightRounds = 1u << 3;
        public const uint VowMaskAll = VowBanControl | VowSingleArtifact | VowNoPet | VowTightRounds;

        public static readonly uint[] AllVowBits = { VowBanControl, VowSingleArtifact, VowNoPet, VowTightRounds };

        // 以弱胜强 V1 自愿压面板「束修破境」三档（与服务端 underdog_power_rules.h 严格一致：0=100%, 1=85%, 2=70%, 3=55%）
        public const uint RestraintNone = 0u;
        public const uint RestraintTier1 = 1u;
        public const uint RestraintTier2 = 2u;
        public const uint RestraintTier3 = 3u;
        public const uint MaxRestraintTier = RestraintTier3;
        public static readonly uint[] AllRestraintTiers = { RestraintNone, RestraintTier1, RestraintTier2, RestraintTier3 };

        public static bool IsValidRestraintTier(uint tier) => tier <= MaxRestraintTier;

        public static string RestraintTierLabel(uint tier) => tier switch
        {
            RestraintTier1 => UiText.Get(UiTextIds.GAME_UNDERDOG_RESTRAINT_TIER1),
            RestraintTier2 => UiText.Get(UiTextIds.GAME_UNDERDOG_RESTRAINT_TIER2),
            RestraintTier3 => UiText.Get(UiTextIds.GAME_UNDERDOG_RESTRAINT_TIER3),
            _ => UiText.Get(UiTextIds.GAME_UNDERDOG_RESTRAINT_NONE),
        };

        /// <summary>计算解法录通关修为相比当前查看者修为低多少百分比（仅低 >=1% 时返回非 0）。</summary>
        public static uint ComputeLowerPowerPercent(uint clearPower, uint viewerPower)
        {
            if (clearPower == 0u || viewerPower <= clearPower) return 0u;
            ulong diff = viewerPower - clearPower;
            return (uint)(diff * 100UL / viewerPower);
        }

        public static string FormatSolutionPowerComparison(uint clearPower, uint viewerPower)
        {
            uint lowerPct = ComputeLowerPowerPercent(clearPower, viewerPower);
            return lowerPct > 0u ? " " + UiText.Format(UiTextIds.GAME_UNDERDOG_SOLUTION_LOWER_FMT, lowerPct) : string.Empty;
        }

        /// <summary>为全入口首领试炼（含主城 BossTrialPrepPanel journal_entry_id=0）反推对应试炼志关卡格，供战败一键跳转破关录。</summary>
        public static uint ResolveEntryIdForBossTrial(uint journalEntryId, uint bossTrialKind, uint battleDifficulty)
        {
            if (journalEntryId != 0u) return journalEntryId;
            return bossTrialKind switch
            {
                1u => battleDifficulty >= 2u ? 103u : 101u,
                2u => battleDifficulty >= 2u ? 104u : 102u,
                3u => battleDifficulty >= 2u ? 203u : 201u,
                4u => battleDifficulty >= 2u ? 204u : 202u,
                8u => 105u,
                12u => 401u,
                13u => 402u,
                14u => 403u,
                _ => 0u,
            };
        }

        public const string ChallengeCardTagPrefix = "#TJC:";
        public const string ChallengeCardTagSuffix = "#";

        public static bool IsValidVowMask(uint mask) => (mask & ~VowMaskAll) == 0u;

        public static uint CountVows(uint mask)
        {
            uint valid = mask & VowMaskAll;
            uint count = 0u;
            for (int i = 0; i < 4; i++)
            {
                if ((valid & (1u << i)) != 0u) count++;
            }
            return count;
        }

        public static string VowShortLabel(uint vowBit) => vowBit switch
        {
            VowBanControl => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0007),
            VowSingleArtifact => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0008),
            VowNoPet => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0009),
            VowTightRounds => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0010),
            _ => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0011),
        };

        public static string VowDescription(uint vowBit) => vowBit switch
        {
            VowBanControl => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0012),
            VowSingleArtifact => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0013),
            VowNoPet => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0014),
            VowTightRounds => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0015),
            _ => "",
        };

        public static string FormatVowSummary(uint vowMask)
        {
            uint valid = vowMask & VowMaskAll;
            if (valid == 0u) return UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0016);
            var parts = new List<string>(4);
            for (int i = 0; i < AllVowBits.Length; i++)
            {
                uint bit = AllVowBits[i];
                if ((valid & bit) != 0u) parts.Add(VowShortLabel(bit));
            }
            return string.Join("+", parts);
        }

        public static uint TightenRoundLimit(uint baseRounds)
        {
            if (baseRounds <= 6u) return baseRounds;
            uint scaled = (baseRounds * 7u + 9u) / 10u;
            return scaled < 6u ? 6u : scaled;
        }

        public static bool TryGetWildSceneBossInfo(uint sceneConfigId, out uint entryId, out uint dungeonConfigId, out string bossTitle)
        {
            switch (sceneConfigId)
            {
                case 9000u:
                    entryId = 401u; dungeonConfigId = 113u; bossTitle = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0017); return true;
                case 34u:
                    entryId = 402u; dungeonConfigId = 114u; bossTitle = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0018); return true;
                case 30u:
                    entryId = 403u; dungeonConfigId = 115u; bossTitle = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0019); return true;
                default:
                    entryId = 0u; dungeonConfigId = 0u; bossTitle = ""; return false;
            }
        }

        public static string WildSceneName(uint sceneConfigId) => sceneConfigId switch
        {
            9000u => UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0094),
            30u => UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0092),
            34u => UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0093),
            _ => UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0020,sceneConfigId),
        };

        /// <summary>卷三季游奇谈对应赛季显示名（对齐 SeasonRule S1–S10 权威主题名）。</summary>
        public static string SeasonDisplayName(uint seasonId) => seasonId switch
        {
            1u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0021),
            2u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0022),
            3u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0023),
            4u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0024),
            5u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0025),
            6u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0026),
            7u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0027),
            8u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0028),
            9u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0029),
            10u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0030),
            0u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0031),
            _ => UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0032,seasonId),
        };

        /// <summary>
        /// 卷三 S2–S10 赛季名片印戳缺图回退路径（优先加载 TrialJournal/Badges/ 专属印戳，未落图前平滑复用已验收的十季荣誉徽章）。
        /// </summary>
        public static bool TryGetSeasonHonorBadgeFallback(string badgeKey, out string resourcePath)
        {
            resourcePath = badgeKey switch
            {
                "badge_season_s1_trial" => "UI/SeasonHonors/honor_s1_pozhen",
                "badge_season_s2_trial" => "UI/SeasonHonors/honor_s2_xuanmai",
                "badge_season_s3_trial" => "UI/SeasonHonors/honor_s3_lihuo",
                "badge_season_s4_trial" => "UI/SeasonHonors/honor_s4_qingmu",
                "badge_season_s5_trial" => "UI/SeasonHonors/honor_s5_xuanshui",
                "badge_season_s6_trial" => "UI/SeasonHonors/honor_s6_houtu",
                "badge_season_s7_trial" => "UI/SeasonHonors/honor_s7_gengjin",
                "badge_season_s8_trial" => "UI/SeasonHonors/honor_s8_taiyin",
                "badge_season_s9_trial" => "UI/SeasonHonors/honor_s9_tianlei",
                "badge_season_s10_trial" => "UI/SeasonHonors/honor_s10_hunyuan",
                _ => null,
            };
            return !string.IsNullOrEmpty(resourcePath);
        }

        /// <summary>生成可直接投入世界/队伍/私聊频道的约战帖消息（总长严格 <= 120 字，内嵌 #TJC:card_id#）。</summary>
        public static string FormatChallengeCardChatDraft(Match.TrialChallengeCardView card, global::TrialJournalSnapshot snapshot = null)
        {
            if (card == null || card.CardId == 0ul) return "";
            var entry = FindEntry(snapshot, card.JournalEntryId);
            string title = entry != null && !string.IsNullOrEmpty(entry.DisplayName)
                ? entry.DisplayName
                : UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0033,card.JournalEntryId);
            string vowText = card.VowMask != 0u ? UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0034,FormatVowSummary(card.VowMask)) : "";
            string partyText = card.PartySize > 1u ? UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0035,card.PartySize) : UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0036);
            string text = UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0037,title,partyText,card.TotalRounds,vowText,ChallengeCardTagPrefix,card.CardId,ChallengeCardTagSuffix);
            if (text.Length > 120)
            {
                text = UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0038,title,card.TotalRounds,ChallengeCardTagPrefix,card.CardId,ChallengeCardTagSuffix);
            }
            return text;
        }

        /// <summary>从聊天消息中解析权威约战帖 card_id（格式 #TJC:&lt;uint64&gt;#）。</summary>
        public static bool TryParseChallengeCardId(string text, out ulong cardId)
        {
            cardId = 0ul;
            if (string.IsNullOrEmpty(text)) return false;
            int start = text.IndexOf(ChallengeCardTagPrefix, StringComparison.Ordinal);
            if (start < 0) return false;
            int numStart = start + ChallengeCardTagPrefix.Length;
            int end = text.IndexOf(ChallengeCardTagSuffix, numStart, StringComparison.Ordinal);
            if (end <= numStart) return false;
            string slice = text.Substring(numStart, end - numStart);
            return ulong.TryParse(slice, NumberStyles.None, CultureInfo.InvariantCulture, out cardId) && cardId != 0ul;
        }

        /// <summary>移除展示正文中的 #TJC:card_id# 协议标记，保留可读邀请文案。</summary>
        public static string StripChallengeCardTag(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int start = text.IndexOf(ChallengeCardTagPrefix, StringComparison.Ordinal);
            if (start < 0) return text;
            int end = text.IndexOf(ChallengeCardTagSuffix, start + ChallengeCardTagPrefix.Length, StringComparison.Ordinal);
            if (end < 0) return text;
            string before = text.Substring(0, start).TrimEnd();
            string after = text.Substring(end + ChallengeCardTagSuffix.Length).TrimStart();
            if (before.Length == 0) return after;
            if (after.Length == 0) return before;
            return before + " " + after;
        }

        public const uint BoundReforgeSandItemId = 3403u;
        public const uint BoundArtifactVoucherItemId = 3404u;

        public static string LegacyRecordOnlyHint => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0039);

        /// <summary>将服务端 trial_journal_error 与通用错误码转换为中文提示（禁止手写数字）。</summary>
        public static string DescribeTip(uint tipId) => tipId switch
        {
            (uint)trial_journal_error.KTrialJournalUnavailable => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0040),
            (uint)trial_journal_error.KTrialJournalFrozen => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0041),
            (uint)trial_journal_error.KTrialJournalInBattle => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0042),
            (uint)trial_journal_error.KTrialJournalMilestoneNotFound => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0043),
            (uint)trial_journal_error.KTrialJournalMilestoneNotReached => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0044),
            (uint)trial_journal_error.KTrialJournalMilestoneAlreadyClaimed => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0045),
            (uint)trial_journal_error.KTrialJournalBagFull => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0046),
            (uint)trial_journal_error.KTrialJournalVoucherNotEnough => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0047),
            (uint)trial_journal_error.KTrialJournalArtifactInvalid => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0048),
            (uint)common_error.KRateLimitExceeded => UiText.Get(UiTextIds.GAME_AFKPASS_0028),
            (uint)common_error.KServiceUnavailable => UiText.Get(UiTextIds.GAME_AFKPASS_0029),
            (uint)common_error.KInvalidParameter => UiText.Get(UiTextIds.GAME_APPEARANCE_0111),
            _ => UiText.Format(UiTextIds.GAME_APPEARANCE_0112,tipId),
        };

        /// <summary>战法印槽位短标签（1=通，2=守，3=巧，4=速）。</summary>
        public static string SealSlotLabel(uint sealSlotKind) => sealSlotKind switch
        {
            1u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0049),
            2u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0050),
            3u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0051),
            4u => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0052),
            _ => UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0053),
        };

        /// <summary>查找指定卷册视图。</summary>
        public static global::TrialJournalChapterView FindChapter(global::TrialJournalSnapshot snapshot, uint chapterId)
        {
            if (snapshot?.Chapters == null) return null;
            for (int i = 0; i < snapshot.Chapters.Count; i++)
            {
                var chapter = snapshot.Chapters[i];
                if (chapter != null && chapter.ChapterId == chapterId) return chapter;
            }
            return null;
        }

        /// <summary>按 entry_id 查找关卡格视图。</summary>
        public static global::TrialJournalEntryView FindEntry(global::TrialJournalSnapshot snapshot, uint entryId)
        {
            if (snapshot?.Chapters == null || entryId == 0) return null;
            for (int c = 0; c < snapshot.Chapters.Count; c++)
            {
                var entries = snapshot.Chapters[c]?.Entries;
                if (entries == null) continue;
                for (int i = 0; i < entries.Count; i++)
                {
                    var entry = entries[i];
                    if (entry != null && entry.EntryId == entryId) return entry;
                }
            }
            return null;
        }

        /// <summary>按 milestone_id 查找里程碑视图。</summary>
        public static global::TrialJournalMilestoneView FindMilestone(global::TrialJournalSnapshot snapshot, uint milestoneId)
        {
            if (snapshot?.Milestones == null || milestoneId == 0) return null;
            for (int i = 0; i < snapshot.Milestones.Count; i++)
            {
                var m = snapshot.Milestones[i];
                if (m != null && m.MilestoneId == milestoneId) return m;
            }
            return null;
        }

        /// <summary>筛选某卷册对应的里程碑（chapterId == 0 返回全部）。</summary>
        public static List<global::TrialJournalMilestoneView> FilterMilestones(
            global::TrialJournalSnapshot snapshot,
            uint scopeChapterId = ScopeAllPermanent)
        {
            var result = new List<global::TrialJournalMilestoneView>();
            if (snapshot?.Milestones == null) return result;
            for (int i = 0; i < snapshot.Milestones.Count; i++)
            {
                var m = snapshot.Milestones[i];
                if (m == null) continue;
                if (scopeChapterId == ScopeAllPermanent || m.ScopeChapterId == scopeChapterId)
                    result.Add(m);
            }
            return result;
        }

        /// <summary>统计当前可立即领取的里程碑数量（用于页签红点与总览提醒）。</summary>
        public static int CountClaimableMilestones(
            global::TrialJournalSnapshot snapshot,
            uint scopeChapterId = ScopeAllPermanent)
        {
            if (snapshot?.Milestones == null) return 0;
            int count = 0;
            for (int i = 0; i < snapshot.Milestones.Count; i++)
            {
                var m = snapshot.Milestones[i];
                if (m == null || !m.Claimable) continue;
                if (scopeChapterId == ScopeAllPermanent || m.ScopeChapterId == scopeChapterId)
                    count++;
            }
            return count;
        }

        /// <summary>是否有可兑换的自用法宝拓印且存在可选项。</summary>
        public static bool CanRedeemAnyArtifact(global::TrialJournalSnapshot snapshot)
        {
            return snapshot != null
                && snapshot.Available
                && snapshot.CanOperate
                && snapshot.VoucherBalance > 0
                && snapshot.RedeemableArtifacts != null
                && snapshot.RedeemableArtifacts.Count > 0;
        }

        /// <summary>
        /// 汇总单人破阵的轻量阵容快照文案（宠 + 至多 2 法宝 + 赛季印）。
        /// 名称解析由调用方按表 ID 现查（禁止长期缓存表行引用）。
        /// </summary>
        public static string FormatSoloLoadoutSummary(
            global::TrialJournalLoadoutSnapshot loadout,
            Func<uint, string> petNameLookup = null,
            Func<uint, string> artifactNameLookup = null,
            Func<uint, string> seasonSealNameLookup = null)
        {
            if (loadout == null) return "";
            var sb = new StringBuilder(64);
            if (loadout.PetTableId != 0)
            {
                string petName = ResolveName(petNameLookup, loadout.PetTableId, UiText.Format(UiTextIds.GAME_CORELOOP_0389,loadout.PetTableId));
                sb.Append(UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0054)).Append(petName);
            }
            if (loadout.ArtifactEffectIds != null && loadout.ArtifactEffectIds.Count > 0)
            {
                if (sb.Length > 0) sb.Append("  |  ");
                sb.Append(UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0055));
                for (int i = 0; i < loadout.ArtifactEffectIds.Count; i++)
                {
                    if (i > 0) sb.Append(" / ");
                    uint effectId = loadout.ArtifactEffectIds[i];
                    sb.Append(ResolveName(artifactNameLookup, effectId, UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0056,effectId)));
                }
            }
            if (loadout.SeasonSealId != 0)
            {
                if (sb.Length > 0) sb.Append("  |  ");
                string sealName = ResolveName(seasonSealNameLookup, loadout.SeasonSealId, UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0057,loadout.SeasonSealId));
                sb.Append(UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0058)).Append(sealName);
            }
            return sb.ToString();
        }

        /// <summary>汇总好友合战最佳纪录文案（回合数 + 人数 + 同行队友名）。</summary>
        public static string FormatCoopSummary(global::TrialJournalCoopRecord coop)
        {
            if (coop == null || coop.BestRounds == 0) return "";
            var sb = new StringBuilder(64);
            sb.Append(UiText.Format(UiTextIds.UI_CORELOOP_0312, coop.BestRounds));
            if (coop.PartySize > 0) sb.Append(" · ").Append(UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0060, coop.PartySize));
            if (coop.TeammateNames != null && coop.TeammateNames.Count > 0)
                sb.Append(UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0061, string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR), coop.TeammateNames)));
            return sb.ToString();
        }

        /// <summary>收集当前已通过权威里程碑解锁的留灯院评语/跋文。</summary>
        public static List<TrialJournalCommentary> CollectUnlockedCommentaries(global::TrialJournalSnapshot snapshot)
        {
            var result = new List<TrialJournalCommentary>();
            if (snapshot?.Milestones == null) return result;
            for (int i = 0; i < snapshot.Milestones.Count; i++)
            {
                var m = snapshot.Milestones[i];
                if (m == null || !m.Claimed || string.IsNullOrWhiteSpace(m.CommentaryTitle)) continue;
                result.Add(new TrialJournalCommentary(m.MilestoneId, m.CommentaryKey, m.CommentaryTitle, m.CommentaryBody));
            }
            return result;
        }

        /// <summary>查找跨永久卷宗师形象里程碑（scope_chapter_id == 0 且带专属形象奖励，即 M901 五行宗师）。</summary>
        public static global::TrialJournalMilestoneView FindGrandmasterMilestone(global::TrialJournalSnapshot snapshot)
        {
            if (snapshot?.Milestones == null) return null;
            for (int i = 0; i < snapshot.Milestones.Count; i++)
            {
                var m = snapshot.Milestones[i];
                if (m != null && m.ScopeChapterId == ScopeAllPermanent && !string.IsNullOrEmpty(m.GrantAppearanceId))
                    return m;
            }
            return null;
        }

        /// <summary>
        /// 解析 TrialJournalEntry.jump_target 为结构化挑战入口（覆盖卷一/卷二/卷三全部 11 格）。
        /// </summary>
        public static bool TryParseJumpTarget(string jumpTarget, out TrialJumpTarget target)
        {
            target = default;
            if (string.IsNullOrWhiteSpace(jumpTarget)) return false;
            string raw = jumpTarget.Trim();
            switch (raw)
            {
                case "boss_trial:normal:rejuvenation":
                    target = new TrialJumpTarget(TrialJumpKind.BossTrial, 101u, 1u, "rejuvenation", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0062));
                    return true;
                case "boss_trial:hard:rejuvenation":
                    target = new TrialJumpTarget(TrialJumpKind.BossTrial, 102u, 2u, "rejuvenation", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0063));
                    return true;
                case "boss_trial:normal:bulwark":
                    target = new TrialJumpTarget(TrialJumpKind.BossTrial, 103u, 1u, "bulwark", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0062));
                    return true;
                case "boss_trial:hard:bulwark":
                    target = new TrialJumpTarget(TrialJumpKind.BossTrial, 104u, 2u, "bulwark", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0063));
                    return true;
                case "boss_trial:normal:barrier":
                    target = new TrialJumpTarget(TrialJumpKind.BossTrial, 105u, 1u, "barrier", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0062));
                    return true;
                case "boss_trial:hard:barrier":
                    target = new TrialJumpTarget(TrialJumpKind.BossTrial, 106u, 2u, "barrier", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0063));
                    return true;
                case "boss_trial:normal:venom":
                    target = new TrialJumpTarget(TrialJumpKind.BossTrial, 107u, 1u, "venom", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0062));
                    return true;
                case "boss_trial:hard:venom":
                    target = new TrialJumpTarget(TrialJumpKind.BossTrial, 108u, 2u, "venom", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0063));
                    return true;
                case "boss_trial:hard:dual_guard":
                    target = new TrialJumpTarget(TrialJumpKind.BossTrial, 112u, 2u, "dual_guard", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0064));
                    return true;
                case "boss_trial:normal:rescue":
                    target = new TrialJumpTarget(TrialJumpKind.BossTrial, 109u, 1u, "rescue", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0062));
                    return true;
                case "boss_trial:wild:wind":
                    target = new TrialJumpTarget(TrialJumpKind.BossTrial, 113u, 1u, "wild_wind", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0065), 9000u);
                    return true;
                case "boss_trial:wild:bell":
                    target = new TrialJumpTarget(TrialJumpKind.BossTrial, 114u, 1u, "wild_bell", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0066), 34u);
                    return true;
                case "boss_trial:wild:tide":
                    target = new TrialJumpTarget(TrialJumpKind.BossTrial, 115u, 1u, "wild_tide", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0067), 30u);
                    return true;
            }
            const string polarityPrefix = "polarity_5v5:";
            if (raw.StartsWith(polarityPrefix, StringComparison.Ordinal)
                && uint.TryParse(raw.Substring(polarityPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out uint polarityDungeon)
                && polarityDungeon != 0)
            {
                target = new TrialJumpTarget(TrialJumpKind.Polarity5v5, polarityDungeon, 0u, "polarity_5v5", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0068));
                return true;
            }
            const string rankedPrefix = "ranked_pvp:";
            if (raw.StartsWith(rankedPrefix, StringComparison.Ordinal)
                && uint.TryParse(raw.Substring(rankedPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out uint rankedDungeon)
                && rankedDungeon != 0)
            {
                target = new TrialJumpTarget(TrialJumpKind.RankedPvp, rankedDungeon, 0u, "ranked_pvp", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0069));
                return true;
            }
            return false;
        }

        /// <summary>
        /// 按关卡格 ID 返回对应的首领与护卫怪物表 ID（供 UI 层调用 BattleArtCatalog.LoadMonsterPortrait 复用宝宝立绘）。
        /// PVP 关卡格无怪物立绘时返回 false。
        /// </summary>
        public static bool TryGetEntryMonsterIds(uint entryId, out uint bossMonsterId, out uint guardMonsterId)
        {
            switch (entryId)
            {
                case 101u:
                case 103u:
                    bossMonsterId = 101u;
                    guardMonsterId = 102u;
                    return true;
                // 护卫救援（各季同一副本 109）用独立怪物行 117/118（外观同 101/102），数值按入场等级缩放，不分普通与困难。
                case 301u:
                case 3021u:
                case 3031u:
                case 3041u:
                case 3051u:
                case 3061u:
                case 3071u:
                case 3081u:
                case 3091u:
                case 3101u:
                    bossMonsterId = 117u;
                    guardMonsterId = 118u;
                    return true;
                case 102u:
                case 104u:
                    bossMonsterId = 101u;
                    guardMonsterId = 103u;
                    return true;
                case 105u:
                    bossMonsterId = 101u;
                    guardMonsterId = 102u;
                    return true;
                case 201u:
                case 203u:
                    bossMonsterId = 104u;
                    guardMonsterId = 105u;
                    return true;
                case 202u:
                case 204u:
                    bossMonsterId = 106u;
                    guardMonsterId = 107u;
                    return true;
                case 401u:
                    bossMonsterId = 111u;
                    guardMonsterId = 112u;
                    return true;
                case 402u:
                    bossMonsterId = 113u;
                    guardMonsterId = 114u;
                    return true;
                case 403u:
                    bossMonsterId = 115u;
                    guardMonsterId = 116u;
                    return true;
                default:
                    bossMonsterId = 0u;
                    guardMonsterId = 0u;
                    return false;
            }
        }

        /// <summary>返回关卡格关联的全部核心护卫怪物表 ID（105 双卫同阵返回 [102, 103]，其余单卫返回 1 项，PVP 返回空）。</summary>
        public static IReadOnlyList<uint> GetEntryGuardMonsterIds(uint entryId)
        {
            if (entryId == 105u) return new[] { 102u, 103u };
            return TryGetEntryMonsterIds(entryId, out _, out uint guardId) && guardId != 0u
                ? new[] { guardId }
                : Array.Empty<uint>();
        }

        /// <summary>
        /// 汇总战斗结算面板的试炼志单行提示（首次点亮战法印与刷新单人/合战回合纪录）。
        /// 非试炼志对局或无新增亮点时返回空串。
        /// </summary>
        public static string FormatBattleResultSummary(
            global::PlayerBattleResult result,
            global::TrialJournalSnapshot snapshot = null)
        {
            if (result == null || result.TrialJournalEntryId == 0) return "";
            var sb = new StringBuilder(96);
            if (result.TrialNewlyLitSealIds != null && result.TrialNewlyLitSealIds.Count > 0)
            {
                var entry = FindEntry(snapshot, result.TrialJournalEntryId);
                var titles = new List<string>();
                foreach (uint sealId in result.TrialNewlyLitSealIds)
                {
                    string title = FindSealTitle(entry, sealId);
                    titles.Add(string.IsNullOrEmpty(title) ? UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0071,sealId) : title);
                }
                sb.Append(UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0070, string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR), titles)));
            }
            if (result.TrialNewSoloBest)
            {
                if (sb.Length > 0) sb.Append("  ·  ");
                sb.Append(FormatNewRecord(UiTextIds.GAME_TRIALJOURNAL_0072, result.TotalRounds));
            }
            if (result.TrialNewCoopBest)
            {
                if (sb.Length > 0) sb.Append("  ·  ");
                sb.Append(FormatNewRecord(UiTextIds.GAME_TRIALJOURNAL_0074, result.TotalRounds));
            }
            if (result.TrialNewVowBest && result.TrialVowMask != 0u)
            {
                if (sb.Length > 0) sb.Append("  ·  ");
                sb.Append(UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0075, FormatVowSummary(result.TrialVowMask)));
            }
            else if (result.TrialVowMask != 0u)
            {
                if (sb.Length > 0) sb.Append("  ·  ");
                sb.Append(UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0076)).Append(FormatVowSummary(result.TrialVowMask));
            }
            return sb.ToString();
        }

        private static string FormatNewRecord(uint titleId, uint rounds)
            => rounds == 0 ? UiText.Get(titleId)
                : UiText.Format(UiTextIds.COMMON_NAME_NOTE_FMT, UiText.Get(titleId), UiText.Format(UiTextIds.UI_CORELOOP_0312, rounds));

        private static string FindSealTitle(global::TrialJournalEntryView entry, uint sealId)
        {
            if (entry?.Seals == null) return "";
            for (int i = 0; i < entry.Seals.Count; i++)
            {
                var seal = entry.Seals[i];
                if (seal != null && seal.SealId == sealId) return seal.Title ?? "";
            }
            return "";
        }

        private static string ResolveName(Func<uint, string> lookup, uint id, string fallback)
        {
            if (lookup == null) return fallback;
            string name = lookup(id);
            return string.IsNullOrWhiteSpace(name) ? fallback : name;
        }
    }
}
