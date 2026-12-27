using System.Collections.Generic;
using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Season;
using MmorpgClient.UI.Ugui.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.CoreLoop
{
    /// <summary>
    /// 五行幻境 V2 · 五行奇策轻肉鸽秘境（6 关分岔探索 + 双模式 + 3 同系五行共鸣）：
    ///   - 顶部摘要条：模式标识、本周首通 6 关位图、双模式最速回合与随时中断/跨周保留说明；
    ///   - 上方路线板：从左到右 6 关分岔路线（第 2 关精英/奇遇、第 4 关精英/休整、第 6 关终局首领）；
    ///   - 下方构筑区：五行共鸣横幅、已铭刻五行奇策栏、开局双模式/公平 3×3 预设切换、分岔/战斗行动条；
    ///   - 独立弹层：奇遇事件/秘境休整二选一弹层、战后五行奇策三选一弹层；
    ///   - 右侧分榜：本人流派 Top 20 / 公平试炼 Top 20 物理隔离切页。
    /// </summary>
    public sealed class WuxingTowerPanel : MonoBehaviour
    {
        private const string MasterRoot = "UI/Ugui/CoreLoopV2/Master1to1/WuxingTower";
        private const float MasterW = 1920f;
        private const float MasterH = 1080f;

        private CoreGameplayUiRoot _root;
        private GameClient _game;

        private bool _selectedFairPreset;
        private uint _selectedCharPresetId = WuxingExpansionModels.DefaultFairCharPresetId;
        private uint _selectedPetPresetId = WuxingExpansionModels.DefaultFairPetPresetId;
        private bool _showPresetLeaderboard;
        private uint _selectedUpgradeBoonId;

        public bool IsVisible => gameObject.activeSelf;

        public void Initialize(CoreGameplayUiRoot root, CoreGameplayLoopClient core, GameClient game)
        {
            _root = root;
            _game = game;
            Refresh();
            Hide();
        }

        public void Show()
        {
            gameObject.SetActive(true);
            _game?.Season?.RequestWuxingTowerState(force: true);
            PreBattleLoadoutQuickBar.EnsureRequested(_game?.Features);
            Refresh();
        }

        public void Hide() => gameObject.SetActive(false);

        public void Refresh()
        {
            if (_root == null || _game == null) return;
            var season = _game.Season;
            var tower = season?.TowerSnapshot;
            CoreLoopUiArt.Clear(transform);
            CoreLoopUiArt.Frame(transform, UiText.Get(UiTextIds.UI_CORELOOP_0305), _root.CloseCurrent);

            if (tower == null)
            {
                CoreLoopUiArt.Text("TowerLoading", transform, 400f, 430f, 1760f, 100f,
                    season?.TowerStatePending == true ? UiText.Get(UiTextIds.UI_CORELOOP_0306) : UiText.Get(UiTextIds.UI_CORELOOP_0307),
                    32f, CoreLoopUiArt.Muted, false, true, TextAlignmentOptions.Center);
                CoreLoopUiArt.Button("TowerRetry", transform, 1070f, 560f, 420f, 66f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0308), () => season?.RequestWuxingTowerState(true), season?.TowerStatePending != true, true, 25f);
                return;
            }

            bool busy = season.ActionPending;
            uint maxNodes = tower.MaxFloors > 0u ? tower.MaxFloors : WuxingExpansionModels.RealmV2MaxNodes;
            uint curNode = tower.CurrentFloor >= 1u ? tower.CurrentFloor : 1u;
            int clearedNodes = WuxingExpansionModels.CountClearedNodes(tower.WeeklyClearedMask, maxNodes);
            string leylineName = WuxingExpansionModels.ElementName(tower.CurrentFloorLeylineElement);

            // 顶部摘要条（x=295..2265, y=232..306）
            CoreLoopUiArt.Card(transform, "TowerSummaryBar", 295f, 232f, 1970f, 74f);
            var leySprite = WuxingExpansionsUiArt.LoadElementIcon(tower.CurrentFloorLeylineElement);
            if (leySprite != null)
                SeasonV1UiArt.CreateFixedIcon(transform, "TowerLeylineIcon", 314f, 247f, 44f, 44f, leySprite, Color.clear);

            string modeTag = tower.RunActive
                ? (tower.UseFreePreset ? UiText.Get(UiTextIds.UI_CORELOOP_0309) : UiText.Get(UiTextIds.UI_CORELOOP_0310))
                : UiText.Get(UiTextIds.UI_CORELOOP_0311);
            string bestSelf = tower.BestRoundsSelf > 0u ? UiText.Format(UiTextIds.UI_CORELOOP_0312,tower.BestRoundsSelf) : UiText.Get(UiTextIds.UI_CORELOOP_0313);
            string bestPreset = tower.BestRoundsPreset > 0u ? UiText.Format(UiTextIds.UI_CORELOOP_0312,tower.BestRoundsPreset) : UiText.Get(UiTextIds.UI_CORELOOP_0313);
            CoreLoopUiArt.Text("TowerSummaryLeft", transform, leySprite != null ? 366f : 322f, 244f, 1180f, 50f,
                UiText.Format(UiTextIds.UI_CORELOOP_0314,clearedNodes,maxNodes,modeTag,leylineName,bestSelf,bestPreset),
                22f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.MidlineLeft);
            CoreLoopUiArt.Text("TowerZeroP2wNote", transform, 1550f, 248f, 692f, 42f,
                UiText.Get(UiTextIds.UI_CORELOOP_0315),
                19f, CoreLoopUiArt.Warning, true, false, TextAlignmentOptions.MidlineRight);

            // 上方路线板：6 关分岔探索路线图（x=295..1685, y=316..540）
            DrawRouteBoard(season, tower, curNode, maxNodes, busy);

            // 下方主体卡片：共鸣横幅 + 已选奇策 / 开局设置 + 行动按钮（x=295..1685, y=550..936）
            DrawBuildAndActionCard(season, tower, curNode, maxNodes, busy);

            // 右侧双模式分榜卡片（x=1702..2265, y=316..936）
            DrawLeaderboardCard(tower, maxNodes);

            // 奇遇事件 / 秘境休整二选一弹层
            if (tower.RunActive && tower.PendingOfferSigilIds.Count == 0 && tower.PendingEventKind != WuxingExpansionModels.RealmEventNone)
                DrawEventResolveOverlay(season, tower, busy);

            // 战后三选一五行奇策弹层（最高层级）
            if (tower.RunActive && tower.PendingOfferSigilIds.Count > 0)
                DrawBoonDraftOverlay(season, tower, busy);
        }

        private void DrawRouteBoard(SeasonClient season, global::WuxingTowerStateSnapshot tower, uint curNode, uint maxNodes, bool busy)
        {
            const float bx = 295f;
            const float by = 316f;
            const float bw = 1390f;
            const float bh = 224f;

            var boardBg = WuxingExpansionsUiArt.LoadRealmRouteBoardBg();
            if (boardBg != null)
            {
                var img = QdaoUguiFactory.CreateImage("RouteBoardBg", transform, bx, by, bw, bh, boardBg, false);
                img.type = boardBg.border.sqrMagnitude > 0f ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                img.preserveAspect = false;
            }
            else
            {
                CoreLoopUiArt.Card(transform, "RouteBoardBg", bx, by, bw, bh);
            }

            string routeHeader = tower.RunActive
                ? UiText.Format(UiTextIds.UI_CORELOOP_0316,curNode,maxNodes,WuxingExpansionModels.RealmNodeKindLabel(tower.CurrentNodeKind),tower.RunTotalRounds)
                : UiText.Get(UiTextIds.UI_CORELOOP_0317);
            CoreLoopUiArt.Text("RouteHeader", transform, bx + 22f, by + 10f, bw - 44f, 30f,
                routeHeader, 20f, CoreLoopUiArt.DeepJade, true);

            // 六关横向排布连接线
            float[] xs = { 340f, 560f, 780f, 1000f, 1220f, 1440f };
            float midY = by + 114f;
            for (int i = 0; i < 5; ++i)
            {
                float lx = xs[i] + 150f;
                float lw = xs[i + 1] - lx + 8f;
                CoreLoopUiArt.Image("RouteLine" + i, transform, lx, midY + 20f, lw, 4f, null,
                    new Color(0.32f, 0.50f, 0.43f, 0.45f));
            }

            bool branch2Right = (tower.RouteChoiceMask & 1u) != 0u;
            bool branch4Right = (tower.RouteChoiceMask & 2u) != 0u;

            // Node 1: 初探普通战
            DrawSingleRouteNode("Node1", xs[0], midY - 12f, 1u, WuxingExpansionModels.RealmNodeNormal, UiText.Get(UiTextIds.UI_CORELOOP_0318), UiText.Get(UiTextIds.UI_CORELOOP_0319),
                tower.RunActive && curNode == 1u,
                (tower.RunActive && curNode > 1u) || WuxingExpansionModels.IsNodeCleared(tower.WeeklyClearedMask, 1u, maxNodes));

            // Node 2: 分岔（上路 精英强敌 / 下路 奇遇事件）
            bool n2Picking = tower.RunActive && curNode == 2u && tower.CurrentNodeKind == WuxingExpansionModels.RealmNodeNeedBranch;
            bool n2ActiveElite = tower.RunActive && curNode == 2u && tower.CurrentNodeKind == WuxingExpansionModels.RealmNodeElite;
            bool n2ActiveEvent = tower.RunActive && curNode == 2u && tower.CurrentNodeKind == WuxingExpansionModels.RealmNodeEvent;
            bool n2Passed = tower.RunActive && curNode > 2u;
            DrawBranchPairNode("Node2", xs[1], by + 48f, 2u,
                WuxingExpansionModels.RealmNodeElite, UiText.Get(UiTextIds.UI_CORELOOP_0320), n2ActiveElite, n2Passed && !branch2Right,
                WuxingExpansionModels.RealmNodeEvent, UiText.Get(UiTextIds.UI_CORELOOP_0321), n2ActiveEvent, n2Passed && branch2Right,
                n2Picking && !busy,
                () => season.ChooseWuxingRealmBranch(WuxingExpansionModels.RealmBranchElite),
                () => season.ChooseWuxingRealmBranch(WuxingExpansionModels.RealmBranchSpecial));

            // Node 3: 灵脉普通战
            DrawSingleRouteNode("Node3", xs[2], midY - 12f, 3u, WuxingExpansionModels.RealmNodeNormal, UiText.Get(UiTextIds.UI_CORELOOP_0322), UiText.Get(UiTextIds.UI_CORELOOP_0323),
                tower.RunActive && curNode == 3u,
                (tower.RunActive && curNode > 3u) || WuxingExpansionModels.IsNodeCleared(tower.WeeklyClearedMask, 3u, maxNodes));

            // Node 4: 分岔（上路 精英强敌 / 下路 秘境休整）
            bool n4Picking = tower.RunActive && curNode == 4u && tower.CurrentNodeKind == WuxingExpansionModels.RealmNodeNeedBranch;
            bool n4ActiveElite = tower.RunActive && curNode == 4u && tower.CurrentNodeKind == WuxingExpansionModels.RealmNodeElite;
            bool n4ActiveRest = tower.RunActive && curNode == 4u && tower.CurrentNodeKind == WuxingExpansionModels.RealmNodeRest;
            bool n4Passed = tower.RunActive && curNode > 4u;
            DrawBranchPairNode("Node4", xs[3], by + 48f, 4u,
                WuxingExpansionModels.RealmNodeElite, UiText.Get(UiTextIds.UI_CORELOOP_0324), n4ActiveElite, n4Passed && !branch4Right,
                WuxingExpansionModels.RealmNodeRest, UiText.Get(UiTextIds.UI_CORELOOP_0325), n4ActiveRest, n4Passed && branch4Right,
                n4Picking && !busy,
                () => season.ChooseWuxingRealmBranch(WuxingExpansionModels.RealmBranchElite),
                () => season.ChooseWuxingRealmBranch(WuxingExpansionModels.RealmBranchSpecial));

            // Node 5: 险境精英战
            DrawSingleRouteNode("Node5", xs[4], midY - 12f, 5u, WuxingExpansionModels.RealmNodeElite, UiText.Get(UiTextIds.UI_CORELOOP_0326), UiText.Get(UiTextIds.UI_CORELOOP_0327),
                tower.RunActive && curNode == 5u,
                (tower.RunActive && curNode > 5u) || WuxingExpansionModels.IsNodeCleared(tower.WeeklyClearedMask, 5u, maxNodes));

            // Node 6: 终局首领
            DrawSingleRouteNode("Node6", xs[5], midY - 12f, 6u, WuxingExpansionModels.RealmNodeBoss, UiText.Get(UiTextIds.UI_CORELOOP_0328), UiText.Get(UiTextIds.GAME_CORELOOP_0375),
                tower.RunActive && curNode == 6u,
                WuxingExpansionModels.IsNodeCleared(tower.WeeklyClearedMask, 6u, maxNodes));
        }

        private void DrawSingleRouteNode(string key, float x, float y, uint nodeIndex, uint nodeKind, string title, string subtitle,
            bool isCurrent, bool isCleared)
        {
            const float w = 158f;
            const float h = 84f;
            Color bg = isCurrent
                ? new Color(0.13f, 0.44f, 0.33f, 0.96f)
                : isCleared
                    ? new Color(0.84f, 0.93f, 0.86f, 0.95f)
                    : nodeKind == WuxingExpansionModels.RealmNodeBoss
                        ? new Color(0.97f, 0.90f, 0.76f, 0.95f)
                        : new Color(0.95f, 0.93f, 0.87f, 0.94f);
            CoreLoopUiArt.Image(key + "Bg", transform, x, y, w, h, null, bg);

            var icon = WuxingExpansionsUiArt.LoadRealmNodeIcon(nodeKind);
            if (icon != null)
                SeasonV1UiArt.CreateFixedIcon(transform, key + "Icon", x + 8f, y + 16f, 48f, 48f, icon, Color.clear);

            float tx = icon != null ? x + 60f : x + 10f;
            float tw = icon != null ? w - 66f : w - 20f;
            CoreLoopUiArt.Text(key + "Title", transform, tx, y + 10f, tw, 28f,
                isCurrent ? $"→ {title}" : (isCleared ? $"√ {title}" : title),
                18f, isCurrent ? CoreLoopUiArt.Ivory : CoreLoopUiArt.Ink, true);
            CoreLoopUiArt.Text(key + "Sub", transform, tx, y + 42f, tw, 28f,
                subtitle, 16f, isCurrent ? SeasonV1UiArt.BadgeIvoryText : CoreLoopUiArt.DeepJade, true);
        }

        private void DrawBranchPairNode(string key, float x, float topY, uint nodeIndex,
            uint upperKind, string upperLabel, bool upperActive, bool upperCleared,
            uint lowerKind, string lowerLabel, bool lowerActive, bool lowerCleared,
            bool canPickNow, System.Action onPickUpper, System.Action onPickLower)
        {
            const float w = 166f;
            const float h = 72f;
            DrawBranchLane(key + "Up", x, topY, w, h, upperKind, upperLabel, upperActive, upperCleared, canPickNow, onPickUpper);
            DrawBranchLane(key + "Down", x, topY + 86f, w, h, lowerKind, lowerLabel, lowerActive, lowerCleared, canPickNow, onPickLower);
        }

        private void DrawBranchLane(string key, float x, float y, float w, float h, uint nodeKind, string label,
            bool isActive, bool isCleared, bool clickable, System.Action onClick)
        {
            if (clickable)
            {
                CoreLoopUiArt.Button(key + "PickBtn", transform, x, y, w, h,
                    UiText.Format(UiTextIds.UI_CORELOOP_0329,label), onClick, true, nodeKind == WuxingExpansionModels.RealmNodeElite, 18f);
                return;
            }

            Color bg = isActive
                ? new Color(0.13f, 0.44f, 0.33f, 0.96f)
                : isCleared
                    ? new Color(0.84f, 0.93f, 0.86f, 0.95f)
                    : new Color(0.95f, 0.93f, 0.87f, 0.86f);
            CoreLoopUiArt.Image(key + "Bg", transform, x, y, w, h, null, bg);

            var icon = WuxingExpansionsUiArt.LoadRealmNodeIcon(nodeKind);
            if (icon != null)
                SeasonV1UiArt.CreateFixedIcon(transform, key + "Icon", x + 6f, y + 12f, 44f, 44f, icon, Color.clear);

            float tx = icon != null ? x + 54f : x + 10f;
            float tw = icon != null ? w - 60f : w - 20f;
            string prefix = isActive ? "→ " : (isCleared ? "√ " : "");
            CoreLoopUiArt.Text(key + "Lbl", transform, tx, y + 18f, tw, 34f,
                prefix + label, 17f, isActive ? CoreLoopUiArt.Ivory : CoreLoopUiArt.Ink, true);
        }

        private void DrawBuildAndActionCard(SeasonClient season, global::WuxingTowerStateSnapshot tower, uint curNode, uint maxNodes, bool busy)
        {
            const float cx = 295f;
            const float cy = 550f;
            const float cw = 1390f;
            const float ch = 386f;

            CoreLoopUiArt.Card(transform, "RunDetailCard", cx, cy, cw, ch);

            // 顶部：五行奇策共鸣横幅（x=318..1662, y=562..612）
            uint resElem = tower.ActiveResonanceElement != 0u
                ? tower.ActiveResonanceElement
                : WuxingExpansionModels.ComputeActiveResonanceElement(tower.ActiveSigilIds);
            var bannerSprite = WuxingExpansionsUiArt.LoadRealmResonanceBanner();
            if (bannerSprite != null)
            {
                var bannerImg = QdaoUguiFactory.CreateImage("ResonanceBannerBg", transform, cx + 20f, cy + 12f, cw - 40f, 48f, bannerSprite, false);
                bannerImg.type = bannerSprite.border.sqrMagnitude > 0f ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                bannerImg.preserveAspect = false;
            }
            else
            {
                Color bannerColor = resElem != 0u
                    ? new Color(0.95f, 0.87f, 0.65f, 0.96f)
                    : new Color(0.90f, 0.94f, 0.90f, 0.92f);
                CoreLoopUiArt.Image("ResonanceBannerBg", transform, cx + 20f, cy + 12f, cw - 40f, 48f, null, bannerColor);
            }

            string resText = resElem != 0u
                ? UiText.Format(UiTextIds.UI_CORELOOP_0330,WuxingExpansionModels.ElementName(resElem),WuxingExpansionModels.ResonanceName(resElem),WuxingExpansionModels.ResonanceDescription(resElem))
                : WuxingExpansionModels.FormatResonanceProgressHint(tower.ActiveSigilIds);
            CoreLoopUiArt.Text("ResonanceBannerTxt", transform, cx + 38f, cy + 18f, cw - 76f, 36f,
                resText, 19f, resElem != 0u ? CoreLoopUiArt.Warning : CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.Center);

            if (!tower.RunActive)
            {
                // 未开局：双模式与公平 3×3 模板选择
                CoreLoopUiArt.Text("ModeSelectLabel", transform, cx + 26f, cy + 76f, 220f, 40f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0331), 21f, CoreLoopUiArt.Ink, true);
                CoreLoopUiArt.Button("ModeSelfBtn", transform, cx + 246f, cy + 72f, 340f, 48f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0332), () => { _selectedFairPreset = false; Refresh(); }, !busy, !_selectedFairPreset, 20f);
                CoreLoopUiArt.Button("ModePresetBtn", transform, cx + 604f, cy + 72f, 390f, 48f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0333), () => { _selectedFairPreset = true; Refresh(); }, !busy, _selectedFairPreset, 20f);

                if (_selectedFairPreset)
                {
                    CoreLoopUiArt.Text("FairCharLbl", transform, cx + 26f, cy + 136f, 220f, 38f,
                        UiText.Get(UiTextIds.UI_CORELOOP_0334), 20f, CoreLoopUiArt.Ink, true);
                    uint[] chars = { 101u, 102u, 103u };
                    for (int i = 0; i < chars.Length; ++i)
                    {
                        uint cid = chars[i];
                        CoreLoopUiArt.Button("FairChar" + cid, transform, cx + 246f + i * 246f, cy + 132f, 228f, 46f,
                            WuxingExpansionModels.FairCharacterPresetName(cid),
                            () => { _selectedCharPresetId = cid; Refresh(); }, !busy, _selectedCharPresetId == cid, 19f);
                    }

                    CoreLoopUiArt.Text("FairPetLbl", transform, cx + 26f, cy + 196f, 220f, 38f,
                        UiText.Get(UiTextIds.UI_CORELOOP_0335), 20f, CoreLoopUiArt.Ink, true);
                    uint[] pets = { 201u, 202u, 203u };
                    for (int i = 0; i < pets.Length; ++i)
                    {
                        uint pid = pets[i];
                        CoreLoopUiArt.Button("FairPet" + pid, transform, cx + 246f + i * 246f, cy + 192f, 228f, 46f,
                            WuxingExpansionModels.FairPetPresetName(pid),
                            () => { _selectedPetPresetId = pid; Refresh(); }, !busy, _selectedPetPresetId == pid, 19f);
                    }
                }
                else
                {
                    CoreLoopUiArt.Text("SelfModeHint", transform, cx + 26f, cy + 134f, cw - 52f, 36f,
                        UiText.Format(UiTextIds.UI_CORELOOP_0336,WuxingExpansionModels.FormationName(season.EquippedFormationId)),
                        19f, CoreLoopUiArt.Muted, false);
                    PreBattleLoadoutQuickBar.RenderForFeatures(
                        transform, "TowerPreStartLoadoutBar", cx + 26f, cy + 178f, cw - 52f, 58f,
                        _game?.Features, _game?.Battle?.Phase ?? BattlePhase.None, _root.ShowToast);
                }

                string startLabel = _selectedFairPreset
                    ? UiText.Format(UiTextIds.UI_CORELOOP_0337,WuxingExpansionModels.FairCharacterPresetName(_selectedCharPresetId),WuxingExpansionModels.FairPetPresetName(_selectedPetPresetId))
                    : UiText.Get(UiTextIds.UI_CORELOOP_0338);
                CoreLoopUiArt.Button("StartTowerRun", transform, cx + 365f, cy + 298f, 660f, 66f,
                    startLabel, () => season.StartWuxingTowerRun(_selectedFairPreset, _selectedCharPresetId, _selectedPetPresetId),
                    !busy, true, 23f);
                return;
            }

            // 进行中：已铭刻五行奇策 3×2 网格（y=624..830）
            string runSub = tower.UseFreePreset
                ? UiText.Format(UiTextIds.UI_CORELOOP_0339,tower.ActiveSigilIds.Count,WuxingExpansionModels.FairCharacterPresetName(tower.CharacterPresetId),WuxingExpansionModels.FairPetPresetName(tower.PetPresetId))
                : UiText.Format(UiTextIds.UI_CORELOOP_0340,tower.ActiveSigilIds.Count,WuxingExpansionModels.FormationName(season.EquippedFormationId));
            CoreLoopUiArt.Text("ActiveBoonsHeader", transform, cx + 24f, cy + 68f, cw - 48f, 28f,
                runSub, 19f, CoreLoopUiArt.Muted, true);

            if (tower.ActiveSigilIds.Count == 0)
            {
                CoreLoopUiArt.Text("NoBoonsYet", transform, cx + 24f, cy + 126f, cw - 48f, 64f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0341),
                    21f, CoreLoopUiArt.Muted, false, true, TextAlignmentOptions.Center);
            }
            else
            {
                for (int i = 0; i < tower.ActiveSigilIds.Count && i < 6; ++i)
                {
                    uint boonId = tower.ActiveSigilIds[i];
                    WuxingExpansionModels.TryFindSigil(boonId, out var def);
                    int col = i % 3;
                    int row = i / 3;
                    float sx = cx + 22f + col * 452f;
                    float sy = cy + 102f + row * 94f;
                    CoreLoopUiArt.Card(transform, "BoonChip" + i, sx, sy, 440f, 86f, selected: def.Rarity >= 3u);
                    var elemSprite = WuxingExpansionsUiArt.LoadElementIcon(def.Element);
                    if (elemSprite != null)
                        SeasonV1UiArt.CreateFixedIcon(transform, "BoonElem" + i, sx + 10f, sy + 18f, 44f, 44f, elemSprite, Color.clear);
                    float tx = elemSprite != null ? sx + 60f : sx + 14f;
                    float tw = elemSprite != null ? 368f : 412f;
                    CoreLoopUiArt.Text("BoonName" + i, transform, tx, sy + 8f, tw, 26f,
                        UiText.Format(UiTextIds.UI_CORELOOP_0342,def.Name,WuxingExpansionModels.ElementName(def.Element),WuxingExpansionModels.RarityLabel(def.Rarity)),
                        17f, def.Rarity >= 3u ? CoreLoopUiArt.Warning : CoreLoopUiArt.DeepJade, true);
                    CoreLoopUiArt.Text("BoonDesc" + i, transform, tx, sy + 36f, tw, 44f,
                        def.Description, 14f, CoreLoopUiArt.Ink, false, true);
                }
            }

            // 底部行动条（y=854..922）
            float btnY = cy + 304f;
            if (tower.PendingOfferSigilIds.Count > 0)
            {
                CoreLoopUiArt.Text("PendingPickHint", transform, cx + 24f, btnY + 12f, cw - 48f, 42f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0343),
                    21f, CoreLoopUiArt.Warning, true, false, TextAlignmentOptions.Center);
            }
            else if (tower.PendingEventKind != WuxingExpansionModels.RealmEventNone)
            {
                CoreLoopUiArt.Text("PendingEventHint", transform, cx + 24f, btnY + 12f, cw - 48f, 42f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0344),
                    21f, CoreLoopUiArt.Warning, true, false, TextAlignmentOptions.Center);
            }
            else if (tower.CurrentNodeKind == WuxingExpansionModels.RealmNodeNeedBranch)
            {
                string rightLabel = curNode == 2u ? UiText.Get(UiTextIds.UI_CORELOOP_0345) : UiText.Get(UiTextIds.UI_CORELOOP_0346);
                CoreLoopUiArt.Button("BranchLeftElite", transform, cx + 26f, btnY, 440f, 64f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0347),
                    () => season.ChooseWuxingRealmBranch(WuxingExpansionModels.RealmBranchElite), !busy, true, 20f);
                CoreLoopUiArt.Button("BranchRightSpecial", transform, cx + 486f, btnY, 500f, 64f,
                    rightLabel,
                    () => season.ChooseWuxingRealmBranch(WuxingExpansionModels.RealmBranchSpecial), !busy, false, 20f);
                CoreLoopUiArt.Button("AbandonTowerRun", transform, cx + 1008f, btnY, 356f, 64f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0348), () => season.AbandonWuxingTowerRun(), !busy, false, 20f);
            }
            else
            {
                uint dungeonId = tower.CurrentFloorDungeonId > 0u ? tower.CurrentFloorDungeonId : 101u;
                string nodeLabel = WuxingExpansionModels.RealmNodeKindLabel(tower.CurrentNodeKind);
                CoreLoopUiArt.Button("EnterTowerFloor", transform, cx + 26f, btnY, 540f, 64f,
                    UiText.Format(UiTextIds.UI_CORELOOP_0349,curNode,nodeLabel), () =>
                    {
                        _root.CloseCurrent();
                        _game.Battle?.JoinQueue(Match.MatchMode.PveSolo, dungeonId, 0u, 0u, 0u, 0u, isWuxingTower: true);
                    }, !busy, true, 22f);
                CoreLoopUiArt.Button("AbandonTowerRun", transform, cx + 1008f, btnY, 356f, 64f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0348), () => season.AbandonWuxingTowerRun(), !busy, false, 20f);
            }
        }

        private void DrawLeaderboardCard(global::WuxingTowerStateSnapshot tower, uint maxNodes)
        {
            const float lx = 1702f;
            const float ly = 316f;
            const float lw = 563f;
            const float lh = 620f;

            CoreLoopUiArt.Card(transform, "TowerLeaderboardCard", lx, ly, lw, lh);
            CoreLoopUiArt.Text("LeaderboardTitle", transform, lx + 20f, ly + 12f, lw - 40f, 34f,
                UiText.Get(UiTextIds.UI_CORELOOP_0350), 22f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.Center);

            // 双榜切换标签
            CoreLoopUiArt.Button("LbTabSelf", transform, lx + 24f, ly + 52f, 250f, 40f,
                UiText.Get(UiTextIds.UI_CORELOOP_0351), () => { _showPresetLeaderboard = false; Refresh(); }, true, !_showPresetLeaderboard, 18f);
            CoreLoopUiArt.Button("LbTabPreset", transform, lx + 288f, ly + 52f, 250f, 40f,
                UiText.Get(UiTextIds.UI_CORELOOP_0352), () => { _showPresetLeaderboard = true; Refresh(); }, true, _showPresetLeaderboard, 18f);

            IReadOnlyList<global::WuxingTowerLeaderboardEntry> list = _showPresetLeaderboard
                ? (IReadOnlyList<global::WuxingTowerLeaderboardEntry>)tower.WeeklyLeaderboardPreset
                : tower.WeeklyLeaderboard;

            if (list == null || list.Count == 0)
            {
                CoreLoopUiArt.Text("LeaderboardEmpty", transform, lx + 24f, ly + 150f, lw - 48f, 90f,
                    _showPresetLeaderboard
                        ? UiText.Get(UiTextIds.UI_CORELOOP_0353)
                        : UiText.Get(UiTextIds.UI_CORELOOP_0354),
                    19f, CoreLoopUiArt.Muted, false, true, TextAlignmentOptions.Center);
                return;
            }

            int count = Mathf.Min(list.Count, 10);
            for (int i = 0; i < count; ++i)
            {
                var row = list[i];
                float ry = ly + 104f + i * 50f;
                CoreLoopUiArt.Image("LbRow" + i, transform, lx + 18f, ry, lw - 36f, 44f, null,
                    i < 3 ? new Color(0.97f, 0.92f, 0.78f, 0.94f) : new Color(0.95f, 0.93f, 0.87f, 0.90f));
                string pname = string.IsNullOrWhiteSpace(row.PlayerName) ? UiText.Format(UiTextIds.UI_BATTLE_0228,row.PlayerId) : row.PlayerName;
                string score = row.BestFloor >= maxNodes && row.BestRounds > 0u
                    ? UiText.Format(UiTextIds.UI_CORELOOP_0355,row.BestRounds)
                    : UiText.Format(UiTextIds.UI_CORELOOP_0356,row.BestFloor,maxNodes);
                string resSuffix = row.ResonanceElement != 0u
                    ? $" · ★{WuxingExpansionModels.ElementName(row.ResonanceElement)}"
                    : string.Empty;
                CoreLoopUiArt.Text("LbName" + i, transform, lx + 30f, ry + 7f, 232f, 30f,
                    $"#{row.Rank} {pname}", 18f, CoreLoopUiArt.Ink, i < 3);
                CoreLoopUiArt.Text("LbScore" + i, transform, lx + 264f, ry + 7f, 268f, 30f,
                    $"{score}{resSuffix}", 16f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.MidlineRight);
            }
        }

        private void DrawEventResolveOverlay(SeasonClient season, global::WuxingTowerStateSnapshot tower, bool busy)
        {
            var dim = QdaoUguiFactory.CreateImage("RealmEventDim", transform, 0f, 0f, 2560f, 1080f, null);
            dim.color = new Color(0.04f, 0.11f, 0.09f, 0.76f);
            dim.raycastTarget = true;

            bool isEncounter = tower.PendingEventKind == WuxingExpansionModels.RealmEventEncounter;
            CoreLoopUiArt.Card(transform, "RealmEventModal", 560f, 210f, 1440f, 640f);
            CoreLoopUiArt.Text("RealmEventTitle", transform, 600f, 238f, 1360f, 48f,
                isEncounter ? UiText.Get(UiTextIds.UI_CORELOOP_0357) : UiText.Get(UiTextIds.UI_CORELOOP_0358),
                30f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.Center);
            CoreLoopUiArt.Button("RealmEventClose", transform, 1824f, 234f, 144f, 48f,
                UiText.Get(UiTextIds.COMMON_CLOSE), _root.CloseCurrent, true, false, 20f);

            if (isEncounter)
            {
                // 奇遇选项 1：道缘寻策
                CoreLoopUiArt.Card(transform, "EncOpt1Card", 630f, 326f, 610f, 440f);
                CoreLoopUiArt.Text("EncOpt1Title", transform, 660f, 360f, 550f, 42f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0359), 26f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.Center);
                CoreLoopUiArt.Text("EncOpt1Desc", transform, 660f, 430f, 550f, 160f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0360),
                    21f, CoreLoopUiArt.Ink, false, true, TextAlignmentOptions.Center);
                CoreLoopUiArt.Button("EncOpt1Btn", transform, 735f, 672f, 400f, 64f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0361), () => season.ResolveWuxingRealmEvent(1u), !busy, true, 23f);

                // 奇遇选项 2：五行悟道
                CoreLoopUiArt.Card(transform, "EncOpt2Card", 1320f, 326f, 610f, 440f);
                CoreLoopUiArt.Text("EncOpt2Title", transform, 1350f, 360f, 550f, 42f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0362), 26f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.Center);
                CoreLoopUiArt.Text("EncOpt2Desc", transform, 1350f, 430f, 550f, 160f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0363),
                    21f, CoreLoopUiArt.Ink, false, true, TextAlignmentOptions.Center);
                CoreLoopUiArt.Button("EncOpt2Btn", transform, 1425f, 672f, 400f, 64f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0364), () => season.ResolveWuxingRealmEvent(2u), !busy, false, 23f);
                return;
            }

            // 第 4 关休整：收集当前可升品的已持有凡/灵奇策
            var upgradables = new List<uint>(6);
            for (int i = 0; i < tower.ActiveSigilIds.Count; ++i)
            {
                uint id = tower.ActiveSigilIds[i];
                if (WuxingExpansionModels.CanUpgradeBoon(id, tower.ActiveSigilIds))
                    upgradables.Add(id);
            }
            if (upgradables.Count > 0 && !upgradables.Contains(_selectedUpgradeBoonId))
                _selectedUpgradeBoonId = upgradables[0];

            // 休整选项 1：奇策淬炼升品
            CoreLoopUiArt.Card(transform, "RestOpt1Card", 630f, 326f, 610f, 460f);
            CoreLoopUiArt.Text("RestOpt1Title", transform, 660f, 352f, 550f, 40f,
                UiText.Get(UiTextIds.UI_CORELOOP_0365), 25f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.Center);
            CoreLoopUiArt.Text("RestOpt1Desc", transform, 660f, 402f, 550f, 84f,
                UiText.Get(UiTextIds.UI_CORELOOP_0366),
                19f, CoreLoopUiArt.Ink, false, true, TextAlignmentOptions.Center);

            if (upgradables.Count == 0)
            {
                CoreLoopUiArt.Text("RestNoUpgrade", transform, 660f, 520f, 550f, 60f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0367),
                    19f, CoreLoopUiArt.Muted, false, true, TextAlignmentOptions.Center);
            }
            else
            {
                for (int i = 0; i < upgradables.Count && i < 4; ++i)
                {
                    uint bid = upgradables[i];
                    WuxingExpansionModels.TryFindSigil(bid, out var def);
                    float py = 498f + i * 44f;
                    CoreLoopUiArt.Button("RestUpgPick" + bid, transform, 690f, py, 490f, 38f,
                        UiText.Format(UiTextIds.UI_CORELOOP_0368,def.Name,WuxingExpansionModels.ElementName(def.Element),WuxingExpansionModels.RarityLabel(def.Rarity)),
                        () => { _selectedUpgradeBoonId = bid; Refresh(); }, !busy, _selectedUpgradeBoonId == bid, 18f);
                }
            }
            CoreLoopUiArt.Button("RestOpt1Btn", transform, 735f, 700f, 400f, 62f,
                UiText.Get(UiTextIds.UI_CORELOOP_0369), () => season.ResolveWuxingRealmEvent(1u, _selectedUpgradeBoonId),
                !busy && upgradables.Count > 0, true, 22f);

            // 休整选项 2：同源寻策
            CoreLoopUiArt.Card(transform, "RestOpt2Card", 1320f, 326f, 610f, 460f);
            CoreLoopUiArt.Text("RestOpt2Title", transform, 1350f, 352f, 550f, 40f,
                UiText.Get(UiTextIds.UI_CORELOOP_0370), 25f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.Center);
            CoreLoopUiArt.Text("RestOpt2Desc", transform, 1350f, 412f, 550f, 160f,
                UiText.Get(UiTextIds.UI_CORELOOP_0371)
                + WuxingExpansionModels.FormatResonanceProgressHint(tower.ActiveSigilIds),
                19f, CoreLoopUiArt.Ink, false, true, TextAlignmentOptions.Center);
            CoreLoopUiArt.Button("RestOpt2Btn", transform, 1425f, 700f, 400f, 62f,
                UiText.Get(UiTextIds.UI_CORELOOP_0372), () => season.ResolveWuxingRealmEvent(2u), !busy, false, 22f);
        }

        private void DrawBoonDraftOverlay(SeasonClient season, global::WuxingTowerStateSnapshot tower, bool busy)
        {
            var dim = QdaoUguiFactory.CreateImage("SigilPickDim", transform, 0f, 0f, 2560f, 1080f, null);
            dim.color = new Color(0.04f, 0.11f, 0.09f, 0.78f);
            dim.raycastTarget = true;

            CoreLoopUiArt.Card(transform, "SigilPickModal", 500f, 124f, 1560f, 832f);
            CoreLoopUiArt.Text("SigilPickTitle", transform, 540f, 148f, 1480f, 46f,
                UiText.Format(UiTextIds.UI_CORELOOP_0373,tower.CurrentFloor),
                30f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.Center);
            CoreLoopUiArt.Button("SigilPickClose", transform, 1884f, 146f, 144f, 48f,
                UiText.Get(UiTextIds.COMMON_CLOSE), _root.CloseCurrent, true, false, 20f);
            CoreLoopUiArt.Text("SigilPickResHint", transform, 540f, 196f, 1480f, 32f,
                WuxingExpansionModels.FormatResonanceProgressHint(tower.ActiveSigilIds),
                20f, CoreLoopUiArt.Warning, true, false, TextAlignmentOptions.Center);

            const float cardW = 350f;
            const float cardH = 500f;
            const float cy = 246f;
            int count = Mathf.Min(tower.PendingOfferSigilIds.Count, 3);
            float totalW = count * cardW + Mathf.Max(0, count - 1) * 90f;
            float startX = (2560f - totalW) * 0.5f;
            var cardBg = WuxingExpansionsUiArt.LoadRealmBoonCardBg();

            for (int i = 0; i < count; ++i)
            {
                uint boonId = tower.PendingOfferSigilIds[i];
                WuxingExpansionModels.TryFindSigil(boonId, out var def);
                float cx = startX + i * (cardW + 90f);

                if (cardBg != null)
                {
                    var bgImg = QdaoUguiFactory.CreateImage("OfferCardBg" + i, transform, cx, cy, cardW, cardH, cardBg, false);
                    bgImg.type = cardBg.border.sqrMagnitude > 0f ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                    bgImg.preserveAspect = false;
                }
                else
                {
                    CoreLoopUiArt.Card(transform, "OfferCardBg" + i, cx, cy, cardW, cardH);
                }

                var frame = WuxingExpansionsUiArt.LoadSigilCardFrame(def.Rarity);
                if (frame != null)
                {
                    var frameImg = QdaoUguiFactory.CreateImage("OfferCard" + i, transform, cx, cy, cardW, cardH, frame, false);
                    frameImg.type = frame.border.sqrMagnitude > 0f ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                    frameImg.preserveAspect = false;
                }

                CoreLoopUiArt.Badge(transform, "OfferRarity" + i, cx + 86f, cy + 110f, 178f,
                    UiText.Format(UiTextIds.UI_CORELOOP_0374,WuxingExpansionModels.ElementName(def.Element),WuxingExpansionModels.RarityLabel(def.Rarity)),
                    def.Rarity >= 3u ? CoreLoopUiArt.Warning : CoreLoopUiArt.DeepJade);

                var elemIcon = WuxingExpansionsUiArt.LoadElementIcon(def.Element);
                if (elemIcon != null)
                    SeasonV1UiArt.CreateFixedIcon(transform, "OfferElem" + i, cx + 117f, cy + 158f, 116f, 116f, elemIcon, Color.clear);

                CoreLoopUiArt.Text("OfferName" + i, transform, cx + 44f, cy + 282f, 262f, 36f,
                    def.Name, 25f, CoreLoopUiArt.Ink, true, false, TextAlignmentOptions.Center);
                CoreLoopUiArt.Text("OfferDesc" + i, transform, cx + 46f, cy + 324f, 258f, 108f,
                    def.Description, 17f, CoreLoopUiArt.Muted, false, true, TextAlignmentOptions.Center);

                uint capturedId = boonId;
                CoreLoopUiArt.Button("PickSigilBtn" + i, transform, cx + 35f, cy + cardH + 18f, 280f, 58f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0375), () => season.PickWuxingTowerSigil(capturedId), !busy, true, 23f);
            }

            var adRoot = RewardedAdUiRoot.Instance;
            if (!busy && tower.RunId != 0ul && adRoot != null
                && adRoot.CanShowSlot(MmorpgClient.Game.RewardedAd.RewardedAdModel.SlotIdTowerBoonReroll, out _))
            {
                uint runIdLow = (uint)tower.RunId;
                var rerollBtn = CoreLoopUiArt.Button("AdRerollBoonBtn", transform, 1050f, 824f, 460f, 54f,
                    MmorpgClient.Game.RewardedAd.RewardedAdModel.TowerRerollEntryText,
                    () => adRoot.OpenConfirmForSlot(
                        MmorpgClient.Game.RewardedAd.RewardedAdModel.SlotIdTowerBoonReroll,
                        runIdLow, string.Empty,
                        ok => { if (ok) season.RequestWuxingTowerState(force: true); }),
                    true, false, 20f);
                RewardedAdUiRoot.AttachVideoBadge(rerollBtn.transform, 26f);
            }

            CoreLoopUiArt.Text("SigilPickFooter", transform, 540f, 890f, 1480f, 34f,
                UiText.Get(UiTextIds.UI_CORELOOP_0376),
                18f, CoreLoopUiArt.Muted, false, false, TextAlignmentOptions.Center);
        }

        /// <summary>
        /// 1:1 同源母图还原（01-wuxing-tower-sigil-pick.png 1920×1080 原像素装配，静态区 0 差，
        /// 完整保留左侧关卡通关阶梯、已持有符印槽、中央三选一符印/分岔/奇遇休整/开局双模式、右侧双分榜与底部朱砂/翡翠按钮）。
        /// </summary>
        private bool TryRenderMaster1to1(SeasonClient season, global::WuxingTowerStateSnapshot tower)
        {
            var frame = QdaoMaster1to1.MountMasterFrame(
                transform, "WuxingTowerMasterRoot", MasterRoot, "wuxing_tower_shell_empty", MasterW, MasterH, out _);
            if (frame == null) return false;

            // 1. 顶部玉匾标题 + 右上朱砂关闭热区
            QdaoMaster1to1.CreateStyledText(frame, "TitleMain", UiText.Get(UiTextIds.UI_CORELOOP_0305),
                760f, 96f, 400f, 84f, 44f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 24f);
            var closeBtn = QdaoUguiFactory.CreateHitButton("CloseWuxingTower", frame, 1736f, 112f, 102f, 102f);
            closeBtn.onClick.AddListener(_root.CloseCurrent);

            if (tower == null)
            {
                QdaoMaster1to1.CreateStyledText(frame, "TowerLoading",
                    season?.TowerStatePending == true ? UiText.Get(UiTextIds.UI_CORELOOP_0306) : UiText.Get(UiTextIds.UI_CORELOOP_0307),
                    524f, 620f, 736f, 120f, 26f, CoreLoopUiArt.Muted, QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.Center, wrap: true, autoSize: true, minFontSize: 16f);
                QdaoMaster1to1.CreateMasterButton(frame, "TowerRetry", UiText.Get(UiTextIds.UI_CORELOOP_0308),
                    1358f, 756f, 404f, 96f, MasterRoot, "btn_primary_red",
                    () => season?.RequestWuxingTowerState(true), primary: true, fontSize: 32f, enabled: season?.TowerStatePending != true);
                return true;
            }

            bool busy = season.ActionPending;
            uint maxNodes = tower.MaxFloors > 0u ? tower.MaxFloors : WuxingExpansionModels.RealmV2MaxNodes;
            uint curNode = tower.CurrentFloor >= 1u ? tower.CurrentFloor : 1u;
            int clearedNodes = WuxingExpansionModels.CountClearedNodes(tower.WeeklyClearedMask, maxNodes);
            string leylineName = WuxingExpansionModels.ElementName(tower.CurrentFloorLeylineElement);

            // 2. 顶栏实时摘要（模式 / 进度 / 当前层与灵脉）
            string modeTag = tower.RunActive
                ? (tower.UseFreePreset ? UiText.Get(UiTextIds.UI_CORELOOP_0309) : UiText.Get(UiTextIds.UI_CORELOOP_0310))
                : UiText.Get(UiTextIds.UI_CORELOOP_0311);
            string bestSelf = tower.BestRoundsSelf > 0u ? UiText.Format(UiTextIds.UI_CORELOOP_0312, tower.BestRoundsSelf) : UiText.Get(UiTextIds.UI_CORELOOP_0313);
            string bestPreset = tower.BestRoundsPreset > 0u ? UiText.Format(UiTextIds.UI_CORELOOP_0312, tower.BestRoundsPreset) : UiText.Get(UiTextIds.UI_CORELOOP_0313);
            QdaoMaster1to1.CreateStyledText(frame, "TowerSummaryBar",
                UiText.Format(UiTextIds.UI_CORELOOP_0314, clearedNodes, maxNodes, modeTag, leylineName, bestSelf, bestPreset),
                448f, 198f, 784f, 48f, 20f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 13f);

            // 3. 左侧关卡通关阶梯（自适应 6 关 V2 路线或 10 层，使用同源 floor_row_active / floor_row_normal）
            DrawMasterFloorLadder(frame, tower, curNode, maxNodes);

            // 4. 中上：五行共鸣状态 + 5 槽已持有符印展示
            uint resElem = tower.ActiveResonanceElement != 0u
                ? tower.ActiveResonanceElement
                : WuxingExpansionModels.ComputeActiveResonanceElement(tower.ActiveSigilIds);
            string resHeader = resElem != 0u
                ? UiText.Format(UiTextIds.UI_CORELOOP_0330, WuxingExpansionModels.ElementName(resElem),
                    WuxingExpansionModels.ResonanceName(resElem), WuxingExpansionModels.ResonanceDescription(resElem))
                : WuxingExpansionModels.FormatResonanceProgressHint(tower.ActiveSigilIds);
            QdaoMaster1to1.CreateStyledText(frame, "HeldHeader", resHeader,
                512f, 268f, 756f, 38f, 19f, resElem != 0u ? CoreLoopUiArt.Warning : QdaoUguiTheme.GuildRichInk,
                QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

            float[] slotXs = { 572f, 707f, 842f, 977f, 1112f };
            int heldCount = tower.ActiveSigilIds.Count;
            for (int i = 0; i < heldCount && i < slotXs.Length; ++i)
            {
                uint boonId = tower.ActiveSigilIds[i];
                WuxingExpansionModels.TryFindSigil(boonId, out var def);
                float sx = slotXs[i];
                var slotBg = QdaoUguiFactory.CreateImage("HeldSlotFill_" + i, frame, sx + 4f, 318f, 114f, 114f, null, false);
                slotBg.color = def.Rarity >= 3u ? new Color(0.98f, 0.93f, 0.78f, 0.96f) : new Color(0.94f, 0.95f, 0.90f, 0.96f);
                var elemSprite = WuxingExpansionsUiArt.LoadElementIcon(def.Element);
                if (elemSprite != null)
                    SeasonV1UiArt.CreateFixedIcon(frame, "HeldSlotIcon_" + i, sx + 28f, 324f, 66f, 66f, elemSprite, Color.clear);
                QdaoMaster1to1.CreateStyledText(frame, "HeldSlotName_" + i, def.Name,
                    sx + 4f, 392f, 114f, 36f, 15f, def.Rarity >= 3u ? CoreLoopUiArt.Warning : CoreLoopUiArt.DeepJade,
                    QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, autoSize: true, minFontSize: 11f);
            }

            // 5. 中下雕花拱框主区（按状态呈现：三选一符印 / 奇遇休整二选一 / 分岔路线 / 开局双模式 / 战斗详情）
            DrawMasterCenterArch(frame, season, tower, curNode, maxNodes, busy);

            // 6. 右侧本周幻境竞速榜（保留本人流派 / 公平试炼双榜切换）
            DrawMasterLeaderboard(frame, tower, maxNodes);

            // 7. 右下朱砂主按钮 + 翡翠副按钮
            DrawMasterBottomActions(frame, season, tower, curNode, busy);

            return true;
        }

        private static void DrawMasterFloorLadder(RectTransform frame, global::WuxingTowerStateSnapshot tower, uint curNode, uint maxNodes)
        {
            var activeSprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, "floor_row_active");
            var normalSprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, "floor_row_normal");
            int rows = (int)Mathf.Clamp(maxNodes, 1u, 10u);
            float areaTop = 276f;
            float areaH = 640f;
            float step = areaH / rows;
            float rowH = Mathf.Min(58f, step - 6f);

            string[] v2Names =
            {
                UiText.Get(UiTextIds.UI_CORELOOP_0318),
                UiText.Get(UiTextIds.UI_CORELOOP_0320) + "/" + UiText.Get(UiTextIds.UI_CORELOOP_0321),
                UiText.Get(UiTextIds.UI_CORELOOP_0322),
                UiText.Get(UiTextIds.UI_CORELOOP_0324) + "/" + UiText.Get(UiTextIds.UI_CORELOOP_0325),
                UiText.Get(UiTextIds.UI_CORELOOP_0326),
                UiText.Get(UiTextIds.UI_CORELOOP_0328),
            };

            for (int i = 0; i < rows; ++i)
            {
                uint floorIdx = (uint)(i + 1);
                bool isCurrent = tower.RunActive && curNode == floorIdx;
                bool isCleared = (tower.RunActive && curNode > floorIdx)
                    || WuxingExpansionModels.IsNodeCleared(tower.WeeklyClearedMask, floorIdx, maxNodes);
                float ry = areaTop + i * step + (step - rowH) * 0.5f;
                float rx = isCurrent ? 134f : 142f;
                float rw = isCurrent ? 334f : 318f;

                var rowImg = QdaoUguiFactory.CreateImage("FloorRow_" + floorIdx, frame, rx, ry, rw, rowH,
                    isCurrent ? activeSprite : normalSprite, false);
                rowImg.type = Image.Type.Simple;
                rowImg.color = Color.white;

                string baseTitle = i < v2Names.Length ? v2Names[i] : $"#{floorIdx}";
                string prefix = isCurrent ? "→ " : (isCleared ? "√ " : string.Empty);
                QdaoMaster1to1.CreateStyledText(frame, "FloorLbl_" + floorIdx, prefix + baseTitle,
                    rx + 28f, ry + 4f, rw - 56f, rowH - 8f, 22f,
                    isCurrent ? QdaoUguiTheme.GuildTabCream : (isCleared ? CoreLoopUiArt.DeepJade : QdaoUguiTheme.GuildRichInk),
                    isCurrent ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 13f);
            }
        }

        private void DrawMasterCenterArch(RectTransform frame, SeasonClient season, global::WuxingTowerStateSnapshot tower,
            uint curNode, uint maxNodes, bool busy)
        {
            if (tower.RunActive && tower.PendingOfferSigilIds.Count > 0)
            {
                QdaoMaster1to1.CreateStyledText(frame, "CenterArchTitle", UiText.Format(UiTextIds.UI_CORELOOP_0373, tower.CurrentFloor),
                    724f, 464f, 344f, 50f, 28f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 16f);
                QdaoMaster1to1.CreateStyledText(frame, "CenterArchSub", UiText.Get(UiTextIds.UI_CORELOOP_0376),
                    560f, 520f, 668f, 30f, 17f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

                Rect[] cardRects =
                {
                    new Rect(520f, 586f, 244f, 344f),
                    new Rect(772f, 586f, 240f, 344f),
                    new Rect(1016f, 548f, 248f, 382f),
                };
                int count = Mathf.Min(tower.PendingOfferSigilIds.Count, 3);
                for (int i = 0; i < count; ++i)
                {
                    uint boonId = tower.PendingOfferSigilIds[i];
                    WuxingExpansionModels.TryFindSigil(boonId, out var def);
                    var r = cardRects[i];
                    bool isImmortal = def.Rarity >= 3u;
                    string cardKey = isImmortal ? "sigil_card_immortal" : (def.Rarity == 2u ? "sigil_card_rare" : "sigil_card_common");
                    float yOff = isImmortal && i < 2 ? -18f : 0f;
                    float hCard = isImmortal ? 382f : 344f;
                    float cy = i == 2 ? (isImmortal ? 548f : 586f) : (586f + yOff);
                    var cardSprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, cardKey);
                    uint capturedId = boonId;
                    var btn = QdaoUguiFactory.CreateArtButton("PickSigilBtn" + i, frame, r.x, cy, r.width, hCard, cardSprite, out var cardImg);
                    cardImg.type = Image.Type.Simple;
                    cardImg.color = Color.white;
                    btn.interactable = !busy;
                    btn.onClick.AddListener(() => season.PickWuxingTowerSigil(capturedId));

                    float topPad = isImmortal ? 56f : 18f;
                    QdaoMaster1to1.CreateStyledText(btn.transform, "OfferRarity" + i, WuxingExpansionModels.RarityLabel(def.Rarity),
                        68f, topPad, r.width - 136f, 32f, 20f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Primary,
                        TextAlignmentOptions.Center, autoSize: true, minFontSize: 13f);
                    var elemIcon = WuxingExpansionsUiArt.LoadElementIcon(def.Element);
                    if (elemIcon != null)
                        SeasonV1UiArt.CreateFixedIcon(btn.transform, "OfferElem" + i, (r.width - 104f) * 0.5f, topPad + 56f, 104f, 104f, elemIcon, Color.clear);
                    QdaoMaster1to1.CreateStyledText(btn.transform, "OfferName" + i, def.Name,
                        20f, topPad + 178f, r.width - 40f, 38f, 24f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading,
                        TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);
                    QdaoMaster1to1.CreateStyledText(btn.transform, "OfferDesc" + i, def.Description,
                        24f, topPad + 236f, r.width - 48f, 64f, 16f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                        TextAlignmentOptions.Center, wrap: true, autoSize: true, minFontSize: 11f);
                }

                var adRoot = RewardedAdUiRoot.Instance;
                if (!busy && tower.RunId != 0ul && adRoot != null
                    && adRoot.CanShowSlot(MmorpgClient.Game.RewardedAd.RewardedAdModel.SlotIdTowerBoonReroll, out _))
                {
                    uint runIdLow = (uint)tower.RunId;
                    var rerollBtn = CoreLoopUiArt.Button("AdRerollBoonBtn", frame, 524f, 548f, 240f, 34f,
                        MmorpgClient.Game.RewardedAd.RewardedAdModel.TowerRerollEntryText,
                        () => adRoot.OpenConfirmForSlot(
                            MmorpgClient.Game.RewardedAd.RewardedAdModel.SlotIdTowerBoonReroll,
                            runIdLow, string.Empty,
                            ok => { if (ok) season.RequestWuxingTowerState(force: true); }),
                        true, false, 14f);
                    RewardedAdUiRoot.AttachVideoBadge(rerollBtn.transform, 18f);
                }
                return;
            }

            if (tower.RunActive && tower.PendingEventKind != WuxingExpansionModels.RealmEventNone)
            {
                bool isEncounter = tower.PendingEventKind == WuxingExpansionModels.RealmEventEncounter;
                QdaoMaster1to1.CreateStyledText(frame, "CenterArchTitle",
                    isEncounter ? UiText.Get(UiTextIds.UI_CORELOOP_0357) : UiText.Get(UiTextIds.UI_CORELOOP_0358),
                    724f, 464f, 344f, 50f, 26f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 15f);

                if (isEncounter)
                {
                    DrawMasterChoiceCard(frame, "EncOpt1", 536f, 562f, 344f, 356f, "sigil_card_immortal",
                        UiText.Get(UiTextIds.UI_CORELOOP_0359), UiText.Get(UiTextIds.UI_CORELOOP_0360),
                        UiText.Get(UiTextIds.UI_CORELOOP_0361), () => season.ResolveWuxingRealmEvent(1u), !busy, true);
                    DrawMasterChoiceCard(frame, "EncOpt2", 904f, 562f, 344f, 356f, "sigil_card_rare",
                        UiText.Get(UiTextIds.UI_CORELOOP_0362), UiText.Get(UiTextIds.UI_CORELOOP_0363),
                        UiText.Get(UiTextIds.UI_CORELOOP_0364), () => season.ResolveWuxingRealmEvent(2u), !busy, false);
                }
                else
                {
                    var upgradables = new List<uint>(6);
                    for (int i = 0; i < tower.ActiveSigilIds.Count; ++i)
                        if (WuxingExpansionModels.CanUpgradeBoon(tower.ActiveSigilIds[i], tower.ActiveSigilIds))
                            upgradables.Add(tower.ActiveSigilIds[i]);
                    if (upgradables.Count > 0 && !upgradables.Contains(_selectedUpgradeBoonId))
                        _selectedUpgradeBoonId = upgradables[0];

                    CoreLoopUiArt.Card(frame, "RestOpt1Card", 532f, 558f, 350f, 364f, true);
                    QdaoMaster1to1.CreateStyledText(frame, "RestOpt1Title", UiText.Get(UiTextIds.UI_CORELOOP_0365),
                        548f, 568f, 318f, 34f, 21f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                        TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);
                    if (upgradables.Count == 0)
                    {
                        QdaoMaster1to1.CreateStyledText(frame, "RestNoUpgrade", UiText.Get(UiTextIds.UI_CORELOOP_0367),
                            548f, 626f, 318f, 180f, 16f, CoreLoopUiArt.Muted, QdaoUiTypographyRole.Body,
                            TextAlignmentOptions.Center, wrap: true, autoSize: true, minFontSize: 12f);
                    }
                    else
                    {
                        for (int i = 0; i < upgradables.Count && i < 4; ++i)
                        {
                            uint bid = upgradables[i];
                            WuxingExpansionModels.TryFindSigil(bid, out var def);
                            CoreLoopUiArt.Button("RestUpgPick" + bid, frame, 550f, 610f + i * 44f, 314f, 38f,
                                UiText.Format(UiTextIds.UI_CORELOOP_0368, def.Name, WuxingExpansionModels.ElementName(def.Element), WuxingExpansionModels.RarityLabel(def.Rarity)),
                                () => { _selectedUpgradeBoonId = bid; Refresh(); }, !busy, _selectedUpgradeBoonId == bid, 14f);
                        }
                    }
                    CoreLoopUiArt.Button("RestOpt1Btn", frame, 562f, 858f, 290f, 52f,
                        UiText.Get(UiTextIds.UI_CORELOOP_0369), () => season.ResolveWuxingRealmEvent(1u, _selectedUpgradeBoonId),
                        !busy && upgradables.Count > 0, true, 18f);

                    DrawMasterChoiceCard(frame, "RestOpt2", 902f, 558f, 350f, 364f, "sigil_card_rare",
                        UiText.Get(UiTextIds.UI_CORELOOP_0370),
                        UiText.Get(UiTextIds.UI_CORELOOP_0371) + WuxingExpansionModels.FormatResonanceProgressHint(tower.ActiveSigilIds),
                        UiText.Get(UiTextIds.UI_CORELOOP_0372), () => season.ResolveWuxingRealmEvent(2u), !busy, false);
                }
                return;
            }

            if (tower.RunActive && tower.CurrentNodeKind == WuxingExpansionModels.RealmNodeNeedBranch)
            {
                QdaoMaster1to1.CreateStyledText(frame, "CenterArchTitle",
                    UiText.Format(UiTextIds.UI_CORELOOP_0316, curNode, maxNodes, WuxingExpansionModels.RealmNodeKindLabel(tower.CurrentNodeKind), tower.RunTotalRounds),
                    724f, 464f, 344f, 50f, 24f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);
                string rightTitle = curNode == 2u ? UiText.Get(UiTextIds.UI_CORELOOP_0321) : UiText.Get(UiTextIds.UI_CORELOOP_0325);
                string rightBtn = curNode == 2u ? UiText.Get(UiTextIds.UI_CORELOOP_0345) : UiText.Get(UiTextIds.UI_CORELOOP_0346);
                DrawMasterChoiceCard(frame, "BranchLeftElite", 536f, 562f, 344f, 356f, "sigil_card_immortal",
                    UiText.Get(UiTextIds.UI_CORELOOP_0320), UiText.Get(UiTextIds.UI_CORELOOP_0347),
                    UiText.Get(UiTextIds.UI_CORELOOP_0347), () => season.ChooseWuxingRealmBranch(WuxingExpansionModels.RealmBranchElite), !busy, true);
                DrawMasterChoiceCard(frame, "BranchRightSpecial", 904f, 562f, 344f, 356f, "sigil_card_rare",
                    rightTitle, rightBtn, rightBtn,
                    () => season.ChooseWuxingRealmBranch(WuxingExpansionModels.RealmBranchSpecial), !busy, false);
                return;
            }

            if (!tower.RunActive)
            {
                QdaoMaster1to1.CreateStyledText(frame, "CenterArchTitle", UiText.Get(UiTextIds.UI_CORELOOP_0331),
                    724f, 464f, 344f, 50f, 26f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 15f);
                QdaoMaster1to1.CreateStyledText(frame, "CenterArchSub", UiText.Get(UiTextIds.UI_CORELOOP_0315),
                    536f, 520f, 712f, 32f, 16f, CoreLoopUiArt.Warning, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

                CoreLoopUiArt.Button("ModeSelfBtn", frame, 540f, 566f, 340f, 52f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0332), () => { _selectedFairPreset = false; Refresh(); }, !busy, !_selectedFairPreset, 18f);
                CoreLoopUiArt.Button("ModePresetBtn", frame, 900f, 566f, 348f, 52f,
                    UiText.Get(UiTextIds.UI_CORELOOP_0333), () => { _selectedFairPreset = true; Refresh(); }, !busy, _selectedFairPreset, 18f);

                if (_selectedFairPreset)
                {
                    QdaoMaster1to1.CreateStyledText(frame, "FairCharLbl", UiText.Get(UiTextIds.UI_CORELOOP_0334),
                        540f, 640f, 700f, 32f, 19f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading);
                    uint[] chars = { 101u, 102u, 103u };
                    for (int i = 0; i < chars.Length; ++i)
                    {
                        uint cid = chars[i];
                        CoreLoopUiArt.Button("FairChar" + cid, frame, 540f + i * 240f, 678f, 224f, 52f,
                            WuxingExpansionModels.FairCharacterPresetName(cid),
                            () => { _selectedCharPresetId = cid; Refresh(); }, !busy, _selectedCharPresetId == cid, 18f);
                    }
                    QdaoMaster1to1.CreateStyledText(frame, "FairPetLbl", UiText.Get(UiTextIds.UI_CORELOOP_0335),
                        540f, 756f, 700f, 32f, 19f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Heading);
                    uint[] pets = { 201u, 202u, 203u };
                    for (int i = 0; i < pets.Length; ++i)
                    {
                        uint pid = pets[i];
                        CoreLoopUiArt.Button("FairPet" + pid, frame, 540f + i * 240f, 794f, 224f, 52f,
                            WuxingExpansionModels.FairPetPresetName(pid),
                            () => { _selectedPetPresetId = pid; Refresh(); }, !busy, _selectedPetPresetId == pid, 18f);
                    }
                }
                else
                {
                    QdaoMaster1to1.CreateStyledText(frame, "SelfModeHint",
                        UiText.Format(UiTextIds.UI_CORELOOP_0336, WuxingExpansionModels.FormationName(season.EquippedFormationId)),
                        540f, 646f, 708f, 44f, 19f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                        TextAlignmentOptions.MidlineLeft, wrap: true, autoSize: true, minFontSize: 13f);
                    PreBattleLoadoutQuickBar.RenderForFeatures(
                        frame, "TowerPreStartLoadoutBar", 540f, 708f, 708f, 60f,
                        _game?.Features, _game?.Battle?.Phase ?? BattlePhase.None, _root.ShowToast);
                    QdaoMaster1to1.CreateStyledText(frame, "RouteIntroHint", UiText.Get(UiTextIds.UI_CORELOOP_0317),
                        540f, 788f, 708f, 110f, 17f, CoreLoopUiArt.Muted, QdaoUiTypographyRole.Body,
                        TextAlignmentOptions.TopLeft, wrap: true, autoSize: true, minFontSize: 12f);
                }
                return;
            }

            // 进行中：展示当前关与已持有奇策明细
            string runTitle = UiText.Format(UiTextIds.UI_CORELOOP_0316, curNode, maxNodes,
                WuxingExpansionModels.RealmNodeKindLabel(tower.CurrentNodeKind), tower.RunTotalRounds);
            QdaoMaster1to1.CreateStyledText(frame, "CenterArchTitle", runTitle,
                724f, 464f, 344f, 50f, 24f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Title,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 13f);
            string runSub = tower.UseFreePreset
                ? UiText.Format(UiTextIds.UI_CORELOOP_0339, tower.ActiveSigilIds.Count, WuxingExpansionModels.FairCharacterPresetName(tower.CharacterPresetId), WuxingExpansionModels.FairPetPresetName(tower.PetPresetId))
                : UiText.Format(UiTextIds.UI_CORELOOP_0340, tower.ActiveSigilIds.Count, WuxingExpansionModels.FormationName(season.EquippedFormationId));
            QdaoMaster1to1.CreateStyledText(frame, "CenterArchSub", runSub,
                536f, 520f, 712f, 32f, 16f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

            if (tower.ActiveSigilIds.Count == 0)
            {
                QdaoMaster1to1.CreateStyledText(frame, "NoBoonsYet", UiText.Get(UiTextIds.UI_CORELOOP_0341),
                    548f, 640f, 688f, 120f, 21f, CoreLoopUiArt.Muted, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.Center, wrap: true, autoSize: true, minFontSize: 14f);
            }
            else
            {
                for (int i = 0; i < tower.ActiveSigilIds.Count && i < 6; ++i)
                {
                    uint boonId = tower.ActiveSigilIds[i];
                    WuxingExpansionModels.TryFindSigil(boonId, out var def);
                    int col = i % 2;
                    int row = i / 2;
                    float sx = 532f + col * 366f;
                    float sy = 568f + row * 116f;
                    CoreLoopUiArt.Card(frame, "BoonChip" + i, sx, sy, 354f, 106f, selected: def.Rarity >= 3u);
                    var elemSprite = WuxingExpansionsUiArt.LoadElementIcon(def.Element);
                    if (elemSprite != null)
                        SeasonV1UiArt.CreateFixedIcon(frame, "BoonElem" + i, sx + 10f, sy + 24f, 52f, 52f, elemSprite, Color.clear);
                    float tx = elemSprite != null ? sx + 68f : sx + 14f;
                    float tw = elemSprite != null ? 276f : 326f;
                    QdaoMaster1to1.CreateStyledText(frame, "BoonName" + i,
                        UiText.Format(UiTextIds.UI_CORELOOP_0342, def.Name, WuxingExpansionModels.ElementName(def.Element), WuxingExpansionModels.RarityLabel(def.Rarity)),
                        tx, sy + 10f, tw, 30f, 17f, def.Rarity >= 3u ? CoreLoopUiArt.Warning : CoreLoopUiArt.DeepJade,
                        QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 12f);
                    QdaoMaster1to1.CreateStyledText(frame, "BoonDesc" + i, def.Description,
                        tx, sy + 42f, tw, 56f, 14f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                        TextAlignmentOptions.TopLeft, wrap: true, autoSize: true, minFontSize: 11f);
                }
            }
        }

        private static void DrawMasterChoiceCard(RectTransform frame, string key, float x, float y, float w, float h,
            string spriteKey, string title, string desc, string btnLabel, System.Action onClick, bool enabled, bool primary)
        {
            var cardSprite = QdaoMaster1to1.LoadOptionalSprite(MasterRoot, spriteKey);
            if (cardSprite != null)
            {
                var bg = QdaoUguiFactory.CreateImage(key + "Card", frame, x, y, w, h, cardSprite, false);
                bg.type = Image.Type.Simple;
                bg.color = Color.white;
            }
            else
            {
                CoreLoopUiArt.Card(frame, key + "Card", x, y, w, h, primary);
            }
            QdaoMaster1to1.CreateStyledText(frame, key + "Title", title,
                x + 28f, y + 74f, w - 56f, 44f, 24f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 15f);
            QdaoMaster1to1.CreateStyledText(frame, key + "Desc", desc,
                x + 28f, y + 126f, w - 56f, 148f, 17f, QdaoUguiTheme.GuildRichInk, QdaoUiTypographyRole.Body,
                TextAlignmentOptions.Center, wrap: true, autoSize: true, minFontSize: 12f);
            CoreLoopUiArt.Button(key + "Btn", frame, x + 36f, y + h - 68f, w - 72f, 50f,
                btnLabel, onClick, enabled, primary, 18f);
        }

        private void DrawMasterLeaderboard(RectTransform frame, global::WuxingTowerStateSnapshot tower, uint maxNodes)
        {
            QdaoMaster1to1.CreateStyledText(frame, "LeaderboardTitle", UiText.Get(UiTextIds.UI_CORELOOP_0350),
                1368f, 282f, 380f, 48f, 24f, QdaoUguiTheme.GuildTabCream, QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);
            CoreLoopUiArt.Button("LbTabSelf", frame, 1336f, 344f, 214f, 36f,
                UiText.Get(UiTextIds.UI_CORELOOP_0351), () => { _showPresetLeaderboard = false; Refresh(); }, true, !_showPresetLeaderboard, 15f);
            CoreLoopUiArt.Button("LbTabPreset", frame, 1558f, 344f, 214f, 36f,
                UiText.Get(UiTextIds.UI_CORELOOP_0352), () => { _showPresetLeaderboard = true; Refresh(); }, true, _showPresetLeaderboard, 15f);

            IReadOnlyList<global::WuxingTowerLeaderboardEntry> list = _showPresetLeaderboard
                ? (IReadOnlyList<global::WuxingTowerLeaderboardEntry>)tower.WeeklyLeaderboardPreset
                : tower.WeeklyLeaderboard;

            if (list == null || list.Count == 0)
            {
                QdaoMaster1to1.CreateStyledText(frame, "LeaderboardEmpty",
                    _showPresetLeaderboard ? UiText.Get(UiTextIds.UI_CORELOOP_0353) : UiText.Get(UiTextIds.UI_CORELOOP_0354),
                    1340f, 440f, 430f, 140f, 19f, CoreLoopUiArt.Muted, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.Center, wrap: true, autoSize: true, minFontSize: 13f);
                return;
            }

            int count = Mathf.Min(list.Count, 6);
            for (int i = 0; i < count; ++i)
            {
                var row = list[i];
                float ry = 392f + i * 54f;
                var rowBg = QdaoUguiFactory.CreateImage("LbRow" + i, frame, 1336f, ry, 436f, 46f, null, false);
                rowBg.color = i < 3 ? new Color(0.97f, 0.92f, 0.78f, 0.94f) : new Color(0.95f, 0.93f, 0.87f, 0.90f);
                string pname = string.IsNullOrWhiteSpace(row.PlayerName) ? UiText.Format(UiTextIds.UI_BATTLE_0228, row.PlayerId) : row.PlayerName;
                string score = row.BestFloor >= maxNodes && row.BestRounds > 0u
                    ? UiText.Format(UiTextIds.UI_CORELOOP_0355, row.BestRounds)
                    : UiText.Format(UiTextIds.UI_CORELOOP_0356, row.BestFloor, maxNodes);
                QdaoMaster1to1.CreateStyledText(frame, "LbName" + i, $"#{row.Rank} {pname}",
                    1348f, ry + 6f, 204f, 34f, 19f, QdaoUguiTheme.GuildRichInk,
                    i < 3 ? QdaoUiTypographyRole.Heading : QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 12f);
                QdaoMaster1to1.CreateStyledText(frame, "LbScore" + i, score,
                    1556f, ry + 6f, 206f, 34f, 17f, CoreLoopUiArt.DeepJade, QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 12f);
            }
        }

        private void DrawMasterBottomActions(RectTransform frame, SeasonClient season, global::WuxingTowerStateSnapshot tower,
            uint curNode, bool busy)
        {
            if (!tower.RunActive)
            {
                string startLabel = _selectedFairPreset
                    ? UiText.Format(UiTextIds.UI_CORELOOP_0337, WuxingExpansionModels.FairCharacterPresetName(_selectedCharPresetId), WuxingExpansionModels.FairPetPresetName(_selectedPetPresetId))
                    : UiText.Get(UiTextIds.UI_CORELOOP_0338);
                QdaoMaster1to1.CreateMasterButton(frame, "StartTowerRun", startLabel,
                    1358f, 756f, 404f, 96f, MasterRoot, "btn_primary_red",
                    () => season.StartWuxingTowerRun(_selectedFairPreset, _selectedCharPresetId, _selectedPetPresetId),
                    primary: true, fontSize: 30f, enabled: !busy);
                return;
            }

            bool pendingDecision = tower.PendingOfferSigilIds.Count > 0
                || tower.PendingEventKind != WuxingExpansionModels.RealmEventNone
                || tower.CurrentNodeKind == WuxingExpansionModels.RealmNodeNeedBranch;

            if (pendingDecision)
            {
                string hint = tower.PendingOfferSigilIds.Count > 0
                    ? UiText.Get(UiTextIds.UI_CORELOOP_0343)
                    : UiText.Get(UiTextIds.UI_CORELOOP_0344);
                QdaoMaster1to1.CreateMasterButton(frame, "EnterTowerFloor", hint,
                    1358f, 756f, 404f, 96f, MasterRoot, "btn_primary_red", null,
                    primary: true, fontSize: 22f, enabled: false);
            }
            else
            {
                uint dungeonId = tower.CurrentFloorDungeonId > 0u ? tower.CurrentFloorDungeonId : 101u;
                string nodeLabel = WuxingExpansionModels.RealmNodeKindLabel(tower.CurrentNodeKind);
                QdaoMaster1to1.CreateMasterButton(frame, "EnterTowerFloor",
                    UiText.Format(UiTextIds.UI_CORELOOP_0349, curNode, nodeLabel),
                    1358f, 756f, 404f, 96f, MasterRoot, "btn_primary_red", () =>
                    {
                        _root.CloseCurrent();
                        _game.Battle?.JoinQueue(Match.MatchMode.PveSolo, dungeonId, 0u, 0u, 0u, 0u, isWuxingTower: true);
                    }, primary: true, fontSize: 30f, enabled: !busy);
            }

            QdaoMaster1to1.CreateMasterButton(frame, "AbandonTowerRun", UiText.Get(UiTextIds.UI_CORELOOP_0348),
                1414f, 862f, 298f, 72f, MasterRoot, "btn_secondary_jade",
                () => season.AbandonWuxingTowerRun(), primary: true, fontSize: 26f, enabled: !busy);
        }
    }
}
