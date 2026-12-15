using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.UI.Ugui.Gameplay;
using TMPro;
using UnityEngine;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.CoreLoop
{
    /// <summary>
    /// 道友切磋坊 · 自定义规则约战配置面板：
    /// 支持输入切磋目标角色 ID，勾选公平 3×3 免费模板、物法易势轮换、回合上限（默认/8/12/20）、禁控直伤与全服公开观战。
    /// 零排位分、零材料刷取、零道具消耗。
    /// </summary>
    public sealed class CustomDuelChallengePanel : MonoBehaviour
    {
        private CoreGameplayUiRoot _root;
        private GameClient _game;
        private TMP_InputField _targetInput;

        private string _targetIdDraft = string.Empty;
        private bool _useFreePreset = true;
        private bool _enablePolarity;
        private uint _roundLimitOverride = 12u; // 0 / 8 / 12 / 20
        private bool _banControlSkills;
        private bool _enableSkillBan;
        private global::SkillCloneRuleKind _skillCloneRule = global::SkillCloneRuleKind.SkillCloneNone;
        private bool _allowPublicSpectate = true;
        private uint _challengerCharPreset = 101u;
        private uint _challengerPetPreset = 203u;

        public bool IsVisible => gameObject.activeSelf;

        public void Initialize(CoreGameplayUiRoot root, GameClient game)
        {
            _root = root;
            _game = game;
            Hide();
        }

        public void Show(ulong presetTargetPlayerId = 0ul)
        {
            if (presetTargetPlayerId != 0ul)
                _targetIdDraft = presetTargetPlayerId.ToString();
            gameObject.SetActive(true);
            PreBattleLoadoutQuickBar.EnsureRequested(_game?.Features);
            Refresh();
        }

        public void Hide() => gameObject.SetActive(false);

        public void Refresh()
        {
            if (_root == null || _game == null) return;
            if (_targetInput != null) _targetIdDraft = _targetInput.text;
            CoreLoopUiArt.Clear(transform);
            CoreLoopUiArt.Frame(transform, UiText.Get(UiTextIds.UI_CORELOOP_0119), _root.CloseCurrent);

            CoreLoopUiArt.Card(transform, "DuelCard", 430f, 236f, 1700f, 696f);
            CoreLoopUiArt.Text("DuelSubtitle", transform, 470f, 254f, 1620f, 38f,
                UiText.Get(UiTextIds.UI_CORELOOP_0120),
                22f, CoreLoopUiArt.Muted, false, false, TextAlignmentOptions.Center);

            // 目标玩家 ID 输入
            CoreLoopUiArt.Text("TargetLabel", transform, 480f, 314f, 240f, 44f,
                UiText.Get(UiTextIds.UI_CORELOOP_0121), 24f, CoreLoopUiArt.DeepJade, true);
            CoreLoopUiArt.Image("TargetInputBg", transform, 730f, 310f, 460f, 52f, null,
                new Color(0.98f, 0.96f, 0.90f, 0.96f), raycast: false);
            _targetInput = QdaoUguiFactory.CreateInputField("TargetIdInput", transform, 730f, 310f, 460f, 52f,
                UiText.Get(UiTextIds.UI_CORELOOP_0122), 24);
            _targetInput.text = _targetIdDraft;
            _targetInput.onValueChanged.AddListener(v => _targetIdDraft = v ?? string.Empty);

            // 规则开关行
            DrawRuleToggle("FreePreset", 480f, 388f, UiText.Get(UiTextIds.UI_CORELOOP_0123), _useFreePreset, null,
                () =>
                {
                    _useFreePreset = !_useFreePreset;
                    if (_useFreePreset) _enableSkillBan = false;
                    else _skillCloneRule = global::SkillCloneRuleKind.SkillCloneNone;
                    Refresh();
                });
            DrawRuleToggle("Polarity", 1040f, 388f, UiText.Get(UiTextIds.UI_CORELOOP_0124), _enablePolarity, "polarity",
                () => { _enablePolarity = !_enablePolarity; Refresh(); });
            DrawRuleToggle("BanCc", 480f, 456f, UiText.Get(UiTextIds.UI_CORELOOP_0125), _banControlSkills, "ban_cc",
                () => { _banControlSkills = !_banControlSkills; Refresh(); });
            DrawRuleToggle("Spectate", 1040f, 456f, UiText.Get(UiTextIds.UI_CORELOOP_0126), _allowPublicSpectate, "spectate",
                () => { _allowPublicSpectate = !_allowPublicSpectate; Refresh(); });
            DrawRuleToggle("SkillBan", 1600f, 388f,
                _useFreePreset ? UiText.Get(UiTextIds.UI_CORELOOP_0127) : UiText.Get(UiTextIds.UI_CORELOOP_0128),
                !_useFreePreset && _enableSkillBan, null,
                () =>
                {
                    if (_useFreePreset)
                    {
                        _root.ShowToast(UiText.Get(UiTextIds.UI_CORELOOP_0129));
                        return;
                    }
                    _enableSkillBan = !_enableSkillBan;
                    Refresh();
                });

            // 回合上限白名单：默认 / 8 / 12 / 20（配 duel_rule_blitz 沙漏小图标）
            var blitzIcon = WuxingExpansionsUiArt.LoadDuelRuleIcon("blitz");
            if (blitzIcon != null)
                SeasonV1UiArt.CreateFixedIcon(transform, "RoundLimitIcon", 480f, 530f, 40f, 40f, blitzIcon, Color.clear);
            CoreLoopUiArt.Text("RoundLimitLbl", transform, blitzIcon != null ? 528f : 480f, 530f, 176f, 42f,
                UiText.Get(UiTextIds.UI_CORELOOP_0130), 23f, CoreLoopUiArt.DeepJade, true);
            uint[] limits = { 0u, 8u, 12u, 20u };
            string[] limitLabels = { UiText.Get(UiTextIds.GAME_PET_0048), UiText.Get(UiTextIds.UI_CORELOOP_0131), UiText.Get(UiTextIds.UI_CORELOOP_0132), UiText.Get(UiTextIds.UI_CORELOOP_0133) };
            for (int i = 0; i < limits.Length; ++i)
            {
                uint cap = limits[i];
                bool selected = _roundLimitOverride == cap;
                CoreLoopUiArt.Button("LimitBtn" + cap, transform, 710f + i * 240f, 526f, 220f, 48f,
                    limitLabels[i], () => { _roundLimitOverride = cap; Refresh(); }, true, selected, 20f);
            }

            // 技能克隆（万法同源）：关闭 / 镜像百法 / 暗弈共池 / 万法归一
            CoreLoopUiArt.Text("SkillCloneLbl", transform, 480f, 594f, 220f, 42f,
                UiText.Get(UiTextIds.UI_CORELOOP_0377), 23f, CoreLoopUiArt.DeepJade, true);
            global::SkillCloneRuleKind[] cloneRules =
            {
                global::SkillCloneRuleKind.SkillCloneNone,
                global::SkillCloneRuleKind.SkillCloneGlobalSet,
                global::SkillCloneRuleKind.SkillCloneTeamSplit,
                global::SkillCloneRuleKind.SkillCloneSingleSkill,
            };
            string[] cloneLabels = { UiText.Get(UiTextIds.UI_CORELOOP_0378), UiText.Get(UiTextIds.UI_CORELOOP_0379), UiText.Get(UiTextIds.UI_CORELOOP_0380), UiText.Get(UiTextIds.UI_CORELOOP_0381) };
            for (int i = 0; i < cloneRules.Length; ++i)
            {
                var capturedRule = cloneRules[i];
                bool selected = _skillCloneRule == capturedRule;
                CoreLoopUiArt.Button("SkillCloneBtn" + (int)capturedRule, transform, 710f + i * 260f, 590f, 246f, 48f,
                    cloneLabels[i], () =>
                    {
                        _skillCloneRule = capturedRule;
                        if (_skillCloneRule != global::SkillCloneRuleKind.SkillCloneNone)
                        {
                            _useFreePreset = true;
                            _enableSkillBan = false;
                        }
                        Refresh();
                    }, true, selected, 19f);
            }

            // 公平 3×3 时允许发起者选择人物/灵宠预设；技能克隆为双攻镜像纯人物无需选预设
            if (_skillCloneRule != global::SkillCloneRuleKind.SkillCloneNone)
            {
                CoreLoopUiArt.Card(transform, "SkillCloneHintCard", 480f, 654f, 1600f, 108f, true);
                CoreLoopUiArt.Text("SkillCloneHintText", transform, 510f, 672f, 1540f, 72f,
                    UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, BattleSkillBanModels.SkillCloneRuleTitle(_skillCloneRule),
                        BattleSkillBanModels.SkillCloneRuleSubtitle(_skillCloneRule)) + "\n" + UiText.Get(UiTextIds.UI_CORELOOP_0382),
                    21f, CoreLoopUiArt.DeepJade, true, true, TextAlignmentOptions.Center);
            }
            else if (_useFreePreset)
            {
                CoreLoopUiArt.Text("CharPresetLbl", transform, 480f, 658f, 220f, 40f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0134), 21f, CoreLoopUiArt.Ink, true);
                uint[] chars = { 101u, 102u, 103u };
                string[] charNames = { UiText.Get(UiTextIds.BATTLE_CHALLENGE_CHAR_PRESET_101), UiText.Get(UiTextIds.BATTLE_CHALLENGE_CHAR_PRESET_102), UiText.Get(UiTextIds.BATTLE_CHALLENGE_CHAR_PRESET_103) };
                for (int i = 0; i < chars.Length; ++i)
                {
                    uint cid = chars[i];
                    CoreLoopUiArt.Button("CharPreset" + cid, transform, 710f + i * 240f, 654f, 220f, 46f,
                        charNames[i], () => { _challengerCharPreset = cid; Refresh(); }, true, _challengerCharPreset == cid, 20f);
                }

                CoreLoopUiArt.Text("PetPresetLbl", transform, 480f, 716f, 220f, 40f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0135), 21f, CoreLoopUiArt.Ink, true);
                uint[] pets = { 201u, 202u, 203u };
                string[] petNames = { UiText.Get(UiTextIds.BATTLE_CHALLENGE_PET_PRESET_201), UiText.Get(UiTextIds.BATTLE_CHALLENGE_PET_PRESET_202), UiText.Get(UiTextIds.BATTLE_CHALLENGE_PET_PRESET_203) };
                for (int i = 0; i < pets.Length; ++i)
                {
                    uint pid = pets[i];
                    CoreLoopUiArt.Button("PetPreset" + pid, transform, 710f + i * 240f, 712f, 220f, 46f,
                        petNames[i], () => { _challengerPetPreset = pid; Refresh(); }, true, _challengerPetPreset == pid, 20f);
                }
            }
            else
            {
                PreBattleLoadoutQuickBar.RenderForFeatures(
                    transform, "CustomDuelLoadoutQuickBar", 480f, 666f, 1600f, 76f,
                    _game?.Features, _game?.Battle?.Phase ?? BattlePhase.None, _root.ShowToast);
            }

            // 规则预览 + 发起按钮
            var previewRules = BuildRules();
            CoreLoopUiArt.Text("RulesPreview", transform, 480f, 780f, 1600f, 40f,
                UiText.Get(UiTextIds.UI_CORELOOP_0136) + WuxingExpansionModels.FormatCustomDuelRulesSummary(previewRules),
                22f, CoreLoopUiArt.Warning, true, false, TextAlignmentOptions.Center);

            CoreLoopUiArt.Button("SendCustomDuel", transform, 1020f, 836f, 520f, 68f,
                UiText.Get(UiTextIds.UI_CORELOOP_0137), SubmitChallenge, true, true, 26f);
        }

        private void DrawRuleToggle(string key, float x, float y, string label, bool enabled, string iconKey, System.Action onClick)
        {
            var icon = string.IsNullOrEmpty(iconKey) ? null : WuxingExpansionsUiArt.LoadDuelRuleIcon(iconKey);
            if (icon != null)
                SeasonV1UiArt.CreateFixedIcon(transform, key + "Icon", x, y + 6f, 40f, 40f, icon, Color.clear);
            float bx = icon != null ? x + 48f : x;
            CoreLoopUiArt.Button(key + "Toggle", transform, bx, y, 490f, 54f,
                (enabled ? UiText.Get(UiTextIds.UI_CORELOOP_0138) : UiText.Get(UiTextIds.UI_CORELOOP_0139)) + label, onClick, true, enabled, 21f);
        }

        private global::CustomDuelRules BuildRules()
        {
            bool cloneEnabled = _skillCloneRule != global::SkillCloneRuleKind.SkillCloneNone;
            bool useFreePreset = cloneEnabled || _useFreePreset;
            return new global::CustomDuelRules
            {
                UseFreePreset = useFreePreset,
                EnablePolarityRotation = _enablePolarity,
                RoundLimitOverride = _roundLimitOverride,
                BanControlSkills = _banControlSkills,
                AllowPublicSpectate = _allowPublicSpectate,
                ChallengerCharacterPresetId = useFreePreset ? _challengerCharPreset : 0u,
                ChallengerPetPresetId = useFreePreset ? _challengerPetPreset : 0u,
                SkillBanSlotsPerTeam = (!useFreePreset && _enableSkillBan) ? 3u : 0u,
                SkillCloneRule = _skillCloneRule,
            };
        }

        private void SubmitChallenge()
        {
            string raw = (_targetInput != null ? _targetInput.text : _targetIdDraft)?.Trim() ?? string.Empty;
            if (!ulong.TryParse(raw, out ulong targetId) || targetId == 0ul)
            {
                _root.ShowToast(UiText.Get(UiTextIds.UI_CORELOOP_0140));
                return;
            }
            if (targetId == _game.PlayerId)
            {
                _root.ShowToast(UiText.Get(UiTextIds.UI_CORELOOP_0141));
                return;
            }
            _game.Battle?.ChallengePlayer(targetId, BuildRules());
            _root.ShowToast(UiText.Format(UiTextIds.UI_CORELOOP_0142,targetId));
            _root.CloseCurrent();
        }
    }
}
