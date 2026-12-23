using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Ranked;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.Gameplay;
using TMPro;
using UnityEngine;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 切磋挑战弹窗:OnChallengeInvite 时弹出,显示挑战者名 + 自定义规则摘要(公平3x3/易势/回合上限/禁控/公开观战)
    /// + 公平模板下的应战者预设选择 + 到 expires_at_ms 的倒计时 + 应战/拒绝按钮;超时自动收起。
    /// 所有界面文案均经 <see cref="UiText"/> + <see cref="UiTextIds"/> 获取,支持运行期语言热切换即时重绘。
    /// </summary>
    public sealed class BattleChallengePopup
    {
        private const float PanelW = 760f;
        private const float PanelH = 500f;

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
        private readonly UnityEngine.UI.Image _rematchIcon;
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

            float x = (QdaoUguiTheme.DesignWidth - PanelW) * 0.5f;
            float y = 260f;
            var bg = BattleUiWidgets.CreatePanel("BattleChallengePopup", parent,
                x, y, PanelW, PanelH, BattleUiStyle.PanelBgLight);
            _root = (RectTransform)bg.transform;

            var rematchIconSprite = SeasonEconomyUiArt.LoadRankedPlayV7Asset("icon_rematch_swords");
            if (rematchIconSprite != null)
            {
                _rematchIcon = QdaoUguiFactory.CreateImage("RematchIcon", _root, 208f, 29f, 36f, 36f, rematchIconSprite, false);
                _rematchIcon.preserveAspect = true;
                _rematchIcon.gameObject.SetActive(false);
            }
            _titleText = QdaoUguiFactory.CreateText("Title", _root, 0f, 24f, PanelW, 46f,
                UiText.Get(UiTextIds.BATTLE_CHALLENGE_TITLE), 34f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
            _bodyText = QdaoUguiFactory.CreateText("Body", _root, 36f, 84f, PanelW - 72f, 42f,
                string.Empty, 25f, QdaoUguiTheme.StatusCream, TextAlignmentOptions.Center);
            _rulesText = QdaoUguiFactory.CreateText("Rules", _root, 36f, 134f, PanelW - 72f, 44f,
                string.Empty, 20f, BattleUiStyle.WarnText, TextAlignmentOptions.Center);
            _countdownText = QdaoUguiFactory.CreateText("Countdown", _root, 36f, 184f, PanelW - 72f, 36f,
                string.Empty, 21f, QdaoUguiTheme.StatusCream, TextAlignmentOptions.Center);

            var presetRect = QdaoUguiFactory.CreateRect("PresetRow", _root, 36f, 228f, PanelW - 72f, 132f);
            _presetRowRoot = presetRect.gameObject;
            _loadoutRowRoot = QdaoUguiFactory.CreateRect("LoadoutRow", _root, 36f, 232f, PanelW - 72f, 122f);
            _loadoutRowRoot.gameObject.SetActive(false);
            _presetHintText = QdaoUguiFactory.CreateText("PresetHint", presetRect, 0f, 0f, PanelW - 72f, 28f,
                UiText.Get(UiTextIds.BATTLE_CHALLENGE_PRESET_HINT), 18f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
            for (int i = 0; i < 3; ++i)
            {
                uint cid = CharPresetIds[i];
                _charButtons[i] = BattleUiWidgets.CreateTextButton("CharPreset_" + cid, presetRect,
                    24f + i * 218f, 34f, 200f, 42f, UiText.Get(CharPresetTextIds[i]), 18f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
                _charButtons[i].Button.onClick.AddListener(() => { _responderCharPreset = cid; RefreshPresetHighlight(); });
            }
            for (int i = 0; i < 3; ++i)
            {
                uint pid = PetPresetIds[i];
                _petButtons[i] = BattleUiWidgets.CreateTextButton("PetPreset_" + pid, presetRect,
                    24f + i * 218f, 84f, 200f, 42f, UiText.Get(PetPresetTextIds[i]), 18f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
                _petButtons[i].Button.onClick.AddListener(() => { _responderPetPreset = pid; RefreshPresetHighlight(); });
            }

            _acceptButton = BattleUiWidgets.CreateTextButton("Accept", _root, 100f, 392f, 250f, 76f,
                UiText.Get(UiTextIds.BATTLE_CHALLENGE_ACCEPT), 28f, BattleUiStyle.ButtonPlateAccent, BattleUiStyle.ButtonText);
            _acceptButton.Button.onClick.AddListener(() => Respond(true));

            _declineButton = BattleUiWidgets.CreateTextButton("Decline", _root, 410f, 392f, 250f, 76f,
                UiText.Get(UiTextIds.BATTLE_CHALLENGE_DECLINE), 28f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            _declineButton.Button.onClick.AddListener(() => Respond(false));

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
            // 切磋坊每侧 1 人：支援预设（守心、护主）只在每侧 3 人及以上的对局提供，不摆出来。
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
                darkBackdrop: true);
        }

        private void RefreshPresetHighlight()
        {
            for (int i = 0; i < 3; ++i)
            {
                if (_charButtons[i]?.Plate != null) _charButtons[i].Plate.color = _responderCharPreset == CharPresetIds[i] ? BattleUiStyle.ButtonPlateAccent : BattleUiStyle.ButtonPlate;
                if (_petButtons[i]?.Plate != null) _petButtons[i].Plate.color = _responderPetPreset == PetPresetIds[i] ? BattleUiStyle.ButtonPlateAccent : BattleUiStyle.ButtonPlate;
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
