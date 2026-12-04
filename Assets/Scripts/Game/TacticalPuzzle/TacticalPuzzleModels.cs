using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.TacticalPuzzle
{
    /// <summary>
    /// 万象残局坊 V1 纯 C# 规则、展示文案与聊天卡片协议模型（零 UnityEngine 依赖，EditMode 可直接单测）。
    /// 所有数值上限与白名单严格对齐服务端 C++ tactical_puzzle_rules.h / Go internal/puzzle/spec.go / Java TacticalPuzzleRules。
    /// </summary>
    public static class TacticalPuzzleModels
    {
        public const uint DungeonConfigId = 314u;
        public const uint PlayModeId = 475u;
        public const uint BossTrialKind = 10u;

        public const int MaxPuzzlesPerAuthor = 10;
        public const int MinTitleRunes = 4;
        public const int MaxTitleRunes = 20;
        public const int MaxHintRunes = 40;
        public const uint ValidTagMask = 0x3Fu; // 6 bits
        public const int MaxTagsSelected = 2;

        public const uint MinRoundLimit = 1u;
        public const uint MaxRoundLimit = 6u;
        public const uint MinPlayerHpPct = 15u;
        public const uint MaxPlayerHpPct = 100u;
        public const uint MinPlayerMpPct = 20u;
        public const uint MaxPlayerMpPct = 100u;
        public const uint MaxPlayerShieldPct = 50u;
        public const uint MaxPlayerDebuffKind = 3u;

        public const int MinEnemies = 1;
        public const int MaxEnemies = 3;
        public const uint MinEnemyHpPct = 10u;
        public const uint MaxEnemyHpPct = 150u;
        public const uint MaxEnemyShieldPct = 60u;
        public const int MinEnemySpeedDeltaPct = -30;
        public const int MaxEnemySpeedDeltaPct = 30;
        public const uint MaxEnemyBuffKind = 4u;

        public const string ChatCardPrefix = "#PUZ:";
        public const string ChatCardSuffix = "#";

        public static readonly uint[] CharacterPresetIds = { 101u, 102u, 103u };
        public static readonly uint[] PetPresetIds = { 0u, 201u, 202u, 203u };
        public static readonly uint[] FormationIds = { 0u, 1u, 2u, 3u, 4u, 5u };
        public static readonly uint[] MonsterIds = { 311u, 312u, 313u, 314u, 315u, 316u };
        public static readonly TournamentLeylineElement[] LeylineElements =
        {
            TournamentLeylineElement.TournamentLeylineUnspecified,
            TournamentLeylineElement.TournamentLeylineMetal,
            TournamentLeylineElement.TournamentLeylineWood,
            TournamentLeylineElement.TournamentLeylineWater,
            TournamentLeylineElement.TournamentLeylineFire,
            TournamentLeylineElement.TournamentLeylineEarth,
        };

        public static List<uint> GetAvailableBanSkills(uint charPresetId, uint petPresetId)
        {
            var result = new List<uint>();
            void AddRange(params uint[] ids)
            {
                for (int i = 0; i < ids.Length; i++)
                {
                    if (!result.Contains(ids[i])) result.Add(ids[i]);
                }
            }
            switch (charPresetId)
            {
                case 101u: AddRange(10002u, 10039u, 10025u, 10035u); break;
                case 102u: AddRange(10006u, 10020u, 10034u, 10041u); break;
                case 103u: AddRange(10010u, 10033u, 10040u, 10026u); break;
            }
            switch (petPresetId)
            {
                case 201u: AddRange(10002u, 10018u, 10016u, 13005u); break;
                case 202u: AddRange(10006u, 10019u, 10034u, 13006u); break;
                case 203u: AddRange(10014u, 10010u, 11006u, 11005u); break;
            }
            return result;
        }

        public static bool IsAllowedPresetSkill(uint charPresetId, uint petPresetId, uint skillId)
        {
            if (skillId == 0u) return true;
            return GetAvailableBanSkills(charPresetId, petPresetId).Contains(skillId);
        }

        public static string LeylineName(TournamentLeylineElement elem)
        {
            return elem switch
            {
                TournamentLeylineElement.TournamentLeylineMetal => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0013),
                TournamentLeylineElement.TournamentLeylineWood => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0014),
                TournamentLeylineElement.TournamentLeylineWater => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0015),
                TournamentLeylineElement.TournamentLeylineFire => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0016),
                TournamentLeylineElement.TournamentLeylineEarth => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0017),
                _ => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0018),
            };
        }

        public static string PresetSkillName(uint skillId)
        {
            return skillId switch
            {
                0u => UiText.Get(UiTextIds.UI_TACTICALPUZZLE_0072),
                10002u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0019),
                10006u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0020),
                10010u => UiText.Get(UiTextIds.UI_ATTRIBUTE_0126),
                10014u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0021),
                10016u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0022),
                10018u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0023),
                10019u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0024),
                10020u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0025),
                10025u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0026),
                10026u => UiText.Get(UiTextIds.GAME_CORELOOP_0360),
                10033u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0027),
                10034u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0028),
                10035u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0029),
                10039u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0030),
                10040u => UiText.Get(UiTextIds.UI_ATTRIBUTE_0125),
                10041u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0031),
                11005u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0032),
                11006u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0033),
                13005u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0034),
                13006u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0035),
                _ => UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0036,skillId),
            };
        }

        private static readonly UiLocalizationCache<string[]> __TagNamesLocCache = new UiLocalizationCache<string[]>(() => new string[] {
            UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0037),
            UiText.Get(UiTextIds.GAME_BATTLE_0165),
            UiText.Get(UiTextIds.GAME_RANKED_0033),
            UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0038),
            UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0039),
            UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0040),
        });
        public static string[] TagNames => __TagNamesLocCache.Value;

        /// <summary>生成一套默认可玩且合法的残局盘面草稿。</summary>
        public static global::TacticalPuzzleSpec CreateDefaultSpec()
        {
            var spec = new global::TacticalPuzzleSpec
            {
                RoundLimit = 3u,
                CharacterPresetId = 101u,
                PetPresetId = 201u,
                FormationId = 1u,
                PlayerInitialHpPct = 65u,
                PlayerInitialMpPct = 80u,
                PlayerInitialShieldPct = 0u,
                PlayerInitialDebuffKind = 0u,
            };
            spec.Enemies.Add(new global::TacticalPuzzleEnemySpec
            {
                MonsterTableId = 311u,
                InitialHpPct = 80u,
                InitialShieldPct = 25u,
                SpeedDeltaPct = 0,
                InitialBuffKind = 1u,
            });
            return spec;
        }

        public static bool IsAllowedCharacterPreset(uint id) => id == 101u || id == 102u || id == 103u;
        public static bool IsAllowedPetPreset(uint id) => id == 0u || id == 201u || id == 202u || id == 203u;
        public static bool IsAllowedFormation(uint id) => id <= 5u;
        public static bool IsAllowedMonster(uint id) => id >= 311u && id <= 316u;

        public static int CountTextElements(string value)
        {
            if (string.IsNullOrEmpty(value)) return 0;
            int count = 0;
            for (int i = 0; i < value.Length; i++)
            {
                if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    i++;
                }
                count++;
            }
            return count;
        }

        public static bool HasForbiddenControlChar(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c < 0x20 || c == 0x7F) return true;
            }
            return false;
        }

        public static int PopCountTags(uint tagMask)
        {
            uint m = tagMask & ValidTagMask;
            int n = 0;
            while (m != 0u)
            {
                n += (int)(m & 1u);
                m >>= 1;
            }
            return n;
        }

        /// <summary>客户端草稿发包前本地快速校验（与服务端权威校验口径完全一致）。</summary>
        public static bool ValidateDraft(
            string title,
            string hintText,
            uint tagMask,
            global::TacticalPuzzleSpec spec,
            out string error)
        {
            string trimmedTitle = (title ?? "").Trim();
            int titleLen = CountTextElements(trimmedTitle);
            if (titleLen < MinTitleRunes || titleLen > MaxTitleRunes)
            {
                error = UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0041,MinTitleRunes,MaxTitleRunes);
                return false;
            }
            if (HasForbiddenControlChar(trimmedTitle))
            {
                error = UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0042);
                return false;
            }

            string trimmedHint = (hintText ?? "").Trim();
            if (CountTextElements(trimmedHint) > MaxHintRunes)
            {
                error = UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0043,MaxHintRunes);
                return false;
            }
            if (HasForbiddenControlChar(trimmedHint))
            {
                error = UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0044);
                return false;
            }

            if ((tagMask & ~ValidTagMask) != 0u)
            {
                error = UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0045);
                return false;
            }
            if (PopCountTags(tagMask) > MaxTagsSelected)
            {
                error = UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0046,MaxTagsSelected);
                return false;
            }

            return ValidateSpec(spec, out error);
        }

        public static bool ValidateSpec(global::TacticalPuzzleSpec spec, out string error)
        {
            if (spec == null)
            {
                error = UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0047);
                return false;
            }
            if (spec.RoundLimit < MinRoundLimit || spec.RoundLimit > MaxRoundLimit)
            {
                error = UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0048,MinRoundLimit,MaxRoundLimit);
                return false;
            }
            if (!IsAllowedCharacterPreset(spec.CharacterPresetId))
            {
                error = UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0049);
                return false;
            }
            if (!IsAllowedPetPreset(spec.PetPresetId))
            {
                error = UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0050);
                return false;
            }
            if (!IsAllowedFormation(spec.FormationId))
            {
                error = UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0051);
                return false;
            }
            if (spec.PlayerInitialHpPct < MinPlayerHpPct || spec.PlayerInitialHpPct > MaxPlayerHpPct)
            {
                error = UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0052,MinPlayerHpPct,MaxPlayerHpPct);
                return false;
            }
            if (spec.PlayerInitialMpPct < MinPlayerMpPct || spec.PlayerInitialMpPct > MaxPlayerMpPct)
            {
                error = UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0053,MinPlayerMpPct,MaxPlayerMpPct);
                return false;
            }
            if (spec.PlayerInitialShieldPct > MaxPlayerShieldPct)
            {
                error = UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0054,MaxPlayerShieldPct);
                return false;
            }
            if (spec.PlayerInitialDebuffKind > MaxPlayerDebuffKind)
            {
                error = UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0055);
                return false;
            }
            int leylineVal = (int)spec.LeylineElement;
            if (leylineVal < 0 || leylineVal > 5)
            {
                error = UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0056);
                return false;
            }
            if (!IsAllowedPresetSkill(spec.CharacterPresetId, spec.PetPresetId, spec.BannedSkillId))
            {
                error = UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0057);
                return false;
            }
            if (spec.Enemies == null || spec.Enemies.Count < MinEnemies || spec.Enemies.Count > MaxEnemies)
            {
                error = UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0058,MinEnemies,MaxEnemies);
                return false;
            }
            for (int i = 0; i < spec.Enemies.Count; i++)
            {
                var enemy = spec.Enemies[i];
                if (enemy == null || !IsAllowedMonster(enemy.MonsterTableId))
                {
                    error = UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0059,i + 1);
                    return false;
                }
                if (enemy.InitialHpPct < MinEnemyHpPct || enemy.InitialHpPct > MaxEnemyHpPct)
                {
                    error = UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0060,i + 1,MinEnemyHpPct,MaxEnemyHpPct);
                    return false;
                }
                if (enemy.InitialShieldPct > MaxEnemyShieldPct)
                {
                    error = UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0061,i + 1,MaxEnemyShieldPct);
                    return false;
                }
                if (enemy.SpeedDeltaPct < MinEnemySpeedDeltaPct || enemy.SpeedDeltaPct > MaxEnemySpeedDeltaPct)
                {
                    error = UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0062,i + 1,MinEnemySpeedDeltaPct,MaxEnemySpeedDeltaPct);
                    return false;
                }
                if (enemy.InitialBuffKind > MaxEnemyBuffKind)
                {
                    error = UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0063,i + 1);
                    return false;
                }
            }
            error = "";
            return true;
        }

        // ── 展示名称与格式化 ──────────────────────────────────────

        public static string TabName(Match.TacticalPuzzleListTab tab)
        {
            return tab switch
            {
                Match.TacticalPuzzleListTab.Hot => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0064),
                Match.TacticalPuzzleListTab.Newest => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0065),
                Match.TacticalPuzzleListTab.Hardest => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0066),
                Match.TacticalPuzzleListTab.MyCreated => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0067),
                Match.TacticalPuzzleListTab.MyCleared => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0068),
                _ => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0064),
            };
        }

        public static string CharacterPresetName(uint presetId)
        {
            return presetId switch
            {
                101u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0069),
                102u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0070),
                103u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0071),
                _ => UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0072,presetId),
            };
        }

        public static string PetPresetName(uint presetId)
        {
            return presetId switch
            {
                0u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0073),
                201u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0074),
                202u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0075),
                203u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0076),
                _ => UiText.Format(UiTextIds.GAME_CORELOOP_0389,presetId),
            };
        }

        public static string FormationName(uint formationId)
        {
            return formationId switch
            {
                0u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0077),
                1u => UiText.Get(UiTextIds.GAME_CORELOOP_0309),
                2u => UiText.Get(UiTextIds.GAME_CORELOOP_0311),
                3u => UiText.Get(UiTextIds.GAME_CORELOOP_0313),
                4u => UiText.Get(UiTextIds.GAME_CORELOOP_0315),
                5u => UiText.Get(UiTextIds.GAME_CORELOOP_0317),
                _ => UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0078,formationId),
            };
        }

        public static string PlayerDebuffName(uint kind)
        {
            return kind switch
            {
                0u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0079),
                1u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0080),
                2u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0081),
                3u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0082),
                _ => UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0083,kind),
            };
        }

        public static string MonsterName(uint monsterId)
        {
            return monsterId switch
            {
                311u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0084),
                312u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0085),
                313u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0086),
                314u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0087),
                315u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0088),
                316u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0089),
                _ => UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0090,monsterId),
            };
        }

        public static string EnemyBuffName(uint kind)
        {
            return kind switch
            {
                0u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0091),
                1u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0092),
                2u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0093),
                3u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0094),
                4u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0095),
                _ => UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0096,kind),
            };
        }

        public static string FormatTagSummary(uint tagMask, string emptyFallback = "常规残局")
        {
            uint m = tagMask & ValidTagMask;
            if (m == 0u) return emptyFallback;
            var sb = new StringBuilder();
            for (int i = 0; i < TagNames.Length; i++)
            {
                if ((m & (1u << i)) == 0u) continue;
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(TagNames[i]);
            }
            return sb.Length > 0 ? sb.ToString() : emptyFallback;
        }

        public static string FormatClearRate(uint attempts, uint clears)
        {
            if (attempts == 0u) return UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0097);
            uint clampedClears = Math.Min(clears, attempts);
            int pct = (int)Math.Round(clampedClears * 100.0 / attempts);
            return UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0098,pct,clampedClears,attempts);
        }

        public static string DeriveHonorTitle(uint tier, string serverTitle = null)
        {
            if (!string.IsNullOrWhiteSpace(serverTitle)) return serverTitle.Trim();
            return tier switch
            {
                >= 3u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0099),
                2u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0100),
                1u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0101),
                _ => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0102),
            };
        }

        public static string DescribeSpecBrief(global::TacticalPuzzleSpec spec)
        {
            if (spec == null) return UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0103);
            string pet = spec.PetPresetId == 0u ? UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0104) : PetPresetName(spec.PetPresetId);
            int enemies = spec.Enemies?.Count ?? 0;
            string extra = "";
            if (spec.LeylineElement != TournamentLeylineElement.TournamentLeylineUnspecified)
                extra += " · " + LeylineName(spec.LeylineElement);
            if (spec.BannedSkillId != 0u)
                extra += UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0105) + PresetSkillName(spec.BannedSkillId);
            return UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0106,spec.RoundLimit,CharacterPresetName(spec.CharacterPresetId),pet,FormationName(spec.FormationId),enemies,extra);
        }

        // ── 世界聊天残局约战卡 #PUZ:<puzzle_id># ─────────────────

        public static string FormatChatShareDraft(Match.TacticalPuzzleSummaryView puzzle)
        {
            if (puzzle == null || puzzle.PuzzleId == 0ul) return "";
            string title = string.IsNullOrWhiteSpace(puzzle.Title) ? UiText.Format(UiTextIds.UI_TACTICALPUZZLE_0005,puzzle.PuzzleId) : puzzle.Title.Trim();
            uint rounds = puzzle.Spec?.RoundLimit ?? 0u;
            string roundPart = rounds > 0u ? UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0107,rounds) : UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0108);
            string bestPart = puzzle.GlobalBestRounds > 0u ? UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0109,puzzle.GlobalBestRounds) : "";
            return UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0110,title,roundPart,bestPart,ChatCardPrefix,puzzle.PuzzleId,ChatCardSuffix);
        }

        public static string FormatChatShareDraftFromContext(global::TacticalPuzzleBattleContext ctx, uint clearedRounds)
        {
            if (ctx == null || ctx.PuzzleId == 0ul) return "";
            string title = string.IsNullOrWhiteSpace(ctx.PuzzleTitle) ? UiText.Format(UiTextIds.UI_TACTICALPUZZLE_0005,ctx.PuzzleId) : ctx.PuzzleTitle.Trim();
            string roundPart = clearedRounds > 0u ? UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0111,clearedRounds) : UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0108);
            return UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0112,title,roundPart,ChatCardPrefix,ctx.PuzzleId,ChatCardSuffix);
        }

        public static bool TryParsePuzzleCardId(string messageText, out ulong puzzleId)
        {
            puzzleId = 0ul;
            if (string.IsNullOrEmpty(messageText)) return false;
            int start = messageText.IndexOf(ChatCardPrefix, StringComparison.Ordinal);
            if (start < 0) return false;
            int numStart = start + ChatCardPrefix.Length;
            int end = messageText.IndexOf('#', numStart);
            if (end <= numStart) return false;
            string digits = messageText.Substring(numStart, end - numStart);
            return ulong.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out puzzleId) && puzzleId != 0ul;
        }

        public static string StripPuzzleCardTag(string messageText)
        {
            if (string.IsNullOrEmpty(messageText)) return "";
            int start = messageText.IndexOf(ChatCardPrefix, StringComparison.Ordinal);
            if (start < 0) return messageText.Trim();
            int end = messageText.IndexOf('#', start + ChatCardPrefix.Length);
            if (end < 0) return messageText.Trim();
            string before = messageText.Substring(0, start).TrimEnd();
            string after = end + 1 < messageText.Length ? messageText.Substring(end + 1).TrimStart() : "";
            if (string.IsNullOrEmpty(before)) return after;
            if (string.IsNullOrEmpty(after)) return before;
            return before + " " + after;
        }

        // ── Tip 错误码映射（16064..16072）────────────────────────

        public static string DescribeTip(uint tipId)
        {
            return tipId switch
            {
                16064u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0113),
                16065u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0114),
                16066u => UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0115,MaxPuzzlesPerAuthor),
                16067u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0116),
                16068u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0117),
                16069u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0118),
                16070u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0119),
                16071u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0120),
                16072u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0121),
                16004u => UiText.Get(UiTextIds.GAME_BATTLESCRIPTS_0027),
                1008u => UiText.Get(UiTextIds.GAME_TACTICALPUZZLE_0122),
                _ => UiText.Format(UiTextIds.GAME_TACTICALPUZZLE_0123,tipId),
            };
        }
    }
}
