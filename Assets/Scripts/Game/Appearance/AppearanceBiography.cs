using System;
using System.Collections.Generic;
using MmorpgClient.Table;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Appearance
{
    /// <summary>单个形象的候选人物档案与短篇故事（纯只读数据，不覆盖玩家昵称，可独立改稿）。</summary>
    public sealed class AppearanceBiography
    {
        public string RawAppearanceId { get; }
        public string ArchiveName { get; }
        public string Nickname { get; }
        public string OriginalTitle { get; }
        public string BackgroundSummary { get; }
        public string StoryTitle { get; }
        public string StoryBody { get; }

        public string DisplayArchiveName => string.IsNullOrEmpty(Nickname)
            ? ArchiveName
            : $"{ArchiveName}（{Nickname}）";

        public AppearanceBiography(
            string rawAppearanceId,
            string archiveName,
            string nickname,
            string originalTitle,
            string backgroundSummary,
            string storyTitle,
            string storyBody)
        {
            RawAppearanceId = rawAppearanceId ?? "";
            ArchiveName = archiveName ?? "";
            Nickname = nickname ?? "";
            OriginalTitle = originalTitle ?? "";
            BackgroundSummary = backgroundSummary ?? "";
            StoryTitle = storyTitle ?? "";
            StoryBody = storyBody ?? "";
        }
    }

    /// <summary>
    /// 人物背景与故事目录。
    /// 权威真相来自 <see cref="CharacterAppearanceTableManager"/>（热更后每次现查，绝不缓存行引用）；
    /// 仅在表尚未加载的极简离线单测上下文中回退至同源 9 人只读快照。
    /// 严格按条目原始稳定 <c>appearance_id</c> 精确匹配，绝不使用列表下标或历史视觉替代 ID。
    /// </summary>
    public static class AppearanceBiographyCatalog
    {
        private static readonly UiLocalizationCache<AppearanceBiography[]> __FallbackEntriesLocCache = new UiLocalizationCache<AppearanceBiography[]>(() => new AppearanceBiography[] {
            new AppearanceBiography(
                rawAppearanceId: "00_reference_topright_boy",
                archiveName: UiText.Get(UiTextIds.GAME_APPEARANCE_0001),
                nickname: UiText.Get(UiTextIds.GAME_APPEARANCE_0002),
                originalTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0003),
                backgroundSummary:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0004),
                storyTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0005),
                storyBody:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0006) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0007) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0008) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0009)),

            new AppearanceBiography(
                rawAppearanceId: "01_ice_sword_girl",
                archiveName: UiText.Get(UiTextIds.GAME_APPEARANCE_0010),
                nickname: "",
                originalTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0011),
                backgroundSummary:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0012),
                storyTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0013),
                storyBody:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0014) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0015) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0016) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0017)),

            new AppearanceBiography(
                rawAppearanceId: "02_fire_talisman_boy",
                archiveName: UiText.Get(UiTextIds.GAME_APPEARANCE_0018),
                nickname: UiText.Get(UiTextIds.GAME_APPEARANCE_0019),
                originalTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0020),
                backgroundSummary:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0021),
                storyTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0022),
                storyBody:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0023) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0024) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0025) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0026)),

            new AppearanceBiography(
                rawAppearanceId: "03_lotus_healer_girl",
                archiveName: UiText.Get(UiTextIds.GAME_APPEARANCE_0027),
                nickname: "",
                originalTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0028),
                backgroundSummary:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0029),
                storyTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0030),
                storyBody:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0031) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0032) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0033) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0034)),

            new AppearanceBiography(
                rawAppearanceId: "05_celestial_musician_girl",
                archiveName: UiText.Get(UiTextIds.GAME_APPEARANCE_0035),
                nickname: "",
                originalTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0036),
                backgroundSummary:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0037),
                storyTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0038),
                storyBody:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0039) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0040) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0041) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0042)),

            new AppearanceBiography(
                rawAppearanceId: "09_bamboo_archer_girl",
                archiveName: UiText.Get(UiTextIds.GAME_APPEARANCE_0043),
                nickname: "",
                originalTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0044),
                backgroundSummary:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0045),
                storyTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0046),
                storyBody:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0047) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0048) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0049)),

            new AppearanceBiography(
                rawAppearanceId: "10_crimson_spear_girl",
                archiveName: UiText.Get(UiTextIds.GAME_APPEARANCE_0050),
                nickname: "",
                originalTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0051),
                backgroundSummary:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0052),
                storyTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0053),
                storyBody:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0054) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0055) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0056) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0057) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0058) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0059)),

            new AppearanceBiography(
                rawAppearanceId: "15_water_dragon_scholar_boy",
                archiveName: UiText.Get(UiTextIds.GAME_APPEARANCE_0060),
                nickname: "",
                originalTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0061),
                backgroundSummary:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0062),
                storyTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0063),
                storyBody:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0064) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0065) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0066) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0067)),

            new AppearanceBiography(
                rawAppearanceId: "20_star_formation_master_girl",
                archiveName: UiText.Get(UiTextIds.GAME_APPEARANCE_0068),
                nickname: "",
                originalTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0069),
                backgroundSummary:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0070),
                storyTitle: UiText.Get(UiTextIds.GAME_APPEARANCE_0071),
                storyBody:
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0072) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0073) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0074) +
                    UiText.Get(UiTextIds.GAME_APPEARANCE_0075)),
        });
        private static AppearanceBiography[] FallbackEntries => __FallbackEntriesLocCache.Value;

        private static readonly Dictionary<string, AppearanceBiography> FallbackByRawId = BuildFallbackIndex();

        public static IReadOnlyList<AppearanceBiography> All
        {
            get
            {
                var rows = CharacterAppearanceTableManager.Instance.FindAll();
                if (rows.Count == 0) return FallbackEntries;
                var list = new List<AppearanceBiography>(rows.Count);
                for (int i = 0; i < rows.Count; i++)
                {
                    if (TryFromTableRow(rows[i], out var bio))
                        list.Add(bio);
                }
                return list;
            }
        }

        /// <summary>
        /// 仅按原始稳定 <paramref name="rawAppearanceId"/> 精确查找，绝不经视觉别名映射。
        /// 权威配表已加载时完全以当前快照为准（支持热更且不缓存行引用）。
        /// </summary>
        public static bool TryGetByRawAppearanceId(string rawAppearanceId, out AppearanceBiography biography)
        {
            if (string.IsNullOrEmpty(rawAppearanceId))
            {
                biography = null;
                return false;
            }
            var rows = CharacterAppearanceTableManager.Instance.FindAll();
            if (rows.Count > 0)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    if (string.Equals(row.AppearanceId, rawAppearanceId, StringComparison.Ordinal))
                        return TryFromTableRow(row, out biography);
                }
                biography = null;
                return false;
            }
            return FallbackByRawId.TryGetValue(rawAppearanceId, out biography);
        }

        private static bool TryFromTableRow(CharacterAppearanceTable row, out AppearanceBiography biography)
        {
            if (row == null ||
                string.IsNullOrWhiteSpace(row.ArchiveName) ||
                string.IsNullOrWhiteSpace(row.BiographySummary) ||
                string.IsNullOrWhiteSpace(row.StoryTitle) ||
                string.IsNullOrWhiteSpace(row.StoryBody))
            {
                biography = null;
                return false;
            }
            biography = new AppearanceBiography(
                row.AppearanceId,
                row.ArchiveName,
                row.Nickname,
                row.Name,
                row.BiographySummary,
                row.StoryTitle,
                row.StoryBody);
            return true;
        }

        private static Dictionary<string, AppearanceBiography> BuildFallbackIndex()
        {
            var map = new Dictionary<string, AppearanceBiography>(FallbackEntries.Length, StringComparer.Ordinal);
            for (int i = 0; i < FallbackEntries.Length; i++)
                map[FallbackEntries[i].RawAppearanceId] = FallbackEntries[i];
            return map;
        }
    }

    public enum AppearanceOverlayKind
    {
        None = 0,
        SwitchConfirm = 1,
        NoCardGuide = 2,
        StoryReader = 3,
        Biography = 4,
        PortraitPreview = 5,
        SeriesEpilogue = 6,
    }

    public enum AppearanceSwitchIntentOutcome
    {
        Ignored = 0,
        OpenedNoCardGuide = 1,
        OpenedSwitchConfirm = 2,
        ReadyForFreeSwitch = 3,
        LockedExclusive = 4,
    }

    public enum AppearanceStoryCloseReason
    {
        Back = 0,
        Skip = 1,
        Finished = 2,
        Escape = 3,
    }

    /// <summary>
    /// 易容面板的纯 C# 视图交互状态机（零 Unity 依赖）：
    /// 负责选中态、列表滚动位置保留、故事阅读层生命周期与防误扣卡确认清理。
    /// </summary>
    public sealed class AppearancePanelState
    {
        public string SelectedAppearanceId { get; private set; } = "";
        public uint SelectedSeriesId { get; private set; }
        public AppearanceOverlayKind ActiveOverlay { get; private set; } = AppearanceOverlayKind.None;
        public string PendingSwitchTargetId { get; private set; } = "";
        public string ReadingAppearanceId { get; private set; } = "";
        public uint ReadingSeriesEpilogueId { get; private set; }
        public float SavedListScrollNormalized { get; private set; } = 1f;
        public int StoryOpenCount { get; private set; }
        public float SavedStoryScrollNormalized { get; private set; } = 1f;
        private bool _storyReturnsToBiography;
        private AppearanceOverlayKind _previewReturnOverlay;

        // 保留显式武装态字段，确保任何历史或外部调用点在进入阅读层后都能彻底清零。
        public string ArmedSwitchAppearanceId { get; private set; } = "";
        public float ArmedSwitchAtSeconds { get; private set; } = float.NegativeInfinity;

        public bool HasOverlay => ActiveOverlay != AppearanceOverlayKind.None;
        public bool IsStoryOpen => ActiveOverlay == AppearanceOverlayKind.StoryReader;
        public bool IsSwitchConfirmOpen => ActiveOverlay == AppearanceOverlayKind.SwitchConfirm;
        public bool IsNoCardGuideOpen => ActiveOverlay == AppearanceOverlayKind.NoCardGuide;
        public bool IsBiographyOpen => ActiveOverlay == AppearanceOverlayKind.Biography;
        public bool IsPortraitPreviewOpen => ActiveOverlay == AppearanceOverlayKind.PortraitPreview;
        public bool IsSeriesEpilogueOpen => ActiveOverlay == AppearanceOverlayKind.SeriesEpilogue;
        public bool IsReadOnlyOverlay => IsStoryOpen || IsBiographyOpen || IsPortraitPreviewOpen || IsSeriesEpilogueOpen;
        public bool HasPendingSwitchConfirmation =>
            ActiveOverlay == AppearanceOverlayKind.SwitchConfirm || !string.IsNullOrEmpty(ArmedSwitchAppearanceId);

        public bool TryGetSelectedBiography(out AppearanceBiography biography)
            => AppearanceBiographyCatalog.TryGetByRawAppearanceId(SelectedAppearanceId, out biography);

        public bool TryGetReadingBiography(out AppearanceBiography biography)
        {
            if (!IsStoryOpen)
            {
                biography = null;
                return false;
            }
            return AppearanceBiographyCatalog.TryGetByRawAppearanceId(ReadingAppearanceId, out biography);
        }

        public void SyncAvailableAppearances(IReadOnlyList<string> validAppearanceIds, string fallbackActiveId,
            string permanentAppearanceId)
        {
            if (validAppearanceIds == null || validAppearanceIds.Count == 0)
            {
                SelectedAppearanceId = "";
                CloseAllOverlaysAndClearSwitchConfirmation();
                return;
            }

            if (!ContainsId(validAppearanceIds, SelectedAppearanceId))
            {
                SelectedAppearanceId = ContainsId(validAppearanceIds, fallbackActiveId)
                    ? fallbackActiveId
                    : validAppearanceIds[0];
                ClearPendingSwitchConfirmation();
                SavedStoryScrollNormalized = 1f;
            }

            // 若正在阅读的原始条目失效（被移除或无档案），立刻收起阅读层，不残留旧正文。
            if (IsReadOnlyOverlay && !IsSeriesEpilogueOpen && (!ContainsId(validAppearanceIds, ReadingAppearanceId) ||
                (!IsPortraitPreviewOpen && !AppearanceBiographyCatalog.TryGetByRawAppearanceId(ReadingAppearanceId, out _))))
            {
                ReadingAppearanceId = "";
                ActiveOverlay = AppearanceOverlayKind.None;
            }

            if (IsSwitchConfirmOpen && (!ContainsId(validAppearanceIds, PendingSwitchTargetId) ||
                string.Equals(PendingSwitchTargetId, permanentAppearanceId, StringComparison.Ordinal)))
            {
                PendingSwitchTargetId = "";
                ActiveOverlay = AppearanceOverlayKind.None;
            }
        }

        public void SelectAppearance(string rawAppearanceId, float currentListScrollNormalized)
        {
            if (string.IsNullOrEmpty(rawAppearanceId)) return;
            SavedListScrollNormalized = Clamp01(currentListScrollNormalized);
            bool changed = !string.Equals(SelectedAppearanceId, rawAppearanceId, StringComparison.Ordinal);
            SelectedAppearanceId = rawAppearanceId;
            ClearPendingSwitchConfirmation();
            if (changed)
            {
                SavedStoryScrollNormalized = 1f;
                _storyReturnsToBiography = false;
                _previewReturnOverlay = AppearanceOverlayKind.None;
                ReadingAppearanceId = "";
                if (IsReadOnlyOverlay) ActiveOverlay = AppearanceOverlayKind.None;
            }
        }

        public void ArmLegacySwitchConfirmation(string targetAppearanceId, float nowSeconds)
        {
            if (string.IsNullOrEmpty(targetAppearanceId)) return;
            ArmedSwitchAppearanceId = targetAppearanceId;
            ArmedSwitchAtSeconds = nowSeconds;
        }

        public AppearanceSwitchIntentOutcome RequestSwitch(
            string targetAppearanceId,
            string permanentAppearanceId,
            ulong ownedCardCount,
            uint requiredCardCount,
            bool targetOwned = false,
            bool targetCardUnlockable = true)
        {
            if (IsReadOnlyOverlay) return AppearanceSwitchIntentOutcome.Ignored;
            if (string.IsNullOrEmpty(targetAppearanceId) ||
                string.Equals(targetAppearanceId, permanentAppearanceId, StringComparison.Ordinal))
            {
                ClearPendingSwitchConfirmation();
                return AppearanceSwitchIntentOutcome.Ignored;
            }

            ArmedSwitchAppearanceId = "";
            ArmedSwitchAtSeconds = float.NegativeInfinity;

            if (targetOwned)
            {
                ClearPendingSwitchConfirmation();
                return AppearanceSwitchIntentOutcome.ReadyForFreeSwitch;
            }

            if (!targetCardUnlockable)
            {
                ClearPendingSwitchConfirmation();
                return AppearanceSwitchIntentOutcome.LockedExclusive;
            }

            uint needed = requiredCardCount > 0 ? requiredCardCount : 1u;
            if (ownedCardCount < needed)
            {
                PendingSwitchTargetId = targetAppearanceId;
                ActiveOverlay = AppearanceOverlayKind.NoCardGuide;
                return AppearanceSwitchIntentOutcome.OpenedNoCardGuide;
            }

            PendingSwitchTargetId = targetAppearanceId;
            ActiveOverlay = AppearanceOverlayKind.SwitchConfirm;
            return AppearanceSwitchIntentOutcome.OpenedSwitchConfirm;
        }

        public bool TryConsumePendingSwitchConfirm(out string targetAppearanceId)
        {
            if (ActiveOverlay != AppearanceOverlayKind.SwitchConfirm || string.IsNullOrEmpty(PendingSwitchTargetId))
            {
                targetAppearanceId = "";
                return false;
            }

            targetAppearanceId = PendingSwitchTargetId;
            ClearPendingSwitchConfirmation();
            return true;
        }

        public bool OpenStory(float currentListScrollNormalized)
        {
            bool fromBiography = IsBiographyOpen;
            // 进入阅读层时，无论是否成功打开，一律清除尚未提交的旧扣卡确认。
            ClearPendingSwitchConfirmation();
            if (!AppearanceBiographyCatalog.TryGetByRawAppearanceId(SelectedAppearanceId, out _))
                return false;

            SavedListScrollNormalized = Clamp01(currentListScrollNormalized);
            ReadingAppearanceId = SelectedAppearanceId;
            ActiveOverlay = AppearanceOverlayKind.StoryReader;
            _storyReturnsToBiography = fromBiography;
            StoryOpenCount++;
            return true;
        }

        public bool CloseStory(AppearanceStoryCloseReason reason)
        {
            if (!IsStoryOpen) return false;
            bool returnToBiography = _storyReturnsToBiography &&
                (reason == AppearanceStoryCloseReason.Back || reason == AppearanceStoryCloseReason.Escape);
            ReadingAppearanceId = returnToBiography ? SelectedAppearanceId : "";
            ActiveOverlay = returnToBiography ? AppearanceOverlayKind.Biography : AppearanceOverlayKind.None;
            // 返回后清空所有旧确认态，保证首次点击“切换”必须重新进入确认。
            ClearPendingSwitchConfirmation();
            return true;
        }

        public bool DismissActiveOverlay()
        {
            if (IsPortraitPreviewOpen) return ClosePortraitPreview();
            if (IsSeriesEpilogueOpen) return CloseSeriesEpilogue();
            if (IsBiographyOpen) return CloseBiography();
            if (IsStoryOpen) return CloseStory(AppearanceStoryCloseReason.Escape);
            if (IsSwitchConfirmOpen || IsNoCardGuideOpen)
            {
                ClearPendingSwitchConfirmation();
                return true;
            }
            return false;
        }

        public void SelectSeries(uint seriesId, float currentListScrollNormalized)
        {
            SavedListScrollNormalized = Clamp01(currentListScrollNormalized);
            if (SelectedSeriesId != seriesId)
            {
                SelectedSeriesId = seriesId;
                if (IsReadOnlyOverlay) CloseAllOverlaysAndClearSwitchConfirmation();
            }
            ClearPendingSwitchConfirmation();
        }

        public void SyncSeriesSelection(IReadOnlyList<uint> validSeriesIds, Func<uint, bool> isCompleted = null)
        {
            if (SelectedSeriesId != 0 && !ContainsSeriesId(validSeriesIds, SelectedSeriesId))
            {
                SelectedSeriesId = 0;
            }
            if (IsSeriesEpilogueOpen && (!ContainsSeriesId(validSeriesIds, ReadingSeriesEpilogueId) ||
                (isCompleted != null && !isCompleted(ReadingSeriesEpilogueId))))
            {
                ReadingSeriesEpilogueId = 0;
                ActiveOverlay = AppearanceOverlayKind.None;
            }
        }

        public bool OpenSeriesEpilogue(uint seriesId, bool seriesCompleted, string epilogueBody, float currentListScrollNormalized)
        {
            // 进入合篇阅读层时一律清除尚未提交的旧扣卡确认。
            ClearPendingSwitchConfirmation();
            if (seriesId == 0 || !seriesCompleted || string.IsNullOrWhiteSpace(epilogueBody))
                return false;
            SavedListScrollNormalized = Clamp01(currentListScrollNormalized);
            ReadingAppearanceId = "";
            ReadingSeriesEpilogueId = seriesId;
            ActiveOverlay = AppearanceOverlayKind.SeriesEpilogue;
            return true;
        }

        public bool CloseSeriesEpilogue()
        {
            if (!IsSeriesEpilogueOpen) return false;
            ReadingSeriesEpilogueId = 0;
            ActiveOverlay = AppearanceOverlayKind.None;
            ClearPendingSwitchConfirmation();
            return true;
        }

        public void ClearPendingSwitchConfirmation()
        {
            PendingSwitchTargetId = "";
            ArmedSwitchAppearanceId = "";
            ArmedSwitchAtSeconds = float.NegativeInfinity;
            if (ActiveOverlay == AppearanceOverlayKind.SwitchConfirm ||
                ActiveOverlay == AppearanceOverlayKind.NoCardGuide)
            {
                ActiveOverlay = AppearanceOverlayKind.None;
            }
        }

        public void ResetForCloseOrDisconnect()
        {
            CloseAllOverlaysAndClearSwitchConfirmation();
            SavedStoryScrollNormalized = 1f;
        }

        public void ResetForRoleChange()
        {
            ResetForCloseOrDisconnect();
            SelectedAppearanceId = "";
            SelectedSeriesId = 0;
            SavedListScrollNormalized = 1f;
        }

        public bool OpenBiography(float currentListScrollNormalized)
        {
            ClearPendingSwitchConfirmation();
            if (!TryGetSelectedBiography(out _)) return false;
            SavedListScrollNormalized = Clamp01(currentListScrollNormalized);
            ReadingAppearanceId = SelectedAppearanceId;
            ActiveOverlay = AppearanceOverlayKind.Biography;
            return true;
        }

        public bool CloseBiography()
        {
            if (!IsBiographyOpen) return false;
            ReadingAppearanceId = "";
            ActiveOverlay = AppearanceOverlayKind.None;
            ClearPendingSwitchConfirmation();
            return true;
        }

        public bool OpenPortraitPreview(float currentListScrollNormalized)
        {
            var returnOverlay = IsReadOnlyOverlay ? ActiveOverlay : AppearanceOverlayKind.None;
            ClearPendingSwitchConfirmation();
            if (string.IsNullOrEmpty(SelectedAppearanceId)) return false;
            if (IsPortraitPreviewOpen) return true;
            SavedListScrollNormalized = Clamp01(currentListScrollNormalized);
            _previewReturnOverlay = returnOverlay;
            ReadingAppearanceId = SelectedAppearanceId;
            ActiveOverlay = AppearanceOverlayKind.PortraitPreview;
            return true;
        }

        public bool ClosePortraitPreview()
        {
            if (!IsPortraitPreviewOpen) return false;
            ActiveOverlay = _previewReturnOverlay;
            if (ActiveOverlay == AppearanceOverlayKind.None) ReadingAppearanceId = "";
            _previewReturnOverlay = AppearanceOverlayKind.None;
            ClearPendingSwitchConfirmation();
            return true;
        }

        public void SaveStoryPosition(float normalizedPosition)
            => SavedStoryScrollNormalized = Clamp01(normalizedPosition);

        private void CloseAllOverlaysAndClearSwitchConfirmation()
        {
            ReadingAppearanceId = "";
            ReadingSeriesEpilogueId = 0;
            PendingSwitchTargetId = "";
            ArmedSwitchAppearanceId = "";
            ArmedSwitchAtSeconds = float.NegativeInfinity;
            ActiveOverlay = AppearanceOverlayKind.None;
            _storyReturnsToBiography = false;
            _previewReturnOverlay = AppearanceOverlayKind.None;
        }

        private static bool ContainsSeriesId(IReadOnlyList<uint> ids, uint target)
        {
            if (ids == null || target == 0) return false;
            for (int i = 0; i < ids.Count; i++)
                if (ids[i] == target) return true;
            return false;
        }

        private static bool ContainsId(IReadOnlyList<string> ids, string target)
        {
            if (ids == null || string.IsNullOrEmpty(target)) return false;
            for (int i = 0; i < ids.Count; i++)
                if (string.Equals(ids[i], target, StringComparison.Ordinal)) return true;
            return false;
        }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return 1f;
            if (value < 0f) return 0f;
            return value > 1f ? 1f : value;
        }
    }
}
