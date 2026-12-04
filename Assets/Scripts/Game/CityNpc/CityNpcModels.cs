using System;
using System.Collections.Generic;
using System.Text;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.CityNpc
{
    /// <summary>归元城原创 NPC 可快捷拉起的既有系统入口（保留 HUD 快捷栏，绝不强迫跑腿）。</summary>
    public enum CityNpcShortcutKind
    {
        None = 0,
        EquipmentForge = 1,
        Bag = 2,
        MarketTrade = 3,
        SpiritShop = 4,
        TravelPass = 5,
        FormalPvp = 6,
        CustomDuel = 7,
        BossTrial = 8,
        WuxingTower = 9,
        TrialJournal = 10,
        GuildWar = 11,
        Pets = 12,
        Skills = 13,
        WorldMap = 14,
        Appearance = 15,
        Attributes = 16
    }

    public enum CityNpcFeatureKind
    {
        None = 0,
        SparringAndPuzzles = 1,
        CharacterTale = 2,
        LightErrands = 3,
        FortuneAndCallingCard = 4
    }

    public enum CityNpcEncounterCategory
    {
        PracticeDummy = 1,
        TacticalPuzzle = 2,
        CharacterTale = 3
    }

    public sealed class CityNpcShortcut
    {
        public string Label { get; }
        public CityNpcShortcutKind Kind { get; }

        public CityNpcShortcut(string label, CityNpcShortcutKind kind)
        {
            Label = label ?? "";
            Kind = kind;
        }
    }

    /// <summary>归元城单名 100% 原创核心 NPC 的不可变规格（坐标均取自已验单连通地标）。</summary>
    public sealed class CityNpcDefinition
    {
        public string Id { get; }
        public string Name { get; }
        public string RoleTitle { get; }
        public string LandmarkLabel { get; }
        public float WorldX { get; }
        public float WorldZ { get; }
        /// <summary>复用项目自有原创形象目录占位，待 Codex 交付专属立绘后自动优先加载 DedicatedSpriteKey。</summary>
        public string FallbackAppearanceId { get; }
        public string DedicatedSpriteKey => "UI/Ugui/GuiyuanNpcV1/Npcs/npc_" + Id;
        public string DefaultGreeting { get; }
        public string AmbientBubble { get; }
        public CityNpcFeatureKind FeatureKind { get; }
        public IReadOnlyList<CityNpcShortcut> Shortcuts { get; }
        public IReadOnlyDictionary<string, string> CharacterGreetings { get; }

        public CityNpcDefinition(
            string id,
            string name,
            string roleTitle,
            string landmarkLabel,
            float worldX,
            float worldZ,
            string fallbackAppearanceId,
            string defaultGreeting,
            string ambientBubble,
            CityNpcFeatureKind featureKind,
            IReadOnlyList<CityNpcShortcut> shortcuts,
            IReadOnlyDictionary<string, string> characterGreetings)
        {
            Id = id;
            Name = name;
            RoleTitle = roleTitle;
            LandmarkLabel = landmarkLabel;
            WorldX = worldX;
            WorldZ = worldZ;
            FallbackAppearanceId = fallbackAppearanceId;
            DefaultGreeting = defaultGreeting;
            AmbientBubble = ambientBubble;
            FeatureKind = featureKind;
            Shortcuts = shortcuts ?? Array.Empty<CityNpcShortcut>();
            CharacterGreetings = characterGreetings ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }

        public bool TryGetCharacterGreeting(string rawAppearanceId, out string greeting)
        {
            if (!string.IsNullOrEmpty(rawAppearanceId) &&
                CharacterGreetings.TryGetValue(rawAppearanceId, out greeting) &&
                !string.IsNullOrEmpty(greeting))
            {
                return true;
            }
            greeting = DefaultGreeting;
            return false;
        }
    }

    /// <summary>演武木桩 / 回合残局 / 人物奇谈短案的不可变副本配置描述。</summary>
    public sealed class CityNpcEncounterDefinition
    {
        public uint DungeonConfigId { get; }
        public CityNpcEncounterCategory Category { get; }
        public string HostNpcId { get; }
        public string Title { get; }
        public string Subtitle { get; }
        public string StoryIntro { get; }
        public string HiddenEpilogueTitle { get; }
        public string HiddenEpilogueBody { get; }
        public string ClearBadgeName { get; }
        public bool AllowsFreePreset { get; }
        public uint RecommendedCharacterPresetId { get; }
        public uint RecommendedPetPresetId { get; }
        public string LinkedAppearanceId { get; }

        public CityNpcEncounterDefinition(
            uint dungeonConfigId,
            CityNpcEncounterCategory category,
            string hostNpcId,
            string title,
            string subtitle,
            string storyIntro,
            string hiddenEpilogueTitle,
            string hiddenEpilogueBody,
            string clearBadgeName,
            bool allowsFreePreset,
            uint recommendedCharacterPresetId,
            uint recommendedPetPresetId,
            string linkedAppearanceId = "")
        {
            DungeonConfigId = dungeonConfigId;
            Category = category;
            HostNpcId = hostNpcId;
            Title = title;
            Subtitle = subtitle;
            StoryIntro = storyIntro;
            HiddenEpilogueTitle = hiddenEpilogueTitle;
            HiddenEpilogueBody = hiddenEpilogueBody;
            ClearBadgeName = clearBadgeName;
            AllowsFreePreset = allowsFreePreset;
            RecommendedCharacterPresetId = recommendedCharacterPresetId;
            RecommendedPetPresetId = recommendedPetPresetId;
            LinkedAppearanceId = linkedAppearanceId ?? "";
        }
    }

    /// <summary>周行舟发布的不限时「顺路捎物」轻委托（不催打卡、不占 660 核心料）。</summary>
    public sealed class CityNpcErrandDefinition
    {
        public string Id { get; }
        public string Title { get; }
        public uint TargetSceneConfigId { get; }
        public string TargetSceneName { get; }
        public string ParcelDesc { get; }
        public string CompletionNote { get; }

        public CityNpcErrandDefinition(
            string id,
            string title,
            uint targetSceneConfigId,
            string targetSceneName,
            string parcelDesc,
            string completionNote)
        {
            Id = id;
            Title = title;
            TargetSceneConfigId = targetSceneConfigId;
            TargetSceneName = targetSceneName;
            ParcelDesc = parcelDesc;
            CompletionNote = completionNote;
        }
    }

    /// <summary>齐问锋演武木桩（301 单桩 / 302 三才群桩）单次权威战报回执与历史最佳对照（零数值加成、纯配装验招）。</summary>
    public readonly struct PracticeDummyRecord
    {
        public uint DungeonConfigId { get; }
        public uint Rounds { get; }
        public ulong TotalDamage { get; }
        public ulong AvgDamagePerRound { get; }
        public ulong SupportValue { get; }
        public uint ControlAndDispelCount { get; }
        public ulong DamageTaken { get; }
        public ulong BestTotalDamage { get; }
        public ulong BestAvgDamagePerRound { get; }
        public bool HasPreviousComparison { get; }
        public int DeltaAvgDamagePercent { get; }

        public PracticeDummyRecord(
            uint dungeonConfigId,
            uint rounds,
            ulong totalDamage,
            ulong avgDamagePerRound,
            ulong supportValue,
            uint controlAndDispelCount,
            ulong damageTaken,
            ulong bestTotalDamage,
            ulong bestAvgDamagePerRound,
            bool hasPreviousComparison,
            int deltaAvgDamagePercent)
        {
            DungeonConfigId = dungeonConfigId;
            Rounds = rounds;
            TotalDamage = totalDamage;
            AvgDamagePerRound = avgDamagePerRound;
            SupportValue = supportValue;
            ControlAndDispelCount = controlAndDispelCount;
            DamageTaken = damageTaken;
            BestTotalDamage = bestTotalDamage;
            BestAvgDamagePerRound = bestAvgDamagePerRound;
            HasPreviousComparison = hasPreviousComparison;
            DeltaAvgDamagePercent = deltaAvgDamagePercent;
        }

        public string FormatCompactSummary()
        {
            string delta = HasPreviousComparison
                ? (DeltaAvgDamagePercent >= 0 ? UiText.Format(UiTextIds.GAME_CITYNPC_0009,DeltaAvgDamagePercent) : UiText.Format(UiTextIds.GAME_CITYNPC_0010,DeltaAvgDamagePercent))
                : "";
            return UiText.Format(UiTextIds.GAME_CITYNPC_0011,Rounds,TotalDamage,AvgDamagePerRound,delta,SupportValue,ControlAndDispelCount,BestTotalDamage);
        }
    }

    /// <summary>莫听风「灵潮五行签文」纯趣味结果（确定性派生、零战力数值）。</summary>
    public readonly struct WuxingFortuneResult
    {
        public string DateKeyUtc8 { get; }
        public string ElementName { get; }
        public string SignGrade { get; }
        public string Verse { get; }
        public string TravelHint { get; }
        public string OverheadTag { get; }

        public WuxingFortuneResult(string dateKeyUtc8, string elementName, string signGrade,
            string verse, string travelHint, string overheadTag)
        {
            DateKeyUtc8 = dateKeyUtc8;
            ElementName = elementName;
            SignGrade = signGrade;
            Verse = verse;
            TravelHint = travelHint;
            OverheadTag = overheadTag;
        }
    }

    /// <summary>人物「江湖名帖」只读快照（全部由服务端权威面板派生，零额外数值）。</summary>
    public sealed class CharacterCallingCardView
    {
        public string RoleName { get; }
        public uint Level { get; }
        public string CharacterArchiveName { get; }
        public string AppearanceId { get; }
        public string BuildStyleTag { get; }
        public string CompanionOathPhrase { get; }
        public int OwnedCharacterCount { get; }
        public int TotalCharacterCount { get; }
        public IReadOnlyList<string> CompletedSeriesBadges { get; }
        public IReadOnlyList<string> SeasonHonorTitles { get; }
        public int TrialSealCount { get; }
        public string ActivePetName { get; }
        public int ClearedPuzzleCount { get; }
        public int ClearedTaleCount { get; }
        public int ArchivedErrandCount { get; }

        public CharacterCallingCardView(
            string roleName,
            uint level,
            string characterArchiveName,
            string appearanceId,
            string buildStyleTag,
            string companionOathPhrase,
            int ownedCharacterCount,
            int totalCharacterCount,
            IReadOnlyList<string> completedSeriesBadges,
            IReadOnlyList<string> seasonHonorTitles,
            int trialSealCount,
            string activePetName,
            int clearedPuzzleCount,
            int clearedTaleCount,
            int archivedErrandCount)
        {
            RoleName = string.IsNullOrWhiteSpace(roleName) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0220) : roleName;
            Level = level;
            CharacterArchiveName = string.IsNullOrWhiteSpace(characterArchiveName) ? UiText.Get(UiTextIds.GAME_CITYNPC_0012) : characterArchiveName;
            AppearanceId = appearanceId ?? "";
            BuildStyleTag = string.IsNullOrWhiteSpace(buildStyleTag) ? UiText.Get(UiTextIds.GAME_CITYNPC_0013) : buildStyleTag;
            CompanionOathPhrase = companionOathPhrase ?? "";
            OwnedCharacterCount = ownedCharacterCount;
            TotalCharacterCount = totalCharacterCount;
            CompletedSeriesBadges = completedSeriesBadges ?? Array.Empty<string>();
            SeasonHonorTitles = seasonHonorTitles ?? Array.Empty<string>();
            TrialSealCount = trialSealCount;
            ActivePetName = string.IsNullOrWhiteSpace(activePetName) ? UiText.Get(UiTextIds.GAME_CITYNPC_0014) : activePetName;
            ClearedPuzzleCount = clearedPuzzleCount;
            ClearedTaleCount = clearedTaleCount;
            ArchivedErrandCount = archivedErrandCount;
        }

        public string FormatShareText()
        {
            var sb = new StringBuilder();
            sb.Append(UiText.Get(UiTextIds.GAME_CITYNPC_0015)).Append(RoleName);
            if (Level > 0) sb.Append(" · Lv.").Append(Level);
            sb.Append(UiText.Get(UiTextIds.GAME_CITYNPC_0016)).Append(CharacterArchiveName);
            sb.Append(UiText.Get(UiTextIds.GAME_CITYNPC_0017)).Append(BuildStyleTag);
            sb.Append(UiText.Get(UiTextIds.GAME_CITYNPC_0018)).Append(ActivePetName);
            sb.Append(UiText.Get(UiTextIds.GAME_CITYNPC_0019)).Append(OwnedCharacterCount).Append('/').Append(Math.Max(1, TotalCharacterCount));
            if (CompletedSeriesBadges.Count > 0)
                sb.Append(UiText.Get(UiTextIds.GAME_CITYNPC_0020)).Append(string.Join("、", CompletedSeriesBadges));
            if (SeasonHonorTitles.Count > 0)
                sb.Append(UiText.Get(UiTextIds.GAME_CITYNPC_0021)).Append(string.Join("、", SeasonHonorTitles));
            sb.Append(UiText.Get(UiTextIds.GAME_CITYNPC_0022)).Append(ClearedPuzzleCount).Append("/3");
            sb.Append(UiText.Get(UiTextIds.GAME_CITYNPC_0023)).Append(ClearedTaleCount).Append("/3");
            if (!string.IsNullOrWhiteSpace(CompanionOathPhrase))
                sb.Append(UiText.Get(UiTextIds.GAME_CITYNPC_0024)).Append(CompanionOathPhrase).Append('」');
            return sb.ToString();
        }
    }

    public readonly struct SeriesCoopBubbleLine
    {
        public string SeriesName { get; }
        public string SpeakerAppearanceId { get; }
        public string PartnerAppearanceId { get; }
        public string Line { get; }

        public SeriesCoopBubbleLine(string seriesName, string speakerAppearanceId, string partnerAppearanceId, string line)
        {
            SeriesName = seriesName;
            SpeakerAppearanceId = speakerAppearanceId;
            PartnerAppearanceId = partnerAppearanceId;
            Line = line;
        }
    }

    /// <summary>归元城 8 位原创核心 NPC 目录与纯规则推导（零 Unity 依赖，零第三方版权旧名）。</summary>
    public static class CityNpcCatalog
    {
        public const uint GuiyuanCitySceneConfigId = 1u;
        public const uint DummySingleDungeonId = 301u;
        public const uint DummyGroupDungeonId = 302u;
        public const float DefaultInteractRange = 14f;

        /// <summary>莫听风纯外观「同行之约」官方预设短语库（无自由输入 UGC 风险、零战力加成）。</summary>
        private static readonly UiLocalizationCache<IReadOnlyList<string>> __CompanionOathPresetsLocCache = new UiLocalizationCache<IReadOnlyList<string>>(() => new[]
        {
            UiText.Get(UiTextIds.GAME_CITYNPC_0025),
            UiText.Get(UiTextIds.GAME_CITYNPC_0026),
            UiText.Get(UiTextIds.GAME_CITYNPC_0027),
            UiText.Get(UiTextIds.GAME_CITYNPC_0028),
            UiText.Get(UiTextIds.GAME_CITYNPC_0029),
            UiText.Get(UiTextIds.GAME_CITYNPC_0030),
            UiText.Get(UiTextIds.GAME_CITYNPC_0031),
            UiText.Get(UiTextIds.GAME_CITYNPC_0032)
        });
        public static IReadOnlyList<string> CompanionOathPresets => __CompanionOathPresetsLocCache.Value;

        /// <summary>主城已验单连通地标站位（全部取自 guiyuan-rebuild-20261127/navigation.json component=0，且与神秘商人 6 点零重合）。</summary>
        private static readonly UiLocalizationCache<IReadOnlyList<CityNpcDefinition>> __NpcsLocCache = new UiLocalizationCache<IReadOnlyList<CityNpcDefinition>>(() => new[]
        {
            new CityNpcDefinition(
                "guiyuan_smith", UiText.Get(UiTextIds.GAME_CITYNPC_0033), UiText.Get(UiTextIds.GAME_CITYNPC_0034), UiText.Get(UiTextIds.GAME_CITYNPC_0035), 187.5f, 96.0f,
                "11_jade_fist_flat_top_boy",
                UiText.Get(UiTextIds.GAME_CITYNPC_0036),
                UiText.Get(UiTextIds.GAME_CITYNPC_0037),
                CityNpcFeatureKind.None,
                new[]
                {
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_CITYNPC_0038), CityNpcShortcutKind.EquipmentForge),
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_CITYNPC_0039), CityNpcShortcutKind.Bag)
                },
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["00_reference_topright_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0040),
                    ["01_ice_sword_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0041),
                    ["02_fire_talisman_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0042),
                    ["03_lotus_healer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0043),
                    ["05_celestial_musician_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0044),
                    ["09_bamboo_archer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0045),
                    ["10_crimson_spear_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0046),
                    ["15_water_dragon_scholar_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0047),
                    ["20_star_formation_master_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0048)
                }),
            new CityNpcDefinition(
                "guiyuan_merchant", UiText.Get(UiTextIds.GAME_CITYNPC_0049), UiText.Get(UiTextIds.GAME_CITYNPC_0050), UiText.Get(UiTextIds.GAME_CITYNPC_0051), 155.0f, 96.0f,
                "21_lidazui_hair_cook_boy",
                UiText.Get(UiTextIds.GAME_CITYNPC_0052),
                UiText.Get(UiTextIds.GAME_CITYNPC_0053),
                CityNpcFeatureKind.None,
                new[]
                {
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_CITYNPC_0054), CityNpcShortcutKind.MarketTrade),
                    new CityNpcShortcut(UiText.Get(UiTextIds.UI_SPIRITSHOP_0001), CityNpcShortcutKind.SpiritShop),
                    new CityNpcShortcut(UiText.Get(UiTextIds.UI_TRAVELPASS_0001), CityNpcShortcutKind.TravelPass)
                },
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["00_reference_topright_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0055),
                    ["01_ice_sword_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0056),
                    ["02_fire_talisman_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0057),
                    ["03_lotus_healer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0058),
                    ["05_celestial_musician_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0059),
                    ["09_bamboo_archer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0060),
                    ["10_crimson_spear_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0061),
                    ["15_water_dragon_scholar_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0062),
                    ["20_star_formation_master_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0063)
                }),
            new CityNpcDefinition(
                "guiyuan_sparring", UiText.Get(UiTextIds.GAME_CITYNPC_0064), UiText.Get(UiTextIds.GAME_CITYNPC_0065), UiText.Get(UiTextIds.GAME_CITYNPC_0066), 190.0f, 52.0f,
                "10_crimson_spear_girl",
                UiText.Get(UiTextIds.GAME_CITYNPC_0067),
                UiText.Get(UiTextIds.GAME_CITYNPC_0068),
                CityNpcFeatureKind.SparringAndPuzzles,
                new[]
                {
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_CITYNPC_0069), CityNpcShortcutKind.FormalPvp),
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_CITYNPC_0070), CityNpcShortcutKind.CustomDuel),
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_CITYNPC_0071), CityNpcShortcutKind.Attributes)
                },
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["00_reference_topright_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0072),
                    ["01_ice_sword_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0073),
                    ["02_fire_talisman_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0074),
                    ["03_lotus_healer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0075),
                    ["05_celestial_musician_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0076),
                    ["09_bamboo_archer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0077),
                    ["10_crimson_spear_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0078),
                    ["15_water_dragon_scholar_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0079),
                    ["20_star_formation_master_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0080)
                }),
            new CityNpcDefinition(
                "guiyuan_elder", UiText.Get(UiTextIds.GAME_CITYNPC_0081), UiText.Get(UiTextIds.GAME_CITYNPC_0082), UiText.Get(UiTextIds.GAME_CITYNPC_0083), 125.0f, 64.0f,
                "20_star_formation_master_girl",
                UiText.Get(UiTextIds.GAME_CITYNPC_0084),
                UiText.Get(UiTextIds.GAME_CITYNPC_0085),
                CityNpcFeatureKind.None,
                new[]
                {
                    new CityNpcShortcut(UiText.Get(UiTextIds.UI_CORELOOP_0078), CityNpcShortcutKind.BossTrial),
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_CITYNPC_0086), CityNpcShortcutKind.WuxingTower),
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0078), CityNpcShortcutKind.TrialJournal)
                },
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["00_reference_topright_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0087),
                    ["01_ice_sword_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0088),
                    ["02_fire_talisman_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0089),
                    ["03_lotus_healer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0090),
                    ["05_celestial_musician_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0091),
                    ["09_bamboo_archer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0092),
                    ["10_crimson_spear_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0093),
                    ["15_water_dragon_scholar_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0094),
                    ["20_star_formation_master_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0095)
                }),
            new CityNpcDefinition(
                "guiyuan_constable", UiText.Get(UiTextIds.GAME_CITYNPC_0096), UiText.Get(UiTextIds.GAME_CITYNPC_0097), UiText.Get(UiTextIds.GAME_CITYNPC_0098), 42.0f, 130.0f,
                "07_moon_shadow_assassin_girl",
                UiText.Get(UiTextIds.GAME_CITYNPC_0099),
                UiText.Get(UiTextIds.GAME_CITYNPC_0100),
                CityNpcFeatureKind.CharacterTale,
                new[]
                {
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_CITYNPC_0101), CityNpcShortcutKind.GuildWar),
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_CITYNPC_0102), CityNpcShortcutKind.Skills)
                },
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["00_reference_topright_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0103),
                    ["01_ice_sword_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0104),
                    ["02_fire_talisman_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0105),
                    ["03_lotus_healer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0106),
                    ["05_celestial_musician_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0107),
                    ["09_bamboo_archer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0108),
                    ["10_crimson_spear_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0109),
                    ["15_water_dragon_scholar_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0110),
                    ["20_star_formation_master_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0111)
                }),
            new CityNpcDefinition(
                "guiyuan_herbalist", UiText.Get(UiTextIds.GAME_CITYNPC_0112), UiText.Get(UiTextIds.GAME_CITYNPC_0113), UiText.Get(UiTextIds.GAME_CITYNPC_0114), 276.0f, 108.0f,
                "03_lotus_healer_girl",
                UiText.Get(UiTextIds.GAME_CITYNPC_0115),
                UiText.Get(UiTextIds.GAME_CITYNPC_0116),
                CityNpcFeatureKind.CharacterTale,
                new[]
                {
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_CITYNPC_0117), CityNpcShortcutKind.Pets),
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_CITYNPC_0118), CityNpcShortcutKind.Skills)
                },
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["00_reference_topright_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0119),
                    ["01_ice_sword_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0120),
                    ["02_fire_talisman_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0121),
                    ["03_lotus_healer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0122),
                    ["05_celestial_musician_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0123),
                    ["09_bamboo_archer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0124),
                    ["10_crimson_spear_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0125),
                    ["15_water_dragon_scholar_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0126),
                    ["20_star_formation_master_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0127)
                }),
            new CityNpcDefinition(
                "guiyuan_ferryman", UiText.Get(UiTextIds.GAME_CITYNPC_0128), UiText.Get(UiTextIds.GAME_CITYNPC_0129), UiText.Get(UiTextIds.GAME_CITYNPC_0130), 266.0f, 22.0f,
                "19_spirit_beast_tamer_boy",
                UiText.Get(UiTextIds.GAME_CITYNPC_0131),
                UiText.Get(UiTextIds.GAME_CITYNPC_0132),
                CityNpcFeatureKind.LightErrands,
                new[]
                {
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_CITYNPC_0133), CityNpcShortcutKind.WorldMap),
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_CITYNPC_0134), CityNpcShortcutKind.Pets)
                },
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["00_reference_topright_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0135),
                    ["01_ice_sword_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0136),
                    ["02_fire_talisman_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0137),
                    ["03_lotus_healer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0138),
                    ["05_celestial_musician_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0139),
                    ["09_bamboo_archer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0140),
                    ["10_crimson_spear_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0141),
                    ["15_water_dragon_scholar_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0142),
                    ["20_star_formation_master_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0143)
                }),
            new CityNpcDefinition(
                "guiyuan_storyteller", UiText.Get(UiTextIds.GAME_CITYNPC_0144), UiText.Get(UiTextIds.GAME_CITYNPC_0145), UiText.Get(UiTextIds.GAME_CITYNPC_0146), 65.0f, 70.5f,
                "15_water_dragon_scholar_boy",
                UiText.Get(UiTextIds.GAME_CITYNPC_0147),
                UiText.Get(UiTextIds.GAME_CITYNPC_0148),
                CityNpcFeatureKind.FortuneAndCallingCard,
                new[]
                {
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_CITYNPC_0149), CityNpcShortcutKind.Appearance),
                    new CityNpcShortcut(UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0078), CityNpcShortcutKind.TrialJournal)
                },
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["00_reference_topright_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0150),
                    ["01_ice_sword_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0151),
                    ["02_fire_talisman_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0152),
                    ["03_lotus_healer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0153),
                    ["05_celestial_musician_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0154),
                    ["09_bamboo_archer_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0155),
                    ["10_crimson_spear_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0156),
                    ["15_water_dragon_scholar_boy"] = UiText.Get(UiTextIds.GAME_CITYNPC_0157),
                    ["20_star_formation_master_girl"] = UiText.Get(UiTextIds.GAME_CITYNPC_0158)
                })
        });
        public static IReadOnlyList<CityNpcDefinition> Npcs => __NpcsLocCache.Value;

        /// <summary>演武木桩（301–302）、回合残局（311–313）与归元人物奇谈（321–323）。</summary>
        private static readonly UiLocalizationCache<IReadOnlyList<CityNpcEncounterDefinition>> __EncountersLocCache = new UiLocalizationCache<IReadOnlyList<CityNpcEncounterDefinition>>(() => new[]
        {
            new CityNpcEncounterDefinition(
                301u, CityNpcEncounterCategory.PracticeDummy, "guiyuan_sparring",
                UiText.Get(UiTextIds.GAME_CITYNPC_0159), UiText.Get(UiTextIds.GAME_CITYNPC_0160),
                UiText.Get(UiTextIds.GAME_CITYNPC_0161),
                "", "", UiText.Get(UiTextIds.GAME_CITYNPC_0162), false, 0u, 0u),
            new CityNpcEncounterDefinition(
                302u, CityNpcEncounterCategory.PracticeDummy, "guiyuan_sparring",
                UiText.Get(UiTextIds.GAME_CITYNPC_0163), UiText.Get(UiTextIds.GAME_CITYNPC_0160),
                UiText.Get(UiTextIds.GAME_CITYNPC_0164),
                "", "", UiText.Get(UiTextIds.GAME_CITYNPC_0165), false, 0u, 0u),
            new CityNpcEncounterDefinition(
                311u, CityNpcEncounterCategory.TacticalPuzzle, "guiyuan_sparring",
                UiText.Get(UiTextIds.GAME_CITYNPC_0166), UiText.Get(UiTextIds.GAME_CITYNPC_0167),
                UiText.Get(UiTextIds.GAME_CITYNPC_0168),
                UiText.Get(UiTextIds.GAME_CITYNPC_0169), UiText.Get(UiTextIds.GAME_CITYNPC_0170),
                UiText.Get(UiTextIds.GAME_CITYNPC_0171), true, 1u, 4u),
            new CityNpcEncounterDefinition(
                312u, CityNpcEncounterCategory.TacticalPuzzle, "guiyuan_sparring",
                UiText.Get(UiTextIds.GAME_CITYNPC_0172), UiText.Get(UiTextIds.GAME_CITYNPC_0173),
                UiText.Get(UiTextIds.GAME_CITYNPC_0174),
                UiText.Get(UiTextIds.GAME_CITYNPC_0175), UiText.Get(UiTextIds.GAME_CITYNPC_0176),
                UiText.Get(UiTextIds.GAME_CITYNPC_0177), true, 3u, 6u),
            new CityNpcEncounterDefinition(
                313u, CityNpcEncounterCategory.TacticalPuzzle, "guiyuan_sparring",
                UiText.Get(UiTextIds.GAME_CITYNPC_0178), UiText.Get(UiTextIds.GAME_CITYNPC_0179),
                UiText.Get(UiTextIds.GAME_CITYNPC_0180),
                UiText.Get(UiTextIds.GAME_CITYNPC_0181), UiText.Get(UiTextIds.GAME_CITYNPC_0182),
                UiText.Get(UiTextIds.GAME_CITYNPC_0183), true, 2u, 5u),
            new CityNpcEncounterDefinition(
                321u, CityNpcEncounterCategory.CharacterTale, "guiyuan_constable",
                UiText.Get(UiTextIds.GAME_CITYNPC_0184), UiText.Get(UiTextIds.GAME_CITYNPC_0185),
                UiText.Get(UiTextIds.GAME_CITYNPC_0186),
                UiText.Get(UiTextIds.GAME_CITYNPC_0187),
                UiText.Get(UiTextIds.GAME_CITYNPC_0188),
                UiText.Get(UiTextIds.GAME_CITYNPC_0189), true, 2u, 5u, "00_reference_topright_boy"),
            new CityNpcEncounterDefinition(
                322u, CityNpcEncounterCategory.CharacterTale, "guiyuan_herbalist",
                UiText.Get(UiTextIds.GAME_CITYNPC_0190), UiText.Get(UiTextIds.GAME_CITYNPC_0185),
                UiText.Get(UiTextIds.GAME_CITYNPC_0191),
                UiText.Get(UiTextIds.GAME_CITYNPC_0192),
                UiText.Get(UiTextIds.GAME_CITYNPC_0193),
                UiText.Get(UiTextIds.GAME_CITYNPC_0194), true, 3u, 6u, "03_lotus_healer_girl"),
            new CityNpcEncounterDefinition(
                323u, CityNpcEncounterCategory.CharacterTale, "guiyuan_ferryman",
                UiText.Get(UiTextIds.GAME_CITYNPC_0195), UiText.Get(UiTextIds.GAME_CITYNPC_0185),
                UiText.Get(UiTextIds.GAME_CITYNPC_0196),
                UiText.Get(UiTextIds.GAME_CITYNPC_0197),
                UiText.Get(UiTextIds.GAME_CITYNPC_0198),
                UiText.Get(UiTextIds.GAME_CITYNPC_0199), true, 1u, 4u, "10_crimson_spear_girl")
        });
        public static IReadOnlyList<CityNpcEncounterDefinition> Encounters => __EncountersLocCache.Value;

        /// <summary>周行舟 3 条不限时顺路捎物轻委托。</summary>
        private static readonly UiLocalizationCache<IReadOnlyList<CityNpcErrandDefinition>> __ErrandsLocCache = new UiLocalizationCache<IReadOnlyList<CityNpcErrandDefinition>>(() => new[]
        {
            new CityNpcErrandDefinition(
                "errand_bajing_ink", UiText.Get(UiTextIds.GAME_CITYNPC_0200), 2u, UiText.Get(UiTextIds.GAME_GUILD_0251),
                UiText.Get(UiTextIds.GAME_CITYNPC_0201),
                UiText.Get(UiTextIds.GAME_CITYNPC_0202)),
            new CityNpcErrandDefinition(
                "errand_yuexi_rope", UiText.Get(UiTextIds.GAME_CITYNPC_0203), 3u, UiText.Get(UiTextIds.GAME_GUILD_0252),
                UiText.Get(UiTextIds.GAME_CITYNPC_0204),
                UiText.Get(UiTextIds.GAME_CITYNPC_0205)),
            new CityNpcErrandDefinition(
                "errand_biyuan_tea", UiText.Get(UiTextIds.GAME_CITYNPC_0206), 5u, UiText.Get(UiTextIds.GAME_GUILD_0253),
                UiText.Get(UiTextIds.GAME_CITYNPC_0207),
                UiText.Get(UiTextIds.GAME_CITYNPC_0208))
        });
        public static IReadOnlyList<CityNpcErrandDefinition> Errands => __ErrandsLocCache.Value;

        /// <summary>收藏系列队友同框 2 秒互动气泡（零数值羁绊，纯社交与收藏表达）。</summary>
        private static readonly UiLocalizationCache<IReadOnlyList<SeriesCoopBubbleLine>> __SeriesCoopBubblesLocCache = new UiLocalizationCache<IReadOnlyList<SeriesCoopBubbleLine>>(() => new[]
        {
            new SeriesCoopBubbleLine(UiText.Get(UiTextIds.GAME_CITYNPC_0209), "00_reference_topright_boy", "10_crimson_spear_girl", UiText.Get(UiTextIds.GAME_CITYNPC_0210)),
            new SeriesCoopBubbleLine(UiText.Get(UiTextIds.GAME_CITYNPC_0209), "10_crimson_spear_girl", "00_reference_topright_boy", UiText.Get(UiTextIds.GAME_CITYNPC_0211)),
            new SeriesCoopBubbleLine(UiText.Get(UiTextIds.GAME_CITYNPC_0209), "09_bamboo_archer_girl", "00_reference_topright_boy", UiText.Get(UiTextIds.GAME_CITYNPC_0212)),
            new SeriesCoopBubbleLine(UiText.Get(UiTextIds.GAME_CITYNPC_0209), "10_crimson_spear_girl", "09_bamboo_archer_girl", UiText.Get(UiTextIds.GAME_CITYNPC_0213)),
            new SeriesCoopBubbleLine(UiText.Get(UiTextIds.GAME_CITYNPC_0214), "01_ice_sword_girl", "02_fire_talisman_boy", UiText.Get(UiTextIds.GAME_CITYNPC_0215)),
            new SeriesCoopBubbleLine(UiText.Get(UiTextIds.GAME_CITYNPC_0214), "02_fire_talisman_boy", "01_ice_sword_girl", UiText.Get(UiTextIds.GAME_CITYNPC_0216)),
            new SeriesCoopBubbleLine(UiText.Get(UiTextIds.GAME_CITYNPC_0214), "15_water_dragon_scholar_boy", "01_ice_sword_girl", UiText.Get(UiTextIds.GAME_CITYNPC_0217)),
            new SeriesCoopBubbleLine(UiText.Get(UiTextIds.GAME_CITYNPC_0214), "15_water_dragon_scholar_boy", "02_fire_talisman_boy", UiText.Get(UiTextIds.GAME_CITYNPC_0218)),
            new SeriesCoopBubbleLine(UiText.Get(UiTextIds.GAME_CITYNPC_0219), "03_lotus_healer_girl", "05_celestial_musician_girl", UiText.Get(UiTextIds.GAME_CITYNPC_0220)),
            new SeriesCoopBubbleLine(UiText.Get(UiTextIds.GAME_CITYNPC_0219), "05_celestial_musician_girl", "03_lotus_healer_girl", UiText.Get(UiTextIds.GAME_CITYNPC_0221))
        });
        public static IReadOnlyList<SeriesCoopBubbleLine> SeriesCoopBubbles => __SeriesCoopBubblesLocCache.Value;

        public static CityNpcDefinition FindNpc(string npcId)
        {
            if (string.IsNullOrEmpty(npcId)) return null;
            for (int i = 0; i < Npcs.Count; ++i)
                if (string.Equals(Npcs[i].Id, npcId, StringComparison.Ordinal)) return Npcs[i];
            return null;
        }

        public static CityNpcEncounterDefinition FindEncounter(uint dungeonConfigId)
        {
            for (int i = 0; i < Encounters.Count; ++i)
                if (Encounters[i].DungeonConfigId == dungeonConfigId) return Encounters[i];
            return null;
        }

        public static List<CityNpcEncounterDefinition> FindEncountersForNpc(string npcId)
        {
            var result = new List<CityNpcEncounterDefinition>();
            if (string.IsNullOrEmpty(npcId)) return result;
            for (int i = 0; i < Encounters.Count; ++i)
                if (string.Equals(Encounters[i].HostNpcId, npcId, StringComparison.Ordinal))
                    result.Add(Encounters[i]);
            return result;
        }

        public static CityNpcErrandDefinition FindErrand(string errandId)
        {
            if (string.IsNullOrEmpty(errandId)) return null;
            for (int i = 0; i < Errands.Count; ++i)
                if (string.Equals(Errands[i].Id, errandId, StringComparison.Ordinal)) return Errands[i];
            return null;
        }

        public static string ResolveMapDisplayName(uint sceneConfigId) => sceneConfigId switch
        {
            1u => UiText.Get(UiTextIds.GAME_CITYNPC_0222),
            2u => UiText.Get(UiTextIds.GAME_GUILD_0251),
            3u => UiText.Get(UiTextIds.GAME_GUILD_0252),
            4u => UiText.Get(UiTextIds.WORLD_TIANYONG_0003),
            5u => UiText.Get(UiTextIds.GAME_GUILD_0253),
            _ => UiText.Get(UiTextIds.GAME_CITYNPC_0223)
        };

        /// <summary>按 (playerId, UTC+8 日期, 当前灵潮图) 确定性求取五行签文（纯趣味、零属性）。</summary>
        public static WuxingFortuneResult DrawWuxingFortune(ulong playerId, ulong serverNowMs, uint tideSceneConfigId)
        {
            long utc8Ms = (long)serverNowMs + 8L * 3600_000L;
            var dt = DateTimeOffset.FromUnixTimeMilliseconds(Math.Max(0L, utc8Ms));
            string dateKey = $"{dt.Year:D4}-{dt.Month:D2}-{dt.Day:D2}";
            ulong dayOrdinal = (ulong)(dt.Year * 10000 + dt.Month * 100 + dt.Day);
            ulong mix = playerId ^ (dayOrdinal * 0x9E3779B97F4A7C15UL) ^ ((ulong)tideSceneConfigId * 0xBF58476D1CE4E5B9UL);
            mix ^= mix >> 30;
            mix *= 0xBF58476D1CE4E5B9UL;
            mix ^= mix >> 27;
            mix *= 0x94D049BB133111EBUL;
            mix ^= mix >> 31;

            int elementIdx = (int)(mix % 5UL);
            string[] elements = { UiText.Get(UiTextIds.GAME_CITYNPC_0224), UiText.Get(UiTextIds.GAME_CITYNPC_0225), UiText.Get(UiTextIds.GAME_CITYNPC_0226), UiText.Get(UiTextIds.GAME_CITYNPC_0227), UiText.Get(UiTextIds.GAME_CITYNPC_0228) };
            string[] grades = { UiText.Get(UiTextIds.GAME_CITYNPC_0229), UiText.Get(UiTextIds.GAME_CITYNPC_0230), UiText.Get(UiTextIds.GAME_CITYNPC_0231), UiText.Get(UiTextIds.GAME_CITYNPC_0232), UiText.Get(UiTextIds.GAME_CITYNPC_0233) };
            string[] verses =
            {
                UiText.Get(UiTextIds.GAME_CITYNPC_0234),
                UiText.Get(UiTextIds.GAME_CITYNPC_0235),
                UiText.Get(UiTextIds.GAME_CITYNPC_0236),
                UiText.Get(UiTextIds.GAME_CITYNPC_0237),
                UiText.Get(UiTextIds.GAME_CITYNPC_0238)
            };
            string[] tags = { UiText.Get(UiTextIds.GAME_CITYNPC_0239), UiText.Get(UiTextIds.GAME_CITYNPC_0240), UiText.Get(UiTextIds.GAME_CITYNPC_0241), UiText.Get(UiTextIds.GAME_CITYNPC_0242), UiText.Get(UiTextIds.GAME_CITYNPC_0243) };
            string tideHint = tideSceneConfigId > 1u
                ? UiText.Format(UiTextIds.GAME_CITYNPC_0244,ResolveMapDisplayName(tideSceneConfigId))
                : UiText.Get(UiTextIds.GAME_CITYNPC_0245);
            int gradeIdx = (int)((mix >> 8) % (ulong)grades.Length);
            return new WuxingFortuneResult(dateKey, elements[elementIdx], grades[gradeIdx], verses[elementIdx], tideHint, tags[elementIdx]);
        }

        /// <summary>根据权威属性面板与辅助疗盾加成，确定性推导人物「擅长流派标签」（零数值影响）。</summary>
        public static string DeriveBuildStyleTag(global::AttributePanelInfo panel)
        {
            if (panel == null) return UiText.Get(UiTextIds.GAME_CITYNPC_0013);
            ulong body = 0, spirit = 0, power = 0, agility = 0;
            for (int i = 0; i < panel.Dimensions.Count; ++i)
            {
                var d = panel.Dimensions[i];
                if (d == null) continue;
                string name = d.Name ?? "";
                if (name.Contains(UiText.Get(UiTextIds.GAME_CITYNPC_0246))) body += d.Allocated;
                else if (name.Contains(UiText.Get(UiTextIds.UI_BATTLE_0205))) spirit += d.Allocated;
                else if (name.Contains(UiText.Get(UiTextIds.GAME_CITYNPC_0247))) power += d.Allocated;
                else if (name.Contains(UiText.Get(UiTextIds.GAME_CITYNPC_0248))) agility += d.Allocated;
            }
            double healBps = panel.SupportEffects?.Healing?.Complete == true ? panel.SupportEffects.Healing.TotalBonusBps : 0d;
            double shieldBps = panel.SupportEffects?.Shield?.Complete == true ? panel.SupportEffects.Shield.TotalBonusBps : 0d;
            if (healBps + shieldBps >= 2000d && body + spirit >= power) return UiText.Get(UiTextIds.GAME_CITYNPC_0249);
            ulong total = body + spirit + power + agility;
            if (total == 0) return UiText.Get(UiTextIds.GAME_CITYNPC_0250);
            ulong max = Math.Max(Math.Max(body, spirit), Math.Max(power, agility));
            if (max * 100UL < total * 40UL) return UiText.Get(UiTextIds.GAME_CITYNPC_0013);
            if (max == power) return UiText.Get(UiTextIds.GAME_CITYNPC_0251);
            if (max == spirit) return UiText.Get(UiTextIds.GAME_CITYNPC_0252);
            if (max == agility) return UiText.Get(UiTextIds.GAME_CITYNPC_0253);
            return UiText.Get(UiTextIds.GAME_CITYNPC_0254);
        }

        /// <summary>匹配同屏/同队收藏系列人物，生成 2 秒同游互动气泡（零数值羁绊）。</summary>
        public static bool TryMatchSeriesCoopBubble(string localAppearanceId, IReadOnlyList<string> companionAppearanceIds,
            int seed, out SeriesCoopBubbleLine matched)
        {
            matched = default;
            if (string.IsNullOrEmpty(localAppearanceId) || companionAppearanceIds == null || companionAppearanceIds.Count == 0)
                return false;
            var candidates = new List<SeriesCoopBubbleLine>();
            for (int i = 0; i < SeriesCoopBubbles.Count; ++i)
            {
                var line = SeriesCoopBubbles[i];
                if (!string.Equals(line.SpeakerAppearanceId, localAppearanceId, StringComparison.Ordinal))
                    continue;
                for (int j = 0; j < companionAppearanceIds.Count; ++j)
                {
                    if (string.Equals(companionAppearanceIds[j], line.PartnerAppearanceId, StringComparison.Ordinal))
                    {
                        candidates.Add(line);
                        break;
                    }
                }
            }
            if (candidates.Count == 0) return false;
            int idx = Math.Abs(seed) % candidates.Count;
            matched = candidates[idx];
            return true;
        }
    }
}
