using System;
using System.Collections.Generic;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.TrialJournal
{
    /// <summary>试炼志左侧目录页签。</summary>
    public enum TrialJournalNavTab
    {
        Overview = 0,
        Breakthrough = 1,
        ThreeRealms = 2,
        Seasonal = 3,
        Milestones = 4,
        WildRealms = 5,
    }

    /// <summary>试炼志九态验收视觉相位（纯 C# 推导，脱离 UnityEngine，可被 EditMode 单测直接覆盖）。</summary>
    public enum TrialJournalVisualPhase
    {
        FirstLoad = 0,
        Refreshing = 1,
        Empty = 2,
        InProgress = 3,
        GrandmasterReached = 4,
        SeasonalIsolated = 5,
        RuleRevision = 6,
        BagFullError = 7,
        Disconnected = 8,
    }

    /// <summary>顶栏提示条等级。</summary>
    public enum TrialJournalBannerTone
    {
        None = 0,
        Info = 1,
        Warn = 2,
        Error = 3,
    }

    /// <summary>试炼志当前帧只读视觉视图模型。</summary>
    public sealed class TrialJournalUiView
    {
        public TrialJournalVisualPhase Phase { get; set; }
        /// <summary>服务端已答复整本不可用：没有内容可画，沿用首次载入的占位块，但各处文字不能再说「正在载入」。</summary>
        public bool Unavailable { get; set; }
        public string SeasonLabel { get; set; } = "";
        public string RuleLabel { get; set; } = "";
        public string SyncPillText { get; set; } = "";
        public TrialJournalBannerTone SyncPillTone { get; set; }
        public string AlertText { get; set; } = "";
        public TrialJournalBannerTone AlertTone { get; set; }
        public string FooterText { get; set; } = "";

        public uint PermanentLitSeals { get; set; }
        public uint PermanentTotalSeals { get; set; }
        public uint GrandmasterRequiredSeals { get; set; } = 18u;
        public uint ActiveChapterLitSeals { get; set; }
        public uint ActiveChapterTotalSeals { get; set; }
        public string ActiveChapterLabel { get; set; } = "";
        public int ClaimableMilestoneCount { get; set; }
        public ulong VoucherBalance { get; set; }
        public ulong BoundSandBalance { get; set; }

        public bool OnlineWriteEnabled { get; set; }
        public bool RedeemButtonEnabled { get; set; }
        public string RedeemButtonText { get; set; } = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0077);
        public string VoucherHintText { get; set; } = "";

        public bool GrandmasterReached { get; set; }
        public bool GrandmasterClaimed { get; set; }
        public bool GrandmasterClaimable { get; set; }
        public string GrandmasterTitle { get; set; } = "";
        public string GrandmasterDesc { get; set; } = "";
        public string GrandmasterButtonText { get; set; } = "";
        public bool GrandmasterButtonEnabled { get; set; }
    }

    /// <summary>
    /// 试炼志纯 C# 视图推导与筛选工具（零 UnityEngine 依赖，WebGL2/IL2CPP 安全）。
    /// 一切数据严格以服务端 <see cref="global::TrialJournalSnapshot"/> 为唯一真相，不推算战法印或伪造奖励。
    /// </summary>
    public static class TrialJournalUiState
    {
        public const uint DefaultGrandmasterRequiredSeals = 18u;

        public static TrialJournalUiView Evaluate(
            global::TrialJournalSnapshot snapshot,
            bool snapshotPending,
            bool actionPending,
            bool ready,
            bool requiresReconnect,
            string clientStatus,
            bool statusIsError,
            TrialJournalNavTab activeTab,
            uint selectedEntryId,
            uint lastErrorTipId = 0u)
        {
            var view = new TrialJournalUiView();
            bool hasSnapshot = snapshot != null && snapshot.Available;
            bool disconnected = requiresReconnect || !ready;

            if (!hasSnapshot)
            {
                view.Phase = disconnected ? TrialJournalVisualPhase.Disconnected : TrialJournalVisualPhase.FirstLoad;
                view.SeasonLabel = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0078);
                view.RuleLabel = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0079);
                view.SyncPillText = disconnected ? UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0080) : UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0081);
                view.SyncPillTone = disconnected ? TrialJournalBannerTone.Error : TrialJournalBannerTone.Warn;
                view.AlertText = disconnected
                    ? (string.IsNullOrEmpty(clientStatus) ? TrialJournalClient.RecoveryMessage : clientStatus)
                    : "";
                view.AlertTone = disconnected ? TrialJournalBannerTone.Error : TrialJournalBannerTone.None;
                view.FooterText = disconnected
                    ? UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0082)
                    : (string.IsNullOrEmpty(clientStatus) ? UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0083) : clientStatus);
                view.VoucherHintText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0084);
                // 服务端答复「当前不可用」时照实显示原因，不能一直停在「正在读取」。
                if (!disconnected && !string.IsNullOrEmpty(snapshot?.UnavailableReason))
                {
                    view.Unavailable = true;
                    view.AlertText = view.FooterText = UiText.ResolveServerText(snapshot.UnavailableReason);
                    view.AlertTone = TrialJournalBannerTone.Warn;
                    view.VoucherHintText = "";
                }
                view.RedeemButtonText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0077);
                view.RedeemButtonEnabled = false;
                view.OnlineWriteEnabled = false;
                view.GrandmasterTitle = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0085);
                view.GrandmasterDesc = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0086);
                view.GrandmasterButtonText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0087);
                view.GrandmasterButtonEnabled = false;
                return view;
            }

            var grandmaster = TrialJournalModels.FindGrandmasterMilestone(snapshot);
            uint gmReq = grandmaster != null && grandmaster.RequiredSeals > 0
                ? grandmaster.RequiredSeals
                : DefaultGrandmasterRequiredSeals;

            var seasonChapter = TrialJournalModels.FindChapter(snapshot, TrialJournalModels.ChapterSeasonal);
            var activeChapter = ResolveFocusChapter(snapshot, activeTab);
            var selectedEntry = TrialJournalModels.FindEntry(snapshot, selectedEntryId)
                ?? FirstVisibleEntry(snapshot, activeTab);

            bool anyLitOrRecorded = snapshot.TotalPermanentLitSeals > 0
                || (seasonChapter != null && seasonChapter.LitSealCount > 0)
                || HasAnyRecord(snapshot);
            bool isBagFull = statusIsError && lastErrorTipId == (uint)trial_journal_error.KTrialJournalBagFull;
            bool isRuleRevision = selectedEntry != null && selectedEntry.HasLegacyRecordOnly;
            bool isSeasonTab = activeTab == TrialJournalNavTab.Seasonal && seasonChapter != null;

            view.PermanentLitSeals = snapshot.TotalPermanentLitSeals;
            view.PermanentTotalSeals = snapshot.TotalPermanentSeals;
            view.GrandmasterRequiredSeals = gmReq;
            view.ActiveChapterLitSeals = activeChapter?.LitSealCount ?? (seasonChapter?.LitSealCount ?? 0u);
            view.ActiveChapterTotalSeals = activeChapter?.TotalSealCount ?? (seasonChapter?.TotalSealCount ?? 0u);
            view.ActiveChapterLabel = activeChapter?.ChapterName ?? UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0089);
            view.ClaimableMilestoneCount = TrialJournalModels.CountClaimableMilestones(snapshot);
            view.VoucherBalance = snapshot.VoucherBalance;
            view.BoundSandBalance = snapshot.BoundSandBalance;

            view.SeasonLabel = seasonChapter != null && !string.IsNullOrEmpty(seasonChapter.ChapterName)
                ? $"{TrialJournalModels.SeasonDisplayName(seasonChapter.SeasonId)} · {seasonChapter.ChapterName}"
                : UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0090);
            view.RuleLabel = selectedEntry != null && !string.IsNullOrEmpty(selectedEntry.RuleVersionName)
                ? $"{selectedEntry.RuleVersionName} v{selectedEntry.RuleVersion}"
                : UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0091);

            view.GrandmasterReached = grandmaster?.Reached ?? (snapshot.TotalPermanentLitSeals >= gmReq);
            view.GrandmasterClaimed = grandmaster?.Claimed ?? false;
            view.GrandmasterClaimable = grandmaster != null && grandmaster.Claimable;
            view.OnlineWriteEnabled = !disconnected && !actionPending && snapshot.CanOperate;

            // 九态优先级：断线 > 背包满错 > 刷新保留旧图 > 规则换代 > 季游隔离 > 18印宗师 > 真空档 > 进行中
            if (disconnected)
            {
                view.Phase = TrialJournalVisualPhase.Disconnected;
                view.SyncPillText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0080);
                view.SyncPillTone = TrialJournalBannerTone.Error;
                view.AlertText = string.IsNullOrEmpty(clientStatus)
                    ? UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0092)
                    : clientStatus;
                view.AlertTone = TrialJournalBannerTone.Error;
                view.FooterText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0093);
            }
            else if (isBagFull)
            {
                view.Phase = TrialJournalVisualPhase.BagFullError;
                view.SyncPillText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0094);
                view.SyncPillTone = TrialJournalBannerTone.Error;
                view.AlertText = clientStatus;
                view.AlertTone = TrialJournalBannerTone.Error;
                view.FooterText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0095);
            }
            else if (snapshotPending)
            {
                view.Phase = TrialJournalVisualPhase.Refreshing;
                view.SyncPillText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0096);
                view.SyncPillTone = TrialJournalBannerTone.Warn;
                view.AlertText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0097);
                view.AlertTone = TrialJournalBannerTone.Info;
                view.FooterText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0098);
            }
            else if (isRuleRevision)
            {
                view.Phase = TrialJournalVisualPhase.RuleRevision;
                view.SyncPillText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0099);
                view.SyncPillTone = TrialJournalBannerTone.Info;
                view.AlertText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0100);
                view.AlertTone = TrialJournalBannerTone.Info;
                view.FooterText = TrialJournalModels.LegacyRecordOnlyHint;
            }
            else if (isSeasonTab)
            {
                view.Phase = TrialJournalVisualPhase.SeasonalIsolated;
                view.SyncPillText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0099);
                view.SyncPillTone = TrialJournalBannerTone.Info;
                uint totalPerm = snapshot.TotalPermanentSeals > 0u ? snapshot.TotalPermanentSeals : 27u;
                view.AlertText = UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0101,totalPerm);
                view.AlertTone = TrialJournalBannerTone.Info;
                view.FooterText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0102);
            }
            else if (view.GrandmasterReached)
            {
                view.Phase = TrialJournalVisualPhase.GrandmasterReached;
                view.SyncPillText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0099);
                view.SyncPillTone = TrialJournalBannerTone.Info;
                view.AlertText = statusIsError ? clientStatus : "";
                view.AlertTone = statusIsError ? TrialJournalBannerTone.Error : TrialJournalBannerTone.None;
                view.FooterText = view.GrandmasterClaimed
                    ? UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0103)
                    : UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0104);
            }
            else if (!anyLitOrRecorded)
            {
                view.Phase = TrialJournalVisualPhase.Empty;
                view.SyncPillText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0099);
                view.SyncPillTone = TrialJournalBannerTone.Info;
                view.AlertText = statusIsError ? clientStatus : "";
                view.AlertTone = statusIsError ? TrialJournalBannerTone.Error : TrialJournalBannerTone.None;
                view.FooterText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0105);
            }
            else
            {
                view.Phase = TrialJournalVisualPhase.InProgress;
                view.SyncPillText = actionPending ? UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0106) : UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0099);
                view.SyncPillTone = actionPending ? TrialJournalBannerTone.Warn : TrialJournalBannerTone.Info;
                view.AlertText = !string.IsNullOrEmpty(clientStatus) && statusIsError ? clientStatus : "";
                view.AlertTone = !string.IsNullOrEmpty(clientStatus) && statusIsError
                    ? TrialJournalBannerTone.Error
                    : TrialJournalBannerTone.None;
                view.FooterText = !string.IsNullOrEmpty(clientStatus)
                    ? clientStatus
                    : UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0107);
            }

            // 连接正常但角色现在不能操作（如战斗中）：领取、兑换、前往都会置灰，把服务端给的原因说出来。断线、出错、刷新中的提示优先。
            if (!snapshot.CanOperate && !snapshotPending && view.AlertTone != TrialJournalBannerTone.Error
                && !string.IsNullOrEmpty(snapshot.ActionUnavailableReason))
            {
                view.AlertText = UiText.ResolveServerText(snapshot.ActionUnavailableReason);
                view.AlertTone = TrialJournalBannerTone.Warn;
            }

            // 拓印券状态
            bool canRedeem = view.OnlineWriteEnabled && TrialJournalModels.CanRedeemAnyArtifact(snapshot);
            view.RedeemButtonEnabled = canRedeem;
            if (disconnected)
            {
                view.VoucherHintText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0108);
                view.RedeemButtonText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0109);
            }
            else if (isBagFull)
            {
                view.VoucherHintText = UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0110,snapshot.VoucherBalance);
                view.RedeemButtonText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0111);
            }
            else if (snapshot.VoucherBalance == 0)
            {
                view.VoucherHintText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0112);
                view.RedeemButtonText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0113);
            }
            else
            {
                view.VoucherHintText = UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0114,snapshot.VoucherBalance);
                view.RedeemButtonText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0077);
            }

            // 右侧 M901「星阵宗师」卡状态
            if (view.GrandmasterClaimed)
            {
                view.GrandmasterTitle = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0115);
                view.GrandmasterDesc = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0116);
                view.GrandmasterButtonText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0117);
                view.GrandmasterButtonEnabled = true;
            }
            else if (view.GrandmasterClaimable)
            {
                view.GrandmasterTitle = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0118);
                view.GrandmasterDesc = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0119);
                view.GrandmasterButtonText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0120);
                view.GrandmasterButtonEnabled = view.OnlineWriteEnabled;
            }
            else
            {
                uint missing = gmReq > snapshot.TotalPermanentLitSeals ? gmReq - snapshot.TotalPermanentLitSeals : 0u;
                uint tolerance = snapshot.TotalPermanentSeals > gmReq ? snapshot.TotalPermanentSeals - gmReq : 0u;
                view.GrandmasterTitle = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0085);
                view.GrandmasterDesc = missing == 0
                    ? UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0121,gmReq)
                    : tolerance > 0
                        ? UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0122,missing,snapshot.TotalPermanentLitSeals,snapshot.TotalPermanentSeals,tolerance)
                        : UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0123,missing,snapshot.TotalPermanentLitSeals,snapshot.TotalPermanentSeals);
                view.GrandmasterButtonText = UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0124);
                view.GrandmasterButtonEnabled = !disconnected;
            }

            return view;
        }

        /// <summary>按当前页签筛选要展示的关卡格（不修改原快照，保留服务端排序）。</summary>
        public static List<global::TrialJournalEntryView> FilterEntries(
            global::TrialJournalSnapshot snapshot,
            TrialJournalNavTab tab)
        {
            var result = new List<global::TrialJournalEntryView>();
            if (snapshot?.Chapters == null || tab == TrialJournalNavTab.Milestones) return result;
            uint wantedChapter = tab switch
            {
                TrialJournalNavTab.Breakthrough => TrialJournalModels.ChapterBreakthrough,
                TrialJournalNavTab.ThreeRealms => TrialJournalModels.ChapterThreeRealms,
                TrialJournalNavTab.Seasonal => TrialJournalModels.ChapterSeasonal,
                TrialJournalNavTab.WildRealms => TrialJournalModels.ChapterWildRealms,
                _ => 0u,
            };
            for (int c = 0; c < snapshot.Chapters.Count; c++)
            {
                var chapter = snapshot.Chapters[c];
                if (chapter == null) continue;
                if (wantedChapter != 0u && chapter.ChapterId != wantedChapter) continue;
                if (chapter.Entries == null) continue;
                for (int i = 0; i < chapter.Entries.Count; i++)
                {
                    var entry = chapter.Entries[i];
                    if (entry != null) result.Add(entry);
                }
            }
            return result;
        }

        /// <summary>将关卡格 ID 反查其所属页签，供结算页「看试炼志」直达定位。</summary>
        public static TrialJournalNavTab ResolveTabForEntry(global::TrialJournalSnapshot snapshot, uint entryId)
        {
            if (snapshot?.Chapters == null || entryId == 0u) return TrialJournalNavTab.Overview;
            for (int c = 0; c < snapshot.Chapters.Count; c++)
            {
                var chapter = snapshot.Chapters[c];
                if (chapter?.Entries == null) continue;
                for (int i = 0; i < chapter.Entries.Count; i++)
                {
                    if (chapter.Entries[i]?.EntryId != entryId) continue;
                    return chapter.ChapterId switch
                    {
                        TrialJournalModels.ChapterBreakthrough => TrialJournalNavTab.Breakthrough,
                        TrialJournalModels.ChapterThreeRealms => TrialJournalNavTab.ThreeRealms,
                        TrialJournalModels.ChapterSeasonal => TrialJournalNavTab.Seasonal,
                        TrialJournalModels.ChapterWildRealms => TrialJournalNavTab.WildRealms,
                        _ => TrialJournalNavTab.Overview,
                    };
                }
            }
            return TrialJournalNavTab.Overview;
        }

        private static global::TrialJournalChapterView ResolveFocusChapter(
            global::TrialJournalSnapshot snapshot,
            TrialJournalNavTab tab)
        {
            uint chapterId = tab switch
            {
                TrialJournalNavTab.Breakthrough => TrialJournalModels.ChapterBreakthrough,
                TrialJournalNavTab.ThreeRealms => TrialJournalModels.ChapterThreeRealms,
                TrialJournalNavTab.Seasonal => TrialJournalModels.ChapterSeasonal,
                TrialJournalNavTab.WildRealms => TrialJournalModels.ChapterWildRealms,
                _ => TrialJournalModels.ChapterSeasonal,
            };
            return TrialJournalModels.FindChapter(snapshot, chapterId)
                ?? (snapshot.Chapters != null && snapshot.Chapters.Count > 0 ? snapshot.Chapters[0] : null);
        }

        private static global::TrialJournalEntryView FirstVisibleEntry(
            global::TrialJournalSnapshot snapshot,
            TrialJournalNavTab tab)
        {
            var entries = FilterEntries(snapshot, tab == TrialJournalNavTab.Milestones ? TrialJournalNavTab.Overview : tab);
            return entries.Count > 0 ? entries[0] : null;
        }

        private static bool HasAnyRecord(global::TrialJournalSnapshot snapshot)
        {
            if (snapshot?.Chapters == null) return false;
            for (int c = 0; c < snapshot.Chapters.Count; c++)
            {
                var entries = snapshot.Chapters[c]?.Entries;
                if (entries == null) continue;
                for (int i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    if (e != null && (e.SoloRecorded || e.CoopRecorded || e.HasLegacyRecordOnly))
                        return true;
                }
            }
            return false;
        }
    }
}
