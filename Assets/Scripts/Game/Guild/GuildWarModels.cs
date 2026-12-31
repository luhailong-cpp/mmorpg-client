using System;
using System.Collections.Generic;
using System.Globalization;
using Guildpb;
using MmorpgClient.Net.Generated;
using MmorpgClient.Localization;
using MmorpgClient.Table;

namespace MmorpgClient.Game.Guild
{
    // 本文件各快照里的人名、帮名属性都可以直接显示：服务端查不到名字时发空串，属性在读取时按编号补当前语种的占位
    // （服务端仓库 docs/design/localization-ui-text-system.md 第八节），界面不用再判空。

    /// <summary>帮会全天帮战 V2 不可变快照与文案格式化（纯 C#，不依赖 UnityEngine，WebGL2/IL2CPP 安全）。</summary>
    public sealed class GuildWarStanceSnapshot
    {
        public bool PeaceMode { get; }
        public ulong PeaceReadyAtMs { get; }
        public bool OpenChallenge { get; }
        public ulong ProtectUntilMs { get; }
        public uint MyStreak { get; }
        public ulong MyWeeklyMerit { get; }
        public uint MyBountyPayoutsToday { get; }
        public uint MyBountyPayoutLimit { get; }
        public ulong BountyProtectUntilMs { get; }
        public ulong NextGarrisonRefreshMs { get; }
        public ulong NextTrackAtMs { get; }

        public GuildWarStanceSnapshot(GuildWarStanceView src)
        {
            if (src == null) return;
            PeaceMode = src.PeaceMode;
            PeaceReadyAtMs = src.PeaceReadyAtMs;
            OpenChallenge = src.OpenChallenge;
            ProtectUntilMs = src.ProtectUntilMs;
            MyStreak = src.MyStreak;
            MyWeeklyMerit = src.MyWeeklyMerit;
            MyBountyPayoutsToday = src.MyBountyPayoutsToday;
            MyBountyPayoutLimit = src.MyBountyPayoutLimit;
            BountyProtectUntilMs = src.BountyProtectUntilMs;
            NextGarrisonRefreshMs = src.NextGarrisonRefreshMs;
            NextTrackAtMs = src.NextTrackAtMs;
        }
    }

    public sealed class GuildWarBannerHonorSnapshot
    {
        private readonly IReadOnlyList<ulong> _weeklyMvpPlayerIds = Array.Empty<ulong>();
        private readonly IReadOnlyList<string> _weeklyMvpNames = Array.Empty<string>();
        private readonly IReadOnlyList<ulong> _firstWinPlayerIds = Array.Empty<ulong>();
        private readonly IReadOnlyList<string> _firstWinNames = Array.Empty<string>();
        private readonly IReadOnlyList<string> _rivalGuildNames = Array.Empty<string>();

        public uint OccupiedLeylineId { get; }
        public IReadOnlyList<string> WeeklyMvps => GuildWarText.ResolveNames(_weeklyMvpPlayerIds, _weeklyMvpNames, GuildClient.DisplayName);
        public IReadOnlyList<string> FirstWinNames => GuildWarText.ResolveNames(_firstWinPlayerIds, _firstWinNames, GuildClient.DisplayName);
        public ulong FirstWinAtMs { get; }
        public IReadOnlyList<ulong> RivalGuildIds { get; } = Array.Empty<ulong>();
        public IReadOnlyList<string> RivalGuildNames => GuildWarText.ResolveNames(RivalGuildIds, _rivalGuildNames, GuildWarText.GuildName);

        public GuildWarBannerHonorSnapshot(GuildWarBannerHonorView src)
        {
            if (src == null) return;
            OccupiedLeylineId = src.OccupiedLeylineId;
            _weeklyMvpPlayerIds = new List<ulong>(src.WeeklyMvpPlayerIds);
            _weeklyMvpNames = new List<string>(src.WeeklyMvps);
            _firstWinPlayerIds = new List<ulong>(src.FirstWinPlayerIds);
            _firstWinNames = new List<string>(src.FirstWinNames);
            FirstWinAtMs = src.FirstWinAtMs;
            RivalGuildIds = new List<ulong>(src.RivalGuildIds).AsReadOnly();
            _rivalGuildNames = new List<string>(src.RivalGuildNames);
        }
    }

    public sealed class GuildWarLeylineSnapshot
    {
        private readonly string _ownerGuildName;
        public uint LeylineId { get; }
        public uint SceneConfigId { get; }
        public ulong OwnerGuildId { get; }
        public string OwnerGuildName => GuildWarText.GuildName(OwnerGuildId, _ownerGuildName);
        public uint BannerHp { get; }
        public uint BannerMaxHp { get; }
        public ulong ShieldUntilMs { get; }
        public uint ActiveBattleCount { get; }
        public bool UnderSiege { get; }
        public ulong FeaturedWatchBattleId { get; }
        public bool IsGoldLeyline { get; }
        public uint GarrisonCount { get; }
        public ulong RecommendedSceneId { get; }
        public uint RecommendedChannelNo { get; }

        public bool IsUnclaimed => OwnerGuildId == 0;
        public float HpRatio => BannerMaxHp == 0 ? 0f : Math.Min(1f, (float)BannerHp / BannerMaxHp);

        public GuildWarLeylineSnapshot(GuildWarLeylineView src)
        {
            if (src == null) return;
            LeylineId = src.LeylineId;
            SceneConfigId = src.SceneConfigId;
            OwnerGuildId = src.OwnerGuildId;
            _ownerGuildName = src.OwnerGuildName;
            BannerHp = src.BannerHp;
            BannerMaxHp = src.BannerMaxHp;
            ShieldUntilMs = src.ShieldUntilMs;
            ActiveBattleCount = src.ActiveBattleCount;
            UnderSiege = src.UnderSiege;
            FeaturedWatchBattleId = src.FeaturedWatchBattleId;
            IsGoldLeyline = src.IsGoldLeyline;
            GarrisonCount = src.GarrisonCount;
            RecommendedSceneId = src.RecommendedSceneId;
            RecommendedChannelNo = src.RecommendedChannelNo;
        }
    }

    public sealed class GuildWarMilestoneSnapshot
    {
        public uint MilestoneId { get; }
        public ulong RequiredMerit { get; }
        public ulong GuildMerit { get; }
        public bool Claimed { get; }
        public bool Claimable { get; }
        public ulong RewardSilver { get; }
        public ulong RewardContribution { get; }

        public GuildWarMilestoneSnapshot(GuildWarMilestoneView src)
        {
            if (src == null) return;
            MilestoneId = src.MilestoneId;
            RequiredMerit = src.RequiredMerit;
            GuildMerit = src.GuildMerit;
            Claimed = src.Claimed;
            Claimable = src.Claimable;
            RewardSilver = src.RewardSilver;
            RewardContribution = src.RewardContribution;
        }
    }

