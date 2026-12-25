using System;
using System.Collections.Generic;
using System.Globalization;
using Match;
using MmorpgClient.Game.Battle;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Tournament
{
    /// <summary>
    /// 全服赛季战队锦标赛《群仙问道赛》V1 非 UI 网络与状态真源（纯 C#，不引用 UnityEngine，WebGL2/IL2CPP 安全）：
    /// - 覆盖 RPC 465–475 全部 11 条 MatchService 锦标赛协议；
    /// - 仅在服务端回包确认后更新本地快照，绝不在本地臆造名次、积分或奖励；
    /// - 全部异步回调受 (connectionIdentity, playerId, generation) 三重守卫，断线/切号/换 Gate 自动作废旧回调；
    /// - UI 层按 docs/design/season-team-tournament-v1-ui-handoff.md 订阅 Changed 即可。
    /// </summary>
    public sealed class TournamentClient : IDisposable
    {
        public static TournamentClient Instance { get; private set; }

        public static string NotInGameMessage => UiText.Get(UiTextIds.GAME_TOURNAMENT_0001);
        public static string LoadingOverviewMessage => UiText.Get(UiTextIds.GAME_TOURNAMENT_0002);
        public static string LoadingStandingsMessage => UiText.Get(UiTextIds.GAME_TOURNAMENT_0003);

        private readonly IBattleTransport _net;
        private readonly Func<object> _connectionIdentity;
        private readonly Func<float> _clock;
        private readonly RpcGuard _guard;
        private readonly bool _ownsGuard;

        private object _observedConnection;
        private ulong _observedPlayer;
        private int _generation;
        private bool _disposed;

        private bool _overviewLoading;
        private bool _standingsLoading;
        private bool _predictionBoardLoading;
        private bool _highlightsLoading;
        private bool _mutating;
        private bool _cheerLoading;
        private bool _cheerSending;
        private int _cheerEpoch;

        public ulong PlayerId => _net.PlayerId;
        public TournamentOverviewSnapshot Overview { get; private set; }
        public TournamentStandingsSnapshot Standings { get; private set; }
        public TournamentPredictionBoardSnapshot PredictionBoard { get; private set; }
        public TournamentHighlightsSnapshot Highlights { get; private set; }
        public TournamentSpectateCheerSnapshot SpectateCheer { get; private set; }
        public ulong LastLaunchedBattleId { get; private set; }

        public bool IsLoading => _overviewLoading || _standingsLoading || _predictionBoardLoading || _highlightsLoading;
        public bool IsMutating => _mutating;
        public bool IsBusy => IsLoading || IsMutating;
        public bool IsSpectateCheerSending => _cheerSending;
        public string Status { get; private set; } = string.Empty;
        public string LastError { get; private set; } = string.Empty;
        /// <summary>最近一次服务端业务错误对应的结构化 Tip ID（0 表示无服务端 Tip 错误），供 UI 精准决策恢复路径。</summary>
        public uint LastErrorTipId { get; private set; }
        /// <summary>观战喝彩条自己的失败提示。不并进 <see cref="LastError"/>：那是赛事窗口的，混用会互相显示对方的错误。</summary>
        public string SpectateCheerError { get; private set; } = string.Empty;

        public event Action Changed;
        public event Action<ulong> MatchBattleLaunched;
        public event Action SpectateCheerChanged;

        public TournamentClient(
            IBattleTransport net,
            Func<object> connectionIdentity = null,
            Func<float> clock = null,
            RpcGuard rpcGuard = null)
        {
            _net = net ?? throw new ArgumentNullException(nameof(net));
            _connectionIdentity = connectionIdentity ?? (() => _net);
            if (clock == null)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                _clock = () => (float)sw.Elapsed.TotalSeconds;
            }
            else
            {
                _clock = clock;
            }
            _ownsGuard = rpcGuard == null;
            _guard = rpcGuard ?? new RpcGuard(_clock);
            _observedConnection = _connectionIdentity();
            _observedPlayer = _net.PlayerId;
            _net.Disconnected += HandleDisconnected;
        }

        public static TournamentClient Attach(
            IBattleTransport net,
            Func<object> connectionIdentity = null,
            Func<float> clock = null,
            RpcGuard rpcGuard = null)
        {
            Instance?.Dispose();
            var client = new TournamentClient(net, connectionIdentity, clock, rpcGuard);
            Instance = client;
            return client;
        }

        public void ObserveConnection()
        {
            if (_disposed) return;
            object conn = _connectionIdentity();
            ulong player = _net.PlayerId;
            if (ReferenceEquals(conn, _observedConnection) && player == _observedPlayer) return;
            _observedConnection = conn;
            _observedPlayer = player;
            if (_ownsGuard) _guard.Reset();
            Reset();
        }

        public void Reset()
        {
            if (_disposed) return;
            ++_generation;
            Overview = null;
            Standings = null;
            PredictionBoard = null;
            Highlights = null;
            SpectateCheer = null;
            LastLaunchedBattleId = 0UL;
            _overviewLoading = false;
            _standingsLoading = false;
            _predictionBoardLoading = false;
            _highlightsLoading = false;
            _mutating = false;
            _cheerLoading = false;
            _cheerSending = false;
            SpectateCheerError = string.Empty;
            Status = string.Empty;
            LastError = string.Empty;
            LastErrorTipId = 0u;
            Changed?.Invoke();
            SpectateCheerChanged?.Invoke();
        }

        public void ClearSpectateCheer()
        {
            if (_disposed) return;
            if (SpectateCheer == null && !_cheerLoading && !_cheerSending && SpectateCheerError.Length == 0) return;
            ++_cheerEpoch; // 作废上一场的在途应答：迟到的会把上一场的人气写回来，还会提前放开这一场的在途标记
            SpectateCheer = null;
            SpectateCheerError = string.Empty;
            _cheerLoading = false;
            _cheerSending = false;
            SpectateCheerChanged?.Invoke();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ++_generation;
            _net.Disconnected -= HandleDisconnected;
            if (Instance == this) Instance = null;
        }

        /// <summary>RPC 465：拉取赛事总览（赛季进度、我的战队、待处理邀请、精选观战、我的助威、奖励账单与冠军殿堂）。</summary>
        public bool RequestOverview(bool includeHistory = true)
        {
            if (!BeginQuery(MatchServiceRpc.GetTournamentOverviewMessageId, ref _overviewLoading, LoadingOverviewMessage,
                    out int gen, out ulong player))
                return false;

            _net.Call(MatchServiceRpc.GetTournamentOverviewMessageId,
                new GetTournamentOverviewRequest { IncludeHistory = includeHistory },
                GetTournamentOverviewResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _overviewLoading = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    Overview = TournamentOverviewSnapshot.FromResponse(resp, _clock());
                    LastError = string.Empty;
                    Status = string.Empty;
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _overviewLoading = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0004), err);
                });
            return true;
        }

        /// <summary>RPC 466：创建本赛季固定战队（2–12 字符 + 可选 1..8 道家战旗，由服务端审校并同季去重）。</summary>
        public bool CreateSquad(string squadName, uint emblemId = 1u)
        {
            string trimmed = (squadName ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                FailLocal(UiText.Get(UiTextIds.GAME_TOURNAMENT_0005));
                return false;
            }
            uint effEmblem = emblemId == 0u ? 1u : emblemId;
            if (effEmblem > 8u)
            {
                FailLocal(UiText.Get(UiTextIds.GAME_TOURNAMENT_0006));
                return false;
            }
            if (!BeginMutation(MatchServiceRpc.CreateTournamentSquadMessageId, UiText.Get(UiTextIds.GAME_TOURNAMENT_0007), out int gen, out ulong player))
                return false;

            _net.Call(MatchServiceRpc.CreateTournamentSquadMessageId,
                new CreateTournamentSquadRequest { SquadName = trimmed, EmblemId = effEmblem },
                CreateTournamentSquadResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    if (Overview != null && resp?.Squad != null)
                        Overview = Overview.WithSquad(resp.Squad);
                    LastError = string.Empty;
                    Status = UiText.Get(UiTextIds.GAME_TOURNAMENT_0008);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0009), err);
                });
            return true;
        }

        /// <summary>RPC 467：队长邀请目标角色加入战队（支持全服跨区）。</summary>
        public bool InviteMember(ulong targetPlayerId)
        {
            if (targetPlayerId == 0UL || targetPlayerId == PlayerId)
            {
                FailLocal(UiText.Get(UiTextIds.GAME_TOURNAMENT_0010));
                return false;
            }
            if (!BeginMutation(MatchServiceRpc.InviteTournamentMemberMessageId, UiText.Get(UiTextIds.GAME_TOURNAMENT_0011), out int gen, out ulong player))
                return false;

            _net.Call(MatchServiceRpc.InviteTournamentMemberMessageId,
                new InviteTournamentMemberRequest { TargetPlayerId = targetPlayerId },
                InviteTournamentMemberResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    LastError = string.Empty;
                    Status = UiText.Get(UiTextIds.GAME_TOURNAMENT_0012);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0013), err);
                });
            return true;
        }

        /// <summary>RPC 468：受邀玩家同意或拒绝战队邀请。</summary>
        public bool RespondInvite(ulong squadId, bool accept)
        {
            if (squadId == 0UL)
            {
                FailLocal(UiText.Get(UiTextIds.GAME_TOURNAMENT_0014));
                return false;
            }
            if (!BeginMutation(MatchServiceRpc.RespondTournamentInviteMessageId,
                    accept ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0015) : UiText.Get(UiTextIds.GAME_TOURNAMENT_0016), out int gen, out ulong player))
                return false;

            _net.Call(MatchServiceRpc.RespondTournamentInviteMessageId,
                new RespondTournamentInviteRequest { SquadId = squadId, Accept = accept },
                RespondTournamentInviteResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    if (Overview != null)
                        Overview = Overview.WithSquad(accept ? resp?.Squad : Overview.MySquad, removeInviteSquadId: squadId);
                    LastError = string.Empty;
                    Status = accept ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0017) : UiText.Get(UiTextIds.GAME_TOURNAMENT_0018);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0019), err);
                });
            return true;
        }

        /// <summary>RPC 469：退队/解散（targetPlayerId=0 或等于自己）或队长移出队员。</summary>
        public bool LeaveOrKick(ulong targetPlayerId = 0UL)
        {
            bool isKick = targetPlayerId != 0UL && targetPlayerId != PlayerId;
            if (!BeginMutation(MatchServiceRpc.LeaveTournamentSquadMessageId,
                    isKick ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0020) : UiText.Get(UiTextIds.GAME_TOURNAMENT_0021), out int gen, out ulong player))
                return false;

            _net.Call(MatchServiceRpc.LeaveTournamentSquadMessageId,
                new LeaveTournamentSquadRequest { TargetPlayerId = targetPlayerId },
                LeaveTournamentSquadResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    if (Overview != null)
                    {
                        bool leftSelf = !isKick || (resp != null && resp.SquadDisbanded);
                        Overview = Overview.WithSquad(leftSelf ? null : resp?.Squad);
                    }
                    LastError = string.Empty;
                    Status = resp != null && resp.SquadDisbanded
                        ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0022)
                        : (isKick ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0023) : UiText.Get(UiTextIds.GAME_TOURNAMENT_0024));
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    FailTransport(isKick ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0025) : UiText.Get(UiTextIds.GAME_TOURNAMENT_0026), err);
                });
            return true;
        }

        /// <summary>RPC 470：队长调整首发与替补名单（传入恰好 battle_team_size 名首发 ID）。</summary>
        public bool UpdateLineup(IReadOnlyList<ulong> starterPlayerIds)
        {
            if (starterPlayerIds == null || starterPlayerIds.Count == 0)
            {
                FailLocal(UiText.Get(UiTextIds.GAME_TOURNAMENT_0027));
                return false;
            }
            if (!BeginMutation(MatchServiceRpc.UpdateTournamentLineupMessageId, UiText.Get(UiTextIds.GAME_TOURNAMENT_0028), out int gen, out ulong player))
                return false;

            var req = new UpdateTournamentLineupRequest();
            for (int i = 0; i < starterPlayerIds.Count; i++) req.StarterPlayerIds.Add(starterPlayerIds[i]);

            _net.Call(MatchServiceRpc.UpdateTournamentLineupMessageId,
                req,
                UpdateTournamentLineupResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    if (Overview != null && resp?.Squad != null)
                        Overview = Overview.WithSquad(resp.Squad);
                    LastError = string.Empty;
                    Status = UiText.Get(UiTextIds.GAME_TOURNAMENT_0029);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0030), err);
                });
            return true;
        }

        /// <summary>RPC 471：队长确认锁定本赛季报名（锁后本季不可更换名册成员）。</summary>
        public bool RegisterSquad()
        {
            if (!BeginMutation(MatchServiceRpc.RegisterTournamentSquadMessageId, UiText.Get(UiTextIds.GAME_TOURNAMENT_0031), out int gen, out ulong player))
                return false;

            _net.Call(MatchServiceRpc.RegisterTournamentSquadMessageId,
                new RegisterTournamentSquadRequest(),
                RegisterTournamentSquadResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    if (Overview != null && resp?.Squad != null)
                        Overview = Overview.WithSquad(resp.Squad);
                    LastError = string.Empty;
                    Status = UiText.Get(UiTextIds.GAME_TOURNAMENT_0032);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0033), err);
                });
            return true;
        }

        /// <summary>RPC 472：拉取全服积分榜与动态淘汰赛对阵树（seasonId=0 表示当前赛季）。</summary>
        public bool RequestStandings(uint seasonId = 0, uint page = 1, uint pageSize = 20)
        {
            if (!BeginQuery(MatchServiceRpc.ListTournamentStandingsMessageId, ref _standingsLoading, LoadingStandingsMessage,
                    out int gen, out ulong player))
                return false;

            uint effPage = page == 0 ? 1u : page;
            uint effSize = pageSize == 0 ? 20u : Math.Min(pageSize, 50u);
            _net.Call(MatchServiceRpc.ListTournamentStandingsMessageId,
                new ListTournamentStandingsRequest { SeasonId = seasonId, Page = effPage, PageSize = effSize },
                ListTournamentStandingsResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _standingsLoading = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    Standings = TournamentStandingsSnapshot.FromResponse(resp, effPage, effSize);
                    LastError = string.Empty;
                    Status = string.Empty;
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _standingsLoading = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0034), err);
                });
            return true;
        }

        /// <summary>RPC 473：发起海选匹配（matchId=0）或淘汰赛备战开打（传本场 matchId）。</summary>
        public bool StartMatch(ulong matchId = 0UL, IReadOnlyList<ulong> lineupPlayerIds = null)
        {
            if (!BeginMutation(MatchServiceRpc.StartTournamentMatchMessageId, UiText.Get(UiTextIds.GAME_TOURNAMENT_0035), out int gen, out ulong player))
                return false;

            var req = new StartTournamentMatchRequest { MatchId = matchId };
            if (lineupPlayerIds != null)
            {
                for (int i = 0; i < lineupPlayerIds.Count; i++) req.LineupPlayerIds.Add(lineupPlayerIds[i]);
            }

            _net.Call(MatchServiceRpc.StartTournamentMatchMessageId,
                req,
                StartTournamentMatchResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    if (Overview != null && resp?.Match != null)
                        Overview = Overview.WithActiveMatch(resp.Match);
                    if (Standings != null && resp?.Match != null)
                        Standings = Standings.WithUpdatedMatch(resp.Match); // 对阵树上的同一场也跟着变，否则从对阵树再点开还是「未就绪」
                    LastError = string.Empty;
                    if (resp != null && resp.BattleId != 0UL)
                    {
                        LastLaunchedBattleId = resp.BattleId;
                        Status = UiText.Get(UiTextIds.GAME_TOURNAMENT_0036);
                        Changed?.Invoke();
                        MatchBattleLaunched?.Invoke(resp.BattleId);
                        return;
                    }
                    Status = UiText.Get(UiTextIds.GAME_TOURNAMENT_0037);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0038), err);
                });
            return true;
        }

        /// <summary>RPC 474：免费助威（每人每季 1 票、零消耗）。</summary>
        public bool CheerSquad(ulong squadId)
        {
            if (squadId == 0UL)
            {
                FailLocal(UiText.Get(UiTextIds.GAME_TOURNAMENT_0039));
                return false;
            }
            if (!BeginMutation(MatchServiceRpc.CheerTournamentSquadMessageId, UiText.Get(UiTextIds.GAME_TOURNAMENT_0040), out int gen, out ulong player))
                return false;

            _net.Call(MatchServiceRpc.CheerTournamentSquadMessageId,
                new CheerTournamentSquadRequest { SquadId = squadId },
                CheerTournamentSquadResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    string targetName = FindSquadName(squadId);
                    if (Overview != null) Overview = Overview.WithCheered(squadId, targetName);
                    if (Standings != null && resp != null) Standings = Standings.WithCheerCount(squadId, resp.SquadCheerCount);
                    LastError = string.Empty;
                    Status = UiText.Get(UiTextIds.GAME_TOURNAMENT_0041);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0042), err);
                });
            return true;
        }

        /// <summary>RPC 475：领取/核对赛季绑定奖励与荣耀称号（自动幂等投递邮箱）。</summary>
        public bool ClaimReward(uint seasonId = 0u)
        {
            if (!BeginMutation(MatchServiceRpc.ClaimTournamentRewardMessageId, UiText.Get(UiTextIds.GAME_TOURNAMENT_0043), out int gen, out ulong player))
                return false;

            _net.Call(MatchServiceRpc.ClaimTournamentRewardMessageId,
                new ClaimTournamentRewardRequest { SeasonId = seasonId },
                ClaimTournamentRewardResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    // 一条失败不挡其余:响应可能同时带错误与已领到的部分,先记已领到的,再报错误,免得界面把领到的仍显示成可领。
                    if (Overview != null && resp != null && resp.ClaimedRewards.Count > 0)
                        Overview = Overview.WithClaimedRewards(resp.ClaimedRewards);
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    LastError = string.Empty;
                    Status = UiText.Get(UiTextIds.GAME_TOURNAMENT_0044);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0045), err);
                });
            return true;
        }

        /// <summary>V2 RPC 507：观战底部预设喝彩（严格白名单 phraseId 1..6、阵营 0/1，5 秒冷却，绝不本地臆造人气）。</summary>
        public bool SendSpectateCheer(ulong battleId, uint phraseId, uint side)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (!_net.IsReady || PlayerId == 0UL)
            {
                FailCheer(NotInGameMessage);
                return false;
            }
            if (battleId == 0UL || phraseId < 1u || phraseId > 6u || side > 1u)
            {
                FailCheer(UiText.Get(UiTextIds.GAME_TOURNAMENT_0046));
                return false;
            }
            if (_cheerSending) return false;
            string refusal = BudgetRefusal(MatchServiceRpc.SendTournamentSpectateCheerMessageId);
            if (refusal != null)
            {
                FailCheer(refusal);
                return false;
            }

            int gen = _generation;
            int cheerEpoch = _cheerEpoch;
            ulong player = PlayerId;
            _cheerSending = true;
            SpectateCheerError = string.Empty;
            SpectateCheerChanged?.Invoke();

            _net.Call(MatchServiceRpc.SendTournamentSpectateCheerMessageId,
                new SendTournamentSpectateCheerRequest { BattleId = battleId, PhraseId = phraseId, Side = side },
                SendTournamentSpectateCheerResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player) || cheerEpoch != _cheerEpoch) return;
                    _cheerSending = false;
                    if (resp != null && resp.BattleId != 0UL)
                    {
                        SpectateCheer = TournamentSpectateCheerSnapshot.Merge(
                            SpectateCheer, resp.BattleId, resp.CountA, resp.CountB,
                            resp.CooldownUntilMs, resp.RecentCheers, resp.ServerTimeMs, _clock());
                    }
                    SpectateCheerError = DescribeTip(resp?.ErrorMessage);
                    SpectateCheerChanged?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player) || cheerEpoch != _cheerEpoch) return;
                    _cheerSending = false;
                    FailCheer(DescribeTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0047), err));
                });
            return true;
        }

        /// <summary>V2 RPC 508：增量拉取观战双方人气与近期预设喝彩（按 seq 增量拉取）。</summary>
        public bool RequestSpectateCheer(ulong battleId, ulong afterSeq = 0UL)
        {
            if (_disposed || battleId == 0UL) return false;
            ObserveConnection();
            if (!_net.IsReady || PlayerId == 0UL) return false;
            if (_cheerLoading) return false;
            if (BudgetRefusal(MatchServiceRpc.GetTournamentSpectateCheerMessageId) != null) return false; // 后台轮询被挡住就等下一拍，不打扰玩家

            int gen = _generation;
            int cheerEpoch = _cheerEpoch;
            ulong player = PlayerId;
            _cheerLoading = true;
            ulong effAfter = afterSeq;
            if (effAfter == 0UL && SpectateCheer != null && SpectateCheer.BattleId == battleId)
                effAfter = SpectateCheer.LatestSeq;

            _net.Call(MatchServiceRpc.GetTournamentSpectateCheerMessageId,
                new GetTournamentSpectateCheerRequest { BattleId = battleId, AfterSeq = effAfter },
                GetTournamentSpectateCheerResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player) || cheerEpoch != _cheerEpoch) return;
                    _cheerLoading = false;
                    if (HasTip(resp?.ErrorMessage)) return;
                    if (resp != null)
                    {
                        ulong bid = resp.BattleId != 0UL ? resp.BattleId : battleId;
                        SpectateCheer = TournamentSpectateCheerSnapshot.Merge(
                            SpectateCheer, bid, resp.CountA, resp.CountB,
                            resp.CooldownUntilMs, resp.RecentCheers, resp.ServerTimeMs, _clock());
                        SpectateCheerChanged?.Invoke();
                    }
                },
                _ =>
                {
                    if (!IsCurrent(gen, player) || cheerEpoch != _cheerEpoch) return;
                    _cheerLoading = false;
                });
            return true;
        }

        /// <summary>V3 模块 G：队长更换战队官方预设道家战旗（严格白名单 1..8，零免费上传）。</summary>
        public bool UpdateSquadEmblem(uint emblemId)
        {
            if (emblemId < 1u || emblemId > 8u)
            {
                FailLocal(UiText.Get(UiTextIds.GAME_TOURNAMENT_0006));
                return false;
            }
            if (!BeginMutation(MatchServiceRpc.UpdateTournamentSquadEmblemMessageId, UiText.Get(UiTextIds.GAME_TOURNAMENT_0048), out int gen, out ulong player))
                return false;

            _net.Call(MatchServiceRpc.UpdateTournamentSquadEmblemMessageId,
                new UpdateTournamentSquadEmblemRequest { EmblemId = emblemId },
                UpdateTournamentSquadEmblemResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    if (Overview != null && resp?.Squad != null)
                        Overview = Overview.WithSquad(resp.Squad);
                    LastError = string.Empty;
                    Status = UiText.Get(UiTextIds.GAME_TOURNAMENT_0049);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0050), err);
                });
            return true;
        }

        /// <summary>V3 模块 D：发起赛前零积分热身约战（随机池 targetSquadId=0 或定向约战，可选 0..5 演练灵脉，绝不计入海选积分与场次）。</summary>
        public bool StartWarmup(
            ulong targetSquadId = 0UL,
            TournamentLeylineElement leylineElement = TournamentLeylineElement.TournamentLeylineUnspecified,
            IReadOnlyList<ulong> lineupPlayerIds = null)
        {
            if (!BeginMutation(MatchServiceRpc.StartTournamentWarmupMessageId, UiText.Get(UiTextIds.GAME_TOURNAMENT_0051), out int gen, out ulong player))
                return false;

            var req = new StartTournamentWarmupRequest
            {
                TargetSquadId = targetSquadId,
                LeylineElement = leylineElement,
            };
            if (lineupPlayerIds != null)
            {
                for (int i = 0; i < lineupPlayerIds.Count; i++) req.LineupPlayerIds.Add(lineupPlayerIds[i]);
            }

            _net.Call(MatchServiceRpc.StartTournamentWarmupMessageId,
                req,
                StartTournamentWarmupResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    LastError = string.Empty;
                    if (resp != null && resp.BattleId != 0UL)
                    {
                        LastLaunchedBattleId = resp.BattleId;
                        Status = UiText.Get(UiTextIds.GAME_TOURNAMENT_0052);
                        Changed?.Invoke();
                        MatchBattleLaunched?.Invoke(resp.BattleId);
                        return;
                    }
                    Status = targetSquadId != 0UL
                        ? UiText.Format(UiTextIds.GAME_TOURNAMENT_0053,targetSquadId)
                        : UiText.Get(UiTextIds.GAME_TOURNAMENT_0054);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0055), err);
                });
            return true;
        }

        /// <summary>V3 模块 E：淘汰赛零消耗免费竞猜胜者（开赛前可自由修改，绝不扣任何货币或道具）。</summary>
        public bool PredictMatch(ulong matchId, ulong predictedSquadId)
        {
            if (matchId == 0UL || predictedSquadId == 0UL)
            {
                FailLocal(UiText.Get(UiTextIds.GAME_TOURNAMENT_0056));
                return false;
            }
            if (!BeginMutation(MatchServiceRpc.PredictTournamentMatchMessageId, UiText.Get(UiTextIds.GAME_TOURNAMENT_0057), out int gen, out ulong player))
                return false;

            _net.Call(MatchServiceRpc.PredictTournamentMatchMessageId,
                new PredictTournamentMatchRequest { MatchId = matchId, PredictedSquadId = predictedSquadId },
                PredictTournamentMatchResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    if (Standings != null && resp != null)
                    {
                        ulong mid = resp.MatchId != 0UL ? resp.MatchId : matchId;
                        ulong pid = resp.PredictedSquadId != 0UL ? resp.PredictedSquadId : predictedSquadId;
                        Standings = Standings.WithMatchPrediction(mid, pid, resp.PredictCountA, resp.PredictCountB);
                    }
                    LastError = string.Empty;
                    Status = UiText.Get(UiTextIds.GAME_TOURNAMENT_0058);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0059), err);
                });
            return true;
        }

        /// <summary>V3 模块 E：拉取《神机问道榜》全服免费预测榜单与个人预测记录。</summary>
        public bool RequestPredictionBoard(uint seasonId = 0u)
        {
            if (!BeginQuery(MatchServiceRpc.GetTournamentPredictionBoardMessageId, ref _predictionBoardLoading,
                    UiText.Get(UiTextIds.GAME_TOURNAMENT_0060), out int gen, out ulong player))
                return false;

            _net.Call(MatchServiceRpc.GetTournamentPredictionBoardMessageId,
                new GetTournamentPredictionBoardRequest { SeasonId = seasonId },
                GetTournamentPredictionBoardResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _predictionBoardLoading = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    PredictionBoard = TournamentPredictionBoardSnapshot.FromResponse(resp);
                    LastError = string.Empty;
                    Status = string.Empty;
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _predictionBoardLoading = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0061), err);
                });
            return true;
        }

        /// <summary>V4 模块 H：BO3 淘汰赛首局开战前，双方队长各禁 1 条五行灵脉并立即同步服务端重算后的 3 局序列。</summary>
        public bool BanLeyline(ulong matchId, TournamentLeylineElement leyline)
        {
            if (matchId == 0UL || leyline == TournamentLeylineElement.TournamentLeylineUnspecified)
            {
                FailLocal(UiText.Get(UiTextIds.GAME_TOURNAMENT_0062));
                return false;
            }
            if (!BeginMutation(MatchServiceRpc.BanTournamentLeylineMessageId, UiText.Get(UiTextIds.GAME_TOURNAMENT_0063), out int gen, out ulong player))
                return false;

            _net.Call(MatchServiceRpc.BanTournamentLeylineMessageId,
                new BanTournamentLeylineRequest { MatchId = matchId, LeylineElement = leyline },
                BanTournamentLeylineResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    if (resp?.Match != null)
                    {
                        if (Overview?.MyActiveMatch != null && Overview.MyActiveMatch.MatchId == resp.Match.MatchId)
                            Overview = Overview.WithActiveMatch(resp.Match);
                        if (Standings != null)
                            Standings = Standings.WithUpdatedMatch(resp.Match);
                    }
                    LastError = string.Empty;
                    Status = UiText.Format(UiTextIds.GAME_TOURNAMENT_0064,TournamentFormatting.GetLeylineInfo(leyline).FullName);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _mutating = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0065), err);
                });
            return true;
        }

        /// <summary>V4 模块 I：拉取指定赛季《本季名局录》Top 10 精选公开淘汰赛。</summary>
        public bool RequestHighlights(uint seasonId = 0u)
        {
            if (!BeginQuery(MatchServiceRpc.GetTournamentHighlightsMessageId, ref _highlightsLoading,
                    UiText.Get(UiTextIds.GAME_TOURNAMENT_0066), out int gen, out ulong player))
                return false;

            _net.Call(MatchServiceRpc.GetTournamentHighlightsMessageId,
                new GetTournamentHighlightsRequest { SeasonId = seasonId },
                GetTournamentHighlightsResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _highlightsLoading = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        FailServer(resp.ErrorMessage);
                        return;
                    }
                    Highlights = TournamentHighlightsSnapshot.FromResponse(resp);
                    LastError = string.Empty;
                    Status = string.Empty;
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _highlightsLoading = false;
                    FailTransport(UiText.Get(UiTextIds.GAME_TOURNAMENT_0067), err);
                });
            return true;
        }

        /// <param name="minLevel">本季参赛等级(总览里读到的),只用在等级不足的提示里;0 = 还不知道。</param>
        public static string DescribeTip(TipInfoMessage tip, uint minLevel = 0u)
        {
            if (tip == null || tip.Id == 0) return string.Empty;
            switch (tip.Id)
            {
                case (uint)match_error.KMatchTournamentLevelTooLow:
                    return minLevel > 0u
                        ? UiText.Format(UiTextIds.GAME_TOURNAMENT_0258, minLevel)
                        : UiText.Get(UiTextIds.GAME_TOURNAMENT_0259);
                case (uint)match_error.KMatchTournamentNotOpen:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0068);
                case (uint)match_error.KMatchTournamentStageClosed:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0069);
                case (uint)match_error.KMatchTournamentSquadNameInvalid:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0070);
                case (uint)match_error.KMatchTournamentAlreadyInSquad:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0071);
                case (uint)match_error.KMatchTournamentSquadNotFound:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0072);
                case (uint)match_error.KMatchTournamentNotCaptain:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0073);
                case (uint)match_error.KMatchTournamentSquadFull:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0074);
                case (uint)match_error.KMatchTournamentSquadLocked:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0075);
                case (uint)match_error.KMatchTournamentInviteNotFound:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0076);
                case (uint)match_error.KMatchTournamentMemberNotEnough:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0077);
                case (uint)match_error.KMatchTournamentLineupInvalid:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0078);
                case (uint)match_error.KMatchTournamentQualifierLimit:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0079);
                case (uint)match_error.KMatchTournamentMatchNotReady:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0080);
                case (uint)match_error.KMatchTournamentAlreadyCheered:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0081);
                case (uint)match_error.KMatchTournamentRewardUnavailable:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0082);
                case (uint)match_error.KMatchTournamentSpectateCheerCooldown:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0083);
                case (uint)match_error.KMatchTournamentSpectateCheerInvalid:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0084);
                case (uint)match_error.KMatchTournamentEmblemInvalid:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0006);
                case (uint)match_error.KMatchTournamentPredictionClosed:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0085);
                case (uint)match_error.KMatchTournamentPredictionTargetInvalid:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0086);
                case (uint)match_error.KMatchTournamentWarmupUnavailable:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0087);
                // 下面四条是服务端借用组队、邮件的提示码（tournamentErrorTip、领奖投递），各自的文字已有，直接用
                case (uint)team_error.KTeamMemberNotReady:
                    return UiText.Get(UiTextIds.GAME_TEAM_0069);
                case (uint)team_error.KTeamPlayerNotFound:
                    return UiText.Get(UiTextIds.GAME_TEAM_0157); // 组队界面这个码写的是「对方不在线」，战队邀请不要求在线
                case (uint)team_error.KTeamInviteLimit:
                    return UiText.Get(UiTextIds.GAME_TEAM_0066);
                case (uint)mail_error.KMailRecipientBoxFull:
                    return UiText.Get(UiTextIds.GAME_MAIL_0012);
                case (uint)common_error.KRateLimitExceeded:
                    return UiText.Get(UiTextIds.GAME_JIANGHU_0079);
                case (uint)common_error.KServiceUnavailable:
                case (uint)match_error.KMatchInternal:
                    return UiText.Get(UiTextIds.GAME_TOURNAMENT_0088);
                case (uint)common_error.KInvalidParameter:
                    return UiText.Get(UiTextIds.GAME_RANKED_0015);
                default:
                    return UiText.Format(UiTextIds.GAME_TOURNAMENT_0089,tip.Id);
            }
        }

        private bool BeginQuery(uint messageId, ref bool flag, string statusMessage, out int gen, out ulong player)
        {
            gen = 0;
            player = 0UL;
            if (_disposed) return false;
            ObserveConnection();
            if (!_net.IsReady || PlayerId == 0UL)
            {
                FailLocal(NotInGameMessage);
                return false;
            }
            if (flag) return false;
            if (!TryConsumeBudget(messageId)) return false;

            gen = _generation;
            player = PlayerId;
            flag = true;
            Status = statusMessage;
            LastError = string.Empty;
            LastErrorTipId = 0u;
            Changed?.Invoke();
            return true;
        }

        private bool BeginMutation(uint messageId, string statusMessage, out int gen, out ulong player)
        {
            gen = 0;
            player = 0UL;
            if (_disposed) return false;
            ObserveConnection();
            if (!_net.IsReady || PlayerId == 0UL)
            {
                FailLocal(NotInGameMessage);
                return false;
            }
            if (_mutating) return false;
            if (!TryConsumeBudget(messageId)) return false;

            gen = _generation;
            player = PlayerId;
            _mutating = true;
            Status = statusMessage;
            LastError = string.Empty;
            LastErrorTipId = 0u;
            Changed?.Invoke();
            return true;
        }

        private bool TryConsumeBudget(uint messageId)
        {
            string refusal = BudgetRefusal(messageId);
            if (refusal == null) return true;
            FailLocal(refusal);
            return false;
        }

        /// <summary>熔断或限流挡住这次调用时返回给玩家看的原因，放行返回 null。</summary>
        private string BudgetRefusal(uint messageId)
        {
            if (_guard.IsCircuitOpen(messageId)) return UiText.Get(UiTextIds.GAME_TOURNAMENT_0088);
            if (_guard.IsRateLimited(messageId)) return UiText.Get(UiTextIds.GAME_JIANGHU_0079);
            if (_ownsGuard && !_guard.TryBeginCall(messageId, out _)) return UiText.Get(UiTextIds.GAME_JIANGHU_0079);
            return null;
        }

        private string FindSquadName(ulong squadId)
        {
            if (Standings != null)
            {
                for (int i = 0; i < Standings.Standings.Count; i++)
                {
                    if (Standings.Standings[i].SquadId == squadId) return Standings.Standings[i].Name;
                }
                if (Standings.MySquad != null && Standings.MySquad.SquadId == squadId) return Standings.MySquad.Name;
            }
            if (Overview?.MySquad != null && Overview.MySquad.SquadId == squadId) return Overview.MySquad.Name;
            return string.Empty;
        }

        private void HandleDisconnected()
        {
            _observedConnection = _connectionIdentity();
            _observedPlayer = _net.PlayerId;
            if (_ownsGuard) _guard.Reset();
            Reset();
        }

        private void FailLocal(string message)
        {
            LastErrorTipId = 0u;
            LastError = message ?? string.Empty;
            Status = LastError;
            Changed?.Invoke();
        }

        private void FailCheer(string message)
        {
            SpectateCheerError = message ?? string.Empty;
            SpectateCheerChanged?.Invoke();
        }

        private void FailServer(TipInfoMessage tip)
        {
            LastErrorTipId = tip?.Id ?? 0u;
            LastError = DescribeTip(tip, Overview?.Season?.MinLevel ?? 0u);
            Status = LastError;
            Changed?.Invoke();
        }

        private void FailTransport(string prefix, string err)
        {
            LastErrorTipId = TryExtractServerTipId(err);
            LastError = DescribeTransport(prefix, err);
            Status = LastError;
            Changed?.Invoke();
        }

        private static uint TryExtractServerTipId(string err)
        {
            const string serverTip = "server tip=";
            if (!string.IsNullOrEmpty(err)
                && err.StartsWith(serverTip, StringComparison.Ordinal)
                && uint.TryParse(err.Substring(serverTip.Length), NumberStyles.None, CultureInfo.InvariantCulture, out uint tipId))
                return tipId;
            return 0u;
        }

        private bool IsCurrent(int generation, ulong player) =>
            !_disposed && generation == _generation && _net.IsReady && PlayerId == player
            && ReferenceEquals(_observedConnection, _connectionIdentity());

        private static bool HasTip(TipInfoMessage tip) => tip != null && tip.Id != 0;

        private static string DescribeTransport(string prefix, string err)
        {
            if (string.IsNullOrEmpty(err)) return prefix;
            if (err == RpcGuard.CircuitOpenError) return UiText.Get(UiTextIds.GAME_TOURNAMENT_0088);
            const string serverTip = "server tip=";
            if (err.StartsWith(serverTip, StringComparison.Ordinal)
                && uint.TryParse(err.Substring(serverTip.Length), NumberStyles.None, CultureInfo.InvariantCulture, out uint tipId))
            {
                return DescribeTip(new TipInfoMessage { Id = tipId });
            }
            return UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, prefix, err);
        }
    }
}
