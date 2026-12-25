using System;
using System.Collections.Generic;
using System.Globalization;
using Match;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Tournament
{
    public enum TournamentTab
    {
        Overview = 0,
        Squad = 1,
        Standings = 2,
        Rewards = 3,
        Hall = 4,
    }

    public enum TournamentBoardMode
    {
        Ranking = 0,
        Bracket = 1,
    }

    public enum TournamentModalKind
    {
        None = 0,
        CreateSquad = 1,
        InviteMember = 2,
        ConfirmLineup = 3,
        ConfirmLock = 4,
        IntermissionSwap = 5,
        WarmupSpar = 7,
        PredictionBoard = 8,
        SelectEmblem = 9,
        MvpHighlight = 10,
        BanLeyline = 11,
        HighlightsHall = 12,
    }

    public enum TournamentInviteQuickSource
    {
        Friends = 0,
        Guild = 1,
        Nearby = 2,
    }

    /// <summary>邀请弹窗快捷选人条目（来自好友 / 同帮 / 附近道友，纯不可变只读值）。</summary>
    public readonly struct TournamentInviteCandidate
    {
        public ulong PlayerId { get; }
        public string Name { get; }
        public string SourceTag { get; }
        public bool IsOnline { get; }
        public bool OnlineStatusKnown { get; }
        public string CharacterId { get; }

        public TournamentInviteCandidate(
            ulong playerId,
            string name,
            string sourceTag,
            bool isOnline,
            bool onlineStatusKnown,
            string characterId = null)
        {
            PlayerId = playerId;
            Name = name ?? string.Empty;
            SourceTag = sourceTag ?? string.Empty;
            IsOnline = isOnline;
            OnlineStatusKnown = onlineStatusKnown;
            CharacterId = characterId ?? string.Empty;
        }
    }

    public enum TournamentPrimaryCtaKind
    {
        None = 0,
        CreateSquad = 1,
        RegisterSquad = 2,
        StartQualifierMatch = 3,
        StartKnockoutMatch = 4,
        ClaimReward = 5,
        PreviewSquad = 6,
        IntermissionSwap = 7,
    }

    public readonly struct TournamentPrimaryCta
    {
        public TournamentPrimaryCtaKind Kind { get; }
        public string Label { get; }
        public string Note { get; }
        public bool Interactable { get; }
        public ulong MatchId { get; }

        public TournamentPrimaryCta(
            TournamentPrimaryCtaKind kind,
            string label,
            string note,
            bool interactable,
            ulong matchId = 0UL)
        {
            Kind = kind;
            Label = label ?? string.Empty;
            Note = note ?? string.Empty;
            Interactable = interactable;
            MatchId = matchId;
        }
    }

    public readonly struct TournamentTipRecovery
    {
        public bool KeepCreateModalInline { get; }
        public bool KeepLineupModalInline { get; }
        public bool AutoRefreshOverviewOnce { get; }
        public bool ShowNotOpenEmptyState { get; }

        public TournamentTipRecovery(
            bool keepCreateModalInline,
            bool keepLineupModalInline,
            bool autoRefreshOverviewOnce,
            bool showNotOpenEmptyState)
        {
            KeepCreateModalInline = keepCreateModalInline;
            KeepLineupModalInline = keepLineupModalInline;
            AutoRefreshOverviewOnce = autoRefreshOverviewOnce;
            ShowNotOpenEmptyState = showNotOpenEmptyState;
        }
    }

    public readonly struct TournamentSeasonChoice
    {
        public uint SeasonId { get; }
        public string Label { get; }
        public bool IsCurrent { get; }

        public TournamentSeasonChoice(uint seasonId, string label, bool isCurrent)
        {
            SeasonId = seasonId;
            Label = label ?? string.Empty;
            IsCurrent = isCurrent;
        }
    }

    /// <summary>
    /// 《群仙问道赛》纯 C# UI 状态推导模型（不依赖 UnityEngine，便于 EditMode / NUnit 离线全覆盖单测）：
    /// - 维护页签、榜单分页/历史赛季选择、四个轻弹窗与出战阵容草稿；
    /// - 使用独立单调时钟差校准服务端 ServerTimeMs 倒计时（严禁依赖本机系统时间或直接传 Time.realtimeSinceStartup）；
    /// - 按服务端快照推导阶段主 CTA、主城 HUD 轻提示与 15 个赛事 Tip 的恢复行为。
    /// </summary>
    public sealed class TournamentUiModel
    {
        public const int MinSquadNameChars = 2;
        public const int MaxSquadNameChars = 12;
        public const uint DefaultPageSize = 20u;

        public TournamentTab ActiveTab { get; set; } = TournamentTab.Overview;
        public TournamentBoardMode BoardMode { get; set; } = TournamentBoardMode.Ranking;
        public uint SelectedStandingsSeasonId { get; set; } = 0u;
        public uint StandingsPage { get; set; } = 1u;

        public TournamentModalKind ActiveModal { get; private set; } = TournamentModalKind.None;
        public TournamentInviteQuickSource InviteSource { get; set; } = TournamentInviteQuickSource.Friends;
        public ulong PendingMatchId { get; private set; }
        public bool LineupModalIsForMatchStart { get; private set; }
        public TournamentLeylineElement SelectedLeylineInspect { get; set; } = TournamentLeylineElement.TournamentLeylineUnspecified;
        public uint SelectedCreateEmblemId { get; set; } = 1u;
        public uint SelectedEmblemDraft { get; set; } = 1u;
        public string WarmupTargetSquadIdDraft { get; set; } = string.Empty;
        public TournamentLeylineElement WarmupLeylineDraft { get; set; } = TournamentLeylineElement.TournamentLeylineUnspecified;
        public TournamentMatchView InspectedMvpMatch { get; private set; }
        public TournamentMatchView BanTargetMatch { get; private set; }
        /// <summary>局间换阵弹窗正在编排的那一场。</summary>
        public TournamentMatchView IntermissionMatch { get; private set; }

        public string CreateNameDraft { get; set; } = string.Empty;
        public string InvitePlayerIdDraft { get; set; } = string.Empty;
        public string ModalInlineError { get; set; } = string.Empty;
        public bool ShowNotOpenState { get; set; }

        private readonly List<ulong> _lineupDraft = new List<ulong>();
        private TournamentOverviewSnapshot _observedOverview;
        private float _overviewObservedRealtime;
        private TournamentOverviewSnapshot _topStandingsPulledFor;
        private TournamentOverviewSnapshot _intermissionOverview;
        private TournamentStandingsSnapshot _intermissionStandings;

        public IReadOnlyList<ulong> LineupDraft => _lineupDraft;

        public void ResetSession()
        {
            ActiveTab = TournamentTab.Overview;
            BoardMode = TournamentBoardMode.Ranking;
            InviteSource = TournamentInviteQuickSource.Friends;
            SelectedStandingsSeasonId = 0u;
            StandingsPage = 1u;
            CloseModal();
            ShowNotOpenState = false;
            _observedOverview = null;
            _overviewObservedRealtime = 0f;
            _topStandingsPulledFor = null;
        }

        /// <summary>收到新 Overview 引用时记录对应单调秒表时刻，用于后续无漂移倒计时。</summary>
        public void ObserveOverview(TournamentOverviewSnapshot overview, float nowRealtimeSeconds)
        {
            if (ReferenceEquals(_observedOverview, overview)) return;
            _observedOverview = overview;
            _overviewObservedRealtime = nowRealtimeSeconds;
            if (overview != null && overview.HasSeason)
            {
                ShowNotOpenState = !overview.IsEnabled;
            }
        }

        /// <summary>海选总览卡「前 5 强」用的榜单：只认本季第 1 页。手上是往届或别的页时返回 null，不拿它顶数。</summary>
        public static TournamentStandingsSnapshot TopStandings(
            TournamentOverviewSnapshot overview, TournamentStandingsSnapshot standings) =>
            standings != null && standings.Page == 1u && standings.IsOfSeason(overview?.Season?.SeasonId ?? 0u) ? standings : null;

        public static bool NeedsTopStandings(TournamentOverviewSnapshot overview, TournamentStandingsSnapshot standings) =>
            overview?.Season?.Stage == TournamentStage.Qualifier && TopStandings(overview, standings) == null;

        /// <summary>总览变化时要不要自动补拉「前 5 强」。同一份总览只补一次：被限流、熔断或失败时客户端会当场再通知一次变化，
        /// 不记住就会在原地反复拉，直到栈溢出。</summary>
        public bool TryBeginTopStandingsPull(TournamentOverviewSnapshot overview, TournamentStandingsSnapshot standings)
        {
            if (!NeedsTopStandings(overview, standings) || ReferenceEquals(overview, _topStandingsPulledFor)) return false;
            _topStandingsPulledFor = overview;
            return true;
        }

        /// <summary>列表页用的榜单：不是所选赛季的（换赛季的请求没回来或失败了）返回 null，否则往届的队伍会顶着本季的标题，还亮着助威按钮。</summary>
        public TournamentStandingsSnapshot SelectedStandings(
            TournamentOverviewSnapshot overview, TournamentStandingsSnapshot standings)
        {
            uint seasonId = SelectedStandingsSeasonId != 0u ? SelectedStandingsSeasonId : overview?.Season?.SeasonId ?? 0u;
            return standings != null && standings.IsOfSeason(seasonId) ? standings : null;
        }

        /// <summary>《神机问道榜》弹窗用的数据：换赛季之后手上还留着上一份，不是所选赛季的返回 null，弹窗显示「正在同步」。</summary>
        public TournamentPredictionBoardSnapshot SelectedPredictionBoard(
            TournamentOverviewSnapshot overview, TournamentPredictionBoardSnapshot board) =>
            board != null && IsSelectedSeason(overview, board.SeasonId) ? board : null;

        /// <summary>《本季名局录》弹窗用的数据，规则同上。</summary>
        public TournamentHighlightsSnapshot SelectedHighlights(
            TournamentOverviewSnapshot overview, TournamentHighlightsSnapshot highlights) =>
            highlights != null && IsSelectedSeason(overview, highlights.SeasonId) ? highlights : null;

        // 没选往届时看的是本季：刚换季、总览还没重拉时，「本季」答回来的是更新的一季，也算对得上。
        private bool IsSelectedSeason(TournamentOverviewSnapshot overview, uint seasonId) =>
            SelectedStandingsSeasonId != 0u
                ? seasonId == SelectedStandingsSeasonId
                : seasonId >= (overview?.Season?.SeasonId ?? 0u);

        /// <summary>按 UNITY-HANDOFF §11 校准计算当前阶段剩余毫秒数。</summary>
        public ulong ComputeStageRemainingMs(TournamentOverviewSnapshot overview, float nowRealtimeSeconds)
        {
            if (overview == null) return 0UL;
            ObserveOverview(overview, nowRealtimeSeconds);
            float elapsed = Math.Max(0f, nowRealtimeSeconds - _overviewObservedRealtime);
            return overview.CurrentStageRemainingMs(overview.CapturedAtLocalSeconds + elapsed);
        }

        /// <summary>V2：校准计算 BO3 局间换阵剩余毫秒数（以服务端 ServerTimeMs 校准本地单调时间，绝不逐秒递减漂移）。</summary>
        public ulong ComputeIntermissionRemainingMs(
            TournamentOverviewSnapshot overview,
            TournamentMatchView match,
            float nowRealtimeSeconds)
        {
            if (overview == null || match == null) return 0UL;
            ObserveOverview(overview, nowRealtimeSeconds);
            float elapsed = Math.Max(0f, nowRealtimeSeconds - _overviewObservedRealtime);
            return overview.IntermissionRemainingMs(match, overview.CapturedAtLocalSeconds + elapsed);
        }

        public void OpenIntermissionModal(TournamentSquadView squad, uint battleTeamSize, TournamentMatchView match)
        {
            ActiveModal = TournamentModalKind.IntermissionSwap;
            IntermissionMatch = match;
            PendingMatchId = match?.MatchId ?? 0UL;
            LineupModalIsForMatchStart = true;
            SelectedLeylineInspect = match != null && match.CurrentLeylineElement != TournamentLeylineElement.TournamentLeylineUnspecified
                ? match.CurrentLeylineElement
                : TournamentLeylineElement.TournamentLeylineMetal;
            ModalInlineError = string.Empty;
            SeedLineupDraft(squad, battleTeamSize);
        }

        /// <summary>
        /// 界面每次刷新时调用：新到的总览或榜单里有弹窗里的那一场，就换成新的那份。
        /// 弹窗认的是打开时的那一场，不是总览里的活跃场次：从对阵树打开时总览可能还停在上一次拉取，那时它是空的或者还是上一轮。
        /// 只看这次新到的快照；没变的不动它，否则更早拉的榜单会把刚更新的就绪状态盖回去。
        /// </summary>
        public void ObserveIntermission(TournamentOverviewSnapshot overview, TournamentStandingsSnapshot standings)
        {
            bool overviewArrived = !ReferenceEquals(overview, _intermissionOverview);
            bool standingsArrived = !ReferenceEquals(standings, _intermissionStandings);
            _intermissionOverview = overview;
            _intermissionStandings = standings;
            if (IntermissionMatch == null) return;
            ulong matchId = IntermissionMatch.MatchId;
            TournamentMatchView latest = null;
            if (overviewArrived && overview?.MyActiveMatch?.MatchId == matchId) latest = overview.MyActiveMatch;
            else if (standingsArrived) latest = standings?.FindMatch(matchId);
            if (latest != null) IntermissionMatch = latest;
        }

        public void OpenCreateModal()
        {
            ActiveModal = TournamentModalKind.CreateSquad;
            SelectedCreateEmblemId = TournamentFormatting.NormalizeEmblemId(SelectedCreateEmblemId);
            ModalInlineError = string.Empty;
        }

        public void OpenSelectEmblemModal(uint currentEmblemId)
        {
            ActiveModal = TournamentModalKind.SelectEmblem;
            SelectedEmblemDraft = TournamentFormatting.NormalizeEmblemId(currentEmblemId);
            ModalInlineError = string.Empty;
        }

        public void OpenWarmupModal(TournamentSquadView squad, uint battleTeamSize)
        {
            ActiveModal = TournamentModalKind.WarmupSpar;
            WarmupTargetSquadIdDraft = string.Empty;
            WarmupLeylineDraft = TournamentLeylineElement.TournamentLeylineUnspecified;
            ModalInlineError = string.Empty;
            SeedLineupDraft(squad, battleTeamSize);
        }

        public void OpenPredictionBoardModal()
        {
            ActiveModal = TournamentModalKind.PredictionBoard;
            ModalInlineError = string.Empty;
        }

        public void OpenMvpHighlightModal(TournamentMatchView match)
        {
            if (match == null || match.MvpPlayerId == 0UL) return;
            ActiveModal = TournamentModalKind.MvpHighlight;
            InspectedMvpMatch = match.Clone();
            ModalInlineError = string.Empty;
        }

        public void OpenBanLeylineModal(TournamentMatchView match)
        {
            if (match == null || match.MatchId == 0UL) return;
            ActiveModal = TournamentModalKind.BanLeyline;
            BanTargetMatch = match.Clone();
            ModalInlineError = string.Empty;
        }

        public void OpenHighlightsModal()
        {
            ActiveModal = TournamentModalKind.HighlightsHall;
            ModalInlineError = string.Empty;
        }

        public void OpenInviteModal()
        {
            ActiveModal = TournamentModalKind.InviteMember;
            InvitePlayerIdDraft = string.Empty;
            ModalInlineError = string.Empty;
        }

        public void OpenConfirmLockModal()
        {
            ActiveModal = TournamentModalKind.ConfirmLock;
            ModalInlineError = string.Empty;
        }

        public void OpenLineupModal(TournamentSquadView squad, uint battleTeamSize, ulong matchId, bool forMatchStart)
        {
            ActiveModal = TournamentModalKind.ConfirmLineup;
            PendingMatchId = matchId;
            LineupModalIsForMatchStart = forMatchStart;
            ModalInlineError = string.Empty;
            SeedLineupDraft(squad, battleTeamSize);
        }

        public void SeedLineupDraft(TournamentSquadView squad, uint battleTeamSize)
        {
            _lineupDraft.Clear();
            if (squad == null || squad.Members.Count == 0) return;
            uint cap = battleTeamSize == 0 ? 3u : battleTeamSize;
            var starters = new List<TournamentMemberView>();
            for (int i = 0; i < squad.Members.Count; i++)
            {
                var m = squad.Members[i];
                if (m != null && m.StarterSlot > 0) starters.Add(m);
            }
            starters.Sort((a, b) => a.StarterSlot.CompareTo(b.StarterSlot));
            for (int i = 0; i < starters.Count && _lineupDraft.Count < cap; i++)
            {
                if (!_lineupDraft.Contains(starters[i].PlayerId))
                    _lineupDraft.Add(starters[i].PlayerId);
            }
            for (int i = 0; i < squad.Members.Count && _lineupDraft.Count < cap; i++)
            {
                var m = squad.Members[i];
                if (m != null && !_lineupDraft.Contains(m.PlayerId))
                    _lineupDraft.Add(m.PlayerId);
            }
        }

        public bool ToggleLineupMember(ulong playerId, uint requiredSize)
        {
            if (playerId == 0UL) return false;
            int idx = _lineupDraft.IndexOf(playerId);
            if (idx >= 0)
            {
                _lineupDraft.RemoveAt(idx);
                ModalInlineError = string.Empty;
                return true;
            }
            uint limit = requiredSize == 0 ? 3u : requiredSize;
            if (_lineupDraft.Count >= limit)
            {
                ModalInlineError = UiText.Format(UiTextIds.GAME_TOURNAMENT_0201,limit);
                return false;
            }
            _lineupDraft.Add(playerId);
            ModalInlineError = string.Empty;
            return true;
        }

        public bool IsMemberSelectedInDraft(ulong playerId) => _lineupDraft.Contains(playerId);

        public bool IsLineupDraftComplete(uint requiredSize)
        {
            uint need = requiredSize == 0 ? 3u : requiredSize;
            return _lineupDraft.Count == need;
        }

        public void CloseModal()
        {
            ActiveModal = TournamentModalKind.None;
            PendingMatchId = 0UL;
            LineupModalIsForMatchStart = false;
            InspectedMvpMatch = null;
            BanTargetMatch = null;
            IntermissionMatch = null;
            ModalInlineError = string.Empty;
        }

        public static bool ValidateSquadNameLength(string raw, out int charCount)
        {
            string trimmed = (raw ?? string.Empty).Trim();
            charCount = CountUnicodeCodePoints(trimmed);
            return charCount >= MinSquadNameChars && charCount <= MaxSquadNameChars;
        }

        public static int CountUnicodeCodePoints(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int count = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    i++;
                count++;
            }
            return count;
        }

        public static bool TryParsePlayerId(string raw, out ulong playerId)
        {
            playerId = 0UL;
            string trimmed = (raw ?? string.Empty).Trim();
            return ulong.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out playerId) && playerId != 0UL;
        }

        /// <summary>按服务端快照推导右侧行动卡唯一阶段主 CTA，绝不伪造资格或本地改状态。</summary>
        public static TournamentPrimaryCta DerivePrimaryCta(
            TournamentOverviewSnapshot overview, ulong playerId, bool isBusy)
        {
            if (overview == null || !overview.HasSeason || !overview.IsEnabled)
                return new TournamentPrimaryCta(TournamentPrimaryCtaKind.None, UiText.Get(UiTextIds.GAME_TOURNAMENT_0202), UiText.Get(UiTextIds.GAME_TOURNAMENT_0203), false);

            var season = overview.Season;
            var squad = overview.MySquad;
            bool isCaptain = overview.IsCaptain(playerId);
            uint teamSize = season.BattleTeamSize == 0 ? 3u : season.BattleTeamSize;

            if (!overview.HasSquad)
            {
                if (season.Stage == TournamentStage.Registration)
                    return new TournamentPrimaryCta(TournamentPrimaryCtaKind.CreateSquad, UiText.Get(UiTextIds.GAME_TOURNAMENT_0204),
                        UiText.Get(UiTextIds.GAME_TOURNAMENT_0205), !isBusy);
                if (season.Stage == TournamentStage.Settled && overview.HasClaimableReward)
                    return new TournamentPrimaryCta(TournamentPrimaryCtaKind.ClaimReward, UiText.Get(UiTextIds.GAME_TOURNAMENT_0206),
                        UiText.Get(UiTextIds.GAME_TOURNAMENT_0207), !isBusy);
                return new TournamentPrimaryCta(TournamentPrimaryCtaKind.None, UiText.Get(UiTextIds.GAME_TOURNAMENT_0208),
                    UiText.Get(UiTextIds.GAME_TOURNAMENT_0209), false);
            }

            switch (season.Stage)
            {
                case TournamentStage.Registration:
                    if (squad.State == TournamentSquadState.Registered)
                        return new TournamentPrimaryCta(TournamentPrimaryCtaKind.None, UiText.Get(UiTextIds.GAME_TOURNAMENT_0210),
                            UiText.Get(UiTextIds.GAME_TOURNAMENT_0211), false);
                    if (!isCaptain)
                        return new TournamentPrimaryCta(TournamentPrimaryCtaKind.PreviewSquad, UiText.Get(UiTextIds.GAME_TOURNAMENT_0212),
                            UiText.Get(UiTextIds.GAME_TOURNAMENT_0213), true);
                    if (squad.MemberCount < teamSize)
                    {
                        uint missing = teamSize - squad.MemberCount;
                        return new TournamentPrimaryCta(TournamentPrimaryCtaKind.RegisterSquad,
                            UiText.Format(UiTextIds.GAME_TOURNAMENT_0214,missing), UiText.Format(UiTextIds.GAME_TOURNAMENT_0215,teamSize), false);
                    }
                    return new TournamentPrimaryCta(TournamentPrimaryCtaKind.RegisterSquad, UiText.Get(UiTextIds.GAME_TOURNAMENT_0216),
                        UiText.Get(UiTextIds.GAME_TOURNAMENT_0217), !isBusy);

                case TournamentStage.Qualifier:
                {
                    if (squad.State != TournamentSquadState.Registered)
                        return new TournamentPrimaryCta(TournamentPrimaryCtaKind.None, UiText.Get(UiTextIds.GAME_TOURNAMENT_0218),
                            UiText.Get(UiTextIds.GAME_TOURNAMENT_0219), false);
                    uint maxMatches = season.QualifierMaxMatches == 0 ? 6u : season.QualifierMaxMatches;
                    uint remaining = maxMatches > squad.QualifierPlayed ? maxMatches - squad.QualifierPlayed : 0u;
                    if (remaining == 0u)
                        return new TournamentPrimaryCta(TournamentPrimaryCtaKind.None,
                            UiText.Format(UiTextIds.GAME_TOURNAMENT_0220,maxMatches,maxMatches), UiText.Get(UiTextIds.GAME_TOURNAMENT_0221), false);
                    var activeMatch = overview.MyActiveMatch;
                    if (activeMatch != null && activeMatch.Phase == TournamentMatchPhase.Qualifier
                        && activeMatch.State == TournamentMatchState.WaitingOpponent)
                        return new TournamentPrimaryCta(TournamentPrimaryCtaKind.None, UiText.Get(UiTextIds.GAME_TOURNAMENT_0222),
                            UiText.Get(UiTextIds.GAME_TOURNAMENT_0223), false);
                    // 已配上对手或已开打：再点「发起海选匹配」服务端也只会把这一场原样答回来，不给一个点了没变化的按钮
                    if (activeMatch != null && activeMatch.Phase == TournamentMatchPhase.Qualifier
                        && (activeMatch.State == TournamentMatchState.Ready || activeMatch.State == TournamentMatchState.InBattle))
                        return new TournamentPrimaryCta(TournamentPrimaryCtaKind.None, UiText.Get(UiTextIds.GAME_TOURNAMENT_0107),
                            UiText.Get(UiTextIds.GAME_TOURNAMENT_0229), false, activeMatch.MatchId);
                    if (!isCaptain)
                        return new TournamentPrimaryCta(TournamentPrimaryCtaKind.PreviewSquad, UiText.Get(UiTextIds.GAME_TOURNAMENT_0224),
                            UiText.Format(UiTextIds.GAME_TOURNAMENT_0225,remaining), true);
                    return new TournamentPrimaryCta(TournamentPrimaryCtaKind.StartQualifierMatch,
                        UiText.Format(UiTextIds.GAME_TOURNAMENT_0226,remaining), UiText.Get(UiTextIds.GAME_TOURNAMENT_0227), !isBusy, 0UL);
                }

                case TournamentStage.Knockout:
                {
                    var active = overview.MyActiveMatch;
                    // 各轮的场次开赛时就全建好了：上一轮打完、对手还没决出时，本队的下一场只有自己一方，这时备战服务端一律拒
                    if (active != null && active.Phase == TournamentMatchPhase.Knockout
                        && active.SquadAId != 0UL && active.SquadBId != 0UL)
                    {
                        if (active.State == TournamentMatchState.InBattle)
                            return new TournamentPrimaryCta(TournamentPrimaryCtaKind.None, UiText.Get(UiTextIds.GAME_TOURNAMENT_0228),
                                UiText.Get(UiTextIds.GAME_TOURNAMENT_0229), false, active.MatchId);
                        if (active.State == TournamentMatchState.Intermission)
                        {
                            bool myReady = (active.SquadAId == squad.SquadId && active.ReadyA)
                                || (active.SquadBId == squad.SquadId && active.ReadyB);
                            string boScore = TournamentFormatting.FormatBo3Score(active);
                            string label = myReady ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0230) : (isCaptain ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0231) : UiText.Get(UiTextIds.GAME_TOURNAMENT_0230));
                            string note = myReady
                                ? UiText.Format(UiTextIds.GAME_TOURNAMENT_0232,active.CurrentGameIndex,boScore)
                                : UiText.Format(UiTextIds.GAME_TOURNAMENT_0233,active.CurrentGameIndex,boScore);
                            return new TournamentPrimaryCta(TournamentPrimaryCtaKind.IntermissionSwap, label, note, !isBusy, active.MatchId);
                        }
                        if (active.State == TournamentMatchState.WaitingOpponent || active.State == TournamentMatchState.Ready)
                        {
                            bool myReady = (active.SquadAId == squad.SquadId && active.ReadyA)
                                || (active.SquadBId == squad.SquadId && active.ReadyB);
                            if (myReady)
                                return new TournamentPrimaryCta(TournamentPrimaryCtaKind.None, UiText.Get(UiTextIds.GAME_TOURNAMENT_0222),
                                    UiText.Get(UiTextIds.GAME_TOURNAMENT_0234), false, active.MatchId);
                            if (!isCaptain)
                                return new TournamentPrimaryCta(TournamentPrimaryCtaKind.PreviewSquad, UiText.Get(UiTextIds.GAME_TOURNAMENT_0235),
                                    UiText.Get(UiTextIds.GAME_TOURNAMENT_0236), true, active.MatchId);
                            return new TournamentPrimaryCta(TournamentPrimaryCtaKind.StartKnockoutMatch, UiText.Get(UiTextIds.GAME_TOURNAMENT_0237),
                                UiText.Get(UiTextIds.GAME_TOURNAMENT_0238), !isBusy, active.MatchId);
                        }
                    }
                    return new TournamentPrimaryCta(TournamentPrimaryCtaKind.None,
                        squad.State == TournamentSquadState.Champion ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0098) : UiText.Get(UiTextIds.GAME_TOURNAMENT_0239),
                        UiText.Get(UiTextIds.GAME_TOURNAMENT_0240), false);
                }

                case TournamentStage.Settled:
                    if (overview.HasClaimableReward)
                        return new TournamentPrimaryCta(TournamentPrimaryCtaKind.ClaimReward, UiText.Get(UiTextIds.GAME_TOURNAMENT_0206),
                            UiText.Get(UiTextIds.GAME_TOURNAMENT_0241), !isBusy);
                    bool anyClaimed = false;
                    for (int i = 0; i < overview.MyRewards.Count; i++)
                    {
                        if (overview.MyRewards[i].DeliveryState == TournamentRewardDeliveryState.TournamentRewardDeliveryClaimed)
                        {
                            anyClaimed = true;
                            break;
                        }
                    }
                    return new TournamentPrimaryCta(TournamentPrimaryCtaKind.None,
                        anyClaimed ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0242) : UiText.Get(UiTextIds.GAME_TOURNAMENT_0243),
                        anyClaimed ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0244) : UiText.Get(UiTextIds.GAME_TOURNAMENT_0245), false);

                default:
                    return new TournamentPrimaryCta(TournamentPrimaryCtaKind.None, UiText.Get(UiTextIds.GAME_TOURNAMENT_0202), string.Empty, false);
            }
        }

        /// <summary>主城 HUD 入口动态轻状态文案（无焦虑红点）。</summary>
        public string DeriveHudSubtitle(TournamentOverviewSnapshot overview, float nowRealtimeSeconds)
        {
            if (overview == null || !overview.HasSeason) return UiText.Get(UiTextIds.GAME_TOURNAMENT_0246);
            if (!overview.IsEnabled) return UiText.Get(UiTextIds.GAME_TOURNAMENT_0202);
            var season = overview.Season;
            switch (season.Stage)
            {
                case TournamentStage.Registration:
                {
                    if (overview.HasPendingInvites) return UiText.Format(UiTextIds.GAME_TOURNAMENT_0247,overview.PendingInvites.Count);
                    ulong rem = ComputeStageRemainingMs(overview, nowRealtimeSeconds);
                    return rem > 0 ? UiText.Format(UiTextIds.GAME_TOURNAMENT_0248,TournamentFormatting.FormatCountdown(rem)) : UiText.Get(UiTextIds.GAME_TOURNAMENT_0249);
                }
                case TournamentStage.Qualifier:
                {
                    if (overview.HasSquad && overview.MySquad.State == TournamentSquadState.Registered)
                    {
                        uint max = season.QualifierMaxMatches == 0 ? 6u : season.QualifierMaxMatches;
                        return UiText.Format(UiTextIds.GAME_TOURNAMENT_0250,overview.MySquad.QualifierPlayed,max);
                    }
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0251);
                }
                case TournamentStage.Knockout:
                    if (overview.MyActiveMatch != null && overview.MyActiveMatch.State == TournamentMatchState.Intermission)
                        return UiText.Get(UiTextIds.GAME_TOURNAMENT_0252);
                    return overview.FeaturedMatches.Count > 0 ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0253) : UiText.Get(UiTextIds.GAME_TOURNAMENT_0092);
                case TournamentStage.Settled:
                    return overview.HasClaimableReward ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0254) : UiText.Get(UiTextIds.GAME_TOURNAMENT_0255);
                default:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0246);
            }
        }

        /// <summary>按结构化服务端 Tip ID 决定 UI 恢复路径（严格对齐 UNITY-HANDOFF 15 个赛事 Tip 表）。</summary>
        public static TournamentTipRecovery ClassifyTipRecovery(uint tipId)
        {
            switch (tipId)
            {
                case (uint)match_error.KMatchTournamentNotOpen:
                    return new TournamentTipRecovery(false, false, false, true);
                case (uint)match_error.KMatchTournamentSquadNameInvalid:
                case (uint)match_error.KMatchTournamentEmblemInvalid:
                    return new TournamentTipRecovery(true, false, false, false);
                case (uint)match_error.KMatchTournamentLineupInvalid:
                    return new TournamentTipRecovery(false, true, false, false);
                case (uint)match_error.KMatchTournamentStageClosed:
                case (uint)match_error.KMatchTournamentAlreadyInSquad:
                case (uint)match_error.KMatchTournamentSquadNotFound:
                case (uint)match_error.KMatchTournamentNotCaptain:
                case (uint)match_error.KMatchTournamentSquadFull:
                case (uint)match_error.KMatchTournamentSquadLocked:
                case (uint)match_error.KMatchTournamentInviteNotFound:
                case (uint)match_error.KMatchTournamentQualifierLimit:
                case (uint)match_error.KMatchTournamentMatchNotReady:
                case (uint)match_error.KMatchTournamentAlreadyCheered:
                case (uint)match_error.KMatchTournamentRewardUnavailable:
                case (uint)match_error.KMatchTournamentPredictionClosed:
                case (uint)match_error.KMatchTournamentPredictionTargetInvalid:
                case (uint)match_error.KMatchTournamentWarmupUnavailable:
                    return new TournamentTipRecovery(false, false, true, false);
                default:
                    return new TournamentTipRecovery(false, false, false, false);
            }
        }

        /// <summary>V2：淘汰赛公开战报允许全服观看；海选/私密局仅参战方本队允许回放。</summary>
        public static bool CanWatchReplay(TournamentMatchView match, TournamentSquadView mySquad)
        {
            if (match == null) return false;
            ulong bid = ResolveLatestReplayBattleId(match);
            if (bid == 0UL) return false;
            if (match.PublicReplayAvailable) return true;
            if (mySquad == null || match.State != TournamentMatchState.Finished) return false;
            return match.SquadAId == mySquad.SquadId || match.SquadBId == mySquad.SquadId;
        }

        /// <summary>V3 模块 E：仅未开战且对阵双方已确定的淘汰赛对局允许提交/修改免费竞猜。首局开打即锁整个系列赛：
        /// BO3 下一局就绪时也是 Ready，那时前面几局的结果已知（与服务端 PredictTournamentMatch 同一口径）。
        /// 赛事总开关或竞猜开关关着时服务端一律拒，两个开关都看 season（与对局来自同一次积分榜应答）。</summary>
        public static bool CanPredictMatch(TournamentSeasonView season, TournamentMatchView match)
        {
            if (season == null || !season.Enabled || !season.PredictionEnabled) return false;
            if (match == null || match.Phase != TournamentMatchPhase.Knockout) return false;
            if (match.SquadAId == 0UL || match.SquadBId == 0UL) return false;
            if (match.WinsA > 0u || match.WinsB > 0u) return false;
            return match.State == TournamentMatchState.WaitingOpponent || match.State == TournamentMatchState.Ready;
        }

        /// <summary>现在能不能去助威：本季还没投，且服务端说这一季还收助威。收不收只认赛季视图的 CheerWindowOpen，
        /// 由服务端与 CheerTournamentSquad 的拦截用同一个判定给出，客户端不自己推规则（自己推的那份漏了总览卡，封盘后仍显示「去选队助威」）。
        /// 总览卡传总览里的赛季，列表页传积分榜应答里的赛季（与页上的对阵树来自同一次应答）。</summary>
        public static bool CanCheer(TournamentSeasonView season, bool hasCheered)
        {
            return season != null && season.CheerWindowOpen && !hasCheered;
        }

        /// <summary>列表页这一行能不能助威：现在收助威，而且这支队还在比。淘汰赛开打前榜上也列着没进对阵树的队，
        /// 它们已经出局，助威一定被拒（CheerTournamentSquad 只收已报名的队）。</summary>
        public static bool CanCheerSquad(TournamentSeasonView season, bool hasCheered, TournamentSquadState squadState)
        {
            return CanCheer(season, hasCheered) && squadState == TournamentSquadState.Registered;
        }

        /// <summary>V3 模块 D：仅热身开关开着、报名期或海选期、满首发人数且由队长发起零积分热身约战。</summary>
        public static bool CanStartWarmup(TournamentOverviewSnapshot overview, ulong playerId)
        {
            if (overview == null || !overview.HasSeason || !overview.IsEnabled || !overview.HasSquad) return false;
            if (!overview.Season.WarmupSparEnabled || !overview.IsCaptain(playerId)) return false;
            var stage = overview.Season.Stage;
            if (stage != TournamentStage.Registration && stage != TournamentStage.Qualifier) return false;
            uint need = overview.Season.BattleTeamSize == 0u ? 3u : overview.Season.BattleTeamSize;
            return overview.MySquad.MemberCount >= need;
        }

        /// <summary>V4 模块 H：仅 BO3 淘汰赛首局双方就绪前（0:0 且 WAITING；双方一就绪就按当时的灵脉开局，服务端不再收禁选），
        /// 且禁选开关开着、当前玩家为参战两队队长之一时允许禁选灵脉。</summary>
        public static bool CanBanLeyline(TournamentMatchView match, TournamentOverviewSnapshot overview, ulong playerId)
        {
            if (match == null || overview == null || !overview.HasSeason || !overview.IsEnabled || !overview.HasSquad)
                return false;
            if (overview.Season.Stage != TournamentStage.Knockout || !overview.Season.LeylineBanEnabled) return false;
            if (!overview.IsCaptain(playerId)) return false;
            if (match.Phase != TournamentMatchPhase.Knockout || match.BestOf < 3u) return false;
            if (match.WinsA > 0u || match.WinsB > 0u) return false;
            if (match.SquadAId == 0UL || match.SquadBId == 0UL) return false;
            if (match.State != TournamentMatchState.WaitingOpponent) return false;
            ulong mySq = overview.MySquad.SquadId;
            return mySq == match.SquadAId || mySq == match.SquadBId;
        }

        /// <summary>解析该场可播放的最新一局战报 battle_id（兼容 BO3 多局与 BO1 单局）。</summary>
        public static ulong ResolveLatestReplayBattleId(TournamentMatchView match)
        {
            if (match == null) return 0UL;
            for (int i = match.GameBattleIds.Count - 1; i >= 0; i--)
            {
                if (match.GameBattleIds[i] != 0UL) return match.GameBattleIds[i];
            }
            return match.BattleId;
        }

        /// <summary>生成榜单赛季切换选项（首项恒为当前赛季，其余来自历届冠军殿堂）。</summary>
        public static List<TournamentSeasonChoice> BuildSeasonChoices(TournamentOverviewSnapshot overview)
        {
            var list = new List<TournamentSeasonChoice>
            {
                new TournamentSeasonChoice(0u, UiText.Get(UiTextIds.GAME_TOURNAMENT_0256), true),
            };
            if (overview == null) return list;
            uint currentId = overview.Season?.SeasonId ?? 0u;
            for (int i = 0; i < overview.HallOfFame.Count; i++)
            {
                var past = overview.HallOfFame[i];
                if (past == null || past.SeasonId == 0u || past.SeasonId == currentId) continue;
                string label = !string.IsNullOrEmpty(past.SeasonName)
                    ? $"S{past.SeasonId} · {past.SeasonName}"
                    : UiText.Format(UiTextIds.GAME_TOURNAMENT_0257,past.SeasonId);
                list.Add(new TournamentSeasonChoice(past.SeasonId, label, false));
            }
            return list;
        }

        /// <summary>过滤邀请弹窗候选道友：剔除本人与已在队成员、按角色 ID 去重、在线优先排列。</summary>
        public static List<TournamentInviteCandidate> FilterInviteCandidates(
            IEnumerable<TournamentInviteCandidate> raw,
            ulong localPlayerId,
            TournamentSquadView mySquad)
        {
            var result = new List<TournamentInviteCandidate>();
            if (raw == null) return result;
            var excluded = new HashSet<ulong>();
            if (localPlayerId != 0UL) excluded.Add(localPlayerId);
            if (mySquad != null)
            {
                for (int i = 0; i < mySquad.Members.Count; i++)
                {
                    var m = mySquad.Members[i];
                    if (m != null && m.PlayerId != 0UL) excluded.Add(m.PlayerId);
                }
            }
            var seen = new HashSet<ulong>();
            foreach (var c in raw)
            {
                if (c.PlayerId == 0UL || excluded.Contains(c.PlayerId) || !seen.Add(c.PlayerId)) continue;
                result.Add(c);
            }
            result.Sort((a, b) =>
            {
                int oa = a.OnlineStatusKnown && a.IsOnline ? 0 : (a.OnlineStatusKnown ? 2 : 1);
                int ob = b.OnlineStatusKnown && b.IsOnline ? 0 : (b.OnlineStatusKnown ? 2 : 1);
                int cmp = oa.CompareTo(ob);
                if (cmp != 0) return cmp;
                return string.Compare(a.Name, b.Name, StringComparison.Ordinal);
            });
            return result;
        }
    }
}