    public sealed class GuildWarDividendSnapshot
    {
        public uint ClaimableCount { get; }
        public uint ClaimedThisWeek { get; }
        public uint WeeklyCap { get; }
        public uint GuildProducedThisWeek { get; }
        public uint GuildWeeklyCap { get; }
        public ulong MinPersonalMerit { get; }

        public GuildWarDividendSnapshot(GuildWarDividendView src)
        {
            if (src == null) return;
            ClaimableCount = src.ClaimableCount;
            ClaimedThisWeek = src.ClaimedThisWeek;
            WeeklyCap = src.WeeklyCap;
            GuildProducedThisWeek = src.GuildProducedThisWeek;
            GuildWeeklyCap = src.GuildWeeklyCap;
            MinPersonalMerit = src.MinPersonalMerit;
        }
    }

    public sealed class GuildWarStreakBountySnapshot
    {
        private readonly string _playerName;
        private readonly string _guildName;
        public ulong PlayerId { get; }
        public string PlayerName => GuildClient.DisplayName(PlayerId, _playerName);
        public ulong GuildId { get; }
        public string GuildName => GuildWarText.GuildName(GuildId, _guildName);
        public uint Streak { get; }
        public ulong BonusContribution { get; }
        public ulong BonusSilver { get; }
        public bool InBattle { get; }
        public ulong BattleId { get; }

        public GuildWarStreakBountySnapshot(GuildWarStreakBountyView src)
        {
            if (src == null) return;
            PlayerId = src.PlayerId;
            _playerName = src.PlayerName;
            GuildId = src.GuildId;
            _guildName = src.GuildName;
            Streak = src.Streak;
            BonusContribution = src.BonusContribution;
            BonusSilver = src.BonusSilver;
            InBattle = src.InBattle;
            BattleId = src.BattleId;
        }
    }

    public sealed class GuildWarLiveTargetSnapshot
    {
        private readonly string _playerName;
        private readonly string _guildName;
        public ulong PlayerId { get; }
        public string PlayerName => GuildClient.DisplayName(PlayerId, _playerName);
        public ulong GuildId { get; }
        public string GuildName => GuildWarText.GuildName(GuildId, _guildName);
        public uint PartySize { get; }
        public uint Streak { get; }
        public bool InBattle { get; }
        public ulong BattleId { get; }
        public uint LeylineId { get; }
        public bool IsRivalGuild { get; }
        public ulong ActiveBountyId { get; }

        public GuildWarLiveTargetSnapshot(GuildWarLiveTargetView src)
        {
            if (src == null) return;
            PlayerId = src.PlayerId;
            _playerName = src.PlayerName;
            GuildId = src.GuildId;
            _guildName = src.GuildName;
            PartySize = src.PartySize;
            Streak = src.Streak;
            InBattle = src.InBattle;
            BattleId = src.BattleId;
            LeylineId = src.LeylineId;
            IsRivalGuild = src.IsRivalGuild;
            ActiveBountyId = src.ActiveBountyId;
        }
    }

    public sealed class GuildWarGarrisonSlotSnapshot
    {
        private readonly string _playerName;
        private readonly string _petName;
        public uint SlotIndex { get; }
        public ulong PlayerId { get; }
        public string PlayerName => GuildClient.DisplayName(PlayerId, _playerName);
        public uint Level { get; }
        public string AppearanceId { get; }
        /// <summary>出战宠：玩家起的名，没起过用种类名，没带宠显示“无”。</summary>
        public string PetName => !string.IsNullOrEmpty(_petName)
            ? _petName
            : PetTableManager.Instance.FindById(PetTableId)?.Name ?? UiText.Get(UiTextIds.GAME_BATTLE_0175);
        public uint PetTableId { get; }
        public ulong UpdatedMs { get; }

        public GuildWarGarrisonSlotSnapshot(GuildWarGarrisonSlotView src)
        {
            if (src == null) { AppearanceId = string.Empty; return; }
            SlotIndex = src.SlotIndex;
            PlayerId = src.PlayerId;
            _playerName = src.PlayerName;
            Level = src.Level;
            AppearanceId = src.AppearanceId ?? string.Empty;
            _petName = src.PetName;
            PetTableId = src.PetTableId;
            UpdatedMs = src.UpdatedMs;
        }
    }

    public sealed class GuildWarEnemySnapshot
    {
        private readonly string _playerName;
        private readonly string _guildName;
        private readonly string _victimName;
        public ulong PlayerId { get; }
        public string PlayerName => GuildClient.DisplayName(PlayerId, _playerName);
        public ulong GuildId { get; }
        public string GuildName => GuildWarText.GuildName(GuildId, _guildName);
        public ulong VictimPlayerId { get; }
        /// <summary>本帮被击败的人；编号 0 = 这一场是灵脉守卫替本帮守旗，没有玩家出场。</summary>
        public string VictimName => VictimPlayerId == 0
            ? UiText.Get(UiTextIds.GAME_GUILD_0319)
            : GuildClient.DisplayName(VictimPlayerId, _victimName);
        public GuildWarBattleKind BattleKind { get; }
        public ulong OccurredAtMs { get; }
        public bool CanPostBounty { get; }
        public uint BlockedTipId { get; }

        public GuildWarEnemySnapshot(GuildWarEnemyView src)
        {
            if (src == null) return;
            PlayerId = src.PlayerId;
            _playerName = src.PlayerName;
            GuildId = src.GuildId;
            _guildName = src.GuildName;
            VictimPlayerId = src.VictimPlayerId;
            _victimName = src.VictimName;
            BattleKind = src.BattleKind;
            OccurredAtMs = src.OccurredAtMs;
            CanPostBounty = src.CanPostBounty;
            BlockedTipId = src.BlockedTipId;
        }
    }

    public sealed class GuildWarBountySnapshot
    {
        private readonly string _targetName;
        private readonly string _targetGuildName;
        private readonly string _issuerGuildName;
        public ulong BountyId { get; }
        public ulong TargetPlayerId { get; }
        public string TargetName => GuildClient.DisplayName(TargetPlayerId, _targetName);
        public ulong TargetGuildId { get; }
        public string TargetGuildName => GuildWarText.GuildName(TargetGuildId, _targetGuildName);
        public ulong IssuerGuildId { get; }
        public string IssuerGuildName => GuildWarText.GuildName(IssuerGuildId, _issuerGuildName);
        public GuildWarBountyTier Tier { get; }
        public ulong RewardSilver { get; }
        public bool PublicBoard { get; }
        public GuildWarBountyStatus Status { get; }
        public uint CounterKills { get; }
        public uint CounterKillsToTear { get; }
        public ulong ExpiresAtMs { get; }
        public uint LastSceneConfigId { get; }
        public uint LastChannelNo { get; }
        public ulong LastSceneId { get; }
        public bool TargetInSafeZone { get; }
        public bool TargetOnline { get; }
        public ulong NextTrackAtMs { get; }
        public bool CanDirectAttack { get; }

