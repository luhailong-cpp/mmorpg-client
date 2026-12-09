using System;
using System.Collections.Generic;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Team;
using MmorpgClient.Game.Team.Voice;
using MmorpgClient.Localization;
using MmorpgClient.Localization.Generated;
using MmorpgClient.Net;
using NUnit.Framework;
using Teampb;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    public sealed class TeamVoiceClientTests
    {
        private sealed class FakeTransport : IBattleTransport
        {
            public ulong PlayerId { get; set; } = 1001;
            public bool IsReady { get; set; } = true;
            public event Action Disconnected;
            public event Action<TeamSnapshotS2C> TeamSnapshotPushed;

            public readonly List<(uint msgId, IMessage req)> Calls = new();
            private readonly Queue<Action> _pending = new();
            public Func<uint, IMessage, (IMessage resp, string err)> Responder;

            public void RegisterNotify(uint messageId, Action<MessageContent> handler) { }
            public void SendOneWay(uint messageId, IMessage request) { }

            public void Call<TResp>(uint messageId, IMessage request, MessageParser<TResp> parser,
                Action<TResp> onResponse, Action<string> onError) where TResp : IMessage<TResp>
            {
                Calls.Add((messageId, request));
                if (Responder == null) return;
                var (resp, err) = Responder(messageId, request);
                if (err != null) _pending.Enqueue(() => onError(err));
                else if (resp != null) _pending.Enqueue(() => onResponse((TResp)resp));
            }

            public void Flush()
            {
                while (_pending.Count > 0) _pending.Dequeue().Invoke();
            }

            public void PushSnapshot(TeamView view, TeamChangeReason reason = TeamChangeReason.Unspecified)
            {
                TeamSnapshotPushed?.Invoke(new TeamSnapshotS2C { Team = view, Reason = reason });
            }

            public void TriggerDisconnect()
            {
                IsReady = false;
                Disconnected?.Invoke();
            }
        }

        private sealed class FakeVoiceChannel : ITeamVoiceChannel
        {
            private readonly List<string> _speakers = new();
            public TeamVoicePlatform Platform { get; set; } = TeamVoicePlatform.Livekit;
            public bool IsSupported { get; set; } = true;
            public TeamVoiceConnectionState ConnectionState { get; private set; } = TeamVoiceConnectionState.Disconnected;
            public bool IsMicMuted { get; private set; }
            public bool IsSpeakerMuted { get; private set; }
            public IReadOnlyList<string> ActiveSpeakerIds => _speakers;

            public string PreparedLoginCode = string.Empty;
            public bool DeferJoinCompletion;
            public TeamVoiceJoinRequest LastJoinRequest { get; private set; }
            public int LeaveCount { get; private set; }
            public Action<TeamVoiceOpResult> PendingJoinCallback { get; private set; }

            public event Action<TeamVoiceConnectionState, string> ConnectionStateChanged;
            public event Action<IReadOnlyList<string>> ActiveSpeakersChanged;

            public void PrepareJoinMetadata(Action<string> onLoginCodeReady, Action<string> onFailed)
            {
                onLoginCodeReady?.Invoke(PreparedLoginCode);
            }

            public void Join(TeamVoiceJoinRequest request, Action<TeamVoiceOpResult> onCompleted)
            {
                LastJoinRequest = request;
                IsMicMuted = request.StartMicMuted;
                IsSpeakerMuted = request.StartSpeakerMuted;
                ConnectionState = TeamVoiceConnectionState.Connecting;
                if (DeferJoinCompletion)
                {
                    PendingJoinCallback = onCompleted;
                    return;
                }
                ConnectionState = TeamVoiceConnectionState.Connected;
                onCompleted?.Invoke(TeamVoiceOpResult.Ok());
            }

            public void CompletePendingJoin(TeamVoiceOpResult result)
            {
                var cb = PendingJoinCallback;
                PendingJoinCallback = null;
                ConnectionState = result.Succeeded ? TeamVoiceConnectionState.Connected : TeamVoiceConnectionState.Failed;
                cb?.Invoke(result);
            }

            public void Leave()
            {
                LeaveCount++;
                ConnectionState = TeamVoiceConnectionState.Disconnected;
                _speakers.Clear();
            }

            public void SetMicMuted(bool muted) => IsMicMuted = muted;
            public void SetSpeakerMuted(bool muted) => IsSpeakerMuted = muted;
            public void Dispose() { }

            public void EmitSpeakers(params string[] ids)
            {
                _speakers.Clear();
                _speakers.AddRange(ids);
                ActiveSpeakersChanged?.Invoke(_speakers);
            }

            public void EmitInterrupted(string reason)
            {
                ConnectionState = TeamVoiceConnectionState.Failed;
                ConnectionStateChanged?.Invoke(TeamVoiceConnectionState.Failed, reason);
            }
        }

        private static (TeamClient team, FakeTransport net, object conn) CreateLoadedTeam(ulong teamId, ulong epoch, bool voiceSupported)
        {
            var net = new FakeTransport { PlayerId = 1001, IsReady = true };
            var conn = new object();
            float now = 10f;
            var team = new TeamClient(
                net,
                () => conn,
                h => net.TeamSnapshotPushed += h,
                h => net.TeamSnapshotPushed -= h,
                () => now);

            net.Responder = (msgId, _) =>
            {
                if (msgId == MessageIds.GetMyTeam)
                {
                    return (new TeamResponse
                    {
                        Team = new TeamView
                        {
                            TeamId = teamId,
                            LeaderId = 1001,
                            Capacity = 5,
                            Version = 1,
                            MembershipEpoch = epoch,
                            VoiceSupported = voiceSupported,
                            Members = { new TeamMemberView { PlayerId = 1001, IsLeader = true, IsOnline = true, JoinSeq = 1 } }
                        }
                    }, null);
                }
                if (msgId == MessageIds.ListMyInvites)
                    return (new ListMyInvitesResponse(), null);
                return (null, null);
            };
            team.DrainQueued(true);
            net.Flush();
            return (team, net, conn);
        }

        [Test]
        public void EntryHiddenAndJoinBlocked_WhenServerVoiceDisabledOrNullChannel()
        {
            var (team, net, conn) = CreateLoadedTeam(teamId: 500, epoch: 3, voiceSupported: false);
            var ch = new FakeVoiceChannel { IsSupported = true };
            using var voice = new TeamVoiceClient(team, net, ch, () => conn);

            Assert.That(voice.CanShowEntry, Is.False);
            Assert.That(voice.JoinVoice(), Is.False);

            // 服务端开启但通道为 NullTeamVoiceChannel（首审未开 SDK 宏）同样隐藏。
            var (team2, net2, conn2) = CreateLoadedTeam(teamId: 500, epoch: 3, voiceSupported: true);
            using var nullVoice = new TeamVoiceClient(team2, net2, NullTeamVoiceChannel.Instance, () => conn2);
            Assert.That(nullVoice.CanShowEntry, Is.False);
            Assert.That(nullVoice.JoinVoice(), Is.False);
            team.Dispose();
            team2.Dispose();
        }

        [Test]
        public void LiveKitJoin_RoutesTokenSpeakingMuteAndAutoLeavesOnKickOrDisband()
        {
            var (team, net, conn) = CreateLoadedTeam(teamId: 888, epoch: 4, voiceSupported: true);
            var ch = new FakeVoiceChannel { Platform = TeamVoicePlatform.Livekit, IsSupported = true };
            using var voice = new TeamVoiceClient(team, net, ch, () => conn);

            Assert.That(voice.CanShowEntry, Is.True);
            net.Responder = (msgId, req) =>
            {
                if (msgId == MessageIds.RequestTeamVoiceToken)
                {
                    var r = (RequestTeamVoiceTokenRequest)req;
                    Assert.That(r.ExpectedTeamId, Is.EqualTo(888ul));
                    Assert.That(r.Platform, Is.EqualTo(TeamVoicePlatform.Livekit));
                    return (new RequestTeamVoiceTokenResponse
                    {
                        Platform = TeamVoicePlatform.Livekit,
                        TeamId = 888,
                        MembershipEpoch = 4,
                        ExpireAtMs = 1_760_000_600_000,
                        Livekit = new TeamVoiceLiveKitCredentials
                        {
                            ServerUrl = "wss://voice.example.com",
                            RoomName = "tv_888_abc",
                            ParticipantIdentity = "p_1001",
                            AccessToken = "jwt-token-value",
                        }
                    }, null);
                }
                return (null, null);
            };

            Assert.That(voice.JoinVoice(), Is.True);
            net.Flush();

            Assert.That(voice.IsConnected, Is.True);
            Assert.That(ch.LastJoinRequest.LiveKitServerUrl, Is.EqualTo("wss://voice.example.com"));
            Assert.That(ch.LastJoinRequest.LiveKitAccessToken, Is.EqualTo("jwt-token-value"));

            // 说话指示解析 "p_2002" -> playerId 2002。
            ch.EmitSpeakers("p_2002", "p_1001");
            Assert.That(voice.IsPlayerSpeaking(2002), Is.True);
            Assert.That(voice.IsPlayerSpeaking(1001), Is.True);
            Assert.That(voice.IsPlayerSpeaking(9999), Is.False);

            // 静音与后台防热麦自动闭麦。
            voice.HandleApplicationPause(true);
            Assert.That(ch.IsMicMuted, Is.True);
            voice.HandleApplicationPause(false);
            Assert.That(ch.IsMicMuted, Is.False);
            voice.ToggleMicMuted();
            voice.ToggleSpeakerMuted();
            Assert.That(ch.IsMicMuted, Is.True);
            Assert.That(ch.IsSpeakerMuted, Is.True);

            // 被踢/离队推送空队伍快照 -> 立即强制退房。
            net.PushSnapshot(new TeamView { TeamId = 0, MembershipEpoch = 5 }, TeamChangeReason.MemberKicked);
            Assert.That(voice.IsActive, Is.False);
            Assert.That(ch.LeaveCount, Is.EqualTo(1));
            team.Dispose();
        }

        [Test]
        public void WechatMinigameFlow_SendsOneShotLoginCodeAndPassesVoIPSignature()
        {
            var (team, net, conn) = CreateLoadedTeam(teamId: 901, epoch: 2, voiceSupported: true);
            var ch = new FakeVoiceChannel
            {
                Platform = TeamVoicePlatform.WechatMinigame,
                IsSupported = true,
                PreparedLoginCode = "wx-oneshot-code-77"
            };
            using var voice = new TeamVoiceClient(team, net, ch, () => conn);

            string seenCode = null;
            net.Responder = (msgId, req) =>
            {
                if (msgId == MessageIds.RequestTeamVoiceToken)
                {
                    var r = (RequestTeamVoiceTokenRequest)req;
                    seenCode = r.MinigameLoginCode;
                    return (new RequestTeamVoiceTokenResponse
                    {
                        Platform = TeamVoicePlatform.WechatMinigame,
                        TeamId = 901,
                        MembershipEpoch = 2,
                        Wechat = new TeamVoiceWechatCredentials
                        {
                            GroupId = "tv_901_deadbeef",
                            NonceStr = "nonce123",
                            TimeStamp = 1760000000,
                            Signature = "sig-hex-value"
                        }
                    }, null);
                }
                return (null, null);
            };

            Assert.That(voice.JoinVoice(), Is.True);
            net.Flush();

            Assert.That(seenCode, Is.EqualTo("wx-oneshot-code-77"));
            Assert.That(voice.IsConnected, Is.True);
            Assert.That(ch.LastJoinRequest.WechatGroupId, Is.EqualTo("tv_901_deadbeef"));
            Assert.That(ch.LastJoinRequest.WechatSignature, Is.EqualTo("sig-hex-value"));
            team.Dispose();
        }

        [Test]
        public void LateJoinCompletionAfterTeamSwitch_CompensatesWithImmediateLeave()
        {
            var (team, net, conn) = CreateLoadedTeam(teamId: 300, epoch: 1, voiceSupported: true);
            var ch = new FakeVoiceChannel
            {
                Platform = TeamVoicePlatform.DouyinMinigame,
                IsSupported = true,
                DeferJoinCompletion = true
            };
            using var voice = new TeamVoiceClient(team, net, ch, () => conn);

            net.Responder = (msgId, _) =>
            {
                if (msgId == MessageIds.RequestTeamVoiceToken)
                {
                    return (new RequestTeamVoiceTokenResponse
                    {
                        Platform = TeamVoicePlatform.DouyinMinigame,
                        TeamId = 300,
                        MembershipEpoch = 1,
                        Douyin = new TeamVoiceDouyinCredentials
                        {
                            AppId = "65ab12cd34ef567890abcdef",
                            ChannelId = "tv_300_abc",
                            UserId = "p_1001",
                            Token = "001token"
                        }
                    }, null);
                }
                return (null, null);
            };

            Assert.That(voice.JoinVoice(), Is.True);
            net.Flush();
            Assert.That(ch.PendingJoinCallback, Is.Not.Null);

            // 进房在途期间玩家换了新队（epoch 递增）。
            net.PushSnapshot(new TeamView
            {
                TeamId = 301,
                LeaderId = 1001,
                Capacity = 5,
                Version = 1,
                MembershipEpoch = 2,
                VoiceSupported = true,
                Members = { new TeamMemberView { PlayerId = 1001, IsLeader = true, IsOnline = true, JoinSeq = 1 } }
            }, TeamChangeReason.Created);
            int leavesAfterSwitch = ch.LeaveCount;
            Assert.That(leavesAfterSwitch, Is.EqualTo(1));

            // 迟到的旧队进房成功回调抵达 -> 必须立刻补发 Leave 防串房。
            ch.CompletePendingJoin(TeamVoiceOpResult.Ok());
            Assert.That(voice.IsConnected, Is.False);
            Assert.That(ch.LeaveCount, Is.EqualTo(leavesAfterSwitch + 1));
            team.Dispose();
        }

        [Test]
        public void VoiceStringsSwitchBetweenZhCnAndEnWithZeroCjkLeakInEnglish()
        {
            string prevLang = UiText.CurrentLanguage;
            try
            {
                UiText.DefaultStore.LoadPack(new LocalePack { LanguageCode = "en" });
                Assert.That(TeamVoiceStrings.IsEnglish, Is.True);
                string[] english =
                {
                    TeamVoiceStrings.JoinVoice,
                    TeamVoiceStrings.LeaveVoice,
                    TeamVoiceStrings.Connecting,
                    TeamVoiceStrings.MicOn,
                    TeamVoiceStrings.MicMuted,
                    TeamVoiceStrings.SpeakerOn,
                    TeamVoiceStrings.SpeakerMuted,
                    TeamVoiceStrings.SpeakingTag,
                    TeamVoiceStrings.Preparing,
                    TeamVoiceStrings.RequestingToken,
                    TeamVoiceStrings.Connected,
                    TeamVoiceStrings.TeamChangedLeft,
                    TeamVoiceStrings.DisconnectedLeft,
                    TeamVoiceStrings.ChannelDisconnected,
                    TeamVoiceStrings.MismatchedTeam,
                    TeamVoiceStrings.PrepareFailed("denied"),
                    TeamVoiceStrings.JoinFailed("timeout"),
                    TeamVoiceStrings.TokenFailed("offline"),
                    TeamVoiceStrings.Interrupted("network"),
                    TeamVoiceStrings.FormatServerTip((uint)common_error.KFeatureUnavailable),
                    TeamVoiceStrings.FormatServerTip((uint)team_error.KTeamHasNotTeamId),
                };
                foreach (string s in english)
                {
                    Assert.That(string.IsNullOrWhiteSpace(s), Is.False);
                    foreach (char c in s)
                        Assert.That(c >= 0x4E00 && c <= 0x9FFF, Is.False, "Unexpected CJK char in English voice text: " + s);
                }

                UiText.DefaultStore.LoadPack(new LocalePack { LanguageCode = "zh_cn" });
                Assert.That(TeamVoiceStrings.IsEnglish, Is.False);
                Assert.That(TeamVoiceStrings.JoinVoice, Is.EqualTo("开启语音"));
            }
            finally
            {
                UiText.DefaultStore.LoadPack(new LocalePack { LanguageCode = string.IsNullOrWhiteSpace(prevLang) ? "zh_cn" : prevLang });
            }
        }
    }
}
