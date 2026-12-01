using MmorpgClient.Game;
using UnityEngine;

namespace MmorpgClient.Core
{
    /// <summary>
    /// Unity 7 CoreCLR 局部热重载（无全量 Domain Reload）下，每次进 Play Mode 复位纯 C# 静态事件总线，
    /// 避免上次运行的订阅者或回调残留在跨次运行之间。
    /// </summary>
    internal static class UnityPlayModeStaticReset
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnSubsystemRegistration()
        {
            UiDomainEvents.ResetForTests();
        }
    }
}
