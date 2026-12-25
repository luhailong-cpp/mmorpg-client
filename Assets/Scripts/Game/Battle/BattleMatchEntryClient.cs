using System;
using System.Collections.Generic;
using System.Diagnostics;
using MmorpgClient.Game.Team;
using MmorpgClient.Game.TrialJournal;
using MmorpgClient.Net;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Battle
{
    /// <summary>根据权威队伍视图选择单人或整队匹配入口。</summary>
    public sealed class BattleMatchEntryClient
    {
        private readonly TeamClient _team;
        private readonly BattleClient _battle;
        private readonly uint _pveConfigId;
        private readonly uint _pvpConfigId;
        private readonly Func<float> _clock;
        // 与 GameClient.RpcGuard 共享同一套按消息号限流与按服务域熔断；单测无宿主时自建。
        private readonly RpcGuard _guard;
        private readonly bool _ownsGuard;

        public BattleMatchEntryClient(TeamClient team, BattleClient battle, uint pveConfigId, uint pvpConfigId,
                                      Func<float> clock = null, RpcGuard rpcGuard = null)
        {
            _team = team;
            _battle = battle;
            _pveConfigId = pveConfigId;
            _pvpConfigId = pvpConfigId;
            if (clock == null)
            {
                var stopwatch = Stopwatch.StartNew();
                _clock = () => (float)stopwatch.Elapsed.TotalSeconds;
            }
            else
            {
                _clock = clock;
            }
            _ownsGuard = rpcGuard == null;
            _guard = rpcGuard ?? new RpcGuard(_clock);
        }

        public uint CurrentSize => _team.HasTeam ? (uint)Math.Max(1, _team.Snapshot.Members.Count) : 1;
        public bool IsMember => _team.HasTeam && !_team.IsLeader;
        public bool Pending => _team.MatchNetworkPreparing || _team.PendingAction == TeamAction.StartMatch;
        public bool CanStartNow => StartBlockedReason.Length == 0;
        public bool CanCancelNow => _battle.Phase != BattlePhase.Queued || _guard.CanSend(MessageIds.CancelQueue);
        public string StartBlockedReason
        {
            get
            {
                if (!_team.HasFreshView || !_team.ServiceAvailable) return UiText.Get(UiTextIds.GAME_BATTLE_0056);
                if (IsMember) return UiText.Get(UiTextIds.GAME_BATTLE_0057);
                if (Pending) return UiText.Get(UiTextIds.GAME_BATTLE_0058);
                if (_team.MatchStarting || _team.MatchQueued || _battle.Phase != BattlePhase.None)
                    return UiText.Get(UiTextIds.GAME_BATTLE_0059);
                if (_team.HasTeam && _team.Busy) return UiText.Get(UiTextIds.GAME_BATTLE_0060);
                if (_team.HasTeam && _team.StartMatchCoolingDown) return UiText.Get(UiTextIds.GAME_BATTLE_0061);
                if (!_team.HasTeam && _guard.IsCircuitOpen(MessageIds.JoinQueue)) return UiText.Get(UiTextIds.GAME_BATTLE_0062);
                if (!_team.HasTeam && _guard.IsRateLimited(MessageIds.JoinQueue)) return UiText.Get(UiTextIds.GAME_BATTLE_0061);
                return string.Empty;
            }
        }
        public string Status { get; private set; } = string.Empty;
        public event Action<string> Notice;

        public void StartPve()
        {
            if (!CanStart()) return;

            if (_team.HasTeam)
            {
                _team.StartMatch(_pveConfigId);
                ShowStatus(_team.Status);
                return;
            }

            if (!ConsumeLocalQuota(MessageIds.JoinQueue)) return;
            _battle.JoinQueue(Match.MatchMode.PveSolo, _pveConfigId);
            ShowSoloStatus(UiText.Get(UiTextIds.GAME_BATTLE_0063));
        }

        /// <summary>
        /// 每方 targetSize 人的 PVP 现在能不能发起:不小于队伍人数、不超过 5 人,4 人队不能打 5v5
        /// (TeamClient.PvpPartySizeForbidden)。界面用它置灰人数档,服务端仍会复核。
        /// </summary>
        public bool PvpSizeAllowed(uint targetSize) =>
            (targetSize == 1u || targetSize == 3u)
            && targetSize >= CurrentSize
            && !TeamClient.PvpPartySizeForbidden(targetSize, CurrentSize);

        public void StartPvp(uint targetSize)
        {
            if (!CanStart()) return;
            if (targetSize < CurrentSize || targetSize > 5)
            {
                ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0064));
                return;
            }
            if (TeamClient.PvpPartySizeForbidden(targetSize, CurrentSize))
            {
                ShowStatus(TeamClient.PvpFourStackMessage);
                return;
            }

            if (_team.HasTeam)
            {
                _team.StartMatch(_pvpConfigId, targetSize, Match.MatchMode.PvpTeam);
                ShowStatus(_team.Status);
                return;
            }

            if (!ConsumeLocalQuota(MessageIds.JoinQueue)) return;
            _battle.JoinQueue(Match.MatchMode.PvpTeam, _pvpConfigId, targetSize);
            ShowSoloStatus(UiText.Get(UiTextIds.GAME_BATTLE_0065));
        }

        public bool TeamRankedPresetsReady => !_team.HasTeam || _team.Snapshot.RankedPresetsAllConfirmed;

        /// <summary>
        /// 正式人宠会武报名入口（1V1–5V5 共用 PVP_TEAM，使用本人真实养成，开放人数档以服务端下发为准）。
        /// </summary>
        public bool StartRankedPvp(uint targetSize, uint characterPresetId, uint petPresetId, uint rankedRuleVersion,
            uint battleConfigId = 0, IReadOnlyCollection<uint> openTeamSizes = null, bool requireTeamPresetsConfirmed = false)
        {
            if (!CanStart()) return false;
            if (targetSize < CurrentSize || targetSize > 5)
            {
                ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0064));
                return false;
            }
            if (openTeamSizes != null && openTeamSizes.Count > 0 && !ContainsSize(openTeamSizes, targetSize))
            {
                ShowStatus(targetSize == 2u || targetSize == 4u
                    ? UiText.Format(UiTextIds.GAME_BATTLE_0066,targetSize,targetSize)
                    : UiText.Format(UiTextIds.GAME_BATTLE_0067,targetSize,targetSize));
                return false;
            }
            if (TeamClient.PvpPartySizeForbidden(targetSize, CurrentSize))
            {
                ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0068));
                return false;
            }
            uint configId = battleConfigId != 0 ? battleConfigId : _pvpConfigId;
            if (_team.HasTeam)
            {
                if (requireTeamPresetsConfirmed && rankedRuleVersion != 0 && !_team.Snapshot.RankedPresetsAllConfirmed)
                {
                    ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0069));
                    return false;
                }
                bool sent = _team.StartMatch(configId, targetSize, Match.MatchMode.PvpTeam, rankedRuleVersion);
                ShowStatus(_team.Status);
                return sent;
            }
            if (!ConsumeLocalQuota(MessageIds.JoinQueue)) return false;
            _battle.JoinQueue(Match.MatchMode.PvpTeam, configId, targetSize, characterPresetId, petPresetId, rankedRuleVersion);
            ShowSoloStatus(UiText.Get(UiTextIds.GAME_BATTLE_0070));
            return _battle.Phase != BattlePhase.None;
        }

        /// <summary>发起指定首领试炼或护卫救援（Dungeon 101–115，支持单人 PveSolo 或队长整队 PveTeam；常驻首领试炼可附带 trialVowMask 与 trialRestraintTier）。</summary>
        public bool StartBossTrial(uint dungeonConfigId, uint characterPresetId = 0, uint petPresetId = 0, uint trialVowMask = 0, uint trialRestraintTier = 0)
        {
            if (!CanStart()) return false;
            if (dungeonConfigId == 0)
            {
                ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0071));
                return false;
            }
            if (!TrialJournalModels.IsValidVowMask(trialVowMask) || !TrialJournalModels.IsValidRestraintTier(trialRestraintTier))
            {
                ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0072));
                return false;
            }
            if (_team.HasTeam)
            {
                bool sent = _team.StartMatch(dungeonConfigId, 0u, Match.MatchMode.PveTeam, 0u, trialVowMask, trialRestraintTier);
                ShowStatus(_team.Status);
                return sent;
            }
            if (!ConsumeLocalQuota(MessageIds.JoinQueue)) return false;
            _battle.JoinQueue(Match.MatchMode.PveSolo, dungeonConfigId, 0u, characterPresetId, petPresetId, 0u,
                isWuxingTower: false, trialVowMask: trialVowMask, trialRestraintTier: trialRestraintTier);
            ShowSoloStatus(dungeonConfigId == 109u ? UiText.Get(UiTextIds.GAME_BATTLE_0073)
                : trialVowMask != 0u ? UiText.Format(UiTextIds.GAME_BATTLE_0074,TrialJournalModels.FormatVowSummary(trialVowMask))
                : trialRestraintTier != 0u ? TrialJournalModels.RestraintTierLabel(trialRestraintTier)
                : UiText.Get(UiTextIds.GAME_BATTLE_0075));
            return _battle.Phase != BattlePhase.None;
        }

        /// <summary>发起当季物法易势 5V5 娱乐团战匹配（Dungeon 110，仅 5V5，使用免费 3×3 人宠，不计正式评分）。</summary>
        public bool StartPolarity5v5(uint dungeonConfigId = 110u, uint characterPresetId = 0, uint petPresetId = 0)
        {
            if (!CanStart()) return false;
            if (dungeonConfigId == 0)
            {
                ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0076));
                return false;
            }
            if (_team.HasTeam)
            {
                ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0077));
                return false;
            }
            if (!ConsumeLocalQuota(MessageIds.JoinQueue)) return false;
            _battle.JoinQueue(Match.MatchMode.Polarity5V5, dungeonConfigId, 5u, characterPresetId, petPresetId, 0u);
            ShowSoloStatus(UiText.Get(UiTextIds.GAME_BATTLE_0078));
            return _battle.Phase != BattlePhase.None;
        }

        /// <summary>发起「万法同源 · 技能克隆」纯公平娱乐匹配（Dungeon 116 镜像百法 / 117 暗弈共池 / 118 万法归一，支持 1V1/3V3，支持单排或整队）。</summary>
        public bool StartSkillClone(uint dungeonConfigId = 116u, uint sideSize = 1u)
        {
            if (!CanStart()) return false;
            if (dungeonConfigId == 0)
            {
                ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0236));
                return false;
            }
            if (sideSize < CurrentSize || sideSize > 5)
            {
                ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0064));
                return false;
            }
            if (TeamClient.PvpPartySizeForbidden(sideSize, CurrentSize))
            {
                ShowStatus(TeamClient.PvpFourStackMessage);
                return false;
            }
            if (_team.HasTeam)
            {
                bool sent = _team.StartMatch(dungeonConfigId, sideSize, Match.MatchMode.SkillClone);
                ShowStatus(_team.Status);
                return sent;
            }
            if (!ConsumeLocalQuota(MessageIds.JoinQueue)) return false;
            _battle.JoinQueue(Match.MatchMode.SkillClone, dungeonConfigId, sideSize, 0u, 0u, 0u);
            ShowSoloStatus(UiText.Format(UiTextIds.GAME_BATTLE_0237, sideSize));
            return _battle.Phase != BattlePhase.None;
        }

        /// <summary>发起野外地图灵宠栖息地单人寻宠遇敌（Dungeon 202/203/205，仅限单人 PVE_SOLO；服务端复核当前所在野外地图）。</summary>
        public bool StartWildPetHabitat(uint dungeonConfigId)
        {
            if (dungeonConfigId == 0)
            {
                ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0079));
                return false;
            }
            // 在 CanStart 之前先拦截组队态，避免队员收到“请由队长发起全队战斗”的误导提示。
            if (_team.HasFreshView && _team.HasTeam)
            {
                ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0080));
                return false;
            }
            if (!CanStart()) return false;
            if (!ConsumeLocalQuota(MessageIds.JoinQueue)) return false;
            _battle.JoinQueue(Match.MatchMode.PveSolo, dungeonConfigId);
            ShowSoloStatus(UiText.Get(UiTextIds.GAME_BATTLE_0081));
            return _battle.Phase != BattlePhase.None;
        }

        /// <summary>发起归元城原创 NPC 玩法对局（Dungeon 301–302 演武木桩、311–313 回合残局、321–323 人物奇谈；限单人 PVE_SOLO）。</summary>
        public bool StartNpcEncounter(uint dungeonConfigId, uint characterPresetId = 0, uint petPresetId = 0)
        {
            if (dungeonConfigId == 0)
            {
                ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0082));
                return false;
            }
            // 在 CanStart 之前先拦截组队态，避免队员收到“请由队长发起全队战斗”的误导提示。
            if (_team.HasFreshView && _team.HasTeam)
            {
                ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0083));
                return false;
            }
            if (!CanStart()) return false;
            if (!ConsumeLocalQuota(MessageIds.JoinQueue)) return false;
            _battle.JoinQueue(Match.MatchMode.PveSolo, dungeonConfigId, 0u, characterPresetId, petPresetId, 0u);
            string label = dungeonConfigId >= 301u && dungeonConfigId <= 309u ? UiText.Get(UiTextIds.GAME_BATTLE_0084)
                : dungeonConfigId >= 311u && dungeonConfigId <= 319u ? UiText.Get(UiTextIds.GAME_BATTLE_0085)
                : UiText.Get(UiTextIds.GAME_BATTLE_0086);
            ShowSoloStatus(label);
            return _battle.Phase != BattlePhase.None;
        }

        private static bool ContainsSize(IReadOnlyCollection<uint> sizes, uint targetSize)
        {
            foreach (uint size in sizes)
            {
                if (size == targetSize) return true;
            }
            return false;
        }

        /// <summary>按五行试炼志解析出的跳转目标发起匹配（论剑排位需切到排位页选档位，不在此处盲排）。</summary>
        public bool StartFromTrialJump(TrialJumpTarget target, uint trialVowMask = 0, uint trialRestraintTier = 0)
        {
            if (!target.IsValid)
            {
                ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0087));
                return false;
            }
            switch (target.Kind)
            {
                case TrialJumpKind.BossTrial:
                    return StartBossTrial(target.DungeonConfigId, 0u, 0u, trialVowMask, trialRestraintTier);
                case TrialJumpKind.Polarity5v5:
                    return StartPolarity5v5(target.DungeonConfigId);
                case TrialJumpKind.RankedPvp:
                    ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0088));
                    return false;
                default:
                    ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0087));
                    return false;
            }
        }

        public bool Cancel()
        {
            if (_battle.Phase == BattlePhase.Queued && !ConsumeLocalQuota(MessageIds.CancelQueue))
                return false;
            Reset();
            _battle.CancelQueue();
            return true;
        }

        private bool ConsumeLocalQuota(uint messageId)
        {
            if (_guard.IsCircuitOpen(messageId)) { ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0062)); return false; }
            if (_guard.IsRateLimited(messageId)) { ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0061)); return false; }
            // 共享 GameClient.RpcGuard 时由 GameClient.CallMethod 统一记账，避免重复计数。
            if (_ownsGuard && !_guard.TryBeginCall(messageId, out _)) { ShowStatus(UiText.Get(UiTextIds.GAME_BATTLE_0061)); return false; }
            return true;
        }

        public void Reset() => Status = string.Empty;

        private bool CanStart()
        {
            string reason = StartBlockedReason;
            if (reason.Length == 0) return true;
            if (!_team.HasFreshView || !_team.ServiceAvailable) _team.RequestRefresh();
            ShowStatus(reason);
            return false;
        }

        private void ShowSoloStatus(string message)
        {
            // BattleClient 已通过自己的错误事件提示同步拒绝。
            if (_battle.Phase != BattlePhase.None) ShowStatus(message);
            else Reset();
        }

        private void ShowStatus(string message)
        {
            Status = message ?? string.Empty;
            if (Status.Length != 0) Notice?.Invoke(Status);
        }
    }
}
