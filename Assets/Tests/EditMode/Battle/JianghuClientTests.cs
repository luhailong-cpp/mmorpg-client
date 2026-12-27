using System;
using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Jianghu;
using MmorpgClient.Localization;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Battle
{
    public sealed class JianghuClientTests
    {
        private sealed class FakeTransport : IBattleTransport
        {
            public ulong PlayerId { get; set; } = 8001;
            public bool IsReady { get; set; } = true;
            public event Action Disconnected;

            public readonly List<(uint msgId, IMessage req)> Calls = new();
            private readonly Queue<Action> _pending = new();
            private readonly Dictionary<uint, Action<MessageContent>> _notifies = new();
            public Func<uint, IMessage, (IMessage resp, string err)> Responder;

            public void RegisterNotify(uint messageId, Action<MessageContent> handler)
                => _notifies[messageId] = handler;

            public void SendOneWay(uint messageId, IMessage request) { }

            public void Call<TResp>(uint messageId, IMessage request, MessageParser<TResp> parser,
                Action<TResp> onResponse, Action<string> onError) where TResp : IMessage<TResp>
            {
                Calls.Add((messageId, request));
                var (resp, err) = Responder(messageId, request);
                if (err != null) _pending.Enqueue(() => onError(err));
                else _pending.Enqueue(() => onResponse((TResp)resp));
            }

            public void Flush()
            {
                while (_pending.Count > 0) _pending.Dequeue().Invoke();
            }

            public void Push(uint messageId, IMessage payload)
            {
                if (_notifies.TryGetValue(messageId, out var handler))
                {
                    handler(new MessageContent
                    {
                        MessageId = messageId,
                        SerializedMessage = payload.ToByteString(),
                    });
                }
            }

            public void TriggerDisconnect()
            {
                IsReady = false;
                Disconnected?.Invoke();
            }
        }

        [Test]
        public void ProfileAndCompliantWording_MonotonicCountdownAndZeroBannedTerms()
        {
            var net = new FakeTransport();
            float now = 10f;
            object conn = new object();
            using var client = new JianghuClient(net, () => conn, () => now);

            net.Responder = (msgId, _) =>
            {
                if (msgId == SceneJianghuClientPlayerRpc.GetJianghuProfileMessageId)
                {
                    return (new global::GetJianghuProfileResponse
                    {
                        Profile = new global::JianghuProfileView
                        {
                            ServerTimeMs = 1790000000000UL,
                            HasActiveDefeatMark = true,
                            DefeatMarkExpiresAtMs = 1790000120000UL, // +120s
                            DefeatMarkWinnerId = 9001,
                            DefeatMarkWinnerName = "青云剑修",
                            SilverBalance = 2500,
                            GoldWritItemCount = 2,
                            ClearCharmItemCount = 1,
                            SilverWritCost = 500,
                            SilverClearCost = 1000,
                        },
                    }, null);
                }
                throw new InvalidOperationException("unexpected msg " + msgId);
            };

            client.RequestProfile(true);
            net.Flush();

            Assert.That(client.Profile, Is.Not.Null);
            Assert.That(JianghuModels.FormatDefeatMark(client.Profile), Is.EqualTo("惜败于 青云剑修"));
            Assert.That(JianghuModels.RemainingSeconds(client.Profile.DefeatMarkExpiresAtMs, client.EstimatedServerNowMs), Is.EqualTo(120u));

            now += 45f;
            Assert.That(JianghuModels.RemainingSeconds(client.Profile.DefeatMarkExpiresAtMs, client.EstimatedServerNowMs), Is.EqualTo(75u));
            Assert.That(JianghuModels.FormatMinutesSeconds(75u), Is.EqualTo("01:15"));

            // Ensure all localized messages adhere strictly to soft wuxia compliance.
            string[] banned = { "杀人", "强杀", "监狱", "认怂" };
            for (uint tip = 40000; tip <= 40014; tip++)
            {
                string text = JianghuModels.DescribeTip(tip);
                foreach (string word in banned)
                    Assert.That(text.Contains(word), Is.False, $"Tip {tip} contained banned term {word}");
            }
            foreach (string code in new[] { "matched", "declined", "expired", "member_declined", "team_changed" })
            {
                string text = JianghuModels.FormatStatusReason(code);
                foreach (string word in banned)
                    Assert.That(text.Contains(word), Is.False, $"Reason {code} contained banned term {word}");
            }
        }

        [Test]
        public void ClearDefeatMark_RetriesOnceWithSameKeyOnTimeout_ThenAppliesProfileAndBag()
        {
            var net = new FakeTransport();
            float now = 100f;
            object conn = new object();
            using var client = new JianghuClient(net, () => conn, () => now);

            int clearAttempts = 0;
            global::BagInfo receivedBag = null;
            client.BagReceived += b => receivedBag = b;

            net.Responder = (msgId, req) =>
            {
                if (msgId == SceneJianghuClientPlayerRpc.GetJianghuProfileMessageId)
                {
                    return (new global::GetJianghuProfileResponse
                    {
                        Profile = new global::JianghuProfileView
                        {
                            ServerTimeMs = 1790000000000UL,
                            HasActiveDefeatMark = true,
                            DefeatMarkExpiresAtMs = 1790001800000UL,
                            ClearCharmItemCount = 1,
                        },
                    }, null);
                }
                if (msgId == SceneJianghuClientPlayerRpc.ClearJianghuDefeatMarkMessageId)
                {
                    clearAttempts++;
                    if (clearAttempts == 1)
                        return (null, OutstandingCalls.TimeoutDetail);
                    return (new global::ClearJianghuDefeatMarkResponse
                    {
                        Profile = new global::JianghuProfileView
                        {
                            ServerTimeMs = 1790000005000UL,
                            HasActiveDefeatMark = false,
                            HasActiveClearBadge = true,
                            ClearBadgeExpiresAtMs = 1790001805000UL,
                            ClearCharmItemCount = 0,
                        },
                        Bag = new global::BagInfo(),
                        Replayed = false,
                    }, null);
                }
                throw new InvalidOperationException("unexpected msg " + msgId);
            };

            client.RequestProfile(true);
            net.Flush();

            bool? ok = null;
            Assert.That(client.ClearDefeatMark(global::JianghuClearMarkMode.ItemCharm, r => ok = r), Is.True);
            net.Flush();

            Assert.That(clearAttempts, Is.EqualTo(2));
            var req1 = (global::ClearJianghuDefeatMarkRequest)net.Calls[1].req;
            var req2 = (global::ClearJianghuDefeatMarkRequest)net.Calls[2].req;
            Assert.That(req1.ClientRequestId, Is.Not.EqualTo(0UL));
            Assert.That(req2.ClientRequestId, Is.EqualTo(req1.ClientRequestId));
            Assert.That(ok, Is.True);
            Assert.That(client.Profile.HasActiveDefeatMark, Is.False);
            Assert.That(client.Profile.HasActiveClearBadge, Is.True);
            Assert.That(receivedBag, Is.Not.Null);
            Assert.That(client.RequiresReconnect, Is.False);
        }

        [Test]
        public void ClearDefeatMark_SecondTimeout_SetsRequiresReconnectFence()
        {
            var net = new FakeTransport();
            float now = 100f;
            using var client = new JianghuClient(net, () => net, () => now);

            net.Responder = (msgId, _) => (null, OutstandingCalls.TimeoutDetail);
            bool? ok = null;
            Assert.That(client.ClearDefeatMark(global::JianghuClearMarkMode.Silver, r => ok = r), Is.True);
            net.Flush();

            Assert.That(ok, Is.False);
            Assert.That(client.RequiresReconnect, Is.True);
            Assert.That(client.StatusIsError, Is.True);
            // Subsequent clear attempt blocked until reconnect.
            now += 2f;
            Assert.That(client.ClearDefeatMark(global::JianghuClearMarkMode.Silver), Is.False);
        }

        [Test]
        public void IncomingPushInvite_SquadConfirm_AndStatusMatchedFlow()
        {
            var net = new FakeTransport { PlayerId = 8002 };
            float now = 50f;
            using var client = new JianghuClient(net, () => net, () => now);

            global::Match.JianghuDuelInviteView popped = null;
            ulong matchedBattle = 0;
            client.InvitePopupArrived += inv => popped = inv;
            client.DuelMatched += id => matchedBattle = id;

            var invite = new global::Match.JianghuDuelInviteView
            {
                DuelInviteId = 55001,
                WritTier = global::Match.JianghuWritTier.GoldItem,
                TeamSize = 3,
                State = global::Match.JianghuDuelInviteState.AwaitingTargetTeam,
                ChallengerCaptainId = 7001,
                ChallengerCaptainName = "赤焰堂主",
                TargetCaptainId = 8001,
                TargetCaptainName = "碧落道人",
                ServerTimeMs = 1790000000000UL,
                ConfirmDeadlineMs = 1790000030000UL,
            };
            invite.TargetMembers.Add(new global::Match.JianghuDuelMemberView { PlayerId = 8001, Name = "碧落道人", Confirmed = true });
            invite.TargetMembers.Add(new global::Match.JianghuDuelMemberView { PlayerId = 8002, Name = "清风客", Confirmed = false });
            invite.TargetMembers.Add(new global::Match.JianghuDuelMemberView { PlayerId = 8003, Name = "沧浪子", Confirmed = false });

            net.Push(MatchServiceRpc.NotifyJianghuDuelInviteMessageId, new global::Match.JianghuDuelInviteS2C { Invite = invite });

            Assert.That(popped, Is.Not.Null);
            Assert.That(client.PendingActionInvite, Is.Not.Null);
            Assert.That(JianghuModels.InviteNeedsMyAction(client.PendingActionInvite, 8002),
                Is.EqualTo(JianghuInviteActionKind.MemberConfirm));

            // Confirm membership
            net.Responder = (msgId, req) =>
            {
                if (msgId == MatchServiceRpc.ConfirmJianghuDuelMemberMessageId)
                {
                    var confirmed = invite.Clone();
                    confirmed.TargetMembers[1].Confirmed = true;
                    return (new global::Match.ConfirmJianghuDuelMemberResponse { Invite = confirmed }, null);
                }
                if (msgId == SceneJianghuClientPlayerRpc.GetJianghuProfileMessageId)
                    return (new global::GetJianghuProfileResponse { Profile = new global::JianghuProfileView() }, null);
                throw new InvalidOperationException("unexpected msg " + msgId);
            };

            Assert.That(client.ConfirmTeamMember(55001, true), Is.True);
            net.Flush();
            Assert.That(client.PendingActionInvite, Is.Null);

            // Receive matched status push
            var matched = invite.Clone();
            matched.State = global::Match.JianghuDuelInviteState.Matched;
            matched.BattleId = 998877;
            net.Push(MatchServiceRpc.NotifyJianghuDuelStatusMessageId, new global::Match.JianghuDuelStatusS2C
            {
                Invite = matched,
                ReasonCode = "matched",
            });
            net.Flush();

            Assert.That(matchedBattle, Is.EqualTo(998877UL));
            Assert.That(client.ActiveInvites.Count, Is.EqualTo(0));
        }

        [Test]
        public void GrudgeListStreakBadge_DismissAndGuildWall_WorkAndFenceOnDisconnect()
        {
            var net = new FakeTransport { PlayerId = 8001 };
            float now = 10f;
            object conn = new object();
            using var client = new JianghuClient(net, () => conn, () => now);

            net.Responder = (msgId, req) =>
            {
                if (msgId == MatchServiceRpc.ListJianghuGrudgesMessageId)
                {
                    var resp = new global::Match.ListJianghuGrudgesResponse { ServerTimeMs = 1790000000000UL };
                    resp.Grudges.Add(new global::Match.JianghuGrudgeEntry
                    {
                        PeerPlayerId = 9001,
                        PeerName = "青云剑修",
                        Wins = 4,
                        Losses = 1,
                        WinStreak = 3,
                        PeerOnline = true,
                    });
                    resp.Grudges.Add(new global::Match.JianghuGrudgeEntry
                    {
                        PeerPlayerId = 9002,
                        PeerName = "紫电真人",
                        Wins = 0,
                        Losses = 2,
                        LoseStreak = 2,
                        PeerOnline = false,
                    });
                    return (resp, null);
                }
                if (msgId == MatchServiceRpc.DismissJianghuGrudgeMessageId)
                    return (new global::Match.DismissJianghuGrudgeResponse(), null);
                if (msgId == GuildServiceRpc.GetGuildJianghuGrudgeWallMessageId)
                {
                    var wall = new global::Guildpb.GetGuildJianghuGrudgeWallResponse { GuildId = 601 };
                    wall.Rivals.Add(new global::Guildpb.GuildJianghuRivalSummaryView
                    {
                        RivalGuildId = 602,
                        RivalGuildName = "苍穹宗",
                        Wins = 2,
                        Losses = 1,
                    });
                    return (wall, null);
                }
                throw new InvalidOperationException("unexpected msg " + msgId);
            };

            client.RequestGrudges(true);
            client.RequestGuildWall(true);
            net.Flush();

            Assert.That(client.Grudges.Count, Is.EqualTo(2));
            Assert.That(JianghuModels.FormatStreakBadge(client.Grudges[0].WinStreak, client.Grudges[0].LoseStreak), Is.EqualTo("宿敌连胜 ×3"));
            Assert.That(JianghuModels.FormatStreakBadge(client.Grudges[1].WinStreak, client.Grudges[1].LoseStreak), Is.EqualTo("待雪耻"));
            Assert.That(client.GuildWall.Rivals.Count, Is.EqualTo(1));

            Assert.That(client.DismissGrudge(9001), Is.True);
            net.Flush();
            Assert.That(client.Grudges.Count, Is.EqualTo(1));
            Assert.That(client.Grudges[0].PeerPlayerId, Is.EqualTo(9002UL));

            // In-flight request dropped when disconnected before flush.
            now += 2f;
            client.RequestGrudges(true);
            net.TriggerDisconnect();
            net.Flush();
            Assert.That(client.Grudges.Count, Is.EqualTo(0));
            Assert.That(client.GuildWall, Is.Null);
        }

        [Test]
        public void RefuseStrangers_FollowsTheServersAnswer_AndARefusalKeepsTheOldSetting()
        {
            var net = new FakeTransport();
            float now = 10f;
            using var client = new JianghuClient(net, () => net, () => now);
            net.Responder = (_, req) => (new global::SetJianghuRefuseStrangersResponse
            {
                Profile = new global::JianghuProfileView
                {
                    DuelRefuseStrangers = ((global::SetJianghuRefuseStrangersRequest)req).RefuseStrangers,
                },
            }, null);

            bool? ok = null;
            Assert.That(client.SetRefuseStrangers(true, r => ok = r), Is.True);
            Assert.That(client.Profile, Is.Null, "没有回包之前不先显示成已开启");
            net.Flush();
            Assert.That(ok, Is.True);
            Assert.That(client.Profile.DuelRefuseStrangers, Is.True);

            Assert.That(client.SetRefuseStrangers(false), Is.False, "连点");
            Assert.That(client.Status, Is.EqualTo(JianghuClient.TooFastMessage));
            Assert.That(net.Calls.Count, Is.EqualTo(1));

            now += 1f;
            net.Responder = (_, req) => (new global::SetJianghuRefuseStrangersResponse
            {
                ErrorMessage = new global::TipInfoMessage { Id = (uint)global::jianghu_error.KJianghuServiceBusy },
            }, null);
            Assert.That(client.SetRefuseStrangers(false, r => ok = r), Is.True);
            net.Flush();
            Assert.That(ok, Is.False);
            Assert.That(client.LastErrorTipId, Is.EqualTo((uint)global::jianghu_error.KJianghuServiceBusy));
            Assert.That(client.Profile.DuelRefuseStrangers, Is.True);
        }

        [Test]
        public void CreateInvite_RejectsBadTargetsWithoutAsking_AndDropsEmptySeats()
        {
            var net = new FakeTransport { PlayerId = 8001 };
            float now = 10f;
            using var client = new JianghuClient(net, () => net, () => now);
            const global::Match.JianghuWritTier silver = global::Match.JianghuWritTier.Silver;

            bool? ok = null;
            Assert.That(client.CreateDuelInvite(0, silver, completed: r => ok = r), Is.False);
            Assert.That(ok, Is.False);
            Assert.That(client.CreateDuelInvite(8001, silver), Is.False, "不能向自己下战书");
            Assert.That(client.CreateDuelInvite(9001, global::Match.JianghuWritTier.Unspecified), Is.False);
            Assert.That(client.LastErrorTipId, Is.EqualTo((uint)global::common_error.KInvalidParameter));
            Assert.That(net.Calls, Is.Empty);

            net.Responder = (_, req) => (new global::Match.CreateJianghuDuelInviteResponse
            {
                Invite = Invite(55001, global::Match.JianghuDuelInviteState.AwaitingChallengerTeam),
            }, null);
            Assert.That(client.CreateDuelInvite(9001, silver, new ulong[] { 8001, 0, 8003 },
                new ulong[] { 0, 9001, 9002 }, r => ok = r), Is.True);
            net.Flush();
            var sent = (global::Match.CreateJianghuDuelInviteRequest)net.Calls[0].req;
            Assert.That(sent.ChallengerMemberIds.ToArray(), Is.EqualTo(new ulong[] { 8001, 8003 }));
            Assert.That(sent.TargetMemberIds.ToArray(), Is.EqualTo(new ulong[] { 9001, 9002 }));
            Assert.That(ok, Is.True);
            Assert.That(client.ActiveInvites.Single().DuelInviteId, Is.EqualTo(55001UL));
            Assert.That(client.Status, Is.EqualTo(UiText.Get(UiTextIds.GAME_JIANGHU_0018)));

            now += 1f;
            net.Responder = (_, req) => (new global::Match.CreateJianghuDuelInviteResponse
            {
                ErrorMessage = new global::TipInfoMessage { Id = (uint)global::jianghu_error.KJianghuSameTargetCooldown },
            }, null);
            Assert.That(client.CreateDuelInvite(9001, silver, completed: r => ok = r), Is.True);
            net.Flush();
            Assert.That(ok, Is.False);
            Assert.That(client.LastErrorTipId, Is.EqualTo((uint)global::jianghu_error.KJianghuSameTargetCooldown));
            Assert.That(client.ActiveInvites.Count, Is.EqualTo(1));
        }

        [Test]
        public void RespondInvite_KeepsItWhenTheAnswerMayBeLost_AndRemovesItOnceSettled()
        {
            var net = new FakeTransport { PlayerId = 8001 };
            float now = 10f;
            using var client = new JianghuClient(net, () => net, () => now);
            bool Answer(ulong id, bool accept, global::Match.RespondJianghuDuelInviteResponse reply, string error = null)
            {
                now += 1f;
                bool? ok = null;
                net.Responder = (_, req) => (reply, error);
                Assert.That(client.RespondDuelInvite(id, accept, r => ok = r), Is.True);
                net.Flush();
                return ok.Value;
            }

            PushInvite(net, Invite(55001, global::Match.JianghuDuelInviteState.PendingTarget));
            Assert.That(Answer(55001, true, null, OutstandingCalls.TimeoutDetail), Is.False);
            Assert.That(client.PendingActionInvite?.DuelInviteId, Is.EqualTo(55001UL), "结果不明，还能再答一次");

            const uint expired = (uint)global::jianghu_error.KJianghuInvitePendingOrExpired;
            Assert.That(Answer(55001, true, new global::Match.RespondJianghuDuelInviteResponse
            {
                ErrorMessage = new global::TipInfoMessage { Id = expired },
            }), Is.False);
            Assert.That(client.LastErrorTipId, Is.EqualTo(expired));
            Assert.That(client.ActiveInvites, Is.Empty, "服务端说已处理或过期，不再留着问");

            PushInvite(net, Invite(55002, global::Match.JianghuDuelInviteState.PendingTarget));
            Assert.That(Answer(55002, false, new global::Match.RespondJianghuDuelInviteResponse
            {
                Invite = Invite(55002, global::Match.JianghuDuelInviteState.Declined),
            }), Is.True);
            Assert.That(client.ActiveInvites, Is.Empty);

            PushInvite(net, Invite(55003, global::Match.JianghuDuelInviteState.PendingTarget));
            var waiting = Invite(55003, global::Match.JianghuDuelInviteState.AwaitingTargetTeam);
            waiting.TargetMembers.Add(new global::Match.JianghuDuelMemberView { PlayerId = 8001, Confirmed = true });
            waiting.TargetMembers.Add(new global::Match.JianghuDuelMemberView { PlayerId = 8002 });
            Assert.That(Answer(55003, true, new global::Match.RespondJianghuDuelInviteResponse { Invite = waiting }), Is.True);
            Assert.That(client.ActiveInvites.Count, Is.EqualTo(1));
            Assert.That(client.PendingActionInvite, Is.Null, "队长已经应战，剩下的等队员");

            net.Push(MatchServiceRpc.NotifyJianghuDuelStatusMessageId, new global::Match.JianghuDuelStatusS2C
            {
                Invite = Invite(55003, global::Match.JianghuDuelInviteState.Aborted),
                ReasonCode = "team_changed",
            });
            Assert.That(client.ActiveInvites, Is.Empty);
            Assert.That(client.Status, Is.EqualTo(JianghuModels.FormatStatusReason("team_changed")));
        }

        [Test]
        public void LaterOnSeveralInvites_NoneComesBackUntilTheServerAsksAgain()
        {
            var net = new FakeTransport { PlayerId = 8001 };
            float now = 10f;
            using var client = new JianghuClient(net, () => net, () => now);
            var asCaptain = Invite(55001, global::Match.JianghuDuelInviteState.PendingTarget);
            var asMember = Invite(55002, global::Match.JianghuDuelInviteState.AwaitingChallengerTeam);
            asMember.TargetCaptainId = 9001;
            asMember.ChallengerMembers.Add(new global::Match.JianghuDuelMemberView { PlayerId = 8001 });
            PushInvite(net, asCaptain);
            PushInvite(net, asMember);

            ulong first = client.PendingActionInvite.DuelInviteId;
            client.SuppressPopupFor(first);
            Assert.That(client.PendingActionInvite, Is.Not.Null, "另一张还等着答复");
            Assert.That(client.PendingActionInvite.DuelInviteId, Is.Not.EqualTo(first));
            client.SuppressPopupFor(client.PendingActionInvite.DuelInviteId);
            Assert.That(client.PendingActionInvite, Is.Null, "两张都点了稍后，不能来回弹");

            PushInvite(net, asCaptain);
            Assert.That(client.PendingActionInvite?.DuelInviteId, Is.EqualTo(55001UL));
            now += 31f;
            Assert.That(client.PendingActionInvite, Is.Null, "过了时限就不再问");
        }

        [Test]
        public void Writes_AreRefusedInBattle_AndWhileAnotherIsOnTheWay()
        {
            var net = new FakeTransport();
            float now = 10f;
            using var client = new JianghuClient(net, () => net, () => now);
            var writes = new Func<Action<bool>, bool>[]
            {
                done => client.SetRefuseStrangers(true, done),
                done => client.ClearDefeatMark(global::JianghuClearMarkMode.Silver, done),
                done => client.CreateDuelInvite(9001, global::Match.JianghuWritTier.Silver, completed: done),
                done => client.ConfirmTeamMember(55001, true, done),
                done => client.RespondDuelInvite(55001, true, done),
                done => client.DismissGrudge(9001, done),
            };

            client.InBattle = true;
            foreach (var write in writes)
            {
                bool? ok = null;
                Assert.That(write(r => ok = r), Is.False);
                Assert.That(ok, Is.False);
                Assert.That(client.Status, Is.EqualTo(UiText.Get(UiTextIds.GAME_JIANGHU_0037)));
            }
            Assert.That(net.Calls, Is.Empty);

            client.InBattle = false;
            net.Responder = (_, req) => (new global::SetJianghuRefuseStrangersResponse(), null);
            Assert.That(writes[0](null), Is.True);
            now += 1f; // 间隔已经够了，拦住后面几笔的是“上一笔还没回来”
            foreach (var write in writes) Assert.That(write(null), Is.False);
            Assert.That(net.Calls.Count, Is.EqualTo(1));
        }

        [Test]
        public void ClearDefeatMark_WithNothingToClear_NeverReachesTheServer()
        {
            var net = new FakeTransport();
            float now = 10f;
            using var client = new JianghuClient(net, () => net, () => now);
            net.Responder = (_, req) => (new global::GetJianghuProfileResponse { Profile = new global::JianghuProfileView() }, null);
            client.RequestProfile(true);
            net.Flush();

            bool? ok = null;
            Assert.That(client.ClearDefeatMark(global::JianghuClearMarkMode.ItemCharm, r => ok = r), Is.False);
            Assert.That(ok, Is.False);
            Assert.That(client.LastErrorTipId, Is.EqualTo((uint)global::jianghu_error.KJianghuNoActiveDefeatMark));
            Assert.That(net.Calls.Count, Is.EqualTo(1), "只有读档案那一次");
        }

        [Test]
        public void ReadsWithinOneSecond_AreMergedAndSentOnALaterTick()
        {
            var net = new FakeTransport();
            float now = 10f;
            using var client = new JianghuClient(net, () => net, () => now);
            net.Responder = (msgId, req) =>
            {
                if (msgId == SceneJianghuClientPlayerRpc.GetJianghuProfileMessageId)
                    return (new global::GetJianghuProfileResponse { Profile = new global::JianghuProfileView() }, null);
                return (new global::Match.ListJianghuGrudgesResponse(), null);
            };

            client.RequestProfile();
            client.RequestGrudges();
            net.Flush();
            Assert.That(net.Calls.Count, Is.EqualTo(2));

            now += 0.2f;
            client.RequestProfile();
            client.RequestProfile();
            client.RequestGrudges();
            client.Tick();
            Assert.That(net.Calls.Count, Is.EqualTo(2));

            now += 1f;
            client.Tick();
            net.Flush();
            client.Tick();
            Assert.That(net.Calls.Count, Is.EqualTo(4), "两种查询各补一次");
        }

        /// <summary>服务端还会回别的模块的码（对方不在线、正在战斗），不能只给玩家看编号。</summary>
        [TestCase((uint)global::jianghu_error.KJianghuDuelSilverFeePending)]
        [TestCase((uint)global::match_error.KMatchChallengeTargetOffline)]
        [TestCase((uint)global::match_error.KMatchChallengeTargetBusy)]
        public void RefusalsWithoutTheirOwnWording_UseTheServersText(uint tip)
        {
            Assert.That(UiText.TryGetTip(tip, out string shared), Is.True);
            Assert.That(JianghuModels.DescribeTip(tip), Is.EqualTo(shared));
            Assert.That(JianghuModels.DescribeTip(9999999u), Does.Contain("9999999"), "两边都没有的码照旧露编号，方便查");
        }

        /// <summary>递到我（8001）手上的战书，还剩 30 秒。</summary>
        private static global::Match.JianghuDuelInviteView Invite(ulong id, global::Match.JianghuDuelInviteState state) => new()
        {
            DuelInviteId = id,
            State = state,
            ChallengerCaptainId = 7001,
            TargetCaptainId = 8001,
            ServerTimeMs = 1790000000000UL,
            ExpiresAtMs = 1790000030000UL,
        };

        private static void PushInvite(FakeTransport net, global::Match.JianghuDuelInviteView invite)
            => net.Push(MatchServiceRpc.NotifyJianghuDuelInviteMessageId, new global::Match.JianghuDuelInviteS2C { Invite = invite });

        [Test]
        public void Master1to1SameSourceAssets_LayoutManifestAndZeroStaticDrift_AreIntact()
        {
            string masterDir = System.IO.Path.Combine(
                UnityEngine.Application.dataPath,
                "Resources", "UI", "Ugui", "JianghuDuelV1", "Master1to1");
            string layoutPath = System.IO.Path.Combine(masterDir, "layout.json");
            Assert.That(System.IO.File.Exists(layoutPath), Is.True, "Missing Master1to1/layout.json");

            string json = System.IO.File.ReadAllText(layoutPath);
            Assert.That(json, Does.Contain("\"masterWidth\": 1672"));
            Assert.That(json, Does.Contain("\"masterHeight\": 941"));
            Assert.That(json, Does.Contain("\"leftDecor\": 0"));
            Assert.That(json, Does.Contain("\"rightDecor\": 0"));
            Assert.That(json, Does.Contain("\"bottomMountains\": 0"));

            string[] requiredPngs =
            {
                "shell_master_1672x941.png",
                "frame_tab1_challenge.png",
                "frame_tab2_grudges.png",
                "frame_tab3_guild_wall.png",
                "popup_shell_invite.png",
                "popup_shell_clear.png",
                "tab_selected.png",
                "tab_normal.png",
                "btn_primary_ornate.png",
                "btn_secondary_ornate.png",
                "btn_primary_compact.png",
                "btn_secondary_compact.png",
                "btn_danger_compact.png",
                "btn_refresh_small.png",
                "btn_replay_jade.png",
                "input_field_bg.png",
                "card_writ_selected.png",
                "card_writ_normal.png",
                "art_writ_silver_envelope.png",
                "art_writ_gold_scroll.png",
                "art_clear_coins.png",
                "art_clear_charm.png",
                "seal_win.png",
                "seal_lose.png",
                "seal_draw.png",
                "avatar_frame_ring.png",
            };
            foreach (string png in requiredPngs)
            {
                string full = System.IO.Path.Combine(masterDir, png);
                Assert.That(System.IO.File.Exists(full), Is.True, "Missing 1:1 sprite: " + png);
                Assert.That(System.IO.File.Exists(full + ".meta"), Is.True, "Missing .meta: " + png);
            }
        }
    }
}
