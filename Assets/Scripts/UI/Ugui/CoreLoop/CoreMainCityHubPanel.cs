using MmorpgClient.Game;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.TeamStyle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.CoreLoop
{
    /// <summary>
    /// 《五行奇谈 · 玩法总览》精装宣纸模态大窗（默认隐藏，点击主城右列「五行玩法」或左下轻进度胶囊打开）：
    /// 严格按 01-wuxing-hub-preview.png 的 1491×813 1:1 构图与间距，使用 QdaoTeamWindowShell V2
    /// 公共模块化图集底座（极细青玉金边外框 + 极细双线切角金卡 + 金扣翠玉/宣纸钮 + 122px 宋画圆徽），
    /// 零整屏死图，1920×1080 画布下以 scale=1.000 原生像素渲染。
    /// </summary>
    public sealed class CoreMainCityHubPanel : MonoBehaviour
    {
        private const string V3Art = "UI/Ugui/WorldHudV3/";
        private const string HubIconsRoot = "UI/Ugui/TeamStyleCommon/Icons/";
        private const float BodyWidth = 1491f;
        private const float BodyHeight = 813f;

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

            // ── 1. 全游共享 team-ui-v2 V2 模块化母壳（1491×813，1:1 对齐 01-wuxing-hub-preview.png）──
            var win = QdaoTeamWindowShell.CreateWindow(
                transform, "CoreHub", BodyWidth, BodyHeight,
                UiText.Get(UiTextIds.UI_CORELOOP_0071), _root.CloseCurrent);
            var content = win.ContentRoot;

            // ── 2. 顶层：权威进度三联卡（y=58..166，紧贴原画留白，零流苏遮挡）────────
            const float topPadX = 36f;
            const float topGap = 12f;
            float topCardW = (BodyWidth - topPadX * 2f - topGap * 2f) / 3f; // 465
            DrawProgressCard(content, "Materials", topPadX, 58f, topCardW, 108f,
                materialReady ? view.MaterialProgressLabel : UiText.Get(UiTextIds.UI_CORELOOP_0072),
                materialReady ? view.MaterialProgressValue : UiText.Get(UiTextIds.UI_CORELOOP_0073),
                view.ClaimableMaterialUnits > 0 ? UiText.Get(UiTextIds.UI_CORELOOP_0074) : null,
                view.ClaimableMaterialUnits > 0 ? _root.OpenMaterialClaim : null,
                null);

            DrawProgressCard(content, "FormalPvp", topPadX + topCardW + topGap, 58f, topCardW, 108f,
                view.FormalPvpLabel,
                rankedProfile == null ? UiText.Get(UiTextIds.UI_CORELOOP_0073)
                    : rankedProfile.CurrentProgress == null ? UiText.Get(UiTextIds.UI_CORELOOP_0075) : view.FormalPvpValue,
                UiText.Get(UiTextIds.UI_CORELOOP_0076), _root.OpenFormalPvp, null);

            DrawProgressCard(content, "SeasonJournal", topPadX + (topCardW + topGap) * 2f, 58f, topCardW, 108f,
                view.SeasonAndJournalLabel,
                seasonJournalReady ? view.SeasonAndJournalValue
                    : seasonState == null || journalState == null ? UiText.Get(UiTextIds.UI_CORELOOP_0073) : UiText.Get(UiTextIds.UI_CORELOOP_0077),
                UiText.Get(UiTextIds.GAME_CORELOOP_0251), _root.OpenSeasonSeal,
                LoadHubIcon("icon_hub_seal_v5", null) ?? SeasonV1UiArt.LoadHudSealIcon());

            // ── 3. 中区：核心玩法 2×3 对称网格（y=177 / 321 / 467，单卡高 136px，122px 宋画圆徽）──
            const float midPadX = 35f;
            const float midGapX = 16f;
            float featW = (BodyWidth - midPadX * 2f - midGapX) * 0.5f; // 702.5
            float col1X = midPadX + featW + midGapX;

            DrawFeatureCard(content, "BossTrial", midPadX, 177f, featW, 136f,
                UiText.Get(UiTextIds.UI_CORELOOP_0078), UiText.Get(UiTextIds.UI_CORELOOP_0079),
                LoadHubIcon("icon_hub_boss_v5", "icon_hub_boss"),
                UiText.Get(UiTextIds.UI_CORELOOP_0080), _root.OpenBossTrials);
            DrawFeatureCard(content, "FormalPvpEntry", col1X, 177f, featW, 136f,
                UiText.Get(UiTextIds.UI_CORELOOP_0081), UiText.Get(UiTextIds.UI_CORELOOP_0082),
                LoadHubIcon("icon_hub_pvp_v5", "icon_hub_pvp"),
                UiText.Get(UiTextIds.UI_CORELOOP_0080), _root.OpenFormalPvp);

            DrawFeatureCard(content, "SeasonRotation", midPadX, 321f, featW, 136f,
                UiText.Get(UiTextIds.UI_CORELOOP_0083), UiText.Get(UiTextIds.UI_CORELOOP_0084),
                LoadHubIcon("icon_hub_rotation_v5", "icon_hub_rotation"),
                UiText.Get(UiTextIds.UI_CORELOOP_0080), _root.OpenRotations);
            DrawFeatureCard(content, "EquipmentPets", col1X, 321f, featW, 136f,
                UiText.Get(UiTextIds.UI_CORELOOP_0085), UiText.Get(UiTextIds.UI_CORELOOP_0086),
                LoadHubIcon("icon_hub_equip_pet_v5", "icon_hub_equip_pet"),
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0064), _root.OpenEquipment,
                UiText.Get(UiTextIds.GAME_BATTLE_0168), _root.OpenPets);

            DrawFeatureCard(content, "WuxingTower", midPadX, 467f, featW, 136f,
                UiText.Get(UiTextIds.UI_CORELOOP_0087), UiText.Get(UiTextIds.UI_CORELOOP_0088),
                LoadHubIcon("icon_hub_tower_v5", null)
                    ?? WuxingExpansionsUiArt.LoadRealmEntryIcon()
                    ?? WuxingExpansionsUiArt.LoadFormationCompassBg(),
                UiText.Get(UiTextIds.UI_CORELOOP_0080), _root.OpenWuxingTower);
            DrawFeatureCard(content, "WuxingFormationsAndDuel", col1X, 467f, featW, 136f,
                UiText.Get(UiTextIds.UI_CORELOOP_0089), UiText.Get(UiTextIds.UI_CORELOOP_0090),
                LoadHubIcon("icon_hub_formation_v5", null)
                    ?? Resources.Load<Sprite>(V3Art + "icon_core_hub")
                    ?? WuxingExpansionsUiArt.LoadFormationCompassBg(),
                UiText.Get(UiTextIds.UI_CORELOOP_0091), _root.OpenWuxingFormations,
                UiText.Get(UiTextIds.UI_CORELOOP_0092), () => _root.OpenCustomDuel());

            // ── 4. 底层：细金祥云分隔线 + 零战力外观与便利直达（y=615..783，与底角桃花零重叠）──
            var spendHeader = QdaoTeamWindowShell.CreateInkText(content, "SpendSectionHeader",
                68f, 619f, 456f, 34f, UiText.Get(UiTextIds.UI_CORELOOP_0093), 24f,
                QdaoTeamWindowShell.Ink, wrap: false, role: QdaoUiTypographyRole.Heading);
            spendHeader.enableAutoSizing = true;
            spendHeader.fontSizeMin = 17f;
            spendHeader.fontSizeMax = 24f;

            QdaoTeamWindowShell.CreateCloudDivider(content, "SpendDivider", 534f, 619f, 678f);
            var zeroStatBtn = QdaoTeamWindowShell.CreateButton(content, "SpendHeaderBadge",
                BodyWidth - 43f - 208f, 614f, 208f, 44f,
                UiText.Get(UiTextIds.GAME_CORELOOP_0255), null, primary: false, compact: true, fontSize: 19f);
            var badgeColors = zeroStatBtn.colors;
            badgeColors.disabledColor = Color.white;
            zeroStatBtn.colors = badgeColors;
            zeroStatBtn.interactable = false;

            var slots = view.SmallSpendSlots;
            if (slots == null) return;
            const float spendPadX = 43f;
            const float spendGap = 10f;
            float spendW = (BodyWidth - spendPadX * 2f - spendGap * 3f) / 4f; // 343.75
            for (int i = 0; i < slots.Count && i < 4; ++i)
            {
                var slot = slots[i];
                if (slot == null) continue;
                float x = spendPadX + i * (spendW + spendGap);
                QdaoTeamWindowShell.CreateCard(content, "SpendSlot" + i, x, 665f, spendW, 118f);

                var sTitle = QdaoTeamWindowShell.CreateInkText(content, "SpendTitle" + i,
                    x + 26f, 688f, spendW - 140f, 34f, slot.Title, 23f,
                    QdaoTeamWindowShell.Ink, wrap: false, role: QdaoUiTypographyRole.Heading);
                sTitle.enableAutoSizing = true;
                sTitle.fontSizeMin = 16f;
                sTitle.fontSizeMax = 23f;

                string subtitle = slot.SlotKey == "convenience_loadouts"
                    ? (_afkStateKnown
                        ? (_afkActive
                            ? UiText.Format(UiTextIds.UI_CORELOOP_0096, unlockedLoadoutSlots, (stage2Tradable ? UiText.Get(UiTextIds.UI_CORELOOP_0094) : UiText.Get(UiTextIds.UI_CORELOOP_0095)))
                            : UiText.Format(UiTextIds.UI_CORELOOP_0097, unlockedLoadoutSlots))
                        : UiText.Get(UiTextIds.UI_CORELOOP_0098))
                    : slot.Subtitle;
                var sSub = QdaoTeamWindowShell.CreateInkText(content, "SpendSubtitle" + i,
                    x + 26f, 728f, spendW - 140f, 38f, subtitle, 15f,
                    QdaoTeamWindowShell.MutedInk, wrap: true, role: QdaoUiTypographyRole.Body);
                sSub.maxVisibleLines = 2;

                var slotKey = slot.SlotKey;
                QdaoTeamWindowShell.CreateButton(content, "SpendOpen" + i, x + spendW - 114f, 701f, 96f, 44f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0100), () => OpenSpend(slotKey),
                    primary: false, compact: true, fontSize: 19f);
            }
        }

        private static Sprite LoadHubIcon(string teamStyleIconKey, string legacyFallbackKey)
        {
            var sprite = QdaoUguiTheme.TryLoadSprite(HubIconsRoot + teamStyleIconKey);
            if (sprite != null) return sprite;
            return !string.IsNullOrEmpty(legacyFallbackKey) ? CoreLoopUiArt.LoadV2(legacyFallbackKey) : null;
        }

        private static void DrawProgressCard(UnityEngine.Transform parent, string key,
            float x, float y, float width, float height, string label, string value,
            string actionLabel, System.Action action, Sprite trailingIcon)
        {
            QdaoTeamWindowShell.CreateCard(parent, key + "Card", x, y, width, height);
            var lbl = QdaoTeamWindowShell.CreateInkText(parent, key + "Label", x + 28f, y + 16f, width - 56f, 26f,
                label, 18f, QdaoTeamWindowShell.MutedInk, wrap: false, role: QdaoUiTypographyRole.Body);
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = 14f;
            lbl.fontSizeMax = 18f;

            float valueWidth = string.IsNullOrEmpty(actionLabel)
                ? width - 56f
                : width - (trailingIcon != null ? 216f : 172f);
            var val = QdaoTeamWindowShell.CreateInkText(parent, key + "Value", x + 28f, y + 52f, valueWidth, 40f,
                value, 25f, QdaoTeamWindowShell.Ink, wrap: false, role: QdaoUiTypographyRole.Heading);
            val.enableAutoSizing = true;
            val.fontSizeMin = 17f;
            val.fontSizeMax = 25f;

            if (trailingIcon != null)
            {
                var icon = QdaoUguiFactory.CreateImage(key + "Icon", parent, x + width - 188f, y + 48f, 42f, 42f,
                    trailingIcon, false);
                icon.preserveAspect = true;
            }
            if (!string.IsNullOrEmpty(actionLabel) && action != null)
            {
                QdaoTeamWindowShell.CreateButton(parent, key + "Action", x + width - 140f, y + 44f, 120f, 46f,
                    actionLabel, action, primary: true, compact: true, fontSize: 20f);
            }
        }

        private static void DrawFeatureCard(UnityEngine.Transform parent, string key,
            float x, float y, float width, float height, string title, string subtitle, Sprite icon,
            string primaryLabel, System.Action primaryAction,
            string secondaryLabel = null, System.Action secondaryAction = null)
        {
            QdaoTeamWindowShell.CreateCard(parent, key + "Card", x, y, width, height);
            if (icon != null)
            {
                var iconImg = QdaoUguiFactory.CreateImage(key + "Icon", parent, x + 26f, y + 7f, 122f, 122f, icon, false);
                iconImg.preserveAspect = true;
            }
            else
            {
                CoreLoopUiArt.Image(key + "Icon", parent, x + 26f, y + 7f, 122f, 122f,
                    "badge", new Color(.82f, .9f, .82f, .8f));
            }

            bool hasSecondary = !string.IsNullOrEmpty(secondaryLabel) && secondaryAction != null;
            float textWidth = hasSecondary ? width - 456f : width - 372f;
            var titleLbl = QdaoTeamWindowShell.CreateInkText(parent, key + "Title", x + 174f, y + 26f, textWidth, 44f,
                title, 33f, QdaoTeamWindowShell.Ink, wrap: false, role: QdaoUiTypographyRole.Heading);
            titleLbl.enableAutoSizing = true;
            titleLbl.fontSizeMin = 24f;
            titleLbl.fontSizeMax = 33f;

            var sumLbl = QdaoTeamWindowShell.CreateInkText(parent, key + "Summary", x + 174f, y + 76f, textWidth, 34f,
                subtitle, 19f, QdaoTeamWindowShell.MutedInk, wrap: false, role: QdaoUiTypographyRole.Body);
            sumLbl.enableAutoSizing = true;
            sumLbl.fontSizeMin = 14f;
            sumLbl.fontSizeMax = 19f;

            if (hasSecondary)
            {
                QdaoTeamWindowShell.CreateButton(parent, key + "Primary", x + width - 266f, y + 42f, 118f, 52f,
                    primaryLabel, primaryAction, primary: true, compact: true, fontSize: 22f);
                QdaoTeamWindowShell.CreateButton(parent, key + "Secondary", x + width - 138f, y + 42f, 118f, 52f,
                    secondaryLabel, secondaryAction, primary: false, compact: true, fontSize: 22f);
            }
            else
            {
                QdaoTeamWindowShell.CreateButton(parent, key + "Open", x + width - 182f, y + 42f, 158f, 52f,
                    primaryLabel, primaryAction, primary: true, compact: false, fontSize: 24f);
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
