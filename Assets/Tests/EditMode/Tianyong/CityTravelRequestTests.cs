using Google.Protobuf;
using MmorpgClient.Game;
using MmorpgClient.Game.WorldTravel;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    public sealed class CityTravelRequestTests
    {
        [Test]
        public void RpcAcceptance_DoesNotCompleteTravel()
        {
            var request = new CityTravelRequest();
            int token = request.Begin(2, true, 0);
            Assert.That(request.Accept(token), Is.True);
            Assert.That(request.IsPending, Is.True);
            Assert.That(request.ReceiveScene(2, out bool festival), Is.True);
            Assert.That(festival, Is.True);
            Assert.That(request.IsPending, Is.False);
        }

        [Test]
        public void NotifyBeforeRpc_LateErrorCannotUndoArrival()
        {
            var request = new CityTravelRequest();
            int token = request.Begin(3, false, 0);
            Assert.That(request.ReceiveScene(3, out bool festival), Is.True);
            Assert.That(festival, Is.False);
            Assert.That(request.Fail(token), Is.False);
            Assert.That(request.Accept(token), Is.False);
        }

        [Test]
        public void OtherSceneNotification_DoesNotApplyRequestedAppearance()
        {
            var request = new CityTravelRequest();
            request.Begin(2, true, 0);
            Assert.That(request.ReceiveScene(4, out bool festival), Is.False);
            Assert.That(festival, Is.False);
            Assert.That(request.IsPending, Is.False);
        }

        [Test]
        public void Timeout_RejectsStaleCallbacksAndAllowsRetry()
        {
            var request = new CityTravelRequest();
            int oldToken = request.Begin(2, true, 100);
            Assert.That(request.Tick(129), Is.False);
            Assert.That(request.Tick(130), Is.True);
            int newToken = request.Begin(4, false, 131);
            Assert.That(request.Accept(oldToken), Is.False);
            Assert.That(request.Fail(oldToken), Is.False);
            Assert.That(request.Accept(newToken), Is.True);
            Assert.That(request.Destination, Is.EqualTo(4));
        }

        [Test]
        public void AcceptWithBudget_KeepsWaitingPastDefaultTimeout()
        {
            // 受理后服务端可能转入跨节点交接，最坏一分钟左右才有结论；三十秒到期会先报“未收到抵达消息”。
            var request = new CityTravelRequest();
            int token = request.Begin(2, false, 100);
            Assert.That(request.Accept(token, 101, CityTravelRequest.AcceptedHandoffBudgetSeconds), Is.True);
            Assert.That(request.IsAccepted, Is.True);
            Assert.That(request.Tick(130), Is.False);
            Assert.That(request.Tick(175), Is.False);
            Assert.That(request.IsPending, Is.True);
            Assert.That(request.Tick(176), Is.True);
            Assert.That(request.IsPending, Is.False);
        }

        [Test]
        public void AcceptWithBudget_NeverShortensLongerDeadline()
        {
            // 跨区上限由各段常量推出，这里不写死数值；原意不变：受理时的顺延不会缩短更长的跨区上限。
            double cross = CityTravelRequest.CrossZoneTimeoutSeconds;
            var request = new CityTravelRequest();
            int token = request.Begin(2, false, 0, cross);
            Assert.That(request.Accept(token, 1, CityTravelRequest.AcceptedHandoffBudgetSeconds), Is.True);
            Assert.That(request.Tick(cross - 1), Is.False);
            Assert.That(request.Tick(cross), Is.True);
        }

        [Test]
        public void AcceptWithBudget_StaleOrFinishedRequestIsNotExtended()
        {
            var request = new CityTravelRequest();
            int oldToken = request.Begin(2, false, 0);
            Assert.That(request.ReceiveScene(2, out _), Is.True);
            Assert.That(request.Accept(oldToken, 1, CityTravelRequest.AcceptedHandoffBudgetSeconds), Is.False);
            request.Begin(3, false, 10);
            Assert.That(request.Accept(oldToken, 11, CityTravelRequest.AcceptedHandoffBudgetSeconds), Is.False);
            Assert.That(request.IsAccepted, Is.False);
            Assert.That(request.Tick(39), Is.False);
            Assert.That(request.Tick(40), Is.True);
        }

        [Test]
        public void AcceptedBudget_CoversServerHandoffWatchdogs()
        {
            // 服务端存盘与等应答两道看门狗各 30 秒、前后串行；客户端受理后的等待必须严格更长。
            Assert.That(CityTravelRequest.AcceptedHandoffBudgetSeconds, Is.GreaterThan(60.0));
            Assert.That(CityTravelRequest.CrossZoneTimeoutSeconds,
                Is.GreaterThan(CityTravelRequest.AcceptedHandoffBudgetSeconds));
        }

        [Test]
        public void CrossZoneTimeout_OutlastsTravelWaitPlusRedirectFlow()
        {
            // 跨区总上限 = 老连接上等结论 + 换连接最坏值 + 余量。防止有人把总上限改回字面量，
            // 或把某一段改大后总上限没跟上（那样会在换连接途中先报“未收到抵达消息”、随后玩家又真的到了）。
            Assert.That(CityTravelRequest.CrossZoneTimeoutSeconds,
                Is.GreaterThanOrEqualTo(CityTravelRequest.AcceptedHandoffBudgetSeconds
                                        + GameClient.RedirectFlowWorstCaseSec + 10.0));
            Assert.That(CityTravelRequest.CrossZoneSlackSeconds, Is.GreaterThanOrEqualTo(10.0));
            // 换连接那一段至少要盖住等入场。
            Assert.That(GameClient.RedirectFlowWorstCaseSec, Is.GreaterThan(60f));
            // 老连接那一段与底层等 msg 124 的预算是同一个数。
            Assert.That((double)ZoneTravelClient.TravelBudgetSec,
                Is.EqualTo(CityTravelRequest.AcceptedHandoffBudgetSeconds));
        }

        [Test]
        public void DuplicateClick_DoesNotReplaceInFlightDestination()
        {
            var request = new CityTravelRequest();
            request.Begin(2, true, 0);
            Assert.That(request.Begin(3, false, 1), Is.Zero);
            Assert.That(request.Destination, Is.EqualTo(2));
            Assert.That(request.Festival, Is.True);
        }

        [Test]
        public void DisconnectReset_RejectsLateNotifications()
        {
            var request = new CityTravelRequest();
            int token = request.Begin(4, true, 0);
            request.Reset();
            Assert.That(request.ReceiveScene(4, out _), Is.False);
            Assert.That(request.Accept(token), Is.False);
            Assert.That(request.IsPending, Is.False);
        }

        // ── 以下是 GameClient 上与行程相关的纯静态判据（不需要网络）。本任务不新增测试文件，就近放在这里。──

        [Test]
        public void EnterFailureTip_OnlyRecognisesContractCode()
        {
            // 契约：EnterGame 受理之后进场没成，服务端统一推 kEnterSceneFailed；别的码一律不下结论，交给超时兜底。
            Assert.That(GameClient.IsEnterFailureTip((uint)scene_error.KEnterSceneFailed), Is.True);
            Assert.That(GameClient.IsEnterFailureTip((uint)scene_error.KZoneTravelTargetBusy), Is.False);
            Assert.That(GameClient.IsEnterFailureTip((uint)scene_error.KEnterSceneSceneNotFound), Is.False);
            Assert.That(GameClient.IsEnterFailureTip(0), Is.False);
        }

        [Test]
        public void EnterFailureTip_IsAlsoATravelFailureTipWithText()
        {
            // 同一个码在游戏内换图失败时也会出现，两个判据都认它；文案必须是人话而不是裸编号。
            uint id = (uint)scene_error.KEnterSceneFailed;
            Assert.That(GameClient.IsTravelFailureTip(id), Is.True);
            Assert.That(GameClient.DescribeTravelTip(id), Does.Not.Contain("tip="));
        }

        [Test]
        public void DescribeTravelTip_SyncRejectCodesHaveText_UnknownFallsBackToNumber()
        {
            Assert.That(GameClient.DescribeTravelTip((uint)scene_error.KEnterSceneSceneNotFound),
                Does.Not.Contain("tip="));
            Assert.That(GameClient.DescribeTravelTip((uint)scene_error.KEnterSceneChangingScene),
                Does.Not.Contain("tip="));
            // 同步拒绝码有文案，但不属于“受理后失败”，不能让在途的行程因此收场。
            Assert.That(GameClient.IsTravelFailureTip((uint)scene_error.KEnterSceneSceneNotFound), Is.False);
            Assert.That(GameClient.IsTravelFailureTip((uint)scene_error.KEnterSceneChangingScene), Is.False);
            // 交接仍在进行、实体退出中：同样只作同步拒绝。在途期间出现同码推送时不得把一次还没结束的传送判死。
            Assert.That(GameClient.DescribeTravelTip((uint)cross_server_error.KSceneTransferInProgress),
                Does.Not.Contain("tip="));
            Assert.That(GameClient.DescribeTravelTip((uint)common_error.KFeatureUnavailable),
                Does.Not.Contain("tip="));
            Assert.That(GameClient.IsTravelFailureTip((uint)cross_server_error.KSceneTransferInProgress), Is.False);
            Assert.That(GameClient.IsTravelFailureTip((uint)common_error.KFeatureUnavailable), Is.False);
            Assert.That(GameClient.DescribeTravelTip(uint.MaxValue), Does.Contain("tip=" + uint.MaxValue));
        }

        [Test]
        public void DescribeTravelTip_EveryCodeTheTravelChainReturnsHasText()
        {
            // 传送链会回到客户端的全部码（同步拒绝、受理后失败推送、踢线原因），都必须是人话而不是裸编号。
            uint[] codes =
            {
                (uint)scene_error.KEnterSceneFailed,
                (uint)scene_error.KZoneTravelTargetZoneNotFound,
                (uint)scene_error.KZoneTravelInBattle,
                (uint)scene_error.KZoneTravelInTeam,
                (uint)scene_error.KZoneTravelTargetBusy,
                (uint)scene_error.KEnterSceneSceneNotFound,
                (uint)scene_error.KEnterSceneChangingScene,
                (uint)cross_server_error.KSceneTransferInProgress,
                (uint)common_error.KFeatureUnavailable,
            };
            foreach (uint code in codes)
            {
                string text = GameClient.DescribeTravelTip(code);
                Assert.That(text, Is.Not.Null.And.Not.Empty, $"code={code}");
                Assert.That(text, Does.Not.Contain("tip="), $"code={code}");
            }
        }

        [Test]
        public void DescribeTravelTip_EveryRefusalPushedAfterAcceptanceHasText()
        {
            // EnterScene 受理之后补推的失败码由 IsSwitchFailureTip 认定。认得出来就必须说得出原因，
            // 否则踩门切图被拒时飘出来的是裸编号。
            uint[] codes =
            {
                (uint)common_error.KServiceUnavailable,
                (uint)scene_error.KEnterSceneSceneFull,
                (uint)scene_error.KSceneChannelUnavailable,
                (uint)scene_error.KSceneChannelSwitchCooldown,
                (uint)scene_error.KEnterSceneFailed,
                (uint)scene_error.KEnterSceneChangingScene,
                (uint)scene_error.KEnterSceneServerBusy,
            };
            foreach (uint code in codes)
            {
                Assert.That(SceneChannelClient.IsSwitchFailureTip(code), Is.True, $"code={code}");
                string text = GameClient.DescribeTravelTip(code);
                Assert.That(text, Is.Not.Null.And.Not.Empty, $"code={code}");
                Assert.That(text, Does.Not.Contain("tip="), $"code={code}");
            }
        }

        [Test]
        public void ClassifyPipelineWait_SuccessTakesPrecedence()
        {
            // 即使拒绝、断线、到期同时成立，成功也优先：进场通知与失败提示同帧时以进场为准。
            Assert.That(GameClient.ClassifyPipelineWait(true, true, false, 100f, 10f),
                Is.EqualTo(GameClient.PipelineWaitOutcome.Succeeded));
        }

        [Test]
        public void ClassifyPipelineWait_ServerRejectionEndsWaitBeforeDeadline()
        {
            Assert.That(GameClient.ClassifyPipelineWait(false, true, true, 0f, 10f),
                Is.EqualTo(GameClient.PipelineWaitOutcome.RejectedByServer));
            // 拒绝优先于断线：gate 拒票后紧跟 shutdown，拒绝应答与断线哨兵常在同一次 Poll 里派发，原因必须保住。
            Assert.That(GameClient.ClassifyPipelineWait(false, true, false, 0f, 10f),
                Is.EqualTo(GameClient.PipelineWaitOutcome.RejectedByServer));
        }

        [Test]
        public void ClassifyPipelineWait_LostConnectionEndsWaitBeforeDeadline()
        {
            // 回归：断线或被踢之后不再干等到期限。
            Assert.That(GameClient.ClassifyPipelineWait(false, false, false, 0f, 60f),
                Is.EqualTo(GameClient.PipelineWaitOutcome.ConnectionLost));
        }

        [Test]
        public void ClassifyPipelineWait_TimesOutOnlyAtDeadline()
        {
            // 连接正常且没有结论时，到了期限才算超时，与原循环“now < deadline 才继续”的语义一致。
            Assert.That(GameClient.ClassifyPipelineWait(false, false, true, 9.9f, 10f),
                Is.EqualTo(GameClient.PipelineWaitOutcome.Waiting));
            Assert.That(GameClient.ClassifyPipelineWait(false, false, true, 10f, 10f),
                Is.EqualTo(GameClient.PipelineWaitOutcome.TimedOut));
            Assert.That(GameClient.ClassifyPipelineWait(false, false, true, 10.1f, 10f),
                Is.EqualTo(GameClient.PipelineWaitOutcome.TimedOut));
        }

        [Test]
        public void DescribeTravelTip_ServerBusyHasTextButIsNotATravelFailure()
        {
            // 服务端换图时内部调用失败(结果未知)推 kEnterSceneServerBusy:要有人话文案,不能显示成裸编号;
            // 但它不是"这次传送确定没成",不能让跨区在途的行程因此收场,也不能当进场失败。
            uint busy = (uint)scene_error.KEnterSceneServerBusy;
            Assert.That(GameClient.DescribeTravelTip(busy), Does.Not.Contain("tip="));
            Assert.That(GameClient.DescribeTravelTip(busy), Does.Contain("稍后再试"));
            Assert.That(GameClient.IsTravelFailureTip(busy), Is.False);
            Assert.That(GameClient.IsEnterFailureTip(busy), Is.False);
            Assert.That(GameClient.DescribeKickReason(busy), Is.Null);
        }

        [Test]
        public void DescribeKickReason_TravelFailureCodeYieldsRelogText()
        {
            // 服务端 S3L1-1 第二层出口：跨区传送受理后没成且回不到原地，先推失败 tip 再踢线（原因码同一个）。
            // 断线文案必须是人话、并提示重登，否则选服界面只会显示笼统的“连接已断开”。
            uint busy = (uint)scene_error.KZoneTravelTargetBusy;
            string text = GameClient.DescribeKickReason(busy);
            Assert.That(text, Is.Not.Null);
            Assert.That(text, Does.StartWith(GameClient.DescribeTravelTip(busy)));
            Assert.That(text, Does.Contain("请重新登录"));
            Assert.That(text, Does.Not.Contain("tip="));
        }

        [Test]
        public void DescribeKickReason_UnsetOrUnrelatedCodeYieldsNull()
        {
            // 未填原因、顶号等其它踢线原因、同步拒绝码、认不出的码：一律不下结论，维持通用断线文案。
            Assert.That(GameClient.DescribeKickReason(0), Is.Null);
            Assert.That(GameClient.DescribeKickReason((uint)scene_error.KEnterSceneSceneNotFound), Is.Null);
            Assert.That(GameClient.DescribeKickReason((uint)scene_error.KEnterSceneChangingScene), Is.Null);
            Assert.That(GameClient.DescribeKickReason(uint.MaxValue), Is.Null);
        }

        [Test]
        public void ParseTicketZoneId_PrefersTargetZoneThenZone()
        {
            var travel = new GateTokenPayload { ZoneId = 1, TargetZoneId = 2 }.ToByteString();
            var plain = new GateTokenPayload { ZoneId = 3 }.ToByteString();
            Assert.That(GameClient.ParseTicketZoneId(travel), Is.EqualTo(2u));
            Assert.That(GameClient.ParseTicketZoneId(plain), Is.EqualTo(3u));
        }

        [Test]
        public void ParseTicketZoneId_UnusableTicketYieldsZeroAndNeverThrows()
        {
            // 解析只为展示：解不出来返回零，由调用方保留旧值，不得让换服因此失败。
            Assert.That(GameClient.ParseTicketZoneId(null), Is.Zero);
            Assert.That(GameClient.ParseTicketZoneId(ByteString.Empty), Is.Zero);
            Assert.That(GameClient.ParseTicketZoneId(new GateTokenPayload().ToByteString()), Is.Zero);
            // 单字节 0xFF 是一个没写完的变长整数（续位为 1 却没有后续字节），解析器必抛格式异常。
            Assert.That(GameClient.ParseTicketZoneId(ByteString.CopyFrom(0xFF)), Is.Zero);
        }

        [Test]
        public void ResolveRedirectPlayerId_FallsBackToInFlightEnterRequest()
        {
            // 已进游戏：沿用当前角色。
            Assert.That(GameClient.ResolveRedirectPlayerId(11, 22), Is.EqualTo(11ul));
            // 重定向推送先于 EnterGame 应答到达：PlayerId 仍是零，沿用本次请求的角色，不得回到选角。
            Assert.That(GameClient.ResolveRedirectPlayerId(0, 22), Is.EqualTo(22ul));
            // 两者皆零才交给调用方重新选角。
            Assert.That(GameClient.ResolveRedirectPlayerId(0, 0), Is.Zero);
        }

        [Test]
        public void ValidateRedirectTarget_LocalClockPastDeadlineStillPasses()
        {
            // 本机时钟比服务端快时，重定向票据在本机看来已过期；有效期由目标 gate 按服务端时钟判，客户端不得据此拒绝。
            var ev = new RedirectToGateNotify { TargetIp = "127.0.0.1", TargetPort = 7000, TokenDeadline = 1000 };
            Assert.That(GameClient.ValidateRedirectTarget(ev, 2000, out long past), Is.Null);
            Assert.That(past, Is.EqualTo(1000));
            Assert.That(GameClient.ValidateRedirectTarget(ev, 1000, out past), Is.Null);
            Assert.That(past, Is.Zero);
            Assert.That(GameClient.ValidateRedirectTarget(ev, 999, out past), Is.Null);
            Assert.That(past, Is.EqualTo(-1));
            // 未下发 deadline（0）不参与判断。
            ev.TokenDeadline = 0;
            Assert.That(GameClient.ValidateRedirectTarget(ev, 2000, out past), Is.Null);
            Assert.That(past, Is.EqualTo(-1));
        }

        [Test]
        public void ValidateRedirectTarget_AddressChecksStillReject()
        {
            Assert.That(GameClient.ValidateRedirectTarget(null, 0, out _), Is.Not.Null);
            Assert.That(GameClient.ValidateRedirectTarget(
                new RedirectToGateNotify { TargetIp = " ", TargetPort = 7000 }, 0, out _), Is.Not.Null);
            Assert.That(GameClient.ValidateRedirectTarget(
                new RedirectToGateNotify { TargetIp = "127.0.0.1", TargetPort = 0 }, 0, out _), Is.Not.Null);
            Assert.That(GameClient.ValidateRedirectTarget(
                new RedirectToGateNotify { TargetIp = "127.0.0.1", TargetPort = 65536 }, 0, out _), Is.Not.Null);
        }
    }
}
