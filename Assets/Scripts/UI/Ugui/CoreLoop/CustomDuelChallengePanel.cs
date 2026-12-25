using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Ranked;
using MmorpgClient.Game.Share;
using MmorpgClient.Net;
using MmorpgClient.UI.Share;
using MmorpgClient.UI.Ugui.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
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
        private const string MasterRoot = "UI/Ugui/CoreLoopV2/Master1to1/CustomDuel";
        private const float MasterW = 1920f;
        private const float MasterH = 1080f;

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
        private uint _challengerPetPreset = RankedFormatting.DefaultPetPresetId;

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
                    // 切磋坊每侧 1 人：支援预设（守心、护主）只在每侧 3 人及以上的对局提供，不摆出来。
                    if (!RankedFormatting.IsPresetOfferedForPvpTeamSize(cid, 1u)) continue;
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
                    if (!RankedFormatting.IsPresetOfferedForPvpTeamSize(pid, 1u)) continue;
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

            CoreLoopUiArt.Button("OpenDuelShareBtn", transform, 520f, 836f, 410f, 68f,
                UiText.Get(UiTextIds.GAME_SHARE_OPEN_DUEL_BTN), SubmitOpenDuelShareCard, true, false, 23f);
            CoreLoopUiArt.Button("SendCustomDuel", transform, 960f, 836f, 500f, 68f,
                UiText.Get(UiTextIds.UI_CORELOOP_0137), SubmitChallenge, true, true, 26f);
            CoreLoopUiArt.Button("PasteShareCodeBtn", transform, 1490f, 836f, 380f, 68f,
                UiText.Get(UiTextIds.GAME_SHARE_PASTE_CODE_BTN), DispatchPasteShareCode, true, false, 23f);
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

        private bool TryRenderMaster1to1()
        {
            var frame = QdaoMaster1to1.MountMasterFrame(
                transform, "CustomDuelMasterRoot", MasterRoot, "custom_duel_shell_empty", MasterW, MasterH, out _);
            if (frame == null) return false;

            var season = _game.Season;
            uint equippedFormation = season?.EquippedFormationId ?? 0u;

            // 1. 左卷顶匾 + 当前阵法徽章 + 5 枚八卦阵法交互热区
            QdaoMaster1to1.CreateStyledText(frame, "LeftFormationTitle", UiText.Get(UiTextIds.UI_CORELOOP_0220),
                416f, 116f, 496f, 68f, 38f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 20f);
            QdaoMaster1to1.CreateStyledText(frame, "LeftFormationBadge", WuxingExpansionModels.FormationName(equippedFormation),
                170f, 200f, 156f, 46f, 20f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 13f);

            var formations = WuxingExpansionModels.Formations;
            Rect[] wheelRects =
            {
                new Rect(450f, 224f, 144f, 154f), // 天覆阵 (top)
                new Rect(662f, 380f, 142f, 148f), // 地载阵 (right)
                new Rect(572f, 634f, 142f, 150f), // 风扬阵 (bottom-right)
                new Rect(268f, 634f, 142f, 150f), // 云垂阵 (bottom-left)
                new Rect(180f, 380f, 142f, 148f), // 虎翼阵 (left)
            };
            for (int i = 0; i < formations.Length && i < wheelRects.Length; ++i)
            {
                var def = formations[i];
                var r = wheelRects[i];
                bool isEq = equippedFormation == def.Id;
                uint fid = def.Id;
                var hit = QdaoUguiFactory.CreateHitButton("WheelFormation_" + fid, frame, r.x, r.y, r.width, r.height);
                if (isEq)
                {
                    var ring = QdaoUguiFactory.CreateImage("WheelFormationActive_" + fid, hit.transform, 0f, 0f, r.width, r.height, null, false);
                    ring.color = new Color(1f, 0.88f, 0.40f, 0.20f);
                }
                hit.onClick.AddListener(() => { season?.EquipFormation(fid); Refresh(); });
            }

            // 2. 左卷右侧虚线框（x=842..1074, y=326..712）：万法同源克隆 / 禁选 / 3×3 预设或战前换装
            QdaoMaster1to1.CreateStyledText(frame, "SkillCloneLbl", UiText.Get(UiTextIds.UI_CORELOOP_0377),
                848f, 332f, 220f, 30f, 18f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);
            global::SkillCloneRuleKind[] cloneRules =
            {
                global::SkillCloneRuleKind.SkillCloneNone,
                global::SkillCloneRuleKind.SkillCloneGlobalSet,
                global::SkillCloneRuleKind.SkillCloneTeamSplit,
                global::SkillCloneRuleKind.SkillCloneSingleSkill,
            };
            string[] cloneLabels =
            {
                UiText.Get(UiTextIds.UI_CORELOOP_0378),
                UiText.Get(UiTextIds.UI_CORELOOP_0379),
                UiText.Get(UiTextIds.UI_CORELOOP_0380),
                UiText.Get(UiTextIds.UI_CORELOOP_0381),
            };
            for (int i = 0; i < cloneRules.Length; ++i)
            {
                var capturedRule = cloneRules[i];
                bool selected = _skillCloneRule == capturedRule;
                float bx = 848f + (i % 2) * 112f;
                float by = 366f + (i / 2) * 40f;
                CoreLoopUiArt.Button("SkillCloneBtn" + (int)capturedRule, frame, bx, by, 106f, 34f,
                    cloneLabels[i], () =>
                    {
                        _skillCloneRule = capturedRule;
                        if (_skillCloneRule != global::SkillCloneRuleKind.SkillCloneNone)
                        {
                            _useFreePreset = true;
                            _enableSkillBan = false;
                        }
                        Refresh();
                    }, true, selected, 14f);
            }

            // 禁选 3 技能开关（自备养成时可开启）
            CoreLoopUiArt.Button("SkillBanToggle", frame, 848f, 452f, 218f, 36f,
                (!_useFreePreset && _enableSkillBan ? UiText.Get(UiTextIds.UI_CORELOOP_0138) : UiText.Get(UiTextIds.UI_CORELOOP_0139))
                + (_useFreePreset ? UiText.Get(UiTextIds.UI_CORELOOP_0127) : UiText.Get(UiTextIds.UI_CORELOOP_0128)),
                () =>
                {
                    if (_useFreePreset)
                    {
                        _root.ShowToast(UiText.Get(UiTextIds.UI_CORELOOP_0129));
                        return;
                    }
                    _enableSkillBan = !_enableSkillBan;
                    Refresh();
                }, true, !_useFreePreset && _enableSkillBan, 14f);

            if (_skillCloneRule != global::SkillCloneRuleKind.SkillCloneNone)
            {
                QdaoMaster1to1.CreateStyledText(frame, "SkillCloneHintText",
                    UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, BattleSkillBanModels.SkillCloneRuleTitle(_skillCloneRule),
                        BattleSkillBanModels.SkillCloneRuleSubtitle(_skillCloneRule)) + "\n" + UiText.Get(UiTextIds.UI_CORELOOP_0382),
                    848f, 498f, 218f, 200f, 15f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.TopLeft, wrap: true, autoSize: true, minFontSize: 12f);
            }
            else if (_useFreePreset)
            {
                QdaoMaster1to1.CreateStyledText(frame, "CharPresetLbl", UiText.Get(UiTextIds.UI_CORELOOP_0134),
                    848f, 496f, 218f, 24f, 15f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 12f);
                uint[] chars = { 101u, 102u, 103u };
                string[] charNames =
                {
                    UiText.Get(UiTextIds.BATTLE_CHALLENGE_CHAR_PRESET_101),
                    UiText.Get(UiTextIds.BATTLE_CHALLENGE_CHAR_PRESET_102),
                    UiText.Get(UiTextIds.BATTLE_CHALLENGE_CHAR_PRESET_103),
                };
                for (int i = 0; i < chars.Length; ++i)
                {
                    uint cid = chars[i];
                    // 切磋坊每侧 1 人：支援预设（守心、护主）只在每侧 3 人及以上的对局提供，不摆出来。
                    if (!RankedFormatting.IsPresetOfferedForPvpTeamSize(cid, 1u)) continue;
                    CoreLoopUiArt.Button("CharPreset" + cid, frame, 848f, 522f + i * 32f, 218f, 28f,
                        charNames[i], () => { _challengerCharPreset = cid; Refresh(); }, true, _challengerCharPreset == cid, 14f);
                }
                QdaoMaster1to1.CreateStyledText(frame, "PetPresetLbl", UiText.Get(UiTextIds.UI_CORELOOP_0135),
                    848f, 622f, 218f, 24f, 15f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 12f);
                uint[] pets = { 201u, 202u, 203u };
                string[] petNames =
                {
                    UiText.Get(UiTextIds.BATTLE_CHALLENGE_PET_PRESET_201),
                    UiText.Get(UiTextIds.BATTLE_CHALLENGE_PET_PRESET_202),
                    UiText.Get(UiTextIds.BATTLE_CHALLENGE_PET_PRESET_203),
                };
                for (int i = 0; i < pets.Length; ++i)
                {
                    uint pid = pets[i];
                    if (!RankedFormatting.IsPresetOfferedForPvpTeamSize(pid, 1u)) continue;
                    CoreLoopUiArt.Button("PetPreset" + pid, frame, 848f + i * 74f, 648f, 70f, 54f,
                        petNames[i], () => { _challengerPetPreset = pid; Refresh(); }, true, _challengerPetPreset == pid, 13f);
                }
            }
            else
            {
                PreBattleLoadoutQuickBar.RenderForFeatures(
                    frame, "CustomDuelLoadoutQuickBar", 848f, 502f, 218f, 180f,
                    _game?.Features, _game?.Battle?.Phase ?? BattlePhase.None, _root.ShowToast);
            }

            // 3. 左卷底部相生条（人宠相生 + 实时规则摘要）
            uint myClassId = _game.ResolveRoleClassId(_game.PlayerId);
            uint activePetTableId = 0u;
            var petList = _game.Pets?.Pets;
            if (petList != null && petList.ActivePetId != 0ul)
            {
                for (int i = 0; i < petList.Pets.Count; ++i)
                    if (petList.Pets[i].PetId == petList.ActivePetId) { activePetTableId = petList.Pets[i].PetTableId; break; }
            }
            var previewRules = BuildRules();
            QdaoMaster1to1.CreateStyledText(frame, "SynergyLeft",
                WuxingExpansionModels.DescribeSynergy(myClassId, activePetTableId),
                274f, 870f, 382f, 48f, 18f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);
            QdaoMaster1to1.CreateStyledText(frame, "RulesPreview",
                WuxingExpansionModels.FormatCustomDuelRulesSummary(previewRules),
                692f, 870f, 362f, 48f, 17f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

            // 4. 右卷顶匾 + 关闭按钮热区 + 道友编号输入框
            QdaoMaster1to1.CreateStyledText(frame, "RightDuelTitle", UiText.Get(UiTextIds.UI_CORELOOP_0119),
                1206f, 96f, 502f, 74f, 36f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 20f);
            QdaoMaster1to1.CreateStyledText(frame, "DuelSubtitle", UiText.Get(UiTextIds.UI_CORELOOP_0120),
                1174f, 174f, 260f, 38f, 15f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 11f);
            CoreLoopUiArt.Button("OpenDuelShareBtn", frame, 1442f, 174f, 168f, 40f,
                UiText.Get(UiTextIds.GAME_SHARE_OPEN_DUEL_BTN), SubmitOpenDuelShareCard, true, false, 15f);
            CoreLoopUiArt.Button("PasteShareCodeBtn", frame, 1618f, 174f, 118f, 40f,
                UiText.Get(UiTextIds.GAME_SHARE_PASTE_CODE_BTN), DispatchPasteShareCode, true, false, 15f);
            var closeBtn = QdaoUguiFactory.CreateHitButton("CloseCustomDuel", frame, 1744f, 102f, 88f, 88f);
            closeBtn.onClick.AddListener(_root.CloseCurrent);

            QdaoMaster1to1.CreateStyledText(frame, "TargetLabel", UiText.Get(UiTextIds.UI_CORELOOP_0121),
                1198f, 232f, 166f, 46f, 26f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);
            _targetInput = QdaoUguiFactory.CreateInputField("TargetIdInput", frame, 1380f, 232f, 344f, 46f,
                UiText.Get(UiTextIds.UI_CORELOOP_0122), 24, null);
            if (_targetInput.targetGraphic is Image inputBg) inputBg.color = new Color(1f, 1f, 1f, 0.01f);
            _targetInput.textComponent.color = QdaoUguiTheme.GuildRichInk;
            _targetInput.textComponent.fontSize = 24f;
            _targetInput.text = _targetIdDraft;
            _targetInput.onValueChanged.AddListener(v => _targetIdDraft = v ?? string.Empty);

            // 5. 右卷四条同源规则开关行（严格对齐 4 枚锁定图标与 toggle_on_jade / toggle_off_gray）
            DrawMasterRuleRow(frame, "FreePreset", 322f, UiText.Get(UiTextIds.UI_CORELOOP_0123), _useFreePreset, () =>
            {
                _useFreePreset = !_useFreePreset;
                if (_useFreePreset) _enableSkillBan = false;
                else _skillCloneRule = global::SkillCloneRuleKind.SkillCloneNone;
                Refresh();
            });
            DrawMasterRuleRow(frame, "Polarity", 406f, UiText.Get(UiTextIds.UI_CORELOOP_0124), _enablePolarity,
                () => { _enablePolarity = !_enablePolarity; Refresh(); });
            DrawMasterRuleRow(frame, "BanCc", 490f, UiText.Get(UiTextIds.UI_CORELOOP_0125), _banControlSkills,
                () => { _banControlSkills = !_banControlSkills; Refresh(); });
            DrawMasterRuleRow(frame, "Spectate", 574f, UiText.Get(UiTextIds.UI_CORELOOP_0126), _allowPublicSpectate,
                () => { _allowPublicSpectate = !_allowPublicSpectate; Refresh(); });

            // 6. 回合上限四枚同源胶囊（默认 / 8 / 12 / 20）
            QdaoMaster1to1.CreateStyledText(frame, "RoundLimitLbl", UiText.Get(UiTextIds.UI_CORELOOP_0130),
                1174f, 666f, 240f, 42f, 25f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);
            uint[] limits = { 0u, 8u, 12u, 20u };
            string[] limitLabels =
            {
                UiText.Get(UiTextIds.GAME_PET_0048),
                UiText.Get(UiTextIds.UI_CORELOOP_0131),
                UiText.Get(UiTextIds.UI_CORELOOP_0132),
                UiText.Get(UiTextIds.UI_CORELOOP_0133),
            };
            float[] pillXs = { 1152f, 1311f, 1470f, 1624f };
            for (int i = 0; i < limits.Length; ++i)
            {
                uint cap = limits[i];
                bool selected = _roundLimitOverride == cap;
                QdaoMaster1to1.CreateMasterButton(frame, "LimitBtn" + cap, limitLabels[i],
                    pillXs[i], 718f, 152f, 64f, MasterRoot,
                    selected ? "pill_active_jade" : "pill_normal_paper",
                    () => { _roundLimitOverride = cap; Refresh(); },
                    primary: selected, fontSize: 24f, enabled: true);
            }

            // 7. 底部朱砂雕花发起主按钮
            QdaoMaster1to1.CreateMasterButton(frame, "SendCustomDuel", UiText.Get(UiTextIds.UI_CORELOOP_0137),
                1226f, 820f, 478f, 106f, MasterRoot, "btn_invite_red", SubmitChallenge,
                primary: true, fontSize: 38f, enabled: true);

            return true;
        }

        private static void DrawMasterRuleRow(RectTransform frame, string key, float y, string label, bool enabled, System.Action onClick)
        {
            QdaoMaster1to1.CreateStyledText(frame, key + "Label", label,
                1278f, y + 2f, 346f, 50f, 25f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);
            QdaoMaster1to1.CreateMasterButton(frame, key + "Toggle",
                enabled ? UiText.Get(UiTextIds.GAME_GUILD_0221) : UiText.Get(UiTextIds.UI_JIANGHU_0005),
                1636f, y, 130f, 54f, MasterRoot,
                enabled ? "toggle_on_jade" : "toggle_off_gray",
                onClick, primary: enabled, fontSize: 22f, enabled: true);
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

        private void SubmitOpenDuelShareCard()
        {
            var battle = _game?.Battle;
            if (battle == null) return;
            var rules = BuildRules();
            string challengerName = _game.ResolveRoleName(_game.PlayerId);
            string rulesSummary = WuxingExpansionModels.FormatCustomDuelRulesSummary(rules);
            battle.CreateOpenDuelShareTicket(rules,
                challengeId =>
                {
                    string title = MiniGameDeepLinkModels.FormatOpenDuelShareTitle(challengerName);
                    string query = MiniGameDeepLinkModels.BuildQueryString(DeepLinkShareKind.OpenDuelInvite, challengeId);
                    string chatDraft = MiniGameDeepLinkModels.FormatOpenDuelChatDraft(challengeId, challengerName, rulesSummary);
                    MiniGameShareBridge.ShareOrCopy(title, query, chatDraft, out string toast);
                    _root?.ShowToast(toast);
                },
                err =>
                {
                    if (!string.IsNullOrEmpty(err)) _root?.ShowToast(err);
                });
        }

        private void DispatchPasteShareCode()
        {
            string raw = (_targetInput != null ? _targetInput.text : _targetIdDraft)?.Trim();
            string explicitCode = (!string.IsNullOrEmpty(raw) && MiniGameDeepLinkModels.TryParseAny(raw, out _)) ? raw : null;
            var coord = MiniGameDeepLinkCoordinator.Instance;
            if (coord != null && coord.TryDispatchFromTextOrClipboard(explicitCode))
                _root?.CloseCurrent();
        }
    }
}
