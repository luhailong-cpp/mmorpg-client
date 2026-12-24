using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Ranked;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.TeamStyle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 切磋挑战弹窗（统一对齐 team-ui-v2 居中宣纸金玉窗壳，支持横竖屏安全区 1:1 自适应）：
    /// OnChallengeInvite 时弹出，显示挑战者名 + 自定义规则摘要 + 公平模板下的应战者预设选择 + 倒计时 + 应战/拒绝按钮。
    /// </summary>
    public sealed class BattleChallengePopup
    {
        private const float PanelW = 860f;
        private const float PanelH = 540f;

        private static readonly uint[] CharPresetIds = { 101u, 102u, 103u };
        private static readonly uint[] CharPresetTextIds =
        {
            UiTextIds.BATTLE_CHALLENGE_CHAR_PRESET_101,
            UiTextIds.BATTLE_CHALLENGE_CHAR_PRESET_102,
            UiTextIds.BATTLE_CHALLENGE_CHAR_PRESET_103,
        };
        private static readonly uint[] PetPresetIds = { 201u, 202u, 203u };
        private static readonly uint[] PetPresetTextIds =
        {
            UiTextIds.BATTLE_CHALLENGE_PET_PRESET_201,
            UiTextIds.BATTLE_CHALLENGE_PET_PRESET_202,
            UiTextIds.BATTLE_CHALLENGE_PET_PRESET_203,
        };

        private readonly BattleUiRoot _owner;
        private readonly RectTransform _root;
        private readonly Image _rematchIcon;
        private readonly TMP_Text _titleText;
        private readonly TMP_Text _bodyText;
        private readonly TMP_Text _rulesText;
        private readonly TMP_Text _countdownText;
        private readonly TMP_Text _presetHintText;
        private readonly GameObject _presetRowRoot;
        private readonly RectTransform _loadoutRowRoot;
        private readonly UiTextButton[] _charButtons = new UiTextButton[3];
        private readonly UiTextButton[] _petButtons = new UiTextButton[3];
        private readonly UiTextButton _acceptButton;
        private readonly UiTextButton _declineButton;

        private Match.ChallengeInviteS2C _activeInvite;
        private ulong _challengeId;
        private ulong _expiresAtMs;
        private bool _isRankedRematch;
        private bool _useFreePreset;
        private bool _isSkillClone;
        private uint _responderCharPreset = 101u;
        private uint _responderPetPreset = RankedFormatting.DefaultPetPresetId;

        public bool IsVisible => _root != null && _root.gameObject.activeSelf;

        public BattleChallengePopup(BattleUiRoot owner, UnityEngine.Transform parent)
        {
            _owner = owner;

            _root = QdaoUguiFactory.CreateCenteredRect("BattleChallengePopup", parent, PanelW, PanelH);
            var bg = _root.gameObject.AddComponent<Image>();
            bg.raycastTarget = true;
            QdaoMaster1to1.AttachSafeFit(_root, PanelW + 96f, PanelH + 110f);

            var rematchIconSprite = SeasonEconomyUiArt.LoadRankedPlayV7Asset("icon_rematch_swords");
            if (rematchIconSprite != null)
            {
                _rematchIcon = QdaoUguiFactory.CreateImage("RematchIcon", _root, 54f, 68f, 36f, 36f, rematchIconSprite, false);
                _rematchIcon.preserveAspect = true;
                _rematchIcon.gameObject.SetActive(false);
            }

            _titleText = QdaoUguiFactory.CreateText("Title", _root, 0f, 20f, PanelW, 46f,
                UiText.Get(UiTextIds.BATTLE_CHALLENGE_TITLE), 34f, BattleFidelityArt.Ivory, TextAlignmentOptions.Center);

            QdaoTeamWindowShell.CreateCard(_root, "ChallengeSummaryCard", 36f, 64f, PanelW - 72f, 154f);
            _bodyText = QdaoUguiFactory.CreateText("Body", _root, 56f, 76f, PanelW - 112f, 44f,
                string.Empty, 25f, BattleFidelityArt.Ink, TextAlignmentOptions.Center);
            _rulesText = QdaoUguiFactory.CreateText("Rules", _root, 56f, 124f, PanelW - 112f, 42f,
                string.Empty, 20f, QdaoUguiTheme.Html("#8E5A1B"), TextAlignmentOptions.Center);
            _countdownText = QdaoUguiFactory.CreateText("Countdown", _root, 56f, 168f, PanelW - 112f, 36f,
                string.Empty, 21f, BattleFidelityArt.Muted, TextAlignmentOptions.Center);

            var presetRect = QdaoUguiFactory.CreateRect("PresetRow", _root, 36f, 232f, PanelW - 72f, 164f);
            QdaoTeamWindowShell.CreateCard(presetRect, "PresetCardBg", 0f, 0f, PanelW - 72f, 164f);
            _presetRowRoot = presetRect.gameObject;
            _loadoutRowRoot = QdaoUguiFactory.CreateRect("LoadoutRow", _root, 36f, 240f, PanelW - 72f, 144f);
            _loadoutRowRoot.gameObject.SetActive(false);

            _presetHintText = QdaoUguiFactory.CreateText("PresetHint", presetRect, 16f, 10f, PanelW - 104f, 28f,
                UiText.Get(UiTextIds.BATTLE_CHALLENGE_PRESET_HINT), 18f, BattleFidelityArt.Muted, TextAlignmentOptions.Center);
            for (int i = 0; i < 3; ++i)
            {
                uint cid = CharPresetIds[i];
                _charButtons[i] = BattleUiWidgets.CreateTextButton("CharPreset_" + cid, presetRect,
                    30f + i * 252f, 46f, 224f, 48f, UiText.Get(CharPresetTextIds[i]), 19f, Color.white, BattleFidelityArt.Ink);
                _charButtons[i].Button.onClick.AddListener(() => { _responderCharPreset = cid; RefreshPresetHighlight(); });
            }
            for (int i = 0; i < 3; ++i)
            {
                uint pid = PetPresetIds[i];
                _petButtons[i] = BattleUiWidgets.CreateTextButton("PetPreset_" + pid, presetRect,
                    30f + i * 252f, 104f, 224f, 48f, UiText.Get(PetPresetTextIds[i]), 19f, Color.white, BattleFidelityArt.Ink);
                _petButtons[i].Button.onClick.AddListener(() => { _responderPetPreset = pid; RefreshPresetHighlight(); });
            }

            _acceptButton = BattleUiWidgets.CreateTextButton("Accept", _root, 128f, 424f, 272f, 76f,
                UiText.Get(UiTextIds.BATTLE_CHALLENGE_ACCEPT), 28f, Color.white, BattleFidelityArt.Ivory);
            _acceptButton.Button.onClick.AddListener(() => Respond(true));

            _declineButton = BattleUiWidgets.CreateTextButton("Decline", _root, 460f, 424f, 272f, 76f,
                UiText.Get(UiTextIds.BATTLE_CHALLENGE_DECLINE), 28f, Color.white, BattleFidelityArt.Ink);
            _declineButton.Button.onClick.AddListener(() => Respond(false));

            BattleFidelityArt.ApplyPanel(_root);
            BattleFidelityArt.SetButtonSelected(_acceptButton, true);
            BattleFidelityArt.SetButtonSelected(_declineButton, false);
            RefreshPresetHighlight();
            HideSilently();
        }

        public void Show(Match.ChallengeInviteS2C invite)
        {
            if (invite == null || _root == null) return;
            _activeInvite = invite;
            _challengeId = invite.ChallengeId;
            _expiresAtMs = invite.ExpiresAtMs;
            _useFreePreset = invite.CustomRules != null && invite.CustomRules.UseFreePreset;
            _isSkillClone = invite.CustomRules != null && invite.CustomRules.SkillCloneRule != SkillCloneRuleKind.SkillCloneNone;
            _isRankedRematch = invite.CustomRules != null && invite.CustomRules.RematchSourceBattleId != 0UL;
            _responderCharPreset = RankedFormatting.DefaultCharacterPresetId;
            _responderPetPreset = RankedFormatting.DefaultPetPresetId;
            for (int i = 0; i < 3; ++i)
            {
                _charButtons[i]?.Rect?.gameObject.SetActive(RankedFormatting.IsPresetOfferedForPvpTeamSize(CharPresetIds[i], 1u));
                _petButtons[i]?.Rect?.gameObject.SetActive(RankedFormatting.IsPresetOfferedForPvpTeamSize(PetPresetIds[i], 1u));
            }
            if (_rematchIcon != null) _rematchIcon.gameObject.SetActive(_isRankedRematch);
            if (_countdownText != null) _countdownText.text = string.Empty;
            if (_presetRowRoot != null) _presetRowRoot.SetActive(_useFreePreset && !_isSkillClone);
            if (_loadoutRowRoot != null) _loadoutRowRoot.gameObject.SetActive(!_useFreePreset && !_isSkillClone);
            RefreshLocalizedTexts();
            RefreshPresetHighlight();
            _root.gameObject.SetActive(true);
            if (!_useFreePreset && !_isSkillClone)
            {
                PreBattleLoadoutQuickBar.EnsureRequested(_owner?.Features);
                RefreshLoadoutBar();
            }
            _owner?.RefreshModalDim();
        }

        /// <summary>运行期切换语种时即时重绘本弹窗的静态按钮与当前邀请动态文本。</summary>
        public void RefreshLocalizedTexts()
        {
            if (_presetHintText != null)
                _presetHintText.text = UiText.Get(UiTextIds.BATTLE_CHALLENGE_PRESET_HINT);
            for (int i = 0; i < 3; ++i)
            {
                _charButtons[i]?.SetText(UiText.Get(CharPresetTextIds[i]));
                _petButtons[i]?.SetText(UiText.Get(PetPresetTextIds[i]));
            }
            _acceptButton?.SetText(UiText.Get(UiTextIds.BATTLE_CHALLENGE_ACCEPT));
            _declineButton?.SetText(UiText.Get(UiTextIds.BATTLE_CHALLENGE_DECLINE));

            if (_activeInvite == null)
            {
                if (_titleText != null) _titleText.text = UiText.Get(UiTextIds.BATTLE_CHALLENGE_TITLE);
                return;
            }

            string name = string.IsNullOrEmpty(_activeInvite.ChallengerName)
                ? UiText.Format(UiTextIds.COMMON_PLAYER_FALLBACK_FMT, _activeInvite.ChallengerId)
                : _activeInvite.ChallengerName;
            if (_titleText != null)
                _titleText.text = UiText.Get(_isRankedRematch ? UiTextIds.BATTLE_CHALLENGE_REMATCH_TITLE : UiTextIds.BATTLE_CHALLENGE_TITLE);
            if (_bodyText != null)
                _bodyText.text = UiText.Format(_isRankedRematch ? UiTextIds.BATTLE_CHALLENGE_REMATCH_BODY_FMT : UiTextIds.BATTLE_CHALLENGE_BODY_FMT, name);
            if (_rulesText != null)
                _rulesText.text = UiText.Format(UiTextIds.BATTLE_CHALLENGE_RULES_FMT, WuxingExpansionModels.FormatCustomDuelRulesSummary(_activeInvite.CustomRules));

            if (IsVisible && _expiresAtMs > 0 && _countdownText != null)
            {
                long remainMs = (long)_expiresAtMs - BattleUiWidgets.NowUnixMs();
                if (remainMs > 0)
                    _countdownText.text = UiText.Format(UiTextIds.BATTLE_CHALLENGE_COUNTDOWN_FMT, (remainMs + 999) / 1000);
            }
        }

        /// <summary>非公平模板自养切磋倒计时内刷新 1..5 一键换流派快捷条。</summary>
        public void RefreshLoadoutBar()
        {
            if (_loadoutRowRoot == null || !IsVisible || _useFreePreset) return;
            for (int i = _loadoutRowRoot.childCount - 1; i >= 0; --i)
            {
                var child = _loadoutRowRoot.GetChild(i).gameObject;
                child.SetActive(false);
                Object.Destroy(child);
            }
            PreBattleLoadoutQuickBar.RenderForFeatures(
                _loadoutRowRoot,
                "ChallengeLoadoutQuickBar",
                0f, 0f, PanelW - 72f, 122f,
                _owner?.Features,
                _owner?.Client?.Phase ?? BattlePhase.None,
                msg => _owner?.ShowToast(msg),
                darkBackdrop: false);
        }

        private void RefreshPresetHighlight()
        {
            for (int i = 0; i < 3; ++i)
            {
                BattleFidelityArt.SetButtonSelected(_charButtons[i], _responderCharPreset == CharPresetIds[i]);
                BattleFidelityArt.SetButtonSelected(_petButtons[i], _responderPetPreset == PetPresetIds[i]);
            }
        }

        public void HideSilently()
        {
            _activeInvite = null;
            _challengeId = 0;
            _isRankedRematch = false;
            _isSkillClone = false;
            if (_root != null) _root.gameObject.SetActive(false);
            _owner?.RefreshModalDim();
        }

        /// <summary>每帧刷新倒计时;到 expires_at_ms 自动收起。</summary>
        public void Tick()
        {
            if (!IsVisible) return;
            long remainMs = (long)_expiresAtMs - BattleUiWidgets.NowUnixMs();
            if (remainMs <= 0)
            {
                HideSilently();
                _owner?.ShowToast(UiText.Get(UiTextIds.BATTLE_CHALLENGE_TIMEOUT_TOAST));
                return;
            }
            _countdownText.text = UiText.Format(UiTextIds.BATTLE_CHALLENGE_COUNTDOWN_FMT, (remainMs + 999) / 1000);
        }

        private void Respond(bool accept)
        {
            var client = _owner?.Client;
            ulong challengeId = _challengeId;
            uint charPreset = _useFreePreset ? _responderCharPreset : 0u;
            uint petPreset = _useFreePreset ? _responderPetPreset : 0u;
            HideSilently();
            if (accept) Ranked.RankedUiRoot.Instance?.CloseSettlementForRematch();
            if (client == null || challengeId == 0) return;
            client.RespondChallenge(challengeId, accept, charPreset, petPreset);
            _owner?.ShowToast(UiText.Get(accept ? UiTextIds.BATTLE_CHALLENGE_ACCEPTED_TOAST : UiTextIds.BATTLE_CHALLENGE_DECLINED_TOAST));
        }
    }
}