        public GuildWarBountySnapshot(GuildWarBountyView src, ulong lastSceneId = 0)
        {
            if (src == null) return;
            BountyId = src.BountyId;
            TargetPlayerId = src.TargetPlayerId;
            _targetName = src.TargetName;
            TargetGuildId = src.TargetGuildId;
            _targetGuildName = src.TargetGuildName;
            IssuerGuildId = src.IssuerGuildId;
            _issuerGuildName = src.IssuerGuildName;
            Tier = src.Tier;
            RewardSilver = src.RewardSilver;
            PublicBoard = src.PublicBoard;
            Status = src.Status;
            CounterKills = src.CounterKills;
            CounterKillsToTear = src.CounterKillsToTear;
            ExpiresAtMs = src.ExpiresAtMs;
            LastSceneConfigId = src.LastSceneConfigId;
            LastChannelNo = src.LastChannelNo;
            LastSceneId = lastSceneId;
            TargetInSafeZone = src.TargetInSafeZone;
            TargetOnline = src.TargetOnline;
            NextTrackAtMs = src.NextTrackAtMs;
            CanDirectAttack = src.CanDirectAttack;
        }

        public GuildWarBountySnapshot WithTrackResult(TrackGuildWarBountyResponse track)
        {
            if (track == null) return this;
            var view = new GuildWarBountyView
            {
                BountyId = BountyId,
                TargetPlayerId = TargetPlayerId,
                // 抄原始名字，不抄补过占位的显示名：占位要跟着语种变。
                TargetName = _targetName ?? string.Empty,
                TargetGuildId = TargetGuildId,
                TargetGuildName = _targetGuildName ?? string.Empty,
                IssuerGuildId = IssuerGuildId,
                IssuerGuildName = _issuerGuildName ?? string.Empty,
                Tier = Tier,
                RewardSilver = RewardSilver,
                PublicBoard = PublicBoard,
                Status = Status,
                CounterKills = CounterKills,
                CounterKillsToTear = CounterKillsToTear,
                ExpiresAtMs = ExpiresAtMs,
                LastSceneConfigId = track.SceneConfigId,
                LastChannelNo = track.ChannelNo,
                TargetInSafeZone = track.InSafeZone,
                TargetOnline = track.TargetOnline,
                NextTrackAtMs = track.NextTrackAtMs,
                CanDirectAttack = CanDirectAttack,
            };
            return new GuildWarBountySnapshot(view, track.SceneId);
        }
    }

    public sealed class GuildWarRecentLogSnapshot
    {
        private readonly string _attackerGuildName;
        private readonly string _defenderGuildName;
        private readonly IReadOnlyList<ulong> _attackerPlayerIds = Array.Empty<ulong>();
        private readonly IReadOnlyList<string> _attackerNames = Array.Empty<string>();
        private readonly IReadOnlyList<ulong> _defenderPlayerIds = Array.Empty<ulong>();
        private readonly IReadOnlyList<string> _defenderNames = Array.Empty<string>();

        public ulong BattleId { get; }
        public GuildWarBattleKind WarBattleKind { get; }
        public uint LeylineId { get; }
        public ulong AttackerGuildId { get; }
        public string AttackerGuildName => GuildWarText.GuildName(AttackerGuildId, _attackerGuildName);
        public ulong DefenderGuildId { get; }
        /// <summary>守方帮名；帮会号 0 = 打的是无主灵脉。</summary>
        public string DefenderGuildName => DefenderGuildId == 0
            ? UiText.Get(UiTextIds.UI_GUILD_0037)
            : GuildWarText.GuildName(DefenderGuildId, _defenderGuildName);
        /// <summary>攻方出场名单，按当前语种的分隔符拼好。</summary>
        public string AttackerSummary => GuildWarText.JoinPlayerNames(_attackerPlayerIds, _attackerNames);
        /// <summary>守方出场名单；没有玩家出场 = 灵脉守卫守的旗。</summary>
        public string DefenderSummary => _defenderPlayerIds.Count == 0
            ? UiText.Get(UiTextIds.GAME_GUILD_0319)
            : GuildWarText.JoinPlayerNames(_defenderPlayerIds, _defenderNames);
        public uint Outcome { get; }
        public uint Rounds { get; }
        public int BannerHpDelta { get; }
        public uint BountyOutcomeTag { get; }
        public bool SelfParticipated { get; }
        public ulong FinishedAtMs { get; }

        public GuildWarRecentLogSnapshot(GuildWarRecentLogView src)
        {
            if (src == null) return;
            BattleId = src.BattleId;
            WarBattleKind = src.WarBattleKind;
            LeylineId = src.LeylineId;
            AttackerGuildId = src.AttackerGuildId;
            _attackerGuildName = src.AttackerGuildName;
            _attackerPlayerIds = new List<ulong>(src.AttackerPlayerIds);
            _attackerNames = new List<string>(src.AttackerNames);
            DefenderGuildId = src.DefenderGuildId;
            _defenderGuildName = src.DefenderGuildName;
            _defenderPlayerIds = new List<ulong>(src.DefenderPlayerIds);
            _defenderNames = new List<string>(src.DefenderNames);
            Outcome = src.Outcome;
            Rounds = src.Rounds;
            BannerHpDelta = src.BannerHpDelta;
            BountyOutcomeTag = src.BountyOutcomeTag;
            SelfParticipated = src.SelfParticipated;
            FinishedAtMs = src.FinishedAtMs;
        }
    }

    public sealed class GuildWarFeudSnapshot
    {
        private readonly string _issuerGuildName;
        private readonly string _targetGuildName;
        public ulong FeudId { get; }
        public ulong IssuerGuildId { get; }
        public string IssuerGuildName => GuildWarText.GuildName(IssuerGuildId, _issuerGuildName);
        public ulong TargetGuildId { get; }
        public string TargetGuildName => GuildWarText.GuildName(TargetGuildId, _targetGuildName);
        public GuildWarFeudStatus Status { get; }
        public uint IssuerWins { get; }
        public uint TargetWins { get; }
        public ulong IssuerMerit { get; }
        public ulong TargetMerit { get; }
        public ulong CreatedAtMs { get; }
        public ulong AcceptDeadlineMs { get; }
        public ulong StartedAtMs { get; }
        public ulong EndsAtMs { get; }
        public ulong WinnerGuildId { get; }

        public bool IsPending => Status == GuildWarFeudStatus.Pending;
        public bool IsActive => Status == GuildWarFeudStatus.Active;
        public bool IsIssuer(ulong myGuildId) => myGuildId != 0 && IssuerGuildId == myGuildId;
        public ulong EnemyGuildId(ulong myGuildId) => IsIssuer(myGuildId) ? TargetGuildId : IssuerGuildId;
        public string EnemyGuildName(ulong myGuildId) => IsIssuer(myGuildId) ? TargetGuildName : IssuerGuildName;
        public uint MyWins(ulong myGuildId) => IsIssuer(myGuildId) ? IssuerWins : TargetWins;
        public uint EnemyWins(ulong myGuildId) => IsIssuer(myGuildId) ? TargetWins : IssuerWins;

