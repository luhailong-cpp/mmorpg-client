using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Share;
using MmorpgClient.Localization;
using MmorpgClient.Net;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.CoreLoop;
using MmorpgClient.UI.Ugui.TrialJournal;
using UnityEngine;

namespace MmorpgClient.UI.Share
{
    /// <summary>
    /// 微信/抖音小游戏分享 query 直达与游戏内口令（#TJC: / #BR: / #DUEL:）统一路由器：
    /// - 捕获冷启动 getLaunchOptionsSync().query 与热启动 onShow(res.query)；
    /// - 在未进场或战斗进行中时缓存 _pendingIntent，待角色正式落场景且不在战斗中自动派发；
    /// - 同时支持玩家点击「口令直达」从剪贴板或文本立即跳转约战帖、战报回放或 1V1 切磋应战弹窗。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MiniGameDeepLinkCoordinator : MonoBehaviour
    {
        public static MiniGameDeepLinkCoordinator Instance { get; private set; }

        public bool HasPendingOrRecentIntent =>
            _pendingIntent.IsValid ||
            (_lastDispatchedRealtime > -900f &&
             Time.realtimeSinceStartup - _lastDispatchedRealtime >= 0f &&
             Time.realtimeSinceStartup - _lastDispatchedRealtime < 2.0f);

        private AppBootstrap _bootstrap;
        private GameClient _boundGame;
        private DeepLinkShareIntent _pendingIntent;
        private DeepLinkShareIntent _lastDispatchedIntent;
        private float _lastDispatchedRealtime = -999f;

        public static MiniGameDeepLinkCoordinator Attach(AppBootstrap bootstrap)
        {
            if (bootstrap == null) return null;
            var existing = bootstrap.GetComponent<MiniGameDeepLinkCoordinator>();
            if (existing != null)
            {
                existing.BindBootstrap(bootstrap);
                return existing;
            }
            var comp = bootstrap.gameObject.AddComponent<MiniGameDeepLinkCoordinator>();
            comp.BindBootstrap(bootstrap);
            return comp;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            MiniGameShareBridge.Initialize();
            MiniGameShareBridge.OnHostQueryReceived += HandleHostQueryReceived;

            string initial = MiniGameShareBridge.ConsumeInitialQuery();
            if (!string.IsNullOrWhiteSpace(initial))
                HandleHostQueryReceived(initial);
        }

        private void OnDestroy()
        {
            MiniGameShareBridge.OnHostQueryReceived -= HandleHostQueryReceived;
            UnbindGame();
            if (Instance == this) Instance = null;
        }

        private void BindBootstrap(AppBootstrap bootstrap)
        {
            _bootstrap = bootstrap;
            RebindGame(bootstrap?.GameClient);
        }

        private void RebindGame(GameClient game)
        {
            if (ReferenceEquals(_boundGame, game)) return;
            UnbindGame();
            _boundGame = game;
            if (_boundGame != null)
                _boundGame.OnSceneEntered += HandleSceneEntered;
        }

        private void UnbindGame()
        {
            if (_boundGame != null)
            {
                _boundGame.OnSceneEntered -= HandleSceneEntered;
                _boundGame = null;
            }
        }

        private void HandleHostQueryReceived(string rawQuery)
        {
            if (MiniGameDeepLinkModels.TryParseAny(rawQuery, out var intent) && intent.IsValid)
            {
                QueueOrDispatchIntent(intent);
            }
        }

        private void HandleSceneEntered(SceneInfoComp _)
        {
            TryFlushPendingIntent();
        }

        private void Update()
        {
            if (_bootstrap != null && !ReferenceEquals(_boundGame, _bootstrap.GameClient))
                RebindGame(_bootstrap.GameClient);

            if (_pendingIntent.IsValid)
                TryFlushPendingIntent();
        }

        /// <summary>供游戏内「口令直达」按钮调用：优先解析传入文本，为空时读取系统/宿主剪贴板。</summary>
        public bool TryDispatchFromTextOrClipboard(string explicitText = null)
        {
            string source = !string.IsNullOrWhiteSpace(explicitText)
                ? explicitText
                : MiniGameShareBridge.ReadClipboard();

            if (!MiniGameDeepLinkModels.TryParseAny(source, out var intent) || !intent.IsValid)
            {
                ShowToast(UiText.Get(UiTextIds.GAME_SHARE_CODE_INVALID));
                return false;
            }
            QueueOrDispatchIntent(intent, allowImmediateRepeat: true);
            return true;
        }

        public void QueueOrDispatchIntent(DeepLinkShareIntent intent, bool allowImmediateRepeat = false)
        {
            if (!intent.IsValid) return;
            if (!allowImmediateRepeat
                && intent.Equals(_lastDispatchedIntent)
                && Time.realtimeSinceStartup - _lastDispatchedRealtime < 2.5f)
            {
                return;
            }
            _pendingIntent = intent;
            TryFlushPendingIntent();
        }

        private void TryFlushPendingIntent()
        {
            if (!_pendingIntent.IsValid) return;
            var game = _boundGame ?? AppBootstrap.Instance?.GameClient;
            if (game == null || !game.InGame || !game.IsGateReady || game.CurrentSceneConfigId == 0u)
                return;
            if (game.Battle != null && game.Battle.Phase != BattlePhase.None)
                return;
            if (BattleUiRoot.Instance?.IsBattleLayerVisible == true)
                return;

            var intent = _pendingIntent;
            _pendingIntent = default;
            _lastDispatchedIntent = intent;
            _lastDispatchedRealtime = Time.realtimeSinceStartup;
            DispatchNow(game, intent);
        }

        private static void DispatchNow(GameClient game, DeepLinkShareIntent intent)
        {
            switch (intent.Kind)
            {
                case DeepLinkShareKind.TrialChallengeCard:
                {
                    var reports = BattleReportClient.Instance;
                    if (reports == null) return;
                    reports.GetTrialChallengeCard(intent.TargetId,
                        card =>
                        {
                            TrialJournalUiRoot.EnsureSpawned();
                            TrialJournalUiRoot.Instance?.OpenForChallengeCard(card);
                        },
                        err =>
                        {
                            if (!string.IsNullOrEmpty(err)) ShowToast(err);
                        });
                    break;
                }
                case DeepLinkShareKind.BattleReport:
                {
                    var reports = BattleReportClient.Instance;
                    if (reports == null) return;
                    if (reports.FetchSharedBattleReplay(intent.TargetId))
                        ShowToast(UiText.Get(UiTextIds.UI_BATTLE_0107));
                    break;
                }
                case DeepLinkShareKind.OpenDuelInvite:
                {
                    var battle = game?.Battle;
                    if (battle == null) return;
                    battle.FetchOpenChallengeInvite(intent.TargetId,
                        invite =>
                        {
                            if (invite.ChallengerId != 0ul && invite.ChallengerId == game.PlayerId)
                            {
                                string token = MiniGameDeepLinkModels.BuildChatToken(DeepLinkShareKind.OpenDuelInvite, invite.ChallengeId);
                                MiniGameShareBridge.CopyToClipboard(token);
                                ShowToast(UiText.Get(UiTextIds.GAME_SHARE_DUEL_SELF_TIP));
                                return;
                            }
                            if (CoreGameplayUiRoot.Instance != null)
                                CoreGameplayUiRoot.Instance.CloseCurrent();
                            BattleUiRoot.Instance?.ShowOpenChallengeInvite(invite);
                        },
                        err =>
                        {
                            if (!string.IsNullOrEmpty(err)) ShowToast(err);
                        });
                    break;
                }
            }
        }

        private static void ShowToast(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            if (CoreGameplayUiRoot.Instance != null)
                CoreGameplayUiRoot.Instance.ShowToast(message);
            else
                BattleUiRoot.Instance?.ShowToast(message);
        }
    }
}
