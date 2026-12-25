using System.Linq;
using Match;
using MmorpgClient.Game.Tournament;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.Tournament;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.Tests.EditMode.Tournament
{
    /// <summary>赛事窗口自己的显示规则：提示、倒计时、弹窗该不该重建、数据是不是所选那一季的。纯逻辑在 TournamentUiModelTests。</summary>
    public sealed class TournamentWindowTests
    {
        private const ulong Captain = 1001UL;

        private GameObject _host;
        private TournamentUiModel _model;
        private TournamentWindow _window;

        [SetUp]
        public void SetUp()
        {
            _host = new GameObject("TournamentWindowTestHost", typeof(RectTransform));
            _model = new TournamentUiModel();
            _window = new TournamentWindow(_host.transform, _model, null);
            _window.Show();
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(_host);

        private static TournamentOverviewSnapshot Overview(TournamentStage stage, TournamentMatchView activeMatch = null)
        {
            var squad = new TournamentSquadView
            {
                SquadId = 5001UL, SeasonId = 2u, Name = "云上问道", CaptainPlayerId = Captain,
                State = TournamentSquadState.Registered, MemberCount = 3u,
            };
            for (uint i = 0; i < 3u; i++)
            {
                squad.Members.Add(new TournamentMemberView
                {
                    PlayerId = Captain + i, PlayerName = $"道友{i + 1}", StarterSlot = i + 1u,
                    Role = i == 0u ? TournamentMemberRole.Captain : TournamentMemberRole.Starter,
                });
            }
            return TournamentOverviewSnapshot.FromResponse(new GetTournamentOverviewResponse
            {
                CurrentSeason = new TournamentSeasonView
                {
                    SeasonId = 2u, Stage = stage, Enabled = true, BattleTeamSize = 3u, RosterMaxSize = 4u,
                    QualifierStartMs = 200_000UL, KnockoutStartMs = 300_000UL, SettleStartMs = 400_000UL, EndMs = 500_000UL,
                },
                MySquad = squad,
                MyActiveMatch = activeMatch,
                ServerTimeMs = 150_000UL,
            }, 10f);
        }

        private void Render(TournamentOverviewSnapshot overview, bool isBusy = false, float now = 10f,
            TournamentPredictionBoardSnapshot board = null) =>
            _window.Render(overview, null, Captain, isBusy, string.Empty, now, predictionBoard: board);

        private TMP_Text FindLabel(string name) =>
            _window.Root.GetComponentsInChildren<TMP_Text>(true).Single(text => text.gameObject.name == name);

        private Button FindButton(string name) =>
            _window.Root.GetComponentsInChildren<Button>(true).Single(button => button.gameObject.name == name);

        private string AllText() =>
            string.Join("|", _window.Root.GetComponentsInChildren<TMP_Text>(true).Select(text => text.text));

        [Test]
        public void Toast_IsNotCarriedOverToTheNextOpening()
        {
            var toast = _window.Root.Find("ToastBanner").gameObject;
            _window.ShowToast("报名成功", isError: false, 10f);
            Assert.That(toast.activeSelf, Is.True);

            _window.Hide();
            _window.ShowToast("窗口关着时来的提示", isError: true, 11f);
            _window.Show();
            Assert.That(toast.activeSelf, Is.False, "计时只在窗口开着时走，留下的旧提示会在下次打开时冒出来");
        }

        [TestCase(TournamentStage.Registration)]
        [TestCase(TournamentStage.Qualifier)]
        [TestCase(TournamentStage.Knockout)]
        [TestCase(TournamentStage.Settled)]
        public void StageCountdown_ReadsTheSameAfterRenderAndTick(TournamentStage stage)
        {
            var overview = Overview(stage);
            Render(overview);
            // 过了 20 秒、过了阶段终点：整页重画与每半秒的刷新要写出同样的字，否则归零那一刻会来回跳
            foreach (float now in new[] { 30f, 99_999f })
            {
                Render(overview, now: now);
                string rendered = AllText();
                _window.Tick(now);
                Assert.That(AllText(), Is.EqualTo(rendered), $"now={now}");
            }
        }

        [Test]
        public void IntermissionModal_ShowsItsOwnMatchAndRebuildsWhenTheRequestReturns()
        {
            var match = new TournamentMatchView
            {
                MatchId = 8804UL, Phase = TournamentMatchPhase.Knockout, State = TournamentMatchState.Intermission,
                BestOf = 3u, CurrentGameIndex = 2u, WinsA = 1u,
                SquadAId = 5001UL, SquadAName = "云上问道", SquadBId = 6001UL, SquadBName = "玉衡星河",
            };
            // 从对阵树点开时，总览还是上一次拉的，里面没有这一场
            var stale = Overview(TournamentStage.Knockout);
            Render(stale);
            _model.OpenIntermissionModal(stale.MySquad, 3u, match);
            Render(stale, isBusy: true);
            Assert.That(FindLabel("SeriesInfo").text, Does.Contain("玉衡星河"));
            Assert.That(FindButton("InterSubmitBtn").interactable, Is.False, "有请求在途时先不让提交");

            Render(stale);
            Assert.That(FindButton("InterSubmitBtn").interactable, Is.True, "请求回来后按钮要亮回来");

            var ready = match.Clone();
            ready.ReadyA = true;
            Render(Overview(TournamentStage.Knockout, ready));
            Assert.That(FindButton("InterSubmitBtn").interactable, Is.False, "本队已就绪，不用再交一次");
        }

        [Test]
        public void PredictionBoard_OfAnotherSeasonIsShownAsSyncing()
        {
            var overview = Overview(TournamentStage.Knockout);
            _model.SelectedStandingsSeasonId = 1u;
            _model.OpenPredictionBoardModal();
            string syncing = UiText.Get(UiTextIds.UI_TOURNAMENT_0274);

            Render(overview, board: TournamentPredictionBoardSnapshot.FromResponse(new GetTournamentPredictionBoardResponse { SeasonId = 2u }));
            Assert.That(FindLabel("SumTxt").text, Is.EqualTo(syncing), "手上是第 2 季的，不能顶着第 1 季的标题显示");
            Render(overview, board: TournamentPredictionBoardSnapshot.FromResponse(new GetTournamentPredictionBoardResponse { SeasonId = 1u }));
            Assert.That(FindLabel("SumTxt").text, Is.Not.EqualTo(syncing));
        }

        [Test]
        public void OverviewWithoutASeason_ShowsNotOpen()
        {
            var noSeason = TournamentOverviewSnapshot.FromResponse(new GetTournamentOverviewResponse { ServerTimeMs = 150_000UL }, 10f);
            Assert.DoesNotThrow(() => Render(noSeason));
            Assert.That(AllText(), Does.Contain(UiText.Get(UiTextIds.UI_TOURNAMENT_0054)));
        }
    }
}
