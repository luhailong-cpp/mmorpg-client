using System;
using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Game.Pet;
using MmorpgClient.UI.Ugui.Attribute;
using MmorpgClient.UI.Ugui.Guild;
using MmorpgClient.UI.Ugui.Skills;
using MmorpgClient.UI.Ugui.TeamStyle;
using MmorpgClient.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Pet
{
    public enum PetCultivationPage { Attributes, FourStats, Skills, EntryPoints }

    /// <summary>
    /// 帮会画风宝宝培养主窗口（原生 1932×814 1:1 零拉伸底壳 + 高清 SimKai TMP 楷体）。
    /// 数值只取 PetClient / ISkillBookSource 权威快照；
    /// 四维草稿只记录新增分配；条目草稿为独立可减目标，目录与收益来自服务器。
    /// </summary>
    public sealed partial class PetCultivationPanel : IDisposable
    {
        private const float ShellNativeWidth = 1932f;
        private const float ShellNativeHeight = 814f;
        private const float ShellVisibleWidth = 1915f; // guild_empty_shell.png 右侧 17px 为全透明留白
        private const float ShellTopY = 133f;          // (1080 - 814) / 2，避让小游戏右上胶囊并保留底部玉兔花丛
        private const float LeftColX = 183f;           // 对齐帮会原图 approved-guild-reference.png 左栏
        private const float LeftColWidth = 544f;
        private const float RightColX = 795f;          // 对齐帮会原图右栏与 guild_table_header/guild_row 957 原宽
        private const float RightColWidth = 957f;
        private const float FooterSecondaryY = 702f;
        private const float FooterSecondaryHeight = 58f; // 对齐 guild_button_secondary 原高 58
        private const float FooterPrimaryY = 696f;
        private const float FooterPrimaryHeight = 68f;   // 舒展呈现 guild_button_primary 金云纹与厚绿玉芯

        // 从帮会首要标准原图 approved-guild-reference.png 实测提取的墨色与鎏金玉白
        private static readonly Color RichInk = new Color32(18, 13, 8, 255);      // 顶页签常态 / 次按钮 / 未选名
        private static readonly Color Ink = new Color32(31, 29, 27, 255);         // 列表正文与数值
        private static readonly Color Muted = new Color32(84, 68, 48, 255);       // 表头与辅助说明
        private static readonly Color Green = new Color32(0, 41, 19, 255);        // 栏标题 / 选中宝宝名 / 选中技能名（深玉墨绿）
        private static readonly Color SelectedInk = new Color32(6, 34, 17, 255);  // 选中行副文
        private static readonly Color TitleCream = new Color32(254, 250, 225, 255); // 顶部大标题玉白
        private static readonly Color Cream = new Color32(255, 252, 202, 255);      // 选中页签与绿底主钮鎏金米白
        private static readonly Color TabGoldRule = new Color32(227, 198, 129, 255);
        private static readonly Color FilterActiveRule = new Color32(22, 92, 62, 255);
        private static readonly Color Blue = new Color32(22, 82, 136, 255);
        // 沉稳深玉暗幕，彻底压住背后主城 HUD 与右侧任务条的视觉杂音，聚焦当前窗口
        private static readonly Color BackdropDim = new Color(0.012f, 0.042f, 0.036f, 0.84f);
        private static readonly Color ModalDim = new Color(0.01f, 0.036f, 0.03f, 0.78f);

        private readonly Func<PetClient> _getClient;
        private readonly Func<ISkillBookSource> _getSkills;
        private readonly Func<bool> _battleLocked;
        private readonly Action _openMore;
        private readonly RectTransform _root;
        private RectTransform _shell;
        private RectTransform _body;
        private readonly Dictionary<uint, uint> _draft = new();
        private readonly Dictionary<uint, uint> _baseline = new();
        private readonly List<StatRow> _statRows = new();
        private PetClient _client;
        private ISkillBookSource _skills;
        private PetListInfo _list;
        private PetCultivationPage _page = PetCultivationPage.EntryPoints;
        private ulong _selectedPetId;
        private uint _selectedSkillId;
        private int _skillCategory, _entryCategory;
        private bool _allocationPending;
        private int _allocationAttempt;
        private PetListInfo _deferredList;
        private bool _disposed;
        private float _width = 1920f;
        private string _message;
        private TMP_Text _status, _remaining, _budget;
        private Button _save, _discard, _more, _ascendEntry;
        private RectTransform _leaveDialog;
        private Action _afterDiscard;
        private Func<bool> _canDiscard;

        private sealed class StatRow
        {
            public PetDimensionInfo Dimension;
            public TMP_Text Current, Increment, After;
            public Button Minus, Plus;
        }

        public bool IsVisible => _root.gameObject.activeSelf;
        public PetCultivationPage Page => _page;
        public ulong SelectedPetId => _selectedPetId;
        public bool HasDraft => _draft.Count != 0 || HasEntryDraft;
        public RectTransform Root => _root;
        private PetInfo Selected => _list?.Pets.FirstOrDefault(p => p.PetId == _selectedPetId);
        private bool BattleLocked => _battleLocked() || _client?.CultivationWritesBlocked == true;
        private bool CanWrite => _client?.IsReady == true && _client.HasList && !_client.Busy && !_allocationPending && !BattleLocked;
        private ulong DraftCount => _draft.Values.Aggregate<uint, ulong>(0, (sum, value) => sum + value);
        private uint Remaining => Selected == null ? 0 : (uint)Math.Max(0L, (long)Selected.RemainingPoints - (long)DraftCount);
        private float ShellX => Mathf.Round((_width - ShellVisibleWidth) * 0.5f);
        private float ShellScale => _width > 1940f ? Mathf.Min((_width - 80f) / ShellVisibleWidth, (1080f - 40f) / ShellNativeHeight) : 1f;

        private RectTransform CreateCenteredShell(string name, UnityEngine.Transform parent)
        {
            var shell = QdaoUguiFactory.CreateCenteredRect(name, parent, ShellNativeWidth, ShellNativeHeight);
            float scale = ShellScale;
            // 右侧 17px 为全透明留白，按视觉中心补偿 +8.5px 使灯笼与关闭钮左右完全对称
            shell.anchoredPosition = new Vector2(Mathf.Round(8.5f * scale), 0f);
            shell.localScale = new UnityEngine.Vector3(scale, scale, 1f);
            return shell;
        }

        public PetCultivationPanel(UnityEngine.Transform parent, Func<PetClient> client,
            Func<ISkillBookSource> skills, Func<bool> battleLocked, Action openMore = null)
        {
            _getClient = client;
            _getSkills = skills;
            _battleLocked = battleLocked ?? (() => false);
            _openMore = openMore;
            _root = QdaoUguiFactory.CreateCenteredRect("PetCultivationWindow", parent, _width, 1080f);
            BindServices();
            Render();
            _root.gameObject.SetActive(false);
        }

        public void Show(PetCultivationPage page = PetCultivationPage.EntryPoints)
        {
            BindServices();
            if (IsVisible && page != _page)
            {
                if (BattleLocked) SelectPage(page); else Navigate(() => SelectPage(page));
                return;
            }
            _page = page;
            _root.gameObject.SetActive(true);
            _root.SetAsLastSibling();
            _message = null;
            Render();
            if (_client?.HasList == true) ApplyList(_client.Pets);
            _client?.RequestList();
            if (_page == PetCultivationPage.Skills) RefreshSkills();
        }

        public void RequestClose()
        {
            if (BattleLocked || !HasDraft)
            {
                Hide();
                return;
            }
            _afterDiscard = Hide;
            _canDiscard = null;
            BuildLeaveDialog();
        }

        // External battle/window transitions may hide the view, but never silently discard its draft.
        public void Hide()
        {
            _leaveDialog?.gameObject.SetActive(false);
            _entryTagDialog?.gameObject.SetActive(false);
            _afterDiscard = null;
            _canDiscard = null;
            _ascendVisible = false;
            _ascendError = null;
            _ascendDialog?.gameObject.SetActive(false);
            _root.gameObject.SetActive(false);
        }

        public void Tick()
        {
            BindServices();
            // PetClient clears its authority on disconnect; an idle disconnect need not change Busy.
            if (_list != null && _client?.HasList != true) ApplyList(null);
            if (!IsVisible) return;
            var snap = Viewport.ViewportProfileService.Current;
            float sw = snap.ScreenWidthPx > 0 ? snap.ScreenWidthPx : Screen.width;
            float sh = snap.ScreenHeightPx > 0 ? snap.ScreenHeightPx : Screen.height;
            var safeArea = snap.SafeAreaPx.width > 0f && snap.SafeAreaPx.height > 0f ? snap.SafeAreaPx : Screen.safeArea;
            if (snap.HasMinigameCapsule)
                safeArea.yMax = Mathf.Min(safeArea.yMax, snap.MinigameCapsulePx.yMin - 12f);
#if UNITY_WEBGL && !UNITY_EDITOR
            else
            {
                float capsuleTop = sh - 80f * Mathf.Min(sw / 1920f, sh / 1080f);
                safeArea.yMax = Mathf.Min(safeArea.yMax, capsuleTop);
            }
#endif
            SetViewport(sw, sh, safeArea);
            RefreshFields();
        }

        public void SetViewport(float width, float height)
            => SetViewport(width, height, new UnityEngine.Rect(0, 0, width, height));

        public void SetViewportWithSafeArea(float width, float height, UnityEngine.Rect safeArea)
            => SetViewport(width, height, safeArea);

        private void SetViewport(float width, float height, UnityEngine.Rect safeArea)
        {
            if (width <= 0 || height <= 0) return;
            if (safeArea.width <= 0 || safeArea.height <= 0) safeArea = new UnityEngine.Rect(0, 0, width, height);
            float logicalWidth = Mathf.Clamp(Mathf.Round(1080f * safeArea.width / safeArea.height), 1920f, 2560f);
            var canvas = _root.GetComponentInParent<Canvas>();
            float canvasScale = canvas == null ? 1f : Mathf.Max(.001f, canvas.rootCanvas.scaleFactor);
            float desiredScale = Mathf.Min(safeArea.width / logicalWidth, safeArea.height / 1080f);
            _root.anchoredPosition = (safeArea.center - new Vector2(width * 0.5f, height * 0.5f)) / canvasScale;
            float ratio = desiredScale / canvasScale;
            if (Mathf.Abs(ratio - 1f) < 0.0005f) ratio = 1f;
            _root.localScale = new UnityEngine.Vector3(ratio, ratio, 1f);
            if (Mathf.Abs(_width - logicalWidth) < .5f) return;
            _width = logicalWidth;
            _root.sizeDelta = new Vector2(_width, 1080f);
            Render();
        }

        private void BindServices()
        {
            var client = _getClient?.Invoke();
            if (!ReferenceEquals(client, _client))
            {
                if (_client != null) { _client.OnList -= ApplyList; _client.OnBusyChanged -= BusyChanged; _client.OnError -= Error; }
                _client = client;
                _list = client?.Pets;
                _draft.Clear(); _baseline.Clear(); _allocationPending = false; ClearEntryDraft(); _entrySaving = false;
                _ascendPending = false; _ascendVisible = false; _ascendError = null;
                ++_allocationAttempt; _deferredList = null;
                if (_client != null) { _client.OnList += ApplyList; _client.OnBusyChanged += BusyChanged; _client.OnError += Error; }
            }
            var skills = _getSkills?.Invoke();
            if (!ReferenceEquals(skills, _skills))
            {
                if (_skills != null) _skills.Changed -= SkillsChanged;
                _skills = skills;
                if (_skills != null) _skills.Changed += SkillsChanged;
            }
        }

        private void ApplyList(PetListInfo list)
        {
            if (list == null)
            {
                ++_allocationAttempt; _allocationPending = false; _deferredList = null; _entrySaving = false; _ascendPending = false;
            }
            else if (_allocationPending)
            {
                _deferredList = list;
                return;
            }
            ulong previous = _selectedPetId;
            _list = list;
            if (Selected == null)
                _selectedPetId = list?.Pets.FirstOrDefault(p => p.PetId == list.ActivePetId)?.PetId ?? list?.Pets.FirstOrDefault()?.PetId ?? 0;
            if (list == null || previous != _selectedPetId) ClearEntryDraft();
            bool changed = Selected == null || previous != _selectedPetId ||
                (_baseline.Count != 0 && (Selected.Dimensions.Count != _baseline.Count ||
                    Selected.Dimensions.Any(d => !_baseline.TryGetValue(d.DimensionId, out var value) || value != d.Allocated))) ||
                (Selected != null && (DraftCount > Selected.RemainingPoints || Selected.Dimensions.Any(d =>
                    _draft.TryGetValue(d.DimensionId, out var increment) && d.Cap != 0 && (ulong)d.Allocated + increment > d.Cap)));
            if (changed && _draft.Count != 0) _message = UiText.Get(UiTextIds.UI_PET_0042);
            if (changed) _draft.Clear();
            RememberBaseline();
            if (list == null) { _draft.Clear(); _message = UiText.Get(UiTextIds.UI_PET_0043); }
            Render();
            if (_page == PetCultivationPage.Skills && previous != _selectedPetId) RefreshSkills();
        }

        private void RememberBaseline()
        {
            _baseline.Clear();
            if (Selected != null) foreach (var d in Selected.Dimensions) _baseline[d.DimensionId] = d.Allocated;
        }
        private void BusyChanged(bool busy) { if (_client?.HasList != true) ApplyList(null); else RefreshFields(); }
        private void Error(string message) { _message = message; RefreshFields(); }
        private void SkillsChanged() { if (_page == PetCultivationPage.Skills) Render(); }
        private SkillBookContext Context => Selected == null ? null : SkillBookContext.Pet(Selected.PetId, Selected.DisplayName);
        private SkillBookViewState SkillState => Context?.Matches(_skills?.State?.Context) == true ? _skills.State : null;
        private void RefreshSkills() { if (Context != null) _skills?.Refresh(Context); else Render(); }
        private void SelectPage(PetCultivationPage page)
        {
            _page = page; _message = null; Render();
            if (page == PetCultivationPage.Skills) RefreshSkills();
        }
        private void SelectPet(ulong id)
        {
            if (_selectedPetId == id) return;
            if (BattleLocked && HasDraft)
            {
                _message = UiText.Get(UiTextIds.UI_PET_0044);
                RefreshFields();
                return;
            }
            Navigate(() => { _selectedPetId = id; ClearEntryDraft(); _selectedSkillId = 0; _message = null; RememberBaseline(); Render();
                if (_page == PetCultivationPage.Skills) RefreshSkills(); });
        }

        private void Navigate(Action action, Func<bool> canDiscard = null)
        {
            if (_client?.Busy == true || SkillState?.IsBusy == true) { _message = UiText.Get(UiTextIds.UI_PET_0045); RefreshFields(); return; }
            if (!HasDraft) { action(); return; }
            _afterDiscard = action;
            _canDiscard = canDiscard;
            BuildLeaveDialog();
        }

        private void BuildLeaveDialog()
        {
            if (_leaveDialog != null) DestroyUi(_leaveDialog.gameObject);
            _leaveDialog = Rect("PetDraftDialog", _root, 0, 0, _width, 1080f);
            var blocker = _leaveDialog.gameObject.AddComponent<Image>();
            blocker.color = ModalDim;
            blocker.raycastTarget = true;
            var box = Art("PetDraftBox", _leaveDialog, Mathf.Round((_width - 680f) * 0.5f), 390f, 680f, 300f, "guild_announcement", true).rectTransform;
            Label("DraftQuestion", box, 55f, 44f, 570f, 96f, UiText.Get(UiTextIds.UI_PET_0046),
                26f, Ink, TextAlignmentOptions.Center, wrap: true);
            ActionButton("KeepDraft", box, 68f, 184f, 250f, 58f, UiText.Get(UiTextIds.UI_PET_0047), true,
                () => { _leaveDialog.gameObject.SetActive(false); _afterDiscard = null; _canDiscard = null; }, null, 24f);
            ActionButton("DiscardAndLeave", box, 362f, 184f, 250f, 58f, UiText.Get(UiTextIds.UI_PET_0048), false,
                () =>
                {
                    _leaveDialog.gameObject.SetActive(false);
                    var next = _afterDiscard;
                    bool canDiscard = _canDiscard?.Invoke() != false;
                    _afterDiscard = null;
                    _canDiscard = null;
                    if (next == null || !canDiscard) return;
                    _draft.Clear();
                    ClearEntryDraft();
                    next.Invoke();
                }, null, 24f);
        }

        private void Render()
        {
            if (_disposed) return;
            for (int i = _root.childCount - 1; i >= 0; --i) DestroyUi(_root.GetChild(i).gameObject);
            _statRows.Clear(); _leaveDialog = null; _remaining = _budget = null; _save = _discard = _more = _ascendEntry = null;
            _afterDiscard = null; _canDiscard = null;
            _entryClearAll = _entryTagButton = null; _entryPresetButtons.Clear(); _entryTagDialog = _entryDetailDialog = null;
            _ascendConfirm = null; _ascendHint = null; _ascendDialog = _badgeDialog = null;
            _skillUpgrade = _skillUpgradeTen = null;

            // 全屏沉稳深玉暗幕（含超宽外扩余量），拦截点击穿透并彻底压暗背后杂乱主城 HUD
            var backdrop = QdaoUguiFactory.CreateStretch("PetCultivationBackdrop", _root, new Vector4(-400f, -400f, -400f, -400f));
            var backdropImg = backdrop.gameObject.AddComponent<Image>();
            backdropImg.color = BackdropDim;
            backdropImg.raycastTarget = true;

            // TeamStyleCommon V2 1:1 模块化窗壳（淘汰旧 guild_empty_shell 灯笼玉兔整屏壳，全游统一 15px 细金玉框+太极云匾+破框桃花流苏）
            _shell = CreateCenteredShell("PetCultivationShell", _root);
            const float frameX = 120f, frameY = 50f, frameW = 1692f, frameH = 746f;
            var frameImg = Art("CultivationFrame", _shell, frameX, frameY, frameW, frameH, "window_frame", raycast: true);
            CharacterAttributeVisuals.DecorateTeamWindow(frameImg.rectTransform, 1f);
            Art("CultivationFrameInput", _shell, 125f, 70f, 1660f, 712f, "shell-close-hit", true);
            Art("CultivationTitlePlaque", _shell, frameX + (frameW - 520f) * 0.5f, -14f, 520f, 96f, "title_plate");
            Label("CultivationTitle", _shell, 746f, 10f, 440f, 50f, UiText.Get(UiTextIds.UI_PET_0049), 36f, TitleCream,
                TextAlignmentOptions.Center, role: QdaoUiTypographyRole.Title);
            Art("CultivationCloseTassel", _shell, frameX + frameW - 20f, frameY + 35f, 62f, 142f, "close_tassel");
            ActionButton("CultivationClose", _shell, frameX + frameW - 76f, frameY - 58f, 108f, 112f, "", false, RequestClose, "close-jade");

            _body = Rect("CultivationBody", _shell, 0f, 0f, ShellNativeWidth, ShellNativeHeight);

            // 顶排 4 页签严格对齐帮会原图 guild_tab_normal 273×62 / guild_tab_selected 273×65 原生比例
            string[] tabs = { UiText.Get(UiTextIds.UI_ATTRIBUTE_0031), UiText.Get(UiTextIds.UI_ATTRIBUTE_0110), UiText.Get(UiTextIds.GAME_SKILLS_0088), UiText.Get(UiTextIds.UI_PET_0050) };
            for (int i = 0; i < tabs.Length; ++i)
            {
                var page = (PetCultivationPage)i;
                bool active = _page == page;
                var tabBtn = ActionButton("Tab" + tabs[i], _shell, 188f + i * 283f, active ? 85f : 87f, 273f, active ? 65f : 62f,
                    tabs[i], active,
                    () => { if (BattleLocked) SelectPage(page); else Navigate(() => SelectPage(page)); },
                    active ? "mail_tab_selected" : "mail_tab_normal", 30f);
                if (active)
                {
                    var marker = GuildUiArt.Line(tabBtn.transform, "TabSelectedMarker", 112f, 56f, 49f, 2.5f);
                    marker.color = TabGoldRule;
                }
            }

            // 左栏：我的宝宝 + 底部当前灵阶/展示宣纸卡（按宠物数自适应布局，单宠/双宠亦如帮会原图左栏般饱满有重心）
            Label("PetRosterHeadingText", _shell, LeftColX + 10f, 172f, 160f, 40f, UiText.Get(UiTextIds.UI_PET_0051), 30f, Green, role: QdaoUiTypographyRole.Heading);
            GuildUiArt.Line(_shell, "PetRosterHeadingRule", LeftColX + 162f, 192f, LeftColWidth - 168f);
            int petCount = _list?.Pets.Count ?? 0;
            float rosterHeight = petCount == 1 ? 116f : petCount == 2 ? 228f : 342f;
            BuildRoster(LeftColX, LeftColWidth, rosterHeight);
            float cardTopY = 218f + rosterHeight + 10f;
            BuildLeftTierSummaryCard(LeftColX, LeftColWidth, cardTopY, 688f - cardTopY);

            // 严守帮会原图克制原则：仅当当前宝宝真正满足突破条件（CanAscend）时亮绿主钮，否则保持沉稳次钮
            bool canAscendNow = Selected?.NextTier?.CanAscend == true;
            if (_openMore != null)
            {
                const float btnGap = 12f;
                float sideW = canAscendNow ? 152f : 173f;
                float ascendW = LeftColWidth - sideW * 2f - btnGap * 2f;
                _more = ActionButton("PetMore", _shell, LeftColX, FooterSecondaryY, sideW, FooterSecondaryHeight, UiText.Get(UiTextIds.UI_PET_0052), false,
                    () => { if (!BattleLocked) Navigate(() => { Hide(); _openMore(); }); }, null, 22f);
                ActionButton("PetBadgeExplain", _shell, LeftColX + sideW + btnGap, FooterSecondaryY, sideW, FooterSecondaryHeight, UiText.Get(UiTextIds.UI_PET_0053), false,
                    () => { _badgesVisible = true; BuildBadges(); }, null, 22f);
                _ascendEntry = ActionButton("PetAscendTier", _shell, LeftColX + (sideW + btnGap) * 2f,
                    canAscendNow ? FooterPrimaryY : FooterSecondaryY, ascendW, canAscendNow ? FooterPrimaryHeight : FooterSecondaryHeight,
                    Selected?.CultivationTier >= 5 ? UiText.Get(UiTextIds.UI_PET_0054) : UiText.Get(UiTextIds.UI_PET_0023), canAscendNow, OpenAscendDialog, null, canAscendNow ? 25f : 22f);
            }
            else
            {
                const float btnGap = 14f;
                float badgeW = canAscendNow ? 246f : 265f;
                float ascendW = LeftColWidth - badgeW - btnGap;
                ActionButton("PetBadgeExplain", _shell, LeftColX, FooterSecondaryY, badgeW, FooterSecondaryHeight, UiText.Get(UiTextIds.UI_PET_0055), false,
                    () => { _badgesVisible = true; BuildBadges(); }, null, 24f);
                _ascendEntry = ActionButton("PetAscendTier", _shell, LeftColX + badgeW + btnGap,
                    canAscendNow ? FooterPrimaryY : FooterSecondaryY, ascendW, canAscendNow ? FooterPrimaryHeight : FooterSecondaryHeight,
                    Selected?.CultivationTier >= 5 ? UiText.Get(UiTextIds.UI_PET_0054) : UiText.Get(UiTextIds.UI_PET_0023), canAscendNow, OpenAscendDialog, null, canAscendNow ? 26f : 24f);
            }

            _status = Label("PetCultivationStatus", _shell, RightColX + 4f, 673f, RightColWidth - 8f, 24f, "", 18f, Muted);

            switch (_page)
            {
                case PetCultivationPage.EntryPoints: BuildEntryPoints(RightColX, RightColWidth); break;
                case PetCultivationPage.FourStats: BuildFourStats(RightColX, RightColWidth); break;
                case PetCultivationPage.Skills: BuildSkills(RightColX, RightColWidth); break;
                default: BuildAttributes(RightColX, RightColWidth); break;
            }
            RefreshFields();
            if (_badgesVisible) BuildBadges();
            if (_ascendVisible) BuildAscendDialog();
        }

        private void BuildRoster(float x, float width, float viewportHeight)
        {
            const float rowHeight = 110f;
            const float rowStride = 114f;
            Scroll("PetRoster", _shell, x, 218f, width, viewportHeight, out var content);
            int count = _list?.Pets.Count ?? 0;
            content.sizeDelta = new Vector2(width, Mathf.Max(viewportHeight, count == 0 ? viewportHeight : (count - 1) * rowStride + rowHeight));
            if (count == 0)
                Label("PetRosterEmpty", content, 20f, 110f, width - 40f, 120f,
                    _client?.ListRequestPending == true ? UiText.Get(UiTextIds.UI_PET_0056) : UiText.Get(UiTextIds.UI_PET_0057),
                    24f, Muted, TextAlignmentOptions.Center, wrap: true);
            for (int i = 0; i < count; ++i)
            {
                var pet = _list.Pets[i];
                bool selected = pet.PetId == _selectedPetId;
                var button = ActionButton("PetItem" + i, content, 0f, i * rowStride, width, rowHeight, "", selected,
                    () => SelectPet(pet.PetId), selected ? "pet_card_selected" : "mail_row_normal");
                var parent = (RectTransform)button.transform;
                if (selected) Art("PetSelectedMark" + i, parent, 12f, 43f, 24f, 24f, "guild_self_mark").preserveAspect = true;
                var portrait = Art("PetPortrait" + i, parent, 46f, 15f, 80f, 80f, "round_badge_taiji");
                portrait.sprite = Portrait(pet);
                portrait.preserveAspect = true;
                Art("PetPortraitRing" + i, parent, 40f, 9f, 92f, 92f,
                    string.IsNullOrEmpty(pet.CultivationArtKey) ? "portrait_frame" : "ring-" + pet.CultivationArtKey).preserveAspect = true;
                Label("PetName" + i, parent, 146f, 13f, width - 252f, 42f, pet.DisplayName, 29f,
                    selected ? Green : RichInk, role: QdaoUiTypographyRole.Heading);
                Label("PetLevel" + i, parent, 146f, 60f, width - 258f, 32f,
                    UiText.Format(UiTextIds.UI_PET_0058,pet.Level,(string.IsNullOrEmpty(pet.CultivationTierName) ? "—" : pet.CultivationTierName)), 20f,
                    selected ? SelectedInk : Ink);
                // 保持 18px 精确右内距，防止边框裁字并满足布局断言
                Label("PetState" + i, parent, width - 102f, 60f, 84f, 32f, pet.IsActive ? UiText.Get(UiTextIds.UI_PET_0059) : UiText.Get(UiTextIds.UI_PET_0060), 20f,
                    pet.IsActive ? Green : Muted, TextAlignmentOptions.MidlineRight);
                GuildUiArt.Line(parent, "PetRosterRule" + i, 4f, rowHeight - 2f, width - 8f);
            }
        }

        /// <summary>模仿帮会原图左侧「大圆徽章 + 核心信息行 + 公告宣纸卡」重心：单/双宠自动展开展示当前宝宝，多宠收紧凑型灵阶摘要卡。</summary>
        private void BuildLeftTierSummaryCard(float x, float width, float topY, float height)
        {
            var card = Art("PetTierSummaryCard", _shell, x, topY, width, height, "guild_announcement").rectTransform;
            var pet = Selected;
            string artKey = pet == null ? "normal" : (!string.IsNullOrEmpty(pet.CultivationArtKey) ? pet.CultivationArtKey : TierArtKey(pet.CultivationTier));
            string tierName = string.IsNullOrEmpty(pet?.CultivationTierName) ? UiText.Get(UiTextIds.GAME_JIANGHU_0046) : pet.CultivationTierName;
            string tierGlyph = !string.IsNullOrEmpty(tierName) ? tierName.Substring(0, 1) : UiText.Get(UiTextIds.UI_PET_0061);
            string growthText = pet != null && pet.Growth > 0 ? $"{pet.Growth / 100f:0.##}%" : "—";
            string budgetText = EntryState != null
                ? UiText.Format(UiTextIds.UI_PET_0062,EntryState.TotalPoints,EntryState.RemainingPoints)
                : "—";
            string nextHint = pet == null ? ""
                : pet.CultivationTier >= 5 ? UiText.Get(UiTextIds.UI_PET_0063)
                : HasNextTier(pet) ? UiText.Format(UiTextIds.UI_PET_0066,pet.NextTier.NextTierName,pet.NextTier.MinPetLevel,(pet.NextTier.CanAscend ? UiText.Get(UiTextIds.UI_PET_0064) : UiText.Get(UiTextIds.UI_PET_0065)))
                : UiText.Get(UiTextIds.UI_PET_0067);
            Color nextColor = pet?.NextTier?.CanAscend == true ? Green : Muted;

            if (pet != null && height >= 300f)
            {
                // 单宠模式（高 344px）：复刻帮会原图左侧「大圆头像 + 名称/灵阶牌 + 3行紧实属性 + 底部灵阶印记」结构
                CreateCircularMedallion(card, "PetSummaryPortrait", 22f, 18f, 120f, Portrait(pet),
                    string.IsNullOrEmpty(pet.CultivationArtKey) ? "portrait_frame" : "ring-" + pet.CultivationArtKey);
                Label("PetTierSummaryTitle", card, 158f, 22f, width - 178f, 40f, pet.DisplayName, 31f, Green, role: QdaoUiTypographyRole.Heading);
                var pill = Art("PetTierSummaryPill", card, 158f, 68f, 138f, 34f, "stat_field").rectTransform;
                Label("PetTierSummaryPillText", pill, 6f, 0f, 126f, 34f, UiText.Format(UiTextIds.UI_PET_0068, tierName), 19f, RichInk, TextAlignmentOptions.Center, role: QdaoUiTypographyRole.Heading);
                Label("PetTierSummaryMeta", card, 158f, 108f, width - 178f, 28f,
                    UiText.Format(UiTextIds.UI_PET_0071,pet.Level,(pet.IsActive ? UiText.Get(UiTextIds.UI_PET_0069) : UiText.Get(UiTextIds.UI_PET_0070))), 19f, pet.IsActive ? Green : Muted);

                GuildUiArt.Line(card, "PetSummaryTopRule", 22f, 150f, width - 44f);
                BuildSummaryInfoRow(card, "PetSummaryGrowth", 162f, width, UiText.Get(UiTextIds.UI_PET_0072), growthText);
                BuildSummaryInfoRow(card, "PetSummaryBudget", 196f, width, UiText.Get(UiTextIds.UI_PET_0073), budgetText);
                BuildSummaryInfoRow(card, "PetSummaryQuality", 230f, width, UiText.Get(UiTextIds.UI_PET_0074), UiText.Format(UiTextIds.UI_PET_0075,tierName,(pet.Quality > 0 ? pet.Quality.ToString() : "—")));
                GuildUiArt.Line(card, "PetSummaryBottomRule", 22f, 268f, width - 44f);

                BuildTierSealDisc(card, "PetTierSummaryBadge", 22f, 280f, 52f, artKey, tierGlyph, 23f);
                Label("PetTierSummaryNext", card, 86f, 280f, width - 108f, 52f, nextHint, 18f, nextColor, wrap: true);
                return;
            }

            if (pet != null && height >= 200f)
            {
                // 双宠模式（高 232px）：中号头像 + 核心摘要 + 灵阶印记
                CreateCircularMedallion(card, "PetSummaryPortrait", 20f, 14f, 88f, Portrait(pet),
                    string.IsNullOrEmpty(pet.CultivationArtKey) ? "portrait_frame" : "ring-" + pet.CultivationArtKey);
                Label("PetTierSummaryTitle", card, 122f, 16f, width - 142f, 34f, UiText.Format(UiTextIds.UI_PET_0076,pet.DisplayName,tierName), 25f, Green, role: QdaoUiTypographyRole.Heading);
                Label("PetTierSummaryMeta", card, 122f, 54f, width - 142f, 26f, UiText.Format(UiTextIds.UI_PET_0077,pet.Level,growthText), 19f, Ink);
                Label("PetTierSummaryBudgetLine", card, 122f, 82f, width - 142f, 26f, UiText.Format(UiTextIds.UI_PET_0078,budgetText), 18f, Muted);
                GuildUiArt.Line(card, "PetSummaryBottomRule", 20f, 120f, width - 40f);
                BuildTierSealDisc(card, "PetTierSummaryBadge", 20f, 138f, 58f, artKey, tierGlyph, 25f);
                Label("PetTierSummaryNext", card, 92f, 138f, width - 112f, 64f, nextHint, 18f, nextColor, wrap: true);
                return;
            }

            // 多宠或空列表模式（高 120px）：紧凑宣纸灵阶卡 + 清晰玉印字标
            BuildTierSealDisc(card, "PetTierSummaryBadge", 18f, 22f, 76f, artKey, tierGlyph, 31f);
            Label("PetTierSummaryTitle", card, 108f, 18f, width - 126f, 32f,
                pet == null ? UiText.Get(UiTextIds.UI_PET_0079) : UiText.Format(UiTextIds.UI_PET_0076,pet.DisplayName,tierName), 23f, Green, role: QdaoUiTypographyRole.Heading);
            string compactMeta = pet == null
                ? UiText.Get(UiTextIds.UI_PET_0080)
                : UiText.Format(UiTextIds.UI_PET_0082,pet.Level,growthText,(EntryState != null ? UiText.Format(UiTextIds.UI_PET_0081, EntryState.TotalPoints) : "—"));
            Label("PetTierSummaryMeta", card, 108f, 52f, width - 126f, 26f, compactMeta, 18f, Ink);
            Label("PetTierSummaryNext", card, 108f, 80f, width - 126f, 26f, nextHint, 17f, nextColor);
        }

        private static void BuildSummaryInfoRow(RectTransform card, string name, float y, float width, string label, string value)
        {
            Label(name + "Label", card, 26f, y, 130f, 28f, label, 19f, Muted);
            Label(name + "Value", card, 160f, y, width - 186f, 28f, value, 19f, RichInk, TextAlignmentOptions.MidlineRight);
        }

        /// <summary>在空心玉阶徽章圆盘正中压印单字篆意灵阶印记，消除无焦点浅绿空圈感。</summary>
        private static void BuildTierSealDisc(UnityEngine.Transform parent, string name, float x, float y, float size,
            string artKey, string glyph, float glyphSize)
        {
            var disc = Art(name, parent, x, y, size, size, "badge-" + artKey);
            disc.preserveAspect = true;
            Label(name + "Glyph", disc.rectTransform, 0f, 0f, size, size, glyph, glyphSize, Green,
                TextAlignmentOptions.Center, role: QdaoUiTypographyRole.Heading);
        }

        private void BuildFourStats(float x, float width)
        {
            Label("FourStatsTitle", _body, x + 16f, 172f, 160f, 40f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0102), 32f, Green, role: QdaoUiTypographyRole.Heading);
            _remaining = Label("FourStatsRemaining", _body, x + 186f, 174f, 280f, 38f, UiText.Get(UiTextIds.UI_PET_0083), 25f, Green, role: QdaoUiTypographyRole.Heading);
            _budget = Label("FourStatsBudget", _body, x + width - 468f, 178f, 464f, 32f, "", 20f, Muted, TextAlignmentOptions.MidlineRight);

            float rowX = x, rowW = width, current = rowW * .36f, increment = rowW * .61f, after = rowW * .86f;
            Art("FourStatsHeaderBg", _body, rowX, 220f, rowW, 38f, "guild_table_header");
            Label("FourStatsNameHeader", _body, rowX + 42f, 220f, 180f, 38f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0031), 21f, Muted);
            Label("FourStatsCurrentHeader", _body, rowX + current - 80f, 220f, 160f, 38f, UiText.Get(UiTextIds.UI_PET_0084), 21f, Muted, TextAlignmentOptions.Center);
            Label("FourStatsIncrementHeader", _body, rowX + increment - 80f, 220f, 160f, 38f, UiText.Get(UiTextIds.UI_PET_0085), 21f, Muted, TextAlignmentOptions.Center);
            Label("FourStatsAfterHeader", _body, rowX + after - 80f, 220f, 160f, 38f, UiText.Get(UiTextIds.UI_PET_0086), 21f, Muted, TextAlignmentOptions.Center);

            const float rowHeight = 84f;
            const float rowStride = 91f;
            const float viewportHeight = 374f;
            Scroll("FourStats", _body, rowX, 262f, rowW, viewportHeight, out var content);
            int count = Selected?.Dimensions.Count ?? 0;
            content.sizeDelta = new Vector2(rowW, Mathf.Max(viewportHeight, count == 0 ? viewportHeight : (count - 1) * rowStride + rowHeight));
            for (int i = 0; i < count; ++i)
            {
                var d = Selected.Dimensions[i];
                var row = new StatRow { Dimension = d };
                _statRows.Add(row);
                var plate = Art("FourStatRow" + i, content, 0f, i * rowStride, rowW, rowHeight, "mail_row_normal").rectTransform;
                Label("FourStatName" + i, plate, 42f, 20f, current - 120f, 44f, d.Name, 28f, RichInk, role: QdaoUiTypographyRole.Heading);
                row.Current = Label("FourStatCurrent" + i, plate, current - 60f, 21f, 120f, 42f, "", 25f, Ink, TextAlignmentOptions.Center);
                row.Minus = ActionButton("Row" + i + "Minus", plate, increment - 104f, 18f, 48f, 48f, "", false,
                    () => Step(d.DimensionId, -1), "step-minus-normal");
                Art("FourStatIncrementField" + i, plate, increment - 44f, 21f, 88f, 42f, "stat_field");
                row.Increment = Label("FourStatIncrement" + i, plate, increment - 44f, 21f, 88f, 42f, "", 24f, Blue, TextAlignmentOptions.Center, role: QdaoUiTypographyRole.Heading);
                row.Plus = ActionButton("Row" + i + "Plus", plate, increment + 56f, 18f, 48f, 48f, "", false,
                    () => Step(d.DimensionId, 1), "step-plus-normal");
                Art("FourStatAfterField" + i, plate, after - 46f, 21f, 92f, 42f, "stat_field");
                row.After = Label("FourStatAfter" + i, plate, after - 46f, 21f, 92f, 42f, "", 24f, RichInk, TextAlignmentOptions.Center, role: QdaoUiTypographyRole.Heading);
                GuildUiArt.Line(plate, "FourStatRule" + i, 4f, rowHeight - 2f, rowW - 8f);
            }
            if (count == 0)
                Label("FourStatsEmpty", content, 20f, 130f, rowW - 40f, 80f,
                    Selected == null ? UiText.Get(UiTextIds.UI_PET_0087) : UiText.Get(UiTextIds.UI_PET_0088), 26f, Muted, TextAlignmentOptions.Center);

            Label("FourStatsHelp", _body, x + 4f, 642f, width - 8f, 28f, UiText.Get(UiTextIds.UI_PET_0089), 19f, Muted);
            _save = ActionButton("Confirm", _body, x + width - 484f, FooterPrimaryY, 252f, FooterPrimaryHeight, UiText.Get(UiTextIds.UI_PET_0090), true, Save, null, 27f);
            _discard = ActionButton("Discard", _body, x + width - 218f, FooterSecondaryY, 218f, FooterSecondaryHeight, UiText.Get(UiTextIds.UI_PET_0091), false,
                () => { if (!CanWrite) return; _draft.Clear(); _message = UiText.Get(UiTextIds.UI_PET_0092); RefreshFields(); }, null, 24f);
        }

        private void Step(uint dimensionId, int delta)
        {
            if (!CanWrite || _page != PetCultivationPage.FourStats || Selected == null) return;
            var dimension = Selected.Dimensions.FirstOrDefault(d => d.DimensionId == dimensionId);
            if (dimension == null) return;
            _draft.TryGetValue(dimensionId, out var current);
            if (delta > 0 && Remaining > 0 && current < uint.MaxValue - dimension.Allocated &&
                (dimension.Cap == 0 || dimension.Allocated + current < dimension.Cap)) _draft[dimensionId] = current + 1;
            if (delta < 0 && current > 0) { if (current == 1) _draft.Remove(dimensionId); else _draft[dimensionId] = current - 1; }
            _message = null; RefreshFields();
        }

        private void Save()
        {
            if (!CanWrite || !HasDraft || Selected == null || _page != PetCultivationPage.FourStats) return;
            var target = new Dictionary<uint, uint>();
            foreach (var d in Selected.Dimensions)
                if (_draft.TryGetValue(d.DimensionId, out var increment)) target[d.DimensionId] = d.Allocated + increment;
            _allocationPending = true; _message = UiText.Get(UiTextIds.UI_PET_0093);
            int attempt = ++_allocationAttempt;
            ulong petId = _selectedPetId;
            _client.Allocate(petId, target, (success, response) =>
            {
                if (_disposed || attempt != _allocationAttempt) return;
                _allocationPending = false;
                var returnedPet = response?.Pets.FirstOrDefault(p => p.PetId == petId);
                bool reached = success && returnedPet != null && target.All(pair =>
                    returnedPet.Dimensions.Any(d => d.DimensionId == pair.Key && d.Allocated >= pair.Value));
                var authoritative = response ?? _deferredList ?? _client.Pets;
                _deferredList = null;
                if (reached) { _draft.Clear(); _message = UiText.Get(UiTextIds.UI_PET_0094); }
                else if (success) _message = UiText.Get(UiTextIds.UI_PET_0095);
                if (authoritative != null) ApplyList(authoritative);
                RefreshFields();
            });
            RefreshFields();
        }

        private void RefreshFields()
        {
            if (_remaining != null) _remaining.text = Selected == null ? UiText.Get(UiTextIds.UI_PET_0083) : UiText.Get(UiTextIds.UI_PET_0096) + Remaining;
            if (_budget != null) _budget.text = Selected == null ? UiText.Get(UiTextIds.UI_PET_0097) : UiText.Format(UiTextIds.UI_PET_0098,Selected.RemainingPoints,DraftCount);
            foreach (var row in _statRows)
            {
                _draft.TryGetValue(row.Dimension.DimensionId, out var increment);
                ulong after = (ulong)row.Dimension.Allocated + increment;
                row.Current.text = row.Dimension.Allocated.ToString(); row.Increment.text = increment == 0 ? "0" : "+" + increment; row.After.text = after.ToString();
                row.Minus.interactable = CanWrite && increment > 0;
                row.Plus.interactable = CanWrite && Remaining > 0 && after < uint.MaxValue && (row.Dimension.Cap == 0 || after < row.Dimension.Cap);
            }
            if (_save != null)
            {
                bool saveReady = _page == PetCultivationPage.FourStats && CanWrite && _draft.Count != 0;
                _save.interactable = saveReady;
                if (_page == PetCultivationPage.FourStats) SyncSaveButtonStyle(_save, saveReady);
            }
            if (_discard != null) _discard.interactable = _page == PetCultivationPage.FourStats && CanWrite && _draft.Count != 0;
            if (_more != null) _more.interactable = !BattleLocked;
            if (_ascendEntry != null) _ascendEntry.interactable = HasNextTier(Selected);
            RefreshAscendDialogButtons();
            var skillEntry = SkillState?.Snapshot?.Find(_selectedSkillId);
            bool canLearn = !BattleLocked && SkillBookViewState.CanUpgrade(SkillState, skillEntry);
            if (_skillUpgrade != null)
            {
                _skillUpgrade.interactable = canLearn;
                SyncSaveButtonStyle(_skillUpgrade, canLearn);
            }
            if (_skillUpgradeTen != null) _skillUpgradeTen.interactable = canLearn;
            if (_status != null) _status.text = BattleLocked ? (HasDraft ?
                UiText.Get(UiTextIds.UI_PET_0099) : UiText.Get(UiTextIds.UI_PET_0100)) :
                _client?.IsReady != true ? UiText.Get(UiTextIds.UI_PET_0101) : _message ??
                (_page == PetCultivationPage.EntryPoints && EntryState == null ? UiText.Get(UiTextIds.UI_PET_0102) : "");
            RefreshEntryFields();
        }

        private void BuildUnavailableEntries(float x, float width)
        {
            Label("EntryPointsTitle", _body, x + 16f, 172f, 130f, 40f, UiText.Get(UiTextIds.UI_PET_0050), 30f, Green, role: QdaoUiTypographyRole.Heading);
            GuildUiArt.Line(_body, "EntryHeadingRule", x + 144f, 192f, 112f);
            Label("EntryPointsBudget", _body, x + 260f, 176f, width - 264f, 34f, UiText.Get(UiTextIds.UI_PET_0103),
                21f, RichInk, TextAlignmentOptions.MidlineRight);

            string[] categories = { UiText.Get(UiTextIds.UI_BATTLE_0091), UiText.Get(UiTextIds.GAME_BATTLE_0166), UiText.Get(UiTextIds.UI_BATTLE_0176), UiText.Get(UiTextIds.GAME_BATTLE_0167) };
            BuildInlineFilterBar("EntryFilter", x, 224f, width, categories, _entryCategory, idx => { _entryCategory = idx; Render(); });

            float rowW = width, current = rowW * .39f, adjust = rowW * .60f, detail = rowW * .88f;
            Art("EntryTableHeader", _body, x, 266f, rowW, 38f, "guild_table_header");
            Label("EntryDirectionHeader", _body, x + 64f, 266f, 240f, 38f, UiText.Get(UiTextIds.UI_PET_0104), 20f, Muted);
            Label("EntryCurrentHeader", _body, x + current - 80f, 266f, 160f, 38f, UiText.Get(UiTextIds.UI_PET_0084), 20f, Muted, TextAlignmentOptions.Center);
            Label("EntryDraftHeader", _body, x + adjust - 80f, 266f, 160f, 38f, UiText.Get(UiTextIds.UI_PET_0086), 20f, Muted, TextAlignmentOptions.Center);
            Label("EntryBenefitHeader", _body, x + detail - 70f, 266f, 140f, 38f, UiText.Get(UiTextIds.UI_GAMEPLAY_0384), 20f, Muted, TextAlignmentOptions.Center);

            string[] names = { UiText.Get(UiTextIds.UI_PET_0105), UiText.Get(UiTextIds.UI_PET_0106), UiText.Get(UiTextIds.UI_PET_0107), UiText.Get(UiTextIds.UI_PET_0108), UiText.Get(UiTextIds.UI_PET_0109), UiText.Get(UiTextIds.UI_PET_0110) };
            string[] icons = { "physical", "magic", "seal", "confusion", "healing", "shield" };
            int visible = 0;
            for (int i = 0; i < names.Length; ++i)
            {
                if (_entryCategory != 0 && i / 2 + 1 != _entryCategory) continue;
                var row = Art("EntryRow" + i, _body, x, 308f + visible++ * 56f, rowW, 54f, "mail_row_normal").rectTransform;
                CreateCircularEntryIcon(row, "EntryIcon" + i, 12f, 6f, 42f, "row_" + icons[i]);
                Label("EntryName" + i, row, 64f, 8f, current - 124f, 38f, names[i], 22f, RichInk);
                Label("EntryCurrent" + i, row, current - 44f, 8f, 88f, 38f, "—", 21f, Ink, TextAlignmentOptions.Center);
                ActionButton("EntryMinus" + i, row, adjust - 96f, 7f, 40f, 40f, "", false, null, "step-minus-disabled").interactable = false;
                Art("EntryField" + i, row, adjust - 48f, 9f, 74f, 36f, "stat_field");
                Label("EntryValue" + i, row, adjust - 48f, 9f, 74f, 36f, "—", 20f, Ink, TextAlignmentOptions.Center);
                ActionButton("EntryPlus" + i, row, adjust + 34f, 7f, 40f, 40f, "", false, null, "step-plus-disabled").interactable = false;
                ActionButton("EntryDetail" + i, row, rowW - 88f, 10f, 78f, 34f, UiText.Get(UiTextIds.UI_BATTLE_0138), false,
                    () => { _message = UiText.Get(UiTextIds.UI_PET_0111); RefreshFields(); }, "stat_field", 18f, autoSize: false);
                GuildUiArt.Line(row, "EntryRowRule" + i, 4f, 52f, rowW - 8f);
            }

            Label("EntryHelp", _body, x + 4f, 714f, width - 500f, 34f, UiText.Get(UiTextIds.UI_PET_0112), 18f, Muted);
            _save = ActionButton("EntrySave", _body, x + width - 484f, FooterPrimaryY, 252f, FooterPrimaryHeight, UiText.Get(UiTextIds.UI_PET_0113), true, null, null, 26f);
            _save.interactable = false;
            SyncSaveButtonStyle(_save, false);
            _discard = ActionButton("EntryRestore", _body, x + width - 218f, FooterSecondaryY, 218f, FooterSecondaryHeight, UiText.Get(UiTextIds.UI_PET_0091), false, null, null, 23f);
            _discard.interactable = false;
        }

        private void BuildAttributes(float x, float width)
        {
            var pet = Selected;
            Label("PetOverviewTitle", _body, x + 16f, 172f, 260f, 40f, pet?.DisplayName ?? UiText.Get(UiTextIds.UI_PET_0114), 32f, Green, role: QdaoUiTypographyRole.Heading);
            GuildUiArt.Line(_body, "PetOverviewHeadingRule", x + 206f, 192f, width - 212f);
            var d = pet?.Derived;
            string[] names = { UiText.Get(UiTextIds.UI_ATTRIBUTE_0096), UiText.Get(UiTextIds.UI_ATTRIBUTE_0097), UiText.Get(UiTextIds.UI_ATTRIBUTE_0098), UiText.Get(UiTextIds.UI_ATTRIBUTE_0099), UiText.Get(UiTextIds.UI_ATTRIBUTE_0100), UiText.Get(UiTextIds.UI_ATTRIBUTE_0101) };
            string[] values = d == null ? Enumerable.Repeat("—", 6).ToArray() : new[] {
                $"{d.Health}/{d.MaxHealth}", $"{d.Mana}/{d.MaxMana}", d.PhysicalAttack.ToString(), d.MagicAttack.ToString(), d.Defense.ToString(), d.Speed.ToString() };
            for (int i = 0; i < names.Length; i++)
            {
                var row = Art("PetOverview" + i, _body, x, 224f + i * 62f, width, 58f, "mail_row_normal").rectTransform;
                Label("PetOverviewLabel" + i, row, 32f, 10f, 240f, 38f, names[i], 25f, RichInk, role: QdaoUiTypographyRole.Heading);
                Label("PetOverviewValue" + i, row, width - 380f, 10f, 348f, 38f, values[i], 25f, Ink, TextAlignmentOptions.MidlineRight);
                GuildUiArt.Line(row, "PetOverviewRule" + i, 4f, 56f, width - 8f);
            }
            bool isMaxTier = pet?.CultivationTier >= 5;
            bool primaryAscend = pet?.NextTier?.CanAscend == true;
            float buttonWidth = isMaxTier ? 410f : 268f;
            Label("PetOverviewGrowth", _body, x + 8f, 608f, width - 16f, 32f,
                pet == null ? UiText.Get(UiTextIds.UI_PET_0115) : UiText.Format(UiTextIds.UI_PET_0116,pet.Level,pet.Growth / 100f,(string.IsNullOrEmpty(pet.CultivationTierName) ? "—" : pet.CultivationTierName)),
                22f, RichInk, role: QdaoUiTypographyRole.Heading);
            if (pet != null)
            {
                bool hasNextTier = HasNextTier(pet);
                string tierHint = hasNextTier
                    ? UiText.Format(UiTextIds.UI_PET_0117,pet.NextTier.NextTierName,pet.NextTier.MinPetLevel)
                    : isMaxTier ? UiText.Get(UiTextIds.UI_PET_0118) : UiText.Get(UiTextIds.UI_PET_0119);
                Label("PetOverviewTierHint", _body, x + 8f, 642f, width - 16f, 28f, tierHint, 20f, Green);
                var btn = ActionButton("PetOverviewAscend", _body, x + width - buttonWidth,
                    primaryAscend ? FooterPrimaryY : FooterSecondaryY, buttonWidth, primaryAscend ? FooterPrimaryHeight : FooterSecondaryHeight,
                    isMaxTier ? MaxTierLabel : UiText.Get(UiTextIds.UI_PET_0023), primaryAscend, OpenAscendDialog, null, 26f);
                btn.interactable = hasNextTier;
            }
        }

        private static Sprite Portrait(PetInfo pet)
        {
            if (pet != null && !string.IsNullOrEmpty(pet.CosmeticArtKey))
            {
                var cosmetic = QdaoPetCatalog.LoadPortrait(pet.CosmeticArtKey);
                if (cosmetic != null) return cosmetic;
            }
            var entry = QdaoPetCatalog.Resolve(pet.PetTableId, pet.ModelId);
            return QdaoPetCatalog.LoadPortrait(entry?.id) ?? CharacterPetArt.Get("round_badge_taiji");
        }

        /// <summary>清爽国风轻下划线筛选条：取代被压扁的厚金框按钮，恢复宣纸呼吸感。</summary>
        private void BuildInlineFilterBar(string prefix, float x, float y, float width, string[] labels, int activeIndex, Action<int> onSelect)
        {
            const float h = 34f;
            GuildUiArt.Line(_body, prefix + "BaseRule", x, y + h - 1f, width, 1.5f);
            float tabW = Mathf.Min(136f, width / labels.Length);
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                bool active = i == activeIndex;
                var plate = Rect(prefix + i + "Plate", _body, x + i * tabW, y, tabW, h);
                var hit = plate.gameObject.AddComponent<Image>();
                hit.color = active ? new Color(0.84f, 0.90f, 0.85f, 0.55f) : new Color(1f, 1f, 1f, 0.001f);
                hit.raycastTarget = true;
                var btn = plate.gameObject.AddComponent<Button>();
                btn.targetGraphic = hit;
                btn.onClick.AddListener(() => onSelect(idx));
                Label(prefix + i + "Text", plate, 6f, 0f, tabW - 12f, h - 3f, labels[i], active ? 22f : 21f,
                    active ? Green : Muted, TextAlignmentOptions.Center,
                    role: active ? QdaoUiTypographyRole.Heading : QdaoUiTypographyRole.Body);
                if (active)
                {
                    var indicator = GuildUiArt.Line(plate, prefix + i + "ActiveRule", 18f, h - 3f, tabW - 36f, 3f);
                    indicator.color = FilterActiveRule;
                }
            }
        }

        /// <summary>将暗底方条目/技能图或立绘裁成圆形并套手绘金圈，彻底消除贴在宣纸上的黑方块突兀感。</summary>
        private static void CreateCircularEntryIcon(UnityEngine.Transform parent, string name, float x, float y, float size, string key)
            => CreateCircularMedallion(parent, name, x, y, size, CharacterPetArt.Get(key) ?? CharacterPetArt.Get("round_badge_taiji"));

        private static void CreateCircularMedallion(UnityEngine.Transform parent, string name, float x, float y, float size,
            Sprite sprite, string ringKey = "portrait_frame")
        {
            float pad = Mathf.Max(3f, Mathf.Round(size * 0.07f));
            float inner = size - pad * 2f;
            var maskImg = QdaoUguiFactory.CreateImage(name + "Mask", parent, x + pad, y + pad, inner, inner,
                QdaoUguiTheme.RequireSprite(QdaoUguiTheme.StatusDotSpritePath));
            maskImg.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var art = QdaoUguiFactory.CreateImage(name, maskImg.transform, -2f, -2f, inner + 4f, inner + 4f, sprite);
            art.preserveAspect = true;
            art.enabled = sprite != null;
            var ring = Art(name + "Ring", parent, x, y, size, size, ringKey);
            ring.preserveAspect = true;
        }

        /// <summary>主保存钮仅在真正有可提交草稿时呈现深玉绿主焦点；不可点时退回柔和次级宣纸底板，不抢主焦点。</summary>
        private static void SyncSaveButtonStyle(Button button, bool ready)
        {
            if (button == null) return;
            var img = button.targetGraphic as Image;
            if (img != null)
            {
                var sprite = QdaoTeamWindowShell.LoadCommon(ready ? "win_btn_primary" : "win_btn_secondary")
                    ?? Resources.Load<Sprite>(GuildUiArt.FidelityRoot + (ready ? "guild_button_primary" : "guild_button_secondary"));
                if (sprite != null)
                {
                    img.sprite = sprite;
                    img.type = sprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
                    QdaoTeamWindowShell.AttachContactShadow(img, -2.5f, ready ? 0.22f : 0.14f, jadeShadow: ready);
                }
            }
            float targetH = ready ? FooterPrimaryHeight : FooterSecondaryHeight;
            var rect = (RectTransform)button.transform;
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, -(ready ? FooterPrimaryY : FooterSecondaryY));
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, targetH);
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.rectTransform.sizeDelta = new Vector2(label.rectTransform.sizeDelta.x, Mathf.Max(20f, targetH - 4f));
                label.color = ready ? Cream : Muted;
                QdaoUguiTheme.ApplyTypography(label, ready ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Body);
            }
        }

        private static RectTransform Rect(string name, UnityEngine.Transform parent, float x, float y, float w, float h)
            => QdaoUguiFactory.CreateRect(name, parent, x, y, w, h);

        private static Image Art(string name, UnityEngine.Transform parent, float x, float y, float w, float h, string key, bool raycast = false)
        {
            string teamKey = key switch
            {
                "window_frame" or "guild_empty_shell" => "win_frame_9slice",
                "title_plate" => "win_title_plaque",
                "close_tassel" => "win_close_tassel",
                "close-jade" or "guild_close" => "win_close_btn",
                "button_primary" or "guild_button_primary" or "mail_tab_selected" or "guild_tab_selected" => "win_btn_primary",
                "button_secondary" or "guild_button_secondary" or "mail_tab_normal" or "guild_tab_normal" => "win_btn_secondary",
                "mail_row_normal" or "guild_row_normal" or "guild_announcement" or "guild_table_header" or "application_card" => "win_card_9slice",
                "pet_card_selected" or "guild_row_self" => "win_card_selected_9slice",
                _ => null,
            };
            Sprite sprite = teamKey != null ? QdaoTeamWindowShell.LoadCommon(teamKey) : null;
            if (sprite == null)
            {
                string guildKey = key switch
                {
                    "button_primary" => "guild_button_primary",
                    "button_secondary" => "guild_button_secondary",
                    "mail_tab_selected" => "guild_tab_selected",
                    "mail_tab_normal" => "guild_tab_normal",
                    "mail_row_normal" => "guild_row_normal",
                    "pet_card_selected" => "guild_row_self",
                    "close-jade" => "guild_close",
                    _ when key != null && key.StartsWith("guild_", StringComparison.Ordinal) => key,
                    _ => null,
                };
                sprite = guildKey == null ? null : Resources.Load<Sprite>(GuildUiArt.FidelityRoot + guildKey);
            }
            var image = QdaoUguiFactory.CreateImage(name, parent, x, y, w, h, sprite ?? CharacterPetArt.Get(key), raycast);
            if (key == "shell-close-hit") image.color = Color.clear;
            image.type = image.sprite != null && image.sprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
            image.pixelsPerUnitMultiplier = 1f;
            if (key == "close-jade" || key == "guild_close" || key == "close_tassel") image.preserveAspect = true;
            if (teamKey != null && sprite != null && key != "shell-close-hit" && key != "close_tassel")
            {
                bool isFrame = teamKey == "win_frame_9slice";
                bool jadeShadow = isFrame || teamKey == "win_title_plaque" || teamKey == "win_close_btn" ||
                    teamKey == "win_btn_primary" || teamKey == "win_card_selected_9slice";
                QdaoTeamWindowShell.AttachContactShadow(image, isFrame ? -6f : -2.5f, isFrame ? 0.24f : (jadeShadow ? 0.20f : 0.14f), jadeShadow);
            }
            return image;
        }

        private static TMP_Text Label(string name, UnityEngine.Transform parent, float x, float y, float w, float h, string value,
            float size, Color color, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft,
            bool wrap = false, bool autoSize = false, float minSize = 15f,
            QdaoUiTypographyRole role = QdaoUiTypographyRole.Body)
        {
            var text = QdaoUguiFactory.CreateText(name, parent, x, y, w, h, value ?? "", size, color, alignment);
            QdaoUguiTheme.ApplyTypography(text, role);
            text.richText = false;
            text.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            text.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            if (autoSize)
            {
                text.enableAutoSizing = true;
                text.fontSizeMin = Mathf.Min(minSize, size);
                text.fontSizeMax = size;
            }
            text.raycastTarget = false;
            return text;
        }

        private static Button ActionButton(string name, UnityEngine.Transform parent, float x, float y, float w, float h,
            string text, bool primary, Action clicked, string key = null, float fontSize = 24f, bool autoSize = true)
        {
            var art = Art(name + "Plate", parent, x, y, w, h, key ?? (primary ? "button_primary" : "button_secondary"), true);
            var button = art.gameObject.AddComponent<Button>();
            button.targetGraphic = art;
            var colors = button.colors;
            colors.highlightedColor = new Color(1f, .98f, .86f);
            colors.pressedColor = new Color(.86f, .93f, .88f);
            // 柔和玉雾禁用色，避免把深玉绿主钮和金框次钮压成脏灰黑块
            colors.disabledColor = primary ? new Color(0.82f, 0.88f, 0.84f, 0.88f) : new Color(0.90f, 0.89f, 0.85f, 0.78f);
            button.colors = colors;
            if (key == "step-plus-normal" || key == "step-minus-normal")
            {
                string stem = key.Substring(0, key.Length - "normal".Length);
                button.transition = Selectable.Transition.SpriteSwap;
                button.spriteState = new SpriteState
                {
                    highlightedSprite = CharacterPetArt.Get(stem + "focus"),
                    selectedSprite = CharacterPetArt.Get(stem + "focus"),
                    pressedSprite = CharacterPetArt.Get(stem + "pressed"),
                    disabledSprite = CharacterPetArt.Get(stem + "disabled"),
                };
            }
            if (clicked != null) button.onClick.AddListener(() => clicked());
            if (!string.IsNullOrEmpty(text))
            {
                bool ornatePrimary = primary && (key == null || key == "button_primary" || key == "guild_button_primary");
                float padX = ornatePrimary ? (w >= 210f ? 36f : 28f) : w >= 160f ? 18f : w >= 100f ? 12f : 6f;
                Label(name + "Text", art.rectTransform, padX, 2f, Mathf.Max(20f, w - padX * 2f), Mathf.Max(20f, h - 4f),
                    text, fontSize, primary ? Cream : RichInk, TextAlignmentOptions.Center,
                    wrap: false, autoSize: autoSize, minSize: Mathf.Max(14f, fontSize - 7f),
                    role: primary ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            }
            return button;
        }

        private static ScrollRect Scroll(string name, UnityEngine.Transform parent, float x, float y, float w, float h, out RectTransform content)
        {
            var viewport = Rect(name + "Viewport", parent, x, y, w, h);
            var hit = viewport.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            content = Rect(name + "Content", viewport, 0f, 0f, w, h);
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 45f;
            return scroll;
        }

        private static void DestroyUi(GameObject go)
        {
            go.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(go);
            else UnityEngine.Object.DestroyImmediate(go);
        }

        public void Dispose()
        {
            _disposed = true;
            if (_client != null) { _client.OnList -= ApplyList; _client.OnBusyChanged -= BusyChanged; _client.OnError -= Error; }
            if (_skills != null) _skills.Changed -= SkillsChanged;
            DestroyUi(_root.gameObject);
        }
    }
}
