using System;
using System.Collections.Generic;
using MmorpgClient.Audio;
using MmorpgClient.UI.Ugui.Tweening;
using UnityEngine;
using MmorpgClient.Game.Battle.Presentation;
using Image = UnityEngine.UI.Image;

namespace MmorpgClient.UI.Ugui.Battle
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 特效播放器(turn-battle-presentation.md §3 BattleFx):
    ///  - 序列帧 Image,8 帧按帧条自带 fps(ART_MANIFEST fps_hint,缺省 12fps)播放一遍,
    ///    时长与 delay 按 <see cref="BattleTempo"/> 倍率缩放(与拍时长同步);
    ///  - 按 target / source / 中点定位:调用方给设计坐标锚点(y 向下),按帧条 pivot 贴放;
    ///  - 对象池:Image 复用,播完回池,可同时播多个;
    ///  - 命中帧回调(默认第 4 帧,0 基 3):群攻多目标"同一拍飙血"由调用方在回调里做;
    ///  - Clear():观战抢占/断线时立刻回收全部,所有 tween 作废。
    /// 缺图(LoadFx 返回 null)静默返回 0 时长且立即触发命中回调,保证演出链不断。
    /// </summary>
    public sealed class BattleFxPlayer
    {
        public const float DefaultFps = 12f;
        public const int DefaultHitFrame = 3;

        private readonly RectTransform _layer;
        private readonly Stack<Image> _pool = new Stack<Image>();
        private readonly List<Image> _active = new List<Image>();
        private int _serial;

        public int ActiveCount => _active.Count;
        public int PooledCount => _pool.Count;

        public BattleFxPlayer(RectTransform layer)
        {
            _layer = layer;
        }

        /// <summary>两点中点(群攻大范围特效贴在目标区中心)。</summary>
        public static Vector2 Midpoint(Vector2 a, Vector2 b) => (a + b) * 0.5f;

        /// <summary>
        /// 帧条贴放矩形(设计坐标 y 向下):左上角与边长。anchor 为锚点,pivot 为帧条 pivot(0-1,y 向上)。
        /// 纯计算,EditMode 可测。
        /// </summary>
        public static Rect PlacementRect(Vector2 anchor, float size, Vector2 pivot)
        {
            float left = anchor.x - size * pivot.x;
            float top = anchor.y - size * (1f - pivot.y);
            return new Rect(left, top, size, size);
        }

        /// <summary>
        /// 播放一段特效。返回整段时长(秒,含 delay);onHitFrame 在播到 hitFrame 时触发一次
        /// (缺图时立即触发)。mirror=true 水平镜像(朝向左侧的斩击)。
        /// </summary>
        public float Play(string fxId, Vector2 anchor, float size, float delay = 0f,
            Action onHitFrame = null, int hitFrame = DefaultHitFrame, bool mirror = false, float fpsOverride = 0f,
            Action onComplete = null, Color? tint = null)
        {
            var strip = BattleArtCatalog.LoadFx(fxId);
            if (_layer == null || strip == null || strip.Count == 0)
            {
                SafeInvoke(onHitFrame);
                SafeInvoke(onComplete);
                return 0f;
            }

            float fps = fpsOverride > 0f ? fpsOverride : (strip.Fps > 0f ? strip.Fps : DefaultFps);
            float seconds = BattleTempo.Scale(strip.Count / fps);
            delay = delay > 0f ? BattleTempo.Scale(delay) : 0f;
            var rect = PlacementRect(anchor, size, strip.Pivot);

            var image = Rent();
            image.name = $"Fx_{fxId}_{++_serial}";
            image.sprite = strip.Frames[0];
            image.color = tint ?? Color.white;
            var rt = image.rectTransform;
            rt.anchoredPosition = new Vector2(rect.x, -rect.y);
            rt.sizeDelta = new Vector2(rect.width, rect.height);
            rt.localScale = new Vector3(mirror ? -1f : 1f, 1f, 1f);
            // 镜像时 pivot 在左上,翻转后会往左挂:把位置平移一个宽度
            if (mirror) rt.anchoredPosition += new Vector2(rect.width, 0f);
            rt.SetAsLastSibling();
            image.gameObject.SetActive(delay <= 0f);
            _active.Add(image);

            if (delay <= 0f && (fxId == "cast_charge" || fxId == "buff_rise" ||
                fxId == "zixiao_leizhen_telegraph" || fxId == "vfx_zixiao_alt_telegraph"))
            {
                GameAudioService.NotifyBattleFx(fxId, onImpact: false);
            }

            bool hitFired = false;
            int clampedHit = Mathf.Clamp(hitFrame, 0, strip.Count - 1);
            int lastFrame = -1;
            var go = image.gameObject;
            var tween = RealtimeTween.To(0f, strip.Count, seconds).SetEase(RealtimeEase.Linear).SetIgnoreEngineTimeScale(true)
                .SetTarget(go)
                .OnStart((RealtimeTweenCallback)(() => { if (go != null) go.SetActive(true); }))
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (go == null) { RealtimeTween.Kill(go); return; }
                    int frame = Mathf.Clamp(Mathf.FloorToInt(t.Value.x), 0, strip.Count - 1);
                    if (frame != lastFrame)
                    {
                        lastFrame = frame;
                        image.sprite = strip.Frames[frame];
                    }
                    if (!hitFired && frame >= clampedHit)
                    {
                        hitFired = true;
                        GameAudioService.NotifyBattleFx(fxId, onImpact: true);
                        SafeInvoke(onHitFrame);
                    }
                }))
                .OnComplete((RealtimeTweenCallback)(() =>
                {
                    if (!hitFired)
                    {
                        hitFired = true;
                        GameAudioService.NotifyBattleFx(fxId, onImpact: true);
                        SafeInvoke(onHitFrame);
                    }
                    Recycle(image);
                    SafeInvoke(onComplete);
                }));
            if (delay > 0f) tween.SetDelay(delay);
            return seconds + Mathf.Max(0f, delay);
        }

        /// <summary>沿胸口轨迹飞行，循环帧条，到达后才交给命中段；Clear 会取消到达回调。</summary>
        public float PlayTravel(string fxId, Vector2 from, Vector2 to, float size, float flightSeconds,
            Action onArrive = null, bool mirror = false, bool alignToPath = false, Color? tint = null)
        {
            var strip = BattleArtCatalog.LoadFx(fxId);
            if (_layer == null || strip == null || strip.Count == 0 || flightSeconds <= 0f)
            {
                SafeInvoke(onArrive);
                return 0f;
            }

            float fps = strip.Fps > 0f ? strip.Fps : DefaultFps;
            float seconds = BattleTempo.Scale(flightSeconds);
            var image = Rent();
            image.name = $"Fx_{fxId}_{++_serial}";
            image.sprite = strip.Frames[0];
            image.color = tint ?? Color.white;
            var rt = image.rectTransform;
            rt.sizeDelta = new Vector2(size, size);
            rt.localScale = new Vector3(!alignToPath && mirror ? -1f : 1f, 1f, 1f);
            if (alignToPath)
            {
                // The authored core is the rotation centre; UGUI's Y axis is opposite the design coordinates.
                rt.pivot = strip.Pivot;
                var direction = to - from;
                rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-direction.y, direction.x) * Mathf.Rad2Deg);
            }
            rt.SetAsLastSibling();
            Action<Vector2> place = anchor =>
            {
                if (alignToPath)
                {
                    rt.anchoredPosition = new Vector2(anchor.x, -anchor.y);
                    return;
                }
                var rect = PlacementRect(anchor, size, strip.Pivot);
                rt.anchoredPosition = new Vector2(rect.x + (mirror ? size : 0f), -rect.y);
            };
            place(from);
            image.gameObject.SetActive(true);
            _active.Add(image);
            GameAudioService.NotifyBattleProjectile(fxId);
            var go = image.gameObject;
            RealtimeTween.To(0f, 1f, seconds).SetEase(RealtimeEase.Linear).SetIgnoreEngineTimeScale(true)
                .SetTarget(go)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (go == null) { RealtimeTween.Kill(go); return; }
                    float progress = Mathf.Clamp01(t.Value.x);
                    place(Vector2.Lerp(from, to, progress));
                    int frame = Mathf.FloorToInt(progress * flightSeconds * fps) % strip.Count;
                    image.sprite = strip.Frames[frame];
                }))
                .OnComplete((RealtimeTweenCallback)(() =>
                {
                    Recycle(image);
                    SafeInvoke(onArrive);
                }));
            return seconds;
        }

        /// <summary>立刻回收全部在播特效(观战抢占/关屏)。</summary>
        public void Clear()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var image = _active[i];
                if (image != null) RealtimeTween.Kill(image.gameObject);
                ReturnToPool(image);
            }
            _active.Clear();
        }

        /// <summary>销毁全部对象(战斗屏销毁时)。</summary>
        public void Dispose()
        {
            Clear();
            GameAudioService.NotifyBattleEnded();
            while (_pool.Count > 0)
            {
                var image = _pool.Pop();
                if (image == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(image.gameObject);
                else UnityEngine.Object.DestroyImmediate(image.gameObject);
            }
        }

        private Image Rent()
        {
            while (_pool.Count > 0)
            {
                var pooled = _pool.Pop();
                if (pooled != null) return pooled;
            }
            var image = QdaoUguiFactory.CreateImage("Fx", _layer, 0f, 0f, 256f, 256f, null);
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private void Recycle(Image image)
        {
            if (!_active.Remove(image)) return;
            ReturnToPool(image);
        }

        private void ReturnToPool(Image image)
        {
            if (image == null) return;
            image.sprite = null;
            image.rectTransform.localScale = Vector3.one;
            image.rectTransform.localRotation = Quaternion.identity;
            image.rectTransform.pivot = new Vector2(0f, 1f);
            image.gameObject.SetActive(false);
            _pool.Push(image);
        }

        private static void SafeInvoke(Action action)
        {
            if (action == null) return;
            try { action(); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }

    /// <summary>
    /// 残影池:冲刺/逃跑时的半透明分身,挂在舞台层、插在本单位之下(同一 sibling 位),
    /// Image 复用(不再每次冲刺 new 两个 GameObject 再 Destroy,避免 Graphic 反复注册/注销触发画布重建)。
    /// pivot 取底中,anchoredPosition 直接给脚底点(UGUI 坐标),镜像用 x 缩放 −1 绕中心翻转。
    /// </summary>
    public sealed class BattleAfterimagePool
    {
        public const float DefaultSeconds = 0.25f;
        public const float DefaultAlpha = 0.45f;
        private static readonly Color GhostTint = new Color(0.8f, 0.9f, 1f, 1f);

        private readonly RectTransform _layer;
        private readonly Stack<Image> _pool = new Stack<Image>();
        private readonly List<Image> _active = new List<Image>();

        public int ActiveCount => _active.Count;
        public int PooledCount => _pool.Count;

        public BattleAfterimagePool(RectTransform layer)
        {
            _layer = layer;
        }

        /// <summary>在 footAnchored(UGUI anchoredPosition,脚底点)放一张 size 大小的残影并淡出。</summary>
        public void Spawn(Sprite sprite, Vector2 footAnchored, Vector2 size, bool mirrored, int siblingIndex,
            float seconds = DefaultSeconds, float alpha = DefaultAlpha)
        {
            if (_layer == null || sprite == null) return;
            var image = Rent();
            image.sprite = sprite;
            image.GetComponent<MmorpgClient.World.QdaoHdSpriteLeaseOwner>().BindSprite(sprite);
            image.GetComponent<BattleActionSpriteLeaseOwner>().BindSprite(sprite);
            image.color = new Color(GhostTint.r, GhostTint.g, GhostTint.b, alpha);
            var rt = image.rectTransform;
            rt.anchoredPosition = footAnchored;
            rt.sizeDelta = size;
            rt.localScale = new Vector3(mirrored ? -1f : 1f, 1f, 1f);
            rt.SetSiblingIndex(Mathf.Max(0, siblingIndex));
            image.gameObject.SetActive(true);
            _active.Add(image);
            GameAudioService.NotifyAfterimageWhoosh();

            var go = image.gameObject;
            RealtimeTween.To(alpha, 0f, BattleTempo.Scale(seconds)).SetEase(RealtimeEase.QuadOut).SetIgnoreEngineTimeScale(true)
                .SetTarget(go)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (go == null) { RealtimeTween.Kill(go); return; }
                    image.color = new Color(GhostTint.r, GhostTint.g, GhostTint.b, t.Value.x);
                }))
                .OnComplete((RealtimeTweenCallback)(() => Recycle(image)));
        }

        /// <summary>立刻回收全部在播残影(观战抢占/关屏)。</summary>
        public void Clear()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var image = _active[i];
                if (image != null) RealtimeTween.Kill(image.gameObject);
                ReturnToPool(image);
            }
            _active.Clear();
        }

        public void Dispose()
        {
            Clear();
            while (_pool.Count > 0)
            {
                var image = _pool.Pop();
                if (image == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(image.gameObject);
                else UnityEngine.Object.DestroyImmediate(image.gameObject);
            }
        }

        private Image Rent()
        {
            while (_pool.Count > 0)
            {
                var pooled = _pool.Pop();
                if (pooled != null) return pooled;
            }
            var image = QdaoUguiFactory.CreateImage("Afterimage", _layer, 0f, 0f, 100f, 100f, null);
            image.gameObject.AddComponent<MmorpgClient.World.QdaoHdSpriteLeaseOwner>();
            image.gameObject.AddComponent<BattleActionSpriteLeaseOwner>();
            image.preserveAspect = true;
            image.raycastTarget = false;
            image.rectTransform.pivot = new Vector2(0.5f, 0f);
            return image;
        }

        private void Recycle(Image image)
        {
            _active.Remove(image);
            ReturnToPool(image);
        }

        private void ReturnToPool(Image image)
        {
            if (image == null) return;
            image.sprite = null;
            image.GetComponent<MmorpgClient.World.QdaoHdSpriteLeaseOwner>().Clear();
            image.GetComponent<BattleActionSpriteLeaseOwner>().Clear();
            image.rectTransform.localScale = Vector3.one;
            image.gameObject.SetActive(false);
            _pool.Push(image);
        }
    }
}
