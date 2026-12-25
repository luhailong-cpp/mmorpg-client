using Match;
using MmorpgClient.Game.Battle;
using MmorpgClient.Localization;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Battle
{
    public sealed class BattleSpectateChatClientTests
    {
        [Test]
        public void RefreshAndToggleSetting_PersistsPreferenceAndEffectiveAllow()
        {
            var net = new FakeBattleTransport { PlayerId = 1001UL, IsReady = true };
            double now = 10.0;
            using var client = new BattleSpectateChatClient(net, () => "conn-1", () => now);

            Assert.IsTrue(client.RefreshSetting());
            var getCalls = net.CallsOf(SceneSceneClientPlayerRpc.GetSpectateChatSettingMessageId);
            Assert.AreEqual(1, getCalls.Count);
            getCalls[0].Respond(new GetSpectateChatSettingResponse
            {
                Preference = eSpectateChatPreference.SpectateChatPrefUnspecified,
                EffectiveAllow = true,
            });
            Assert.IsTrue(client.SettingLoaded);
            Assert.IsTrue(client.EffectiveAllowSpectateChat);
            Assert.AreEqual(eSpectateChatPreference.SpectateChatPrefUnspecified, client.Preference);

            Assert.IsTrue(client.SetAllowSpectateChat(false));
            var setCalls = net.CallsOf(SceneSceneClientPlayerRpc.SetSpectateChatSettingMessageId);
            Assert.AreEqual(1, setCalls.Count);
            var req = (SetSpectateChatSettingRequest)setCalls[0].Request;
            Assert.AreEqual(eSpectateChatPreference.SpectateChatPrefForbid, req.Preference);
            setCalls[0].Respond(new SetSpectateChatSettingResponse
            {
                Preference = eSpectateChatPreference.SpectateChatPrefForbid,
                EffectiveAllow = false,
            });
            Assert.IsFalse(client.EffectiveAllowSpectateChat);
            Assert.AreEqual(eSpectateChatPreference.SpectateChatPrefForbid, client.Preference);
            StringAssert.Contains("仍可正常观战", client.SettingStatus);
        }

        [Test]
        public void DisabledBattle_NeverPollsAndRejectsSendLocally()
        {
            var net = new FakeBattleTransport { PlayerId = 2002UL, IsReady = true };
            double now = 1.0;
            using var client = new BattleSpectateChatClient(net, () => "conn-1", () => now);

            client.SyncBattleContext(8801UL, chatEnabled: false, pollingActive: true);
            client.Tick(now + 10.0);

            Assert.AreEqual(0, net.CallsOf(MatchServiceRpc.PullBattleSpectateChatMessageId).Count);
            Assert.IsFalse(client.Send(8801UL, "加油"));
            Assert.AreEqual(0, net.CallsOf(MatchServiceRpc.SendBattleSpectateChatMessageId).Count);
            StringAssert.Contains("关闭观战交流", client.LastError);
        }

        [Test]
        public void EnabledBattle_SendPullDedupCooldownAndBattleEndedStopPolling()
        {
            var net = new FakeBattleTransport { PlayerId = 3003UL, IsReady = true };
            double now = 100.0;
            using var client = new BattleSpectateChatClient(net, () => "conn-1", () => now);

            client.SyncBattleContext(9901UL, chatEnabled: true, pollingActive: true);
            var initialPulls = net.CallsOf(MatchServiceRpc.PullBattleSpectateChatMessageId);
            Assert.AreEqual(1, initialPulls.Count);
            initialPulls[0].Respond(new PullBattleSpectateChatResponse
            {
                Enabled = true,
                LatestSeq = 1UL,
                ServerTimeMs = 100000UL,
                Messages =
                {
                    new BattleSpectateChatMessage
                    {
                        Seq = 1UL,
                        SenderPlayerId = 4004UL,
                        SenderName = "局外看客",
                        Role = BattleSpectateChatRole.Spectator,
                        Content = "好险！",
                        CreatedMs = 99900UL,
                    }
                },
            });
            Assert.AreEqual(1, client.Messages.Count);
            Assert.AreEqual("观战", client.Messages[0].RoleTag);

            Assert.IsTrue(client.Send(9901UL, "下回合控主"));
            var sendCalls = net.CallsOf(MatchServiceRpc.SendBattleSpectateChatMessageId);
            Assert.AreEqual(1, sendCalls.Count);
            sendCalls[0].Respond(new SendBattleSpectateChatResponse
            {
                Enabled = true,
                ServerTimeMs = 101000UL,
                CooldownUntilMs = 105000UL,
                Message = new BattleSpectateChatMessage
                {
                    Seq = 2UL,
                    SenderPlayerId = 3003UL,
                    SenderName = "我方弟子",
                    Role = BattleSpectateChatRole.Participant,
                    Content = "下回合控主",
                    CreatedMs = 101000UL,
                },
            });
            Assert.AreEqual(2, client.Messages.Count);
            Assert.AreEqual("参战", client.Messages[1].RoleTag);
            Assert.Greater(client.CooldownRemainingSeconds(), 3.5);

            // 增量轮询：重复 seq 应被去重，BattleEnded 后停止继续轮询
            now = 103.0;
            client.Tick(now);
            var pulls = net.CallsOf(MatchServiceRpc.PullBattleSpectateChatMessageId);
            Assert.AreEqual(2, pulls.Count);
            Assert.AreEqual(2UL, ((PullBattleSpectateChatRequest)pulls[1].Request).AfterSeq);
            pulls[1].Respond(new PullBattleSpectateChatResponse
            {
                Enabled = true,
                BattleEnded = true,
                LatestSeq = 2UL,
                ServerTimeMs = 103000UL,
                Messages =
                {
                    new BattleSpectateChatMessage
                    {
                        Seq = 2UL,
                        SenderPlayerId = 3003UL,
                        SenderName = "我方弟子",
                        Role = BattleSpectateChatRole.Participant,
                        Content = "下回合控主",
                        CreatedMs = 101000UL,
                    }
                },
            });
            Assert.AreEqual(2, client.Messages.Count);
            Assert.IsTrue(client.BattleEnded);

            now = 120.0;
            client.Tick(now);
            Assert.AreEqual(2, net.CallsOf(MatchServiceRpc.PullBattleSpectateChatMessageId).Count);
        }

        private static BattleSpectateChatMessage ChatMessage(ulong seq, ulong senderPlayerId) => new BattleSpectateChatMessage
        {
            Seq = seq, SenderPlayerId = senderPlayerId, SenderName = "道友", Role = BattleSpectateChatRole.Spectator, Content = "妙", CreatedMs = 1UL,
        };

        [Test]
        public void OwnMessageAheadOfPulls_DoesNotSkipWhatOthersSaidInBetween()
        {
            var net = new FakeBattleTransport { PlayerId = 3003UL, IsReady = true };
            double now = 100.0;
            using var client = new BattleSpectateChatClient(net, () => "conn-1", () => now);
            client.SyncBattleContext(9901UL, chatEnabled: true, pollingActive: true);
            net.CallsOf(MatchServiceRpc.PullBattleSpectateChatMessageId)[0].Respond(new PullBattleSpectateChatResponse
            {
                Enabled = true, LatestSeq = 1UL, ServerTimeMs = 100000UL, Messages = { ChatMessage(1UL, 4004UL) },
            });

            // 上次拉取之后别人先说了第 2 条，自己这条是第 3 条，它的发送应答先到
            Assert.IsTrue(client.Send(9901UL, "下回合控主"));
            net.CallsOf(MatchServiceRpc.SendBattleSpectateChatMessageId)[0].Respond(new SendBattleSpectateChatResponse
            {
                Enabled = true, ServerTimeMs = 101000UL, Message = ChatMessage(3UL, 3003UL),
            });

            now = 103.0;
            client.Tick(now);
            var pulls = net.CallsOf(MatchServiceRpc.PullBattleSpectateChatMessageId);
            Assert.AreEqual(1UL, ((PullBattleSpectateChatRequest)pulls[1].Request).AfterSeq);
            pulls[1].Respond(new PullBattleSpectateChatResponse
            {
                Enabled = true, LatestSeq = 3UL, ServerTimeMs = 103000UL, Messages = { ChatMessage(2UL, 4004UL), ChatMessage(3UL, 3003UL) },
            });
            Assert.AreEqual(3, client.Messages.Count);
            for (int i = 0; i < 3; i++) Assert.AreEqual((ulong)(i + 1), client.Messages[i].Seq);
        }

        [Test]
        public void BattleSwitchAndDisconnect_ResetMessagesAndIgnoreStaleCallback()
        {
            var net = new FakeBattleTransport { PlayerId = 5005UL, IsReady = true };
            double now = 50.0;
            using var client = new BattleSpectateChatClient(net, () => "conn-1", () => now);

            client.SyncBattleContext(7001UL, chatEnabled: true, pollingActive: true);
            var firstPull = net.CallsOf(MatchServiceRpc.PullBattleSpectateChatMessageId)[0];

            // 切场后旧场回包到达，必须丢弃
            client.SyncBattleContext(7002UL, chatEnabled: true, pollingActive: true);
            firstPull.Respond(new PullBattleSpectateChatResponse
            {
                Enabled = true,
                LatestSeq = 1UL,
                Messages =
                {
                    new BattleSpectateChatMessage
                    {
                        Seq = 1UL,
                        SenderPlayerId = 9999UL,
                        SenderName = "旧场消息",
                        Role = BattleSpectateChatRole.Spectator,
                        Content = "不应污染新场",
                    }
                },
            });
            Assert.AreEqual(0, client.Messages.Count);
            Assert.AreEqual(7002UL, client.ActiveBattleId);

            // 断线复位
            net.RaiseDisconnected();
            Assert.AreEqual(0UL, client.ActiveBattleId);
            Assert.IsFalse(client.SettingLoaded);
            Assert.IsFalse(client.ChatEnabled);
        }

        [Test]
        public void LateRepliesOfPreviousBattle_DoNotTouchTheNewOne()
        {
            var net = new FakeBattleTransport { PlayerId = 5005UL, IsReady = true };
            double now = 50.0;
            using var client = new BattleSpectateChatClient(net, () => "conn-1", () => now);
            client.SyncBattleContext(7001UL, chatEnabled: true, pollingActive: true);
            Assert.IsTrue(client.Send(7001UL, "上一场的话"));
            Assert.IsFalse(client.Send(7002UL, "不在这一场"), "只能往当前这一场发言");
            Assert.AreEqual(UiText.Get(UiTextIds.GAME_BATTLE_0186), client.LastError);
            Assert.IsFalse(client.Pull(7002UL));

            client.SyncBattleContext(7002UL, chatEnabled: true, pollingActive: true);
            Assert.IsTrue(client.Send(7002UL, "这一场的话"));
            var sends = net.CallsOf(MatchServiceRpc.SendBattleSpectateChatMessageId);
            var pulls = net.CallsOf(MatchServiceRpc.PullBattleSpectateChatMessageId);
            Assert.AreEqual(2, sends.Count);
            Assert.AreEqual(2, pulls.Count);

            // 上一场的发送失败、拉取失败这时才到：不能把新一场「发送中」的标记清掉，也不能把旧错误写上去
            sends[0].FailWith("timeout");
            pulls[0].FailWith("timeout");
            Assert.IsTrue(client.Sending);
            Assert.IsEmpty(client.LastError);
            now = 60.0;
            client.Tick(now);
            Assert.AreEqual(2, net.CallsOf(MatchServiceRpc.PullBattleSpectateChatMessageId).Count, "新一场的拉取还在途，不重复拉");

            // 离开观战后，迟到的应答不能把已清掉的房间又拉回来
            client.ClearBattleContext();
            sends[1].Respond(new SendBattleSpectateChatResponse { Enabled = true, Message = ChatMessage(1UL, 5005UL) });
            Assert.AreEqual(0UL, client.ActiveBattleId);
            Assert.AreEqual(0, client.Messages.Count);
        }

        [Test]
        public void SessionReset_DropsThePreviousRolesSetting()
        {
            var net = new FakeBattleTransport { PlayerId = 1001UL, IsReady = true };
            using var client = new BattleSpectateChatClient(net, () => "conn-1", () => 1.0);
            client.RefreshSetting();
            net.CallsOf(SceneSceneClientPlayerRpc.GetSpectateChatSettingMessageId)[0].Respond(new GetSpectateChatSettingResponse
            {
                Preference = eSpectateChatPreference.SpectateChatPrefForbid,
                EffectiveAllow = false,
            });
            Assert.IsFalse(client.EffectiveAllowSpectateChat);

            net.RaiseDisconnected();
            Assert.IsTrue(client.EffectiveAllowSpectateChat, "换角色后不能显示上一个角色的开关");
            Assert.AreEqual(eSpectateChatPreference.SpectateChatPrefUnspecified, client.Preference);
            Assert.IsEmpty(client.SettingStatus);
        }

        [Test]
        public void SharedGuard_ChatOnlyLooksAndLeavesQuotaAndProbeToTheTransport()
        {
            const uint pullId = MatchServiceRpc.PullBattleSpectateChatMessageId;
            float guardNow = 0f;
            // 接法与 GameClient 一致：守卫是全客户端共用的，配额与探测名额由真正发包的那一处占
            var guard = new RpcGuard(() => guardNow, _ => (2, 1f), _ => "match", _ => false);
            var net = new FakeBattleTransport { PlayerId = 3003UL, IsReady = true };
            double now = 100.0;
            using var client = new BattleSpectateChatClient(net, () => "conn-1", () => now, guard);

            client.SyncBattleContext(9901UL, chatEnabled: true, pollingActive: true);
            Assert.AreEqual(1, net.CallsOf(pullId).Count);
            Assert.IsTrue(guard.TryBeginCall(pullId, out _));
            Assert.IsTrue(guard.TryBeginCall(pullId, out _), "聊天这一层不占配额，2 次都要留给发包处");
            net.CallsOf(pullId)[0].Respond(new PullBattleSpectateChatResponse { Enabled = true });

            // 连续超时后熔断：轮询停着；发言给出原因，不是点了没反应
            for (int i = 0; i < RpcGuard.DefaultCircuitFailureThreshold; i++) guard.CompleteCall(pullId, RpcStatus.Timeout("timeout"));
            now = 110.0;
            client.Tick(now);
            Assert.AreEqual(1, net.CallsOf(pullId).Count);
            Assert.IsFalse(client.Send(9901UL, "好险"));
            Assert.AreEqual(UiText.Get(UiTextIds.GAME_JIANGHU_0080), client.LastError);

            // 冷却过后轮询照常放行，而唯一的探测名额还在：被聊天占掉的话，整个 match 域会一直被拒到断线重连
            guardNow += RpcGuard.DefaultCircuitOpenSeconds + 1f;
            now = 130.0;
            client.Tick(now);
            Assert.AreEqual(2, net.CallsOf(pullId).Count);
            Assert.IsTrue(guard.TryBeginCall(pullId, out _), "探测名额要留给真正发包的那一处");
        }

        [Test]
        public void RateLimitedSendAndSetting_TellThePlayerWhy()
        {
            var guard = new RpcGuard(() => 0f, _ => (1, 1f), _ => "match", _ => false);
            var net = new FakeBattleTransport { PlayerId = 3003UL, IsReady = true };
            using var client = new BattleSpectateChatClient(net, () => "conn-1", () => 1.0, guard);
            client.SyncBattleContext(9901UL, chatEnabled: true, pollingActive: false);
            Assert.IsTrue(guard.TryBeginCall(MatchServiceRpc.SendBattleSpectateChatMessageId, out _));
            Assert.IsTrue(guard.TryBeginCall(SceneSceneClientPlayerRpc.SetSpectateChatSettingMessageId, out _));

            Assert.IsFalse(client.Send(9901UL, "好险"));
            Assert.AreEqual(UiText.Get(UiTextIds.GAME_JIANGHU_0079), client.LastError);
            Assert.IsFalse(client.SetAllowSpectateChat(false));
            Assert.AreEqual(UiText.Get(UiTextIds.GAME_JIANGHU_0079), client.SettingStatus);
            Assert.AreEqual(0, net.Calls.Count);
        }

        [TestCase("circuit open", UiTextIds.GAME_JIANGHU_0080)]
        [TestCase("server tip=1008", UiTextIds.GAME_JIANGHU_0079)]
        [TestCase("server tip=1003", UiTextIds.GAME_JIANGHU_0080)]
        [TestCase("server tip=16004", UiTextIds.GAME_JIANGHU_0080)]
        public void TransportRejections_AreShownInPlayerWords(string transportError, uint expectedTextId)
        {
            var net = new FakeBattleTransport { PlayerId = 3003UL, IsReady = true };
            using var client = new BattleSpectateChatClient(net, () => "conn-1", () => 1.0);
            client.SyncBattleContext(9901UL, chatEnabled: true, pollingActive: false);
            Assert.IsTrue(client.Send(9901UL, "好险"));
            net.CallsOf(MatchServiceRpc.SendBattleSpectateChatMessageId)[0].FailWith(transportError);
            Assert.AreEqual(UiText.Get(expectedTextId), client.LastError);
        }

        [Test]
        public void LocalMute_PausesTickPollingAndResumesCleanly()
        {
            var net = new FakeBattleTransport { PlayerId = 6006UL, IsReady = true };
            double now = 200.0;
            using var client = new BattleSpectateChatClient(net, () => "conn-1", () => now);

            client.SyncBattleContext(8101UL, chatEnabled: true, pollingActive: true);
            var pulls = net.CallsOf(MatchServiceRpc.PullBattleSpectateChatMessageId);
            Assert.AreEqual(1, pulls.Count);
            pulls[0].Respond(new PullBattleSpectateChatResponse { Enabled = true, LatestSeq = 1UL, ServerTimeMs = 200000UL });

            // 本地静音：关闭轮询后多次 Tick 均不发拉取请求
            client.SetPollingActive(false);
            now = 210.0;
            client.Tick(now);
            now = 225.0;
            client.Tick(now);
            Assert.AreEqual(1, net.CallsOf(MatchServiceRpc.PullBattleSpectateChatMessageId).Count);

            // 取消静音：立即恢复一次拉取
            client.SetPollingActive(true);
            Assert.AreEqual(2, net.CallsOf(MatchServiceRpc.PullBattleSpectateChatMessageId).Count);
        }

        [Test]
        public void EmptySenderName_ShowsLocalizedPlaceholderByRole()
        {
            // 服务端查不到名字时发空串；占位文字由客户端读取时按角色取当前语种，不存进消息。
            var participant = BattleSpectateChatEntry.FromProto(new BattleSpectateChatMessage
            {
                Seq = 1UL, SenderPlayerId = 7001UL, SenderName = "", Role = BattleSpectateChatRole.Participant, Content = "好",
            });
            var spectator = BattleSpectateChatEntry.FromProto(new BattleSpectateChatMessage
            {
                Seq = 2UL, SenderPlayerId = 7002UL, SenderName = "  ", Role = BattleSpectateChatRole.Spectator, Content = "妙",
            });
            var named = BattleSpectateChatEntry.FromProto(new BattleSpectateChatMessage
            {
                Seq = 3UL, SenderPlayerId = 7003UL, SenderName = " 局外看客 ", Role = BattleSpectateChatRole.Spectator, Content = "妙",
            });

            Assert.AreEqual(UiText.Get(UiTextIds.GAME_BATTLE_0176), participant.SenderName);
            Assert.AreEqual(UiText.Get(UiTextIds.GAME_BATTLE_0177), spectator.SenderName);
            Assert.IsNotEmpty(spectator.SenderName);
            Assert.AreEqual("局外看客", named.SenderName);
        }
    }
}
