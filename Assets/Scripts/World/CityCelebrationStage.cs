using System;
using System.Collections.Generic;
using MmorpgClient.Game;
using MmorpgClient.Game.Appearance;
using MmorpgClient.Game.SpiritShop;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MmorpgClient.World
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 主城庆典「烟花与醒狮」V2 场景舞台控制器（零额外引擎模块依赖，WebGL2 / 移动端预算封顶）：
    /// 1) 烟花/爆竹火花池（移动端/WebGL 上限 96，桌面 160，复用 SpriteRenderer 零每帧 GC）；
    /// 2) 归元城可走闭环醒狮巡游实体（敲锣打鼓 + 彩纸 + 头顶「点击摸狮头」可点击贺岁）；
    /// 3) 祈福灵灯 / 仙茶席装饰物；
    /// 4) 本人纯视觉头顶喜气徽标（小福字 / 小红灯笼 / 小醒狮头饰 / 金红福星光环）。
    /// 切出主城、进战斗、断线或开启「静默观礼」时立刻清场停音，零泄漏。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CityCelebrationStage : MonoBehaviour
    {
        private sealed class ActiveShowSlot
        {
            public ulong CelebrationId;
            public uint ItemConfigId;
            public uint Kind;
            public string CasterName;
            public float StartedLocalTime;
            public float NextBurstAt;
            public GameObject Root;
            public SpriteRenderer PropRenderer;
            public TMP_Text OverheadLabel;
        }

        private sealed class SparkParticle
        {
            public GameObject Go;
            public SpriteRenderer Renderer;
            public Vector3 Position;
            public Vector3 Velocity;
            public Color BaseColor;
            public float Age;
            public float Lifetime;
            public float BaseScale;
            public bool Active;
        }

        private readonly Dictionary<ulong, ActiveShowSlot> _slots = new();
        private readonly List<ulong> _staleIds = new();
        private readonly List<SparkParticle> _sparkPool = new();
        private uint _rngState = 0x7A41E9B3u;

        private CityCelebrationAudio _audio;
        private Texture2D _sparkTex;
        private Sprite _sparkSprite;
        private Texture2D _fallbackLionTex;
        private Sprite _fallbackLionSprite;
        private Texture2D _fallbackLanternTex;
        private Sprite _fallbackLanternSprite;

        // 本地玩家头顶纯视觉喜气装扮挂件
        private GameObject _localBuffAnchor;
        private TMP_Text _localBuffLabel;
        private uint _localBuffRenderedId;

        private GameClient _boundGame;
        private AppearanceClient _boundClient;
        private bool _quietMode;
        private bool _stageEnabled;

        private static int MaxSparkBudget =>
            (Application.isMobilePlatform || Application.platform == RuntimePlatform.WebGLPlayer) ? 96 : 160;

        private static readonly Color[] FestivePalette =
        {
            new Color(1.00f, 0.86f, 0.24f, 1f), // 金黄
            new Color(0.98f, 0.26f, 0.18f, 1f), // 朱红
            new Color(1.00f, 0.56f, 0.16f, 1f), // 橘金
            new Color(0.98f, 0.94f, 0.66f, 1f), // 暖白金
            new Color(0.28f, 0.86f, 0.68f, 1f), // 青玉点缀
        };

        private void Awake()
        {
            _audio = GetComponent<CityCelebrationAudio>();
            if (_audio == null) _audio = gameObject.AddComponent<CityCelebrationAudio>();
            UiText.LanguageChanged += HandleLanguageChanged;
        }

        /// <summary>舞狮名牌与自身增益标签是拼出来的，切语种时重写。</summary>
        private void HandleLanguageChanged(string _)
        {
            _localBuffRenderedId = 0u; // 下一次同步按新语种重写自身增益标签
            foreach (var slot in _slots.Values)
                if (slot.OverheadLabel != null) slot.OverheadLabel.text = LionDanceCaption(slot.ItemConfigId);
        }

        private void OnDisable() => ClearAllStageObjects();

        private void OnDestroy()
        {
            UiText.LanguageChanged -= HandleLanguageChanged;
            ClearAllStageObjects();
            for (int i = 0; i < _sparkPool.Count; i++)
            {
                if (_sparkPool[i].Go != null) Destroy(_sparkPool[i].Go);
            }
            _sparkPool.Clear();
            if (_sparkSprite != null) { Destroy(_sparkSprite); _sparkSprite = null; }
            if (_sparkTex != null) { Destroy(_sparkTex); _sparkTex = null; }
            if (_fallbackLionSprite != null) { Destroy(_fallbackLionSprite); _fallbackLionSprite = null; }
            if (_fallbackLionTex != null) { Destroy(_fallbackLionTex); _fallbackLionTex = null; }
            if (_fallbackLanternSprite != null) { Destroy(_fallbackLanternSprite); _fallbackLanternSprite = null; }
            if (_fallbackLanternTex != null) { Destroy(_fallbackLanternTex); _fallbackLanternTex = null; }
        }

        public void SyncState(GameClient game, AppearanceClient client, bool visibleInSafeCity, bool quietMode)
        {
            _boundGame = game;
            _boundClient = client;
            _quietMode = quietMode;
            if (_audio != null) _audio.Muted = quietMode || !visibleInSafeCity;

            bool shouldRun = visibleInSafeCity && !quietMode && game != null && client != null;
            if (!shouldRun)
            {
                if (_stageEnabled || _slots.Count > 0 || _localBuffAnchor != null)
                    ClearAllStageObjects();
                _stageEnabled = false;
                return;
            }
            _stageEnabled = true;

            SyncActiveCelebrations(game, client);
            TickActiveCelebrations(game);
            TickSparks(Time.deltaTime, Camera.main);
            SyncLocalVisualBuff(game, client);
            HandleWorldLionClick(client);
        }

        public void NotifyCheerSucceeded()
        {
            if (!_quietMode && _stageEnabled)
                _audio?.PlayCheerSfx();
        }

        private void SyncActiveCelebrations(GameClient game, AppearanceClient client)
        {
            var activeList = client.ActiveCityCelebrations;
            ulong nowSec = client.ServerNowSec;
            var liveSet = new HashSet<ulong>();
            for (int i = 0; i < activeList.Count; i++)
            {
                var view = activeList[i];
                if (view == null || view.CelebrationId == 0ul) continue;
                if (nowSec > 0ul && view.ExpiresAtSec <= nowSec) continue;
                if (view.SceneConfigId != 0u && game.CurrentSceneConfigId != 0u && view.SceneConfigId != game.CurrentSceneConfigId)
                    continue;
                liveSet.Add(view.CelebrationId);
                if (!_slots.ContainsKey(view.CelebrationId))
                {
                    var slot = CreateShowSlot(view);
                    _slots[view.CelebrationId] = slot;
                    _audio?.PlayForCelebration(slot.Kind, slot.ItemConfigId, bypassCooldown: false);
                }
            }

            _staleIds.Clear();
            foreach (var kv in _slots)
            {
                if (!liveSet.Contains(kv.Key))
                    _staleIds.Add(kv.Key);
            }
            for (int i = 0; i < _staleIds.Count; i++)
            {
                ulong id = _staleIds[i];
                if (_slots.TryGetValue(id, out var oldSlot))
                {
                    if (oldSlot.Root != null) Destroy(oldSlot.Root);
                    _slots.Remove(id);
                }
            }
        }

        private ActiveShowSlot CreateShowSlot(global::CityCelebrationView view)
        {
            uint kind = view.CelebrationKind;
            if (kind == 0u && CityCelebrationModels.TryFindByItemId(view.ItemConfigId, out var spec))
                kind = spec.Kind;
            if (kind == 0u) kind = CityCelebrationKind.Fireworks;

            var root = new GameObject($"CityCelebration_{view.CelebrationId}_{kind}");
            root.transform.SetParent(transform, false);

            var slot = new ActiveShowSlot
            {
                CelebrationId = view.CelebrationId,
                ItemConfigId = view.ItemConfigId,
                Kind = kind,
                CasterName = view.CasterName ?? string.Empty,
                StartedLocalTime = Time.realtimeSinceStartup,
                NextBurstAt = Time.realtimeSinceStartup + 0.15f,
                Root = root,
            };

            if (kind == CityCelebrationKind.LionDance)
                BuildLionDanceActor(slot);
            else if (kind == CityCelebrationKind.Lantern || kind == CityCelebrationKind.TeaTable)
                BuildFestivePropActor(slot);

            return slot;
        }

        private void TickActiveCelebrations(GameClient game)
        {
            float now = Time.realtimeSinceStartup;
            Vector3 anchor = ResolveStageAnchor(game);
            var cam = Camera.main;

            int propIdx = 0;
            foreach (var kv in _slots)
            {
                var slot = kv.Value;
                if (slot.Root == null) continue;
                float elapsed = Mathf.Max(0f, now - slot.StartedLocalTime);

                if (slot.Kind == CityCelebrationKind.LionDance)
                {
                    float px, pz;
                    if (game.CurrentSceneConfigId == CityCelebrationModels.SafeSceneGuiyuanCity)
                    {
                        CityCelebrationModels.SampleParadePosition(
                            elapsed, CityCelebrationModels.DefaultLionParadeSpeed,
                            out px, out pz, out float dirX, out _);
                        if (slot.PropRenderer != null && Mathf.Abs(dirX) > 0.05f)
                            slot.PropRenderer.flipX = dirX < 0f;
                    }
                    else
                    {
                        float angle = elapsed * 0.45f;
                        px = anchor.x + Mathf.Cos(angle) * 7.5f;
                        pz = anchor.z + Mathf.Sin(angle) * 5.2f;
                    }
                    float hopY = Mathf.Abs(Mathf.Sin(elapsed * 6.5f)) * 0.55f;
                    var pos = new Vector3(px, anchor.y + hopY, pz);
                    slot.Root.transform.position = pos;
                    BillboardSpriteToCamera(slot.PropRenderer, cam);

                    if (now >= slot.NextBurstAt)
                    {
                        slot.NextBurstAt = now + 2.6f;
                        EmitBurst(pos + new Vector3(0f, 2.2f, 0f), count: 12, minSpeed: 1.6f, maxSpeed: 4.2f, lifetime: 0.9f, scale: 0.42f);
                        _audio?.PlayForCelebration(slot.Kind, slot.ItemConfigId);
                    }
                }
                else if (slot.Kind == CityCelebrationKind.Fireworks || slot.Kind == CityCelebrationKind.GrandFireworks)
                {
                    if (now >= slot.NextBurstAt)
                    {
                        bool grand = slot.Kind == CityCelebrationKind.GrandFireworks;
                        bool firecracker = slot.ItemConfigId == SpiritShopModels.ItemSpringFirecracker;
                        float spreadX = grand ? 15f : (firecracker ? 6.5f : 10f);
                        float spreadZ = grand ? 9.5f : 5.5f;
                        float seedPhase = elapsed * 1.73f + (slot.CelebrationId % 17ul);
                        float ox = Mathf.Sin(seedPhase * 2.1f) * spreadX;
                        float oz = Mathf.Cos(seedPhase * 1.4f) * spreadZ;
                        float height = grand ? 7.5f : (firecracker ? 2.4f : 5.5f);
                        var origin = new Vector3(anchor.x + ox, anchor.y + height, anchor.z + oz);
                        slot.Root.transform.position = origin;

                        int count = grand ? 28 : (firecracker ? 14 : 20);
                        EmitBurst(origin, count,
                            minSpeed: grand ? 4.0f : 2.2f,
                            maxSpeed: grand ? 9.8f : 5.8f,
                            lifetime: grand ? 1.35f : 0.95f,
                            scale: grand ? 0.62f : 0.46f);
                        slot.NextBurstAt = now + (grand ? 1.15f : (firecracker ? 1.35f : 1.75f));
                        _audio?.PlayForCelebration(slot.Kind, slot.ItemConfigId);
                    }
                }
                else
                {
                    float offsetAngle = propIdx * 1.35f + 0.6f;
                    float bob = Mathf.Sin(elapsed * 2.4f + propIdx) * 0.22f;
                    var pos = new Vector3(
                        anchor.x + Mathf.Cos(offsetAngle) * 4.8f,
                        anchor.y + 0.6f + bob,
                        anchor.z + Mathf.Sin(offsetAngle) * 3.8f);
                    slot.Root.transform.position = pos;
                    BillboardSpriteToCamera(slot.PropRenderer, cam);
                    if (now >= slot.NextBurstAt)
                    {
                        slot.NextBurstAt = now + 3.0f;
                        EmitBurst(pos + new Vector3(0f, 1.8f, 0f), count: 8, minSpeed: 0.7f, maxSpeed: 2.0f, lifetime: 1.1f, scale: 0.34f);
                    }
                    propIdx++;
                }
            }
        }

        private void BuildLionDanceActor(ActiveShowSlot slot)
        {
            var bodyGo = new GameObject("LionVisual");
            bodyGo.transform.SetParent(slot.Root.transform, false);
            bodyGo.transform.localPosition = new Vector3(0f, 1.8f, 0f);
            var sr = bodyGo.AddComponent<SpriteRenderer>();
            sr.sprite = AppearanceUiArt.LoadCelebrationWorldProp(slot.ItemConfigId) ?? EnsureFallbackLionSprite();
            sr.sortingOrder = 4200;
            bodyGo.transform.localScale = new Vector3(2.4f, 2.4f, 1f);
            slot.PropRenderer = sr;

            slot.OverheadLabel = WorldNameplate.Create(slot.Root.transform, LionDanceCaption(slot.ItemConfigId), new Color(1f, 0.88f, 0.42f, 1f));
            if (slot.OverheadLabel != null)
                WorldLabelBillboard.Attach(slot.OverheadLabel.gameObject, offsetBelowFeet: -4.2f);
        }

        private static string LionDanceCaption(uint itemConfigId) =>
            $"{CityCelebrationModels.GetItemDisplayName(itemConfigId)} · {UiText.Get(UiTextIds.UI_CELEBRATION_0012)}";

        private void BuildFestivePropActor(ActiveShowSlot slot)
        {
            var bodyGo = new GameObject("PropVisual");
            bodyGo.transform.SetParent(slot.Root.transform, false);
            bodyGo.transform.localPosition = new Vector3(0f, 1.4f, 0f);
            var sr = bodyGo.AddComponent<SpriteRenderer>();
            sr.sprite = AppearanceUiArt.LoadCelebrationWorldProp(slot.ItemConfigId) ?? EnsureFallbackLanternSprite();
            sr.sortingOrder = 3800;
            bodyGo.transform.localScale = new Vector3(1.8f, 1.8f, 1f);
            slot.PropRenderer = sr;
        }

        private void EmitBurst(Vector3 origin, int count, float minSpeed, float maxSpeed, float lifetime, float scale)
        {
            int budget = MaxSparkBudget;
            int spawned = 0;
            for (int i = 0; i < count; i++)
            {
                var spark = AcquireSpark(budget);
                if (spark == null) break;
                float theta = NextRand01() * Mathf.PI * 2f;
                float phi = (NextRand01() - 0.35f) * Mathf.PI * 0.8f;
                float speed = Mathf.Lerp(minSpeed, maxSpeed, NextRand01());
                float cosPhi = Mathf.Cos(phi);
                spark.Position = origin;
                spark.Velocity = new Vector3(
                    Mathf.Cos(theta) * cosPhi * speed,
                    Mathf.Sin(phi) * speed + speed * 0.42f,
                    Mathf.Sin(theta) * cosPhi * speed);
                spark.BaseColor = FestivePalette[(int)(NextRandUint() % (uint)FestivePalette.Length)];
                spark.Age = 0f;
                spark.Lifetime = lifetime * Mathf.Lerp(0.75f, 1.25f, NextRand01());
                spark.BaseScale = scale * Mathf.Lerp(0.7f, 1.3f, NextRand01());
                spark.Active = true;
                spark.Go.transform.position = origin;
                spark.Go.transform.localScale = Vector3.one * spark.BaseScale;
                spark.Renderer.color = spark.BaseColor;
                spark.Go.SetActive(true);
                spawned++;
            }
            if (spawned == 0) return;
        }

        private SparkParticle AcquireSpark(int budget)
        {
            for (int i = 0; i < _sparkPool.Count; i++)
            {
                if (!_sparkPool[i].Active)
                    return _sparkPool[i];
            }
            if (_sparkPool.Count >= budget) return null;

            var go = new GameObject($"CelebrationSpark_{_sparkPool.Count}");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = EnsureSparkSprite();
            sr.sortingOrder = 4600;
            go.SetActive(false);

            var p = new SparkParticle { Go = go, Renderer = sr };
            _sparkPool.Add(p);
            return p;
        }

        private void TickSparks(float dt, Camera cam)
        {
            if (dt <= 0f || _sparkPool.Count == 0) return;
            float clampedDt = Mathf.Min(dt, 0.08f);
            for (int i = 0; i < _sparkPool.Count; i++)
            {
                var p = _sparkPool[i];
                if (!p.Active) continue;
                p.Age += clampedDt;
                if (p.Age >= p.Lifetime)
                {
                    p.Active = false;
                    if (p.Go != null) p.Go.SetActive(false);
                    continue;
                }
                p.Velocity.y -= 4.8f * clampedDt;
                p.Velocity *= (1f - 1.1f * clampedDt);
                p.Position += p.Velocity * clampedDt;
                float t = p.Age / p.Lifetime;
                float alpha = t < 0.65f ? 1f : Mathf.Clamp01((1f - t) / 0.35f);
                float curScale = p.BaseScale * (1f - t * 0.45f);
                p.Go.transform.position = p.Position;
                p.Go.transform.localScale = Vector3.one * curScale;
                if (cam != null) p.Go.transform.rotation = cam.transform.rotation;
                var c = p.BaseColor;
                c.a = alpha;
                p.Renderer.color = c;
            }
        }

        private void SyncLocalVisualBuff(GameClient game, AppearanceClient client)
        {
            if (!client.HasActiveVisualBuff)
            {
                if (_localBuffAnchor != null)
                {
                    Destroy(_localBuffAnchor);
                    _localBuffAnchor = null;
                    _localBuffLabel = null;
                    _localBuffRenderedId = 0u;
                }
                return;
            }

            if (!game.World.HasLocalPlayer || !game.World.TryGetActor(game.World.LocalEntity, out var local) || local?.Go == null)
                return;

            if (_localBuffAnchor == null)
            {
                _localBuffAnchor = new GameObject("LocalCelebrationVisualBuff");
                _localBuffAnchor.transform.SetParent(transform, false);
                _localBuffLabel = WorldNameplate.Create(_localBuffAnchor.transform, string.Empty, new Color(1f, 0.86f, 0.35f, 1f));
                if (_localBuffLabel != null)
                    WorldLabelBillboard.Attach(_localBuffLabel.gameObject, offsetBelowFeet: -6.4f);
                _localBuffRenderedId = 0u;
            }

            if (_localBuffRenderedId != client.ActiveVisualBuffId && _localBuffLabel != null)
            {
                _localBuffRenderedId = client.ActiveVisualBuffId;
                _localBuffLabel.text = "✦ " + CityCelebrationModels.GetVisualBuffName(_localBuffRenderedId) + " ✦";
            }

            _localBuffAnchor.transform.position = local.Go.transform.position;
        }

        private void HandleWorldLionClick(AppearanceClient client)
        {
            if (_slots.Count == 0 || client == null || client.ActionPending) return;
            if (!TryGetPointerDownScreenPosition(out Vector2 screenPos)) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

            var cam = Camera.main;
            if (cam == null) return;

            foreach (var kv in _slots)
            {
                var slot = kv.Value;
                if (slot.Kind != CityCelebrationKind.LionDance || slot.Root == null) continue;
                Vector3 worldCenter = slot.Root.transform.position + new Vector3(0f, 1.8f, 0f);
                Vector3 sp = cam.WorldToScreenPoint(worldCenter);
                if (sp.z <= 0f) continue;
                float dist = Vector2.Distance(screenPos, new Vector2(sp.x, sp.y));
                if (dist <= 92f)
                {
                    if (client.ClaimCityCelebrationGift(slot.CelebrationId))
                        _audio?.PlayCheerSfx();
                    return;
                }
            }
        }

        private static bool TryGetPointerDownScreenPosition(out Vector2 screenPos)
        {
            screenPos = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                screenPos = mouse.position.ReadValue();
                return true;
            }
            var touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.wasPressedThisFrame)
            {
                screenPos = touch.primaryTouch.position.ReadValue();
                return true;
            }
            return false;
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetMouseButtonDown(0))
            {
                screenPos = Input.mousePosition;
                return true;
            }
            return false;
