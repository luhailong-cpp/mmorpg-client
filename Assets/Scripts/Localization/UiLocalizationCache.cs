using System;

namespace MmorpgClient.Localization
{
    /// <summary>
    /// 随当前语种快照版本号自动失效的零分配只读缓存容器。
    /// 用于替代原先在静态构造期冻结为单一语言的 <c>static readonly</c> 数组或目录表：
    /// 稳态读取仅做一次整型版本号比较（零 GC），切换语言后下一次访问自动按新语种重建。
    /// </summary>
    public sealed class UiLocalizationCache<T>
    {
        private readonly Func<T> _factory;
        private int _version = int.MinValue;
        private T _value;

        public UiLocalizationCache(Func<T> factory)
        {
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        }

        public T Value
        {
            get
            {
                if (!UiText.IsLoaded && UiText.SnapshotVersion == 0)
                {
                    // Trigger default auto-probe once before capturing SnapshotVersion so offline
                    // EditMode tests see real pack text on the very first access.
                    UiText.TryGet(100001u, out _);
                }

                int currentVersion = UiText.SnapshotVersion;
                if (_version != currentVersion)
                {
                    _value = _factory();
                    _version = currentVersion;
                }
                return _value;
            }
        }
    }
}