        public GuildWarFeudSnapshot(GuildWarFeudView src)
        {
            if (src == null) return;
            FeudId = src.FeudId;
            IssuerGuildId = src.IssuerGuildId;
            _issuerGuildName = src.IssuerGuildName;
            TargetGuildId = src.TargetGuildId;
            _targetGuildName = src.TargetGuildName;
            Status = src.Status;
            IssuerWins = src.IssuerWins;
            TargetWins = src.TargetWins;
            IssuerMerit = src.IssuerMerit;
            TargetMerit = src.TargetMerit;
            CreatedAtMs = src.CreatedAtMs;
            AcceptDeadlineMs = src.AcceptDeadlineMs;
            StartedAtMs = src.StartedAtMs;
            EndsAtMs = src.EndsAtMs;
            WinnerGuildId = src.WinnerGuildId;
        }
    }

    public sealed class GuildWarOverviewSnapshot
    {
        public ulong ServerTimeMs { get; }
        public uint WeekKey { get; }
        public ulong NextWeeklyResetMs { get; }
        public uint GoldLeylineId { get; }
        public ulong GoldLeylineEndsAtMs { get; }
        public GuildWarStanceSnapshot MyStance { get; }
        public GuildWarBannerHonorSnapshot BannerHonor { get; }
        public IReadOnlyList<GuildWarLeylineSnapshot> Leylines { get; }
        public IReadOnlyList<GuildWarMilestoneSnapshot> Milestones { get; }
        public GuildWarDividendSnapshot Dividend { get; }
        public IReadOnlyList<GuildWarStreakBountySnapshot> StreakBounties { get; }
        public IReadOnlyList<GuildWarLiveTargetSnapshot> LiveTargets { get; }
        public IReadOnlyList<GuildWarGarrisonSlotSnapshot> GarrisonSlots { get; }
        public IReadOnlyList<GuildWarEnemySnapshot> Enemies { get; }
        public IReadOnlyList<GuildWarBountySnapshot> Bounties { get; }
        public IReadOnlyList<GuildWarRecentLogSnapshot> RecentLogs { get; }
        public ulong ActiveBattleId { get; }
        public ulong ContributionBalance { get; }
        public uint PublicBountyUsedToday { get; }
        public uint PublicBountyDailyLimit { get; }
        public GuildWarFeudSnapshot ActiveFeud { get; }
        /// <summary>最近一场打完的宿敌约战；没有为 null。</summary>
        public GuildWarFeudSnapshot LastFinishedFeud { get; }
        public ulong NextFeudIssueAtMs { get; }

        public bool HasClaimableReward
        {
            get
            {
                if (Dividend != null && Dividend.ClaimableCount > 0) return true;
                for (int i = 0; i < Milestones.Count; i++)
                    if (Milestones[i].Claimable && !Milestones[i].Claimed) return true;
                return false;
            }
        }

        public GuildWarOverviewSnapshot(GetGuildWarOverviewResponse resp)
        {
            if (resp == null) throw new ArgumentNullException(nameof(resp));
            ServerTimeMs = resp.ServerTimeMs;
            WeekKey = resp.WeekKey;
            NextWeeklyResetMs = resp.NextWeeklyResetMs;
            GoldLeylineId = resp.GoldLeylineId;
            GoldLeylineEndsAtMs = resp.GoldLeylineEndsAtMs;
            MyStance = new GuildWarStanceSnapshot(resp.MyStance);
            BannerHonor = new GuildWarBannerHonorSnapshot(resp.BannerHonor);
            Leylines = MapList(resp.Leylines, x => new GuildWarLeylineSnapshot(x));
            Milestones = MapList(resp.Milestones, x => new GuildWarMilestoneSnapshot(x));
            Dividend = new GuildWarDividendSnapshot(resp.Dividend);
            StreakBounties = MapList(resp.StreakBounties, x => new GuildWarStreakBountySnapshot(x));
            LiveTargets = MapList(resp.LiveTargets, x => new GuildWarLiveTargetSnapshot(x));
            GarrisonSlots = MapList(resp.GarrisonSlots, x => new GuildWarGarrisonSlotSnapshot(x));
            Enemies = MapList(resp.Enemies, x => new GuildWarEnemySnapshot(x));
            Bounties = MapList(resp.Bounties, x => new GuildWarBountySnapshot(x));
            RecentLogs = MapList(resp.RecentLogs, x => new GuildWarRecentLogSnapshot(x));
            ActiveBattleId = resp.ActiveBattleId;
            ContributionBalance = resp.ContributionBalance;
            PublicBountyUsedToday = resp.PublicBountyUsedToday;
            PublicBountyDailyLimit = resp.PublicBountyDailyLimit;
            ActiveFeud = resp.ActiveFeud != null && resp.ActiveFeud.FeudId != 0
                ? new GuildWarFeudSnapshot(resp.ActiveFeud) : null;
            LastFinishedFeud = resp.LastFinishedFeud != null && resp.LastFinishedFeud.FeudId != 0
                ? new GuildWarFeudSnapshot(resp.LastFinishedFeud) : null;
            NextFeudIssueAtMs = resp.NextFeudIssueAtMs;
        }

        private GuildWarOverviewSnapshot(
            GuildWarOverviewSnapshot src,
            GuildWarStanceSnapshot stance = null,
            IReadOnlyList<GuildWarGarrisonSlotSnapshot> garrisons = null,
            IReadOnlyList<GuildWarMilestoneSnapshot> milestones = null,
            GuildWarDividendSnapshot dividend = null,
            IReadOnlyList<GuildWarBountySnapshot> bounties = null,
            bool replaceFeud = false,
            GuildWarFeudSnapshot feud = null,
            ulong? nextFeudIssueAtMs = null)
        {
            ServerTimeMs = src.ServerTimeMs;
            WeekKey = src.WeekKey;
            NextWeeklyResetMs = src.NextWeeklyResetMs;
            GoldLeylineId = src.GoldLeylineId;
            GoldLeylineEndsAtMs = src.GoldLeylineEndsAtMs;
            MyStance = stance ?? src.MyStance;
            BannerHonor = src.BannerHonor;
            Leylines = src.Leylines;
            Milestones = milestones ?? src.Milestones;
            Dividend = dividend ?? src.Dividend;
            StreakBounties = src.StreakBounties;
            LiveTargets = src.LiveTargets;
            GarrisonSlots = garrisons ?? src.GarrisonSlots;
            Enemies = src.Enemies;
            Bounties = bounties ?? src.Bounties;
            RecentLogs = src.RecentLogs;
            ActiveBattleId = src.ActiveBattleId;
            ContributionBalance = src.ContributionBalance;
            PublicBountyUsedToday = src.PublicBountyUsedToday;
            PublicBountyDailyLimit = src.PublicBountyDailyLimit;
            ActiveFeud = replaceFeud ? feud : src.ActiveFeud;
            LastFinishedFeud = src.LastFinishedFeud;
            NextFeudIssueAtMs = nextFeudIssueAtMs ?? src.NextFeudIssueAtMs;
        }

