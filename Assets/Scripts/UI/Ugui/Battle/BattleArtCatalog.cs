using System;
using System.Collections.Generic;
using MmorpgClient.Game.Battle.Presentation;
using UnityEngine;
using MmorpgClient.World;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>切好格的序列帧条(角色动作 / 特效 / 跑步条)。</summary>
    public sealed class StripAnim : IDisposable
    {
        public Sprite[] Frames;
        internal QdaoHdResources.Lease HdLease;
        internal QdaoActionResources.Lease ActionLease;
        public bool RequiresLease => HdLease != null || ActionLease != null;
        /// <summary>Authored impact/release frame (zero based), or -1 for the legacy timing.</summary>
        public int EventFrame = -1;
        /// <summary>Archive frames share the world's pixels-per-unit calibration across differently sized canvases.</summary>
        public bool UseWorldGeometry;
        public void Dispose()
        {
            var hd = HdLease; HdLease = null; hd?.Dispose();
            var action = ActionLease; ActionLease = null; action?.Dispose();
        }
        public float Fps = 10f;
        /// <summary>true = 资源只有 E 向、需要水平镜像显示。</summary>
        public bool Mirrored;
        public Vector2 Pivot = new Vector2(0.5f, 0.5f);

        public int Count => Frames?.Length ?? 0;
        public float DurationSeconds => ActionLease != null ? ActionLease.DurationSeconds : Count == 0 || Fps <= 0f ? 0f : Count / Fps;

        public int FrameIndexAt(float t01)
        {
            if (Count == 0) return 0;
            if (ActionLease?.FrameDurationsSeconds != null)
            {
                float at = Mathf.Clamp01(t01) * DurationSeconds;
                var durations = ActionLease.FrameDurationsSeconds;
                for (int i = 0; i < durations.Length; i++)
                {
                    if (at < durations[i]) return i;
                    at -= durations[i];
                }
                return Count - 1;
            }
            return Mathf.Clamp(Mathf.FloorToInt(Mathf.Clamp01(t01) * Count), 0, Count - 1);
        }

        /// <summary>按归一化进度取帧(末帧含)。</summary>
        public Sprite FrameAt(float t01)
        {
            if (Count == 0) return null;
            return Frames[FrameIndexAt(t01)];
        }
    }

    /// <summary>伤害数字字集(等宽单格,digits_meta.json 定义字符顺序)。</summary>
    public sealed class DigitFont
    {
        public Sprite[] Cells;
        public string Chars = string.Empty;
        public int CellWidth = 48;
        public int CellHeight = 64;

        public Sprite Lookup(char c)
        {
            if (Cells == null || string.IsNullOrEmpty(Chars)) return null;
            int i = Chars.IndexOf(c);
            return i >= 0 && i < Cells.Length ? Cells[i] : null;
        }

        /// <summary>每个字都有字格才算能画；缺一个就整串改用文字（如英文 "CRIT-123"），不能悄悄丢字。</summary>
        public bool CanRender(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char c in text) if (Lookup(c) == null) return false;
            return true;
        }
    }

    /// <summary>技能演出提示(客户端表 skill_presentation.json;缺表用启发式缺省)。</summary>
    public sealed class SkillPresentation
    {
        public uint SkillId;
        public string FxId = "slash_arc";
        /// <summary>attack | cast。</summary>
        public string Action = "attack";
        /// <summary>命中特效帧(0 基):播到该帧时触发本次结果表现。</summary>
        public int HitFrame = 3;
        /// <summary>可选飞行段;从人物释放事件开始,到达目标后再播 FxId。</summary>
        public string ProjectileFxId = string.Empty;
        public float FlightSeconds;
        /// <summary>可选：以图条pivot为旋转中心对齐实际轨迹；旧技能默认保持水平镜像。</summary>
        public bool AlignProjectileToPath;
        /// <summary>可选目标预示段;与飞行段一样不触发结果。</summary>
        public string TelegraphFxId = string.Empty;
        public float TelegraphSeconds;
        /// <summary>目标段贴脚底;旧映射缺省仍贴胸口。</summary>
        public bool TargetAtFeet;
        /// <summary>可选特效变色（技能特效衣柜染色，默认纯白无偏色）。</summary>
        public Color TintColor = Color.white;
        public bool IsCast => Action == "cast";
    }

    /// <summary>
    /// 战斗美术资源路径契约与降级策略(docs/design/battle-art-prompts.md §3;turn-battle-presentation.md §3/§5)
    /// —— 全部集中在这一处,缺图不报错、只回退:
    ///  - 角色动作帧条 Battle/Characters/&lt;id&gt;/&lt;action&gt;_{E,W}_strip:缺 W 用 E 镜像,缺动作返回 null(程序化动作);
    ///  - 怪物 Battle/Monsters/&lt;id&gt;/&lt;action&gt;_{E,W}_strip:缺图用程序化剪影;
    ///  - 玩家 idle:World/Characters/QdaoHeadbandBoy/walk_{E,W} 首帧;
    ///  - 特效 Battle/Fx/&lt;fxId&gt;_strip:方格横条,fps/pivot 读 ART_MANIFEST.json;
    ///  - 数字字集 Battle/UI/digits_&lt;variant&gt; + digits_meta.json;缺则 null(飘字退回 TMP 文本);
    ///  - buff 图标 Battle/Buff/&lt;id&gt;:缺则 null(字母块);
    ///  - 贴图按 Texture2D 读入后运行时 Sprite.Create 切格(与 QdaoBoySpriteAnimator 一致,不依赖 Sprite 导入设置)。
    /// </summary>
    public static class BattleArtCatalog
    {
        // ── 路径契约 ─────────────────────────────────────────
        public const string CharactersRoot = "Battle/Characters";
        public const string MonstersRoot = "Battle/Monsters";
        public const string FxRoot = "Battle/Fx";
        public const string UiRoot = "Battle/UI";
        public const string BuffRoot = "Battle/Buff";
        public const string BackgroundsRoot = "Battle/Backgrounds";
        public const string ManifestPath = "Battle/ART_MANIFEST";
        public const string DigitsMetaPath = "Battle/UI/digits_meta";
        public const string SkillPresentationPath = "Battle/skill_presentation";
        public const string AdditiveShaderPath = "Battle/Shaders/BattleUiAdditive";

        public const string PlayerWalkRoot = "World/Characters/QdaoHeadbandBoy";
        public const string DefaultCharacterId = QdaoCharacterCatalog.DefaultId;

        public const string ArenaBackgroundPath = "UI/Ugui/Battle/Backgrounds/qdao_battle_arena_cloud_terrace_2560x1080_v1";
        public const string EntryLoadingPath = "UI/Ugui/Battle/Backgrounds/qdao_battle_entry_loading_2560x1080_v1";
        public const string EntryCloudsPath = "UI/Ugui/Battle/Overlays/qdao_battle_entry_clouds_fg_2560x1080_v1";
        public const string SceneBaguaOverlayPath = "UI/Ugui/Battle/Overlays/qdao_battle_scene_bagua_overlay_v1";
        public const string SpawnRingFriendlyPath = "UI/Ugui/Battle/Fx/qdao_battle_spawn_ring_friendly_1024_v1";
        public const string SpawnRingEnemyPath = "UI/Ugui/Battle/Fx/qdao_battle_spawn_ring_enemy_1024_v1";

        /// <summary>22 张 1024 立绘(玩家头像用:裁头部区域)。</summary>
        public const string PortraitsRoot = "UI/qdao_v3/characters";
        public static readonly string[] PortraitFiles =
        {
            "01_ice_sword_girl_v3", "02_fire_talisman_boy_v3", "03_lotus_healer_girl_v3",
            string.Empty, "05_celestial_musician_girl_v3", string.Empty,
            "07_moon_shadow_assassin_girl_v3", string.Empty, "09_bamboo_archer_girl_v3",
            "10_crimson_spear_girl_v3", "11_jade_fist_flat_top_boy_v3", "12_iron_saber_flat_top_boy_v3",
            "13_short_hair_wind_blade_girl_v3", "14_short_hair_snow_summoner_girl_v3", "15_water_dragon_scholar_boy_v3",
            "16_golden_bell_dancer_girl_v3", string.Empty, "18_desert_sun_monk_girl_v3",
            "19_spirit_beast_tamer_boy_v3", "20_star_formation_master_girl_v3", "21_lidazui_hair_cook_boy_v3",
            "22_lidazui_hair_waiter_saber_boy_v3",
        };
        /// <summary>立绘头部裁切框(归一化,x/y 从左上量;1024 立绘的头约在 x 33%~68%、y 6%~41%)。</summary>
        public static readonly Rect PortraitHeadCrop = new Rect(0.325f, 0.06f, 0.352f, 0.352f);

        /// <summary>角色/怪物帧条的 pivot(脚底基线)。</summary>
        public static readonly Vector2 FeetPivot = new Vector2(0.5f, 0.08f);
        public const float SpritePixelsPerUnit = 100f;

        public static readonly string[] CharacterActions = { "idle", "attack", "cast", "hit", "die", "win" };

        // ── 缓存 ────────────────────────────────────────────
        private static readonly Dictionary<string, Texture2D> s_textures = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Sprite> s_sprites = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, StripAnim> s_strips = new Dictionary<string, StripAnim>();
        private static readonly Dictionary<uint, Sprite> s_silhouettes = new Dictionary<uint, Sprite>();
        private static readonly Dictionary<string, DigitFont> s_digits = new Dictionary<string, DigitFont>();
        private static readonly HashSet<Sprite> s_runtimeSprites = new HashSet<Sprite>();
        private static readonly HashSet<UnityEngine.Object> s_loadedAssets = new HashSet<UnityEngine.Object>();
        private static Dictionary<uint, SkillPresentation> s_skillTable;
        private static ArtManifest s_manifest;
        private static bool s_manifestLoaded;
        private static Material s_flashMaterial;
        private static bool s_flashMaterialTried;
        private static Sprite s_shadow;
        private static Sprite s_ring;
        private static Sprite s_circle;

        /// <summary>清空缓存(编辑器域重载/资源热替换后调用)。</summary>
        public static void ResetCaches()
        {
            s_textures.Clear();
            s_sprites.Clear();
            s_strips.Clear();
            s_silhouettes.Clear();
            s_digits.Clear();
            s_runtimeSprites.Clear();
            s_loadedAssets.Clear();
            s_visibleBounds.Clear();
            s_skillTable = null;
            s_manifest = null;
            s_manifestLoaded = false;
            s_flashMaterial = null;
            s_flashMaterialTried = false;
            s_shadow = null;
            s_ring = null;
            s_circle = null;
        }

        private static bool IsTransientBattlePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            return path.StartsWith(MonstersRoot + "/", StringComparison.Ordinal) ||
                path.StartsWith(FxRoot + "/", StringComparison.Ordinal) ||
                path.StartsWith(CharactersRoot + "/", StringComparison.Ordinal) ||
                path.StartsWith(BuffRoot + "/", StringComparison.Ordinal) ||
                path.StartsWith(PortraitsRoot + "/", StringComparison.Ordinal) ||
                path == EntryLoadingPath ||
                path == EntryCloudsPath ||
                path == SpawnRingFriendlyPath ||
                path == SpawnRingEnemyPath;
        }

        private static void DestroyRuntimeObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        /// <summary>
        /// 释放单局战斗结束后不再需要的非 HUD 纹理与切帧缓存(怪物、特效、旧角色帧条、开场全屏图、光环、Buff 图标、怪物剪影)，
        /// 避免 WebGL / 小游戏连续战斗后堆内存只增不减；保留常驻战斗 HUD(UI 九宫、数字字集、竞技场背景、程序化圆环/阴影与配置表)。
        /// 仅在 BattleScreen.Close() 销毁全部单位与瞬态特效后调用。
        /// </summary>
        public static void ReleaseTransientBattleCaches()
        {
            var spritesToRelease = new HashSet<Sprite>();
            var assetTexturesToUnload = new HashSet<Texture2D>();
            var runtimeTexturesToDestroy = new HashSet<Texture2D>();

            foreach (var strip in s_strips.Values)
            {
                if (strip?.Frames == null) continue;
                foreach (var sprite in strip.Frames)
                {
                    if (ReferenceEquals(sprite, null)) continue;
                    spritesToRelease.Add(sprite);
                    if (sprite != null && sprite.texture != null) assetTexturesToUnload.Add(sprite.texture);
                }
            }
            s_strips.Clear();

            foreach (var sprite in s_silhouettes.Values)
            {
                if (ReferenceEquals(sprite, null)) continue;
                spritesToRelease.Add(sprite);
                if (sprite != null && sprite.texture != null) runtimeTexturesToDestroy.Add(sprite.texture);
            }
            s_silhouettes.Clear();

            List<string> removeSpriteKeys = null;
            foreach (var kv in s_sprites)
            {
                if (!IsTransientBattlePath(kv.Key)) continue;
                (removeSpriteKeys ??= new List<string>()).Add(kv.Key);
                var sprite = kv.Value;
                if (ReferenceEquals(sprite, null)) continue;
                spritesToRelease.Add(sprite);
                if (sprite != null && sprite.texture != null) assetTexturesToUnload.Add(sprite.texture);
            }
            if (removeSpriteKeys != null)
                foreach (var key in removeSpriteKeys) s_sprites.Remove(key);

            List<string> removeTextureKeys = null;
            foreach (var kv in s_textures)
            {
                if (!IsTransientBattlePath(kv.Key)) continue;
                (removeTextureKeys ??= new List<string>()).Add(kv.Key);
                if (kv.Value != null) assetTexturesToUnload.Add(kv.Value);
            }
            if (removeTextureKeys != null)
                foreach (var key in removeTextureKeys) s_textures.Remove(key);

            var retainedTextures = new HashSet<Texture2D>();
            foreach (var tex in s_textures.Values) if (tex != null) retainedTextures.Add(tex);
            foreach (var sprite in s_sprites.Values) if (sprite != null && sprite.texture != null) retainedTextures.Add(sprite.texture);
            foreach (var font in s_digits.Values)
                if (font?.Cells != null)
                    foreach (var cell in font.Cells)
                        if (cell != null && cell.texture != null) retainedTextures.Add(cell.texture);

            foreach (var sprite in spritesToRelease)
            {
                s_visibleBounds.Remove(sprite);
                if (s_runtimeSprites.Remove(sprite)) DestroyRuntimeObject(sprite);
                else if (s_loadedAssets.Remove(sprite) && sprite != null) Resources.UnloadAsset(sprite);
            }

            List<Sprite> deadBounds = null;
            foreach (var key in s_visibleBounds.Keys)
                if (key == null) (deadBounds ??= new List<Sprite>()).Add(key);
            if (deadBounds != null)
                foreach (var key in deadBounds) s_visibleBounds.Remove(key);

            foreach (var tex in runtimeTexturesToDestroy)
                if (tex != null && !retainedTextures.Contains(tex) && !s_loadedAssets.Contains(tex))
                    DestroyRuntimeObject(tex);
            foreach (var tex in assetTexturesToUnload)
                if (tex != null && !retainedTextures.Contains(tex) && s_loadedAssets.Remove(tex))
                    Resources.UnloadAsset(tex);
        }

        static BattleArtCatalog()
        {
            QdaoHdResources.SpriteReleased += sprite => s_visibleBounds.Remove(sprite);
            QdaoActionResources.SpriteReleased += sprite => s_visibleBounds.Remove(sprite);
        }

        // ── 朝向 / 身份 ──────────────────────────────────────

        /// <summary>阵营朝向:敌方在左上朝右下(E),我方在右下朝左上(W)。</summary>
        public static bool FacingEast(bool teamIsMine) => !teamIsMine;

        /// <summary>
        /// Historical non-player presentation identifiers. Player identities use the central
        /// saved-appearance mapping and current delivered artwork instead of this index.
        /// </summary>
        public static readonly string[] CharacterIds = BuildCharacterIds();

        private static string[] BuildCharacterIds()
        {
            var ids = new string[PortraitFiles.Length];
            for (int i = 0; i < PortraitFiles.Length; i++)
            {
                string name = PortraitFiles[i];
                ids[i] = name.EndsWith("_v3", StringComparison.Ordinal) ? name.Substring(0, name.Length - 3) : name;
            }
            return ids;
        }

        /// <summary>
        /// 玩家使用与选角、世界一致的存档外观兼容映射；灵宠优先使用权威幻化资源键，缺图回退原宠。
        /// </summary>
        public static string CharacterIdFor(BattleActorState actor)
        {
            if (VisualPetTableId(actor) != 0 || actor?.ActorType == eBattleActorType.BattleActorTypePet)
                return VisualPetArtId(actor) ?? QdaoPetCatalog.UnknownIdentity;
            if (actor != null && actor.ActorType == eBattleActorType.BattleActorTypePlayer)
                return QdaoCharacterCatalog.ResolveRole(actor.ClassId, actor.Gender, actor.AppearanceId);
            if (actor == null || CharacterIds.Length == 0) return DefaultCharacterId;
            int index = BattleHudLogic.PortraitIndexFor(actor.ActorId, CharacterIds.Length);
            return CharacterIds[index];
        }

        /// <summary>解析灵宠战斗展示用 QdaoPetCatalog ID：优先使用已穿戴幻化资源键，缺图安全回退原宠。</summary>
        public static string VisualPetArtId(BattleActorState actor)
        {
            if (actor == null) return null;
            if (actor.ActorType == eBattleActorType.BattleActorTypePet && !string.IsNullOrEmpty(actor.PetCosmeticArtKey))
            {
                var cosmeticEntry = QdaoPetCatalog.Find(actor.PetCosmeticArtKey);
                if (cosmeticEntry != null) return cosmeticEntry.id;
            }
            uint petTableId = VisualPetTableId(actor);
            return petTableId != 0 ? QdaoPetCatalog.Resolve(petTableId)?.id : null;
        }

        /// <summary>无独立怪物贴图的首领试炼怪物复用宝宝美术库(仅视觉与头像，不影响捕捉判定)。</summary>
        public static uint ResolveMonsterVisualPetTableId(uint monsterTableId)
        {
            switch (monsterTableId)
            {
                case 101: return 12; // 破阵首领 → 苍嶂麟
                case 102: return 17; // 回春护卫 → 露华灵
                case 117: return 12; // 护卫救援的破阵首领（外观同 101）
                case 118: return 17; // 护卫救援的回春护卫（外观同 102）
                case 103: return 8;  // 护势护卫 → 桂灯童
                case 104: return 10; // 灵障首领 → 岚铎仙
                case 105: return 18; // 灵障护卫 → 绯耳灵
                case 106: return 6;  // 玄毒首领 → 绛铃
                case 107: return 16; // 缚灵护卫 → 月弦师
                // 卷四·三境明雷首领与护卫复用宝宝库高清立绘
                case 111: return 10; // 风眼妖尊 → 岚铎仙
                case 112: return 20; // 疾风护卫 → 芽铃童
                case 113: return 12; // 水镜妖尊 → 苍嶂麟
                case 114: return 6;  // 钟鼓护卫 → 绛铃
                case 115: return 18; // 潮汐妖尊 → 绯耳灵
                case 116: return 18; // 赶海护卫 → 绯耳灵
                // 帮战灵脉没人驻守时出战的守卫(沧澜港 / 青岚镇 / 月汐湾)
                case 401: return 10; // 岚铎仙
                case 402: return 12; // 苍嶂麟
                case 403: return 16; // 月弦师
                // 109(策应卫·破军)、110(策应卫·鼓噪)已接入专属 Battle/Monsters/{109,110} 帧条与头像，不再借用宝宝视觉
                default: return 0;
            }
        }

        /// <summary>判断怪物名是否为空或服务端通用占位名（兼容历史中文与服务端 @@i18n 令牌，不依赖当前 UI 语种）。</summary>
        public static bool IsGenericMonsterName(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            if (string.Equals(name, "野怪", StringComparison.Ordinal)) return true;
            if (string.Equals(name, UiText.WireTokenPrefix + UiTextIds.SERVER_BATTLE_MONSTER_FALLBACK_NAME.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
                return true;
            return UiText.TryGet(UiTextIds.SERVER_BATTLE_MONSTER_FALLBACK_NAME, out string localizedFallback)
                && string.Equals(name, localizedFallback, StringComparison.Ordinal);
        }

        /// <summary>首领试炼怪物默认展示名(服务器未下发专名或仍为通用"野怪"时使用)。</summary>
        public static string ResolveMonsterDisplayName(uint monsterTableId)
        {
            switch (monsterTableId)
            {
                case 101: return UiText.Get(UiTextIds.UI_BATTLE_0474);
                case 102: return UiText.Get(UiTextIds.GAME_CORELOOP_0043);
                case 117: return UiText.Get(UiTextIds.UI_BATTLE_0474);    // 护卫救援的破阵首领（外观同 101）
                case 118: return UiText.Get(UiTextIds.GAME_CORELOOP_0043); // 护卫救援的回春护卫（外观同 102）
                case 103: return UiText.Get(UiTextIds.GAME_CORELOOP_0047);
                case 104: return UiText.Get(UiTextIds.UI_BATTLE_0475);
                case 105: return UiText.Get(UiTextIds.GAME_CORELOOP_0051);
                case 106: return UiText.Get(UiTextIds.UI_BATTLE_0476);
                case 107: return UiText.Get(UiTextIds.UI_BATTLE_0477);
                case 109: return UiText.Get(UiTextIds.UI_BATTLE_0478);
                case 110: return UiText.Get(UiTextIds.UI_BATTLE_0479);
                case 111: return UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0017);
                case 112: return UiText.Get(UiTextIds.UI_BATTLE_0480);
                case 113: return UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0018);
                case 114: return UiText.Get(UiTextIds.UI_BATTLE_0481);
                case 115: return UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0019);
                case 116: return UiText.Get(UiTextIds.UI_BATTLE_0482);
                case 401:
                case 402:
                case 403: return UiText.Get(UiTextIds.GAME_GUILD_0319);
                default: return null;
            }
        }

        /// <summary>可捕捉野生单位与复用宝宝美术库的试炼怪物走宠物视觉管线(不改变捕捉判定)。</summary>
        public static uint VisualPetTableId(BattleActorState actor)
        {
            if (actor == null) return 0;
            if (actor.ActorType == eBattleActorType.BattleActorTypePet) return actor.PetTableId;
            if (actor.ActorType == eBattleActorType.BattleActorTypeMonster)
                return actor.CapturePetTableId != 0
                    ? actor.CapturePetTableId
                    : ResolveMonsterVisualPetTableId(actor.MonsterTableId);
            return 0;
        }

        /// <summary>Only real player actor IDs identify account roles; OwnerPlayerId belongs to pets.</summary>
        public static string CharacterIdFor(BattleActorState actor, Func<ulong, string> resolveCharacterId)
        {
            if (actor != null && actor.ActorType == eBattleActorType.BattleActorTypePlayer &&
                !string.IsNullOrEmpty(actor.AppearanceId))
                return QdaoCharacterCatalog.ResolveRole(actor.ClassId, actor.Gender, actor.AppearanceId);
            if (actor != null && actor.ActorType == eBattleActorType.BattleActorTypePlayer && actor.ClassId != 0)
                return QdaoCharacterCatalog.ResolveRole(actor.ClassId, actor.Gender);
            if (actor != null && actor.ActorType == eBattleActorType.BattleActorTypePlayer && resolveCharacterId != null)
            {
                var known = resolveCharacterId(actor.ActorId);
                if (!string.IsNullOrEmpty(known)) return QdaoCharacterCatalog.ResolveVisualId(known);
            }
            return CharacterIdFor(actor);
        }

        /// <summary>动作缺省帧率(battle-art-prompts.md §1)。</summary>
        public static float ActionFps(string action)
        {
            switch (action)
            {
                case "idle": return 6f;
                case "attack": return 12f;
                case "cast": return 10f;
                case "hit": return 12f;
                case "die": return 8f;
                case "win": return 8f;
                default: return 10f;
            }
        }

        // ── 角色 / 怪物 ──────────────────────────────────────

        /// <summary>角色动作帧条;缺 W 用 E 镜像;都缺返回 null(调用方走程序化动作)。</summary>
        public static StripAnim LoadCharacterAction(string characterId, string action, bool facingEast)
        {
            characterId = QdaoCharacterCatalog.ResolveVisualId(characterId);
            if (characterId == QdaoPetCatalog.UnknownIdentity || QdaoPetCatalog.Find(characterId) != null)
                return LoadArchivedAction(characterId, action, facingEast);
            var archived = LoadArchivedAction(characterId, action, facingEast);
            if (archived != null) return archived;
            var entry = QdaoCharacterCatalog.Find(characterId);
            var appearance = entry?.ResolveAppearance();
            // Registering the original identities must preserve their existing same-ID battle art
            // until the complete new appearance has passed acceptance.
            if (entry == null || (entry.IsOriginalRoster && appearance == null))
                return LoadDirectionalStrip($"{CharactersRoot}/{characterId}/{action}", action, facingEast);
            // V12 has an authored neutral stance; V11 retains its contact pose.
            // Missing archived actions keep the previous procedural fallback for this identity.
            if (action != "idle") return null;
            if (appearance == null) return null;
            return LoadRosterDirection(appearance, facingEast ? "E" : "W", false);
        }

        /// <summary>怪物动作帧条;缺独立怪物贴图时复用映射宝宝动作,仍缺返回 null(调用方用剪影)。</summary>
        public static StripAnim LoadMonsterAction(uint monsterId, string action, bool facingEast)
        {
            var direct = LoadDirectionalStrip($"{MonstersRoot}/{monsterId}/{action}", action, facingEast);
            if (direct != null) return direct;
            uint petId = ResolveMonsterVisualPetTableId(monsterId);
            string petArtId = petId != 0 ? QdaoPetCatalog.Resolve(petId)?.id : null;
            return string.IsNullOrEmpty(petArtId) ? null : LoadCharacterAction(petArtId, action, facingEast);
        }

        /// <summary>怪物头像(行动预告条);缺独立怪物头像时复用映射宝宝或 2D 骨骼怪物立绘,仍缺返回剪影。</summary>
        public static Sprite LoadMonsterPortrait(uint monsterId)
        {
            var direct = LoadSprite($"{MonstersRoot}/{monsterId}/portrait");
            if (direct != null) return direct;
            uint petId = ResolveMonsterVisualPetTableId(monsterId);
            if (petId != 0)
            {
                var petPortrait = QdaoPetCatalog.LoadPortrait(QdaoPetCatalog.Resolve(petId)?.id);
                if (petPortrait != null) return petPortrait;
            }
            if (Qdao2DSkeletalRigCatalog.TryResolveMonsterRigId(monsterId, out var monsterRigId))
            {
                var rigPortrait = LoadSprite(Qdao2DSkeletalRigCatalog.MonsterPortraitResourcePath(monsterRigId));
                if (rigPortrait != null) return rigPortrait;
            }
            return GetMonsterSilhouette(monsterId);
        }

        /// <summary>Default players use the current delivered identity and its authored run.</summary>
        public static StripAnim LoadPlayerWalk(bool facingEast)
            => LoadPlayerWalk(DefaultCharacterId, facingEast);

        /// <summary>Uses the selected character's four/eight real poses and independently authored E/W facings.</summary>
        public static StripAnim LoadPlayerWalk(string characterId, bool facingEast)
        {
            characterId = QdaoCharacterCatalog.ResolveVisualId(characterId);
            var archived = LoadArchivedAction(characterId, "run", facingEast);
            if (archived != null) return archived;
            if (characterId == QdaoPetCatalog.UnknownIdentity || QdaoPetCatalog.Find(characterId) != null) return null;
            var entry = QdaoCharacterCatalog.Find(characterId);
            if (entry == null) return string.IsNullOrEmpty(characterId) ? LoadPlayerWalk(facingEast) : null;
            var appearance = entry.ResolveAppearance();
            if (appearance == null) return null;
            return LoadRosterDirection(appearance, facingEast ? "E" : "W", true);
        }

        private static StripAnim LoadArchivedAction(string characterId, string action, bool facingEast)
        {
            var isPet = QdaoPetCatalog.Find(characterId) != null;
            var direction = isPet
                ? (facingEast ? "E" : "W")
                : QdaoActionResources.ResolveBattleDirection(characterId, facingEast);
            var lease = isPet
                ? QdaoPetCatalog.Acquire(characterId, action, direction)
                : QdaoActionResources.Acquire(characterId, action, direction);
            if (lease == null) return null;
            return new StripAnim { Frames = lease.Frames, Fps = lease.Fps, Pivot = lease.Pivot,
                EventFrame = lease.EventFrame, UseWorldGeometry = true, ActionLease = lease };
        }

        private static StripAnim LoadRosterDirection(QdaoCharacterCatalog.Appearance appearance, string direction, bool walk)
            => LoadRosterDirectionWithResources(appearance, direction, walk, Resources.Load<Texture2D>,
                texture => Resources.UnloadAsset(texture), QdaoCharacterCatalog.ResolveFallbackAppearance, true);

        // The HD branch uses the same actual loader in tests and production, with explicit texture ownership.
        private static StripAnim LoadRosterDirectionWithResources(QdaoCharacterCatalog.Appearance appearance, string direction, bool walk,
            Func<string, Texture2D> load, Action<Texture2D> release,
            Func<QdaoCharacterCatalog.Appearance, QdaoCharacterCatalog.Appearance> fallback, bool shared)
        {
            if (appearance == null) return null;
            if (appearance.IsHd)
            {
                var directionIndex = direction == "E" ? 2 : direction == "W" ? 6 : -1;
                var lease = QdaoHdResources.AcquireWithResources(appearance, directionIndex, load, release, shared);
                if (lease != null) return new StripAnim { Frames = walk ? lease.Walk : new[] { lease.Idle },
                    Fps = walk ? appearance.FramesPerSecond : ActionFps("idle"), Pivot = appearance.Pivot, HdLease = lease };
                var next = fallback(appearance);
                return next != null && next.Id == appearance.Id && next.Version < appearance.Version
                    ? LoadRosterDirectionWithResources(next, direction, walk, load, release, fallback, shared) : null;
            }
            string key = walk ? $"{appearance.CacheKey}/walk/{direction}#individual-frames" : $"{appearance.CacheKey}/idle_{direction}";
            if (TryGetCachedStrip(key, out var cached)) return cached;
            var frames = new Sprite[walk ? appearance.FrameCount : 1];
            for (var frame = 0; frame < frames.Length; frame++)
            {
                frames[frame] = LoadAppearanceFrame(appearance, walk ? appearance.FrameResourcePath(direction, frame) : appearance.IdleResourcePath(direction));
                if (frames[frame] == null) return null;
            }
            var result = new StripAnim { Frames = frames, Fps = walk ? appearance.FramesPerSecond : ActionFps("idle"), Pivot = FeetPivot };
            s_strips[key] = result;
            return result;
        }

        private static Sprite LoadAppearanceFrame(QdaoCharacterCatalog.Appearance appearance, string path)
        {
            string key = $"{appearance.CacheKey}/{path}#pose";
            if (TryGetCachedStrip(key, out var cached)) return cached?.Frames[0];
            var texture = Resources.Load<Texture2D>(path);
            var geometry = appearance.GeometryForResource(path);
            if (texture == null || texture.width != geometry.Width || texture.height != geometry.Height) return null;
            s_loadedAssets.Add(texture);
            var sprite = Sprite.Create(texture, new Rect(0f, 0f, geometry.Width, geometry.Height), geometry.Pivot,
                geometry.PixelsPerUnit, 0, SpriteMeshType.FullRect);
            sprite.name = path;
            s_runtimeSprites.Add(sprite);
            s_strips[key] = new StripAnim { Frames = new[] { sprite }, Fps = appearance.FramesPerSecond, Pivot = FeetPivot };
            return sprite;
        }

        /// <summary>HD sprite callers supply the Image's lifetime owner; lease-returning APIs support other explicit owners.</summary>
        public static Sprite LoadPlayerIdle(string characterId, bool facingEast, out bool mirrored, QdaoHdSpriteLeaseOwner owner = null)
        {
            characterId = QdaoCharacterCatalog.ResolveVisualId(characterId);
            if (QdaoCharacterCatalog.Find(characterId) == null)
            {
                mirrored = false;
                return string.IsNullOrEmpty(characterId) || characterId == DefaultCharacterId
                    ? LoadPlayerIdle(facingEast, out mirrored) : null;
            }
            using var idle = LoadCharacterAction(characterId, "idle", facingEast);
            mirrored = idle?.Mirrored ?? false;
            var sprite = idle?.Count > 0 ? idle.Frames[0] : null;
            if (idle?.RequiresLease == true && owner == null) return null;
            if (idle?.RequiresLease == true) owner.PrepareSprite(sprite);
            return sprite;
        }

        /// <summary>Default players use the same delivered standing pose as the world actor.</summary>
        public static Sprite LoadPlayerIdle(bool facingEast, out bool mirrored)
            => LoadPlayerIdle(DefaultCharacterId, facingEast, out mirrored);

        private static StripAnim LoadDirectionalStrip(string basePath, string action, bool facingEast)
        {
            float fps = ActionFps(action);
            string want = $"{basePath}_{(facingEast ? "E" : "W")}_strip";
            var strip = LoadStrip(want, 0, FeetPivot, fps);
            if (strip != null) return strip;

            string other = $"{basePath}_{(facingEast ? "W" : "E")}_strip";
            var fallback = LoadStrip(other, 0, FeetPivot, fps);
            if (fallback == null) return null;
            return new StripAnim { Frames = fallback.Frames, Fps = fallback.Fps, Pivot = fallback.Pivot, Mirrored = true };
        }

        // ── 特效 ────────────────────────────────────────────

        /// <summary>特效帧条(Battle/Fx/&lt;fxId&gt;_strip);fps/pivot 优先取 ART_MANIFEST;缺图 null。</summary>
        public static StripAnim LoadFx(string fxId)
        {
            if (string.IsNullOrEmpty(fxId)) return null;
            string path = $"{FxRoot}/{fxId}_strip";
            float fps = 12f;
            var pivot = new Vector2(0.5f, 0.5f);
            var entry = FindManifestEntry($"Fx/{fxId}_strip.png");
            if (entry != null)
            {
                if (entry.fps_hint > 0) fps = entry.fps_hint;
                if (entry.pivot != null && entry.pivot.Length >= 2) pivot = new Vector2(entry.pivot[0], entry.pivot[1]);
            }
            return LoadStrip(path, 0, pivot, fps);
        }

        /// <summary>技能 → 特效 id(表映射;缺映射按 skillId 轮换 fire_burst/ice_shard/lightning_strike;普攻 slash_arc)。</summary>
        public static string FxForSkill(uint skillId, bool isAttack = false)
            => ResolveSkillFx(skillId, isAttack).FxId;

        /// <summary>技能 → 特效/动作/命中帧（含演员已穿戴技能特效覆盖，缺图安全回退默认特效，零战斗逻辑影响）。</summary>
        public static SkillPresentation ResolveSkillFxForActor(BattleActorState actor, uint skillId, bool isAttack)
        {
            var basePres = ResolveSkillFx(skillId, isAttack);
            if (isAttack || actor == null || skillId == 0u || actor.EquippedSkillVfx == null ||
                !actor.EquippedSkillVfx.TryGetValue(skillId, out uint vfxId) || vfxId == 0u)
            {
                return basePres;
            }
            var row = MmorpgClient.Table.SkillVfxCosmeticTableManager.Instance.FindById(vfxId);
            if (row == null || row.SkillTableId != skillId) return basePres;
            string fxId = !string.IsNullOrEmpty(row.FxId) && LoadFx(row.FxId) != null ? row.FxId : basePres.FxId;
            string projFxId = !string.IsNullOrEmpty(row.ProjectileFxId) && LoadFx(row.ProjectileFxId) != null
                ? row.ProjectileFxId : basePres.ProjectileFxId;
            string teleFxId = !string.IsNullOrEmpty(row.TelegraphFxId) && LoadFx(row.TelegraphFxId) != null
                ? row.TelegraphFxId : basePres.TelegraphFxId;
            var tint = MmorpgClient.Game.Appearance.WardrobeCosmeticModels.TryParseTintHex(row.TintHex, out float r, out float g, out float b)
                ? new Color(r, g, b, 1f) : Color.white;
            return new SkillPresentation
            {
                SkillId = basePres.SkillId,
                FxId = fxId,
                Action = basePres.Action,
                HitFrame = basePres.HitFrame,
                ProjectileFxId = projFxId,
                FlightSeconds = basePres.FlightSeconds,
                AlignProjectileToPath = basePres.AlignProjectileToPath,
                TelegraphFxId = teleFxId,
                TelegraphSeconds = basePres.TelegraphSeconds,
                TargetAtFeet = basePres.TargetAtFeet,
                TintColor = tint,
            };
        }

        /// <summary>技能 → 特效/动作/命中帧;缺表按 id 启发式分派(普攻斩击,技能三系轮换)。</summary>
        public static SkillPresentation ResolveSkillFx(uint skillId, bool isAttack)
        {
            if (!isAttack)
            {
                EnsureSkillTable();
                if (s_skillTable != null && s_skillTable.TryGetValue(skillId, out var found)) return found;
            }
            if (isAttack || skillId == 0)
                return new SkillPresentation { SkillId = skillId, FxId = "slash_arc", Action = "attack", HitFrame = 3 };
            if (skillId == TurnPlan.MirrorCopySkillId)
                return new SkillPresentation { SkillId = skillId, FxId = "mirror_copy_cast", Action = "cast", HitFrame = 3 };

            string[] cycle = { "fire_burst", "ice_shard", "lightning_strike" };
            return new SkillPresentation
            {
                SkillId = skillId,
                FxId = cycle[(int)(skillId % (uint)cycle.Length)],
                Action = "cast",
                HitFrame = 3,
            };
        }

        // ── UI / 数字 / buff ────────────────────────────────

        /// <summary>buff 图标(Battle/Buff/&lt;id&gt;);缺图 null(调用方画字母块)。</summary>
        public static Sprite LoadBuffIcon(uint buffId) => LoadSprite($"{BuffRoot}/{buffId}");

        /// <summary>数字字集(normal/crit/heal/miss);贴图或 meta 缺失返回 null。</summary>
        public static DigitFont LoadDigits(string variant)
        {
            if (string.IsNullOrEmpty(variant)) variant = "normal";
            if (s_digits.TryGetValue(variant, out var cached)) return cached;

            DigitFont font = null;
            var tex = LoadTexture($"{UiRoot}/digits_{variant}");
            if (tex != null)
            {
                int cellW = 48, cellH = 64;
                // 字集贴图的字格顺序（与 digits_meta.json 的 chars_string 一致），是贴图布局不是文案，不随语种变。
                string chars = "0123456789-+闪暴击";
                var meta = LoadJson<DigitsMeta>(DigitsMetaPath);
                if (meta != null)
                {
                    if (meta.cell_width > 0) cellW = meta.cell_width;
                    if (meta.cell_height > 0) cellH = meta.cell_height;
                    if (!string.IsNullOrEmpty(meta.chars_string)) chars = meta.chars_string;
                }
                var cells = SliceCells(tex, cellW, cellH, new Vector2(0.5f, 0.5f), $"digits_{variant}");
                if (cells != null && cells.Length > 0)
                    font = new DigitFont { Cells = cells, Chars = chars, CellWidth = cellW, CellHeight = cellH };
            }
            s_digits[variant] = font;
            return font;
        }

        /// <summary>UI 底图(panel_9slice / button_9slice / bar_slot / command_ring),九宫边距读 manifest。</summary>
        public static Sprite LoadUiSprite(string name)
        {
            string key = $"{UiRoot}/{name}";
            if (TryGetCachedSprite(key, out var cached)) return cached;

            Sprite sprite = null;
            var tex = LoadTexture(key);
            if (tex != null)
            {
                var border = Vector4.zero;
                var entry = FindManifestEntry($"UI/{name}.png");
                if (entry?.border_9slice_lbrt != null && entry.border_9slice_lbrt.Length >= 4)
                {
                    border = new Vector4(entry.border_9slice_lbrt[0], entry.border_9slice_lbrt[1],
                        entry.border_9slice_lbrt[2], entry.border_9slice_lbrt[3]);
                }
                sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f),
                    SpritePixelsPerUnit, 0, SpriteMeshType.FullRect, border);
                sprite.name = $"battle_ui_{name}";
                s_runtimeSprites.Add(sprite);
            }
            s_sprites[key] = sprite;
            return sprite;
        }

        private static bool TryGetCachedSprite(string key, out Sprite sprite)
        {
            if (!s_sprites.TryGetValue(key, out sprite)) return false;
            // 真正的缺图仍缓存 null；已销毁的 Unity 对象及失效贴图必须重新加载。
            if (ReferenceEquals(sprite, null)) return true;
            if (sprite != null && sprite.texture != null) return true;
            s_sprites.Remove(key);
            sprite = null;
            return false;
        }
        /// <summary>通用单图:先按 Sprite 读,再退回 Texture2D 整图建 Sprite;缺图 null。</summary>
        public static Sprite LoadSprite(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return null;
            if (TryGetCachedSprite(resourcePath, out var cached)) return cached;

            Sprite sprite = null;
            try
            {
                sprite = Resources.Load<Sprite>(resourcePath);
                if (sprite != null)
                {
                    s_loadedAssets.Add(sprite);
                    if (sprite.texture != null) s_loadedAssets.Add(sprite.texture);
                }
                else
                {
                    var tex = LoadTexture(resourcePath);
                    if (tex != null)
                    {
                        sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f),
                            SpritePixelsPerUnit, 0, SpriteMeshType.FullRect);
                        sprite.name = resourcePath;
                        s_runtimeSprites.Add(sprite);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[BattleArtCatalog] Failed to load {resourcePath}: {e.Message}");
                sprite = null;
            }
            s_sprites[resourcePath] = sprite;
            return sprite;
        }

        /// <summary>出生光环(目标高亮/入场用);缺图 null。</summary>
        public static Sprite LoadSpawnRing(bool teamIsMine)
            => LoadSprite(teamIsMine ? SpawnRingFriendlyPath : SpawnRingEnemyPath);

        /// <summary>入场云层前景(开场扫过);缺图 null。</summary>
        public static Sprite LoadEntryClouds() => LoadSprite(EntryCloudsPath);

        /// <summary>实景战斗地面八卦祥云阵半透明叠加层;缺图 null。</summary>
        public static Sprite LoadSceneBaguaOverlay() => LoadSprite(SceneBaguaOverlayPath);

        /// <summary>Known players use their approved role portrait; other actors retain the existing portrait fallback.</summary>
        public static Sprite LoadPlayerPortrait(BattleActorState actor, Func<ulong, string> resolveCharacterId)
        {
            if (actor == null) return null;
            if (VisualPetTableId(actor) != 0 || actor.ActorType == eBattleActorType.BattleActorTypePet)
                return QdaoPetCatalog.LoadPortrait(VisualPetArtId(actor)) ?? GetMonsterSilhouette(VisualPetTableId(actor));
            string characterId = CharacterIdFor(actor, resolveCharacterId);
            var entry = QdaoCharacterCatalog.Find(characterId);
            if (entry == null) return null;
            // Missing or unapproved explicit identities never borrow another portrait.
            return QdaoCharacterCatalog.LoadPortrait(characterId);
        }

        /// <summary>Before an actor snapshot arrives, use the current delivery's generic player portrait.</summary>
        public static Sprite LoadPlayerPortrait(ulong actorId)
            => QdaoCharacterCatalog.LoadPortrait(DefaultCharacterId);

        private static Sprite LoadLegacyPlayerPortrait(int index)
        {
            if (index < 0 || index >= PortraitFiles.Length) return null;
            string key = $"{PortraitsRoot}/{PortraitFiles[index]}#head";
            if (TryGetCachedSprite(key, out var cached)) return cached;

            Sprite sprite = null;
            var tex = LoadTexture($"{PortraitsRoot}/{PortraitFiles[index]}");
            if (tex != null)
            {
                float w = tex.width, h = tex.height;
                var crop = PortraitHeadCrop;
                // Rect 的 y 从左上量,Sprite.Create 的 rect 原点在左下
                var rect = new Rect(crop.x * w, h - (crop.y + crop.height) * h, crop.width * w, crop.height * h);
                sprite = Sprite.Create(tex, rect, new Vector2(0.5f, 0.5f), SpritePixelsPerUnit, 0, SpriteMeshType.FullRect);
                sprite.name = $"portrait_head_{index:00}";
                s_runtimeSprites.Add(sprite);
            }
            s_sprites[key] = sprite;
            return sprite;
        }

        /// <summary>程序化圆环(128×128,内径 78%;回合倒计时的径向填充用)。</summary>
        public static Sprite RingSprite
        {
            get
            {
                if (s_ring != null) return s_ring;
                s_ring = MakeDisc(128, 0.78f, "battle_ring");
                return s_ring;
            }
        }

        /// <summary>程序化实心圆(128×128;命令环按钮底/头像遮罩缺图时用)。</summary>
        public static Sprite CircleSprite
        {
            get
            {
                if (s_circle != null) return s_circle;
                s_circle = MakeDisc(128, 0f, "battle_circle");
                return s_circle;
            }
        }

        private static Sprite MakeDisc(int size, float innerRatio, string name)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f, r = size * 0.5f - 1f, ri = r * innerRatio;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a = Mathf.Clamp01(r - d + 0.5f);
                    if (ri > 0f) a *= Mathf.Clamp01(d - ri + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), SpritePixelsPerUnit, 0, SpriteMeshType.FullRect);
            sprite.name = name;
            return sprite;
        }

        // ── 程序化占位 ──────────────────────────────────────

        /// <summary>受击闪白用加色材质(Battle/UiAdditive);shader 缺失返回 null(调用方退回 alpha 闪)。</summary>
        public static Material FlashMaterial
        {
            get
            {
                if (s_flashMaterialTried) return s_flashMaterial;
                s_flashMaterialTried = true;
                try
                {
                    var shader = Resources.Load<Shader>(AdditiveShaderPath);
                    if (shader == null) shader = Shader.Find("Battle/UiAdditive");
                    if (shader != null && shader.isSupported)
                    {
                        s_flashMaterial = new Material(shader) { name = "BattleUiAdditive(runtime)" };
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[BattleArtCatalog] Flash material unavailable: {e.Message}");
                    s_flashMaterial = null;
                }
                return s_flashMaterial;
            }
        }

        /// <summary>脚底椭圆阴影(程序化 96×40 软边椭圆)。</summary>
        public static Sprite ShadowSprite
        {
            get
            {
                if (s_shadow != null) return s_shadow;
                const int w = 96, h = 40;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "battle_shadow", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[w * h];
                float cx = (w - 1) * 0.5f, cy = (h - 1) * 0.5f;
                float rx = w * 0.48f, ry = h * 0.46f;
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        float dx = (x - cx) / rx, dy = (y - cy) / ry;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Clamp01((1f - d) / 0.35f); // 边缘 35% 渐隐
                        a = a * a * (3f - 2f * a);
                        px[y * w + x] = new Color32(0, 0, 0, (byte)(a * 255f));
                    }
                }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                s_shadow = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), SpritePixelsPerUnit, 0, SpriteMeshType.FullRect);
                s_shadow.name = "battle_shadow";
                return s_shadow;
            }
        }

        /// <summary>
        /// 怪物程序化剪影(128×160):深色轮廓 + 浅色描边 + 发光眼睛,形状按 id 哈希取变体
        /// (耳朵/犄角/体型),同 id 稳定。缺图占位,不追求美观。
        /// </summary>
        public static Sprite GetMonsterSilhouette(uint monsterId)
        {
            if (s_silhouettes.TryGetValue(monsterId, out var cached)) return cached;

            const int w = 128, h = 160;
            uint seed = monsterId * 2654435761u + 0x9E3779B9u;
            int variant = (int)((seed >> 8) % 4u);          // 0 圆胖 1 高瘦 2 尖耳 3 犄角
            int eyeVariant = (int)((seed >> 16) % 4u);
            Color32 body = new Color32(28, 24, 46, 255);
            Color32 edge = new Color32(96, 86, 140, 255);
            Color32[] eyePalette =
            {
                new Color32(255, 70, 60, 255), new Color32(255, 214, 80, 255),
                new Color32(90, 230, 255, 255), new Color32(120, 255, 130, 255),
            };
            Color32 eye = eyePalette[eyeVariant];

            float bodyCx = w * 0.5f, bodyCy = variant == 1 ? 58f : 52f;
            float bodyRx = variant == 1 ? 30f : 42f, bodyRy = variant == 1 ? 46f : 40f;
            float headCx = w * 0.5f, headCy = variant == 1 ? 118f : 110f, headR = variant == 1 ? 26f : 34f;

            var mask = new float[w * h]; // 1 = 实体
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float m = 0f;
                    m = Mathf.Max(m, Ellipse(x, y, bodyCx, bodyCy, bodyRx, bodyRy));
                    m = Mathf.Max(m, Ellipse(x, y, headCx, headCy, headR, headR));
                    // 脚
                    m = Mathf.Max(m, Ellipse(x, y, bodyCx - 22f, 16f, 16f, 10f));
                    m = Mathf.Max(m, Ellipse(x, y, bodyCx + 22f, 16f, 16f, 10f));
                    if (variant == 2)
                    {
                        // 尖耳:两只三角
                        m = Mathf.Max(m, Triangle(x, y, headCx - 30f, headCy + 14f, headCx - 6f, headCy + 26f, headCx - 24f, headCy + 46f));
                        m = Mathf.Max(m, Triangle(x, y, headCx + 30f, headCy + 14f, headCx + 6f, headCy + 26f, headCx + 24f, headCy + 46f));
                    }
                    else if (variant == 3)
                    {
                        // 犄角
                        m = Mathf.Max(m, Triangle(x, y, headCx - 26f, headCy + 20f, headCx - 12f, headCy + 24f, headCx - 30f, headCy + 48f));
                        m = Mathf.Max(m, Triangle(x, y, headCx + 26f, headCy + 20f, headCx + 12f, headCy + 24f, headCx + 30f, headCy + 48f));
                    }
                    mask[y * w + x] = m;
                }
            }

            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float m = mask[y * w + x];
                    if (m <= 0f) { px[y * w + x] = new Color32(0, 0, 0, 0); continue; }
                    // 描边:邻域 2px 内有空像素
                    bool isEdge = false;
                    for (int oy = -2; oy <= 2 && !isEdge; oy++)
                    {
                        for (int ox = -2; ox <= 2; ox++)
                        {
                            int nx = x + ox, ny = y + oy;
                            if (nx < 0 || ny < 0 || nx >= w || ny >= h || mask[ny * w + nx] <= 0f) { isEdge = true; break; }
                        }
                    }
                    px[y * w + x] = isEdge ? edge : body;
                }
            }
            // 眼睛发光
            float eyeY = headCy + 4f, eyeDx = headR * 0.42f;
            PaintGlow(px, w, h, headCx - eyeDx, eyeY, 7f, eye);
            PaintGlow(px, w, h, headCx + eyeDx, eyeY, 7f, eye);

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = $"monster_silhouette_{monsterId}", wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.02f), SpritePixelsPerUnit, 0, SpriteMeshType.FullRect);
            sprite.name = tex.name;
            s_runtimeSprites.Add(sprite);
            s_silhouettes[monsterId] = sprite;
            return sprite;
        }

        // ── 可见范围测量(名牌贴头顶用) ──────────────────────

        private static readonly Dictionary<Sprite, Rect> s_visibleBounds = new();

        /// <summary>
        /// 立绘可见顶点到脚底(sprite pivot)的高度,换算到 bodyHeight(sprite 整格显示高)下的设计像素。
        /// 贴图多数不可读(isReadable=0),走 Blit → 临时 RT → ReadPixels 的 GPU 回读,按 1/4 分辨率扫 alpha,
        /// 每张 sprite 只测一次(缓存)。任何失败返回 fallback。
        /// </summary>
        public static float MeasureVisibleTop(Sprite sprite, float bodyHeight, float fallback)
        {
            if (sprite == null || bodyHeight <= 0f) return fallback;
            var bounds = MeasureVisibleBounds(sprite);
            if (bounds.height <= 0f) return fallback;
            float pivot01 = sprite.rect.height > 0f ? sprite.pivot.y / sprite.rect.height : 0f;
            float top = (bounds.yMax - pivot01) * bodyHeight;
            return top > 0f ? top : fallback;
        }

        /// <summary>
        /// sprite 内不透明像素的包围盒(归一化到 sprite rect,y 从下往上,0..1);测不到返回空 Rect。
        /// </summary>
        public static Rect MeasureVisibleBounds(Sprite sprite)
        {
            if (sprite == null || sprite.texture == null) return default;
            var tex = sprite.texture;
            var r = sprite.rect;
            // 目录里的 Sprite 都是一次创建后长期缓存的,按 Sprite 引用缓存即可(同一帧条的不同帧各测各的)
            if (s_visibleBounds.TryGetValue(sprite, out var cached)) return cached;

            var result = default(Rect);
            RenderTexture rt = null;
            Texture2D read = null;
            var prevActive = RenderTexture.active;
            try
            {
                const int Down = 4;
                int w = Mathf.Max(16, Mathf.RoundToInt(r.width / Down));
                int h = Mathf.Max(16, Mathf.RoundToInt(r.height / Down));
                rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
                var scale = new Vector2(r.width / tex.width, r.height / tex.height);
                var offset = new Vector2(r.x / tex.width, r.y / tex.height);
                Graphics.Blit(tex, rt, scale, offset);
                RenderTexture.active = rt;
                read = new Texture2D(w, h, TextureFormat.RGBA32, false);
                read.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                read.Apply(false);
                var px = read.GetPixels32();
                int minX = w, minY = h, maxX = -1, maxY = -1;
                for (int y = 0; y < h; y++)
                {
                    int row = y * w;
                    for (int x = 0; x < w; x++)
                    {
                        if (px[row + x].a < 24) continue;
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
                if (maxX >= minX && maxY >= minY)
                {
                    result = Rect.MinMaxRect(minX / (float)w, minY / (float)h,
                        (maxX + 1) / (float)w, (maxY + 1) / (float)h);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[BattleArtCatalog] Failed to measure visible bounds of {sprite.name}: {e.Message}");
            }
            finally
            {
                RenderTexture.active = prevActive;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (read != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(read);
                    else UnityEngine.Object.DestroyImmediate(read);
                }
            }
            s_visibleBounds[sprite] = result;
            return result;
        }

        // ── 底层:贴图读取与切格 ─────────────────────────────

        /// <summary>读 Texture2D(带 null 缓存,缺图只查一次)。</summary>
        public static Texture2D LoadTexture(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return null;
            if (s_textures.TryGetValue(resourcePath, out var cached) &&
                (ReferenceEquals(cached, null) || cached != null)) return cached;
            Texture2D tex = null;
            try { tex = Resources.Load<Texture2D>(resourcePath); }
            catch (Exception e) { Debug.LogWarning($"[BattleArtCatalog] Failed to load {resourcePath}: {e.Message}"); }
            if (tex != null) s_loadedAssets.Add(tex);
            s_textures[resourcePath] = tex;
            return tex;
        }

        private static bool TryGetCachedStrip(string key, out StripAnim strip)
        {
            if (!s_strips.TryGetValue(key, out strip)) return false;
            if (strip == null) return true;
            if (strip.Frames != null && strip.Frames.Length > 0 && strip.Frames[0] != null && strip.Frames[0].texture != null) return true;
            s_strips.Remove(key);
            strip = null;
            return false;
        }

        /// <summary>
        /// 横条切格:cellSize=0 表示方格(边长 = 贴图高);帧数 = 宽 / 格宽。
        /// 缺图或尺寸不整除(容忍末尾余量)返回 null / 可用帧。
        /// </summary>
        public static StripAnim LoadStrip(string resourcePath, int cellSize, Vector2 pivot, float fps)
        {
            string key = $"{resourcePath}|{cellSize}|{pivot.x:0.##},{pivot.y:0.##}";
            if (TryGetCachedStrip(key, out var cached)) return cached;

            StripAnim strip = null;
            var tex = LoadTexture(resourcePath);
            if (tex != null)
            {
                int cell = cellSize > 0 ? cellSize : tex.height;
                var frames = SliceCells(tex, cell, tex.height, pivot, resourcePath);
                if (frames != null && frames.Length > 0)
                    strip = new StripAnim { Frames = frames, Fps = fps, Pivot = pivot };
            }
            s_strips[key] = strip;
            return strip;
        }

        private static Sprite[] SliceCells(Texture2D tex, int cellW, int cellH, Vector2 pivot, string nameHint)
        {
            if (tex == null || cellW <= 0 || cellH <= 0) return null;
            int count = tex.width / cellW;
            if (count <= 0 || cellH > tex.height) return null;
            var frames = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                var sprite = Sprite.Create(tex, new Rect(i * cellW, 0f, cellW, cellH), pivot,
                    SpritePixelsPerUnit, 0, SpriteMeshType.FullRect);
                sprite.name = $"{nameHint}_{i:00}";
                s_runtimeSprites.Add(sprite);
                frames[i] = sprite;
            }
            return frames;
        }

        // ── manifest / json ──────────────────────────────────

        [Serializable]
        private sealed class ArtManifest
        {
            public ArtEntry[] fx;
            public ArtEntry[] ui;
            public ArtEntry[] digits_files;
            public ArtEntry[] buff_files;
        }

        [Serializable]
        private sealed class ArtEntry
        {
            public string path;
            public string kind;
            public int width;
            public int height;
            public int frames;
            public int cell_width;
            public int cell_height;
            public int fps_hint;
            public float[] pivot;
            public int[] border_9slice_lbrt;
        }

        [Serializable]
        private sealed class DigitsMeta
        {
            public int cell_width;
            public int cell_height;
            public int cell_count;
            public string chars_string;
        }

        [Serializable]
        private sealed class SkillPresentationRow
        {
            public uint skill_id;
            public string fx_id;
            public string action;
            public int hit_frame;
            public string projectile_fx_id;
            public float flight_seconds;
            public bool align_projectile_to_path;
            public string telegraph_fx_id;
            public float telegraph_seconds;
            public bool target_at_feet;
        }

        [Serializable]
        private sealed class SkillPresentationTable
        {
            public SkillPresentationRow[] entries;
        }

        private static ArtEntry FindManifestEntry(string relativePath)
        {
            EnsureManifest();
            if (s_manifest == null) return null;
            return Find(s_manifest.fx, relativePath) ?? Find(s_manifest.ui, relativePath)
                ?? Find(s_manifest.digits_files, relativePath) ?? Find(s_manifest.buff_files, relativePath);
        }

        private static ArtEntry Find(ArtEntry[] entries, string relativePath)
        {
            if (entries == null) return null;
            foreach (var e in entries)
            {
                if (e != null && string.Equals(e.path, relativePath, StringComparison.OrdinalIgnoreCase)) return e;
            }
            return null;
        }

        private static void EnsureManifest()
        {
            if (s_manifestLoaded) return;
            s_manifestLoaded = true;
            s_manifest = LoadJson<ArtManifest>(ManifestPath);
        }

        private static void EnsureSkillTable()
        {
            if (s_skillTable != null) return;
            s_skillTable = new Dictionary<uint, SkillPresentation>();
            TextAsset text = null;
            try { text = Resources.Load<TextAsset>(SkillPresentationPath); }
            catch (Exception) { }
            if (text == null || string.IsNullOrWhiteSpace(text.text)) return;

            string json = text.text.TrimStart();
            if (json.StartsWith("[")) json = "{\"entries\":" + json + "}"; // 裸数组包一层
            try
            {
                var table = JsonUtility.FromJson<SkillPresentationTable>(json);
                if (table?.entries == null) return;
                foreach (var row in table.entries)
                {
                    if (row == null || row.skill_id == 0) continue;
                    s_skillTable[row.skill_id] = new SkillPresentation
                    {
                        SkillId = row.skill_id,
                        FxId = string.IsNullOrEmpty(row.fx_id) ? "fire_burst" : row.fx_id,
                        Action = row.action == "cast" ? "cast" : "attack",
                        HitFrame = Mathf.Max(0, row.hit_frame),
                        ProjectileFxId = row.projectile_fx_id ?? string.Empty,
                        FlightSeconds = Mathf.Max(0f, row.flight_seconds),
                        AlignProjectileToPath = row.align_projectile_to_path,
                        TelegraphFxId = row.telegraph_fx_id ?? string.Empty,
                        TelegraphSeconds = Mathf.Max(0f, row.telegraph_seconds),
                        TargetAtFeet = row.target_at_feet,
                    };
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[BattleArtCatalog] Failed to parse skill_presentation.json: {e.Message}");
            }
        }

        private static T LoadJson<T>(string resourcePath) where T : class
        {
            try
            {
                var text = Resources.Load<TextAsset>(resourcePath);
                if (text == null || string.IsNullOrWhiteSpace(text.text)) return null;
                return JsonUtility.FromJson<T>(text.text);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[BattleArtCatalog] Failed to parse {resourcePath}: {e.Message}");
                return null;
            }
        }

        // ── 绘图小工具 ──────────────────────────────────────

        private static float Ellipse(int x, int y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx, dy = (y - cy) / ry;
            return dx * dx + dy * dy <= 1f ? 1f : 0f;
        }

        private static float Triangle(int px, int py, float ax, float ay, float bx, float by, float cx, float cy)
        {
            float d1 = Sign(px, py, ax, ay, bx, by);
            float d2 = Sign(px, py, bx, by, cx, cy);
            float d3 = Sign(px, py, cx, cy, ax, ay);
            bool hasNeg = d1 < 0 || d2 < 0 || d3 < 0;
            bool hasPos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(hasNeg && hasPos) ? 1f : 0f;
        }

        private static float Sign(float px, float py, float ax, float ay, float bx, float by)
            => (px - bx) * (ay - by) - (ax - bx) * (py - by);

        private static void PaintGlow(Color32[] px, int w, int h, float cx, float cy, float radius, Color32 color)
        {
            int x0 = Mathf.Max(0, (int)(cx - radius - 1)), x1 = Mathf.Min(w - 1, (int)(cx + radius + 1));
            int y0 = Mathf.Max(0, (int)(cy - radius - 1)), y1 = Mathf.Min(h - 1, (int)(cy + radius + 1));
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / radius;
                    if (d > 1f) continue;
                    float core = Mathf.Clamp01(1f - d / 0.45f);       // 白芯
                    float glow = 1f - d;                                 // 外晕
                    var c = px[y * w + x];
                    var mixed = Color32.Lerp(c, color, glow);
                    mixed = Color32.Lerp(mixed, new Color32(255, 255, 255, 255), core);
                    mixed.a = 255;
                    px[y * w + x] = mixed;
                }
            }
        }
    }
}
