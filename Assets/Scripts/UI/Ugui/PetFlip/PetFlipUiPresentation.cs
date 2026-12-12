using System;
using System.Collections.Generic;
using System.Globalization;
using MmorpgClient.Game.PetFlip;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.PetFlip
{
    /// <summary>灵宠翻牌主界面当前应呈现的子页面。</summary>
    public enum PetFlipUiPage
    {
        /// <summary>牌面资源正在载入，禁止重复开始。</summary>
        Loading = 0,
        /// <summary>任一牌面/名称缺失或复用同一占位图，阻断开局并允许重试。</summary>
        LoadFailed = 1,
        /// <summary>无进行中内存盘时的入口说明页。</summary>
        Entry = 2,
        /// <summary>12 张牌对局页（含首翻、配中、失配停留与断线冻结态）。</summary>
        Board = 3,
        /// <summary>配齐 6 对后的完成结果页。</summary>
        Complete = 4
    }

    /// <summary>UI 资源加载与完整性校验状态。</summary>
    public enum PetFlipAssetLoadState
    {
        NotLoaded = 0,
        Loading = 1,
        Ready = 2,
        Failed = 3
    }

    /// <summary>单张灵宠牌面身份绑定（纯数据，不依赖 UnityEngine，便于离线单测）。</summary>
    public readonly struct PetFlipFaceDescriptor
    {
        public SpiritPetCardPattern Pattern { get; }
        public string PetCatalogId { get; }
        public string DisplayName { get; }
        public object PortraitIdentity { get; }

        public PetFlipFaceDescriptor(
            SpiritPetCardPattern pattern,
            string petCatalogId,
            string displayName,
            object portraitIdentity)
        {
            Pattern = pattern;
            PetCatalogId = petCatalogId;
            DisplayName = displayName;
            PortraitIdentity = portraitIdentity;
        }
    }

    /// <summary>牌位像素矩形（对应横屏 1922×818 或竖屏 1024×1536 设计坐标，左上原点 y 向下）。</summary>
    public readonly struct PetFlipPixelRect
    {
        public float X { get; }
        public float Y { get; }
        public float Width { get; }
        public float Height { get; }

        public PetFlipPixelRect(float x, float y, float width, float height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }
    }

    /// <summary>
    /// 灵宠翻牌纯 C# 展示推导层（零 UnityEngine 依赖，脱离场景可高速单测）。
    /// 所有文案、页面路由、6 种灵宠映射校验与横竖屏 12 槽几何均以此类为唯一真相点。
    /// </summary>
    public static class PetFlipUiPresentation
    {
        public const float LandscapeWidth = 1922f;
        public const float LandscapeHeight = 818f;
        public const float PortraitWidth = 1024f;
        public const float PortraitHeight = 1536f;

        public static string TitleText => UiText.Get(UiTextIds.UI_PETFLIP_0015);
        public static string EntryButtonText => UiText.Get(UiTextIds.UI_PETFLIP_0015);
        public static string EntryPurposeText => UiText.Get(UiTextIds.UI_PETFLIP_0016);
        public static string EntrySubtitleText => UiText.Get(UiTextIds.UI_PETFLIP_0017);
        public static string EntryDescriptionText => UiText.Get(UiTextIds.UI_PETFLIP_0018);
        public static string EntryHelpText => UiText.Get(UiTextIds.UI_PETFLIP_0019);
        public static string EntryCountRuleText => UiText.Get(UiTextIds.UI_PETFLIP_0020);
        public static string NoRecordText => UiText.Get(UiTextIds.UI_PETFLIP_0021);
        public static string StartButtonText => UiText.Get(UiTextIds.UI_PETFLIP_0022);
        public static string BackButtonText => UiText.Get(UiTextIds.UI_PETFLIP_0023);
        public static string PlayAgainButtonText => UiText.Get(UiTextIds.UI_PETFLIP_0024);
        public static string RetryButtonText => UiText.Get(UiTextIds.UI_PETFLIP_0025);
        public static string BoardNoLimitText => UiText.Get(UiTextIds.UI_PETFLIP_0026);
        public static string MismatchHintText => UiText.Get(UiTextIds.UI_PETFLIP_0027);
        public static string BoardDefaultHintText => UiText.Get(UiTextIds.UI_PETFLIP_0028);
        public static string PortraitDefaultHintText => UiText.Get(UiTextIds.UI_PETFLIP_0029);
        public static string DisconnectedHintText => UiText.Get(UiTextIds.UI_PETFLIP_0030);
        public static string LoadingText => UiText.Get(UiTextIds.UI_PETFLIP_0031);
        public static string LoadFailedTitleText => UiText.Get(UiTextIds.UI_PETFLIP_0032);
        public static string LoadFailedSubtext => UiText.Get(UiTextIds.UI_PETFLIP_0033);
        public static string UnsavedRecordNoticeText => UiText.Get(UiTextIds.UI_PETFLIP_0034);
        public static string PerfectRunBadgeText => UiText.Get(UiTextIds.UI_PETFLIP_0035);
        public static string SwitchConfigButtonText => UiText.Get(UiTextIds.UI_PETFLIP_0036);
        public static string SpiritEyeArmedHintText => UiText.Get(UiTextIds.UI_PETFLIP_0037);
        public static string SpiritEyePeekingHintText => UiText.Get(UiTextIds.UI_PETFLIP_0038);

        private static readonly UiLocalizationCache<string[]> __PetMatchFlavorQuotesLocCache = new UiLocalizationCache<string[]>(() => new string[] {
            UiText.Get(UiTextIds.UI_PETFLIP_0039),
            UiText.Get(UiTextIds.UI_PETFLIP_0040),
            UiText.Get(UiTextIds.UI_PETFLIP_0041),
            UiText.Get(UiTextIds.UI_PETFLIP_0042),
            UiText.Get(UiTextIds.UI_PETFLIP_0043),
            UiText.Get(UiTextIds.UI_PETFLIP_0044),
            UiText.Get(UiTextIds.UI_PETFLIP_0045),
            UiText.Get(UiTextIds.UI_PETFLIP_0046)
        });
        private static string[] PetMatchFlavorQuotes => __PetMatchFlavorQuotesLocCache.Value;

        /// <summary>返回指定灵宠配对成功时的一句道家 Q 版趣味小语。</summary>
        public static string GetPetMatchFlavorText(SpiritPetCardPattern pattern)
        {
            int index = (int)pattern;
            return index >= 0 && index < PetMatchFlavorQuotes.Length
                ? PetMatchFlavorQuotes[index]
                : string.Empty;
        }

        /// <summary>返回连续配对 2 次及以上的称赞短语；不足 2 连返回空串。</summary>
        public static string FormatStreakBadge(int currentStreak)
        {
            if (currentStreak < 2)
                return string.Empty;

            return currentStreak switch
            {
                2 => UiText.Get(UiTextIds.UI_PETFLIP_0047),
                3 => UiText.Get(UiTextIds.UI_PETFLIP_0048),
                4 => UiText.Get(UiTextIds.UI_PETFLIP_0049),
                5 => UiText.Get(UiTextIds.UI_PETFLIP_0050),
                6 => UiText.Get(UiTextIds.UI_PETFLIP_0051),
                7 => UiText.Get(UiTextIds.UI_PETFLIP_0052),
                _ => UiText.Get(UiTextIds.UI_PETFLIP_0053)
            };
        }

        /// <summary>
        /// 逻辑枚举 <see cref="SpiritPetCardPattern"/> (0..7) 与客户端 <c>QdaoPetCatalog</c> 身份的固定映射，
        /// 对应现役保留的 8 只灵宠（A..F 用于轻松 12 张，G..H 为进阶 16 张模式追加）；
        /// 不关联玩家真实养成宝宝实例。
        /// </summary>
        public static readonly string[] PatternToPetCatalogId =
        {
            "02-jiangling",    // A -> 绛铃
            "04-guideng",      // B -> 桂灯童
            "15-landuoxian",   // C -> 岚铎仙
            "27-jade-qilin",   // D -> 小玉麒麟（承接已下线的非人形苍嶂麟）
            "12-yuexianshi",   // E -> 月弦师
            "16-luhualing",    // F -> 露华灵
            "14-feierling",    // G -> 绯耳灵（进阶 16 张）
            "13-yalingtong"    // H -> 芽铃童（进阶 16 张）
        };

        public static string GetPetCatalogId(SpiritPetCardPattern pattern)
        {
            int index = (int)pattern;
            return index >= 0 && index < PatternToPetCatalogId.Length
                ? PatternToPetCatalogId[index]
                : string.Empty;
        }

        public static string FormatDifficultyLabel(PetFlipDifficulty difficulty)
            => difficulty == PetFlipDifficulty.Advanced16 ? UiText.Get(UiTextIds.UI_PETFLIP_0054) : UiText.Get(UiTextIds.UI_PETFLIP_0055);

        public static string FormatDifficultyPill(PetFlipDifficulty difficulty)
            => difficulty == PetFlipDifficulty.Advanced16 ? UiText.Get(UiTextIds.UI_PETFLIP_0056) : UiText.Get(UiTextIds.UI_PETFLIP_0057);

        public static string FormatModeLabel(PetFlipGameMode mode)
        {
            return mode switch
            {
                PetFlipGameMode.DailyChallenge => UiText.Get(UiTextIds.UI_PETFLIP_0058),
                PetFlipGameMode.SpiritEye => UiText.Get(UiTextIds.UI_PETFLIP_0059),
                _ => UiText.Get(UiTextIds.UI_PETFLIP_0060)
            };
        }

        public static string FormatDailyDateLabel(int dateKey)
        {
            if (dateKey < 19700101)
                return UiText.Get(UiTextIds.UI_PETFLIP_0058);

            int month = (dateKey / 100) % 100;
            int day = dateKey % 100;
            if (month < 1 || month > 12 || day < 1 || day > 31)
                return UiText.Get(UiTextIds.UI_PETFLIP_0058);

            return UiText.Format(UiTextIds.UI_PETFLIP_0061,month.ToString(CultureInfo.InvariantCulture),day.ToString(CultureInfo.InvariantCulture));
        }

        public static string FormatBestTitle(PetFlipGameMode mode)
            => mode == PetFlipGameMode.DailyChallenge ? UiText.Get(UiTextIds.UI_PETFLIP_0062) : UiText.Get(UiTextIds.UI_PETFLIP_0001);

        public static string FormatEntryDescription(PetFlipDifficulty difficulty, PetFlipGameMode mode)
        {
            string pairWord = difficulty == PetFlipDifficulty.Advanced16 ? UiText.Get(UiTextIds.UI_PETFLIP_0063) : UiText.Get(UiTextIds.UI_PETFLIP_0064);
            switch (mode)
            {
                case PetFlipGameMode.DailyChallenge:
                    return UiText.Format(UiTextIds.UI_PETFLIP_0065,pairWord);
                case PetFlipGameMode.SpiritEye:
                    return UiText.Format(UiTextIds.UI_PETFLIP_0066,pairWord);
                default:
                    return difficulty == PetFlipDifficulty.Relaxed12
                        ? EntryDescriptionText
                        : UiText.Get(UiTextIds.UI_PETFLIP_0067);
            }
        }

        /// <summary>
        /// 校验 6 种或 8 种灵宠牌面及必备框体资源是否齐全且无重复占位图。
        /// 缺任一头像、缺名称或两个图案复用同一贴图/精灵对象时返回 false，阻止正式开局。
        /// </summary>
        public static bool ValidateAssets(
            bool hasCoreUiSprites,
            IReadOnlyList<PetFlipFaceDescriptor> faces,
            out string failureReason)
        {
            int expectedCount = faces != null && faces.Count == PetFlipConstants.MaxPairCount
                ? PetFlipConstants.MaxPairCount
                : PetFlipConstants.PairCount;
            return ValidateAssets(hasCoreUiSprites, faces, expectedCount, out failureReason);
        }

        /// <summary>按指定最少对数（6 或 8）严格校验灵宠头像、名称与防同图占位。</summary>
        public static bool ValidateAssets(
            bool hasCoreUiSprites,
            IReadOnlyList<PetFlipFaceDescriptor> faces,
            int expectedPairCount,
            out string failureReason)
        {
            if (!hasCoreUiSprites)
            {
                failureReason = "missing_core_ui_sprites";
                return false;
            }

            if (expectedPairCount != PetFlipConstants.PairCount && expectedPairCount != PetFlipConstants.MaxPairCount)
            {
                failureReason = "invalid_face_count";
                return false;
            }

            if (faces == null || faces.Count != expectedPairCount)
            {
                failureReason = "invalid_face_count";
                return false;
            }

            var seenPatterns = new HashSet<SpiritPetCardPattern>();
            var seenPortraits = new HashSet<object>();

            for (int i = 0; i < faces.Count; i++)
            {
                PetFlipFaceDescriptor face = faces[i];
                int patternIdx = (int)face.Pattern;
                if (patternIdx < 0 || patternIdx >= expectedPairCount || !seenPatterns.Add(face.Pattern))
                {
                    failureReason = "duplicate_pattern";
                    return false;
                }

                if (string.IsNullOrWhiteSpace(face.PetCatalogId) || string.IsNullOrWhiteSpace(face.DisplayName))
                {
                    failureReason = "missing_pet_name";
                    return false;
                }

                if (face.PortraitIdentity == null)
                {
                    failureReason = "missing_pet_portrait";
                    return false;
                }

                if (!seenPortraits.Add(face.PortraitIdentity))
                {
                    failureReason = "duplicate_placeholder_portrait";
                    return false;
                }
            }

            failureReason = null;
            return true;
        }

        /// <summary>
        /// 按资源状态与逻辑快照决定当前页面。
        /// 已有未完成或已完成内存盘时直接跳过说明页继续呈现盘面或终局，不强迫玩家重看说明。
        /// </summary>
        public static PetFlipUiPage ResolvePage(PetFlipSnapshot snapshot, PetFlipAssetLoadState assetState)
        {
            if (assetState == PetFlipAssetLoadState.Loading || assetState == PetFlipAssetLoadState.NotLoaded)
                return PetFlipUiPage.Loading;

            if (assetState == PetFlipAssetLoadState.Failed)
                return PetFlipUiPage.LoadFailed;

            if (snapshot == null || !snapshot.HasBoard)
                return PetFlipUiPage.Entry;

            return snapshot.Phase == PetFlipRoundPhase.Completed
                ? PetFlipUiPage.Complete
                : PetFlipUiPage.Board;
        }

        public static bool IsPortraitOrientation(float width, float height)
            => height > width && width > 0f && height > 0f;

        /// <summary>
        /// 返回槽位 <paramref name="slotIndex"/> 在横屏或窄竖屏下的设计像素矩形：
        /// - 轻松 12 张：横屏 4列×3行，竖屏 3列×4行（保持 V1 精调坐标）；
        /// - 进阶 16 张：横竖屏均为 4列×4行。
        /// 改变屏幕方向只重排几何位置，保持槽位编号与对应牌面身份不变。
        /// </summary>
        public static PetFlipPixelRect GetCardSlotRect(
            int slotIndex,
            bool isPortrait,
            PetFlipDifficulty difficulty = PetFlipDifficulty.Relaxed12)
        {
            int cardCount = PetFlipConstants.GetCardCount(difficulty);
            if (slotIndex < 0 || slotIndex >= cardCount)
                throw new ArgumentOutOfRangeException(nameof(slotIndex), slotIndex, $"Slot index must be within 0..{cardCount - 1}.");

            if (difficulty == PetFlipDifficulty.Advanced16)
            {
                int col = slotIndex % 4;
                int row = slotIndex / 4;
                return isPortrait
                    ? new PetFlipPixelRect(157f + col * 186f, 314f + row * 222f, 152f, 198f)
                    : new PetFlipPixelRect(671f + col * 164f, 217f + row * 115f, 88f, 108f);
            }

            if (isPortrait)
            {
                int col = slotIndex % 3;
                int row = slotIndex / 3;
                return new PetFlipPixelRect(186f + col * 222f, 320f + row * 226f, 160f, 210f);
            }
            else
            {
                int col = slotIndex % 4;
                int row = slotIndex / 4;
                return new PetFlipPixelRect(620f + col * 179f, 223f + row * 151f, 112f, 144f);
            }
        }

        /// <summary>完成页灵宠圆形头像展示位（轻松 6 只：横 6×1 / 竖 3×2；进阶 8 只：横 8×1 / 竖 4×2）。</summary>
        public static PetFlipPixelRect GetCompletionMedallionRect(
            int patternIndex,
            bool isPortrait,
            PetFlipDifficulty difficulty = PetFlipDifficulty.Relaxed12)
        {
            int pairCount = PetFlipConstants.GetPairCount(difficulty);
            if (patternIndex < 0 || patternIndex >= pairCount)
                throw new ArgumentOutOfRangeException(nameof(patternIndex));

            if (difficulty == PetFlipDifficulty.Advanced16)
            {
                if (isPortrait)
                {
                    int col = patternIndex % 4;
                    int row = patternIndex / 4;
                    return new PetFlipPixelRect(157f + col * 190f, 532f + row * 224f, 140f, 140f);
                }

                return new PetFlipPixelRect(377f + patternIndex * 152f, 368f, 104f, 104f);
            }

            if (isPortrait)
            {
                int col = patternIndex % 3;
                int row = patternIndex / 3;
                return new PetFlipPixelRect(198f + col * 234f, 540f + row * 220f, 156f, 156f);
            }

            return new PetFlipPixelRect(478f + patternIndex * 154f, 365f, 112f, 112f);
        }

        /// <summary>完成页“一气呵成”完美通关徽章位置（对齐 pet-memory-ui-v2/manifest.json）。</summary>
        public static PetFlipPixelRect GetPerfectStampRect(bool isPortrait)
            => isPortrait
                ? new PetFlipPixelRect(448f, 298f, 128f, 128f)
                : new PetFlipPixelRect(745f, 222f, 128f, 128f);

        public static string FormatBestText(PetFlipLocalRecordSnapshot record)
        {
            if (record == null || !record.HasBestRecord || !record.BestFlipCount.HasValue)
                return NoRecordText;

            return record.BestFlipCount.Value.ToString(CultureInfo.InvariantCulture) + UiText.Get(UiTextIds.UI_PETFLIP_0068);
        }

        public static string FormatPairCounter(int matchedPairCount, int totalPairCount = PetFlipConstants.PairCount)
            => UiText.Format(UiTextIds.UI_PETFLIP_0069,matchedPairCount.ToString(CultureInfo.InvariantCulture),totalPairCount.ToString(CultureInfo.InvariantCulture));

        public static string FormatFlipCounter(int flipCount)
            => UiText.Get(UiTextIds.UI_PETFLIP_0070) + flipCount.ToString(CultureInfo.InvariantCulture);

        public static string FormatBoardHint(PetFlipSnapshot snapshot, bool isPortrait, bool spiritEyeArmed = false)
        {
            if (snapshot == null)
                return isPortrait ? PortraitDefaultHintText : BoardDefaultHintText;

            if (snapshot.IsDisconnected)
                return DisconnectedHintText;

            if (snapshot.HandState == PetFlipHandState.MismatchShowing)
                return isPortrait ? MismatchHintText : UiText.Get(UiTextIds.UI_PETFLIP_0071);

            if (snapshot.HandState == PetFlipHandState.SpiritEyePeeking)
                return isPortrait ? SpiritEyePeekingHintText : UiText.Get(UiTextIds.UI_PETFLIP_0072);

            if (spiritEyeArmed && snapshot.CanUseSpiritEye)
                return isPortrait ? SpiritEyeArmedHintText : UiText.Get(UiTextIds.UI_PETFLIP_0073);

            if (snapshot.HandState == PetFlipHandState.WaitingFirstCard && snapshot.LastMatchedPattern.HasValue)
            {
                string quote = GetPetMatchFlavorText(snapshot.LastMatchedPattern.Value);
                string streak = FormatStreakBadge(snapshot.CurrentStreak);
                if (!string.IsNullOrEmpty(streak))
                    return isPortrait ? streak + " " + quote : streak + "\n" + quote;
                if (!string.IsNullOrEmpty(quote))
                    return quote;
            }

            return isPortrait ? PortraitDefaultHintText : BoardDefaultHintText;
        }

        public static string FormatCompletionHeadline(PetFlipCompletionResult result)
        {
            if (result == null)
                return UiText.Get(UiTextIds.UI_PETFLIP_0074);

            string pairWord = result.MatchedPairCount >= PetFlipConstants.AdvancedPairCount ? UiText.Get(UiTextIds.UI_PETFLIP_0063) : UiText.Get(UiTextIds.UI_PETFLIP_0064);
            string bestLabel = FormatBestTitle(result.Mode);
            string flips = result.FlipCount.ToString(CultureInfo.InvariantCulture);
            string best = result.BestFlipCount.ToString(CultureInfo.InvariantCulture);

            switch (result.Comparison)
            {
                case PetFlipRecordComparison.FirstRecord:
                    return UiText.Format(UiTextIds.UI_PETFLIP_0075,pairWord,flips);
                case PetFlipRecordComparison.NewBest:
                {
                    int delta = result.PreviousBestFlipCount.HasValue
                        ? Math.Max(1, result.PreviousBestFlipCount.Value - result.FlipCount)
                        : 1;
                    return UiText.Format(UiTextIds.UI_PETFLIP_0076,bestLabel,delta.ToString(CultureInfo.InvariantCulture));
                }
                case PetFlipRecordComparison.TiedBest:
                    return UiText.Format(UiTextIds.UI_PETFLIP_0077,bestLabel,flips);
                default:
                    return UiText.Format(UiTextIds.UI_PETFLIP_0078,pairWord,flips,bestLabel,best);
            }
        }

        public static string FormatCompletionSummary(PetFlipCompletionResult result)
        {
            if (result == null)
                return string.Empty;

            string bestLabel = FormatBestTitle(result.Mode);
            string baseText = UiText.Format(UiTextIds.UI_PETFLIP_0079,result.FlipCount.ToString(CultureInfo.InvariantCulture),bestLabel,result.BestFlipCount.ToString(CultureInfo.InvariantCulture));
            if (result.IsPerfectRun)
                return baseText + "  ·  " + PerfectRunBadgeText;
            if (result.MaxStreak >= 2)
                return baseText + UiText.Format(UiTextIds.UI_PETFLIP_0080,result.MaxStreak.ToString(CultureInfo.InvariantCulture));
            return baseText;
        }

        public static bool ShouldShowUnsavedNotice(PetFlipSnapshot snapshot)
        {
            if (snapshot == null)
                return false;

            return (snapshot.LocalRecord != null && snapshot.LocalRecord.IsUnsaved)
                || (snapshot.CompletionResult != null && snapshot.CompletionResult.IsRecordUnsaved);
        }

        /// <summary>构造不依赖色相的可访问卡牌对象名称，已配对牌必含“已配”，灵目窥看含“灵目”。</summary>
        public static string FormatCardAccessibleName(
            PetFlipCardSnapshot card,
            string petDisplayName,
            bool isSpiritEyePeek = false)
        {
            string slot = card.SlotIndex.ToString(CultureInfo.InvariantCulture);
            string name = string.IsNullOrWhiteSpace(petDisplayName) ? UiText.Get(UiTextIds.GAME_BATTLE_0168) : petDisplayName;
            switch (card.State)
            {
                case PetFlipCardState.Matched:
                    return UiText.Format(UiTextIds.UI_PETFLIP_0081,slot,name);
                case PetFlipCardState.FaceUp:
                    return isSpiritEyePeek
                        ? UiText.Format(UiTextIds.UI_PETFLIP_0082,slot,name)
                        : UiText.Format(UiTextIds.UI_PETFLIP_0083,slot,name);
                default:
                    return UiText.Format(UiTextIds.UI_PETFLIP_0014,slot);
            }
        }
    }
}
