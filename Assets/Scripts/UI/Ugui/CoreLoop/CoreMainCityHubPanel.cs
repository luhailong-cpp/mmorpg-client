using MmorpgClient.Game;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.UI.Ugui.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.CoreLoop
{
    /// <summary>
    /// 《五行奇谈 · 玩法总览》精装宣纸模态大窗（默认隐藏，点击主城右列「五行玩法」或左下轻进度胶囊打开）：
    /// 采用与主城 HUD 同源的 WorldHudV3/core_hub_shell（1493×985 原生 1:1 空底壳，零拉伸），
    /// 完整保留 3 项权威进度、5 大核心玩法入口、五行阵法/道友切磋坊及 4 项零战力预览，
    /// 不再常驻铺满主城屏幕，彻底消除大世界 UI 重叠与信息过载。
    /// </summary>
    public sealed class CoreMainCityHubPanel : MonoBehaviour
    {
        private const string V3Art = "UI/Ugui/WorldHudV3/";
        private const float ShellWidth = 1493f;
        private const float ShellHeight = 985f;
        private const float ShellOffsetX = (2560f - ShellWidth) * 0.5f; // 533.5
        private const float ShellOffsetY = (1080f - ShellHeight) * 0.5f; // 47.5

        private CoreGameplayUiRoot _root;
        private CoreGameplayLoopClient _core;
        private GameClient _game;
        private bool _afkStateKnown;
        private bool _afkActive;

        public bool IsVisible => gameObject.activeSelf;

        public void Initialize(CoreGameplayUiRoot root, CoreGameplayLoopClient core, GameClient game)
        {
            _root = root;
            _core = core;
            _game = game;
            Refresh();
            Hide();
        }

        public void Show()
        {
            if (IsVisible) return;
            gameObject.SetActive(true);
            Refresh();
        }

        public void Hide() => gameObject.SetActive(false);

        public void Tick()
        {
            var client = AfkPassUiRoot.Instance?.Client;
            bool known = client != null && client.Ready && client.Info != null;
            bool active = known && client.Active;
            if (known == _afkStateKnown && active == _afkActive) return;
            _afkStateKnown = known;
            _afkActive = active;
            if (IsVisible) Refresh();
        }

        public void Refresh()
        {
            if (_root == null || _core == null) return;
            CoreLoopUiArt.Clear(transform);

            var afkClient = AfkPassUiRoot.Instance?.Client;
            _afkStateKnown = afkClient != null && afkClient.Ready && afkClient.Info != null;
            _afkActive = _afkStateKnown && afkClient.Active;
            uint afkLoadoutSlots = afkClient?.Info != null && afkClient.Info.UnlockedLoadoutSlots > 0
                ? afkClient.Info.UnlockedLoadoutSlots
                : (_afkActive ? 4u : 2u);
            uint equipLoadoutSlots = _game?.Features?.EquipLoadouts != null
                ? _game.Features.EquipLoadouts.UnlockedSchemeCount
                : 0u;
            uint unlockedLoadoutSlots = System.Math.Max(afkLoadoutSlots, equipLoadoutSlots);
            bool stage2Tradable = afkClient?.Info?.Stage2TradableEnabled == true;

            var view = _core.BuildMainCityHub(hasAfkPass: _afkActive, unlockedLoadoutSlots: unlockedLoadoutSlots);
            bool materialReady = _game?.Features?.EquipmentMaterialReward != null;
            var rankedProfile = _game?.Ranked?.Profile;
            var seasonState = _game?.Season?.Snapshot;
            var journalState = _game?.TrialJournal?.Snapshot;
            bool seasonJournalReady = seasonState?.Available == true && journalState?.Available == true;

            // ── 1. 同源 1:1 精装无字宣纸空底壳（1493×985 原比例居中，零拉伸）─────
            var shellRoot = QdaoUguiFactory.CreateCenteredRect("CoreHubShellRoot", transform, ShellWidth, ShellHeight);
            QdaoMaster1to1.AttachSafeFit(shellRoot, ShellWidth, ShellHeight);
            var shellSprite = Resources.Load<Sprite>(V3Art + "core_hub_shell");
            if (shellSprite != null)
            {
                var shellImg = QdaoUguiFactory.CreateImage("CoreHubShellBg", shellRoot,
                    0f, 0f, ShellWidth, ShellHeight, shellSprite, raycastTarget: true);
                shellImg.preserveAspect = true;
            }
            else
            {
                CoreLoopUiArt.Frame(transform, UiText.Get(UiTextIds.UI_CORELOOP_0071), _root.CloseCurrent);
            }

            // 顶部居中翡翠玉匾标题（精确落在 core_hub_shell 绿玉匾内区 x=518..993, y=57..126）
            var titleText = CoreLoopUiArt.Text("CoreHubTitle", shellRoot,
                518f, 57f, 476f, 68f, UiText.Get(UiTextIds.UI_CORELOOP_0071), 36f, CoreLoopUiArt.Ivory,
                bold: true, wrap: false, alignment: TextAlignmentOptions.Center);
            titleText.enableAutoSizing = true;
            titleText.fontSizeMin = 24f;
            titleText.fontSizeMax = 36f;

            // 右上朱砂圆扣关闭钮（精确对准 core_hub_shell 圆心 1392.5, 89.0，半径 40）
            var closeBtn = QdaoUguiFactory.CreateHitButton("CoreHubClose", shellRoot, 1353f, 48f, 80f, 82f);
            closeBtn.onClick.AddListener(_root.CloseCurrent);
            var closeGlyph = CoreLoopUiArt.Text("CoreHubCloseGlyph", closeBtn.transform,
                0f, 0f, 80f, 82f, "✕", 36f, CoreLoopUiArt.Ivory, true, false, TextAlignmentOptions.Center);
            closeGlyph.raycastTarget = false;

            // ── 2. 顶层：权威进度三联卡（x=188..1318, y=166..278，宽 1130）────────
            var cardSprite = Resources.Load<Sprite>(V3Art + "action_card");
            DrawProgressCard(shellRoot, cardSprite, "Materials", 188f, 166f, 364f, 112f,
                materialReady ? view.MaterialProgressLabel : UiText.Get(UiTextIds.UI_CORELOOP_0072),
                materialReady ? view.MaterialProgressValue : UiText.Get(UiTextIds.UI_CORELOOP_0073),
                view.ClaimableMaterialUnits > 0 ? UiText.Get(UiTextIds.UI_CORELOOP_0074) : null,
                view.ClaimableMaterialUnits > 0 ? _root.OpenMaterialClaim : null,
                null);

            DrawProgressCard(shellRoot, cardSprite, "FormalPvp", 571f, 166f, 364f, 112f,
                view.FormalPvpLabel,
                rankedProfile == null ? UiText.Get(UiTextIds.UI_CORELOOP_0073)
                    : rankedProfile.CurrentProgress == null ? UiText.Get(UiTextIds.UI_CORELOOP_0075) : view.FormalPvpValue,
                UiText.Get(UiTextIds.UI_CORELOOP_0076), _root.OpenFormalPvp, null);

            DrawProgressCard(shellRoot, cardSprite, "SeasonJournal", 954f, 166f, 364f, 112f,
                view.SeasonAndJournalLabel,
                seasonJournalReady ? view.SeasonAndJournalValue
                    : seasonState == null || journalState == null ? UiText.Get(UiTextIds.UI_CORELOOP_0073) : UiText.Get(UiTextIds.UI_CORELOOP_0077),
                UiText.Get(UiTextIds.GAME_CORELOOP_0251), _root.OpenSeasonSeal,
                SeasonV1UiArt.LoadHudSealIcon());

            // ── 3. 中区：核心玩法 2×3 对称网格（x=188..1318, y=296..666）──────────
            DrawFeatureCard(shellRoot, cardSprite, "BossTrial", 188f, 296f, 554f, 114f,
                UiText.Get(UiTextIds.UI_CORELOOP_0078), UiText.Get(UiTextIds.UI_CORELOOP_0079), "icon_hub_boss",
                UiText.Get(UiTextIds.UI_CORELOOP_0080), _root.OpenBossTrials);
            DrawFeatureCard(shellRoot, cardSprite, "FormalPvpEntry", 764f, 296f, 554f, 114f,
                UiText.Get(UiTextIds.UI_CORELOOP_0081), UiText.Get(UiTextIds.UI_CORELOOP_0082), "icon_hub_pvp",
                UiText.Get(UiTextIds.UI_CORELOOP_0080), _root.OpenFormalPvp);

            DrawFeatureCard(shellRoot, cardSprite, "SeasonRotation", 188f, 424f, 554f, 114f,
                UiText.Get(UiTextIds.UI_CORELOOP_0083), UiText.Get(UiTextIds.UI_CORELOOP_0084), "icon_hub_rotation",
                UiText.Get(UiTextIds.UI_CORELOOP_0080), _root.OpenRotations);
            DrawFeatureCard(shellRoot, cardSprite, "EquipmentPets", 764f, 424f, 554f, 114f,
                UiText.Get(UiTextIds.UI_CORELOOP_0085), UiText.Get(UiTextIds.UI_CORELOOP_0086), "icon_hub_equip_pet",
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0064), _root.OpenEquipment, UiText.Get(UiTextIds.GAME_BATTLE_0168), _root.OpenPets);

            DrawFeatureCard(shellRoot, cardSprite, "WuxingTower", 188f, 552f, 554f, 114f,
                UiText.Get(UiTextIds.UI_CORELOOP_0087), UiText.Get(UiTextIds.UI_CORELOOP_0088), "icon_hub_rotation",
                UiText.Get(UiTextIds.UI_CORELOOP_0080), _root.OpenWuxingTower,
                customIcon: WuxingExpansionsUiArt.LoadRealmEntryIcon() ?? WuxingExpansionsUiArt.LoadFormationCompassBg());
            DrawFeatureCard(shellRoot, cardSprite, "WuxingFormationsAndDuel", 764f, 552f, 554f, 114f,
                UiText.Get(UiTextIds.UI_CORELOOP_0089), UiText.Get(UiTextIds.UI_CORELOOP_0090), "icon_hub_pvp",
                UiText.Get(UiTextIds.UI_CORELOOP_0091), _root.OpenWuxingFormations, UiText.Get(UiTextIds.UI_CORELOOP_0092), () => _root.OpenCustomDuel(),
                customIcon: WuxingExpansionsUiArt.LoadFormationCompassBg() ?? Resources.Load<Sprite>(V3Art + "icon_core_hub"));

            // ── 4. 底层：零战力外观与便利直达（x=226..1318，避开左下玉兔花灯，零蹭边）──
            CoreLoopUiArt.Text("SpendSectionHeader", shellRoot, 228f, 684f, 660f, 34f,
                UiText.Get(UiTextIds.UI_CORELOOP_0093), 21f, CoreLoopUiArt.DeepJade, true);
            CoreLoopUiArt.Badge(shellRoot, "SpendHeaderBadge", 1006f, 680f, 312f,
                UiText.Get(UiTextIds.GAME_CORELOOP_0255), CoreLoopUiArt.Warning);

            var slots = view.SmallSpendSlots;
            if (slots == null) return;
            for (int i = 0; i < slots.Count && i < 4; ++i)
            {
                var slot = slots[i];
                if (slot == null) continue;
                float x = 226f + i * 276f;
                CreateV3PaperCard(shellRoot, cardSprite, "SpendSlot" + i, x, 728f, 264f, 156f);
                var sTitle = CoreLoopUiArt.Text("SpendTitle" + i, shellRoot, x + 18f, 738f, 228f, 30f,
                    slot.Title, 18f, CoreLoopUiArt.Ink, true);
                sTitle.enableAutoSizing = true;
                sTitle.fontSizeMin = 14f;
                sTitle.fontSizeMax = 18f;

                string subtitle = slot.SlotKey == "convenience_loadouts"
                    ? (_afkStateKnown
                        ? (_afkActive
                            ? UiText.Format(UiTextIds.UI_CORELOOP_0096,unlockedLoadoutSlots,(stage2Tradable ? UiText.Get(UiTextIds.UI_CORELOOP_0094) : UiText.Get(UiTextIds.UI_CORELOOP_0095)))
                            : UiText.Format(UiTextIds.UI_CORELOOP_0097,unlockedLoadoutSlots))
                        : UiText.Get(UiTextIds.UI_CORELOOP_0098))
                    : slot.Subtitle;
                var sSub = CoreLoopUiArt.Text("SpendSubtitle" + i, shellRoot, x + 18f, 770f, 228f, 58f,
                    subtitle, 15f, CoreLoopUiArt.Muted, false, true);
                sSub.overflowMode = TextOverflowModes.Ellipsis;

                var slotKey = slot.SlotKey;
                CoreLoopUiArt.Text("SpendZeroStat" + i, shellRoot, x + 18f, 838f, 126f, 28f,
                    slot.PaymentEnabled ? slot.StatusBadge : UiText.Get(UiTextIds.UI_CORELOOP_0099), 14f, CoreLoopUiArt.Warning, true);
                CreateV3SmallButton(shellRoot, "SpendOpen" + i, x + 154f, 834f, 92f, 36f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0100), () => OpenSpend(slotKey), primary: false, fontSize: 16f);
            }
        }

        private static void CreateV3PaperCard(UnityEngine.Transform parent, Sprite cardSprite, string name,
            float x, float y, float width, float height)
        {
            if (cardSprite != null)
            {
                var img = QdaoUguiFactory.CreateImage(name, parent, x, y, width, height, cardSprite, false);
                img.type = Image.Type.Sliced;
                img.color = Color.white;
            }
            else
            {
                CoreLoopUiArt.Card(parent, name, x, y, width, height);
            }
        }

        private static Button CreateV3SmallButton(UnityEngine.Transform parent, string name,
            float x, float y, float width, float height, string label, System.Action onClick,
            bool primary, float fontSize)
        {
            var sprite = Resources.Load<Sprite>(primary ? V3Art + "pill_btn_jade" : V3Art + "side_collapse_btn");
            if (sprite != null)
            {
                var btn = QdaoUguiFactory.CreateArtButton(name, parent, x, y, width, height, sprite, out var art);
                art.type = sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                art.color = Color.white;
                if (onClick != null) btn.onClick.AddListener(() => onClick());
                var txt = CoreLoopUiArt.Text(name + "Label", btn.transform, 8f, 0f, width - 16f, height,
                    label, fontSize, primary ? CoreLoopUiArt.Ivory : CoreLoopUiArt.DeepJade,
                    bold: true, wrap: false, alignment: TextAlignmentOptions.Center);
                txt.enableAutoSizing = true;
                txt.fontSizeMin = 13f;
                txt.fontSizeMax = fontSize;
                return btn;
            }
            return CoreLoopUiArt.Button(name, parent, x, y, width, height, label, onClick, true, primary, fontSize);
        }

        private static void DrawProgressCard(UnityEngine.Transform parent, Sprite cardSprite, string key,
            float x, float y, float width, float height, string label, string value,
            string actionLabel, System.Action action, Sprite trailingIcon)
        {
            CreateV3PaperCard(parent, cardSprite, key + "Card", x, y, width, height);
            var lbl = CoreLoopUiArt.Text(key + "Label", parent, x + 24f, y + 14f, width - 48f, 28f,
                label, 18f, CoreLoopUiArt.Muted, true);
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = 14f;
            lbl.fontSizeMax = 18f;

            float valueWidth = string.IsNullOrEmpty(actionLabel) ? width - 48f : width - 152f;
            var val = CoreLoopUiArt.Text(key + "Value", parent, x + 24f, y + 48f, valueWidth, 46f,
                value, 22f, CoreLoopUiArt.DeepJade, true, true);
            val.enableAutoSizing = true;
            val.fontSizeMin = 15f;
            val.fontSizeMax = 22f;

            if (trailingIcon != null)
            {
                var icon = QdaoUguiFactory.CreateImage(key + "Icon", parent, x + width - 150f, y + 54f, 34f, 34f,
                    trailingIcon, false);
                icon.preserveAspect = true;
            }
            if (!string.IsNullOrEmpty(actionLabel) && action != null)
            {
                CreateV3SmallButton(parent, key + "Action", x + width - 112f, y + 54f, 96f, 38f,
                    actionLabel, action, primary: true, fontSize: 17f);
            }
        }

        private static void DrawFeatureCard(UnityEngine.Transform parent, Sprite cardSprite, string key,
            float x, float y, float width, float height, string title, string subtitle, string iconKey,
            string primaryLabel, System.Action primaryAction,
            string secondaryLabel = null, System.Action secondaryAction = null,
            Sprite customIcon = null)
        {
            CreateV3PaperCard(parent, cardSprite, key + "Card", x, y, width, height);
            var icon = customIcon ?? CoreLoopUiArt.LoadV2(iconKey);
            if (icon != null)
            {
                var iconImg = QdaoUguiFactory.CreateImage(key + "Icon", parent, x + 18f, y + 23f, 68f, 68f, icon, false);
                iconImg.preserveAspect = true;
            }
            else
            {
                CoreLoopUiArt.Image(key + "Icon", parent, x + 18f, y + 23f, 68f, 68f,
                    "badge", new Color(.82f, .9f, .82f, .8f));
            }

            bool hasSecondary = !string.IsNullOrEmpty(secondaryLabel) && secondaryAction != null;
            float textWidth = hasSecondary ? width - 310f : width - 216f;
            var titleLbl = CoreLoopUiArt.Text(key + "Title", parent, x + 98f, y + 18f, textWidth, 38f,
                title, 26f, CoreLoopUiArt.DeepJade, true);
            titleLbl.enableAutoSizing = true;
            titleLbl.fontSizeMin = 20f;
            titleLbl.fontSizeMax = 26f;

            var sumLbl = CoreLoopUiArt.Text(key + "Summary", parent, x + 98f, y + 60f, textWidth, 38f,
                subtitle, 17f, CoreLoopUiArt.Muted, false, true);
            sumLbl.enableAutoSizing = true;
            sumLbl.fontSizeMin = 13f;
            sumLbl.fontSizeMax = 17f;

            if (hasSecondary)
            {
                CreateV3SmallButton(parent, key + "Primary", x + width - 198f, y + 36f, 88f, 42f,
                    primaryLabel, primaryAction, primary: true, fontSize: 18f);
                CreateV3SmallButton(parent, key + "Secondary", x + width - 102f, y + 36f, 88f, 42f,
                    secondaryLabel, secondaryAction, primary: false, fontSize: 18f);
            }
            else
            {
                CreateV3SmallButton(parent, key + "Open", x + width - 114f, y + 36f, 96f, 42f,
                    primaryLabel, primaryAction, primary: true, fontSize: 19f);
            }
        }

        private void OpenSpend(string slotKey)
        {
            switch (slotKey)
            {
                case "wardrobe": _root.OpenSpendPreview(slotKey); break;
                case "season_journal": _root.OpenTrialJournal(); break;
                case "convenience_loadouts":
                    _root.CloseCurrent();
                    if (AfkPassUiRoot.Instance != null) AfkPassUiRoot.Instance.ShowPanel();
                    else _root.OpenSpendPreview(slotKey);
                    break;
                case "material_market": _root.OpenSpendPreview(slotKey); break;
            }
        }
    }
}
