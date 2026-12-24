using System;
using System.Collections.Generic;
using System.Reflection;
using Google.Protobuf;
using MmorpgClient.Game;
using MmorpgClient.Game.Team;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using MmorpgClient.UI.Ugui.Team;
using MmorpgClient.World;
using MmorpgClient.World.Tianyong;
using NUnit.Framework;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    using Vector3 = UnityEngine.Vector3;

    public sealed class ActorWorldFoundationTests
    {
        private ActorWorld _world;
        private GameObject _parent;

        [TearDown]
        public void TearDown()
        {
            if (_world != null)
            {
                _world.Clear();
                if (_world.Root != null)
                    UnityEngine.Object.DestroyImmediate(_world.Root.gameObject);
                _world = null;
            }

            if (_parent != null)
            {
                UnityEngine.Object.DestroyImmediate(_parent);
                _parent = null;
            }
        }

        [Test]
        public void SetRootParent_NormalizesPersistentActorRoot()
        {
            _world = CreateWorld();
            _world.SpawnActor(1, ActorKind.Player, 0, new Vector3(3f, 0f, 4f), Vector3.zero);
            _parent = new GameObject("ActorWorldTestParent");
            _parent.transform.position = new Vector3(10f, 0f, 20f);

            _world.SetRootParent(_parent.transform);

            Assert.That(_world.Root.parent, Is.SameAs(_parent.transform));
            Assert.That(_world.Root.localPosition, Is.EqualTo(Vector3.zero));
            Assert.That(_world.Root.localRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(_world.Root.localScale, Is.EqualTo(Vector3.one));
            Assert.That(_world.Actors[1].Go.transform.localPosition, Is.EqualTo(new Vector3(3f, 0f, 4f)));
        }

        [Test]
        public void LocalActor_DoesNotEnterRemoteInterpolationPath()
        {
            _world = CreateWorld();
            var start = new Vector3(5f, 0f, 7f);
            _world.SpawnActor(11, ActorKind.Player, 0, start, Vector3.zero);
            var view = _world.Actors[11];

            _world.ApplyMove(11, new Vector3(30f, 0f, 40f), Vector3.zero, Vector3.one);
            Assert.That(view.HasTarget, Is.True, "The fixture must first prove the remote path is active.");

            _world.SetLocalPlayer(11);
            Assert.That(view.HasTarget, Is.False, "Binding local ownership must cancel stale remote interpolation.");

            _world.ApplyMove(11, new Vector3(60f, 0f, 70f), Vector3.zero, Vector3.one);
            _world.Tick();

            Assert.That(view.HasTarget, Is.False);
            Assert.That(view.Go.transform.localPosition, Is.EqualTo(start));
        }

        [Test]
        public void SpawnedActors_AreNotPhysicalObstacles()
        {
            _world = CreateWorld();
            _world.SpawnActor(41, ActorKind.Player, 0, Vector3.zero, Vector3.zero);
            _world.SpawnActor(42, ActorKind.Npc, 0, new Vector3(3f, 0f, 0f), Vector3.zero);

            foreach (var id in new ulong[] { 41, 42 })
                foreach (var collider in _world.Actors[id].Go.GetComponentsInChildren<Collider>(true))
                    Assert.That(collider.enabled, Is.False, $"actor {id} must not block the local CharacterController");
        }

        [Test]
        public void RemoteActor_WalkingAtConstantVelocity_DoesNotTrailByTheInterpolationWindow()
        {
            // 服务端每 0.25 秒转发一次移动上报;远端角色以 9/s 匀速直线走 3 秒。
            const float dt = 1f / 60f;
            float now = 100f;
            _world = CreateWorld();
            _world.Clock = () => now;
            _world.SpawnActor(31, ActorKind.Player, 0, Vector3.zero, Vector3.zero);
            var actor = _world.Actors[31].Go.transform;
            var velocity = new Vector3(9f, 0f, 0f);

            float worstLag = 0f;
            float slowestStep = float.PositiveInfinity;
            float fastestStep = 0f;
            for (int frame = 0; frame < 180; frame++)
            {
                float elapsed = frame * dt;
                if (frame % 15 == 0) _world.ApplyMove(31, velocity * elapsed, Vector3.zero, velocity);
                float before = actor.localPosition.x;
                now += dt;
                _world.Tick(dt);
                float step = actor.localPosition.x - before;
                worstLag = Mathf.Max(worstLag, Mathf.Abs(actor.localPosition.x - 9f * (elapsed + dt)));
                slowestStep = Mathf.Min(slowestStep, step);
                fastestStep = Mathf.Max(fastestStep, step);
            }

            // 一直贴着权威位置走;旧实现恒定落后 速度 x 插值时长 = 1.35。
            Assert.That(worstLag, Is.LessThan(0.05f));
            // 每帧步长恒定:不能每收到一个样本就"顿一下再冲一下"。
            Assert.That(slowestStep, Is.GreaterThan(9f * dt * 0.9f));
            Assert.That(fastestStep, Is.LessThan(9f * dt * 1.1f));
        }

        [Test]
        public void RemoteActor_SampleThatDisagreesWithTheDisplay_IsBlendedInWithoutASnap()
        {
            // 显示位置比权威样本超前 1 米(上一段外推过头):0.15 秒内匀速收敛,期间照常前进。
            const float dt = 1f / 60f;
            float now = 10f;
            _world = CreateWorld();
            _world.Clock = () => now;
            _world.SpawnActor(33, ActorKind.Player, 0, new Vector3(1f, 0f, 0f), Vector3.zero);
            var actor = _world.Actors[33].Go.transform;
            var velocity = new Vector3(9f, 0f, 0f);

            _world.ApplyMove(33, Vector3.zero, Vector3.zero, velocity);
            float largestStep = 0f;
            for (int frame = 0; frame < 18; frame++)
            {
                float before = actor.localPosition.x;
                now += dt;
                _world.Tick(dt);
                largestStep = Mathf.Max(largestStep, Mathf.Abs(actor.localPosition.x - before));
            }

            // 18 帧 = 0.3 秒,权威位置走到 2.7;误差已经收完。
            Assert.That(actor.localPosition.x, Is.EqualTo(9f * 18 * dt).Within(0.01f));
            // 没有瞬间拉回:单帧位移不超过正常步长。
            Assert.That(largestStep, Is.LessThanOrEqualTo(9f * dt + 0.001f));
        }

        [Test]
        public void RemoteActor_WithoutFurtherSamples_StopsCoastingAfterTheCap()
        {
            // 走着的人掉线 / 被服务端冻结时不会再有"停步"消息:最多按最后的速度滑行 1 秒。
            const float dt = 1f / 60f;
            float now = 20f;
            _world = CreateWorld();
            _world.Clock = () => now;
            _world.SpawnActor(34, ActorKind.Player, 0, Vector3.zero, Vector3.zero);
            var actor = _world.Actors[34].Go.transform;

            _world.ApplyMove(34, Vector3.zero, Vector3.zero, new Vector3(9f, 0f, 0f));
            for (int frame = 0; frame < 300; frame++) { now += dt; _world.Tick(dt); }

            // 5 秒过去:不加上限会走到 45。
            Assert.That(actor.localPosition.x, Is.GreaterThan(9f * (ActorWorld.MaxExtrapolationSeconds - 0.1f)));
            Assert.That(actor.localPosition.x, Is.LessThan(9f * (ActorWorld.MaxExtrapolationSeconds + 0.1f)));
        }

        [Test]
        public void RemoteActor_StopSample_SettlesExactlyOnTheReportedPoint()
        {
            const float dt = 1f / 60f;
            float now = 50f;
            _world = CreateWorld();
            _world.Clock = () => now;
            _world.SpawnActor(32, ActorKind.Player, 0, Vector3.zero, Vector3.zero);
            var actor = _world.Actors[32].Go.transform;
            var velocity = new Vector3(0f, 0f, 9f);

            _world.ApplyMove(32, Vector3.zero, Vector3.zero, velocity);
            for (int frame = 0; frame < 30; frame++) { now += dt; _world.Tick(dt); }
            var stop = new Vector3(0f, 0f, 4.5f);
            _world.ApplyMove(32, stop, Vector3.zero, Vector3.zero);
            for (int frame = 0; frame < 30; frame++) { now += dt; _world.Tick(dt); }

            Assert.That(Vector3.Distance(actor.localPosition, stop), Is.LessThan(0.001f));
        }

        [Test]
        public void Teleport_PreservesEnabledCharacterController()
        {
            _world = CreateWorld();
            _world.SpawnActor(21, ActorKind.Player, 0, Vector3.zero, Vector3.zero);
            var actor = _world.Actors[21].Go;
            actor.GetComponent<Collider>().enabled = false;
            var motor = actor.AddComponent<CharacterController>();
            motor.enabled = true;

            var target = new Vector3(12f, 1f, 18f);
            var euler = new Vector3(0f, 135f, 0f);
            _world.Teleport(21, target, euler);

            Assert.That(motor.enabled, Is.True);
            Assert.That(actor.transform.localPosition, Is.EqualTo(target));
            Assert.That(actor.transform.localEulerAngles.y, Is.EqualTo(euler.y).Within(0.01f));
            Assert.That(_world.Actors[21].HasTarget, Is.False);
        }

        [Test]
        public void Teleport_LocalTianyongActor_TreatsProtocolPositionAsFeet()
        {
            _world = CreateWorld();
            _world.SpawnActor(22, ActorKind.Player, 0, Vector3.zero, Vector3.zero);
            var actor = _world.Actors[22].Go;
            actor.GetComponent<Collider>().enabled = false;
            var motor = actor.AddComponent<CharacterController>();
            motor.height = 1.8f;
            motor.center = Vector3.zero;
            var movement = actor.AddComponent<TianyongPlayerController>();
            typeof(TianyongPlayerController)
                .GetField("_motor", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(movement, motor);
            _world.SetLocalPlayer(22);

            var feetTarget = new Vector3(20f, 0.25f, 25f);
            _world.Teleport(22, feetTarget, new Vector3(0f, 45f, 0f));

            Assert.That(movement.FeetPosition.x, Is.EqualTo(feetTarget.x).Within(0.001f));
            Assert.That(movement.FeetPosition.y, Is.EqualTo(feetTarget.y).Within(0.001f));
            Assert.That(movement.FeetPosition.z, Is.EqualTo(feetTarget.z).Within(0.001f));
            Assert.That(actor.transform.localEulerAngles.y, Is.EqualTo(45f).Within(0.01f));
        }

        [Test]
        public void Recolor_UsesPropertyBlockWithoutInstantiatingMaterial()
        {
            _world = CreateWorld();
            _world.SpawnActor(31, ActorKind.Player, 0, Vector3.zero, Vector3.zero);
            var renderer = _world.Actors[31].Go.GetComponent<Renderer>();
            var sharedMaterial = renderer.sharedMaterial;

            _world.SetLocalPlayer(31);

            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            Assert.That(renderer.sharedMaterial, Is.SameAs(sharedMaterial));
            var actual = properties.GetColor(Shader.PropertyToID("_Color"));
            var expected = new Color(0.2f, 0.9f, 0.3f);
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(0.00001f));
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(0.00001f));
            Assert.That(actual.b, Is.EqualTo(expected.b).Within(0.00001f));
            Assert.That(actual.a, Is.EqualTo(expected.a).Within(0.00001f));
        }

        [Test]
        public void MovementSend_WithoutConnectedGate_IsSafeNoOp()
        {
            var client = new GameClient("http://127.0.0.1:1");
            try
            {
                Assert.DoesNotThrow(() => client.SendMoveStart(
                    new Vector3(1f, 2f, 3f),
                    new Vector3(0f, 90f, 0f),
                    Vector3.forward));
                Assert.That(client.IsMoving, Is.False);

                Assert.DoesNotThrow(() => client.SendMoveSync(
                    new Vector3(2f, 2f, 4f),
                    new Vector3(0f, 90f, 0f),
                    Vector3.forward));
                Assert.DoesNotThrow(() => client.SendMoveStop(
                    new Vector3(2f, 2f, 4f),
                    new Vector3(0f, 90f, 0f)));
                Assert.That(client.IsMoving, Is.False);
            }
            finally
            {
                client.Disconnect();
                if (client.World.Root != null)
                    UnityEngine.Object.DestroyImmediate(client.World.Root.gameObject);
            }
        }

        [Test]
        public void MoveAckDiagnosticObservesRealDispatchSequenceAndAxesWithoutRequiringLocalSnap()
        {
            var client = new GameClient("http://127.0.0.1:1");
            try
            {
                uint observedSequence = 0;
                Vector3 observedPosition = default;
                client.OnMoveAcknowledged += (sequence, position) =>
                { observedSequence = sequence; observedPosition = position; };
                var ack = new MoveAckS2C
                {
                    InputSeq = 42,
                    ServerLocation = new Location { X = 7, Y = 3, Z = .05 }
                };
                var envelope = new MessageContent
                {
                    MessageId = MessageIds.NotifyMoveAck,
                    SerializedMessage = ack.ToByteString()
                };
                typeof(GameClient).GetMethod("DispatchInbound", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(client, new object[] { envelope });
                Assert.That(observedSequence, Is.EqualTo(42));
                Assert.That(observedPosition.x, Is.EqualTo(3f));
                Assert.That(observedPosition.y, Is.EqualTo(.05f).Within(.0001f));
                Assert.That(observedPosition.z, Is.EqualTo(7f));
                Assert.That(client.MoveAckCount, Is.EqualTo(1));
                Assert.That(client.MoveReconcileCount, Is.Zero, "真实137观测与是否需要本地回拉是两回事。");
            }
            finally
            {
                client.Disconnect();
                if (client.World.Root != null) UnityEngine.Object.DestroyImmediate(client.World.Root.gameObject);
            }
        }

        [Test]
        public void Disconnect_ClearsStateBeforeRaisingExactlyOneNotification()
        {
            var client = new GameClient("http://127.0.0.1:1");
            try
            {
                client.World.SpawnActor(41, ActorKind.Player, 0, Vector3.zero, Vector3.zero);
                typeof(GameClient)
                    .GetField("_disconnectNotificationSent", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.SetValue(client, false);

                var notifications = 0;
                client.OnDisconnected += () =>
                {
                    notifications++;
                    Assert.That(client.InGame, Is.False);
                    Assert.That(client.TokenVerified, Is.False);
                    Assert.That(client.IsMoving, Is.False);
                    Assert.That(client.IsGateReady, Is.False);
                    Assert.That(client.World.Actors, Is.Empty);
                };

                client.Disconnect();
                client.Disconnect();

                Assert.That(notifications, Is.EqualTo(1));
            }
            finally
            {
                client.Disconnect();
                if (client.World.Root != null)
                    UnityEngine.Object.DestroyImmediate(client.World.Root.gameObject);
            }
        }

        [Test]
        public void MovementEmptyReplies_AreConsumedWithoutFourHertzUnhandledLogs()
        {
            var client = new GameClient("http://127.0.0.1:1");
            var logs = new List<string>();
            client.OnLog += logs.Add;
            try
            {
                var dispatch = typeof(GameClient).GetMethod(
                    "DispatchInbound",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(dispatch, Is.Not.Null);

                // 移动类是单向消息:客户端发 id = 0,服务端的回执 / 错误信封也带 id = 0,按 message_id 交给推送处理器。
                foreach (var messageId in new[]
                         {
                             MessageIds.MoveStart,
                             MessageIds.MoveSync,
                             MessageIds.MoveStop,
                         })
                {
                    dispatch.Invoke(client, new object[]
                    {
                        new MessageContent { Id = 0, MessageId = messageId },
                    });
                }

                Assert.That(logs, Has.None.Contains("[unhandled]"),
                    "Expected Empty movement replies must not emit a main-thread stack trace.");

                dispatch.Invoke(client, new object[]
                {
                    new MessageContent
                    {
                        Id = 0,
                        MessageId = MessageIds.MoveSync,
                        ErrorMessage = new TipInfoMessage { Id = 42 },
                    },
                });
                Assert.That(logs, Has.Some.EqualTo("[movement] MoveSync rejected: tip=42"));

                dispatch.Invoke(client, new object[]
                {
                    new MessageContent { Id = 0, MessageId = uint.MaxValue },
                });
                Assert.That(logs, Has.Some.Contains($"[unhandled] message_id={uint.MaxValue}"),
                    "Unknown messages must remain observable.");

                // id != 0 却没有在途调用 = 迟到回包:只记日志,绝不交给同号的推送处理器。
                logs.Clear();
                dispatch.Invoke(client, new object[]
                {
                    new MessageContent
                    {
                        Id = 45,
                        MessageId = MessageIds.MoveSync,
                        ErrorMessage = new TipInfoMessage { Id = 7 },
                    },
                });
                Assert.That(logs, Has.Some.Contains("[rpc] late reply dropped id=45"));
                Assert.That(logs, Has.None.Contains("[movement]"),
                    "A late reply must not be dispatched as a push of the same message id.");
            }
            finally
            {
                client.Disconnect();
                if (client.World.Root != null)
                    UnityEngine.Object.DestroyImmediate(client.World.Root.gameObject);
            }
        }

        // ── 组队跟随由服务器驱动(服务端 docs/design/team-follow-server-trail.md §5)────────────────

        [Test]
        public void LocalActor_WhileServerDriven_ShowsTheServerMovesLikeARemoteActor()
        {
            // 被驱动时发给自己的 ActorMoveS2C 按远端角色同一套外推显示,不再被本地控制器的路径挡掉。
            const float dt = 1f / 60f;
            float now = 70f;
            _world = CreateWorld();
            _world.Clock = () => now;
            _world.SpawnActor(51, ActorKind.Player, 0, Vector3.zero, Vector3.zero);
            _world.SetLocalPlayer(51);
            var actor = _world.Actors[51].Go.transform;

            _world.SetLocalServerDriven(true);
            _world.ApplyMove(51, Vector3.zero, Vector3.zero, new Vector3(9f, 0f, 0f));
            for (int frame = 0; frame < 30; frame++) { now += dt; _world.Tick(dt); }

            Assert.That(actor.localPosition.x, Is.EqualTo(9f * 30 * dt).Within(0.01f));
        }

        [Test]
        public void LocalActor_ReleasedFromTheServerDrive_SettlesOnTheLastServerPointAndStaysThere()
        {
            const float dt = 1f / 60f;
            float now = 80f;
            _world = CreateWorld();
            _world.Clock = () => now;
            _world.SpawnActor(52, ActorKind.Player, 0, new Vector3(4.5f, 0f, 0f), Vector3.zero);
            _world.SetLocalPlayer(52);
            var actor = _world.Actors[52].Go.transform;
            _world.SetLocalServerDriven(true);

            // 服务端停止驱动前补发了停步;插值才走了一帧,停止驱动就到了。
            var stop = new Vector3(5f, 0f, 0f);
            _world.ApplyMove(52, stop, Vector3.zero, Vector3.zero);
            now += dt;
            _world.Tick(dt);
            Assert.That(actor.localPosition.x, Is.LessThan(stop.x - 0.1f), "前提:插值还没走完");

            _world.SetLocalServerDriven(false);
            Assert.That(Vector3.Distance(actor.localPosition, stop), Is.LessThan(0.001f), "交回本地控制时落在服务器最后给的位置");

            // 发给自己的移动与跟随状态到达先后不保证:停止驱动之后迟到的移动照旧不碰本地角色。
            _world.ApplyMove(52, new Vector3(20f, 0f, 0f), Vector3.zero, new Vector3(9f, 0f, 0f));
            for (int frame = 0; frame < 30; frame++) { now += dt; _world.Tick(dt); }
            Assert.That(Vector3.Distance(actor.localPosition, stop), Is.LessThan(0.001f));
        }

        [Test]
        public void Clear_DropsTheServerDrive()
        {
            _world = CreateWorld();
            _world.SpawnActor(53, ActorKind.Player, 0, Vector3.zero, Vector3.zero);
            _world.SetLocalPlayer(53);
            _world.SetLocalServerDriven(true);

            _world.Clear(); // 换场景 / 断线

            Assert.That(_world.LocalServerDriven, Is.False, "仍在跟随的,服务器在入场后会再推一次");
        }

        [Test]
        public void LocalController_WhileServerDriven_DoesNotMoveItselfAndOnlyHints()
        {
            _world = CreateWorld();
            _world.SpawnActor(54, ActorKind.Player, 0, Vector3.zero, Vector3.zero);
            var actor = _world.Actors[54].Go;
            var motor = actor.AddComponent<CharacterController>();
            var movement = actor.AddComponent<TianyongPlayerController>();
            typeof(TianyongPlayerController)
                .GetField("_motor", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(movement, motor);
            _world.SetLocalPlayer(54);
            var hints = 0;
            movement.FollowInputRejected += () => hints++;

            _world.SetLocalServerDriven(true);
            Assert.That(movement.ServerDriven, Is.True);
            Assert.That(motor.enabled, Is.False, "被驱动期间位置由 ActorWorld 写,CharacterController 不能把人拽回去");
            Assert.That(movement.SetDestination(new Vector3(3f, 0f, 3f)), Is.False);
            Assert.That(movement.PathDestination, Is.Null, "目的地没有被采纳");
            Assert.That(hints, Is.EqualTo(1), "点了地面只换一句提示");

            _world.SetLocalServerDriven(false);
            Assert.That(movement.ServerDriven, Is.False);
            Assert.That(motor.enabled, Is.True);
        }

        [Test]
        public void FollowStatePush_DrivesTheLocalActorUntilTheNextSceneEntry()
        {
            var client = new GameClient("http://127.0.0.1:1");
            try
            {
                var dispatch = typeof(GameClient).GetMethod(
                    "DispatchInbound",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(dispatch, Is.Not.Null);
                void Push(uint messageId, ByteString body) => dispatch.Invoke(client, new object[]
                {
                    new MessageContent { Id = 0, MessageId = messageId, SerializedMessage = body },
                });
                var driven = new TeamFollowStateS2C { Driven = true, LeaderEntity = 7, Slot = 1 };

                Push(SceneMovementClientPlayerRpc.NotifyTeamFollowStateMessageId, driven.ToByteString());
                Assert.That(client.TeamFollowDriven, Is.True);
                Assert.That(client.World.LocalServerDriven, Is.True);

                var entryBefore = client.SceneEntryEpoch;
                Push(MessageIds.NotifyEnterScene,
                    new EnterSceneS2C { SceneInfo = new SceneInfoComp { SceneId = 9 } }.ToByteString());
                Assert.That(client.TeamFollowDriven, Is.False, "换了场景:驱动作废,仍在跟随的服务器会再推");
                Assert.That(client.World.LocalServerDriven, Is.False);
                Assert.That(client.SceneEntryEpoch, Is.EqualTo(entryBefore + 1), "跟随声明按入场计数在新场景再说一次");

                Push(SceneMovementClientPlayerRpc.NotifyTeamFollowStateMessageId, driven.ToByteString());
                Push(SceneMovementClientPlayerRpc.NotifyTeamFollowStateMessageId,
                    new TeamFollowStateS2C { Driven = false, Reason = TeamFollowStopReason.LeftFollow }.ToByteString());
                Assert.That(client.TeamFollowDriven, Is.False);
                Assert.That(client.World.LocalServerDriven, Is.False);
            }
            finally
            {
                client.Disconnect();
                if (client.World.Root != null)
                    UnityEngine.Object.DestroyImmediate(client.World.Root.gameObject);
            }
        }

        [Test]
        public void FollowDriver_ShowsFollowingBeforeTeamSnapshotArrives_AndPreservesPreSnapshotAway()
        {
            var client = new GameClient("http://127.0.0.1:1");
            var driver = new TeamFollowDriver();
            try
            {
                var dispatch = typeof(GameClient).GetMethod(
                    "DispatchInbound",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(dispatch, Is.Not.Null);
                void Push(uint messageId, ByteString body) => dispatch.Invoke(client, new object[]
                {
                    new MessageContent { Id = 0, MessageId = messageId, SerializedMessage = body },
                });

                // 托管角色重登接回:服务器入场即补推 driven=true,此时 TeamClient 的 GetMyTeam 尚未回来(snapshot == null)。
                Push(SceneMovementClientPlayerRpc.NotifyTeamFollowStateMessageId,
                    new TeamFollowStateS2C { Driven = true, LeaderEntity = 7, Slot = 1 }.ToByteString());
                driver.Tick(client, null, allowed: true, now: 1f);
                Assert.That(driver.Status, Is.EqualTo(TeamFollowStatus.Following), "重登接回后立刻显示正在跟随");
                Assert.That(TeamHudPanel.CanToggleFollow(driver.Status, fresh: false, serviceAvailable: false), Is.True,
                    "视图尚未拉回也可立即点暂离");

                // 玩家在拿到队伍快照之前点「暂离」:首次队伍快照到达时必须保留这次暂离选择,不能被重置成跟随。
                driver.SetAway(true);
                driver.Tick(client, null, allowed: true, now: 1.1f);
                Assert.That(driver.Status, Is.EqualTo(TeamFollowStatus.Away));

                var firstTeam = new TeamSnapshot { TeamId = 77, LeaderId = 100 };
                firstTeam.Members.Add(new TeamRole { PlayerId = 100, JoinSeq = 1, IsLeader = true, IsOnline = true });
                firstTeam.Members.Add(new TeamRole { PlayerId = 200, JoinSeq = 2, IsLeader = false, IsOnline = true });
                driver.Tick(client, firstTeam, allowed: true, now: 1.2f);
                Assert.That(driver.Away, Is.True, "首次队伍快照到达不能抹掉用户在无快照窗口里点下的暂离");

                // 换到另一支队伍时照常复位暂离选择。
                var secondTeam = new TeamSnapshot { TeamId = 88, LeaderId = 100 };
                secondTeam.Members.Add(new TeamRole { PlayerId = 100, JoinSeq = 1, IsLeader = true, IsOnline = true });
                secondTeam.Members.Add(new TeamRole { PlayerId = 200, JoinSeq = 2, IsLeader = false, IsOnline = true });
                driver.Tick(client, secondTeam, allowed: true, now: 1.3f);
                Assert.That(driver.Away, Is.False, "切换到新队伍时复位暂离");
            }
            finally
            {
                driver.Release();
                client.Disconnect();
                if (client.World.Root != null)
                    UnityEngine.Object.DestroyImmediate(client.World.Root.gameObject);
            }
        }

        [Test]
        public void RemoteActor_RejectsNonFiniteMoveSamples_AndClampsHitchExtrapolationAtCap()
        {
            float now = 10f;
            _world = CreateWorld();
            _world.Clock = () => now;
            var origin = new Vector3(1f, 0f, 2f);
            _world.SpawnActor(99, ActorKind.Player, 0, origin, Vector3.zero);
            var actor = _world.Actors[99].Go.transform;

            _world.ApplyMove(99, new Vector3(float.NaN, 0f, 0f), Vector3.zero, Vector3.right);
            _world.ApplyMove(99, origin, Vector3.zero, new Vector3(float.PositiveInfinity, 0f, 0f));
            Assert.That(_world.Actors[99].HasTarget, Is.False);
            Assert.That(actor.localPosition, Is.EqualTo(origin));

            _world.ApplyMove(99, origin, Vector3.zero, new Vector3(9f, 0f, 0f));
            // 模拟单帧大卡顿 2.5s：外推仍严格封顶在 MaxExtrapolationSeconds (1s) 内。
            now += 2.5f;
            _world.Tick(2.5f);
            Assert.That(actor.localPosition.x, Is.EqualTo(origin.x + 9f * ActorWorld.MaxExtrapolationSeconds).Within(0.01f));
        }

        [Test]
        public void SmallMapVisualScale_InitializesAndRescalesCharacterControllerWithoutStepOffsetError()
        {
            var errors = new List<string>();
            void OnLog(string condition, string stackTrace, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                    errors.Add(condition);
            }

            Application.logMessageReceived += OnLog;
            try
            {
                _world = CreateWorld();
                float map40140Scale = 1f / 4.75f;
                _world.SetActorVisualScale(map40140Scale);
                _world.SpawnActor(101, ActorKind.Player, 0, Vector3.zero, Vector3.zero);
                var actor = _world.Actors[101].Go;
                var ctrl = actor.AddComponent<TianyongPlayerController>();
                ctrl.Initialize(null, null, null);

                Assert.That(ctrl.Motor, Is.Not.Null);
                Assert.That(actor.transform.localScale.y, Is.EqualTo(map40140Scale).Within(0.0001f));
                Assert.That(ctrl.Motor.stepOffset, Is.LessThanOrEqualTo(ctrl.Motor.height * map40140Scale * 0.5f));

                // 模拟从 1x 切回极小缩放地图：缩小时也应提前压低 stepOffset，避免 PhysX 报错。
                _world.SetActorVisualScale(1f);
                ctrl.Initialize(null, null, null);
                _world.SetActorVisualScale(0.1f);
                Assert.That(ctrl.Motor.stepOffset, Is.LessThanOrEqualTo(ctrl.Motor.height * 0.1f * 0.5f));
                Assert.That(errors, Is.Empty, string.Join("\n", errors));
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }
        }

        private static ActorWorld CreateWorld()
            => new($"[ActorWorld.Test.{Guid.NewGuid():N}]");
    }
}