        public GuildWarOverviewSnapshot WithFeud(GuildWarFeudView feud, ulong nextIssueAtMs = 0)
        {
            GuildWarFeudSnapshot snap = feud != null && feud.FeudId != 0
                && (feud.Status == GuildWarFeudStatus.Pending || feud.Status == GuildWarFeudStatus.Active)
                ? new GuildWarFeudSnapshot(feud)
                : null;
            return new GuildWarOverviewSnapshot(this, replaceFeud: true, feud: snap,
                nextFeudIssueAtMs: nextIssueAtMs != 0 ? nextIssueAtMs : (ulong?)null);
        }

        public GuildWarOverviewSnapshot WithStance(GuildWarStanceView stance) =>
            new GuildWarOverviewSnapshot(this, stance: new GuildWarStanceSnapshot(stance));

        public GuildWarOverviewSnapshot WithGarrisons(IEnumerable<GuildWarGarrisonSlotView> slots) =>
            new GuildWarOverviewSnapshot(this, garrisons: MapList(slots, x => new GuildWarGarrisonSlotSnapshot(x)));

        public GuildWarOverviewSnapshot WithMilestone(GuildWarMilestoneView updated)
        {
            if (updated == null) return this;
            var list = new List<GuildWarMilestoneSnapshot>(Milestones.Count);
            bool replaced = false;
            for (int i = 0; i < Milestones.Count; i++)
            {
                if (Milestones[i].MilestoneId == updated.MilestoneId)
                {
                    list.Add(new GuildWarMilestoneSnapshot(updated));
                    replaced = true;
                }
                else list.Add(Milestones[i]);
            }
            if (!replaced) list.Add(new GuildWarMilestoneSnapshot(updated));
            return new GuildWarOverviewSnapshot(this, milestones: list.AsReadOnly());
        }

        public GuildWarOverviewSnapshot WithDividend(GuildWarDividendView updated) =>
            updated == null ? this : new GuildWarOverviewSnapshot(this, dividend: new GuildWarDividendSnapshot(updated));

        public GuildWarOverviewSnapshot WithUpsertedBounty(GuildWarBountySnapshot updated)
        {
            if (updated == null) return this;
            var list = new List<GuildWarBountySnapshot>(Bounties.Count + 1);
            bool replaced = false;
            for (int i = 0; i < Bounties.Count; i++)
            {
                if (Bounties[i].BountyId == updated.BountyId)
                {
                    list.Add(updated);
                    replaced = true;
                }
                else list.Add(Bounties[i]);
            }
            if (!replaced) list.Insert(0, updated);
            return new GuildWarOverviewSnapshot(this, bounties: list.AsReadOnly());
        }

        private static IReadOnlyList<TOut> MapList<TIn, TOut>(IEnumerable<TIn> src, Func<TIn, TOut> map)
        {
            var list = new List<TOut>();
            if (src != null)
            {
                foreach (var item in src) list.Add(map(item));
            }
            return list.AsReadOnly();
        }
    }

    public sealed class GuildWarBattleSettlementSnapshot
    {
        public bool Settled { get; }
        public ulong BattleId { get; }
        public GuildWarBattleKind WarBattleKind { get; }
        /// <summary>1 进攻方胜 / 2 防守方胜 / 3 平。对看的人说胜负用 ViewerWon / ViewerLost。</summary>
        public uint Outcome { get; }
        /// <summary>看结算的人这一局打的是守方。</summary>
        public bool ViewerDefended { get; }
        public bool ViewerWon => Outcome == (ViewerDefended ? 2u : 1u);
        public bool ViewerLost => Outcome == (ViewerDefended ? 1u : 2u);
        public uint Rounds { get; }
        /// <summary>本局 660 装备材料三项是否已知:材料由 scene 结算,帮会服务不给,只取客户端收到的本局 BattleEndS2C。</summary>
        public bool HasMaterialFacts { get; }
        public uint MaterialUnitsAdded { get; }
        public uint MaterialTradableAdded { get; }
        public bool MaterialPvpLossIneligible { get; }
        public ulong ContributionGain { get; }
        /// <summary>本人这一局实得的银两,已经按每周额度扣过。</summary>
        public ulong SilverGain { get; }
        /// <summary>本人这一局因超出每周额度少得的银两;0 = 没被扣。</summary>
        public ulong SilverOverWeeklyCap { get; }
        public ulong GuildFundsGain { get; }
        public ulong MeritGain { get; }
        public uint StreakAfter { get; }
        public ulong BountyJackpotContribution { get; }
        public ulong BountyJackpotSilver { get; }
        public uint BountyOutcomeTag { get; }
        public uint DiminishPercent { get; }
        public uint LeylineId { get; }
        public uint BannerHpBefore { get; }
        public uint BannerHpAfter { get; }
        public bool BannerShielded { get; }
        public bool CanPostBounty { get; }
        private readonly string _bountyCandidateName;
        public ulong BountyCandidatePlayerId { get; }
        public string BountyCandidateName => GuildClient.DisplayName(BountyCandidatePlayerId, _bountyCandidateName);
        public bool GoldLeylineBonus { get; }
        public bool RivalryBonus { get; }
        public bool FeudBonus { get; }

        /// <param name="battleEnd">客户端收到的 BattleEndS2C;是同一局才取其中的材料事实和本人打哪一方。</param>
        public GuildWarBattleSettlementSnapshot(GetGuildWarBattleResultResponse resp, global::BattleEndS2C battleEnd = null)
        {
            if (resp == null) return;
            Settled = resp.Settled;
            BattleId = resp.BattleId;
            WarBattleKind = resp.WarBattleKind;
            Outcome = resp.Outcome;
            Rounds = resp.Rounds;
            if (battleEnd != null && battleEnd.BattleId == resp.BattleId)
            {
                HasMaterialFacts = true;
                ViewerDefended = battleEnd.Settlement?.PlayerTeamIndex == 1u; // 开战时进攻方编 0 队,防守方编 1 队
                MaterialUnitsAdded = battleEnd.MaterialCreditUnitsAdded;
                MaterialTradableAdded = battleEnd.MaterialTradableUnitsAdded;
                MaterialPvpLossIneligible = battleEnd.MaterialPvpLossIneligible;
            }
            ContributionGain = resp.ContributionGain;
            SilverGain = resp.SilverGain;
            SilverOverWeeklyCap = resp.SilverOverWeeklyCap;
            GuildFundsGain = resp.GuildFundsGain;
            MeritGain = resp.MeritGain;
            StreakAfter = resp.StreakAfter;
            BountyJackpotContribution = resp.BountyJackpotContribution;
            BountyJackpotSilver = resp.BountyJackpotSilver;
            BountyOutcomeTag = resp.BountyOutcomeTag;
            DiminishPercent = resp.DiminishPercent;
            LeylineId = resp.LeylineId;
            BannerHpBefore = resp.BannerHpBefore;
            BannerHpAfter = resp.BannerHpAfter;
            BannerShielded = resp.BannerShielded;
            CanPostBounty = resp.CanPostBounty;
            BountyCandidatePlayerId = resp.BountyCandidatePlayerId;
            _bountyCandidateName = resp.BountyCandidateName;
            GoldLeylineBonus = resp.GoldLeylineBonus;
            RivalryBonus = resp.RivalryBonus;
            FeudBonus = resp.FeudBonus;
        }
    }

