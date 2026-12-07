using System.Collections.Generic;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.UI.Ugui;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Battle
{
    /// <summary>
    /// 战前每方 3 Ban 纯 C# 领域逻辑与切片资源单测：
    /// 覆盖 4 页签分组、常用 3 禁持久化及跨赛季自动求交集过滤、提名上限、同队票数统计、禁招查表与切磋规则摘要。
    /// </summary>
    public sealed class BattleSkillBanTests
    {
        [Test]
        public void PreferenceStore_RoundTrip_FiltersExpiredSeasonSkillsAndCapsAtMaxSlots()
        {
            var mem = new Dictionary<string, string>();
            BattleSkillBanModels.PreferenceStore.Save(
                1001ul,
                new uint[] { 10020u, 15001u, 10038u, 10020u, 10040u },
                (k, v) => mem[k] = v);

            // 模拟切到 S2 后 15001 已不在服务端候选池中
            var s2Candidates = new uint[] { 10020u, 10038u, 10040u, 15101u };
            var loaded = BattleSkillBanModels.PreferenceStore.LoadFiltered(
                1001ul, s2Candidates, 3u, k => mem.TryGetValue(k, out string v) ? v : string.Empty);

            Assert.That(loaded, Is.EqualTo(new[] { 10020u, 10038u, 10040u }));

            // 其他账号隔离
            var other = BattleSkillBanModels.PreferenceStore.LoadFiltered(
                2002ul, s2Candidates, 3u, k => mem.TryGetValue(k, out string v) ? v : string.Empty);
            Assert.That(other, Is.Empty);
        }

        [Test]
        public void GroupCandidatesByCategory_SplitsFourTabsAndSkipsExempt()
        {
            var candidates = new uint[] { 10002u, 10020u, 10003u, 10040u, 11013u, 10020u };
            uint Lookup(uint id) => id switch
            {
                10002u => 0u, // 基础豁免
                10020u => 1u, // 控场
                10003u => 2u, // 输出
                10040u => 3u, // 辅助
                11013u => 4u, // 灵宠
                _ => 0u,
            };

            var grouped = BattleSkillBanModels.GroupCandidatesByCategory(candidates, Lookup);
            Assert.That(grouped.Length, Is.EqualTo(4));
            Assert.That(grouped[0], Is.EqualTo(new[] { 10020u }));
            Assert.That(grouped[1], Is.EqualTo(new[] { 10003u }));
            Assert.That(grouped[2], Is.EqualTo(new[] { 10040u }));
            Assert.That(grouped[3], Is.EqualTo(new[] { 11013u }));
        }

        [Test]
        public void ToggleNomination_EnforcesSlotLimitAndRemovesExisting()
        {
            var list = new List<uint>();
            Assert.That(BattleSkillBanModels.ToggleNomination(list, 10020u, 3u), Is.True);
            Assert.That(BattleSkillBanModels.ToggleNomination(list, 10023u, 3u), Is.True);
            Assert.That(BattleSkillBanModels.ToggleNomination(list, 10038u, 3u), Is.True);
            Assert.That(BattleSkillBanModels.ToggleNomination(list, 10040u, 3u), Is.False);
            Assert.That(list, Is.EqualTo(new[] { 10020u, 10023u, 10038u }));

            // 取消已选后可再加入新提名
            Assert.That(BattleSkillBanModels.ToggleNomination(list, 10023u, 3u), Is.True);
            Assert.That(BattleSkillBanModels.ToggleNomination(list, 10040u, 3u), Is.True);
            Assert.That(list, Is.EqualTo(new[] { 10020u, 10038u, 10040u }));
        }

        [Test]
        public void BannedLookup_VoteCount_AndCustomDuelSummary()
        {
            var state = new BattleStateS2C();
            state.BannedSkillIds.Add(10020u);
            state.BannedSkillIds.Add(10038u);
            Assert.That(BattleSkillBanModels.IsSkillBanned(state, 10020u), Is.True);
            Assert.That(BattleSkillBanModels.IsSkillBanned(state, 10002u), Is.False);

            var prep = new BattlePrepState { Active = true, SkillBanSlotsPerTeam = 3u };
            var p1 = new BattlePrepPlayerState { PlayerId = 1ul, TeamIndex = 0u };
            p1.NominatedBanSkillIds.Add(10020u);
            p1.NominatedBanSkillIds.Add(10038u);
            var p2 = new BattlePrepPlayerState { PlayerId = 2ul, TeamIndex = 0u };
            p2.NominatedBanSkillIds.Add(10020u);
            prep.TeamStates.Add(p1);
            prep.TeamStates.Add(p2);

            Assert.That(BattleSkillBanModels.CountTeamVotes(prep, 10020u), Is.EqualTo(2));
            Assert.That(BattleSkillBanModels.CountTeamVotes(prep, 10038u), Is.EqualTo(1));
            Assert.That(BattleSkillBanModels.CountTeamVotes(prep, 10040u), Is.EqualTo(0));

            string summary = BattleSkillBanModels.FormatTeamBansSummary(
                new uint[] { 10020u }, new uint[] { 10038u }, id => $"技{id}");
            Assert.That(summary, Is.EqualTo("A队禁：技10020  |  B队禁：技10038"));

            var duelRules = new global::CustomDuelRules
            {
                UseFreePreset = false,
                SkillBanSlotsPerTeam = 3u,
                AllowPublicSpectate = true,
            };
            Assert.That(WuxingExpansionModels.FormatCustomDuelRulesSummary(duelRules), Does.Contain("每方 3 禁招"));
        }

        [Test]
        public void AllThirteenBattlePrepSkillBanV1AndV2SlicesAndMetasExistInResources()
        {
            string root = System.IO.Path.Combine(
                System.IO.Directory.GetCurrentDirectory(),
                "Assets", "Resources", "UI", "Ugui", "BattlePrepSkillBan");
            string[] expectedSlices =
            {
                "prep_ban_slot_empty",
                "prep_ban_slot_filled",
                "prep_ban_candidate_normal",
                "prep_ban_candidate_selected",
                "prep_ban_tab_active",
                "prep_ban_tab_inactive",
                "skill_banned_stamp",
                "battle_ban_strip_bg",
                "prep_protect_slot_empty",
                "prep_protect_slot_filled",
                "skill_protected_badge",
                "battle_ban_reveal_banner_bg",
                "prep_teammate_equipped_tag",
            };
            Assert.That(SeasonEconomyUiArt.BattlePrepSkillBanRoot, Is.EqualTo("UI/Ugui/BattlePrepSkillBan/"));
            for (int i = 0; i < expectedSlices.Length; i++)
            {
                string pngPath = System.IO.Path.Combine(root, expectedSlices[i] + ".png");
                string metaPath = pngPath + ".meta";
                Assert.That(System.IO.File.Exists(pngPath), Is.True, $"缺少切片 PNG: {pngPath}");
                Assert.That(System.IO.File.Exists(metaPath), Is.True, $"缺少切片 META: {metaPath}");
                byte[] header = new byte[4];
                using (var fs = System.IO.File.OpenRead(pngPath))
                {
                    Assert.That(fs.Read(header, 0, 4), Is.EqualTo(4));
                }
                Assert.That(header, Is.EqualTo(new byte[] { 0x89, 0x50, 0x4E, 0x47 }), $"非合法 PNG 文件头: {pngPath}");
            }
        }

        [Test]
        public void SkillBanV2_ProtectConflictAutoSwap_TeammateTag_CounteredAndDoubleBanSummary()
        {
            var bans = new List<uint> { 10020u, 10038u };
            var (prot1, bansChanged1) = BattleSkillBanModels.ToggleProtectNomination(bans, 0u, 10020u);
            Assert.That(prot1, Is.EqualTo(10020u));
            Assert.That(bansChanged1, Is.True);
            Assert.That(bans, Is.EqualTo(new[] { 10038u }));

            // 再点一次已护招技能取消护招
            var (prot2, bansChanged2) = BattleSkillBanModels.ToggleProtectNomination(bans, prot1, 10020u);
            Assert.That(prot2, Is.EqualTo(0u));
            Assert.That(bansChanged2, Is.False);

            // 禁招模式下点选当前护招自动清空护招并入禁
            var (ok, protAfterBan, protChanged) = BattleSkillBanModels.ToggleBanWithProtectClear(bans, 10040u, 10040u, 3u);
            Assert.That(ok, Is.True);
            Assert.That(protAfterBan, Is.EqualTo(0u));
            Assert.That(protChanged, Is.True);
            Assert.That(bans, Is.EqualTo(new[] { 10038u, 10040u }));

            // 护招偏好持久化跳过与预填禁招冲突或退季的技能
            var mem = new Dictionary<string, string>();
            BattleSkillBanModels.PreferenceStore.SaveProtected(1001ul, 10040u, (k, v) => mem[k] = v);
            Assert.That(BattleSkillBanModels.PreferenceStore.LoadProtectedFiltered(
                1001ul, new[] { 10020u, 10040u }, new[] { 10040u },
                k => mem.TryGetValue(k, out string v) ? v : string.Empty), Is.EqualTo(0u));
            Assert.That(BattleSkillBanModels.PreferenceStore.LoadProtectedFiltered(
                1001ul, new[] { 10020u, 10040u }, new[] { 10020u },
                k => mem.TryGetValue(k, out string v) ? v : string.Empty), Is.EqualTo(10040u));

            // 队友已带与护招票数
            var prep = new BattlePrepState { Active = true, SkillBanSlotsPerTeam = 3u, SkillProtectSlotsPerTeam = 1u };
            prep.TeammateEquippedSkillIds.Add(10023u);
            prep.TeamStates.Add(new BattlePrepPlayerState { PlayerId = 1ul, NominatedProtectSkillId = 10040u });
            prep.TeamStates.Add(new BattlePrepPlayerState { PlayerId = 2ul, NominatedProtectSkillId = 10040u });
            Assert.That(BattleSkillBanModels.IsTeammateEquipped(prep, 10023u), Is.True);
            Assert.That(BattleSkillBanModels.IsTeammateEquipped(prep, 10020u), Is.False);
            Assert.That(BattleSkillBanModels.CountTeamProtectVotes(prep, 10040u), Is.EqualTo(2));

            // 破禁化解与双边同禁汇总
            var state = new BattleStateS2C
            {
                TeamAProtectedSkillId = 10040u,
                TeamBProtectedSkillId = 10020u,
            };
            state.TeamABannedSkillIds.Add(10020u);
            state.TeamABannedSkillIds.Add(10038u);
            state.TeamBBannedSkillIds.Add(10038u);
            state.TeamBBannedSkillIds.Add(10040u);
            state.BannedSkillIds.Add(10038u);
            state.CounteredBanSkillIds.Add(10020u);
            state.CounteredBanSkillIds.Add(10040u);

            Assert.That(BattleSkillBanModels.HasAnyBanOrProtectReveal(state), Is.True);
            Assert.That(BattleSkillBanModels.IsSkillCountered(state, 10020u), Is.True);
            Assert.That(BattleSkillBanModels.IsDoubleBanned(state, 10038u), Is.True);
            Assert.That(BattleSkillBanModels.IsDoubleBanned(state, 10020u), Is.False);
            string fullSummary = BattleSkillBanModels.FormatTeamBansSummary(state, id => $"技{id}");
            Assert.That(fullSummary, Does.Contain("护：技10040"));
            Assert.That(fullSummary, Does.Contain("护：技10020"));
            Assert.That(fullSummary, Does.Contain("破禁化解：技10020、技10040"));
            Assert.That(fullSummary, Does.Contain("双边同禁：技10038"));
        }

        [Test]
        public void SkillClone_PrepVoteToggle_TeamCount_RevealSummary_AndCustomDuelSummary()
        {
            // 多槽位切换与上限校验
            var multi = new List<uint>();
            Assert.That(BattleSkillBanModels.ToggleCloneNomination(multi, 10002u, 2u), Is.True);
            Assert.That(BattleSkillBanModels.ToggleCloneNomination(multi, 10003u, 2u), Is.True);
            Assert.That(BattleSkillBanModels.ToggleCloneNomination(multi, 10020u, 2u), Is.False);
            Assert.That(BattleSkillBanModels.ToggleCloneNomination(multi, 10002u, 2u), Is.True);
            Assert.That(BattleSkillBanModels.ToggleCloneNomination(multi, 10020u, 2u), Is.True);
            Assert.That(multi, Is.EqualTo(new[] { 10003u, 10020u }));

            // 单槽位（万法归一）点新技能直接替换
            var single = new List<uint>();
            Assert.That(BattleSkillBanModels.ToggleCloneNomination(single, 10002u, 1u), Is.True);
            Assert.That(BattleSkillBanModels.ToggleCloneNomination(single, 10003u, 1u), Is.True);
            Assert.That(single, Is.EqualTo(new[] { 10003u }));

            var prep = new BattlePrepState
            {
                Active = true,
                SkillCloneRule = SkillCloneRuleKind.SkillCloneTeamSplit,
                CloneVoteSlotsPerPlayer = 2u,
            };
            prep.CloneCandidateSkillIds.Add(10002u);
            prep.CloneCandidateSkillIds.Add(10003u);
            var p1 = new BattlePrepPlayerState { PlayerId = 1ul };
            p1.NominatedCloneSkillIds.Add(10002u);
            var p2 = new BattlePrepPlayerState { PlayerId = 2ul };
            p2.NominatedCloneSkillIds.Add(10002u);
            p2.NominatedCloneSkillIds.Add(10003u);
            prep.TeamStates.Add(p1);
            prep.TeamStates.Add(p2);

            Assert.That(BattleSkillBanModels.HasSkillClonePrep(prep), Is.True);
            Assert.That(BattleSkillBanModels.CountTeamCloneVotes(prep, 10002u), Is.EqualTo(2));
            Assert.That(BattleSkillBanModels.CountTeamCloneVotes(prep, 10003u), Is.EqualTo(1));

            var state = new BattleStateS2C { SkillCloneRule = SkillCloneRuleKind.SkillCloneTeamSplit };
            state.TeamAClonedSkillIds.Add(10002u);
            state.TeamBClonedSkillIds.Add(10003u);
            state.ClonedSkillIds.Add(10002u);
            state.ClonedSkillIds.Add(10003u);
            Assert.That(BattleSkillBanModels.HasSkillCloneReveal(state), Is.True);
            string reveal = BattleSkillBanModels.FormatCloneRevealSummary(state, id => $"技{id}");
            Assert.That(reveal, Does.Contain("暗弈共池"));
            Assert.That(reveal, Does.Contain("技10002"));
            Assert.That(reveal, Does.Contain("技10003"));

            var duelRules = new global::CustomDuelRules
            {
                UseFreePreset = true,
                SkillCloneRule = SkillCloneRuleKind.SkillCloneSingleSkill,
            };
            Assert.That(WuxingExpansionModels.FormatCustomDuelRulesSummary(duelRules), Does.Contain("技能克隆·万法归一"));
        }
    }
}
