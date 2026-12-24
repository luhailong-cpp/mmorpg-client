using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Battle.Presentation;
using MmorpgClient.Net;
using MmorpgClient.Table;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.Tweening;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.Tests.EditMode.Battle
{
    /// <summary>直接覆盖正式 UI 使用的纯显示判定，可在无 Unity 引擎进程时执行。</summary>
    public sealed class BattleSkillTargetRangeTests
    {
        // 1001 是本人，1002 是队友，1003 是己方宠物；界面不能按单位种类排除友方宠物。
        [TestCase("enemy", 1001UL, 7u, false)]
        [TestCase("enemy", 1002UL, 7u, false)]
        [TestCase("enemy", 1003UL, 7u, false)]
        [TestCase("enemy", 2001UL, 9u, true)]
        [TestCase("ally", 1001UL, 7u, true)]
        [TestCase("ally", 1002UL, 7u, true)]
        [TestCase("ally", 1003UL, 7u, true)]
        [TestCase("ally", 2001UL, 9u, false)]
        [TestCase("self", 1001UL, 7u, true)]
        [TestCase("self", 1002UL, 7u, false)]
        [TestCase("self", 1003UL, 7u, false)]
        [TestCase("self", 2001UL, 9u, false)]
        [TestCase(null, 1001UL, 7u, true)]
        [TestCase(null, 2001UL, 9u, true)]
        [TestCase("", 1003UL, 7u, true)]
        [TestCase("legacy", 2001UL, 9u, true)]
        [TestCase("ALLY", 1003UL, 7u, true)]
        public void MetadataControlsOnlyTheVisibleTargetRange(string targetTeam, ulong targetId, uint team, bool expected)
        {
            Assert.That(BattleTargetPresentation.AllowsTarget(targetTeam, 1001, 7, targetId, team, false, false),
                Is.EqualTo(expected));
        }

        [TestCase("enemy", 2001UL, 9u)]
        [TestCase("ally", 1003UL, 7u)]
        [TestCase("self", 1001UL, 7u)]
        [TestCase(null, 2001UL, 9u)]
        public void DeadOrFledUnitsAreNeverHighlighted(string targetTeam, ulong targetId, uint team)
        {
            Assert.That(BattleTargetPresentation.AllowsTarget(targetTeam, 1001, 7, targetId, team, true, false), Is.False);
            Assert.That(BattleTargetPresentation.AllowsTarget(targetTeam, 1001, 7, targetId, team, false, true), Is.False);
        }

        [Test]
        public void UnknownActingIdentityCannotSelectSelf()
        {
            Assert.That(BattleTargetPresentation.AllowsTarget("self", 0, 7, 0, 7, false, false), Is.False);
        }

        [Test]
        public void OnlyConfiguredRevivalMaySelectADeadAllyAndNeverAFledUnit()
        {
            Assert.That(BattleTargetPresentation.AllowsTarget("ally", 1001, 7, 1002, 7, true, false, true), Is.True);
            Assert.That(BattleTargetPresentation.AllowsTarget("ally", 1001, 7, 1002, 7, true, false), Is.False);
            Assert.That(BattleTargetPresentation.AllowsTarget("ally", 1001, 7, 2001, 9, true, false, true), Is.False);
            Assert.That(BattleTargetPresentation.AllowsTarget("ally", 1001, 7, 1002, 7, true, true, true), Is.False);
        }

        // 下面两条用例里效果 id 直接当 BattleOp 用，只测规则，不依赖正式配表的技能 id。
        private static BuffTable EffectWithOpEqualToId(uint id) => new BuffTable { Id = id, BattleOp = id };

        [Test]
        public void ConfiguredTargetRulesMatchTheServer()
        {
            var self = new BattleActorState { ActorId = 1003, ActorType = eBattleActorType.BattleActorTypePet };
            var player = new BattleActorState { ActorId = 2001, ActorType = eBattleActorType.BattleActorTypePlayer };
            var pet = new BattleActorState { ActorId = 2003, ActorType = eBattleActorType.BattleActorTypePet };
            var boss = new BattleActorState { ActorId = 2004, ActorType = eBattleActorType.BattleActorTypeMonster, IsBoss = true };
            bool Allows(SkillTable skill, BattleActorState target) =>
                BattleTargetPresentation.AllowsConfiguredTarget(skill, EffectWithOpEqualToId, self.ActorId, target);

            var retreatPet = new SkillTable { BattleModel = 1, Effect = { 17u } };
            Assert.That(Allows(retreatPet, pet), Is.True);
            Assert.That(Allows(retreatPet, player), Is.False);
            Assert.That(Allows(retreatPet, boss), Is.False);

            var sacrificeHeal = new SkillTable { BattleModel = 1, HealthCostMode = 2, Effect = { 2u, 4u } };
            Assert.That(Allows(sacrificeHeal, self), Is.False);
            Assert.That(Allows(sacrificeHeal, player), Is.True);

            var mirrorCopy = new SkillTable { BattleModel = 1, Effect = { 26u } };
            Assert.That(Allows(mirrorCopy, boss), Is.False);
            Assert.That(Allows(mirrorCopy, player), Is.True);

            // 职业技能、旧技能与查不到的技能不受这组规则约束。
            Assert.That(Allows(new SkillTable { Effect = { 17u } }, player), Is.True);
            Assert.That(Allows(null, player), Is.True);
        }

        [Test]
        public void DirectDamageTargetCountUsesThePetColumnAndIgnoresSkillsWithoutDirectDamage()
        {
            uint Count(SkillTable skill, bool casterIsPet) =>
                BattleTargetPresentation.DirectDamageTargetCount(skill, EffectWithOpEqualToId, casterIsPet);

            var areaDamage = new SkillTable { BattleModel = 1, MaxTargets = 5, PetMaxTargets = 1, Effect = { 1u, 6u } };
            Assert.That(Count(areaDamage, false), Is.EqualTo(5u));
            Assert.That(Count(areaDamage, true), Is.EqualTo(1u));
            Assert.That(Count(new SkillTable { BattleModel = 1, MaxTargets = 5, PetMaxTargets = 1, Effect = { 27u } }, false),
                Is.EqualTo(5u), "蓄力后的直伤同样分主副目标");
            Assert.That(Count(new SkillTable { BattleModel = 1, MaxTargets = 5, PetMaxTargets = 2, Effect = { 13u } }, false),
                Is.EqualTo(0u), "群体控制没有直伤，不标聚火与溅射");
            Assert.That(Count(new SkillTable { MaxTargets = 3 }, false), Is.EqualTo(3u), "职业技能没有效果行");
            Assert.That(Count(null, false), Is.EqualTo(0u));
        }
    }

    /// <summary>真实 BattleScreen 的按钮、单位点击、快照和确认链路；只用假传输记录出站请求。</summary>
    public sealed class BattleSkillTargetSelectionTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private const ulong MyId = 1001, AllyId = 1002, PetId = 1003, EnemyId = 2001, DeadId = 2002, FledId = 2003;
        private const uint EnemySkill = 1101, SelfSkill = 1103, AllySkill = 1301, UnknownSkill = 999999;
        private GameObject _canvas;
        private BattleScreen _screen;
        private FakeBattleTransport _transport;
        private FakeBattleChannel _channel;
        private BattleStateS2C _state;
        private System.Action _restoreTables;

        [SetUp]
        public void SetUp()
        {
            MmorpgClient.Game.Skills.SkillBookClient.Instance?.Dispose();
            _canvas = new GameObject("BattleSkillTargetSelectionTests", typeof(RectTransform), typeof(Canvas));
            ((RectTransform)_canvas.transform).sizeDelta = new Vector2(2560, 1080);
            var ownerObject = new GameObject("InactiveBattleOwner");
            ownerObject.SetActive(false);
            ownerObject.transform.SetParent(_canvas.transform, false);
            var owner = ownerObject.AddComponent<BattleUiRoot>();
            owner.enabled = false;
            _transport = new FakeBattleTransport { PlayerId = MyId };
            _channel = new FakeBattleChannel { ReadyBattleId = 77 };
            var client = new BattleClient(_transport, _channel);
            typeof(BattleUiRoot).GetField("_client", Hidden).SetValue(owner, client);
            _state = CreateState();
            _transport.PushNotify(MessageIds.NotifyBattleStart, new BattleStartS2C { BattleId = 77, State = _state });
            _screen = new BattleScreen(owner, _canvas.transform);
            _screen.Open(_state, MyId);
            _screen.OnPhaseChanged(BattlePhase.WaitingAction);
            _screen.AbortPlayback();
            _transport.Calls.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            // EditMode 不调用面向运行场景的 BattleUnitView.Destroy；先清理 tween 再立即销毁测试画布。
            if (_screen != null)
            {
                _screen.Presenter.Dispose();
                foreach (var view in Views.Values)
                {
                    view.StopAction();
                    RealtimeTween.Kill(typeof(BattleUnitView).GetField("_idleToken", Hidden).GetValue(view));
                }
            }
            if (_canvas != null) Object.DestroyImmediate(_canvas);
            _restoreTables?.Invoke();
            _restoreTables = null;
        }

        [Test]
        public void ActionTimer_ShowsServerDeadline_AndStaysVisibleAfterSubmitting()
        {
            _state.ActionDeadlineMs = (ulong)(BattleUiWidgets.NowUnixMs() + 25000);
            _screen.ApplyState(_state);
            _screen.Tick();
            var timer = _canvas.transform.Find("BattleScreen/Hud/ActionTimer");
            var seconds = timer.Find("TimerText").GetComponent<TMPro.TMP_Text>();
            Assert.That(timer.gameObject.activeSelf, Is.True);
            Assert.That(seconds.text, Is.EqualTo("25"));
            Assert.That(timer.Find("SecondsUnit").GetComponent<TMPro.TMP_Text>().text, Is.EqualTo("秒"));

            // 自己提交后仍在等待其他玩家,倒计时继续显示同一个服务端截止时间。
            _screen.OnPhaseChanged(BattlePhase.Resolving);
            _screen.Tick();
            Assert.That(timer.gameObject.activeSelf, Is.True);
            Assert.That(seconds.text, Is.EqualTo("25"));

            _state.ActionDeadlineMs = (ulong)(BattleUiWidgets.NowUnixMs() - 1);
            _screen.ApplyState(_state);
            _screen.Tick();
            Assert.That(timer.gameObject.activeSelf, Is.True);
            Assert.That(seconds.text, Is.EqualTo("0"));

            _screen.OnPhaseChanged(BattlePhase.Ended);
            _screen.Tick();
            Assert.That(timer.gameObject.activeSelf, Is.False, "终局不留下空计时框");
        }

        [Test]
        public void CharacterAndOwnedPetSubmitSeparatelyAndPetCannotUsePlayerOnlyCommands()
        {
            var pet = _state.Actors.Single(a => a.ActorId == PetId);
            pet.OwnerPlayerId = MyId;
            pet.SkillTableIds.Add(SelfSkill);
            _state.PendingActorIds.Add(PetId);
            _screen.ApplyState(_state);
            Click("Cmd_Defend");
            var first = (SubmitBattleActionRequest)_transport.CallsOf(MessageIds.SubmitBattleAction)[0].Request;
            Assert.That(first.ActorId, Is.EqualTo(MyId));
            Assert.That(first.RoundIndex, Is.EqualTo(1));
            Assert.That(Button("Cmd_Item").interactable, Is.False);
            Assert.That(Button("Cmd_Flee").interactable, Is.False);
            Assert.That(Button("Cmd_Capture").interactable, Is.False);
            Pick(SelfSkill);
            AssertHighlight(SlotHighlight.Selected, PetId);
            Click("ConfirmAction");
            var second = (SubmitBattleActionRequest)_transport.CallsOf(MessageIds.SubmitBattleAction)[1].Request;
            Assert.That(second.ActorId, Is.EqualTo(PetId));
            Assert.That(second.Action.TargetId, Is.EqualTo(PetId));
            Assert.That(Button("Cmd_Defend").interactable, Is.False);
            _state.RoundIndex = 2;
            _screen.ApplyState(_state);
            Assert.That(Button("Cmd_Defend").interactable, Is.True);
        }

        [Test]
        public void RejectedSubmissionAllowsThatActorToChooseAgain()
        {
            Click("Cmd_Defend");
            _transport.CallsOf(MessageIds.SubmitBattleAction)[0].FailWith("rejected");
            Assert.That(Button("Cmd_Defend").interactable, Is.True);
        }

        [Test]
        public void OwnerConfirmsRecallOnlyAfterRetreatWaitEnds()
        {
            var pet = _state.Actors.Single(a => a.ActorId == PetId);
            pet.OwnerPlayerId = MyId;
            pet.Fled = true;
            pet.WithdrawUntilRound = 2;
            _screen.ApplyState(_state);
            Assert.That(Button("Cmd_Capture").interactable, Is.False);
            _state.RoundIndex = 2;
            _screen.ApplyState(_state);
            Click("Cmd_Capture");
            Assert.That(_transport.CallsOf(MessageIds.SubmitBattleAction), Is.Empty);
            Click("ConfirmAction");
            var recall = (SubmitBattleActionRequest)_transport.CallsOf(MessageIds.SubmitBattleAction).Single().Request;
            Assert.That(recall.ActorId, Is.EqualTo(MyId));
            Assert.That(recall.RoundIndex, Is.EqualTo(2));
            Assert.That(recall.Action.ActionType, Is.EqualTo(eBattleActionType.BattleActionRecallPet));
            Assert.That(recall.Action.TargetId, Is.EqualTo(PetId));
            Assert.That(Button("Cmd_Defend").interactable, Is.False);
        }

        [Test]
        public void DeadCharacterStaysVisibleAndRevivalRestoresPoseWhileDeadPetHides()
        {
            var character = _state.Actors.Single(a => a.ActorId == MyId);
            var pet = _state.Actors.Single(a => a.ActorId == PetId);
            character.IsDead = pet.IsDead = true;
            _screen.ApplyState(_state);
            var characterGroup = (CanvasGroup)typeof(BattleUnitView).GetField("_group", Hidden).GetValue(Views[MyId]);
            var petGroup = (CanvasGroup)typeof(BattleUnitView).GetField("_group", Hidden).GetValue(Views[PetId]);
            var body = (RectTransform)typeof(BattleUnitView).GetField("_bodyRect", Hidden).GetValue(Views[MyId]);
            Assert.That(characterGroup.alpha, Is.EqualTo(1));
            Assert.That(Quaternion.Angle(body.localRotation, Quaternion.identity), Is.GreaterThan(60));
            Assert.That(petGroup.alpha, Is.Zero);
            Views[MyId].ReviveDuringPlayback(50, 120);
            Assert.That(Views[MyId].IsDead, Is.False);
            Assert.That(Quaternion.Angle(body.localRotation, Quaternion.identity), Is.LessThan(1));
            Views[PetId].ReviveDuringPlayback(25, 100);
            Assert.That(petGroup.alpha, Is.EqualTo(1));
        }

        [Test]
        public void CaptureHighlightsOnlyEligibleMonstersAndRequiresTargetConfirmation()
        {
            _state.Actors.Single(actor => actor.ActorId == MyId).Level = 10;
            var monster = _state.Actors.Single(actor => actor.ActorId == EnemyId);
            monster.CapturePetTableId = 6;
            monster.CaptureMinLevel = 1;
            _screen.ApplyState(_state);
            Click("Cmd_Capture");
            AssertHighlight(SlotHighlight.Targetable, EnemyId);
            AssertHighlight(SlotHighlight.None, MyId, AllyId, PetId, DeadId, FledId);
            ClickUnit(EnemyId);
            Assert.That(_transport.CallsOf(MessageIds.SubmitBattleAction), Is.Empty);
            Click("ConfirmAction");
            var action = ((SubmitBattleActionRequest)_transport.CallsOf(MessageIds.SubmitBattleAction).Single().Request).Action;
            Assert.That(action.ActionType, Is.EqualTo(eBattleActionType.BattleActionCapture));
            Assert.That(action.TargetId, Is.EqualTo(EnemyId));
        }

        [Test]
        public void CaptureRejectsLevelLockedAndAlreadyCapturedTargets()
        {
            var monster = _state.Actors.Single(actor => actor.ActorId == EnemyId);
            monster.CapturePetTableId = 6;
            monster.CaptureMinLevel = 10;
            _state.Actors.Single(actor => actor.ActorId == MyId).Level = 1;
            _screen.ApplyState(_state);
            Assert.That(Button("Cmd_Capture").interactable, Is.False);
            monster.CaptureMinLevel = 1;
            _screen.ApplyState(_state);
            Click("Cmd_Capture");
            ClickUnit(EnemyId);
            monster.CapturedByPlayerId = AllyId;
            _screen.ApplyState(_state);
            Assert.That(IsVisible("ConfirmAction"), Is.False);
            Button("ConfirmAction").onClick.Invoke();
            Assert.That(_transport.CallsOf(MessageIds.SubmitBattleAction), Is.Empty);
        }

        [Test]
        public void ActionTimer_HidesWithoutDeadline_AndUsesPulledDeadlineOnReconnect()
        {
            var timer = _canvas.transform.Find("BattleScreen/Hud/ActionTimer");
            _state.ActionDeadlineMs = 0;
            _screen.ApplyState(_state);
            _screen.Tick();
            Assert.That(timer.gameObject.activeSelf, Is.False);

            // 补拉只显示剩余时间,不能重新从 25 开始。
            _state.ActionDeadlineMs = (ulong)(BattleUiWidgets.NowUnixMs() + 4000);
            _screen.ApplyState(_state);
            _screen.Tick();
            Assert.That(timer.gameObject.activeSelf, Is.True);
            Assert.That(timer.Find("TimerText").GetComponent<TMPro.TMP_Text>().text, Is.EqualTo("4"));
        }

        [Test]
        public void ActionTimer_ReopeningTheSameRoundKeepsTheRingInSync()
        {
            // 空阵容隔离计时行为,同回合重开无需销毁 EditMode 的头像和单位对象。
            var parent = new GameObject("ReopenedTimer", typeof(RectTransform));
            parent.transform.SetParent(_canvas.transform, false);
            var owner = _canvas.transform.Find("InactiveBattleOwner").GetComponent<BattleUiRoot>();
            var screen = new BattleScreen(owner, parent.transform);
            try
            {
                var state = new BattleStateS2C
                {
                    RoundIndex = 1,
                    ActionDeadlineMs = (ulong)(BattleUiWidgets.NowUnixMs() + 25000),
                };
                screen.Open(state, MyId);
                screen.AbortPlayback();

                // 截止时间没有变化,计时环仍须使用本次打开时的剩余时长。
                screen.Open(state, MyId);
                screen.AbortPlayback();
                screen.OnPhaseChanged(BattlePhase.WaitingAction);
                screen.Tick();
                var timer = parent.transform.Find("BattleScreen/Hud/ActionTimer");
                Assert.That(timer.Find("TimerText").GetComponent<TMPro.TMP_Text>().text, Is.EqualTo("25"));
                Assert.That(timer.Find("TimerRing").GetComponent<Image>().fillAmount, Is.GreaterThan(0.95f));
            }
            finally
            {
                screen.Presenter.Dispose();
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void EnemySkillUsesTheRealSkillButtonAndRejectsFriendlyClicks()
        {
            Click("Cmd_Spell");
            Click("Skill_" + EnemySkill);
            AssertHighlight(SlotHighlight.Targetable, EnemyId);
            AssertHighlight(SlotHighlight.None, MyId, AllyId, PetId, DeadId, FledId);
            ClickUnit(PetId);
            Assert.That(IsVisible("ConfirmAction"), Is.False);
            ClickUnit(EnemyId);
            Click("ConfirmAction");
            AssertSubmitted(EnemySkill, EnemyId);
        }

        [Test]
        public void MirrorCopyRejectsBossClicksAndExplainsWhy()
        {
            UseSkillRow(TurnPlan.MirrorCopySkillId, battleOp: 26u);
            var boss = _state.Actors.Single(actor => actor.ActorId == EnemyId);
            boss.IsBoss = true;
            _screen.ApplyState(_state);
            Pick(TurnPlan.MirrorCopySkillId);

            var labels = _canvas.GetComponentsInChildren<TMPro.TMP_Text>();
            Assert.That(labels.Single(label => label.name == "TargetHint").text,
                Is.EqualTo("请为【玄镜映法】选择敌方目标（首领不可复制）"));
            Assert.That(labels.Single(label => label.name == "TargetFocusLabel").text, Is.EqualTo("首领不可复制"));
            AssertHighlight(SlotHighlight.None, MyId, AllyId, PetId, EnemyId, DeadId, FledId);
            ClickUnit(EnemyId);
            Assert.That(IsVisible("ConfirmAction"), Is.False);
            Assert.That(_transport.CallsOf(MessageIds.SubmitBattleAction), Is.Empty);

            Pick(EnemySkill);
            AssertHighlight(SlotHighlight.Targetable, EnemyId);
            Assert.That(_canvas.GetComponentsInChildren<TMPro.TMP_Text>()
                .Any(label => label.name == "TargetFocusLabel"), Is.False);
        }

        [Test]
        public void RetreatSkillHighlightsOnlyEnemyPets()
        {
            UseSkillRow(EnemySkill, battleOp: 17u);
            Pick(EnemySkill);
            AssertHighlight(SlotHighlight.None, MyId, AllyId, PetId, EnemyId, DeadId, FledId);
            ClickUnit(EnemyId);
            Assert.That(IsVisible("ConfirmAction"), Is.False);

            _state.Actors.Single(actor => actor.ActorId == EnemyId).ActorType = eBattleActorType.BattleActorTypePet;
            _screen.ApplyState(_state);
            Pick(EnemySkill);
            AssertHighlight(SlotHighlight.Targetable, EnemyId);
            AssertHighlight(SlotHighlight.None, MyId, AllyId, PetId, DeadId, FledId);
        }

        [Test]
        public void MirrorCopySubmitsAgainstANonBossEnemy()
        {
            Pick(TurnPlan.MirrorCopySkillId);
            AssertHighlight(SlotHighlight.Targetable, EnemyId);
            AssertHighlight(SlotHighlight.None, MyId, AllyId, PetId, DeadId, FledId);
            ClickUnit(AllyId);
            Assert.That(IsVisible("ConfirmAction"), Is.False);
            ClickUnit(EnemyId);
            Click("ConfirmAction");
            AssertSubmitted(TurnPlan.MirrorCopySkillId, EnemyId);
        }

        [Test]
        public void AllySkillIncludesSelfTeammateAndPetAndRejectsEnemyClicks()
        {
            Pick(AllySkill);
            AssertHighlight(SlotHighlight.Targetable, MyId, AllyId, PetId);
            AssertHighlight(SlotHighlight.None, EnemyId, DeadId, FledId);
            ClickUnit(EnemyId);
            Assert.That(IsVisible("ConfirmAction"), Is.False);
            ClickUnit(PetId);
            Click("ConfirmAction");
            AssertSubmitted(AllySkill, PetId);
        }

        [Test]
        public void SelfSkillPreselectsOnlySelfAndWaitsForExplicitConfirmation()
        {
            Pick(SelfSkill);
            AssertHighlight(SlotHighlight.Selected, MyId);
            AssertHighlight(SlotHighlight.None, AllyId, PetId, EnemyId, DeadId, FledId);
            Assert.That(IsVisible("ConfirmAction"), Is.True);
            Assert.That(_transport.CallsOf(MessageIds.SubmitBattleAction), Is.Empty);
            ClickUnit(AllyId);
            AssertHighlight(SlotHighlight.Selected, MyId);
            Click("ConfirmAction");
            AssertSubmitted(SelfSkill, MyId);
        }

        [Test]
        public void SelfSkillPreselectsSelfEvenWhileATacticalPingIsArmed()
        {
            Click("PingBtn_0");
            Pick(SelfSkill);
            AssertHighlight(SlotHighlight.Selected, MyId);
            Assert.That(_transport.CallsOf(MessageIds.SendBattlePing), Is.Empty);
        }

        [Test]
        public void UnknownSkillMetadataKeepsLivingUnitsSelectable()
        {
            Pick(UnknownSkill);
            var detailCard = _canvas.transform.Find("BattleScreen/Hud/BattleSkillDetailCard").gameObject;
            Assert.That(detailCard.activeSelf, Is.False, "敌我双侧皆可选的未知目标技能不弹详情大卡压阵");
            AssertHighlight(SlotHighlight.Targetable, MyId, AllyId, PetId, EnemyId);
            AssertHighlight(SlotHighlight.None, DeadId, FledId);
            ClickUnit(AllyId);
            Click("ConfirmAction");
            AssertSubmitted(UnknownSkill, AllyId);
        }

        [Test]
        public void CancelClearsTheSelectionAndLateUnitClicksDoNotRestoreIt()
        {
            Pick(SelfSkill);
            Click("CancelAction");
            AssertHighlight(SlotHighlight.None, MyId, AllyId, PetId, EnemyId);
            ClickUnit(MyId);
            Button("ConfirmAction").onClick.Invoke();
            Assert.That(IsVisible("ConfirmAction"), Is.False);
            Assert.That(IsVisible("CancelAction"), Is.False);
            Assert.That(_transport.CallsOf(MessageIds.SubmitBattleAction), Is.Empty);
        }

        [Test]
        public void CancelDuringSkillCastReturnsToSkillPanelAndShowsSkillDetailCard()
        {
            Click("Cmd_Spell");
            Click("Skill_" + EnemySkill);

            var skillPanel = _canvas.transform.Find("BattleScreen/Hud/SkillPanel").gameObject;
            var detailCard = _canvas.transform.Find("BattleScreen/Hud/BattleSkillDetailCard").gameObject;
            var detailRect = (RectTransform)detailCard.transform;
            Assert.That(skillPanel.activeSelf, Is.False);
            Assert.That(detailCard.activeSelf, Is.True, "点击可施放技能进入选目标时应同步展示技能详情卡");
            Assert.That(detailRect.anchoredPosition.x, Is.EqualTo(BattleSkillDetailCard.LandscapeEnemyTargetRect.x).Within(0.1f),
                "敌方技能选目标时详情卡必须停靠右中非敌方侧，避免遮挡敌方单位点击区");
            Assert.That(detailCard.transform.Find("SkillDetailBackBtn").gameObject.activeSelf, Is.True);
            Assert.That(detailCard.transform.Find("SkillDetailDescViewport/SkillDetailDescContent/SkillDetailDescText")
                .GetComponent<TMPro.TMP_Text>().text, Is.Not.Empty);

            Click("CancelAction");

            AssertHighlight(SlotHighlight.None, MyId, AllyId, PetId, EnemyId);
            Assert.That(IsVisible("ConfirmAction"), Is.False);
            Assert.That(IsVisible("CancelAction"), Is.False);
            Assert.That(skillPanel.activeSelf, Is.True, "取消施法应返回上一层选技能列表");
            Assert.That(detailCard.activeSelf, Is.True, "返回技能列表时详情卡停靠在旁继续展示刚才查看的技能");
            Assert.That(detailRect.anchoredPosition.x, Is.EqualTo(BattleSkillDetailCard.LandscapePanelDockRect.x).Within(0.1f));
            Assert.That(detailCard.transform.Find("SkillDetailBackBtn").gameObject.activeSelf, Is.False);
            Assert.That(detailCard.transform.Find("SkillDetailCastBtn").gameObject.activeSelf, Is.True);

            // 切选友方技能时详情卡自动切到左侧非友方区，保证全部友方单位无遮挡可点击
            Pick(AllySkill);
            Assert.That(detailCard.activeSelf, Is.True);
            Assert.That(detailRect.anchoredPosition.x, Is.EqualTo(BattleSkillDetailCard.LandscapeAllyTargetRect.x).Within(0.1f),
                "友方技能选目标时详情卡必须停靠左中非友方侧，避免遮挡友方单位点击区");
            Click("CancelAction");

            // 从技能列表关闭按钮退出时，技能详情卡同步收起
            Click("SkillClose");
            Assert.That(skillPanel.activeSelf, Is.False);
            Assert.That(detailCard.activeSelf, Is.False);
        }

        [Test]
        public void CancelDuringBasicAttackReturnsToCommandRingWithoutOpeningSkillPanel()
        {
            Click("Cmd_Attack");
            AssertHighlight(SlotHighlight.Targetable, EnemyId);
            Click("CancelAction");

            var skillPanel = _canvas.transform.Find("BattleScreen/Hud/SkillPanel").gameObject;
            var detailCard = _canvas.transform.Find("BattleScreen/Hud/BattleSkillDetailCard").gameObject;
            AssertHighlight(SlotHighlight.None, MyId, AllyId, PetId, EnemyId);
            Assert.That(skillPanel.activeSelf, Is.False);
            Assert.That(detailCard.activeSelf, Is.False);
        }

        [Test]
        public void ClickingBlockedOrPassiveSkillInListShowsDetailCardWithoutEnteringTargetMode()
        {
            var me = _state.Actors.Single(a => a.ActorId == MyId);
            me.SkillBlockReasons[EnemySkill] = eBattleSkillBlockReason.BattleSkillBlockCooldown;
            me.SkillCooldownRounds[EnemySkill] = 2u;
            me.RuntimeSkills.Add(13005u);
            _screen.ApplyState(_state);

            Click("Cmd_Spell");
            Click("Skill_" + EnemySkill);

            var skillPanel = _canvas.transform.Find("BattleScreen/Hud/SkillPanel").gameObject;
            var detailCard = _canvas.transform.Find("BattleScreen/Hud/BattleSkillDetailCard").gameObject;
            Assert.That(skillPanel.activeSelf, Is.True, "点击冷却/禁用技能不应关闭技能列表");
            Assert.That(detailCard.activeSelf, Is.True, "点击冷却/禁用技能应弹出技能详情卡");
            Assert.That(IsVisible("CancelAction"), Is.False);
            Assert.That(detailCard.transform.Find("SkillDetailCastBtn").gameObject.activeSelf, Is.False);
            Assert.That(detailCard.transform.Find("SkillDetailStatusPill/SkillDetailStatusText")
                .GetComponent<TMPro.TMP_Text>().text, Does.Contain("2"));

            // 点击被动技能行同样展示详情卡
            var passiveRow = _canvas.transform.Find("BattleScreen/Hud/SkillPanel/SkillViewport/SkillContent/Passive_13005");
            Assert.That(passiveRow, Is.Not.Null);
            passiveRow.GetComponent<Button>().onClick.Invoke();
            Assert.That(skillPanel.activeSelf, Is.True);
            Assert.That(detailCard.activeSelf, Is.True);
            Assert.That(detailCard.transform.Find("SkillDetailCastBtn").gameObject.activeSelf, Is.False);
        }

        [Test]
        public void OpeningSkillListClearsSelfConfirmationBeforePickingAnotherSkill()
        {
            Pick(SelfSkill);
            Click("Cmd_Spell");
            Assert.That(IsVisible("ConfirmAction"), Is.False);
            AssertHighlight(SlotHighlight.None, MyId, AllyId, PetId, EnemyId);
            Click("Skill_" + EnemySkill);
            AssertHighlight(SlotHighlight.Targetable, EnemyId);
            Assert.That(IsVisible("ConfirmAction"), Is.False);
            ClickUnit(MyId);
            Assert.That(IsVisible("ConfirmAction"), Is.False);
            ClickUnit(EnemyId);
            Click("ConfirmAction");
            AssertSubmitted(EnemySkill, EnemyId);
        }

        [Test]
        public void SwitchingFromSelfSkillToAttackClearsTheSelectedSelf()
        {
            Pick(SelfSkill);
            Click("Cmd_Attack");
            Assert.That(IsVisible("ConfirmAction"), Is.False);
            AssertHighlight(SlotHighlight.None, MyId, PetId);
            AssertHighlight(SlotHighlight.Targetable, EnemyId);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SameRoundSnapshotInvalidatesDeadOrFledSelection(bool fled)
        {
            Pick(EnemySkill);
            ClickUnit(EnemyId);
            var next = _state.Clone();
            var target = next.Actors.Single(actor => actor.ActorId == EnemyId);
            target.IsDead = !fled;
            target.Fled = fled;
            _screen.ApplyState(next);
            AssertHighlight(SlotHighlight.None, EnemyId);
            Assert.That(IsVisible("ConfirmAction"), Is.False);
            ClickUnit(EnemyId);
            Button("ConfirmAction").onClick.Invoke();
            Assert.That(_transport.CallsOf(MessageIds.SubmitBattleAction), Is.Empty);
        }

        [Test]
        public void SameRoundSnapshotRestoresTheStillValidSelectionHighlight()
        {
            Pick(AllySkill);
            ClickUnit(PetId);
            _screen.ApplyState(_state.Clone());
            AssertHighlight(SlotHighlight.Selected, PetId);
            Assert.That(IsVisible("ConfirmAction"), Is.True);
        }

        [Test]
        public void PhaseChangeBlocksStaleConfirmationAndUnitClicks()
        {
            Pick(EnemySkill);
            ClickUnit(EnemyId);
            _screen.OnPhaseChanged(BattlePhase.Resolving);
            AssertSelectionHidden();
            ClickUnit(EnemyId);
            Button("ConfirmAction").onClick.Invoke();
            Assert.That(_transport.CallsOf(MessageIds.SubmitBattleAction), Is.Empty);
            _screen.OnPhaseChanged(BattlePhase.WaitingAction);
            AssertSelectionHidden();
        }

        [TestCase("dead")]
        [TestCase("fled")]
        [TestCase("submitted")]
        public void SameRoundActorCannotActClearsSelection(string reason)
        {
            Pick(EnemySkill);
            ClickUnit(EnemyId);
            var next = _state.Clone();
            var me = next.Actors.Single(actor => actor.ActorId == MyId);
            if (reason == "dead") me.IsDead = true;
            else if (reason == "fled") me.Fled = true;
            else
            {
                next.PendingActorIds.Clear();
                next.PendingActorIds.Add(AllyId);
            }
            _screen.ApplyState(next);
            AssertSelectionHidden();
            Button("ConfirmAction").onClick.Invoke();
            Assert.That(_transport.CallsOf(MessageIds.SubmitBattleAction), Is.Empty);
        }

        [Test]
        public void TemporaryChannelLossHidesControlsButRestoresTheSameSelectionWhenReady()
        {
            Pick(EnemySkill);
            ClickUnit(EnemyId);
            _channel.ReadyBattleId = 0;
            RefreshChannel();
            Assert.That(IsVisible("ConfirmAction"), Is.False);
            AssertHighlight(SlotHighlight.None, MyId, AllyId, PetId, EnemyId);
            Button("ConfirmAction").onClick.Invoke();
            Assert.That(_transport.CallsOf(MessageIds.SubmitBattleAction), Is.Empty);
            _channel.ReadyBattleId = 77;
            RefreshChannel();
            AssertHighlight(SlotHighlight.Selected, EnemyId);
            Assert.That(IsVisible("ConfirmAction"), Is.True);
            Assert.That(_transport.CallsOf(MessageIds.SubmitBattleAction), Is.Empty);
            Click("ConfirmAction");
            AssertSubmitted(EnemySkill, EnemyId);
        }

        [Test]
        public void PingFocusTagAndTelegraphLabelStackWithoutCoveringEachOther()
        {
            // 同一单位会同时挂三样:首领身上有回春预告,又被选为主目标、被队友标记。
            var plate = Views[EnemyId].Plate;
            (float Top, float Bottom) Range(string name)
            {
                var rect = (RectTransform)plate.Find(name);
                return (-rect.anchoredPosition.y, -rect.anchoredPosition.y + rect.sizeDelta.y);
            }
            Assert.That(Range("TacticalPingPlate").Bottom, Is.LessThanOrEqualTo(Range("TargetFocusPlate").Top + 0.01f));
            Assert.That(Range("TargetFocusPlate").Bottom, Is.LessThanOrEqualTo(Range("CoreTelegraphTargetLabel").Top + 0.01f));
        }

        private void AssertSelectionHidden()
        {
            AssertHighlight(SlotHighlight.None, MyId, AllyId, PetId, EnemyId);
            Assert.That(IsVisible("ConfirmAction"), Is.False);
            Assert.That(IsVisible("CancelAction"), Is.False);
        }

        private Dictionary<ulong, BattleUnitView> Views =>
            (Dictionary<ulong, BattleUnitView>)typeof(BattleScreen).GetField("_viewById", Hidden).GetValue(_screen);
        private Button Button(string name) => _canvas.GetComponentsInChildren<Button>(true).Single(button => button.name == name + "Plate");
        private bool IsVisible(string name) => Button(name).gameObject.activeInHierarchy;
        private void Click(string name)
        {
            var button = Button(name);
            Assert.That(button.gameObject.activeInHierarchy && button.IsInteractable(), Is.True, name);
            button.onClick.Invoke();
        }
        private void ClickUnit(ulong id) => Views[id].Root.Find("Hit").GetComponent<Button>().onClick.Invoke();
        // 个别用例直接调用技能卡绑定的回调，避免为无关的资源列表反复重建对象。
        private void Pick(uint id) => typeof(BattleScreen).GetMethod("OnSkillPicked", Hidden).Invoke(_screen, new object[] { id });
        /// <summary>把技能表换成只有这一行配置技能；TearDown 还原原来的表。</summary>
        private void UseSkillRow(uint skillId, uint battleOp)
        {
            byte[] skills = SkillTableManager.Instance.Container.ToByteArray();
            byte[] buffs = BuffTableManager.Instance.Container.ToByteArray();
            _restoreTables = () =>
            {
                SkillTableManager.Instance.LoadFromBytes(skills);
                BuffTableManager.Instance.LoadFromBytes(buffs);
            };
            const uint effectId = 1u;
            SkillTableManager.Instance.LoadFromBytes(new SkillTableData
            {
                Data = { new SkillTable { Id = skillId, BattleModel = 1, Effect = { effectId } } },
            }.ToByteArray());
            BuffTableManager.Instance.LoadFromBytes(new BuffTableData
            {
                Data = { new BuffTable { Id = effectId, BattleOp = battleOp } },
            }.ToByteArray());
        }
        private void RefreshChannel() => typeof(BattleScreen).GetMethod("RefreshChannelState", Hidden).Invoke(_screen, null);
        private void AssertHighlight(SlotHighlight expected, params ulong[] ids)
        {
            foreach (var id in ids) Assert.That(Views[id].Highlight, Is.EqualTo(expected), "actor " + id);
        }
        private void AssertSubmitted(uint skillId, ulong targetId)
        {
            var calls = _transport.CallsOf(MessageIds.SubmitBattleAction);
            Assert.That(calls.Count, Is.EqualTo(1));
            var action = ((SubmitBattleActionRequest)calls[0].Request).Action;
            Assert.That(action.ActionType, Is.EqualTo(eBattleActionType.BattleActionSkill));
            Assert.That(action.SkillTableId, Is.EqualTo(skillId));
            Assert.That(action.TargetId, Is.EqualTo(targetId));
        }
        private static BattleStateS2C CreateState()
        {
            var state = new BattleStateS2C { BattleId = 77, RoundIndex = 1 };
            state.PendingActorIds.Add(MyId);
            state.Actors.Add(Actor(MyId, 0, eBattleActorType.BattleActorTypePlayer));
            state.Actors.Add(Actor(AllyId, 0, eBattleActorType.BattleActorTypePlayer));
            state.Actors.Add(Actor(PetId, 0, eBattleActorType.BattleActorTypePet));
            state.Actors.Add(Actor(EnemyId, 1, eBattleActorType.BattleActorTypeMonster));
            state.Actors.Add(Actor(DeadId, 1, eBattleActorType.BattleActorTypeMonster));
            state.Actors.Add(Actor(FledId, 1, eBattleActorType.BattleActorTypeMonster));
            state.Actors[0].SkillTableIds.Add(new[] { EnemySkill, SelfSkill, AllySkill, UnknownSkill, TurnPlan.MirrorCopySkillId });
            state.Actors[4].IsDead = true;
            state.Actors[5].Fled = true;
            return state;
        }
        private static BattleActorState Actor(ulong id, uint team, eBattleActorType type) => new BattleActorState
        {
            ActorId = id, TeamIndex = team, ActorType = type, Name = "目标" + id,
            Attributes = new BaseAttributesComp { Health = 100, Mana = 100 }, MaxHealth = 100, MaxMana = 100,
        };
    }
}