    public sealed class GuildWarAlertSnapshot
    {
        public GuildWarAlertKind Kind { get; }
        public uint LeylineId { get; }
        public uint SceneConfigId { get; }
        public uint ChannelNo { get; }
        private readonly string _attackerGuildName;
        private readonly string _defenderGuildName;
        private readonly string _actorName;
        private readonly string _targetName;
        public ulong AttackerGuildId { get; }
        public string AttackerGuildName => GuildWarText.GuildName(AttackerGuildId, _attackerGuildName);
        public ulong DefenderGuildId { get; }
        public string DefenderGuildName => GuildWarText.GuildName(DefenderGuildId, _defenderGuildName);
        public ulong ActorPlayerId { get; }
        public string ActorName => GuildClient.DisplayName(ActorPlayerId, _actorName);
        public ulong TargetPlayerId { get; }
        public string TargetName => GuildClient.DisplayName(TargetPlayerId, _targetName);
        public uint BannerHpPercent { get; }
        public ulong BountyId { get; }
        public ulong BattleId { get; }
        public ulong RewardSilver { get; }
        public uint StreakCount { get; }
        public ulong FeudId { get; }
        public uint IssuerWins { get; }
        public uint TargetWins { get; }
        /// <summary>追杀令结案(BountyResolved)的结局:追杀成功销单(Completed)或目标反杀撕单(TornByTarget)。</summary>
        public GuildWarBountyStatus BountyStatus { get; }
        /// <summary>追杀令目标反杀(BountyCounterKill):已反杀的不同追兵数 / 撕单所需数。</summary>
        public uint CounterKills { get; }
        public uint CounterKillTear { get; }

        public GuildWarAlertSnapshot(GuildWarAlertS2C msg)
        {
            if (msg == null) return;
            Kind = msg.Kind;
            LeylineId = msg.LeylineId;
            SceneConfigId = msg.SceneConfigId;
            ChannelNo = msg.ChannelNo;
            AttackerGuildId = msg.AttackerGuildId;
            _attackerGuildName = msg.AttackerGuildName;
            DefenderGuildId = msg.DefenderGuildId;
            _defenderGuildName = msg.DefenderGuildName;
            ActorPlayerId = msg.ActorPlayerId;
            _actorName = msg.ActorName;
            TargetPlayerId = msg.TargetPlayerId;
            _targetName = msg.TargetName;
            BannerHpPercent = msg.BannerHpPercent;
            BountyId = msg.BountyId;
            BattleId = msg.BattleId;
            RewardSilver = msg.RewardSilver;
            StreakCount = msg.StreakCount;
            FeudId = msg.FeudId;
            IssuerWins = msg.IssuerWins;
            TargetWins = msg.TargetWins;
            BountyStatus = msg.BountyStatus;
            CounterKills = msg.CounterKills;
            CounterKillTear = msg.CounterKillTear;
        }

        /// <summary>
        /// 这条播报说明帮战局面已经变了(灵脉易主、追杀令结案或反杀、连胜、宿敌约战),缓存的总览随之过时。
        /// 踢馆预警与追兵逼近只是提醒,局面没变。服务端的 WAR_UPDATED 只发给本局参战人,
        /// 这些播报却发给整帮:没参战的帮众要靠它重拉总览。
        /// </summary>
        public bool ChangesWarOverview => Kind switch
        {
            GuildWarAlertKind.LeylineCaptured => true,
            GuildWarAlertKind.LeylineReturnedUnowned => true,
            GuildWarAlertKind.BountyResolved => true,
            GuildWarAlertKind.BountyCounterKill => true,
            GuildWarAlertKind.StreakBounty => true,
            GuildWarAlertKind.FeudChallenge => true,
            GuildWarAlertKind.FeudStarted => true,
            GuildWarAlertKind.FeudEnded => true,
            _ => false,
        };
    }

    public sealed class GuildWarFieldTargetSnapshot
    {
        private readonly string _playerName;
        private readonly string _guildName;
        public ulong PlayerId { get; }
        public string PlayerName => GuildClient.DisplayName(PlayerId, _playerName);
        public ulong GuildId { get; }
        /// <summary>帮会号 0 = 没有帮会，返回空串。</summary>
        public string GuildName => GuildWarText.GuildName(GuildId, _guildName);
        public bool PeaceMode { get; }
        public ulong ProtectUntilMs { get; }
        public uint Streak { get; }
        public bool InBattle { get; }
        public ulong BattleId { get; }
        public bool IsRivalGuild { get; }
        public ulong ActiveBountyId { get; }
        public ulong ActiveBountyRewardSilver { get; }
        public GuildWarBountyTier ActiveBountyTier { get; }
        public bool CanAttackNow { get; }

        public GuildWarFieldTargetSnapshot(FieldWarTargetBrief src)
        {
            if (src == null) return;
            PlayerId = src.PlayerId;
            _playerName = src.PlayerName;
            GuildId = src.GuildId;
            _guildName = src.GuildName;
            PeaceMode = src.PeaceMode;
            ProtectUntilMs = src.ProtectUntilMs;
            Streak = src.Streak;
            InBattle = src.InBattle;
            BattleId = src.BattleId;
            IsRivalGuild = src.IsRivalGuild;
            ActiveBountyId = src.ActiveBountyId;
            ActiveBountyRewardSilver = src.ActiveBountyRewardSilver;
            ActiveBountyTier = src.ActiveBountyTier;
            CanAttackNow = src.CanAttackNow;
        }
    }

    /// <summary>帮战 V2 权威 Tip 码、灵脉/野外地图名、追杀档位与倒计时文本辅助。</summary>
    public static class GuildWarText
    {
        public static string LeylineName(uint leylineId) => leylineId switch
        {
            1 => UiText.Get(UiTextIds.GAME_GUILD_0246),
            2 => UiText.Get(UiTextIds.GAME_GUILD_0247),
            3 => UiText.Get(UiTextIds.GAME_GUILD_0248),
            _ => UiText.Get(UiTextIds.GAME_GUILD_0249),
        };

        /// <summary>帮会展示名：空名按帮会号补占位；帮会号 0 = 没有这个帮，返回空串。玩家名的同类规则在 <see cref="GuildClient.DisplayName"/>。</summary>
        public static string GuildName(ulong guildId, string name) =>
            guildId != 0 && string.IsNullOrWhiteSpace(name) ? UiText.Format(UiTextIds.GAME_GUILD_0318, guildId) : name ?? string.Empty;

