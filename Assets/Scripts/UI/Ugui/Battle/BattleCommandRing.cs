using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>命令环的七个命令(顺序即环上从正上方起顺时针的排布)。</summary>
    public enum BattleCommand
    {
        Attack,
        Spell,
        Defend,
        Item,
        Capture,
        Flee,
        Auto,
    }

    /// <summary>自动战斗中的三键。</summary>
    public enum AutoBattleCommand
    {
        Character,
        Pet,
        CancelAuto,
    }

    /// <summary>
    /// 右下问道式命令环(turn-battle-presentation.md §4):
    ///  - UI/command_ring.png 做底,攻击/法术/防御/道具/捕捉/逃跑/自动 七键圆形排布(BattleHudLogic.RingPosition);
    ///  - 仅野怪允许捕捉;PVP 逃跑置灰;不可行动时除"自动"外全部置灰;
    ///  - 自动战斗中整环换成"角色 / 宠物 / 取消自动"三键(金框方形),前两键第二行写保存着的自动指令。
    /// </summary>
    public sealed class BattleCommandRing
    {
        public const float CenterX = 2290f;
        public const float CenterY = 850f;
        public const float Radius = 160f;
        public const float RingSize = 470f;
        public const float ButtonSize = 108f;
        public const float AutoButtonSize = 120f;

        /// <summary>自动三键的顶边 y 与键距(设计坐标)。</summary>
        public const float AutoKeysTop = 920f;
        public const float AutoKeyGap = 16f;
        public const int AutoKeyCount = 3;

        private static readonly UiLocalizationCache<string[]> __LabelsLocCache = new UiLocalizationCache<string[]>(() => new string[] { UiText.Get(UiTextIds.UI_BATTLE_0001), UiText.Get(UiTextIds.UI_BATTLE_0002), UiText.Get(UiTextIds.UI_ATTRIBUTE_0100), UiText.Get(UiTextIds.GAME_JUBAOZHAI_0030), UiText.Get(UiTextIds.UI_BATTLE_0003), UiText.Get(UiTextIds.UI_BATTLE_0004), UiText.Get(UiTextIds.UI_BATTLE_0005) });
        private static string[] Labels => __LabelsLocCache.Value;

        /// <summary>命令环第 index 键的矩形(设计坐标,y 向下)。</summary>
        public static Rect ButtonRect(int index)
        {
            var offset = BattleHudLogic.RingPosition(index, BattleHudLogic.CommandCount, Radius);
            return new Rect(CenterX + offset.x - ButtonSize * 0.5f, CenterY + offset.y - ButtonSize * 0.5f, ButtonSize, ButtonSize);
        }

        /// <summary>自动战斗三键第 index 键的矩形(设计坐标,y 向下;右缘留 40)。</summary>
        public static Rect AutoKeyRect(int index)
        {
            float x0 = QdaoUguiTheme.DesignWidth - 40f - AutoKeyCount * AutoButtonSize - (AutoKeyCount - 1) * AutoKeyGap;
            return new Rect(x0 + index * (AutoButtonSize + AutoKeyGap), AutoKeysTop, AutoButtonSize, AutoButtonSize);
        }

        private readonly RectTransform _ringRoot;
        private readonly Image _ringBaseImage;
        private readonly RectTransform _autoRoot;
        private readonly List<UiTextButton> _buttons = new List<UiTextButton>();
        private readonly List<Image> _autoFrames = new List<Image>();
        private readonly List<UiTextButton> _autoButtons = new List<UiTextButton>();
        private bool _visible = true;
        private bool _autoMode;
        private bool _portraitMode;

        public bool AutoMode => _autoMode;
        public bool IsVisible => _visible;
        public bool IsPortraitMode => _portraitMode;

        public BattleCommandRing(UnityEngine.Transform parent, Action<BattleCommand> onCommand, Action<AutoBattleCommand> onAutoCommand)
        {
            _ringRoot = QdaoUguiFactory.CreateRect("CommandRing", parent, CenterX - RingSize * 0.5f, CenterY - RingSize * 0.5f, RingSize, RingSize);
            var ringSprite = BattleArtCatalog.LoadUiSprite("command_ring");
            _ringBaseImage = QdaoUguiFactory.CreateImage("RingBase", _ringRoot, 0f, 0f, RingSize, RingSize, ringSprite ?? BattleArtCatalog.CircleSprite);
            _ringBaseImage.preserveAspect = true;
            if (ringSprite == null) _ringBaseImage.color = new Color(0.16f, 0.12f, 0.08f, 0.75f);

            var plateSprite = BattleArtCatalog.CircleSprite;
            for (int i = 0; i < Labels.Length; i++)
            {
                // 环根左上在 (CenterX − RingSize/2, CenterY − RingSize/2):把设计坐标矩形换成环内局部坐标
                var rect = ButtonRect(i);
                float x = rect.x - (CenterX - RingSize * 0.5f);
                float y = rect.y - (CenterY - RingSize * 0.5f);
                var command = (BattleCommand)i;
                var button = BattleUiWidgets.CreateTextButton($"Cmd_{command}", _ringRoot, x, y, ButtonSize, ButtonSize,
                    Labels[i], 26f, command == BattleCommand.Attack ? BattleUiStyle.ButtonPlateAccent : BattleUiStyle.ButtonPlate,
                    BattleUiStyle.ButtonText);
                button.Plate.sprite = plateSprite;
                button.Plate.preserveAspect = true;
                QdaoUguiTheme.ApplyEmphasisTypography(button.Label, true);
                button.Button.onClick.AddListener(() => onCommand?.Invoke(command));
                _buttons.Add(button);
            }

            // 自动战斗三键(金框方形),横排在右下
            _autoRoot = QdaoUguiFactory.CreateRect("AutoKeys", parent, 0f, 0f, QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            string[] autoLabels = { UiText.Get(UiTextIds.GAME_JUBAOZHAI_0129), UiText.Get(UiTextIds.GAME_JUBAOZHAI_0130), UiText.Get(UiTextIds.UI_BATTLE_0006) };
            for (int i = 0; i < autoLabels.Length; i++)
            {
                var command = (AutoBattleCommand)i;
                var rect = AutoKeyRect(i);
                float x = rect.x;
                var frame = BattleUiWidgets.CreatePanel($"AutoFrame_{command}", _autoRoot, x - 4f, rect.y - 4f, AutoButtonSize + 8f, AutoButtonSize + 8f,
                    new Color(0.93f, 0.76f, 0.32f, 0.95f), false);
                var button = BattleUiWidgets.CreateTextButton($"Auto_{command}", _autoRoot, x, rect.y, AutoButtonSize, AutoButtonSize,
                    autoLabels[i], 24f, command == AutoBattleCommand.CancelAuto ? BattleUiStyle.ButtonPlateAccent : BattleUiStyle.ButtonPlate,
                    BattleUiStyle.ButtonText);
                BattleRoundCounter.ApplyNineSlice(button.Plate, "button_9slice");
                QdaoUguiTheme.ApplyEmphasisTypography(button.Label, true);
                button.Label.enableAutoSizing = true; // 技能名长时缩小,不截断
                button.Label.fontSizeMin = 14f;
                button.Label.fontSizeMax = 24f;
                button.Button.onClick.AddListener(() => onAutoCommand?.Invoke(command));
                frame.raycastTarget = false; // 金框先建即在按钮之下,只做底
                _autoFrames.Add(frame);
                _autoButtons.Add(button);
            }
            _autoRoot.gameObject.SetActive(false);
        }

        /// <summary>在横屏圆环（2560×1080 右下）与竖屏底部 4+3 大拇指双排指令栏（1080×1920）之间零重建切换。</summary>
        public void ApplyOrientationLayout(bool portrait, float bottomLift = 0f)
        {
            _portraitMode = portrait;
            if (_ringRoot == null || _autoRoot == null) return;

            if (portrait)
            {
                float lift = Mathf.Max(0f, bottomLift);
                _ringRoot.anchoredPosition = Vector2.zero;
                _ringRoot.sizeDelta = new Vector2(BattlePortraitProfile.DesignWidth, BattlePortraitProfile.DesignHeight);
                if (_ringBaseImage != null) _ringBaseImage.gameObject.SetActive(false);

                for (int i = 0; i < _buttons.Count; i++)
                {
                    var rect = BattlePortraitProfile.CommandButtonRect(i);
                    float y = rect.y - lift;
                    var btn = _buttons[i];
                    btn.Rect.anchoredPosition = new Vector2(rect.x, -y);
                    btn.Rect.sizeDelta = new Vector2(rect.width, rect.height);
                    btn.Plate.preserveAspect = false;
                    BattleRoundCounter.ApplyNineSlice(btn.Plate, "button_9slice");
                    btn.Label.fontSize = 30f;
                    btn.Label.alignment = TextAlignmentOptions.Center;
                    btn.Label.rectTransform.anchorMin = Vector2.zero;
                    btn.Label.rectTransform.anchorMax = Vector2.one;
                    btn.Label.rectTransform.offsetMin = Vector2.zero;
                    btn.Label.rectTransform.offsetMax = Vector2.zero;
                }

                _autoRoot.sizeDelta = new Vector2(BattlePortraitProfile.DesignWidth, BattlePortraitProfile.DesignHeight);
                for (int i = 0; i < _autoButtons.Count; i++)
                {
                    var rect = BattlePortraitProfile.AutoKeyRect(i);
                    float y = rect.y - lift;
                    if (i < _autoFrames.Count && _autoFrames[i] != null)
                    {
                        var fr = _autoFrames[i].rectTransform;
                        fr.anchoredPosition = new Vector2(rect.x - 4f, -(y - 4f));
                        fr.sizeDelta = new Vector2(rect.width + 8f, rect.height + 8f);
                    }
                    var btn = _autoButtons[i];
                    btn.Rect.anchoredPosition = new Vector2(rect.x, -y);
                    btn.Rect.sizeDelta = new Vector2(rect.width, rect.height);
                    btn.Label.fontSizeMax = 30f;
                    btn.Label.alignment = TextAlignmentOptions.Center;
                    btn.Label.rectTransform.anchorMin = Vector2.zero;
                    btn.Label.rectTransform.anchorMax = Vector2.one;
                    btn.Label.rectTransform.offsetMin = Vector2.zero;
                    btn.Label.rectTransform.offsetMax = Vector2.zero;
                }
            }
            else
            {
                _ringRoot.anchoredPosition = new Vector2(CenterX - RingSize * 0.5f, -(CenterY - RingSize * 0.5f));
                _ringRoot.sizeDelta = new Vector2(RingSize, RingSize);
                if (_ringBaseImage != null) _ringBaseImage.gameObject.SetActive(true);

                var plateSprite = BattleArtCatalog.CircleSprite;
                for (int i = 0; i < _buttons.Count; i++)
                {
                    var rect = ButtonRect(i);
                    float x = rect.x - (CenterX - RingSize * 0.5f);
                    float y = rect.y - (CenterY - RingSize * 0.5f);
                    var btn = _buttons[i];
                    btn.Rect.anchoredPosition = new Vector2(x, -y);
                    btn.Rect.sizeDelta = new Vector2(ButtonSize, ButtonSize);
                    btn.Plate.sprite = plateSprite;
                    btn.Plate.type = Image.Type.Simple;
                    btn.Plate.preserveAspect = true;
                    btn.Label.fontSize = 26f;
                }

                _autoRoot.sizeDelta = new Vector2(QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
                for (int i = 0; i < _autoButtons.Count; i++)
                {
                    var rect = AutoKeyRect(i);
                    if (i < _autoFrames.Count && _autoFrames[i] != null)
                    {
                        var fr = _autoFrames[i].rectTransform;
                        fr.anchoredPosition = new Vector2(rect.x - 4f, -(rect.y - 4f));
                        fr.sizeDelta = new Vector2(AutoButtonSize + 8f, AutoButtonSize + 8f);
                    }
                    var btn = _autoButtons[i];
                    btn.Rect.anchoredPosition = new Vector2(rect.x, -rect.y);
                    btn.Rect.sizeDelta = new Vector2(AutoButtonSize, AutoButtonSize);
                    btn.Label.fontSizeMax = 24f;
                }
            }
        }

        public void SetVisible(bool visible)
        {
            _visible = visible;
            ApplyVisibility();
        }

        /// <summary>自动战斗中:环隐藏、三键显示。</summary>
        public void SetAutoMode(bool autoMode)
        {
            _autoMode = autoMode;
            ApplyVisibility();
        }

        /// <summary>
        /// 可用态:canAct 影响攻击/法术/防御/道具;canFlee、canCapture分别控制逃跑与捕捉;
        /// autoInteractable 控制"自动"键,autoOn 决定其文案。
        /// </summary>
        public void SetState(bool canAct, bool canFlee, bool autoInteractable, bool autoOn, bool canCapture = false, bool canItem = true,
            bool canRecallPet = false)
        {
            for (int i = 0; i < _buttons.Count; i++)
            {
                var command = (BattleCommand)i;
                bool interactable;
                switch (command)
                {
                    case BattleCommand.Capture: interactable = canAct && (canCapture || canRecallPet); break;
                    case BattleCommand.Flee: interactable = canAct && canFlee; break;
                    case BattleCommand.Item: interactable = canAct && canItem; break;
                    case BattleCommand.Auto: interactable = autoInteractable; break;
                    default: interactable = canAct; break;
                }
                _buttons[i].SetInteractable(interactable);
            }
            _buttons[(int)BattleCommand.Auto].SetText(autoOn ? UiText.Get(UiTextIds.UI_BATTLE_0007) : UiText.Get(UiTextIds.UI_BATTLE_0005));
            _buttons[(int)BattleCommand.Capture].SetText(canRecallPet ? UiText.Get(UiTextIds.UI_BATTLE_0008) : UiText.Get(UiTextIds.UI_BATTLE_0003));
        }

        /// <summary>「角色」「宠物」键第二行写保存着的自动指令,玩家才知道挂机在放什么;null = 这一方没有可指挥的单位。</summary>
        public void SetAutoCommandNames(string character, string pet)
        {
            SetAutoKeyText(AutoBattleCommand.Character, UiTextIds.GAME_JUBAOZHAI_0129, character);
            SetAutoKeyText(AutoBattleCommand.Pet, UiTextIds.GAME_JUBAOZHAI_0130, pet);
        }

        private void SetAutoKeyText(AutoBattleCommand key, uint nameTextId, string commandName)
        {
            string name = UiText.Get(nameTextId);
            _autoButtons[(int)key].SetText(commandName == null ? name : $"{name}\n<size=70%>{commandName}</size>");
        }

        public void SetAutoKeysInteractable(bool interactable)
        {
            foreach (var button in _autoButtons) button.SetInteractable(interactable);
        }

        private void ApplyVisibility()
        {
            bool ring = _visible && !_autoMode;
            bool auto = _visible && _autoMode;
            if (_ringRoot != null && _ringRoot.gameObject.activeSelf != ring) _ringRoot.gameObject.SetActive(ring);
            if (_autoRoot != null && _autoRoot.gameObject.activeSelf != auto) _autoRoot.gameObject.SetActive(auto);
        }
    }
}
