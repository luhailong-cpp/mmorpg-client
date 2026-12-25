using System;
using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.TrialJournal;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.CoreLoop;
using MmorpgClient.UI.Ugui.Social;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.TrialJournal
{
    /// <summary>
    /// 战斗结算页嵌入式「试炼志行内提示条」（严格还原 D:\work\image\designs\trial-journal-ui-v1\previews\12-battle-result-hint.png）。
    /// 仅在存在有效 trial_journal_entry_id 时显示，不弹窗打断；点击「看试炼志」经宿主回调安全关闭结算并定位到对应关卡格；
    /// V3 胜局同步展示「发帖约战」次要按钮，一键生成权威约战帖草稿。
    /// </summary>
    public sealed class TrialJournalBattleResultHint
    {
        public const float BarWidth = 820f;
        public const float BarHeight = 82f;

        private readonly RectTransform _root;
        private readonly TMP_Text _headline;
        private readonly TMP_Text _subtitle;
        private readonly Button _shareButton;
        private readonly Button _openButton;
        private uint _entryId;
        private ulong _shareBattleId;
        private readonly Action<uint> _onOpen;

        public bool IsVisible => _root != null && _root.gameObject.activeSelf;

        public TrialJournalBattleResultHint(
            UnityEngine.Transform parent,
            float x,
            float y,
            Action<uint> onOpen)
        {
            _onOpen = onOpen;
            var plate = TrialJournalUiArt.SlicedOrTint("TrialJournalHintBar", parent,
                x, y, BarWidth, BarHeight, TrialJournalUiArt.LoadSkin("battle_result_hint_bar", "member_row"),
                TrialJournalUiArt.Paper, raycast: true);
            _root = (RectTransform)plate.transform;

            TrialJournalUiArt.SealMedallion("SealMedallion", _root,
                18f, 15f, 52f, lit: true, UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0053), 24f);

            _headline = TrialJournalUiArt.Label("Headline", _root, 88f, 14f, 512f, 30f,
                "", 20f, TrialJournalUiArt.Jade, bold: true);
            _subtitle = TrialJournalUiArt.Label("Subtitle", _root, 88f, 44f, 512f, 26f,
                "", 16f, TrialJournalUiArt.Sub);

            _shareButton = TrialJournalUiArt.SpriteButton("ShareTrialChallenge", _root,
                476f, 15f, 134f, 52f, UiText.Get(UiTextIds.UI_TRIALJOURNAL_0001), 18f,
                primary: true, interactable: true,
                onClick: HandleShareClicked);
            _shareButton.gameObject.SetActive(false);

            _openButton = TrialJournalUiArt.SpriteButton("OpenTrialJournal", _root,
                620f, 15f, 180f, 52f, UiText.Get(UiTextIds.GAME_BATTLE_0163), 19f,
                primary: false, interactable: true,
                onClick: () =>
                {
                    if (_entryId != 0u) _onOpen?.Invoke(_entryId);
                });
            Hide();
        }

        public bool ShowForRecovered(global::PlayerBattleResult result, global::TrialJournalSnapshot snapshot)
        {
            if (result == null || result.TrialJournalEntryId == 0u)
            {
                Hide();
                return false;
            }
            _entryId = result.TrialJournalEntryId;
            var entry = TrialJournalModels.FindEntry(snapshot, _entryId);
            string entryName = entry != null && !string.IsNullOrEmpty(entry.DisplayName)
                ? entry.DisplayName
                : UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0033,_entryId);
            int newlyLit = result.TrialNewlyLitSealIds?.Count ?? 0;
            _headline.text = newlyLit > 0 ? UiText.Format(UiTextIds.UI_TRIALJOURNAL_0002,entryName,newlyLit) : UiText.Format(UiTextIds.UI_TRIALJOURNAL_0003,entryName);

            string summary = TrialJournalModels.FormatBattleResultSummary(result, snapshot);
            if (string.IsNullOrEmpty(summary))
            {
                summary = snapshot != null && snapshot.Available
                    ? UiText.Format(UiTextIds.UI_TRIALJOURNAL_0004,snapshot.TotalPermanentLitSeals,snapshot.TotalPermanentSeals)
                    : UiText.Get(UiTextIds.UI_TRIALJOURNAL_0005);
            }
            _subtitle.text = summary;

            ulong battleId = result.TrialBattleId != 0ul ? result.TrialBattleId : result.BattleId;
            bool canShare = battleId != 0ul
                && BattleReportClient.CanWatchReplayFromRecovered(result)
                && IsPlayerVictory((eBattleOutcome)result.Outcome, result.TeamIndex)
                && !result.Fled;
            ConfigureShareButton(canShare ? battleId : 0ul);

            _root.gameObject.SetActive(true);
            _root.SetAsLastSibling();
            return true;
        }

        public bool ShowForLive(global::BattleEndS2C end, global::TrialJournalSnapshot snapshot)
        {
            var settlement = end?.Settlement;
            uint entryId = settlement?.TrialFacts?.JournalEntryId ?? 0u;
            if (entryId == 0u)
            {
                Hide();
                return false;
            }
            _entryId = entryId;
            var entry = TrialJournalModels.FindEntry(snapshot, _entryId);
            string entryName = entry != null && !string.IsNullOrEmpty(entry.DisplayName)
                ? entry.DisplayName
                : UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0033,_entryId);
            uint vowMask = settlement.TrialFacts.ChallengeVowMask & TrialJournalModels.VowMaskAll;
            _headline.text = vowMask != 0u
                ? UiText.Format(UiTextIds.UI_TRIALJOURNAL_0006,entryName,TrialJournalModels.CountVows(vowMask))
                : UiText.Format(UiTextIds.UI_TRIALJOURNAL_0007,entryName);
            _subtitle.text = vowMask != 0u
                ? UiText.Format(UiTextIds.UI_TRIALJOURNAL_0008,TrialJournalModels.FormatVowSummary(vowMask))
                : (snapshot != null && snapshot.Available
                    ? UiText.Format(UiTextIds.UI_TRIALJOURNAL_0009,snapshot.TotalPermanentLitSeals,snapshot.TotalPermanentSeals)
                    : UiText.Get(UiTextIds.UI_TRIALJOURNAL_0010));

            var mode = (Match.MatchMode)settlement.MatchMode;
            bool isPveTrial = mode == Match.MatchMode.PveSolo || mode == Match.MatchMode.PveTeam;
            bool canShare = settlement.BattleId != 0ul
                && isPveTrial
                && IsPlayerVictory(settlement.Outcome, settlement.PlayerTeamIndex)
                && !settlement.Fled;
            ConfigureShareButton(canShare ? settlement.BattleId : 0ul);

            _root.gameObject.SetActive(true);
            _root.SetAsLastSibling();
            return true;
        }

        public void SetVerticalPosition(float y)
        {
            if (_root != null) _root.anchoredPosition = new Vector2(_root.anchoredPosition.x, -y);
        }

        public void Hide()
        {
            _entryId = 0u;
            ConfigureShareButton(0ul);
            if (_root != null) _root.gameObject.SetActive(false);
        }

        private void ConfigureShareButton(ulong battleId)
        {
            _shareBattleId = battleId;
            bool showShare = battleId != 0ul;
            if (_shareButton != null) _shareButton.gameObject.SetActive(showShare);
            float textWidth = showShare ? 378f : 512f;
            if (_headline != null) _headline.rectTransform.sizeDelta = new Vector2(textWidth, 30f);
            if (_subtitle != null) _subtitle.rectTransform.sizeDelta = new Vector2(textWidth, 26f);
        }

        private void HandleShareClicked()
        {
            if (_shareBattleId == 0ul) return;
            var reports = BattleReportClient.Instance;
            if (reports == null)
            {
                CoreGameplayUiRoot.Instance?.ShowToast(UiText.Get(UiTextIds.UI_TRIALJOURNAL_0011));
                return;
            }
            reports.CreateTrialChallengeCard(_shareBattleId,
                card =>
                {
                    var snap = AppBootstrap.Instance?.GameClient?.TrialJournal?.Snapshot;
                    var entry = TrialJournalModels.FindEntry(snap, card.JournalEntryId);
                    string title = MmorpgClient.Game.Share.MiniGameDeepLinkModels.FormatTrialCardShareTitle(
                        entry?.DisplayName, card.TotalRounds);
                    string query = MmorpgClient.Game.Share.MiniGameDeepLinkModels.BuildQueryString(
                        MmorpgClient.Game.Share.DeepLinkShareKind.TrialChallengeCard, card.CardId);
                    string draft = TrialJournalModels.FormatChallengeCardChatDraft(card, snap);
                    bool sharedViaHost = MmorpgClient.Net.MiniGameShareBridge.ShareOrCopy(title, query, draft, out string shareToast);
                    BattleUiRoot.Instance?.FinishCoreSettlementForMaterialClaim();
                    if (sharedViaHost)
                    {
                        CoreGameplayUiRoot.Instance?.ShowToast(shareToast);
                    }
                    else if (SocialUiRoot.Instance == null || !SocialUiRoot.Instance.TryComposeTrialChallengeCard(draft))
                    {
                        CoreGameplayUiRoot.Instance?.ShowToast(shareToast);
                    }
                },
                err =>
                {
                    if (!string.IsNullOrEmpty(err))
                        CoreGameplayUiRoot.Instance?.ShowToast(err);
                });
        }

        private static bool IsPlayerVictory(eBattleOutcome outcome, uint teamIndex)
        {
            return (outcome == eBattleOutcome.BattleOutcomeSideAWin && teamIndex == 0u)
                || (outcome == eBattleOutcome.BattleOutcomeSideBWin && teamIndex == 1u);
        }
    }
}