        /// <summary>一组名字与编号按下标一一对应，逐个补占位。</summary>
        public static IReadOnlyList<string> ResolveNames(IReadOnlyList<ulong> ids, IReadOnlyList<string> names, Func<ulong, string, string> displayName)
        {
            var result = new string[ids.Count];
            for (int i = 0; i < result.Length; i++)
                result[i] = displayName(ids[i], i < names.Count ? names[i] : null);
            return result;
        }

        public static string JoinPlayerNames(IReadOnlyList<ulong> playerIds, IReadOnlyList<string> names) =>
            string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR), ResolveNames(playerIds, names, GuildClient.DisplayName));

        /// <summary>打完的宿敌约战的一句话战报，胜方写在前面；没有打完的约战返回空串。</summary>
        public static string FormatFeudResult(GuildWarFeudSnapshot feud)
        {
            if (feud == null) return string.Empty;
            if (feud.WinnerGuildId == 0)
                return UiText.Format(UiTextIds.GAME_GUILD_0326, feud.IssuerGuildName, feud.IssuerWins, feud.TargetWins, feud.TargetGuildName);
            return feud.WinnerGuildId == feud.IssuerGuildId
                ? UiText.Format(UiTextIds.GAME_GUILD_0325, feud.IssuerGuildName, feud.IssuerWins, feud.TargetWins, feud.TargetGuildName)
                : UiText.Format(UiTextIds.GAME_GUILD_0325, feud.TargetGuildName, feud.TargetWins, feud.IssuerWins, feud.IssuerGuildName);
        }

        public static string SceneName(uint sceneConfigId) => sceneConfigId switch
        {
            1 => UiText.Get(UiTextIds.GAME_GUILD_0250),
            9000 => UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0094),
            30 => UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0092),
            34 => UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0093),
            _ => sceneConfigId == 0 ? UiText.Get(UiTextIds.GAME_GUILD_0254) : UiText.Get(UiTextIds.GAME_GUILD_0255) + sceneConfigId.ToString(CultureInfo.InvariantCulture),
        };

        public static string BattleKindLabel(GuildWarBattleKind kind) => kind switch
        {
            GuildWarBattleKind.PanelPvp => UiText.Get(UiTextIds.GAME_GUILD_0256),
            GuildWarBattleKind.GarrisonSiege => UiText.Get(UiTextIds.GAME_GUILD_0257),
            GuildWarBattleKind.FieldRoad => UiText.Get(UiTextIds.GAME_GUILD_0258),
            GuildWarBattleKind.LeylinePvp => UiText.Get(UiTextIds.GAME_GUILD_0259),
            GuildWarBattleKind.BountyHunt => UiText.Get(UiTextIds.GAME_GUILD_0260),
            _ => UiText.Get(UiTextIds.GAME_GUILD_0261),
        };

        /// <summary>帮战规则只有一行；发追杀令弹窗里的价码、税率、时限都从这里读，与服务端扣款用的是同一张表。</summary>
        private static GuildWarRuleTable WarRule => GuildWarRuleTableManager.Instance.FindById(1u) ?? new GuildWarRuleTable();

        private static string BountyTaxPercent => (WarRule.BountyTaxBps / 100m).ToString("0.##", CultureInfo.InvariantCulture);

        public static string BountyTierLabel(GuildWarBountyTier tier) => tier switch
        {
            GuildWarBountyTier.NormalSilver => UiText.Format(UiTextIds.GAME_GUILD_0262, GuildClient.FormatAmount(WarRule.BountyNormalSilver), BountyTaxPercent),
            GuildWarBountyTier.HeavySilver => UiText.Format(UiTextIds.GAME_GUILD_0263, GuildClient.FormatAmount(WarRule.BountyHeavySilver), BountyTaxPercent),
            GuildWarBountyTier.GuildPublic => UiText.Format(UiTextIds.GAME_GUILD_0264, GuildClient.FormatAmount(WarRule.BountyPublicFunds)),
            _ => UiText.Get(UiTextIds.GAME_GUILD_0265),
        };

        /// <summary>发追杀令弹窗的规则说明：税率、几小时过期、反杀几人撕单。</summary>
        public static string BountyRulesText() => UiText.Format(UiTextIds.UI_GUILD_0181,
            BountyTaxPercent, (WarRule.BountyTtlSec / 3600m).ToString("0.##", CultureInfo.InvariantCulture), WarRule.BountyCounterKillTear);

        public static string BountyStatusLabel(GuildWarBountyStatus status) => status switch
        {
            GuildWarBountyStatus.EscrowPending => UiText.Get(UiTextIds.GAME_GUILD_0266),
            GuildWarBountyStatus.Active => UiText.Get(UiTextIds.GAME_GUILD_0267),
            GuildWarBountyStatus.Completed => UiText.Get(UiTextIds.GAME_GUILD_0268),
            GuildWarBountyStatus.TornByTarget => UiText.Get(UiTextIds.GAME_GUILD_0269),
            GuildWarBountyStatus.Expired => UiText.Get(UiTextIds.GAME_GUILD_0270),
            GuildWarBountyStatus.EscrowFailed => UiText.Get(UiTextIds.GAME_GUILD_0271),
            _ => UiText.Get(UiTextIds.GAME_GUILD_0272),
        };

        public static string FormatCountdown(ulong targetMs, ulong nowMs)
        {
            if (targetMs <= nowMs) return "00:00";
            ulong sec = (targetMs - nowMs + 999UL) / 1000UL;
            ulong hours = sec / 3600UL;
            ulong mins = (sec % 3600UL) / 60UL;
            ulong rem = sec % 60UL;
            if (hours > 0)
                return string.Format(CultureInfo.InvariantCulture, "{0:D2}:{1:D2}:{2:D2}", hours, mins, rem);
            return string.Format(CultureInfo.InvariantCulture, "{0:D2}:{1:D2}", mins, rem);
        }

        public static string FormatAlert(GuildWarAlertSnapshot alert)
        {
            if (alert == null) return string.Empty;
            return alert.Kind switch
            {
                GuildWarAlertKind.LeylineUnderSiege =>
                    UiText.Format(UiTextIds.GAME_GUILD_0273,LeylineName(alert.LeylineId),alert.AttackerGuildName,alert.BannerHpPercent),
                GuildWarAlertKind.LeylineCaptured =>
                    UiText.Format(UiTextIds.GAME_GUILD_0274,alert.AttackerGuildName,LeylineName(alert.LeylineId)),
                // 灵脉回归无主:攻方帮破了占领帮的大旗却占不了(已占着别座,或开战之后已解散),守方帮名一定有。
                GuildWarAlertKind.LeylineReturnedUnowned =>
                    UiText.Format(UiTextIds.GAME_GUILD_0321, alert.AttackerGuildName, alert.DefenderGuildName, LeylineName(alert.LeylineId)),
                GuildWarAlertKind.PursuerEnteredMap =>
                    UiText.Format(UiTextIds.GAME_GUILD_0275,alert.AttackerGuildName,SceneName(alert.SceneConfigId),alert.ChannelNo),
                // 追杀令播报口径:攻方帮 / actor 是追兵,守方帮 / target 是被追杀的目标。撕单时 RewardSilver 是目标拿走的那一半赏金。
                GuildWarAlertKind.BountyResolved => alert.BountyStatus switch
                {
                    GuildWarBountyStatus.Completed =>
                        UiText.Format(UiTextIds.GAME_GUILD_0322, alert.AttackerGuildName, alert.ActorName, alert.DefenderGuildName, alert.TargetName, alert.RewardSilver),
                    GuildWarBountyStatus.TornByTarget =>
                        UiText.Format(UiTextIds.GAME_GUILD_0323, alert.DefenderGuildName, alert.TargetName, alert.RewardSilver),
                    _ => UiText.Format(UiTextIds.GAME_GUILD_0276,alert.ActorName,alert.TargetName),
                },
                GuildWarAlertKind.BountyCounterKill =>
                    UiText.Format(UiTextIds.GAME_GUILD_0324, alert.DefenderGuildName, alert.TargetName, alert.AttackerGuildName, alert.ActorName, alert.CounterKills, alert.CounterKillTear),
                GuildWarAlertKind.StreakBounty => alert.RewardSilver > 0
                    ? UiText.Format(UiTextIds.GAME_GUILD_0277,alert.AttackerGuildName,alert.ActorName,alert.DefenderGuildName,alert.TargetName,alert.StreakCount,alert.RewardSilver)
                    : UiText.Format(UiTextIds.GAME_GUILD_0278,alert.AttackerGuildName,alert.ActorName,alert.StreakCount),
                GuildWarAlertKind.FeudChallenge =>
                    UiText.Format(UiTextIds.GAME_GUILD_0279,alert.AttackerGuildName),
                GuildWarAlertKind.FeudStarted =>
                    UiText.Format(UiTextIds.GAME_GUILD_0280,alert.AttackerGuildName,alert.DefenderGuildName),
                GuildWarAlertKind.FeudEnded =>
                    UiText.Format(UiTextIds.GAME_GUILD_0281,alert.AttackerGuildName,alert.IssuerWins,alert.TargetWins,alert.DefenderGuildName),
                _ => UiText.Get(UiTextIds.GAME_GUILD_0282),
            };
        }

        public static string DescribeError(TipInfoMessage tip)
        {
            if (tip == null || tip.Id == 0) return string.Empty;
            if (tip.Id == (uint)common_error.KFeatureUnavailable)
                return UiText.Get(UiTextIds.GAME_GUILD_0283);
            if (tip.Id == (uint)common_error.KServiceUnavailable)
                return UiText.Get(UiTextIds.GAME_GUILD_0284);
            if (tip.Id == (uint)common_error.KInvalidParameter)
                return UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0039);
            return (guild_error)tip.Id switch
            {
                guild_error.KGuildNotInGuild => UiText.Get(UiTextIds.GAME_GUILD_0285),
                guild_error.KGuildNoPermission => UiText.Get(UiTextIds.GAME_GUILD_0286),
                guild_error.KGuildWarNotOpen => UiText.Get(UiTextIds.GAME_GUILD_0287),
                guild_error.KGuildWarLevelTooLow => UiText.Get(UiTextIds.GAME_GUILD_0288),
                guild_error.KGuildWarSameGuild => UiText.Get(UiTextIds.GAME_GUILD_0289),
                guild_error.KGuildWarTargetPeaceMode => UiText.Get(UiTextIds.GAME_GUILD_0290),
                guild_error.KGuildWarSelfPeaceMode => UiText.Get(UiTextIds.GAME_GUILD_0291),
                guild_error.KGuildWarPeaceCooldown => UiText.Get(UiTextIds.GAME_GUILD_0292),
                guild_error.KGuildWarTargetProtected => UiText.Get(UiTextIds.GAME_GUILD_0293),
                guild_error.KGuildWarTargetInBattle => UiText.Get(UiTextIds.GAME_GUILD_0294),
                guild_error.KGuildWarSafeZone => UiText.Get(UiTextIds.GAME_GUILD_0296),
                guild_error.KGuildWarTeamSizeExceedsRoadLimit => UiText.Get(UiTextIds.GAME_GUILD_0298),
                guild_error.KGuildWarLeylineNotFound => UiText.Get(UiTextIds.GAME_GUILD_0299),
                guild_error.KGuildWarGarrisonFull => UiText.Get(UiTextIds.GAME_GUILD_0300),
                guild_error.KGuildWarGarrisonCooldown => UiText.Get(UiTextIds.GAME_GUILD_0301),
                guild_error.KGuildWarMilestoneLocked => UiText.Get(UiTextIds.GAME_GUILD_0302),
                guild_error.KGuildWarMilestoneClaimed => UiText.Get(UiTextIds.GAME_GUILD_0303),
                guild_error.KGuildWarDividendEmpty => UiText.Get(UiTextIds.GAME_GUILD_0304),
                guild_error.KGuildWarBountyInvalidTarget => UiText.Get(UiTextIds.GAME_GUILD_0305),
                guild_error.KGuildWarBountyAlreadyActive => UiText.Get(UiTextIds.GAME_GUILD_0306),
                guild_error.KGuildWarBountyLimit => UiText.Get(UiTextIds.GAME_GUILD_0307),
                guild_error.KGuildWarBountyNotFound => UiText.Get(UiTextIds.GAME_GUILD_0308),
                guild_error.KGuildWarTrackCooldown => UiText.Get(UiTextIds.GAME_GUILD_0309),
                guild_error.KGuildWarServiceBusy => UiText.Get(UiTextIds.GAME_GUILD_0310),
                guild_error.KGuildWarFeudCooldown => UiText.Get(UiTextIds.GAME_GUILD_0311),
                guild_error.KGuildWarFeudAlreadyActive => UiText.Get(UiTextIds.GAME_GUILD_0312),
                guild_error.KGuildWarFeudNotFound => UiText.Get(UiTextIds.GAME_GUILD_0313),
                guild_error.KGuildWarFeudInvalidTarget => UiText.Get(UiTextIds.GAME_GUILD_0314),
                // 上面没列的码(不在可挑战状态、队里有人不合格、职位不足、只有队长可以……)用提示码自带的文案;码表里也没有才报错误码。
                _ => UiText.FormatTip(tip.Id, tip.Parameters) ?? (TipFaults.IsFault(tip.Id)
                    ? UiText.Format(UiTextIds.GAME_GUILD_0315,tip.Id)
                    : UiText.Format(UiTextIds.GAME_GUILD_0316,tip.Id)),
            };
        }
    }
}
