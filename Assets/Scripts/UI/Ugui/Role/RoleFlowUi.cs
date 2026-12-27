using System.Collections;
using System.Collections.Generic;
using MmorpgClient.Core;
using MmorpgClient.Game;
using MmorpgClient.Game.Role;
using MmorpgClient.World;
using MmorpgClient.UI.Ugui.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Role
{
    /// <summary>
    /// Native character selection and creation over the painted sanctuary.
    /// The PlayerChooser coroutine remains the only hand-off to EnterGame;
    /// choosing a card previews the real account role before the enter action.
    /// </summary>
    public sealed partial class RoleFlowUi : MonoBehaviour
    {
        public static RoleFlowUi Instance { get; private set; }

        // These ids are accepted by the server's Class table.
        private static readonly UiLocalizationCache<(uint id, string name, string desc)[]> __ClassesLocCache = new UiLocalizationCache<(uint id, string name, string desc)[]>(() => new (uint id, string name, string desc)[] {
            (1u, UiText.Get(UiTextIds.GAME_BATTLE_0131), UiText.Get(UiTextIds.UI_ROLE_0001)),
            (2u, UiText.Get(UiTextIds.GAME_BATTLE_0132), UiText.Get(UiTextIds.UI_ROLE_0002)),
            (3u, UiText.Get(UiTextIds.GAME_BATTLE_0133), UiText.Get(UiTextIds.UI_ROLE_0003)),
            (4u, UiText.Get(UiTextIds.GAME_BATTLE_0134), UiText.Get(UiTextIds.UI_ROLE_0004)),
        });
        private static (uint id, string name, string desc)[] Classes => __ClassesLocCache.Value;
        private static readonly string[] ClassBadges =
        {
            "round_badge_sword", "round_badge_water", "round_badge_furnace", "round_badge_mountain",
        };

        private const int MaxRows = 5;
        private static readonly Color Ink = QdaoUguiTheme.Html("#244C3E");
        private static readonly Color Wood = QdaoUguiTheme.Html("#735433");
        private static readonly Color Gold = QdaoUguiTheme.Html("#C59645");
        private static readonly Color Ivory = QdaoUguiTheme.Html("#FFF7DE");

        private sealed class RoleCard
        {
            public Image Plate;
            public TMP_Text Name;
            public TMP_Text Detail;
            public Image Check;
            public Button Button;
            public ulong PlayerId;
        }

        private GameObject _canvasGo;
        private RectTransform _designRoot;
        private TMP_Text _title;
        private TMP_Text _listHint;
        private TMP_Text _previewTitle;
        private TMP_Text _classValue;
        private TMP_Text _genderValue;
        private TMP_Text _zoneValue;
        private TMP_Text _identityValue;
        private TMP_Text _identityLabel;
        private TMP_Text _directionValue;
        private TMP_Text _previewHint;
        private Image _hero;
        private Image _classBadge;

        private RectTransform _selectRoot;
        private RectTransform _rowContainer;
        private readonly List<RoleCard> _roleCards = new();
        private UiTextButton _gotoCreateButton;
        private UiTextButton _enterButton;
        private float _roleCardHeight;
        private ScrollRect _roleScroll;
        private Image _exactSelectionTitle, _exactSelectionSeal;
        private RectTransform _selectExtraDetails;
        private TMP_Text _levelValue;
        private static float RoleRowY(int index) => index == 0 ? 0 : index == 1 ? 248 : 488 + (index - 2) * 244;

        private RectTransform _createRoot;
        private readonly List<UiTextButton> _classButtons = new();
        private UiTextButton _maleButton;
        private UiTextButton _femaleButton;
        private UiTextButton _createBackButton;
        private UiTextButton _confirmCreateButton;
        private readonly List<QdaoCharacterCatalog.Definition> _appearanceChoices = new();
        private int _appearanceChoice; // Zero keeps the existing profession/gender default.
        private bool _hasAppearanceSelection; // An explicit zero must survive reopening and server rejection.
        private string _pickedAppearanceId;
        private int _appearanceResourceRevision = -1;
        private float _appearanceRetryAt;
        private bool _creationResourcesReady;
        // 所选人物可以新建、只是资源还没就绪：只有这种情况值得定时重试。
        private bool _creationAwaitingResources;
        private string _creationResourceHint;
        private UiTextButton _previousAppearanceButton;
        private UiTextButton _nextAppearanceButton;
        private System.Func<QdaoCharacterCatalog.Definition, QdaoCharacterCatalog.Appearance> _appearanceResolver
            = entry => entry?.ResolveCreationAppearance();
        // The creation window owns at most the current and its two adjacent portraits.
        // Ordinary selection cards retain their shared portrait lifetime.
        private System.Func<string, Sprite> _portraitResolver;
        private System.Func<string, QdaoCharacterCatalog.CreationPortraitLease> _creationPortraitAcquire;
        // 邻居头像的异步预取：参数是人物身份和“纹理已在内存”的回调。null = 按取法自动选（见 PrefetchCreationPortrait），测试可替换。
        private System.Action<string, System.Action> _creationPortraitPrefetch;
        // 正在异步读取的身份：同一身份同时只发一个读取，读完移除。
        private readonly HashSet<string> _creationPortraitPrefetching = new(System.StringComparer.Ordinal);
        private CreationPortraitWindow _creationPortraitWindow;
        private Coroutine _creationPortraitPreload;
        private int _creationPortraitGeneration;
        public int CachedCreationPortraitCount => _creationPortraitWindow?.Count ?? 0;
        public IReadOnlyCollection<string> CachedCreationPortraitIds
            => _creationPortraitWindow?.CachedIds ?? System.Array.Empty<string>();
        /// <summary>登录期间的候选预解析已走完（或因进了创角页而提前结束）。</summary>
        public bool CreationChoicesPrewarmed { get; private set; }
        private TMP_Text _appearanceLabel;
        private TMP_Text _appearanceDetails;

        // 角色名(服务端 docs/design/guild-phase2/03-names.md §3.22)。输入框与"随机"挂在 _createRoot 下,
        // 选角模式下同一位置是只读的"角色名"行(挂在 _selectRoot 下),两者随模式自动显隐。
        private static string DefaultCreateHint => UiText.Get(UiTextIds.UI_ROLE_0005);
        private TMP_InputField _nameInput;
        private TMP_Text _roleNameValue;
        private bool _nameWasFocused;
        // 随机名只是帮玩家想个名字,不需要不可预测;唯一性由服务端名字注册表保证(撞名回 kRoleNameTaken)。
        private readonly System.Random _rng = new System.Random();

        private uint _zoneId;
        private IReadOnlyList<AccountSimplePlayer> _players;
        private bool _resolved;
        private bool _creating;
        private GameClient.PlayerChoice _result;
        private uint _pickedClassId = 1;
        private uint _pickedGender = 1;
        private ulong _selectedPlayerId;

        public static RoleFlowUi Attach(AppBootstrap app)
        {
            if (Instance == null)
            {
                var go = new GameObject("[RoleUi]");
                DontDestroyOnLoad(go);
                Instance = go.AddComponent<RoleFlowUi>();
                Instance.BuildCanvas();
                Instance.StartCoroutine(Instance.PrewarmCreationChoices());
            }
            if (app != null && app.GameClient != null)
                app.GameClient.PlayerChooser = Instance.Choose;
            return Instance;
        }

        /// <summary>
        /// 登录、选服期间每帧解析一位可新建人物的元数据（读清单、核对索引，不加载纹理），
        /// 第一次进创角页时候选刷新只剩命中缓存的读取。进了创角页就停，剩下的由开页自己解析。
        /// </summary>
        private IEnumerator PrewarmCreationChoices()
        {
            foreach (var entry in QdaoCharacterCatalog.CreationOriginalAll)
            {
                yield return null;
                if (_creating) break;
                _appearanceResolver(entry);
            }
            CreationChoicesPrewarmed = true;
        }

        private IEnumerator Choose(uint zoneId, IReadOnlyList<AccountSimplePlayer> players,
                                   GameClient.PlayerChoice choice)
        {
            _zoneId = zoneId;
            _players = players ?? new List<AccountSimplePlayer>();
            _resolved = false;
            _result = choice;
            _selectedPlayerId = 0;
            _nameWasFocused = false;
            _canvasGo.SetActive(true);
            if (choice != null && !string.IsNullOrEmpty(choice.RejectHint) && _players.Count < MaxRows)
            {
                // 上一次建角被服务端退回(名字不合规 / 重名 / 敏感词 / 服务端繁忙):直接回到建角页,
                // 职业、性别、外观、名字原样保留,提示行显示退回原因(ShowCreateMode 读 RejectHint)。
                RestoreRejectedCreation(choice);
                ShowCreateMode();
            }
            else
            {
                _pickedClassId = Classes[0].id;
                _pickedGender = 1;
                _appearanceChoice = 0;
                _pickedAppearanceId = string.Empty;
                _hasAppearanceSelection = false;
                // 建角必填名字:先填一个随机建议,玩家可改可清空;清空后点创建会被本地预检拦下("请输入角色名")。
                SetNameWithoutNotify(RoleNameRules.RandomName(_rng));
                if (_players.Count > 0) ShowSelectMode();
                else ShowCreateMode();
            }
            // 上一次进场被服务端以「进场失败」退回、连接还在(GameClient 把同一个 choice 再交回来):提示行显示原因,
            // 玩家可以重进同一角色,也可以换角或建角(换角由 GameClient 先 LeaveGame)。显示过就清掉,下一轮不再冒出来。
            if (choice != null && !string.IsNullOrEmpty(choice.EnterRejectHint))
            {
                SetPreviewHint(choice.EnterRejectHint, true);
                choice.EnterRejectHint = null;
            }
            while (!_resolved) yield return null;
            ClearCreationPortraitWindow();
            _canvasGo.SetActive(false);
        }

        private void RestoreRejectedCreation(GameClient.PlayerChoice choice)
        {
            if (choice.ClassId != 0) _pickedClassId = choice.ClassId;
            if (choice.Gender != 0) _pickedGender = choice.Gender;
            // 外观按 id 找回:紧接着的 ShowCreateMode 重建候选时按这个 id 定位它在环里的位置(见 RefreshAppearanceChoices),
            // 这里不再先重建一遍;暂不可用的身份仍保留并提示,不得悄悄改成职业默认。
            _hasAppearanceSelection = true;
            _pickedAppearanceId = choice.AppearanceId ?? string.Empty;
            SetNameWithoutNotify(choice.Name);
        }

        private void ResolveSelect(ulong playerId)
        {
            if (_resolved || _result == null || playerId == 0) return;
            _result.SelectedPlayerId = playerId;
            _result.CreateNew = false;
            _result.Cancelled = false;
            _resolved = true;
        }

        private void ResolveCreate()
        {
            if (_resolved || _result == null || (_players != null && _players.Count >= MaxRows)) return;
            // Recheck at the real submission boundary, including direct button callbacks.
            // A visible empty preview must never silently create a different default body.
            if (!RefreshCreateHighlights()) return;
            // 名字先在本地预检(归一化、结构上限、字符集,与服务端 playername 同一套规则);
            // 字数上下限、重名、敏感词只有服务端能判,以它回的 tip 为准(GameClient 会带着 RejectHint 退回本页)。
            if (!RoleNameRules.TryNormalize(_nameInput != null ? _nameInput.text : string.Empty,
                    out var roleName, out var nameError))
            {
                SetPreviewHint(nameError, true);
                return;
            }
            // 缺字只能在客户端查:同一套字体下别的玩家也显示不了这个名字。动态字体会顺带从源字体补字进图集,
            // 并查后备字体,只有真画不出来才拦。
            var font = _nameInput != null && _nameInput.textComponent != null ? _nameInput.textComponent.font : null;
            if (font != null && !font.HasCharacters(roleName, out uint[] _, true, true))
            {
                SetPreviewHint(UiText.Get(UiTextIds.UI_ROLE_0006), true);
                return;
            }
            // Imports can change while this screen is open; never submit a vanished candidate.
            string appearanceId = PickedAppearanceId;
            var resolvedId = QdaoCharacterCatalog.ResolveRole(_pickedClassId, _pickedGender, appearanceId);
            if (!QdaoCharacterCatalog.IsCreatableAppearance(resolvedId) ||
                _appearanceResolver(QdaoCharacterCatalog.Find(resolvedId)) == null)
            {
                SetPreviewHint(UiText.Get(UiTextIds.UI_ROLE_0007), true);
                return;
            }
            _result.CreateNew = true;
            _result.ClassId = _pickedClassId;
            _result.Gender = _pickedGender;
            _result.AppearanceId = appearanceId;
            _result.Name = roleName;
            _result.RejectHint = null;
            _result.Cancelled = false;
            _resolved = true;
        }

        private void ResolveCancel()
        {
            if (_resolved || _result == null) return;
            _result.Cancelled = true;
            _resolved = true;
        }

        private void Update()
        {
            if (_canvasGo == null || !_canvasGo.activeInHierarchy || _resolved)
            {
                if (_creationPortraitPreload != null || _creationPortraitWindow?.Count > 0)
                    ClearCreationPortraitWindow();
                return;
            }
            // Import completion normally advances the revision. A bounded retry also
            // covers a portrait becoming loadable without another import notification.
            // 不可新建的人物（如玄霄的职业默认外观）由代码决定，等多久都不会变，不做定时重试。
            if (_creating && (_appearanceResourceRevision != QdaoCharacterCatalog.ResourceRevision ||
                _creationResourcesReady && (_creationPortraitWindow == null || _creationPortraitWindow.Count == 0) ||
                _creationAwaitingResources && Time.unscaledTime >= _appearanceRetryAt))
            {
                RefreshAppearanceChoices();
                RefreshCreateHighlights();
            }
            // 正在输入角色名时 Esc 归输入框(取消编辑),不能顺带把整页退回选服。输入框可能在本帧先处理了 Esc
            // 并失焦(EventSystem 与本组件的 Update 先后不定),所以上一帧还在输入也算。
            bool typing = _nameInput != null && _nameInput.isFocused;
            bool wasTyping = _nameWasFocused;
            _nameWasFocused = typing;
            if (typing || wasTyping) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_creating && _players != null && _players.Count > 0) ShowSelectMode();
                else ResolveCancel();
            }
        }

        private void OnDestroy()
        {
            ClearCreationPortraitWindow();
            if (Instance == this) Instance = null;
        }

        private void OnDisable() => ClearCreationPortraitWindow();

        private void ShowSelectMode()
        {
            ClearCreationPortraitWindow();
            _creating = false;
            _title.text = UiText.Get(UiTextIds.UI_ROLE_0008);
            _title.gameObject.SetActive(true);_exactSelectionTitle.gameObject.SetActive(true);_exactSelectionSeal.gameObject.SetActive(true);
            ApplySelectionDetails();
            _listHint.text = string.Empty;
            _createRoot.gameObject.SetActive(false);
            _selectRoot.gameObject.SetActive(true);
            RebuildRows();
            bool canCreate = _players.Count < MaxRows;
            _gotoCreateButton.SetVisible(canCreate);
            if (!canCreate) _listHint.text = UiText.Get(UiTextIds.UI_ROLE_0009);
            SetPreviewHint(string.Empty, false);
            // 离开建角页即清掉上次的退回原因,免得玩家改选已有角色后再进建角页还看到旧提示
            if (_result != null) _result.RejectHint = null;
        }

        private void ShowCreateMode()
        {
            if (_players != null && _players.Count >= MaxRows) return;
            using var profile = CreationPortraitProfiling.Open.Auto();
            _creating = true;
            _title.text = UiText.Get(UiTextIds.UI_ROLE_0010);
            _title.gameObject.SetActive(true);_exactSelectionTitle.gameObject.SetActive(false);_exactSelectionSeal.gameObject.SetActive(false);
            ApplyCreationDetails();
            _listHint.text = UiText.Get(UiTextIds.UI_ROLE_0011);
            _selectRoot.gameObject.SetActive(false);
            _createRoot.gameObject.SetActive(true);
            _createBackButton.SetText(_players != null && _players.Count > 0 ? UiText.Get(UiTextIds.UI_ROLE_0012) : UiText.Get(UiTextIds.UI_ROLE_0013));
            string rejectHint = _result?.RejectHint;
            if (!string.IsNullOrEmpty(rejectHint)) SetPreviewHint(rejectHint, true);
            else RefreshNameHint();
            RefreshAppearanceChoices();
            RefreshCreateHighlights();
            SelectForKeyboard(_classButtons[ClassIndex(_pickedClassId)].Button);
        }

        private void RebuildRows()
        {
            foreach (var oldCard in _roleCards)
            {
                var previous = oldCard.Button.gameObject;
                previous.SetActive(false);Destroy(previous);
            }
            _roleCards.Clear();
            ulong lastPlayed = ClientSettings.GetLastPlayer(_zoneId);
            int count = Mathf.Min(_players.Count, MaxRows);
            int selectedIndex = 0;
            int slots = count + (count < MaxRows ? 1 : 0);
            _roleCardHeight = 224f; // Approved card size never shrinks when fourth/fifth accounts exist.
            _rowContainer.sizeDelta = new Vector2(532,Mathf.Max(714,RoleRowY(Mathf.Max(0,slots-1))+(count<MaxRows?208:224)));
            _roleScroll.verticalNormalizedPosition=1;
            if (_gotoCreateButton != null)
            {
                _gotoCreateButton.Rect.anchoredPosition = new Vector2(0,-RoleRowY(count));
                _gotoCreateButton.Rect.sizeDelta = new Vector2(532,208);
                RoleFidelityArt.Skin(_gotoCreateButton.Plate,"exact_role_create");
                _gotoCreateButton.Label.gameObject.SetActive(false);
            }
            for (int i = 0; i < count; i++)
            {
                var player = _players[i];
                if (player.PlayerId == _selectedPlayerId ||
                    (_selectedPlayerId == 0 && player.PlayerId == lastPlayed)) selectedIndex = i;
                var card = new RoleCard { PlayerId = player.PlayerId };
                card.Button = RoleFidelityArt.Button($"Role_{player.PlayerId}", _rowContainer,
                    0f, RoleRowY(i), 532f, _roleCardHeight, "server_card_medium_normal", out card.Plate);
                ConfigureNavigation(card.Button);
                float portraitSize = 204f;
                CreateCardPortrait(card.Plate.transform, 30f, (_roleCardHeight - portraitSize) * .5f,
                    portraitSize, ResolvePortrait(player.ClassId, player.Gender, player.AppearanceId));
                float textX = 254f;
                float textWidth = 228f;
                card.Name = Label("Name", card.Plate.transform, textX, 40, textWidth, 69,
                    DisplayName(player), 57, Ink);
                QdaoCoreFidelityArt.ApplyText(card.Name);
                // 角色名最长 12 字(服务端 RoleNameRule),文字区最窄约 250:放不下先缩字号,缩到底再省略
                card.Name.enableAutoSizing = true;
                card.Name.fontSizeMax = card.Name.fontSize;
                card.Name.fontSizeMin = 20f;
                // AccountSimplePlayer has no level. Profession stays real; gender/id/name live in secondary details.
                card.Detail = Label("Identity", card.Plate.transform, textX, 140, textWidth, 50,
                    ClassName(player.ClassId), 39, Wood);
                QdaoCoreFidelityArt.ApplyText(card.Detail);
                card.Check = QdaoUguiFactory.CreateImage("SelectedCheck", card.Plate.transform,
                    468, 129, 69, 75, RoleFidelityArt.Load("exact_role_selected_check"));
                card.Check.gameObject.SetActive(false);
                int captured = i;
                card.Button.onClick.AddListener(() => PreviewPlayer(captured));
                _roleCards.Add(card);
            }
            _enterButton.SetInteractable(count > 0);
            if (count > 0)
            {
                PreviewPlayer(selectedIndex);
                SelectForKeyboard(_roleCards[selectedIndex].Button);
            }
            else
            {
                _selectedPlayerId = 0;
                RefreshPreview(_pickedClassId, _pickedGender, 0);
            }
            if (_isPortraitLayout) ReflowRoleCardsForOrientation();
        }

        private void PreviewPlayer(int index)
        {
            if (_players == null || index < 0 || index >= Mathf.Min(_players.Count, MaxRows)) return;
            var player = _players[index];
            _selectedPlayerId = player.PlayerId;
            for (int i = 0; i < _roleCards.Count; i++)
            {
                var card = _roleCards[i];
                bool selected = i == index;
                RoleFidelityArt.Skin(card.Plate, selected ? "server_card_medium_selected" : "server_card_medium_normal");
                card.Name.color = selected ? Ivory : Ink;
                card.Detail.color = selected ? Ivory : Wood;
                card.Check.gameObject.SetActive(selected);
            }
            RefreshPreview(player.ClassId, player.Gender, player.PlayerId, player.AppearanceId, player.Name);
            float top=RoleRowY(index),bottom=top+224,viewTop=_rowContainer.anchoredPosition.y;
            if(top<viewTop)viewTop=top;else if(bottom>viewTop+714)viewTop=bottom-714;
            float range=Mathf.Max(0,_rowContainer.sizeDelta.y-714);
            _roleScroll.verticalNormalizedPosition=range>0?1-Mathf.Clamp01(viewTop/range):1;
        }

        /// <param name="travel">点“下一人物”为 1、“上一人物”为 -1，其他刷新为 0；决定先补载哪一侧邻居。</param>
        private bool RefreshCreateHighlights(int travel = 0)
        {
            using var profile = CreationPortraitProfiling.RefreshSelection.Auto();
            for (int i = 0; i < _classButtons.Count; i++)
                SetChoiceState(_classButtons[i], Classes[i].id == _pickedClassId);
            SetChoiceState(_maleButton, _pickedGender == 1);
            SetChoiceState(_femaleButton, _pickedGender == 2);
            var selected = QdaoCharacterCatalog.Find(PickedAppearanceId);
            _appearanceLabel.text = string.IsNullOrEmpty(PickedAppearanceId) ?
                (_appearanceChoices.Count == 0 ? UiText.Format(UiTextIds.UI_ROLE_0014,QdaoCharacterCatalog.CreationOriginalAll.Count) : UiText.Get(UiTextIds.UI_ROLE_0015)) :
                UiText.Format(UiTextIds.UI_ROLE_0016, selected?.Name ?? PickedAppearanceId,
                    _appearanceChoice > 0 ? $"{_appearanceChoice}/{_appearanceChoices.Count}" : UiText.Get(UiTextIds.UI_ROLE_0017));
            string resolvedId = QdaoCharacterCatalog.ResolveRole(_pickedClassId, _pickedGender, PickedAppearanceId);
            bool creatable = QdaoCharacterCatalog.IsCreatableAppearance(resolvedId) &&
                (string.IsNullOrEmpty(PickedAppearanceId) || QdaoCharacterCatalog.IsCreatableAppearance(PickedAppearanceId));
            var appearance = creatable ? _appearanceResolver(QdaoCharacterCatalog.Find(resolvedId)) : null;
            PrepareCreationPortraitWindow(creatable ? resolvedId : null, out var previousId, out var nextId);
            RefreshPreview(_pickedClassId, _pickedGender, 0, PickedAppearanceId);
            _creationResourcesReady = appearance != null && _hero.enabled && _hero.sprite != null;
            // 候选为空时名单本身还在准备，也要重试；不可新建的人物等多久都不会变。
            _creationAwaitingResources = !_creationResourcesReady && (creatable || _appearanceChoices.Count == 0);
            _creationResourceHint = !creatable ? UiText.Get(UiTextIds.GAME_GAMECLIENT_0025) : _appearanceChoices.Count == 0 ?
                UiText.Get(UiTextIds.UI_ROLE_0018) :
                UiText.Get(UiTextIds.UI_ROLE_0019);
            _appearanceDetails.text = _creationResourcesReady ? UiText.Get(UiTextIds.UI_ROLE_0020) :
                _creationResourceHint;
            _previousAppearanceButton?.SetInteractable(_appearanceChoices.Count > 0);
            _nextAppearanceButton?.SetInteractable(_appearanceChoices.Count > 0);
            _confirmCreateButton.SetInteractable(_creationResourcesReady);
            if (!_creationResourcesReady) SetPreviewHint(_creationResourceHint, true);
            else if (!string.IsNullOrEmpty(_result?.RejectHint)) SetPreviewHint(_result.RejectHint, true);
            else RefreshNameHint();
            ScheduleCreationPortraitPreload(previousId, nextId, travel);
            return _creationResourcesReady;
        }

        private QdaoCharacterCatalog.CreationPortraitLease AcquireCreationPortrait(string id)
        {
            if (_creationPortraitAcquire != null) return _creationPortraitAcquire(id);
            if (_portraitResolver != null)
            {
                var sprite = _portraitResolver(id);
                return sprite == null ? null : QdaoCharacterCatalog.CreationPortraitLease.Borrow(sprite,
                    () => _portraitResolver(id) == sprite);
            }
            return QdaoCharacterCatalog.AcquireCreationPortrait(id);
        }

        private string CreationPortraitIdAt(int slot)
        {
            string appearanceId = slot > 0 ? _appearanceChoices[slot - 1].Id : string.Empty;
            string id = QdaoCharacterCatalog.ResolveRole(_pickedClassId, _pickedGender, appearanceId);
            return QdaoCharacterCatalog.IsCreatableAppearance(id) ? id : null;
        }

        private void PrepareCreationPortraitWindow(string currentId, out string previousId, out string nextId)
        {
            StopCreationPortraitPreload();
            _creationPortraitWindow ??= new CreationPortraitWindow(AcquireCreationPortrait,
                () => QdaoCharacterCatalog.ResourceRevision);
            previousId = CreationPortraitIdAt(AdjacentAppearanceChoice(-1));
            nextId = CreationPortraitIdAt(AdjacentAppearanceChoice(1));
            // Evict the outgoing edge before loading anything new, including rapid jumps.
            _creationPortraitWindow.SetWindow(currentId, previousId, nextId);
        }

        private void ScheduleCreationPortraitPreload(string previousId, string nextId, int travel)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || _creationPortraitWindow == null) return;
            // 先补玩家正在走向的那一侧：往后翻时上一位就是刚才的当前人物，早已在窗口里。
            // 开页、切职业或性别没有方向，仍是先上后下。
            string first = travel > 0 ? nextId : previousId;
            string second = travel > 0 ? previousId : nextId;
            if (second == first) second = null;
            _creationPortraitPreload = StartCoroutine(PreloadCreationPortraits(
                _creationPortraitGeneration, first, second));
        }

        private IEnumerator PreloadCreationPortraits(int generation, string first, string second)
        {
            // Let the selected portrait reach the screen first and never touch a neighbor in the
            // button callback. Neighbor textures are read asynchronously and adopted when they
            // arrive; one already in the window or already being read starts nothing.
            yield return null;
            if (!CanPreloadCreationPortraits(generation)) yield break;
            foreach (var id in new[] { first, second })
            {
                if (string.IsNullOrEmpty(id) || _creationPortraitWindow.TryGet(id, out _) ||
                    !_creationPortraitPrefetching.Add(id)) continue;
                using (CreationPortraitProfiling.Preload.Auto())
                    PrefetchCreationPortrait(id, () => AdoptPrefetchedCreationPortrait(id));
            }
            _creationPortraitPreload = null;
        }

        private void PrefetchCreationPortrait(string id, System.Action completed)
        {
            if (_creationPortraitPrefetch != null) _creationPortraitPrefetch(id, completed);
            // 注入的取法（测试夹具）不经 Resources，没有可预取的纹理，直接进入收取。
            else if (_creationPortraitAcquire != null || _portraitResolver != null) completed();
            else QdaoCharacterCatalog.PrefetchCreationPortraitTexture(id, completed);
        }

        /// <summary>
        /// 读完后同步收进窗口，这时纹理已在内存里，不再读盘。读完时页面可能已关、组件已销毁或选择已变：
        /// 不在当前三人范围里的不收（窗口拒绝），纹理由预取方按无人持有回收。
        /// </summary>
        private void AdoptPrefetchedCreationPortrait(string id)
        {
            _creationPortraitPrefetching.Remove(id);
            if (this == null || !_creating || _resolved || _creationPortraitWindow == null) return;
            using (CreationPortraitProfiling.Preload.Auto()) _creationPortraitWindow.GetOrLoad(id);
        }

        private bool CanPreloadCreationPortraits(int generation)
            => generation == _creationPortraitGeneration && _creating && !_resolved &&
               _canvasGo != null && _canvasGo.activeInHierarchy &&
               _appearanceResourceRevision == QdaoCharacterCatalog.ResourceRevision;

        private void StopCreationPortraitPreload()
        {
            _creationPortraitGeneration++;
            if (_creationPortraitPreload == null) return;
            StopCoroutine(_creationPortraitPreload);
            _creationPortraitPreload = null;
        }

        private void ClearCreationPortraitWindow()
        {
            StopCreationPortraitPreload();
            if (_creating && _hero != null)
            {
                _hero.sprite = null;
                _hero.enabled = false;
            }
            _creationPortraitWindow?.Clear();
        }

        private string PickedAppearanceId => _pickedAppearanceId ?? string.Empty;

        private void RefreshAppearanceChoices()
        {
            using var profile = CreationPortraitProfiling.RefreshChoices.Auto();
            string selected = PickedAppearanceId;
            _appearanceChoices.Clear();
            var older = new List<QdaoCharacterCatalog.Definition>();
            foreach (var entry in QdaoCharacterCatalog.CreationOriginalAll)
            {
                var appearance = _appearanceResolver(entry);
                if (appearance == null) continue;
                if (!appearance.IsHd) older.Add(entry);
                else _appearanceChoices.Add(entry);
            }
            _appearanceChoices.AddRange(older);
            _appearanceChoice = 0;
            for (int i = 0; i < _appearanceChoices.Count; i++)
                if (_appearanceChoices[i].Id == selected) _appearanceChoice = i + 1;
            // 建角只允许在当前可用形象中挑选，不再落回已退役/删除的职业默认形象（避免玄霄等职业在建角预览里隐身不可见）。
            if (_appearanceChoices.Count > 0 && (_appearanceChoice == 0 || !_hasAppearanceSelection))
            {
                _appearanceChoice = 1;
                _pickedAppearanceId = _appearanceChoices[0].Id;
                _hasAppearanceSelection = true;
            }
            _appearanceResourceRevision = QdaoCharacterCatalog.ResourceRevision;
            _appearanceRetryAt = Time.unscaledTime + 1f;
        }

        private void CycleAppearance(int delta)
        {
            _appearanceChoice = AdjacentAppearanceChoice(delta);
            _pickedAppearanceId = _appearanceChoice > 0 ? _appearanceChoices[_appearanceChoice - 1].Id : string.Empty;
            _hasAppearanceSelection = true;
            RefreshCreateHighlights(delta);
        }

        private int AdjacentAppearanceChoice(int delta)
        {
            int count = _appearanceChoices.Count;
            if (count <= 0) return 0;
            int current = _appearanceChoice > 0 && _appearanceChoice <= count ? _appearanceChoice - 1 : 0;
            int step = ((delta % count) + count) % count;
            return (current + step) % count + 1;
        }

        private void RefreshPreview(uint classId, uint gender, ulong playerId, string appearanceId = null,
            string roleName = null)
        {
            int index = ClassIndex(classId);
            _hero.sprite = ResolvePortrait(classId, gender, appearanceId);
            _hero.enabled = _hero.sprite != null;
            // 标题保持"人物(外观)名",角色名单独一行:外观验收(DevRoleUiDriver.PreviewMatches)按标题比对外观名。
            _previewTitle.text = CharacterName(classId, gender, appearanceId);
            // 只在选角模式可见(挂在 _selectRoot 下);服务端没带名字的旧角色显示"未命名"
            if (_roleNameValue != null)
                _roleNameValue.text = string.IsNullOrWhiteSpace(roleName) ? UiText.Get(UiTextIds.UI_ROLE_0021) : roleName;
            _classBadge.sprite = RoleFidelityArt.Load(ClassBadges[index]);
            _classValue.text = ClassName(classId);
            _genderValue.text = GenderName(gender);
            var zone = AppBootstrap.Instance?.Session?.Zones.Find(z => z.zone_id == _zoneId);
            _zoneValue.text = zone != null && !string.IsNullOrEmpty(zone.name) ? zone.name : UiText.Format(UiTextIds.UI_ROLE_0022,_zoneId);
            _identityLabel.text = _creating ? UiText.Get(UiTextIds.UI_ROLE_0023) : UiText.Get(UiTextIds.UI_ROLE_0024);
            _identityValue.text = _creating ? UiText.Get(UiTextIds.UI_ROLE_0025) : ShortId(playerId);
            _directionValue.text = Classes[index].desc;
        }

        private void BuildCanvas()
        {
            EnsureEventSystem();
            _canvasGo = new GameObject("[RoleUgui]", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvasGo.transform.SetParent(transform, false);
            var canvas = _canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 150;
            canvas.pixelPerfect = true;
            var scaler = _canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100f;

            BattleUiWidgets.CreateStretchPanel("InputBlocker", _canvasGo.transform, QdaoUguiTheme.Letterbox);
            _designRoot = QdaoUguiFactory.CreateCenteredRect("RoleDesignRoot", _canvasGo.transform, 2560,1080);
            var bgSp = Resources.Load<Sprite>(QdaoRefreshArt.Root + "sanctuary_background") ?? RoleFidelityArt.Load("role_shell");
            QdaoUguiFactory.CreateImage("RoleOriginalShell",_designRoot,0,0,2560,1080,bgSp);
            var leftScroll = RoleFidelityArt.Panel("RoleLeftTeamShell", _designRoot, 118f, 128f, 644f, 932f, "main_frame");
            Attribute.CharacterAttributeVisuals.DecorateTeamWindow(leftScroll.rectTransform, 644f, 932f);
            var leftPlaqueSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque");
            if (leftPlaqueSp != null)
                QdaoUguiFactory.CreateImage("RoleLeftPlaque", leftScroll.rectTransform, (644f - 540f) * 0.5f, -58f, 540f, 100f, leftPlaqueSp, false).preserveAspect = true;
            var rightScroll = RoleFidelityArt.Panel("RoleRightTeamShell", _designRoot, 1852f, 110f, 616f, 930f, "main_frame");
            Attribute.CharacterAttributeVisuals.DecorateTeamWindow(rightScroll.rectTransform, 616f, 930f);
            _hero=QdaoUguiFactory.CreateImage("CharacterArtwork",_designRoot,805,20,876,960,null);
            _hero.preserveAspect=true;
            _title=Label("Title",_designRoot,180,87,510,84,UiText.Get(UiTextIds.UI_ROLE_0008),44,Ivory,TextAlignmentOptions.Center);
            _exactSelectionTitle=RoleFidelityArt.Panel("ExactSelectionTitle",_designRoot,180,87,510,84,"exact_role_title");
            _exactSelectionTitle.color = new Color(1f, 1f, 1f, 0f); // Keep active state contract while rendering clean TeamStyle plaque + Title
            _exactSelectionSeal=RoleFidelityArt.Panel("ExactSelectionSeal",_designRoot,1910,78,500,82,"exact_role_seal");
            _listHint=Label("ListHint",_designRoot,150,200,540,38,"",26,Wood,TextAlignmentOptions.Center);
            BuildDetails();
            BuildSelectRoot();
            BuildExactSelectionDetails();
            BuildCreateRoot();
            Viewport.UiViewportHost.Attach(_canvasGo, _designRoot, Viewport.UiViewportLayoutKind.NativeDual, ApplyViewportLayout);
            _canvasGo.SetActive(false);
        }

        private void BuildDetails()
        {
            _classBadge=QdaoUguiFactory.CreateImage("ClassEmblem",_designRoot,2118,96,118,118,null);
            _classBadge.preserveAspect=true;_classBadge.enabled=false;
            _previewTitle=Label("PreviewTitle",_designRoot,1980,250,390,88,"",58,Ink,TextAlignmentOptions.Center);
            _classValue=Label("ClassValue",_designRoot,2070,343,170,48,"",31,Ivory,TextAlignmentOptions.Center);
            _genderValue=DetailRow("Gender",UiText.Get(UiTextIds.UI_ROLE_0026),430);
            _zoneValue=DetailRow("Zone",UiText.Get(UiTextIds.UI_ROLE_0027),502);
            _identityValue=DetailRow("Identity",UiText.Get(UiTextIds.UI_ROLE_0024),574,out _identityLabel);
            _directionValue=DetailRow("Direction",UiText.Get(UiTextIds.UI_ATTRIBUTE_0056),646);
            _previewHint=Label("PreviewHint",_designRoot,1950,784,450,34,"",22,Wood,TextAlignmentOptions.Center);
            _previewHint.enableAutoSizing=true;_previewHint.fontSizeMax=22;_previewHint.fontSizeMin=16;
            _previewHint.overflowMode=TextOverflowModes.Ellipsis;
        }
        private TMP_Text DetailRow(string name, string caption, float y)
            => DetailRow(name, caption, y, out _);

        /// <param name="parent">null = 常驻的 _designRoot;传 _selectRoot / _createRoot 则随模式显隐(坐标系相同)。</param>
        private TMP_Text DetailRow(string name, string caption, float y, out TMP_Text captionText,
            UnityEngine.Transform parent = null)
        {
            if (parent == null) parent = _designRoot;
            captionText = Label(name + "Label", parent, 1982f, y, 155f, 48f, caption, 30f, Wood);
            var value = Label(name + "Value", parent, 2137f, y, 232f, 48f,
                string.Empty, 32f, Ink, TextAlignmentOptions.MidlineRight);
            QdaoCoreFidelityArt.ApplyText(captionText);
            QdaoCoreFidelityArt.ApplyText(value);
            var line = QdaoUguiFactory.CreateImage(name + "Rule", parent,
                1982f, y + 54f, 387f, 1f, null);
            line.color = new Color(Gold.r, Gold.g, Gold.b, 0.32f);
            return value;
        }

        private void BuildSelectRoot()
        {
            _selectRoot = QdaoUguiFactory.CreateRect("SelectRoot", _designRoot, 0f, 0f, 2560f, 1080f);
            var viewport=QdaoUguiFactory.CreateRect("RoleCardsViewport",_selectRoot,174,220,532,714);
            viewport.gameObject.AddComponent<RectMask2D>();
            var hit=viewport.gameObject.AddComponent<Image>();hit.color=new Color(1,1,1,.001f);hit.raycastTarget=true;
            _rowContainer=QdaoUguiFactory.CreateRect("RoleCards",viewport,0,0,532,714);
            _roleScroll=viewport.gameObject.AddComponent<ScrollRect>();_roleScroll.viewport=viewport;_roleScroll.content=_rowContainer;
            _roleScroll.horizontal=false;_roleScroll.vertical=true;_roleScroll.inertia=false;_roleScroll.movementType=ScrollRect.MovementType.Clamped;_roleScroll.scrollSensitivity=70;
            var back = TextButton("BackToServers", _selectRoot, 245f, 963f, 360f,
                UiText.Get(UiTextIds.UI_ROLE_0013), false);
            back.Button.onClick.AddListener(ResolveCancel);
            back.Rect.anchoredPosition=new Vector2(247,-956);back.Rect.sizeDelta=new Vector2(372,101);
            RoleFidelityArt.Skin(back.Plate,"exact_role_back");back.Label.gameObject.SetActive(true);
            _gotoCreateButton = TextButton("CreateNewRole", _selectRoot, 166f, 700f, 540f,
                UiText.Get(UiTextIds.UI_ROLE_0028), false);
            _gotoCreateButton.Button.onClick.AddListener(ShowCreateMode);
            _gotoCreateButton.Rect.SetParent(_rowContainer,false);
            _enterButton = TextButton("EnterSanctuary", _selectRoot, 1885f, 876f, 570f,
                UiText.Get(UiTextIds.UI_ROLE_0029), true, 44f);
            _enterButton.Rect.anchoredPosition=new Vector2(1870,-854);
            _enterButton.Rect.sizeDelta = new Vector2(580,124);
            _enterButton.Label.rectTransform.sizeDelta = new Vector2(484f, 110f);
            RoleFidelityArt.Skin(_enterButton.Plate, "exact_role_enter");_enterButton.Label.gameObject.SetActive(true);
            _enterButton.Button.onClick.AddListener(() => ResolveSelect(_selectedPlayerId));
            // 详情窗第六行(修行方向之下):选中角色的角色名。建角模式下同一位置换成名字输入框。
            _roleNameValue = DetailRow("RoleName", UiText.Get(UiTextIds.UI_ROLE_0030), 718f, out _, _selectRoot);
            _roleNameValue.enableAutoSizing = true; // 12 字放不进 232 宽的 32 号字,先缩字号
            _roleNameValue.fontSizeMax = _roleNameValue.fontSize;
            _roleNameValue.fontSizeMin = 18f;
        }

        private RectTransform DetailRect(string name)
        {
            foreach(var rect in _designRoot.GetComponentsInChildren<RectTransform>(true))if(rect.name==name)return rect;
            return null;
        }
        private void PlaceDetail(string name,float y,UnityEngine.Transform parent,float font,bool visible=true)
        {
            foreach(string suffix in new[]{"Label","Value","Rule"})
            {
                var rect=DetailRect(name+suffix);if(rect==null)continue;rect.SetParent(parent,false);rect.gameObject.SetActive(visible);
                bool label=suffix=="Label",rule=suffix=="Rule";
                rect.anchoredPosition=new Vector2(label||rule?1982:2137,-(y+(rule?54:0)));
                rect.sizeDelta=new Vector2(rule?387:label?155:232,rule?1:48);
                var text=rect.GetComponent<TMP_Text>();if(text!=null)text.fontSize=font;
            }
        }
        private void BuildExactSelectionDetails()
        {
            _selectExtraDetails=QdaoUguiFactory.CreateRect("SecondaryRoleDetails",_selectRoot,0,0,2560,1080);
            _levelValue=DetailRow("Level",UiText.Get(UiTextIds.UI_GUILD_0231),454);_levelValue.text="—";
            var details=TextButton("ToggleRoleDetails",_selectRoot,2110,631,260,UiText.Get(UiTextIds.UI_ROLE_0031),false,25);
            details.Rect.sizeDelta=new Vector2(260,45);details.Label.rectTransform.anchoredPosition=new Vector2(10,0);details.Label.rectTransform.sizeDelta=new Vector2(240,45);
            details.Button.onClick.AddListener(()=>_selectExtraDetails.gameObject.SetActive(!_selectExtraDetails.gameObject.activeSelf));
            _selectExtraDetails.gameObject.SetActive(false);
        }
        private void ApplySelectionDetails()
        {
            _selectExtraDetails.gameObject.SetActive(false);
            PlaceDetail("Level",454,_selectRoot,38);PlaceDetail("Zone",568,_designRoot,38);
            PlaceDetail("Gender",666,_selectExtraDetails,24);PlaceDetail("Identity",707,_selectExtraDetails,24);
            PlaceDetail("Direction",748,_selectExtraDetails,24);PlaceDetail("RoleName",789,_selectExtraDetails,24);
            ApplyPortraitDetailsIfNeeded();
        }
        private void ApplyCreationDetails()
        {
            _selectExtraDetails.gameObject.SetActive(false);
            PlaceDetail("Level",454,_selectRoot,38,false);
            PlaceDetail("Gender",430,_designRoot,30);PlaceDetail("Zone",502,_designRoot,30);
            PlaceDetail("Identity",574,_designRoot,30);PlaceDetail("Direction",646,_designRoot,30);
            ApplyPortraitDetailsIfNeeded();
        }

        private void BuildCreateRoot()
        {
            _createRoot = QdaoUguiFactory.CreateRect("CreateRoot", _designRoot, 0f, 0f, 2560f, 1080f);
            _classButtons.Clear();
            for (int i = 0; i < Classes.Length; i++)
            {
                var definition = Classes[i];
                var choice = ChoiceButton($"Class_{definition.id}", _createRoot,
                    150f, 246f + i * 112f, 528f, definition.name + "    " + definition.desc);
                var badge = QdaoUguiFactory.CreateImage("ClassBadge", choice.Rect,
                    84f, 17f, 62f, 62f, RoleFidelityArt.Load(ClassBadges[i]));
                badge.preserveAspect = true;
                choice.Label.rectTransform.anchoredPosition = new Vector2(158f, -17f);
                choice.Label.rectTransform.sizeDelta = new Vector2(290f, 60f);
                uint capturedId = definition.id;
                choice.Button.onClick.AddListener(() =>
                {
                    _pickedClassId = capturedId;
                    RefreshCreateHighlights();
                });
                _classButtons.Add(choice);
            }
            Label("GenderLabel", _createRoot, 164f, 708f, 500f, 44f, UiText.Get(UiTextIds.UI_ROLE_0032), 30f,
                Wood, TextAlignmentOptions.Center);
            _maleButton = ChoiceButton("GenderMale", _createRoot, 152f, 760f, 250f, UiText.Get(UiTextIds.UI_ROLE_0033));
            _femaleButton = ChoiceButton("GenderFemale", _createRoot, 422f, 760f, 250f, UiText.Get(UiTextIds.UI_ROLE_0034));
            _maleButton.Button.onClick.AddListener(() => { _pickedGender = 1; RefreshCreateHighlights(); });
            _femaleButton.Button.onClick.AddListener(() => { _pickedGender = 2; RefreshCreateHighlights(); });
            // Only complete approved same-ID V14/V13 packages become selectable.
            var previousAppearance = TextButton("PreviousAppearance", _createRoot, 772f, 24f, 245f, UiText.Get(UiTextIds.UI_ROLE_0035), false, 30f);
            var nextAppearance = TextButton("NextAppearance", _createRoot, 1625f, 24f, 245f, UiText.Get(UiTextIds.UI_ROLE_0036), false, 30f);
            _previousAppearanceButton = previousAppearance;
            _nextAppearanceButton = nextAppearance;
            previousAppearance.Rect.sizeDelta=new Vector2(245,88); previousAppearance.Label.rectTransform.sizeDelta=new Vector2(190,70);
            nextAppearance.Rect.sizeDelta=new Vector2(245,88); nextAppearance.Label.rectTransform.sizeDelta=new Vector2(190,70);
            previousAppearance.Button.onClick.AddListener(() => CycleAppearance(-1));
            nextAppearance.Button.onClick.AddListener(() => CycleAppearance(1));
            RoleFidelityArt.Panel("AppearanceCaption", _createRoot, 1028f, 24f, 580f, 88f, "content_panel");
            _appearanceLabel = Label("AppearanceName", _createRoot, 1040f, 28f, 556f, 45f,
                string.Empty, 31f, Ink, TextAlignmentOptions.Center);
            _appearanceDetails = Label("AppearanceDetails", _createRoot, 1040f, 74f, 556f, 31f,
                string.Empty, 21f, Wood, TextAlignmentOptions.Center);
            _createBackButton = TextButton("BackFromCreate", _createRoot, 208f, 944f, 416f, UiText.Get(UiTextIds.UI_GAMEPLAY_0140), false);
            _createBackButton.Rect.anchoredPosition=new Vector2(247,-956);_createBackButton.Rect.sizeDelta=new Vector2(372,101);
            // Only replace the old fixed lettering; the approved shell owns this button frame.
            RoleFidelityArt.Skin(_createBackButton.Plate,"exact_role_create_back_face");
            _createBackButton.Label.rectTransform.anchoredPosition=new Vector2(20,0);
            _createBackButton.Label.rectTransform.sizeDelta=new Vector2(332,101);
            _createBackButton.Button.onClick.AddListener(() =>
            {
                if (_players != null && _players.Count > 0) ShowSelectMode();
                else ResolveCancel();
            });
            _confirmCreateButton = TextButton("ConfirmCreate", _createRoot, 1940f, 892f, 532f,
                UiText.Get(UiTextIds.UI_ROLE_0037), true, 40f);
            _confirmCreateButton.Rect.anchoredPosition=new Vector2(1870,-854);_confirmCreateButton.Rect.sizeDelta=new Vector2(580,164);
            RoleFidelityArt.Skin(_confirmCreateButton.Plate,"exact_role_create_enter_face");
            _confirmCreateButton.Label.rectTransform.anchoredPosition=new Vector2(32,0);
            _confirmCreateButton.Label.rectTransform.sizeDelta=new Vector2(516,164);_confirmCreateButton.Label.fontSize=51;
            _confirmCreateButton.Button.onClick.AddListener(ResolveCreate);
            BuildNameEntry();
        }

        /// <summary>
        /// 名字输入框 + "随机",放在详情窗(x1920–2430、y174–830)修行方向那一行之下、窗内底部。
        /// 不占 PreviewTitle 的位置:标题要一直显示外观名(外观验收按它比对)。
        /// </summary>
        private void BuildNameEntry()
        {
            // characterLimit 64 是结构上限:TMP 按 UTF-16 单元计数,32 个码点(RoleNameRules.StructuralMaxChars)
            // 最多 64 个单元;真正的字数(2–12)由服务端 kRoleNameInvalid 回显把关,客户端不写死。
            _nameInput = QdaoUguiFactory.CreateInputField("RoleNameInput", _createRoot, 1940f, 704f, 330f, 72f,
                UiText.Get(UiTextIds.ROLE_NAME_ERR_EMPTY), RoleNameRules.StructuralMaxChars * 2, RoleFidelityArt.Load("clean_search"));
            RoleFidelityArt.Skin(_nameInput.GetComponent<Image>(), "clean_search");
            _nameInput.textComponent.fontSize = 28f;
            ((TMP_Text)_nameInput.placeholder).fontSize = 26f;
            _nameInput.richText = false; // 名字不走富文本,输入 <b> 之类不该被当成标签渲染
            _nameInput.onValueChanged.AddListener(_ => RefreshNameHint());

            // Name input, random action and validation feedback stay inside the details frame.
            var randomName = TextButton("RandomRoleName", _createRoot, 2284f, 704f, 124f, UiText.Get(UiTextIds.UI_ROLE_0038), false, 26f);
            randomName.Rect.sizeDelta = new Vector2(124f,72f);
            randomName.Label.rectTransform.anchoredPosition = new Vector2(12f,0f);
            randomName.Label.rectTransform.sizeDelta = new Vector2(100f,72f);
            randomName.Button.onClick.AddListener(() => _nameInput.text = RoleNameRules.RandomName(_rng));
        }

        /// <summary>
        /// 输入即预检:能在本地判的问题(无效字符、超长、字符集)当场提示;空着不提示(还没开始填),
        /// 点"创建"时再拦。字数与重名等只有服务端能判,不在这里猜。
        /// </summary>
        private void RefreshNameHint()
        {
            if (_creating && !_creationResourcesReady)
            {
                SetPreviewHint(_creationResourceHint ?? UiText.Get(UiTextIds.UI_ROLE_0018), true);
                return;
            }
            string raw = _nameInput != null ? _nameInput.text : string.Empty;
            if (!string.IsNullOrEmpty(raw) && !RoleNameRules.TryNormalize(raw, out _, out var error))
                SetPreviewHint(error, true);
            else
                SetPreviewHint(DefaultCreateHint, false);
        }

        private void SetNameWithoutNotify(string value)
        {
            if (_nameInput != null) _nameInput.SetTextWithoutNotify(value ?? string.Empty);
        }

        private void SetPreviewHint(string text, bool warning)
        {
            _previewHint.text = text ?? string.Empty;
            _previewHint.color = warning ? Gold : Wood;
        }

        private static void CreateCardPortrait(UnityEngine.Transform parent, float x, float y, float size, Sprite sprite)
        {
            var disk = QdaoUguiTheme.RequireSprite(QdaoUguiTheme.StatusDotSpritePath);
            var rim = QdaoUguiFactory.CreateImage("PortraitRim", parent, x, y, size, size, disk);
            rim.color = Gold;
            var face = QdaoUguiFactory.CreateImage("PortraitMask", rim.transform, 5f, 5f, size - 10f, size - 10f, disk);
            face.color = Ivory;
            rim.enabled = sprite != null;
            face.enabled = sprite != null;
            face.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var portrait = QdaoUguiFactory.CreateImage("Portrait", face.transform,
                -size * .30f, -size * .06f, size * 1.60f, size * 2.05f, sprite);
            portrait.preserveAspect = true;
            portrait.enabled = sprite != null;
        }

        private static UiTextButton TextButton(string name, UnityEngine.Transform parent, float x, float y,
            float width, string text, bool primary, float fontSize = 34f)
        {
            var button = new UiTextButton();
            button.Button = RoleFidelityArt.Button(name, parent, x, y, width, 112f,
                primary ? "primary_button_normal" : "clean_tab", out button.Plate);
            button.Rect = button.Plate.rectTransform;
            button.Label = Label("Label", button.Rect, 44f, 15f, width - 88f, 80f,
                text, fontSize, primary ? Ivory : Ink, TextAlignmentOptions.Center);
            QdaoCoreFidelityArt.ApplyText(button.Label);
            ConfigureNavigation(button.Button);
            return button;
        }

        private static UiTextButton ChoiceButton(string name, UnityEngine.Transform parent, float x, float y,
            float width, string text)
        {
            var button = new UiTextButton();
            button.Button = RoleFidelityArt.Button(name, parent, x, y, width, 96f,
                "list_row_normal", out button.Plate);
            button.Rect = button.Plate.rectTransform;
            button.Label = Label("Label", button.Rect, 30f, 17f, width - 60f, 60f,
                text, 32f, Ink, TextAlignmentOptions.Center);
            QdaoCoreFidelityArt.ApplyText(button.Label);
            ConfigureNavigation(button.Button);
            return button;
        }

        private static void SetChoiceState(UiTextButton button, bool selected)
        {
            if (button == null) return;
            RoleFidelityArt.Skin(button.Plate, selected ? "list_row_selected" : "list_row_normal");
            button.Label.color = selected ? Ivory : Ink;
        }

        private static void ConfigureNavigation(Button button)
        {
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            var colors = button.colors;
            colors.highlightedColor = new Color(1f, 0.94f, 0.78f, 1f);
            colors.selectedColor = new Color(1f, 0.9f, 0.62f, 1f);
            colors.pressedColor = new Color(0.77f, 0.85f, 0.77f, 1f);
            colors.fadeDuration = 0.1f;
            button.colors = colors;
        }

        private static TMP_Text Label(string name, UnityEngine.Transform parent, float x, float y, float width,
            float height, string text, float size, Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var label = QdaoUguiFactory.CreateText(name, parent, x, y, width, height, text, size, color, alignment);
            QdaoCoreFidelityArt.ApplyText(label);
            return label;
        }

        private static void SelectForKeyboard(Button button)
        {
            if (button != null && button.gameObject.activeInHierarchy && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(button.gameObject);
        }

        private static int ClassIndex(uint classId)
        {
            for (int i = 0; i < Classes.Length; i++)
                if (Classes[i].id == classId) return i;
            return 0;
        }

        private static string ClassName(uint classId)
        {
            foreach (var definition in Classes)
                if (definition.id == classId) return definition.name;
            return UiText.Get(UiTextIds.UI_ROLE_0039);
        }

        private static string GenderName(uint gender) => gender == 2 ? UiText.Get(UiTextIds.UI_ROLE_0034) : gender == 1 ? UiText.Get(UiTextIds.UI_ROLE_0033) : UiText.Get(UiTextIds.UI_ROLE_0040);
        private static string ShortId(ulong id)
        {
            if (id == 0) return UiText.Get(UiTextIds.UI_ROLE_0041);
            string value = id.ToString();
            return value.Length > 8 ? "…" + value.Substring(value.Length - 8) : value;
        }

        /// <summary>
        /// 角色卡上显示的名字:服务端带回的角色名(AccountSimplePlayer.name);早于名字功能的旧角色、
        /// 或服务端回源失败而没带名字时,回落到人物(职业 / 外观)名,不显示空白。
        /// </summary>
        public static string DisplayName(AccountSimplePlayer p)
        {
            if (p == null) return string.Empty;
            return string.IsNullOrWhiteSpace(p.Name) ? CharacterName(p.ClassId, p.Gender, p.AppearanceId) : p.Name;
        }

        private static string CharacterName(uint classId, uint gender, string appearanceId = null)
            => QdaoCharacterCatalog.ResolvePlayerFacingName(QdaoCharacterCatalog.ResolveRole(classId, gender, appearanceId))
               ?? ClassName(classId);

        private Sprite ResolvePortrait(uint classId, uint gender, string appearanceId = null)
        {
            string id=QdaoCharacterCatalog.ResolveRole(classId,gender,appearanceId);
            if (_creating) return _creationPortraitWindow?.GetOrLoad(id);
            if (_portraitResolver != null) return _portraitResolver(id);
            return QdaoCharacterCatalog.LoadPortrait(id) ?? QdaoCoreFidelityArt.LoadCharacterPortrait(id);
        }

#if UNITY_EDITOR
        private static GameObject _editorPreviewObject;
        private static GameObject _editorHiddenLiveRoot;

        /// <summary>Deterministic, disconnected preview for official Unity MCP captures.</summary>
        public static void ShowEditorPreview(bool createMode)
        {
            HideEditorPreview();
            if (Instance != null && Instance._canvasGo != null && Instance._canvasGo.activeSelf)
            {
                _editorHiddenLiveRoot = Instance._canvasGo;
                _editorHiddenLiveRoot.SetActive(false);
            }
            _editorPreviewObject = new GameObject("[RoleUiEditorPreview]") { hideFlags = HideFlags.DontSave };
            var preview = _editorPreviewObject.AddComponent<RoleFlowUi>();
            preview.BuildCanvas();
            preview._zoneId = 1;
            preview._players = new List<AccountSimplePlayer>
            {
                new AccountSimplePlayer { PlayerId = 10001UL, ClassId = 1u, Gender = 1u },
                new AccountSimplePlayer { PlayerId = 10002UL, ClassId = 3u, Gender = 2u },
            };
            preview._result = new GameClient.PlayerChoice();
            preview._selectedPlayerId = 10001UL;
            preview._canvasGo.SetActive(true);
            if (createMode) preview.ShowCreateMode();
            else preview.ShowSelectMode();
            Canvas.ForceUpdateCanvases();
        }

        /// <summary>Remove only preview objects and restore the interrupted live selector.</summary>
        public static void HideEditorPreview()
        {
            if (_editorPreviewObject != null)
            {
                _editorPreviewObject.SetActive(false);
                if (Application.isPlaying) Destroy(_editorPreviewObject);
                else DestroyImmediate(_editorPreviewObject);
                _editorPreviewObject = null;
            }
            if (_editorHiddenLiveRoot != null)
            {
                _editorHiddenLiveRoot.SetActive(true);
                _editorHiddenLiveRoot = null;
            }
        }
#endif
        private void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("[EventSystem]", typeof(EventSystem), typeof(StandaloneInputModule));
            go.transform.SetParent(transform, false);
        }
    }
}
