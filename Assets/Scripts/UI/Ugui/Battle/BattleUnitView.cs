using System;
using System.Collections.Generic;
using MmorpgClient.UI.Ugui.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Battle.Presentation;
using MmorpgClient.Game.Ranked;
// UI 图统一显式使用 UnityEngine.UI.Image。
using Image = UnityEngine.UI.Image;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>伤害数字种类(对应 digits_&lt;variant&gt; 字集)。</summary>
    public enum NumberKind
    {
        Normal,
        Crit,
        Heal,
        Miss,
    }

    /// <summary>
    /// 单位表现视图(替代 BattleUnitSlot 的色块槽):
    ///  - Image 角色(玩家:QdaoHeadbandBoy 跑步条 E/W 首帧作 idle;怪物:Battle/Monsters/&lt;id&gt; 帧条,缺则程序化剪影),
    ///    资源解析全部走 <see cref="BattleArtCatalog"/>;
    ///  - 脚底椭圆阴影、头顶 HP/MP 双细条(缓动 + 掉血虚影)、脚下名字(阵营配色 + 描边)、buff 图标行、状态徽标;
    ///    这些"名牌"挂在独立的名牌层(plateParent,立绘/特效之上)的 <see cref="Plate"/> 上,由
    ///    <see cref="BattlePlateFollower"/> 每帧 LateUpdate 跟随单位根(位移/缩放/透明),
    ///    条的高度按立绘**实际可见顶点**(BattleArtCatalog.MeasureVisibleTop)贴着头顶 8px,而不是固定偏移;
    ///  - 动作 API:PlayIdle / PlayAttackLunge / PlayCast / PlayHit / PlayDeath / PlayWin / PlayDodge,
    ///    全部程序化(位移/缩放/闪白/残影,RealtimeTween realtime);若 Battle/Characters/&lt;id&gt;/&lt;action&gt;_E_strip 存在则切帧播放;
    ///  - 伤害数字(digits 字集,缺则 TMP 飘字)与特效帧条(SpawnFx)挂在舞台层,不随本单位位移;
    ///  - 根节点 pivot 在脚底:SetPlacement(foot, scale) 直接用 BattleStage 的槽位坐标与缩放。
    /// 与 BattleUnitSlot 的旧接口(Apply / SetHealthDuringPlayback / ShowDeadMark / SetHighlight /
    /// PlayShake / PlayFlash / SpawnFloatText / Destroy)保持兼容,便于 BattleScreen 平滑替换。
    /// </summary>
    public sealed class BattleUnitView
    {
        private StripAnim _movementStrip;
        private StripAnim _actionStrip;
        private bool _actionActive;
        private int _actionRevision;
        private Vector2 _movementPosition;
        private float _movementFrame;
        public const float RootWidth = 260f;
        public const float RootHeight = 340f;
        /// <summary>根节点内的脚底线(从顶部算)。</summary>
        public const float GroundY = 300f;
        /// <summary>
        /// 名牌最高能伸到脚底之上多少设计像素(缩放 1):立绘可见高上限 200 + 头顶留白 8 + MP/HP 条 + buff 行。
        /// BattleStage 用它保证敌方后排的 buff 行不进顶部 HUD 带。
        /// </summary>
        public const float OverheadReach = 256f;
        /// <summary>立绘可见顶点到 MP 条底边的留白。</summary>
        public const float OverheadGap = 8f;
        /// <summary>立绘可见高的兜底(GPU 回读失败时;22 套角色帧条实测 152~170)。</summary>
        public const float DefaultVisibleTop = 170f;
        /// <summary>可见高的合法区间(避免异常贴图把条推出根节点)。</summary>
        public const float MinVisibleTop = 60f;
        public const float MaxVisibleTop = 200f;
        public const float PlayerHeight = 230f;
        public const float MonsterHeight = 200f;

        /// <summary>冲刺攻击从开始到"挥击命中"的秒数(演出层据此触发目标受击)。</summary>
        public const float AttackHitDelaySeconds = 0.32f;
        public const float AttackApproachSeconds = 0.22f;
        /// <summary>冲刺攻击回位起点 / 回位时长(1x 秒数)。</summary>
        public const float AttackReturnStartSeconds = 0.55f;
        public const float AttackReturnSeconds = 0.25f;
        /// <summary>
        /// 冲刺攻击整段动作时长(1x):冲刺 0.22 → 挥击 → 回位到 0.80。必须 ≤ TurnPlan.AttackSeconds,
        /// 否则下一拍的 BeginAction/PlayHit 会杀掉回位 tween 并瞬移(TurnPlanTests 断言)。
        /// 全部 Tween/Delay 走 BattleTempo 倍率,所以任何倍率下该关系都成立。
        /// </summary>
        public const float AttackActionSeconds = AttackReturnStartSeconds + AttackReturnSeconds;
        /// <summary>施法从开始到"释放"的秒数。</summary>
        public const float CastReleaseDelaySeconds = 0.45f;
        /// <summary>施法收势起点 / 收势时长(1x 秒数)。</summary>
        public const float CastSettleStartSeconds = 0.55f;
        public const float CastSettleSeconds = 0.2f;
        /// <summary>施法整段程序化动作时长(1x),须 ≤ TurnPlan.CastSeconds。</summary>
        public const float CastActionSeconds = CastSettleStartSeconds + CastSettleSeconds;
        /// <summary>冲刺时停在目标前方的距离(设计像素)。</summary>
        public const float LungeStopDistance = 150f;

        /// <summary>头顶条宽(spec §1:约单位宽的 60%)。</summary>
        private const float BarWidth = 120f;
        private const float ShieldBarHeight = 5f;
        private const float HpBarHeight = 8f;
        private const float MpBarHeight = 6f;
        private const float BuffIconSize = 26f;
        private const int MaxBuffIcons = 6;
        private static readonly Vector2 NameAnchor = new Vector2(RootWidth * 0.5f - 110f, -(GroundY + 4f));

        // ── 只读状态 ──
        public ulong ActorId { get; private set; }
        public uint TeamIndex { get; private set; }
        public bool TeamIsMine { get; }
        public bool IsSelf { get; }
        public int Slot { get; private set; }
        public bool IsDead { get; private set; }
        public bool Fled { get; private set; }
        public bool IsMonster { get; private set; }
        public bool IsPet { get; private set; }
        public uint PetTableId { get; private set; }
        public uint MonsterTableId { get; private set; }
        private bool UsesMonsterArt => IsMonster && BattleArtCatalog.VisualPetTableId(_lastState) == 0;
        private bool UsesPetArt => IsPet || BattleArtCatalog.VisualPetTableId(_lastState) != 0;
        public string CharacterId { get; private set; } = BattleArtCatalog.DefaultCharacterId;
        /// <summary>当前目标高亮态(目标选择模式下 BattleScreen 据此判可选/已选)。</summary>
        public SlotHighlight Highlight => _highlight;
        /// <summary>脚底点(设计坐标,y 向下)。</summary>
        public Vector2 FootPosition { get; private set; }
        public float Scale { get; private set; } = 1f;
        public RectTransform Root => _root;
        internal Image BodyImage => _body;
        /// <summary>立绘可见顶点到脚底的高度(设计像素,缩放 1;由贴图实际不透明像素测得)。</summary>
        public float VisibleTop => _visibleTop;
        /// <summary>头顶点(设计坐标)= HP 条上沿:伤害数字从条上方弹出。</summary>
        public Vector2 HeadPosition => new Vector2(FootPosition.x, FootPosition.y - (GroundY - _hpY) * Scale);
        /// <summary>胸口点(设计坐标):命中特效锚点(可见高的 55%)。</summary>
        public Vector2 ChestPosition => new Vector2(FootPosition.x, FootPosition.y - _visibleTop * Scale * 0.55f);
        /// <summary>名牌根(独立名牌层;未提供名牌层时为根节点的子节点)。</summary>
        public RectTransform Plate => _plate;
        /// <summary>朝向(敌方朝右 E,我方朝左 W)。</summary>
        public bool FacingEast => _facingEast;
        /// <summary>最近一次 Apply 的权威状态(Abort 复位时按它重刷)。</summary>
        public BattleActorState LastState => _lastState;
        /// <summary>当前显示的 HP(播放中随 SetHealthDuringPlayback 更新;BuffTick 回血/掉血判定用)。</summary>
        public ulong CurrentHealth => _health;
        public ulong CurrentMana => _mana;

        /// <summary>共享特效播放器(BattleScreen 注入;未注入时退回单次 Image 播放)。</summary>
        public BattleFxPlayer Fx { get; set; }
        /// <summary>共享伤害数字池(BattleScreen 注入;未注入时退回内联拼字/TMP 飘字)。</summary>
        public DamageNumberPool Numbers { get; set; }
        /// <summary>共享残影池(BattleScreen 注入;未注入时退回单次 Image 创建/销毁)。</summary>
        public BattleAfterimagePool Ghosts { get; set; }

        private readonly BattleUiRoot _owner;
        private readonly UnityEngine.Transform _parent;
        private readonly RectTransform _root;
        private readonly CanvasGroup _group;
        private readonly Image _ring;
        private readonly Image _formationSkin;
        private readonly Image _shadow;
        private readonly Image _body;
        private readonly RectTransform _bodyRect;
        private readonly Image _flash;
        private readonly Image _hitArea;
        private readonly Image _hpGhost;
        private readonly Image _hpFill;
        private readonly RectTransform _hpFillRect;
        private readonly RectTransform _hpGhostRect;
        private readonly RectTransform _shieldBgRect;
        private readonly RectTransform _shieldFillRect;
        private readonly Image _chargePlate;
        private readonly TMP_Text _chargeLabel;
        private readonly Image _mpFill;
        private readonly RectTransform _mpFillRect;
        private readonly RectTransform _buffRow;
        private bool _hasShield;
        public BattleUnitStatusSummary LastStatusSummary { get; private set; }
        private readonly RectTransform _plate;
        private readonly CanvasGroup _plateGroup;
        private readonly Button _buffStatusButton;
        private readonly Image _chargeIcon;
        private readonly RectTransform _hpBgRect;
        private readonly RectTransform _mpBgRect;
        private readonly TMP_Text _name;
        private readonly Image _badgePlate;
        private readonly TMP_Text _badgeText;
        private readonly Image _coreTargetMarker;
        private readonly TMP_Text _coreTargetLabel;
        private readonly Image _coreGuardMarker;
        private readonly TMP_Text _coreGuardLabel;
        private readonly Image _targetFocusPlate;
        private readonly Image _targetFocusIcon;
        private readonly TMP_Text _targetFocusLabel;
        private readonly Image _tacticalPingPlate;
        private readonly Image _tacticalPingIcon;
        private readonly TMP_Text _tacticalPingLabel;
        private bool _coreTargetMarked;
        private string _coreTargetLabelText = UiText.Get(UiTextIds.UI_BATTLE_0231);
        private bool _coreGuardMarked;
        private readonly List<GameObject> _buffIcons = new List<GameObject>();
        private readonly object _idleToken = new object(); // idle 独立 tween 目标,可单独 Kill

        private ulong _maxHealth;
        private ulong _maxMana;
        private ulong _health;
        private ulong _mana;
        private float _bodyHeight = PlayerHeight;
        /// <summary>立绘可见顶点到脚底的高度(缩放 1)。</summary>
        private float _visibleTop = DefaultVisibleTop;
        /// <summary>HP 条底板在根内的 y(从顶部算),LayoutOverhead 算出;HeadPosition 由它推。</summary>
        private float _hpY = GroundY - DefaultVisibleTop - OverheadGap - MpBarHeight - 2f - HpBarHeight;
        /// <summary>
        /// 本体 Image 底边的 anchored y。UGUI Image 不认 sprite pivot,帧条的脚底线在格子内 8%(FeetPivot)处,
        /// 故按 sprite pivot 把底边再往下推,让画出来的脚踩在 GroundY(阴影中心)上。
        /// </summary>
        private float _bodyBaseY = -GroundY;
        private bool _mirrored;
        private bool _facingEast;
        private SlotHighlight _highlight = SlotHighlight.None;
        private Sprite _idleSprite;
        private string _renderedCharacterId;
        private readonly MmorpgClient.World.QdaoHdSpriteLeaseOwner _artLeaseOwner;
        private readonly BattleActionSpriteLeaseOwner _idleActionLeaseOwner;
        private StripAnim _idleStrip;
        private Battle2DRigRenderer _skeletalRig;
        private bool _destroyed;
        private BattleActorState _lastState;

        public BattleUnitView(BattleUiRoot owner, UnityEngine.Transform parent, ulong actorId,
            bool isSelf, bool teamIsMine, int slot, Action<ulong> onClicked, UnityEngine.Transform plateParent = null,
            Action<ulong> onNameClicked = null, Action<ulong> onBuffsClicked = null)
        {
            _owner = owner;
            _parent = parent;
            ActorId = actorId;
            IsSelf = isSelf;
            TeamIsMine = teamIsMine;
            Slot = slot;
            _facingEast = BattleArtCatalog.FacingEast(teamIsMine);

            _root = QdaoUguiFactory.CreateRect($"Unit_{actorId}", parent, 0f, 0f, RootWidth, RootHeight);
            _artLeaseOwner = _root.gameObject.AddComponent<MmorpgClient.World.QdaoHdSpriteLeaseOwner>();
            _idleActionLeaseOwner = _root.gameObject.AddComponent<BattleActionSpriteLeaseOwner>();
            _artLeaseOwner.OnAppearanceRejected = () => { if (!_destroyed) ResolveAppearance(); };
            _root.pivot = new Vector2(0.5f, 1f - GroundY / RootHeight); // pivot 落在脚底
            _group = _root.gameObject.AddComponent<CanvasGroup>();

            // 目标高亮环(脚底,最底层)
            var ring = BattleArtCatalog.LoadSpawnRing(teamIsMine) ?? BattleArtCatalog.ShadowSprite;
            _ring = QdaoUguiFactory.CreateImage("Ring", _root, RootWidth * 0.5f - 110f, GroundY - 55f, 220f, 110f, ring);
            _ring.preserveAspect = false;
            _ring.gameObject.SetActive(false);

            // B2 脚底五行阵纹排面贴图（纯视觉零数值，中心半透不遮脚底）
            _formationSkin = QdaoUguiFactory.CreateImage("FormationSkin", _root, RootWidth * 0.5f - 128f, GroundY - 64f, 256f, 128f, null);
            _formationSkin.preserveAspect = true;
            _formationSkin.raycastTarget = false;
            _formationSkin.gameObject.SetActive(false);

            // 脚底暖棕接触阴影（与大世界 QdaoBoySpriteAnimator.ShadowColor 及八卦台左上日光方向保持一致）
            _shadow = QdaoUguiFactory.CreateImage("Shadow", _root, RootWidth * 0.5f - 58f, GroundY - 20f, 124f, 44f,
                BattleArtCatalog.ShadowSprite);
            _shadow.color = new Color(0.16f, 0.12f, 0.08f, 0.60f);

            // 角色本体:pivot 底中,落在脚底
            _body = QdaoUguiFactory.CreateImage("Body", _root, 0f, 0f, PlayerHeight, PlayerHeight, null);
            _bodyRect = _body.rectTransform;
            _bodyRect.pivot = new Vector2(0.5f, 0f);
            _bodyRect.anchoredPosition = new Vector2(RootWidth * 0.5f, _bodyBaseY);
            _body.preserveAspect = true;

            // 闪白覆盖层(加色材质;shader 缺失时退回 alpha 白闪)
            var flashRect = QdaoUguiFactory.CreateStretch("Flash", _body.transform, Vector4.zero);
            _flash = flashRect.gameObject.AddComponent<Image>();
            _flash.raycastTarget = false;
            _flash.preserveAspect = true;
            _flash.color = new Color(1f, 1f, 1f, 0f);
            var flashMat = BattleArtCatalog.FlashMaterial;
            if (flashMat != null) _flash.material = flashMat;

            // 点击区(透明)
            _hitArea = QdaoUguiFactory.CreateImage("Hit", _root, RootWidth * 0.5f - 80f, GroundY - 240f, 160f, 240f, null, true);
            _hitArea.color = new Color(1f, 1f, 1f, 0f);
            var button = _hitArea.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => onClicked?.Invoke(ActorId));

            // 名牌根:独立名牌层(立绘/特效之上)+ 跟随组件;没给名牌层时退回挂在根下(坐标系与根一致)
            _plate = QdaoUguiFactory.CreateRect($"Plate_{actorId}", plateParent != null ? plateParent : _root, 0f, 0f, RootWidth, RootHeight);
            if (plateParent != null)
            {
                _plate.pivot = _root.pivot;
                _plate.anchoredPosition = _root.anchoredPosition;
                _plateGroup = _plate.gameObject.AddComponent<CanvasGroup>();
                var follower = _plate.gameObject.AddComponent<BattlePlateFollower>();
                follower.Bind(_root, _group, _plateGroup, onNameClicked != null || onBuffsClicked != null);
            }

            // 头顶 HP/MP 细条(y 由 LayoutOverhead 按立绘可见顶点定)
            float barX = RootWidth * 0.5f - BarWidth * 0.5f;
            var hpBg = BattleUiWidgets.CreatePanel("HpBg", _plate, barX, 36f, BarWidth, HpBarHeight, BattleUiStyle.BarBg, false);
            _hpBgRect = hpBg.rectTransform;
            var shieldBg = BattleUiWidgets.CreatePanel("ShieldBg", _plate, barX, 29f, BarWidth, ShieldBarHeight,
                QdaoUguiTheme.Html("#9E804E"), false);
            SeasonEconomyUiArt.ApplyFixedControlSprite(shieldBg,
                SeasonEconomyUiArt.LoadNewPlayReviewControl("shield_track"), QdaoUguiTheme.Html("#9E804E"));
            _shieldBgRect = shieldBg.rectTransform;
            var shieldFill = BattleUiWidgets.CreatePanel("ShieldFill", shieldBg.transform, 1f, 1f, 0f, ShieldBarHeight - 2f,
                QdaoUguiTheme.Html("#59C5B3"), false);
            SeasonEconomyUiArt.ApplyFixedControlSprite(shieldFill,
                SeasonEconomyUiArt.LoadNewPlayReviewControl("shield_fill"), QdaoUguiTheme.Html("#59C5B3"));
            _shieldFillRect = shieldFill.rectTransform;
            shieldBg.gameObject.SetActive(false);
            _hpGhost = BattleUiWidgets.CreatePanel("HpGhost", hpBg.transform, 1f, 1f, BarWidth - 2f, HpBarHeight - 2f,
                new Color(1f, 0.55f, 0.45f, 0.85f), false);
            _hpGhostRect = _hpGhost.rectTransform;
            _hpFill = BattleUiWidgets.CreatePanel("HpFill", hpBg.transform, 1f, 1f, BarWidth - 2f, HpBarHeight - 2f, BattleUiStyle.HpFill, false);
            _hpFillRect = _hpFill.rectTransform;
            var mpBg = BattleUiWidgets.CreatePanel("MpBg", _plate, barX, 46f, BarWidth, MpBarHeight, BattleUiStyle.BarBg, false);
            _mpBgRect = mpBg.rectTransform;
            _mpFill = BattleUiWidgets.CreatePanel("MpFill", mpBg.transform, 1f, 1f, BarWidth - 2f, MpBarHeight - 2f, BattleUiStyle.MpFill, false);
            _mpFillRect = _mpFill.rectTransform;

            // buff 图标行(条上方,左对齐)与蓄力脉冲徽标(Buff 行上方)
            _buffRow = QdaoUguiFactory.CreateRect("Buffs", _plate, barX, 4f, BarWidth + 60f, BuffIconSize + 2f);
            if (onBuffsClicked != null)
            {
                _buffStatusButton = QdaoUguiFactory.CreateHitButton("InspectBuffs", _buffRow, -4f, -8f, 44f, 44f);
                _buffStatusButton.onClick.AddListener(() => onBuffsClicked(ActorId));
                _buffStatusButton.gameObject.SetActive(false);
            }
            if (onNameClicked != null)
            {
                var nameHit = QdaoUguiFactory.CreateHitButton("InspectName", _plate,
                    NameAnchor.x, -NameAnchor.y - 5f, 220f, 44f);
                nameHit.onClick.AddListener(() => onNameClicked(ActorId));
            }
            _chargePlate = BattleUiWidgets.CreatePanel("ChargingBadge", _plate, RootWidth * 0.5f - 88f, -24f, 176f, 24f,
                new Color(0.56f, 0.15f, 0.13f, 0.94f), false);
            _chargePlate.raycastTarget = false;
            var chargeIcon = Resources.Load<Sprite>("UI/Ugui/Battle/Build/charge_badge")
                ?? SeasonEconomyUiArt.LoadBossTrialV2Icon("icon_charging");
            _chargeIcon = QdaoUguiFactory.CreateImage("ChargingIcon", _chargePlate.transform, 4f, 3f, 18f, 18f,
                chargeIcon ?? BattleArtCatalog.RingSprite);
            _chargeIcon.preserveAspect = true;
            _chargeIcon.color = chargeIcon != null ? Color.white : QdaoUguiTheme.Html("#EAC075");
            const float chargeTextX = 24f;
            _chargeLabel = QdaoUguiFactory.CreateText("ChargingLabel", _chargePlate.transform,
                chargeTextX, 0f, 176f - chargeTextX - 4f, 24f, string.Empty, 13f, QdaoUguiTheme.Html("#FFE6A0"), TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyEmphasisTypography(_chargeLabel, true);
            _chargeLabel.enableAutoSizing = true;
            _chargeLabel.fontSizeMin = 10f;
            _chargeLabel.fontSizeMax = 13f;
            _chargeLabel.raycastTarget = false;
            _chargePlate.gameObject.SetActive(false);

            // 名字固定在脚下，触控区与立绘的出手切换区独立。
            _name = QdaoUguiFactory.CreateText("Name", _plate, NameAnchor.x, -NameAnchor.y, 220f, 34f, string.Empty, 24f,
                NameColor(false), TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyEmphasisTypography(_name, true);
            BattleUiWidgets.ApplyOutline(_name, 0.26f, new Color32(0, 0, 0, 235));

            // 状态徽标(防御/阵亡/逃离):条右侧
            _badgePlate = BattleUiWidgets.CreatePanel("Badge", _plate, barX + BarWidth + 6f, 58f, 44f, 24f,
                BattleUiStyle.PanelBg, false);
            _badgeText = QdaoUguiFactory.CreateText("BadgeText", _badgePlate.transform, 0f, 0f, 44f, 24f, string.Empty, 16f,
                BattleUiStyle.WarnText, TextAlignmentOptions.Center);
            _badgePlate.gameObject.SetActive(false);

            // 公开预告目标与护卫保全标记挂在独立名牌层，跟随单位与血条（优先使用 SeasonEconomyV1 专属无字素材）。
            var coreBadge = Resources.Load<Sprite>("UI/Ugui/CoreLoopV1/badge");
            var targetLockArt = SeasonEconomyUiArt.LoadControl("target_lock_marker");
            if (targetLockArt != null)
            {
                _coreTargetMarker = QdaoUguiFactory.CreateImage("CoreTelegraphTarget", _plate,
                    barX + BarWidth * 0.5f - 66f, -46f, 132f, 83f, targetLockArt);
                _coreTargetMarker.preserveAspect = true;
                _coreTargetMarker.color = Color.white;
                _coreTargetLabel = QdaoUguiFactory.CreateText("CoreTelegraphTargetLabel", _plate,
                    barX + BarWidth * 0.5f - 48f, -5f, 96f, 18f, UiText.Get(UiTextIds.UI_BATTLE_0231), 13f, QdaoUguiTheme.Html("#FFF3D6"), TextAlignmentOptions.Center);
                _coreTargetLabel.enableAutoSizing = true;
                _coreTargetLabel.fontSizeMin = 10f;
                _coreTargetLabel.fontSizeMax = 13f;
            }
            else
            {
                _coreTargetMarker = QdaoUguiFactory.CreateImage("CoreTelegraphTarget", _plate,
                    barX - 38f, 8f, 28f, 28f, coreBadge);
                _coreTargetMarker.color = QdaoUguiTheme.Html("#B34337");
                _coreTargetLabel = QdaoUguiFactory.CreateText("CoreTelegraphTargetLabel", _plate,
                    barX - 4f, 6f, BarWidth + 8f, 24f, UiText.Get(UiTextIds.UI_BATTLE_0231), 16f, QdaoUguiTheme.Html("#FFE6C8"), TextAlignmentOptions.Center);
            }
            _coreTargetMarker.raycastTarget = false;
            _coreTargetMarker.gameObject.SetActive(false);
            QdaoUguiTheme.ApplyEmphasisTypography(_coreTargetLabel, true);
            _coreTargetLabel.raycastTarget = false;
            _coreTargetLabel.gameObject.SetActive(false);

            var guardShieldArt = SeasonEconomyUiArt.LoadIcon("badge_protect_guard");
            _coreGuardMarker = QdaoUguiFactory.CreateImage("CoreProtectedGuard", _plate,
                barX + BarWidth + 8f, 4f, guardShieldArt != null ? 40f : 28f, guardShieldArt != null ? 40f : 28f,
                guardShieldArt ?? coreBadge);
            _coreGuardMarker.preserveAspect = true;
            _coreGuardMarker.color = guardShieldArt != null ? Color.white : QdaoUguiTheme.Html("#C19A4B");
            _coreGuardMarker.raycastTarget = false;
            _coreGuardMarker.gameObject.SetActive(false);
            _coreGuardLabel = QdaoUguiFactory.CreateText("CoreProtectedGuardLabel", _plate,
                barX + BarWidth + 2f, 4f, 52f, 18f, UiText.Get(UiTextIds.UI_BATTLE_0522), 14f, QdaoUguiTheme.Html("#FFF3D6"), TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyEmphasisTypography(_coreGuardLabel, true);
            _coreGuardLabel.raycastTarget = false;
            _coreGuardLabel.gameObject.SetActive(false);

            _targetFocusPlate = BattleUiWidgets.CreatePanel("TargetFocusPlate", _plate, barX - 2f, 4f, BarWidth + 4f, 24f,
                BattleUiStyle.PanelBg, false);
            _targetFocusPlate.raycastTarget = false;
            _targetFocusIcon = QdaoUguiFactory.CreateImage("TargetFocusIcon", _targetFocusPlate.transform,
                4f, 3f, 18f, 18f, null);
            _targetFocusIcon.preserveAspect = true;
            _targetFocusIcon.raycastTarget = false;
            _targetFocusIcon.gameObject.SetActive(false);
            _targetFocusLabel = QdaoUguiFactory.CreateText("TargetFocusLabel", _targetFocusPlate.transform,
                2f, 0f, BarWidth, 24f, string.Empty, 14f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyEmphasisTypography(_targetFocusLabel, true);
            _targetFocusLabel.raycastTarget = false;
            _targetFocusPlate.gameObject.SetActive(false);

            _tacticalPingPlate = BattleUiWidgets.CreatePanel("TacticalPingPlate", _plate,
                barX + (BarWidth - 88f) * 0.5f + 10f, 4f, 84f, 26f, SeasonEconomyUiArt.BattleArenaPaper, false);
            _tacticalPingPlate.raycastTarget = false;
            _tacticalPingIcon = QdaoUguiFactory.CreateImage("TacticalPingIcon", _tacticalPingPlate.transform,
                -14f, -6f, 38f, 38f, null);
            _tacticalPingIcon.preserveAspect = true;
            _tacticalPingIcon.color = Color.white;
            _tacticalPingIcon.raycastTarget = false;
            _tacticalPingIcon.gameObject.SetActive(false);
            _tacticalPingLabel = QdaoUguiFactory.CreateText("TacticalPingLabel", _tacticalPingPlate.transform,
                24f, 0f, 58f, 26f, string.Empty, 15f, SeasonEconomyUiArt.BattleArenaInk, TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyEmphasisTypography(_tacticalPingLabel, true);
            _tacticalPingLabel.raycastTarget = false;
            _tacticalPingPlate.gameObject.SetActive(false);

            ApplyBodySprite(null, false);
        }

        /// <summary>
        /// 按立绘可见顶点排头顶块:MP 条底边贴着可见顶点上方 <see cref="OverheadGap"/>,
        /// 其上依次 HP 条、buff 行;徽标贴条右侧。缩放由根/名牌根统一施加,所以这里全是缩放 1 的根内坐标。
        /// </summary>
        private void LayoutOverhead()
        {
            float top = Mathf.Clamp(_visibleTop, MinVisibleTop, MaxVisibleTop);
            float mpY = GroundY - top - OverheadGap - MpBarHeight;
            float hpY = mpY - 2f - HpBarHeight;
            float shieldY = hpY - 2f - ShieldBarHeight;
            float buffY = (_hasShield ? shieldY : hpY) - 4f - (BuffIconSize + 2f);
            float chargeY = buffY - 26f;
            _hpY = _hasShield ? shieldY : hpY;
            if (_mpBgRect != null) _mpBgRect.anchoredPosition = new Vector2(_mpBgRect.anchoredPosition.x, -mpY);
            if (_hpBgRect != null) _hpBgRect.anchoredPosition = new Vector2(_hpBgRect.anchoredPosition.x, -hpY);
            if (_shieldBgRect != null) _shieldBgRect.anchoredPosition = new Vector2(_shieldBgRect.anchoredPosition.x, -shieldY);
            if (_buffRow != null) _buffRow.anchoredPosition = new Vector2(_buffRow.anchoredPosition.x, -buffY);
            if (_chargePlate != null) _chargePlate.rectTransform.anchoredPosition = new Vector2(_chargePlate.rectTransform.anchoredPosition.x, -chargeY);
            if (_badgePlate != null) _badgePlate.rectTransform.anchoredPosition = new Vector2(_badgePlate.rectTransform.anchoredPosition.x, -(hpY - 5f));
            if (_coreTargetMarker != null)
            {
                bool hasLockArt = _coreTargetMarker.rectTransform.sizeDelta.y > 40f;
                float markerY = hasLockArt ? (hpY - 82f) : (hpY - 35f);
                float labelY = hasLockArt ? (hpY - 41f) : (hpY - 36f);
                _coreTargetMarker.rectTransform.anchoredPosition =
                    new Vector2(_coreTargetMarker.rectTransform.anchoredPosition.x, -markerY);
                if (_coreTargetLabel != null) _coreTargetLabel.rectTransform.anchoredPosition =
                    new Vector2(_coreTargetLabel.rectTransform.anchoredPosition.x, -labelY);
            }
            if (_coreGuardMarker != null) _coreGuardMarker.rectTransform.anchoredPosition =
                new Vector2(_coreGuardMarker.rectTransform.anchoredPosition.x, -(hpY - 26f));
            if (_coreGuardLabel != null) _coreGuardLabel.rectTransform.anchoredPosition =
                new Vector2(_coreGuardLabel.rectTransform.anchoredPosition.x, -(hpY - 44f)); // 盾标正上方,避开条右侧徽标
            if (_targetFocusPlate != null) _targetFocusPlate.rectTransform.anchoredPosition =
                new Vector2(_targetFocusPlate.rectTransform.anchoredPosition.x, -(hpY - 66f)); // 夹在战术标记与预告短字之间,不压字
            if (_tacticalPingPlate != null) _tacticalPingPlate.rectTransform.anchoredPosition =
                new Vector2(_tacticalPingPlate.rectTransform.anchoredPosition.x, -(hpY - 92f));
        }

        public void SetCoreMarkers(bool telegraphTarget, bool protectedGuard, string targetLabel = null)
        {
            _coreTargetMarked = telegraphTarget;
            _coreGuardMarked = protectedGuard;
            if (!string.IsNullOrEmpty(targetLabel)) _coreTargetLabelText = targetLabel;
            bool showTarget = _coreTargetMarked && !IsDead && !Fled;
            if (_coreTargetMarker != null) _coreTargetMarker.gameObject.SetActive(showTarget);
            if (_coreTargetLabel != null)
            {
                _coreTargetLabel.text = _coreTargetLabelText;
                _coreTargetLabel.gameObject.SetActive(showTarget);
            }
            bool showGuard = _coreGuardMarked && !IsDead && !Fled;
            if (_coreGuardMarker != null) _coreGuardMarker.gameObject.SetActive(showGuard);
            if (_coreGuardLabel != null) _coreGuardLabel.gameObject.SetActive(showGuard);
        }

        public void SetTargetFocusTag(string label, bool isPrimaryFocus, bool showFocusIcon = true)
        {
            if (_targetFocusPlate == null || _targetFocusLabel == null) return;
            bool show = !string.IsNullOrEmpty(label) && !IsDead && !Fled;
            _targetFocusPlate.gameObject.SetActive(show);
            if (!show) return;
            _targetFocusLabel.text = label;
            _targetFocusLabel.color = isPrimaryFocus ? new Color(1f, 0.92f, 0.56f, 1f) : new Color(0.84f, 0.87f, 0.90f, 1f);
            _targetFocusPlate.color = isPrimaryFocus ? new Color(0.58f, 0.41f, 0.08f, 0.94f) : new Color(0.20f, 0.23f, 0.27f, 0.88f);
            if (_targetFocusIcon != null)
            {
                var focusIcon = showFocusIcon
                    ? SeasonEconomyUiArt.LoadBossTrialV2Icon(isPrimaryFocus ? "icon_focus" : "icon_splash")
                    : null;
                _targetFocusIcon.sprite = focusIcon;
                _targetFocusIcon.gameObject.SetActive(focusIcon != null);
                var labelRt = _targetFocusLabel.rectTransform;
                labelRt.anchoredPosition = new Vector2(focusIcon != null ? 24f : 2f, 0f);
                labelRt.sizeDelta = new Vector2(focusIcon != null ? BarWidth - 22f : BarWidth, 24f);
            }
        }

        public void SetTacticalPing(BattlePingKind kind)
        {
            if (_tacticalPingPlate == null || _tacticalPingLabel == null) return;
            string label = RankedFormatting.PingDisplayName(kind);
            bool show = !string.IsNullOrEmpty(label) && !IsDead && !Fled;
            _tacticalPingPlate.gameObject.SetActive(show);
            if (!show) return;
            _tacticalPingLabel.text = label;
            var sprite = SeasonEconomyUiArt.LoadRankedPlayV4Asset(RankedFormatting.PingAssetKey(kind));
            bool hasSprite = sprite != null;
            _tacticalPingPlate.color = hasSprite
                ? SeasonEconomyUiArt.BattleArenaPaper
                : kind switch
                {
                    BattlePingKind.BattlePingFocus => SeasonEconomyUiArt.BattleArenaVermilion,
                    BattlePingKind.BattlePingControl => SeasonEconomyUiArt.SkillControlColor,
                    BattlePingKind.BattlePingProtect => SeasonEconomyUiArt.BattleArenaJade,
                    BattlePingKind.BattlePingDispel => SeasonEconomyUiArt.BattleArenaAmber,
                    _ => SeasonEconomyUiArt.BattleArenaJade,
                };
            _tacticalPingLabel.color = hasSprite ? SeasonEconomyUiArt.BattleArenaInk : QdaoUguiTheme.Cream;
            if (_tacticalPingIcon != null)
            {
                _tacticalPingIcon.sprite = sprite;
                _tacticalPingIcon.color = Color.white;
                _tacticalPingIcon.gameObject.SetActive(hasSprite);
                var labelRt = _tacticalPingLabel.rectTransform;
                labelRt.anchoredPosition = new Vector2(hasSprite ? 24f : 4f, 0f);
                labelRt.sizeDelta = new Vector2(hasSprite ? 58f : 76f, 26f);
            }
        }

        // ── 布局 ────────────────────────────────────────────

        /// <summary>按舞台槽位摆放:脚底点 + 缩放(近大远小)。</summary>
        public void SetPlacement(Vector2 foot, float scale, int slot = -1)
        {
            FootPosition = foot;
            Scale = scale;
            if (slot >= 0) Slot = slot;
            if (_root == null) return;
            _root.anchoredPosition = new Vector2(foot.x, -foot.y);
            _root.localScale = new UnityEngine.Vector3(scale, scale, 1f);
            if (_plateGroup != null && _plate != null)
            {
                // 跟随组件下一帧 LateUpdate 才同步,这里先对齐,免得开局闪一帧
                _plate.anchoredPosition = _root.anchoredPosition;
                _plate.localScale = _root.localScale;
            }
        }

        /// <summary>绘制顺序:脚底 y 大的后画(调用方按 BattleStage.CompareDepth 排好序后依次调用);名牌同序。</summary>
        public void SetSiblingIndex(int index)
        {
            if (_root != null) _root.SetSiblingIndex(index);
            if (_plateGroup != null && _plate != null) _plate.SetSiblingIndex(index);
        }

        // ── 权威状态 ─────────────────────────────────────────

        /// <summary>按权威状态全量刷新名字、血蓝条、状态图标、徽标和外观。</summary>
        public void Apply(BattleActorState state)
        {
            if (state == null || _root == null) return;
            _lastState = state;
            ActorId = state.ActorId;
            TeamIndex = state.TeamIndex;
            _maxHealth = state.MaxHealth;
            _maxMana = state.MaxMana;
            _health = state.Attributes?.Health ?? 0;
            _mana = state.Attributes?.Mana ?? 0;

            bool wasMonster = IsMonster;
            uint prevMonster = MonsterTableId;
            uint prevPet = PetTableId;
            string previousCharacterId = CharacterId;
            IsMonster = state.ActorType == eBattleActorType.BattleActorTypeMonster;
            IsPet = state.ActorType == eBattleActorType.BattleActorTypePet;
            PetTableId = state.PetTableId;
            MonsterTableId = state.MonsterTableId;
            CharacterId = BattleArtCatalog.CharacterIdFor(state, playerId => AppBootstrap.Instance?.GameClient?.ResolveCharacterId(playerId));
            if ((_idleSprite == null && _skeletalRig == null) || wasMonster != IsMonster || prevMonster != MonsterTableId || prevPet != PetTableId || previousCharacterId != CharacterId)
            {
                RealtimeTween.Kill(_idleToken);
                ResolveAppearance();
            }

            bool allowNameToken = state.ActorType != eBattleActorType.BattleActorTypePlayer;
            string resolvedActorName = UiText.ResolveServerText(state.Name, allowLocalizedToken: allowNameToken);
            string name = string.IsNullOrEmpty(resolvedActorName)
                ? (IsMonster ? UiText.Format(UiTextIds.UI_BATTLE_0301,state.MonsterTableId) : IsPet ? UiText.Format(UiTextIds.UI_BATTLE_0511,state.PetTableId) : UiText.Format(UiTextIds.COMMON_PLAYER_FALLBACK_FMT,state.ActorId))
                : resolvedActorName;
            if (IsMonster && state.CapturePetTableId != 0)
                name = MmorpgClient.World.QdaoPetCatalog.Resolve(state.CapturePetTableId)?.PlayerFacingName ?? name;
            else if (IsMonster && BattleArtCatalog.IsGenericMonsterName(state.Name))
                name = BattleArtCatalog.ResolveMonsterDisplayName(state.MonsterTableId) ?? name;
            _name.text = IsSelf ? $"★{name}" : name;
            _name.color = NameColor(IsMonster);

            SetBarsImmediate();
            RebuildBuffIcons(state);
            RefreshStatusOverlay(state);
            if (_formationSkin != null)
            {
                var formSprite = state.FormationSkinId != 0u
                    ? MmorpgClient.UI.Ugui.Gameplay.AppearanceUiArt.LoadShowcaseById(state.FormationSkinId)
                    : null;
                _formationSkin.sprite = formSprite;
                _formationSkin.gameObject.SetActive(formSprite != null && !state.IsDead && !state.Fled);
            }

            bool dead = state.IsDead;
            bool captured = state.CapturedByPlayerId != 0;
            bool fled = state.Fled || captured;
            if (dead) ShowDeadMark();                     // 重连/跳过演出也保留倒地姿态
            if (!dead && IsDead) ReviveVisual();            // 复活(PVE 多回合复活)
            IsDead = dead;
            Fled = fled;
            if (captured) ShowBadge(UiText.Get(UiTextIds.UI_BATTLE_0512), BattleUiStyle.BuffCutText);
            else if (fled) ShowBadge(UiText.Get(UiTextIds.UI_BATTLE_0513), BattleUiStyle.BuffCutText);
            else if (dead) ShowBadge(UiText.Get(UiTextIds.UI_BATTLE_0514), BattleUiStyle.DamageText);
            else if (state.IsDefending) ShowBadge(UiText.Get(UiTextIds.UI_JUBAOZHAI_0312), BattleUiStyle.WarnText);
            else HideBadge();

            // 人物倒地后保留模型与阵位供复生选择；宝宝死亡隐藏，但逻辑实例仍保留。
            _group.alpha = (dead || fled) && IsPet || captured ? 0f : fled ? 0.4f : 1f;
            SetCoreMarkers(_coreTargetMarked, _coreGuardMarked);
            SetHighlight(SlotHighlight.None);
            if (!dead && !fled && !_actionActive && !RealtimeTween.IsTweening(_idleToken)) PlayIdle();
        }

        /// <summary>回合播放期间按 target_health_after 刷 HP(带缓动与掉血虚影)。</summary>
        public void SetHealthDuringPlayback(ulong current)
        {
            ulong prev = _health;
            _health = current;
            float ratio = Ratio(current, _maxHealth);
            RealtimeTween.Kill(_hpFillRect);
            RealtimeTween.Kill(_hpGhostRect);
            float fromW = _hpFillRect != null ? _hpFillRect.sizeDelta.x : 0f;
            float toW = (BarWidth - 2f) * ratio;
            Tween(fromW, toW, 0.15f, RealtimeEase.QuadOut, t => SetWidth(_hpFillRect, t.Value.x)).SetTarget(_hpFillRect);
            if (current < prev)
            {
                // 虚影停留 0.3s 再缩,形成"刚掉的血"残留(按倍率缩放)
                float ghostFrom = _hpGhostRect != null ? _hpGhostRect.sizeDelta.x : fromW;
                RealtimeTween.To(Mathf.Max(ghostFrom, fromW), toW, BattleTempo.Scale(0.4f)).SetDelay(BattleTempo.Scale(0.3f)).SetEase(RealtimeEase.QuadOut)
                    .SetIgnoreEngineTimeScale(true).SetTarget(_hpGhostRect)
                    .OnUpdate((RealtimeTweenCallback1)(t => SetWidth(_hpGhostRect, t.Value.x)));
            }
            else
            {
                SetWidth(_hpGhostRect, toW);
            }
            _hpFill.color = ratio < 0.3f ? BattleUiStyle.DamageText : BattleUiStyle.HpFill;
        }

        /// <summary>回合播放期间刷 MP(target_mana_after / 施法耗蓝)。</summary>
        public void SetManaDuringPlayback(ulong current)
        {
            _mana = current;
            float toW = (BarWidth - 2f) * Ratio(current, _maxMana);
            RealtimeTween.Kill(_mpFillRect);
            float fromW = _mpFillRect != null ? _mpFillRect.sizeDelta.x : 0f;
            Tween(fromW, toW, 0.2f, RealtimeEase.QuadOut, t => SetWidth(_mpFillRect, t.Value.x)).SetTarget(_mpFillRect);
        }

        public void SetMaxHealthDuringPlayback(ulong maximum)
        {
            if (maximum == 0) return;
            _maxHealth = maximum;
            SetBarsImmediate();
        }

        public void ReviveDuringPlayback(ulong health, ulong maximum)
        {
            KillActionTweens();
            IsDead = false;
            Fled = false;
            ReviveVisual();
            if (_group != null) _group.alpha = 1f;
            HideBadge();
            SetMaxHealthDuringPlayback(maximum);
            SetHealthDuringPlayback(health);
            PlayIdle();
        }

        public void ReturnDuringPlayback()
        {
            if (IsDead) return;
            KillActionTweens();
            Fled = false;
            ReviveVisual();
            if (_group != null) _group.alpha = 1f;
            HideBadge();
            PlayIdle();
        }

        /// <summary>人物保留可选中的倒地模型；宝宝死亡隐藏，复生或新快照可重新显示。</summary>
        public void ShowDeadMark()
        {
            IsDead = true;
            KillActionTweens();
            ShowBadge(UiText.Get(UiTextIds.UI_BATTLE_0514), BattleUiStyle.DamageText);
            if (_group != null) _group.alpha = IsPet ? 0f : 1f;
            if (_body != null) _body.color = new Color(0.45f, 0.45f, 0.5f, 1f);
            _skeletalRig?.SetTint(new Color(0.45f, 0.45f, 0.5f, 1f));
            if (_bodyRect != null && !IsPet)
            {
                _bodyRect.localRotation = Quaternion.Euler(0f, 0f, TeamIsMine ? -75f : 75f);
                _bodyRect.anchoredPosition = new Vector2(RootWidth * 0.5f, _bodyBaseY - 12f);
            }
        }

        public void SetHighlight(SlotHighlight highlight)
        {
            _highlight = highlight;
            if (_ring == null) return;
            switch (highlight)
            {
                case SlotHighlight.Targetable:
                    _ring.gameObject.SetActive(true);
                    _ring.color = new Color(1f, 0.9f, 0.45f, 0.75f);
                    break;
                case SlotHighlight.Selected:
                    _ring.gameObject.SetActive(true);
                    _ring.color = new Color(1f, 0.35f, 0.25f, 0.95f);
                    break;
                default:
                    _ring.gameObject.SetActive(false);
                    break;
            }
        }

        // ── 动作 API ─────────────────────────────────────────

        /// <summary>待机:呼吸缩放 ±2%(或 idle 帧条 6fps 循环)。死亡/逃离不播。</summary>
        public void PlayIdle()
        {
            if (_root == null || IsDead || Fled) return;
            KillActionTweens();
            RealtimeTween.Kill(_idleToken);
            RestoreIdleSprite();
            ResetBodyTransform();
            if (_skeletalRig != null)
            {
                _skeletalRig.SetFacingEast(_facingEast);
                _skeletalRig.SetPlaybackSpeed(1f / Mathf.Max(0.1f, BattleTempo.Scale(1f)));
                _skeletalRig.PlayIdle();
                return;
            }
            if (_idleStrip != null && _idleStrip.Count > 1)
            {
                var strip = _idleStrip;
                RealtimeTween.To(0f, strip.Count, strip.DurationSeconds).SetEase(RealtimeEase.Linear).SetRepeat(-1)
                    .SetIgnoreEngineTimeScale(true).SetTarget(_idleToken)
                    .OnUpdate((RealtimeTweenCallback1)(t => SetFrame(strip, t.Value.x)));
                return;
            }
            RealtimeTween.To(1f, 1.02f, 0.9f).SetEase(RealtimeEase.SineInOut).SetRepeat(-1, true)
                .SetIgnoreEngineTimeScale(true).SetTarget(_idleToken)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (_bodyRect == null) { RealtimeTween.Kill(_idleToken); return; }
                    _bodyRect.localScale = new UnityEngine.Vector3(_mirrored ? -1f : 1f, t.Value.x, 1f);
                }));
        }

        /// <summary>
        /// 冲刺攻击:冲到目标前方(残影)→ 挥击(命中时刻 = <see cref="AttackHitDelaySeconds"/>,回调 onHit)→ 回位。
        /// 有 attack 帧条则挥击段切帧,命中帧触发 onHit。
        /// </summary>
        public void PlayAttackLunge(Vector2 targetFoot, Action onHit = null)
        {
            if (_root == null || IsDead) return;
            BeginAction();

            var from = FootPosition;
            var dir = targetFoot - from;
            float dist = dir.magnitude;
            var dest = dist > 1f ? targetFoot - dir / dist * LungeStopDistance : from;
            // 2D 骨骼启用时禁止加载旧版序列帧，避免拐进 PlayArchivedAttack 改写 _bodyRect 或叠画旧图/残影。
            var strip = _skeletalRig != null
                ? null
                : UsesMonsterArt
                    ? BattleArtCatalog.LoadMonsterAction(MonsterTableId, "attack", _facingEast)
                    : BattleArtCatalog.LoadCharacterAction(CharacterId, "attack", _facingEast);
            _actionStrip = strip; // Retain while approaching; cancellation must release the pending swing too.
            float swingSeconds = strip?.UseWorldGeometry == true ? strip.DurationSeconds : 0.3f;
            float returnStart = AttackReturnStart(swingSeconds);
            BeginMovementWalk(from, dest.x >= from.x);
            if (strip?.UseWorldGeometry == true)
            {
                PlayArchivedAttack(strip, from, dest, returnStart, onHit);
                return;
            }

            // 1) 冲刺 0.22s + 残影
            Tween(0f, 1f, AttackApproachSeconds, RealtimeEase.QuadOut, t =>
            {
                if (_root == null) return;
                var p = Vector2.LerpUnclamped(from, dest, t.Value.x);
                _root.anchoredPosition = new Vector2(p.x, -p.y);
                AdvanceMovementWalk(p);
            });
            Delay(0.07f, () => SpawnAfterimage());
            Delay(0.14f, () => SpawnAfterimage());

            // 2) 挥击(0.22s 起,命中 0.32s)
            Delay(AttackApproachSeconds, () =>
            {
                StopMovementWalk();
                if (_root == null) return;
                if (_skeletalRig != null)
                {
                    _skeletalRig.SetFacingEast(_facingEast);
                    _skeletalRig.SetPlaybackSpeed(1f / Mathf.Max(0.1f, BattleTempo.Scale(1f)));
                    bool fired = false;
                    _skeletalRig.PlayAttack(() => { if (!fired) { fired = true; onHit?.Invoke(); } });
                    Delay(0.24f, () => { if (!fired) { fired = true; onHit?.Invoke(); } });
                }
                else if (strip != null && strip.Count > 0)
                {
                    int hitFrame = EventFrameFor(strip, 3, AttackHitDelaySeconds - AttackApproachSeconds);
                    bool fired = false;
                    PlayStrip(strip, swingSeconds, frame =>
                    {
                        if (!fired && frame >= hitFrame) { fired = true; onHit?.Invoke(); }
                    }, () => { if (!fired) { fired = true; onHit?.Invoke(); } });
                }
                else
                {
                    float tilt = _facingEast ? -18f : 18f;
                    Tween(0f, 1f, 0.1f, RealtimeEase.QuadOut, t =>
                    {
                        if (_bodyRect == null) return;
                        float k = t.Value.x;
                        _bodyRect.localRotation = Quaternion.Euler(0f, 0f, tilt * k);
                        _bodyRect.localScale = new UnityEngine.Vector3((_mirrored ? -1f : 1f) * (1f + 0.12f * k), 1f + 0.12f * k, 1f);
                    }, () =>
                    {
                        onHit?.Invoke();
                        Tween(1f, 0f, 0.12f, RealtimeEase.QuadIn, t =>
                        {
                            if (_bodyRect == null) return;
                            float k = t.Value.x;
                            _bodyRect.localRotation = Quaternion.Euler(0f, 0f, tilt * k);
                            _bodyRect.localScale = new UnityEngine.Vector3((_mirrored ? -1f : 1f) * (1f + 0.12f * k), 1f + 0.12f * k, 1f);
                        });
                    });
                }
            });

            // 3) 回位 0.25s(0.55s 起),结束回 idle;整段 = AttackActionSeconds ≤ TurnPlan.AttackSeconds
            Delay(returnStart, () =>
            {
                if (_root == null) return;
                ResetBodyTransform();
                _root.anchoredPosition = new Vector2(dest.x, -dest.y);
                BeginMovementWalk(dest, from.x >= dest.x);
                Tween(0f, 1f, AttackReturnSeconds, RealtimeEase.QuadIn, t =>
                {
                    if (_root == null) return;
                    var p = Vector2.LerpUnclamped(dest, from, t.Value.x);
                    _root.anchoredPosition = new Vector2(p.x, -p.y);
                    AdvanceMovementWalk(p);
                }, () => EndAction());
            });
        }

        // One clock prevents nested delay/tween creation from adding a frame of drift per phase
        // at accelerated battle speeds. The sequencer's budget uses this exact total duration.
        private void PlayArchivedAttack(StripAnim strip, Vector2 from, Vector2 dest, float returnStart, Action onHit)
        {
            float swingSeconds = strip.DurationSeconds;
            float total = returnStart + AttackReturnSeconds;
            int hitFrame = EventFrameFor(strip, 3, AttackHitDelaySeconds - AttackApproachSeconds);
            int revision = _actionRevision;
            bool approached = false, returned = false, hit = false, ghostA = false, ghostB = false;
            Tween(0f, total, total, RealtimeEase.Linear, t =>
            {
                if (_root == null || revision != _actionRevision) return;
                float elapsed = t.Value.x;
                if (elapsed < AttackApproachSeconds)
                {
                    float progress = elapsed / AttackApproachSeconds;
                    var position = Vector2.LerpUnclamped(from, dest, 1f - (1f - progress) * (1f - progress));
                    _root.anchoredPosition = new Vector2(position.x, -position.y);
                    AdvanceMovementWalk(position);
                    if (!ghostA && elapsed >= .07f) { ghostA = true; SpawnAfterimage(); }
                    if (!ghostB && elapsed >= .14f) { ghostB = true; SpawnAfterimage(); }
                    return;
                }
                if (!approached)
                {
                    approached = true;
                    StopMovementWalk();
                    _root.anchoredPosition = new Vector2(dest.x, -dest.y);
                }
                if (_actionStrip == strip)
                {
                    int frame = strip.FrameIndexAt((elapsed - AttackApproachSeconds) / swingSeconds);
                    DisplaySprite(strip.Frames[frame], strip.Mirrored, true);
                    if (!hit && frame >= hitFrame)
                    {
                        hit = true;
                        onHit?.Invoke();
                        if (revision != _actionRevision) return;
                    }
                    if (elapsed >= AttackApproachSeconds + swingSeconds) StopActionStrip();
                }
                if (elapsed < returnStart) return;
                if (!returned)
                {
                    returned = true;
                    BeginMovementWalk(dest, from.x >= dest.x);
                }
                float back = Mathf.Clamp01((elapsed - returnStart) / AttackReturnSeconds);
                var returning = Vector2.LerpUnclamped(dest, from, back * back);
                _root.anchoredPosition = new Vector2(returning.x, -returning.y);
                AdvanceMovementWalk(returning);
            }, () => { if (revision == _actionRevision) EndAction(); });
        }

        /// <summary>施法:已验收人物动作与脚底 cast_charge 聚气，人物释放事件回调 onRelease。</summary>
        public void PlayCast(Action onRelease = null)
        {
            if (_root == null || IsDead) return;
            BeginAction();

            SpawnFx("cast_charge", true, 300f);

            if (_skeletalRig != null)
            {
                _skeletalRig.SetFacingEast(_facingEast);
                _skeletalRig.SetPlaybackSpeed(1f / Mathf.Max(0.1f, BattleTempo.Scale(1f)));
                bool fired = false;
                _skeletalRig.PlayCast(() => { if (!fired) { fired = true; onRelease?.Invoke(); } });
                Delay(CastReleaseDelaySeconds, () => { if (!fired) { fired = true; onRelease?.Invoke(); } });
                Delay(CastActionSeconds, () => EndAction());
                return;
            }

            var strip = UsesMonsterArt
                ? BattleArtCatalog.LoadMonsterAction(MonsterTableId, "cast", _facingEast)
                : BattleArtCatalog.LoadCharacterAction(CharacterId, "cast", _facingEast);

            if (strip != null && strip.Count > 0)
            {
                int hitFrame = EventFrameFor(strip, 3, CastReleaseDelaySeconds);
                bool fired = false;
                PlayStrip(strip, strip.UseWorldGeometry ? strip.DurationSeconds : 0.7f, frame =>
                {
                    if (!fired && frame >= hitFrame) { fired = true; onRelease?.Invoke(); }
                }, () =>
                {
                    if (!fired) { fired = true; onRelease?.Invoke(); }
                    EndAction();
                });
                return;
            }

            // 聚气:0.35s 放大 + 抬升;释放:0.45s;收势:0.55s 起 0.2s(整段 CastActionSeconds ≤ TurnPlan.CastSeconds)
            Tween(0f, 1f, 0.35f, RealtimeEase.QuadOut, t =>
            {
                if (_bodyRect == null) return;
                float k = t.Value.x;
                _bodyRect.localScale = new UnityEngine.Vector3((_mirrored ? -1f : 1f) * (1f + 0.06f * k), 1f + 0.06f * k, 1f);
                _bodyRect.anchoredPosition = new Vector2(RootWidth * 0.5f, _bodyBaseY + 10f * k);
            });
            FlashTint(new Color(1f, 0.85f, 0.4f, 1f), 0.45f, 0.8f);
            Delay(CastReleaseDelaySeconds, () => onRelease?.Invoke());
            Delay(CastSettleStartSeconds, () =>
            {
                Tween(1f, 0f, CastSettleSeconds, RealtimeEase.QuadIn, t =>
                {
                    if (_bodyRect == null) return;
                    float k = t.Value.x;
                    _bodyRect.localScale = new UnityEngine.Vector3((_mirrored ? -1f : 1f) * (1f + 0.06f * k), 1f + 0.06f * k, 1f);
                    _bodyRect.anchoredPosition = new Vector2(RootWidth * 0.5f, _bodyBaseY + 10f * k);
                }, () => EndAction());
            });
        }

        /// <summary>受击:闪白一帧 + 后仰位移(普通 8px / 暴击 16px,0.15s 回弹)+ 命中星爆;暴击额外缩放顿一下。</summary>
        public void PlayHit(bool isCrit)
        {
            if (_root == null || IsDead || Fled) return;
            BeginAction();

            var strip = _skeletalRig != null
                ? null
                : UsesMonsterArt
                    ? BattleArtCatalog.LoadMonsterAction(MonsterTableId, "hit", _facingEast)
                    : BattleArtCatalog.LoadCharacterAction(CharacterId, "hit", _facingEast);

            if (_skeletalRig == null) FlashWhite(isCrit ? 0.22f : 0.16f, isCrit ? 1f : 0.85f);
            SpawnFx("hit_star", false, isCrit ? 320f : 240f);
            if (_skeletalRig != null)
            {
                _skeletalRig.SetPlaybackSpeed(1f / Mathf.Max(0.1f, BattleTempo.Scale(1f)));
                _skeletalRig.PlayHit();
            }

            float push = (isCrit ? 16f : 8f) * (TeamIsMine ? 1f : -1f); // 远离战场中心
            var basePos = new Vector2(FootPosition.x, -FootPosition.y);
            Tween(0f, 1f, 0.06f, RealtimeEase.QuadOut, t =>
            {
                if (_root == null) return;
                _root.anchoredPosition = basePos + new Vector2(push * t.Value.x, 0f);
            }, () =>
            {
                Tween(1f, 0f, 0.15f, RealtimeEase.BackOut, t =>
                {
                    if (_root == null) return;
                    _root.anchoredPosition = basePos + new Vector2(push * t.Value.x, 0f);
                }, () =>
                {
                    if (_root != null) _root.anchoredPosition = basePos;
                    if (strip == null || strip.Count == 0) EndAction();
                });
            });

            if (strip != null && strip.Count > 0)
            {
                PlayStrip(strip, strip.UseWorldGeometry ? strip.DurationSeconds : 0.25f, null, EndAction);
            }
            else if (isCrit)
            {
                Tween(1.1f, 1f, 0.2f, RealtimeEase.QuadOut, t =>
                {
                    if (_bodyRect == null) return;
                    _bodyRect.localScale = new UnityEngine.Vector3((_mirrored ? -1f : 1f) * t.Value.x, t.Value.x, 1f);
                });
            }
        }

        /// <summary>闪避:侧移 24px 半透明再回位。</summary>
        public void PlayDodge()
        {
            if (_root == null) return;
            BeginAction();
            float side = TeamIsMine ? 24f : -24f;
            var basePos = new Vector2(FootPosition.x, -FootPosition.y);
            Tween(0f, 1f, 0.12f, RealtimeEase.QuadOut, t =>
            {
                if (_root == null) return;
                _root.anchoredPosition = basePos + new Vector2(side * t.Value.x, 0f);
                _group.alpha = 1f - 0.5f * t.Value.x;
            }, () =>
            {
                Tween(1f, 0f, 0.18f, RealtimeEase.QuadIn, t =>
                {
                    if (_root == null) return;
                    _root.anchoredPosition = basePos + new Vector2(side * t.Value.x, 0f);
                    _group.alpha = 1f - 0.5f * t.Value.x;
                }, () => { if (!IsDead) PlayIdle(); });
            });
        }

        /// <summary>死亡:灰化 + 倒地(旋转 75° + 下沉)+ 渐隐到 0(名牌随之消失),死亡消散特效;1.0s 后落终态。</summary>
        public void PlayDeath()
        {
            if (_root == null) return;
            BeginAction();
            IsDead = true;
            HideBadge();

            var strip = _skeletalRig != null
                ? null
                : UsesMonsterArt
                    ? BattleArtCatalog.LoadMonsterAction(MonsterTableId, "die", _facingEast)
                    : BattleArtCatalog.LoadCharacterAction(CharacterId, "die", _facingEast);
            if (IsPet) SpawnFx("death_dissolve", true, 300f);

            if (strip != null && strip.Count > 0)
            {
                PlayStrip(strip, 0.9f, null, () => ShowDeadMark());
                if (IsPet) Tween(1f, 0f, 1.0f, RealtimeEase.QuadIn, t => { if (_group != null) _group.alpha = t.Value.x; });
                return;
            }

            float fall = TeamIsMine ? -75f : 75f;
            var startColor = _body.color;
            var deadTint = new Color(0.45f, 0.45f, 0.5f, 1f);
            Tween(0f, 1f, 0.5f, RealtimeEase.QuadIn, t =>
            {
                if (_bodyRect == null) return;
                float k = t.Value.x;
                _bodyRect.localRotation = Quaternion.Euler(0f, 0f, fall * k);
                _bodyRect.anchoredPosition = new Vector2(RootWidth * 0.5f, _bodyBaseY - 12f * k);
                if (_skeletalRig != null) _skeletalRig.SetTint(Color.Lerp(Color.white, deadTint, k));
                else _body.color = Color.Lerp(startColor, deadTint, k);
            }, () =>
            {
                if (IsPet)
                    Tween(1f, 0f, 0.5f, RealtimeEase.QuadIn, t => { if (_group != null) _group.alpha = t.Value.x; },
                        () => ShowDeadMark());
                else ShowDeadMark();
            });
        }

        /// <summary>防御:金色护盾泡(闪金 + 轻微下蹲)+ "防" 徽标。</summary>
        public void PlayDefend()
        {
            if (_root == null || IsDead) return;
            BeginAction();
            ShowBadge(UiText.Get(UiTextIds.UI_JUBAOZHAI_0312), BattleUiStyle.WarnText);
            FlashTint(new Color(1f, 0.85f, 0.35f, 1f), 0.5f, 0.9f);
            Tween(0f, 1f, 0.12f, RealtimeEase.QuadOut, t =>
            {
                if (_bodyRect == null) return;
                float k = t.Value.x;
                _bodyRect.localScale = new UnityEngine.Vector3((_mirrored ? -1f : 1f) * (1f + 0.08f * k), 1f - 0.08f * k, 1f);
            }, () =>
            {
                Tween(1f, 0f, 0.2f, RealtimeEase.BackOut, t =>
                {
                    if (_bodyRect == null) return;
                    float k = t.Value.x;
                    _bodyRect.localScale = new UnityEngine.Vector3((_mirrored ? -1f : 1f) * (1f + 0.08f * k), 1f - 0.08f * k, 1f);
                }, () => EndAction());
            });
        }

        /// <summary>逃跑:成功 → 向阵营外侧冲出并淡到 0.2 且标记逃离;失败 → 起步又缩回 + 抖动。</summary>
        public void PlayCaptured()
        {
            StopAction();
            RealtimeTween.Kill(_idleToken);
            Fled = true;
            if (_group != null) _group.alpha = 0f;
        }

        public void PlayFlee(bool success)
        {
            if (_root == null || IsDead) return;
            BeginAction();
            var basePos = new Vector2(FootPosition.x, -FootPosition.y);
            // 我方在右下,向右下跑出;敌方向左上
            var dir = TeamIsMine ? new Vector2(1f, -0.35f).normalized : new Vector2(-1f, 0.35f).normalized;
            if (success)
            {
                Delay(0.05f, () => SpawnAfterimage());
                Delay(0.15f, () => SpawnAfterimage());
                Tween(0f, 1f, 0.45f, RealtimeEase.QuadIn, t =>
                {
                    if (_root == null) return;
                    float k = t.Value.x;
                    _root.anchoredPosition = basePos + dir * (320f * k);
                    if (_group != null) _group.alpha = 1f - 0.8f * k;
                }, () =>
                {
                    Fled = true;
                    ShowBadge(UiText.Get(UiTextIds.UI_BATTLE_0513), BattleUiStyle.BuffCutText);
                    if (_root != null) _root.anchoredPosition = basePos;
                    if (_group != null) _group.alpha = 0.4f;
                    RealtimeTween.Kill(_idleToken);
                });
                return;
            }
            Tween(0f, 1f, 0.18f, RealtimeEase.QuadOut, t =>
            {
                if (_root == null) return;
                _root.anchoredPosition = basePos + dir * (60f * t.Value.x);
            }, () =>
            {
                Tween(1f, 0f, 0.22f, RealtimeEase.BackOut, t =>
                {
                    if (_root == null) return;
                    _root.anchoredPosition = basePos + dir * (60f * t.Value.x);
                }, () => EndAction());
            });
        }

        /// <summary>获得 buff:脚下 buff_rise 光柱 + 图标弹入(权威状态到达前先占位)。</summary>
        public void PlayBuffGain(uint buffId)
        {
            if (_root == null) return;
            SpawnFx("buff_rise", true, 300f);
            FlashTint(new Color(0.55f, 0.85f, 1f, 1f), 0.35f, 0.7f);
            if (_buffRow == null || _buffIcons.Count >= MaxBuffIcons) return;
            float x = _buffIcons.Count * (BuffIconSize + 3f);
            var sprite = BattleArtCatalog.LoadBuffIcon(buffId);
            GameObject go;
            if (sprite != null)
            {
                var icon = QdaoUguiFactory.CreateImage($"Buff_{buffId}", _buffRow, x, 0f, BuffIconSize, BuffIconSize, sprite);
                icon.preserveAspect = true;
                go = icon.gameObject;
            }
            else
            {
                var plate = BattleUiWidgets.CreatePanel($"Buff_{buffId}", _buffRow, x, 0f, BuffIconSize, BuffIconSize,
                    new Color(0.16f, 0.24f, 0.42f, 0.95f), false);
                QdaoUguiFactory.CreateText("T", plate.transform, 0f, 0f, BuffIconSize, BuffIconSize,
                    buffId.ToString(), 12f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
                go = plate.gameObject;
            }
            _buffIcons.Add(go);
            RefreshBuffHitArea();
            var rect = (RectTransform)go.transform;
            rect.localScale = UnityEngine.Vector3.zero;
            RealtimeTween.To(0f, 1f, BattleTempo.Scale(0.28f)).SetEase(RealtimeEase.BackOut).SetIgnoreEngineTimeScale(true).SetTarget(go)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (go == null) { RealtimeTween.Kill(go); return; }
                    rect.localScale = new UnityEngine.Vector3(t.Value.x, t.Value.x, 1f);
                }));
        }

        /// <summary>失去 buff:灰闪一下(图标行由权威状态重建)。</summary>
        public void PlayBuffLose(uint buffId)
        {
            if (_root == null) return;
            FlashTint(new Color(0.6f, 0.6f, 0.65f, 1f), 0.3f, 0.6f);
        }

        /// <summary>
        /// 观战抢占/断线/跳过:杀掉本单位全部 tween,按最近权威状态复位(位置/缩放/透明/条/徽标),
        /// 活着的重新进 idle。
        /// </summary>
        public void ResetVisual()
        {
            if (_root == null || _destroyed) return;
            KillActionTweens();
            RealtimeTween.Kill(_idleToken);
            RealtimeTween.Kill(_hpFillRect);
            RealtimeTween.Kill(_hpGhostRect);
            RealtimeTween.Kill(_mpFillRect);
            if (_flash != null)
            {
                RealtimeTween.Kill(_flash);
                _flash.color = new Color(1f, 1f, 1f, 0f);
            }
            if (_body != null) _body.color = IsDead ? new Color(0.45f, 0.45f, 0.5f, 1f) : Color.white;
            if (_body != null && _idleSprite != null)
            {
                _body.sprite = _idleSprite;
                _flash.sprite = _idleSprite;
            }
            ResetBodyTransform();
            if (_lastState != null) Apply(_lastState);
            else
            {
                if (IsDead) ShowDeadMark();
                if (_group != null) _group.alpha = (IsDead || Fled) && IsPet ? 0f : Fled ? 0.4f : 1f;
                if (!IsDead && !Fled) PlayIdle();
            }
        }

        /// <summary>胜利:原地跳两下。</summary>
        public void PlayWin()
        {
            if (_root == null || IsDead || Fled) return;
            BeginAction();
            var strip = (_skeletalRig != null || UsesMonsterArt) ? null : BattleArtCatalog.LoadCharacterAction(CharacterId, "win", _facingEast);
            if (strip != null && strip.Count > 0)
            {
                PlayStrip(strip, 0.8f, null, () => EndAction());
                return;
            }
            RealtimeTween.To(0f, 28f, 0.2f).SetEase(RealtimeEase.QuadOut).SetRepeat(3, true)
                .SetIgnoreEngineTimeScale(true).SetTarget(this)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (_bodyRect == null) return;
                    _bodyRect.anchoredPosition = new Vector2(RootWidth * 0.5f, _bodyBaseY + t.Value.x);
                }))
                .OnComplete((RealtimeTweenCallback)(() => EndAction()));
        }

        // ── 旧接口兼容 ──────────────────────────────────────

        public void PlayShake() => PlayHit(false);

        public void PlayFlash(Color color) => FlashTint(color, 0.3f, 0.8f);

        /// <summary>兼容旧槽的文字飘字(挂在舞台层,不随本单位位移)。</summary>
        public void SpawnFloatText(string value, Color color, bool big)
        {
            if (_parent == null) return;
            var head = HeadPosition;
            BattleUiWidgets.SpawnFloatText(_owner, _parent, head.x - 170f, head.y - 40f, value, color, big);
        }

        // ── 数字 / 特效 ──────────────────────────────────────

        /// <summary>
        /// 伤害/治疗数字(digits 字集;缺字集退回 TMP 飘字):头顶弹出缩放 → 上飘 60px → 淡出,约 1.2s;
        /// xOffset/delay 用于群攻多目标错位。
        /// </summary>
        public void ShowNumber(long value, NumberKind kind, float xOffset = 0f, float delay = 0f,
            DamageNumberFocusMode focus = DamageNumberFocusMode.None)
        {
            if (_parent == null) return;
            if (Numbers != null)
            {
                var headPos = HeadPosition;
                Numbers.Show(new Vector2(headPos.x + xOffset, headPos.y), value, kind, delay, focus);
                return;
            }
            string variant = kind == NumberKind.Crit ? "crit" : kind == NumberKind.Heal ? "heal" : kind == NumberKind.Miss ? "miss" : "normal";
            var font = BattleArtCatalog.LoadDigits(variant);
            string text = DamageNumberLayout.FormatText(value, kind, focus);

            if (font == null || !font.CanRender(text))
            {
                Color color = kind == NumberKind.Heal ? BattleUiStyle.HealText
                    : kind == NumberKind.Miss ? BattleUiStyle.BuffCutText : BattleUiStyle.DamageText;
                if (delay > 0f) Delay(delay, () => SpawnFloatText(text, color, kind == NumberKind.Crit));
                else SpawnFloatText(text, color, kind == NumberKind.Crit);
                return;
            }

            float k = kind == NumberKind.Crit ? 0.95f : 0.72f; // 48×64 格 → 屏幕字高约 46 / 35
            float cellW = font.CellWidth * k, cellH = font.CellHeight * k;
            int glyphs = 0;
            foreach (char c in text) if (font.Lookup(c) != null) glyphs++;
            float total = Mathf.Max(cellW, glyphs * cellW * 0.86f);
            float boxW = total + 16f;
            float boxH = cellH + 10f;
            var head = HeadPosition;
            var center = new Vector2(head.x + xOffset, head.y - 70f - cellH * 0.5f);
            if (_parent is RectTransform layerRect)
            {
                float layerW = layerRect.sizeDelta.x > 100f ? layerRect.sizeDelta.x : layerRect.rect.width;
                float layerH = layerRect.sizeDelta.y > 100f ? layerRect.sizeDelta.y : layerRect.rect.height;
                if (layerW > 100f && layerH > 100f)
                {
                    center = MmorpgClient.UI.Viewport.ScreenBoundsClamper.ClampCenterTopDown(
                        center,
                        new Vector2(boxW * 1.5f, boxH * 1.5f),
                        Rect.MinMaxRect(0f, 90f, layerW, layerH),
                        paddingPx: 12f);
                }
            }
            var container = QdaoUguiFactory.CreateRect("Number", _parent, center.x - boxW * 0.5f, center.y - boxH * 0.5f, boxW, boxH);
            container.pivot = new Vector2(0.5f, 0.5f);
            container.anchoredPosition = new Vector2(center.x, -center.y);
            var group = container.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = delay > 0f ? 0f : 1f;

            float x = (boxW - total) * 0.5f;
            foreach (char c in text)
            {
                var sprite = font.Lookup(c);
                if (sprite == null) continue;
                QdaoUguiFactory.CreateImage($"D_{c}", container, x, 5f, cellW, cellH, sprite).preserveAspect = true;
                x += cellW * 0.86f;
            }

            var go = container.gameObject;
            var startPos = container.anchoredPosition;
            RealtimeTween.To(1.5f, 1f, 0.16f).SetDelay(delay).SetEase(RealtimeEase.BackOut).SetIgnoreEngineTimeScale(true).SetTarget(go)
                .OnStart((RealtimeTweenCallback)(() => { if (group != null) group.alpha = 1f; }))
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (go == null) { RealtimeTween.Kill(go); return; }
                    container.localScale = new UnityEngine.Vector3(t.Value.x, t.Value.x, 1f);
                }));
            RealtimeTween.To(0f, 1f, 1.15f).SetDelay(delay + 0.1f).SetEase(RealtimeEase.QuadOut).SetIgnoreEngineTimeScale(true).SetTarget(go)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (go == null) { RealtimeTween.Kill(go); return; }
                    float p = t.Value.x;
                    container.anchoredPosition = startPos + new Vector2(0f, 60f * p);
                    if (group != null) group.alpha = p < 0.6f ? 1f : 1f - (p - 0.6f) / 0.4f;
                }))
                .OnComplete((RealtimeTweenCallback)(() => { if (go != null) UnityEngine.Object.Destroy(go); }));
        }

        /// <summary>
        /// 在本单位上播一段特效帧条(Battle/Fx/&lt;fxId&gt;_strip):atFeet 用脚底锚点(pivot 取帧条 pivot),
        /// 否则贴胸口;缺图静默返回 0。返回时长(秒)。
        /// </summary>
        public float SpawnFx(string fxId, bool atFeet, float size = 300f)
        {
            if (_parent == null) return 0f;
            if (Fx != null)
                return Fx.Play(fxId, atFeet ? FootPosition : ChestPosition, size * Mathf.Max(0.6f, Scale), 0f, null, BattleFxPlayer.DefaultHitFrame, !_facingEast);
            var strip = BattleArtCatalog.LoadFx(fxId);
            if (strip == null || strip.Count == 0) return 0f;

            var anchor = atFeet ? FootPosition : ChestPosition;
            float top = anchor.y - size * (1f - strip.Pivot.y);
            float left = anchor.x - size * strip.Pivot.x;
            var image = QdaoUguiFactory.CreateImage($"Fx_{fxId}", _parent, left, top, size, size, strip.Frames[0]);
            image.preserveAspect = true;
            image.transform.SetAsLastSibling();
            var go = image.gameObject;
            float seconds = strip.DurationSeconds;
            RealtimeTween.To(0f, strip.Count, seconds).SetEase(RealtimeEase.Linear).SetIgnoreEngineTimeScale(true).SetTarget(go)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (go == null) { RealtimeTween.Kill(go); return; }
                    image.sprite = strip.FrameAt(t.Value.x / strip.Count);
                }))
                .OnComplete((RealtimeTweenCallback)(() => { if (go != null) UnityEngine.Object.Destroy(go); }));
            return seconds;
        }

        // ── 销毁 ────────────────────────────────────────────

        public void Destroy()
        {
            if (_destroyed) return;
            _destroyed = true;
            KillActionTweens();
            RealtimeTween.Kill(_idleToken);
            RealtimeTween.Kill(_hpFillRect);
            RealtimeTween.Kill(_hpGhostRect);
            RealtimeTween.Kill(_mpFillRect);
            if (_flash != null) RealtimeTween.Kill(_flash);
            if (_body != null) _body.sprite = null;
            if (_flash != null) _flash.sprite = null;
            _skeletalRig?.Dispose();
            _skeletalRig = null;
            _idleSprite = null;
            _idleStrip = null;
            if (_artLeaseOwner != null) _artLeaseOwner.Clear();
            if (_idleActionLeaseOwner != null) _idleActionLeaseOwner.Clear();
            if (_plateGroup != null && _plate != null) UnityEngine.Object.Destroy(_plate.gameObject);
            if (_root != null) UnityEngine.Object.Destroy(_root.gameObject);
        }

        // ── 内部:外观 ──────────────────────────────────────

        private void ResolveAppearance()
        {
            KillActionTweens();
            _idleStrip = null;
            bool wantCharacterRig = Application.isPlaying && !UsesMonsterArt && !UsesPetArt &&
                MmorpgClient.World.Qdao2DSkeletalRigCatalog.IsPureSkeletalCharacter(CharacterId);
            bool wantPetRig = Application.isPlaying && UsesPetArt &&
                MmorpgClient.World.Qdao2DSkeletalRigCatalog.HasPetRig(CharacterId);
            string monsterRigId = null;
            bool wantMonsterRig = Application.isPlaying && UsesMonsterArt &&
                MmorpgClient.World.Qdao2DSkeletalRigCatalog.TryResolveMonsterRigId(MonsterTableId, out monsterRigId);
            if (wantCharacterRig || wantPetRig || wantMonsterRig)
            {
                string rigKey = wantMonsterRig ? monsterRigId : CharacterId;
                if (_skeletalRig == null || _skeletalRig.CharacterId != rigKey)
                {
                    _skeletalRig?.Dispose();
                    _skeletalRig = wantMonsterRig
                        ? Battle2DRigRenderer.TryCreateMonster(monsterRigId, _bodyRect)
                        : wantPetRig
                            ? Battle2DRigRenderer.TryCreatePet(CharacterId, _bodyRect)
                            : Battle2DRigRenderer.TryCreate(CharacterId, _bodyRect);
                }
                if (_skeletalRig != null)
                {
                    _renderedCharacterId = rigKey;
                    _idleSprite = null;
                    _bodyHeight = PlayerHeight;
                    _mirrored = false;
                    _bodyBaseY = -GroundY - PlayerHeight * 0.06f;
                    if (_body != null) { _body.sprite = null; _body.enabled = false; }
                    if (_flash != null)
                    {
                        RealtimeTween.Kill(_flash);
                        _flash.sprite = null;
                        _flash.color = new Color(1f, 1f, 1f, 0f);
                        _flash.enabled = false;
                    }
                    _artLeaseOwner?.Clear();
                    _idleActionLeaseOwner?.Clear();
                    _bodyRect.sizeDelta = new Vector2(PlayerHeight, PlayerHeight);
                    _hitArea.rectTransform.sizeDelta = new Vector2(160f, PlayerHeight);
                    _hitArea.rectTransform.anchoredPosition = new Vector2(RootWidth * 0.5f - 80f, -(GroundY - PlayerHeight));
                    _visibleTop = 180f;
                    LayoutOverhead();
                    ResetBodyTransform();
                    _skeletalRig.SetFacingEast(_facingEast);
                    _skeletalRig.PlayIdle();
                    return;
                }
            }
            if (_skeletalRig != null)
            {
                _skeletalRig.Dispose();
                _skeletalRig = null;
            }
            if (_body != null) _body.enabled = true;
            if (_flash != null) _flash.enabled = true;
            Sprite sprite = null;
            StripAnim acquired = null;
            bool mirrored = false;
            float height;
            if (UsesMonsterArt)
            {
                var strip = BattleArtCatalog.LoadMonsterAction(MonsterTableId, "idle", _facingEast);
                if (strip != null && strip.Count > 0)
                {
                    sprite = strip.Frames[0];
                    mirrored = strip.Mirrored;
                    _idleStrip = strip;
                    height = PlayerHeight;
                }
                else
                {
                    sprite = BattleArtCatalog.GetMonsterSilhouette(MonsterTableId);
                    mirrored = !_facingEast; // 剪影按 E 向画,W 向镜像
                    height = MonsterHeight;
                }
            }
            else
            {
                var strip = BattleArtCatalog.LoadCharacterAction(CharacterId, "idle", _facingEast);
                acquired = strip;
                if (strip != null && strip.Count > 0)
                {
                    sprite = strip.Frames[0];
                    mirrored = strip.Mirrored;
                    _idleStrip = strip;
                }
                else
                {
                    sprite = UsesPetArt ? BattleArtCatalog.GetMonsterSilhouette(BattleArtCatalog.VisualPetTableId(_lastState))
                        : BattleArtCatalog.LoadPlayerIdle(CharacterId, _facingEast, out mirrored, _artLeaseOwner);
                }
                height = PlayerHeight;
            }
            if (sprite == null && _idleSprite != null && _renderedCharacterId == CharacterId)
            { acquired?.Dispose(); return; }
            _bodyHeight = height;
            try { ApplyBodySprite(sprite, mirrored); }
            finally { acquired?.Dispose(); }
        }

        private void ApplyBodySprite(Sprite sprite, bool mirrored)
        {
            _renderedCharacterId = CharacterId;
            _idleSprite = sprite;
            _mirrored = mirrored;
            if (_body == null) return;
            float footInset = 0f;
            if (sprite != null && sprite.rect.height > 0f)
                footInset = Mathf.Clamp01(sprite.pivot.y / sprite.rect.height) * _bodyHeight; // pivot 为像素值
            _bodyBaseY = -GroundY - footInset;
            if (sprite == null)
            {
                // 连玩家跑步条都没有:深色方块占位
                _body.sprite = null;
                _body.color = new Color(0.2f, 0.16f, 0.28f, 1f);
                _bodyRect.sizeDelta = new Vector2(_bodyHeight * 0.55f, _bodyHeight);
            }
            else
            {
                _body.sprite = sprite;
                _body.color = Color.white;
                float aspect = sprite.rect.height > 0f ? sprite.rect.width / sprite.rect.height : 1f;
                _bodyRect.sizeDelta = new Vector2(_bodyHeight * aspect, _bodyHeight);
            }
            _flash.sprite = sprite;
            // Replace both Images before retiring their previous HD direction.
            _artLeaseOwner.BindSprite(sprite);
            _idleActionLeaseOwner.BindSprite(sprite);
            _hitArea.rectTransform.sizeDelta = new Vector2(Mathf.Max(120f, _bodyRect.sizeDelta.x * 0.8f), _bodyHeight);
            _hitArea.rectTransform.anchoredPosition = new Vector2(RootWidth * 0.5f - _hitArea.rectTransform.sizeDelta.x * 0.5f, -(GroundY - _bodyHeight));
            // 头顶块按立绘实际可见顶点排(贴图透明边距各不相同,固定偏移会让条悬空在头顶 90px 处)
            _visibleTop = sprite != null
                ? BattleArtCatalog.MeasureVisibleTop(sprite, _bodyHeight, DefaultVisibleTop)
                : _bodyHeight;
            LayoutOverhead();
            ResetBodyTransform();
        }

        private void SetFrame(StripAnim strip, float index)
        {
            if (_body == null || strip == null || strip.Count == 0) return;
            var sprite = strip.FrameAt(index / strip.Count);
            if (sprite == null) return;
            DisplaySprite(sprite, strip.Mirrored, strip.UseWorldGeometry);
        }

        private void DisplaySprite(Sprite sprite, bool mirrored, bool worldGeometry)
        {
            if (_body == null || sprite == null) return;
            _body.sprite = sprite;
            _flash.sprite = sprite;
            float height = _bodyHeight;
            if (worldGeometry && _idleSprite != null && _idleSprite.rect.height > 0f && sprite.pixelsPerUnit > 0f)
                height *= (sprite.rect.height / sprite.pixelsPerUnit) / (_idleSprite.rect.height / _idleSprite.pixelsPerUnit);
            float width = height * sprite.rect.width / Mathf.Max(1f, sprite.rect.height);
            _bodyRect.sizeDelta = new Vector2(width, height);
            _bodyRect.anchoredPosition = new Vector2(
                RootWidth * 0.5f + (0.5f - sprite.pivot.x / sprite.rect.width) * width * (mirrored ? -1f : 1f),
                -GroundY - sprite.pivot.y / sprite.rect.height * height);
            _bodyRect.localScale = new UnityEngine.Vector3(mirrored ? -1f : 1f, 1f, 1f);
        }

        private void RestoreIdleSprite()
        {
            if (_idleSprite != null) DisplaySprite(_idleSprite, _mirrored, false);
            else
            {
                if (_body != null) _body.sprite = null;
                if (_flash != null) _flash.sprite = null;
            }
        }

        private static int EventFrameFor(StripAnim strip, int fallback, float fallbackSeconds)
        {
            if (strip.EventFrame >= 0) return Mathf.Clamp(strip.EventFrame, 0, strip.Count - 1);
            if (strip.UseWorldGeometry && strip.DurationSeconds > 0f)
                return strip.FrameIndexAt((fallbackSeconds + .0001f) / strip.DurationSeconds);
            return Mathf.Clamp(fallback, 0, strip.Count - 1);
        }

        public static float AttackReturnStart(float swingSeconds)
            => Mathf.Max(AttackReturnStartSeconds, AttackApproachSeconds + swingSeconds + 0.03f);

        /// <summary>Metadata-only duration lookup, used before choosing the round's playback speed.</summary>
        public float ActionDurationSeconds(string action)
        {
            if (_skeletalRig != null)
            {
                if (action == "attack") return AttackReturnStart(0.3f) + AttackReturnSeconds;
                if (action == "cast") return CastActionSeconds;
                if (action == "hit") return 0.25f;
                return 0f;
            }
            var resourceRoot = UsesPetArt ? MmorpgClient.World.QdaoActionResources.PetResourceRoot : MmorpgClient.World.QdaoActionResources.ResourceRoot;
            var direction = UsesPetArt ? (_facingEast ? "E" : "W") : MmorpgClient.World.QdaoActionResources.ResolveBattleDirection(CharacterId, _facingEast, resourceRoot);
            float authored = UsesMonsterArt ? 0f : MmorpgClient.World.QdaoActionResources.GetDurationSeconds(
                CharacterId, action, direction, resourceRoot);
            if (action == "attack") return AttackReturnStart(authored > 0f ? authored : 0.3f) + AttackReturnSeconds;
            if (action == "cast") return Mathf.Max(CastActionSeconds, authored);
            if (action == "hit") return Mathf.Max(0.25f, authored);
            return authored;
        }

        public float ActionEventDelaySeconds(string action)
        {
            if (_skeletalRig != null)
                return action == "attack" ? AttackHitDelaySeconds : CastReleaseDelaySeconds;
            var resourceRoot = UsesPetArt ? MmorpgClient.World.QdaoActionResources.PetResourceRoot : MmorpgClient.World.QdaoActionResources.ResourceRoot;
            var direction = UsesPetArt ? (_facingEast ? "E" : "W") : MmorpgClient.World.QdaoActionResources.ResolveBattleDirection(CharacterId, _facingEast, resourceRoot);
            float authored = UsesMonsterArt ? -1f : MmorpgClient.World.QdaoActionResources.GetEventTimeSeconds(
                CharacterId, action, direction, resourceRoot);
            return action == "attack"
                ? authored >= 0f ? AttackApproachSeconds + authored : AttackHitDelaySeconds
                : authored >= 0f ? authored : CastReleaseDelaySeconds;
        }

        /// <summary>Archive clips use their authored duration; BattleTempo scales the whole presentation uniformly.</summary>
        private void PlayStrip(StripAnim strip, float seconds, Action<int> onFrame, Action onDone)
        {
            if (strip == null || strip.Count == 0) { strip?.Dispose(); onDone?.Invoke(); return; }
            if (!ReferenceEquals(_actionStrip, strip)) StopActionStrip();
            _actionStrip = strip;
            int lastFrame = -1;
            Action<int> show = frame =>
            {
                if (_body == null || !ReferenceEquals(_actionStrip, strip) || frame == lastFrame) return;
                lastFrame = frame;
                DisplaySprite(strip.Frames[frame], strip.Mirrored, strip.UseWorldGeometry);
                onFrame?.Invoke(frame);
            };
            RealtimeTween.To(0f, strip.Count, BattleTempo.Scale(seconds)).SetEase(RealtimeEase.Linear).SetIgnoreEngineTimeScale(true).SetTarget(this)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    int frame = strip.FrameIndexAt(t.Value.x / strip.Count);
                    show(frame);
                }))
                .OnComplete((RealtimeTweenCallback)(() =>
                {
                    if (!ReferenceEquals(_actionStrip, strip)) return;
                    StopActionStrip();
                    onDone?.Invoke();
                }));
            show(0);
        }

        private void StopActionStrip()
        {
            if (_actionStrip == null) return;
            RestoreIdleSprite(); // Clear both Images before releasing their sprites.
            var previous = _actionStrip;
            _actionStrip = null;
            previous.Dispose();
        }

        private void ResetBodyTransform()
        {
            if (_bodyRect == null) return;
            _bodyRect.localScale = new UnityEngine.Vector3(_mirrored ? -1f : 1f, 1f, 1f);
            _bodyRect.localRotation = Quaternion.identity;
            _bodyRect.anchoredPosition = new Vector2(RootWidth * 0.5f, _bodyBaseY);
            if (_root != null) _root.anchoredPosition = new Vector2(FootPosition.x, -FootPosition.y);
        }

        private void BeginAction()
        {
            KillActionTweens();
            RealtimeTween.Kill(_idleToken);
            ResetBodyTransform();
            _actionActive = true;
        }

        private void EndAction()
        {
            KillActionTweens();
            StopMovementWalk();
            ResetBodyTransform();
            if (!IsDead && !Fled) PlayIdle();
        }

        /// <summary>Cancel presentation callbacks and release clip leases while keeping displayed HP/MP.</summary>
        public void StopAction()
        {
            KillActionTweens();
            RestoreIdleSprite();
            ResetBodyTransform();
            if (_flash != null)
            {
                RealtimeTween.Kill(_flash);
                _flash.color = new Color(1f, 1f, 1f, 0f);
            }
            if (!IsDead && !Fled) PlayIdle();
        }

        private void KillActionTweens()
        {
            _actionRevision++;
            RealtimeTween.Kill(this);
            RealtimeTween.Kill(_idleToken);
            StopMovementWalk();
            StopActionStrip();
            _actionActive = false;
        }

        private void BeginMovementWalk(Vector2 position, bool facingEast)
        {
            StopMovementWalk();
            if (_skeletalRig != null)
            {
                _skeletalRig.SetMoving(true, facingEast);
                return;
            }
            if (_lastState?.ActorType != eBattleActorType.BattleActorTypePlayer ||
                MmorpgClient.World.QdaoCharacterCatalog.Find(CharacterId) == null) return;
            _movementStrip = BattleArtCatalog.LoadPlayerWalk(CharacterId, facingEast);
            _movementPosition = position;
            _movementFrame = 0f;
        }

        /// <summary>Same distance/FPS/9 calibration as the world animator, converted from scaled UI pixels.</summary>
        public static float WalkFrameAdvance(float screenDistance, float renderScale, float fps)
            => Mathf.Max(0f, screenDistance) / Mathf.Max(0.001f, PlayerHeight * renderScale) *
               MmorpgClient.World.QdaoBoySpriteAnimator.FrameWorldHeight * fps /
               MmorpgClient.World.QdaoBoySpriteAnimator.ReferenceRunSpeed;

        private void AdvanceMovementWalk(Vector2 position)
        {
            if (_movementStrip == null || _movementStrip.Count == 0 || _body == null) return;
            _movementFrame = Mathf.Repeat(_movementFrame + WalkFrameAdvance(
                Vector2.Distance(_movementPosition, position), Scale, _movementStrip.Fps), _movementStrip.Count);
            _movementPosition = position;
            SetFrame(_movementStrip, _movementFrame);
            _bodyRect.localScale = new UnityEngine.Vector3(_movementStrip.Mirrored ? -1f : 1f, 1f, 1f);
        }

        private void StopMovementWalk()
        {
            if (_skeletalRig != null)
                _skeletalRig.SetMoving(false, _facingEast);
            if (_movementStrip == null) return;
            // The idle owner keeps its direction alive. Replace body/flash before releasing the
            // movement direction; afterimages retain their own leases through existing owners.
            RestoreIdleSprite();
            var previous = _movementStrip;
            _movementStrip = null;
            previous.Dispose();
        }

        private void ReviveVisual()
        {
            if (_body != null) _body.color = Color.white;
            _skeletalRig?.SetTint(Color.white);
            ResetBodyTransform();
        }

        // ── 内部:闪白 / 残影 ───────────────────────────────

        private void FlashWhite(float seconds, float peak) => FlashTint(Color.white, seconds, peak);

        private void FlashTint(Color color, float seconds, float peak)
        {
            if (_flash == null || !_flash.enabled || _skeletalRig != null) return;
            var target = _flash;
            bool additive = _flash.material != null && _flash.material.shader != null
                            && _flash.material.shader.name == "Battle/UiAdditive";
            RealtimeTween.Kill(target);
            // 无加色材质时:白色覆盖层只会显示原图,改用米白高亮 + 降低峰值
            float cap = additive ? peak : peak * 0.6f;
            var tint = additive ? color : Color.Lerp(color, new Color(1f, 0.97f, 0.85f, 1f), 0.5f);
            // "闪白一帧":立刻打到峰值(暴击顿帧时定格在这一帧),随后线性衰减
            target.color = new Color(tint.r, tint.g, tint.b, cap);
            RealtimeTween.To(0f, 1f, BattleTempo.Scale(seconds)).SetEase(RealtimeEase.Linear).SetIgnoreEngineTimeScale(true).SetTarget(target)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (target == null) { RealtimeTween.Kill(target); return; }
                    float p = t.Value.x;
                    float a = p < 0.15f ? 1f : 1f - (p - 0.15f) / 0.85f;
                    target.color = new Color(tint.r, tint.g, tint.b, a * cap);
                }))
                .OnComplete((RealtimeTweenCallback)(() => { if (target != null) target.color = new Color(1f, 1f, 1f, 0f); }));
        }

        private void SpawnAfterimage()
        {
            if (_skeletalRig != null || _parent == null || _root == null || _body == null || _body.sprite == null) return;
            var pos = _root.anchoredPosition;
            float w = _bodyRect.sizeDelta.x * Scale, h = _bodyRect.sizeDelta.y * Scale;
            bool mirrored = _bodyRect.localScale.x < 0f;
            if (Ghosts != null)
            {
                // 池化残影:脚底点 = 根 anchoredPosition 再加本体底边偏移(_bodyBaseY 相对 GroundY)
                var foot = new Vector2(pos.x + (_bodyRect.anchoredPosition.x - RootWidth * 0.5f) * Scale,
                    pos.y + (_bodyRect.anchoredPosition.y + GroundY) * Scale);
                Ghosts.Spawn(_body.sprite, foot, new Vector2(w, h), mirrored, Mathf.Max(0, _root.GetSiblingIndex()));
                return;
            }
            var ghost = QdaoUguiFactory.CreateImage("Afterimage", _parent, pos.x - w * 0.5f, -pos.y - h, w, h, _body.sprite);
            ghost.gameObject.AddComponent<MmorpgClient.World.QdaoHdSpriteLeaseOwner>().BindSprite(_body.sprite);
            ghost.gameObject.AddComponent<BattleActionSpriteLeaseOwner>().BindSprite(_body.sprite);
            ghost.preserveAspect = true;
            ghost.color = new Color(0.8f, 0.9f, 1f, 0.45f);
            if (mirrored) ghost.rectTransform.localScale = new UnityEngine.Vector3(-1f, 1f, 1f);
            ghost.transform.SetSiblingIndex(Mathf.Max(0, _root.GetSiblingIndex()));
            var go = ghost.gameObject;
            RealtimeTween.To(0.45f, 0f, 0.25f).SetEase(RealtimeEase.QuadOut).SetIgnoreEngineTimeScale(true).SetTarget(go)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (go == null) { RealtimeTween.Kill(go); return; }
                    ghost.color = new Color(0.8f, 0.9f, 1f, t.Value.x);
                }))
                .OnComplete((RealtimeTweenCallback)(() => { if (go != null) UnityEngine.Object.Destroy(go); }));
        }

        // ── 内部:条 / buff / 徽标 ──────────────────────────

        private void SetBarsImmediate()
        {
            RealtimeTween.Kill(_hpFillRect);
            RealtimeTween.Kill(_hpGhostRect);
            RealtimeTween.Kill(_mpFillRect);
            float hp = Ratio(_health, _maxHealth);
            SetWidth(_hpFillRect, (BarWidth - 2f) * hp);
            SetWidth(_hpGhostRect, (BarWidth - 2f) * hp);
            SetWidth(_mpFillRect, (BarWidth - 2f) * Ratio(_mana, _maxMana));
            if (_hpFill != null) _hpFill.color = hp < 0.3f ? BattleUiStyle.DamageText : BattleUiStyle.HpFill;
        }

        private void RebuildBuffIcons(BattleActorState state)
        {
            foreach (var go in _buffIcons)
            {
                if (go != null) UnityEngine.Object.Destroy(go);
            }
            _buffIcons.Clear();

            int index = 0;
            foreach (var buff in state.Buffs)
            {
                if (index >= MaxBuffIcons) break;
                if (buff == null) continue;
                float x = index * (BuffIconSize + 3f);
                var sprite = BattleArtCatalog.LoadBuffIcon(buff.BuffTableId) ?? ResolveSourceSkillBuffIcon(buff.SourceSkillId);
                GameObject go;
                if (sprite != null)
                {
                    var icon = QdaoUguiFactory.CreateImage($"Buff_{buff.BuffTableId}", _buffRow, x, 0f, BuffIconSize, BuffIconSize, sprite);
                    icon.preserveAspect = true;
                    go = icon.gameObject;
                }
                else
                {
                    // 字母块:深底 + buff id
                    var plate = BattleUiWidgets.CreatePanel($"Buff_{buff.BuffTableId}", _buffRow, x, 0f, BuffIconSize, BuffIconSize,
                        new Color(0.16f, 0.24f, 0.42f, 0.95f), false);
                    QdaoUguiFactory.CreateText("T", plate.transform, 0f, 0f, BuffIconSize, BuffIconSize,
                        buff.BuffTableId.ToString(), 12f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
                    go = plate.gameObject;
                }
                var buffRow = MmorpgClient.Table.BuffTableManager.Instance.FindById(buff.BuffTableId);
                bool isGrowingAura = buffRow != null && buffRow.BattleOp == 25u;
                uint stacks = isGrowingAura ? buff.Stacks : (buff.Stacks > 0 ? buff.Stacks : buff.Layer);
                if ((isGrowingAura && stacks > 0) || stacks > 1)
                {
                    var badge = QdaoUguiFactory.CreateText("Layer", go.transform, BuffIconSize - 22f, BuffIconSize - 14f, 22f, 14f,
                        stacks.ToString(), 11f, QdaoUguiTheme.Cream, TextAlignmentOptions.BottomRight);
                    badge.enableAutoSizing = true;
                    badge.fontSizeMin = 8f;
                    badge.fontSizeMax = 11f;
                }
                _buffIcons.Add(go);
                index++;
            }
            RefreshBuffHitArea();
        }

        private static Sprite ResolveSourceSkillBuffIcon(uint sourceSkillId)
        {
            if (sourceSkillId == 0u) return null;
            var def = Skills.SkillUiRoot.FindPresentation(sourceSkillId);
            return (def != null && !string.IsNullOrEmpty(def.IconResource) ? QdaoUguiTheme.TryLoadSprite(def.IconResource) : null)
                ?? QdaoUguiTheme.TryLoadSprite("UI/Skills/" + sourceSkillId)
                ?? SeasonEconomyUiArt.LoadGrowthSkillIcon(sourceSkillId);
        }

        private void RefreshBuffHitArea()
        {
            if (_buffStatusButton == null) return;
            _buffStatusButton.gameObject.SetActive(_buffIcons.Count > 0);
            ((RectTransform)_buffStatusButton.transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                Mathf.Max(44f, _buffIcons.Count * (BuffIconSize + 3f) + 5f));
        }

        public void UpdateChargeBadge(float alpha)
        {
            if (_chargeIcon == null || !_chargePlate.gameObject.activeSelf) return;
            Color tint = _chargeIcon.color;
            tint.a = alpha;
            _chargeIcon.color = tint;
        }

        private void RefreshStatusOverlay(BattleActorState state)
        {
            var summary = BattleUnitStatusInspector.Inspect(state,
                skillId => Skills.SkillUiRoot.FindPresentation(skillId)?.name);
            LastStatusSummary = summary;
            bool deadOrFled = state.IsDead || state.Fled || state.CapturedByPlayerId != 0;
            bool hasShield = !deadOrFled && summary.TotalShieldCapacity > 0UL;
            bool shieldLayoutChanged = hasShield != _hasShield;
            _hasShield = hasShield;
            if (_shieldBgRect != null)
            {
                _shieldBgRect.gameObject.SetActive(hasShield);
                if (hasShield) SetWidth(_shieldFillRect, (BarWidth - 2f) * summary.ShieldRatio);
            }
            if (_chargePlate != null)
            {
                bool charging = !deadOrFled && summary.IsCharging;
                _chargePlate.gameObject.SetActive(charging);
                if (charging && _chargeLabel != null)
                    _chargeLabel.text = UiText.Format(UiTextIds.UI_BATTLE_0261,summary.ChargingSkillName);
            }
            if (shieldLayoutChanged) LayoutOverhead();
        }

        private void ShowBadge(string text, Color color)
        {
            if (_badgePlate == null) return;
            _badgePlate.gameObject.SetActive(true);
            _badgeText.text = text;
            _badgeText.color = color;
        }

        private void HideBadge()
        {
            if (_badgePlate != null) _badgePlate.gameObject.SetActive(false);
        }

        private Color NameColor(bool isMonster)
        {
            if (IsSelf) return QdaoUguiTheme.Html("#8FE3FF");
            if (TeamIsMine) return QdaoUguiTheme.Html("#6FB4FF");
            return isMonster ? QdaoUguiTheme.Html("#A9D6FF") : QdaoUguiTheme.Html("#FF9A6F");
        }

        // ── 内部:tween 小工具 ──────────────────────────────

        /// <summary>动作 tween(seconds 为 1x 秒数,按 BattleTempo 倍率缩放,与拍时长同步)。</summary>
        private RealtimeTweener Tween(float from, float to, float seconds, RealtimeEase ease, RealtimeTweenCallback1 onUpdate, RealtimeTweenCallback onComplete = null)
        {
            var tween = RealtimeTween.To(from, to, BattleTempo.Scale(seconds)).SetEase(ease).SetIgnoreEngineTimeScale(true).SetTarget(this).OnUpdate(onUpdate);
            if (onComplete != null) tween.OnComplete(onComplete);
            return tween;
        }

        /// <summary>动作延时(seconds 为 1x 秒数,按 BattleTempo 倍率缩放)。</summary>
        private void Delay(float seconds, Action action)
        {
            if (action == null) return;
            RealtimeTween.DelayedCall(BattleTempo.Scale(seconds)).SetIgnoreEngineTimeScale(true).SetTarget(this)
                .OnComplete((RealtimeTweenCallback)(() => { if (!_destroyed) action(); }));
        }

        private static void SetWidth(RectTransform rect, float width)
        {
            if (rect == null) return;
            rect.sizeDelta = new Vector2(Mathf.Max(0f, width), rect.sizeDelta.y);
        }

        private static float Ratio(ulong current, ulong max)
            => max == 0 ? 0f : Mathf.Clamp01((float)((double)current / max));
    }
}