#else
            return false;
#endif
        }

        private static Vector3 ResolveStageAnchor(GameClient game)
        {
            if (game != null && game.World.HasLocalPlayer
                && game.World.TryGetActor(game.World.LocalEntity, out var local)
                && local?.Go != null)
            {
                return local.Go.transform.position;
            }
            return new Vector3(150f, 0f, 64f);
        }

        private static void BillboardSpriteToCamera(SpriteRenderer sr, Camera cam)
        {
            if (sr == null || cam == null) return;
            sr.transform.rotation = cam.transform.rotation;
        }

        private uint NextRandUint()
        {
            uint x = _rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rngState = x != 0u ? x : 0x7A41E9B3u;
            return _rngState;
        }

        private float NextRand01() => (NextRandUint() & 0xFFFFu) / 65535f;

        private Sprite EnsureSparkSprite()
        {
            if (_sparkSprite != null) return _sparkSprite;
            var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            var pixels = new Color[32 * 32];
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                {
                    float dx = (x - 15.5f) / 14.5f;
                    float dy = (y - 15.5f) / 14.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = r >= 1f ? 0f : Mathf.Pow(1f - r, 1.6f);
                    pixels[y * 32 + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            _sparkTex = tex;
            _sparkSprite = Sprite.Create(tex, new Rect(0, 0, 32, 32), new Vector2(0.5f, 0.5f), 16f);
            return _sparkSprite;
        }

        private Sprite EnsureFallbackLionSprite()
        {
            if (_fallbackLionSprite != null) return _fallbackLionSprite;
            _fallbackLionTex = BuildFestiveDiscTexture(
                new Color(0.86f, 0.14f, 0.12f, 1f),
                new Color(0.99f, 0.80f, 0.22f, 1f));
            _fallbackLionSprite = Sprite.Create(_fallbackLionTex, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 32f);
            return _fallbackLionSprite;
        }

        private Sprite EnsureFallbackLanternSprite()
        {
            if (_fallbackLanternSprite != null) return _fallbackLanternSprite;
            _fallbackLanternTex = BuildFestiveDiscTexture(
                new Color(0.92f, 0.22f, 0.14f, 1f),
                new Color(1f, 0.88f, 0.45f, 1f));
            _fallbackLanternSprite = Sprite.Create(_fallbackLanternTex, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 32f);
            return _fallbackLanternSprite;
        }

        private static Texture2D BuildFestiveDiscTexture(Color fill, Color rim)
        {
            var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            var pixels = new Color[64 * 64];
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    float dx = (x - 31.5f) / 28f;
                    float dy = (y - 31.5f) / 28f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > 1f) pixels[y * 64 + x] = Color.clear;
                    else if (r > 0.78f) pixels[y * 64 + x] = rim;
                    else pixels[y * 64 + x] = fill;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        private void ClearAllStageObjects()
        {
            _audio?.StopAll();
            foreach (var kv in _slots)
            {
                if (kv.Value.Root != null)
                    Destroy(kv.Value.Root);
            }
            _slots.Clear();
            for (int i = 0; i < _sparkPool.Count; i++)
            {
                _sparkPool[i].Active = false;
                if (_sparkPool[i].Go != null) _sparkPool[i].Go.SetActive(false);
            }
            if (_localBuffAnchor != null)
            {
                Destroy(_localBuffAnchor);
                _localBuffAnchor = null;
                _localBuffLabel = null;
                _localBuffRenderedId = 0u;
            }
        }
    }
}
