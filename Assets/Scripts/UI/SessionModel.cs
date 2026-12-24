using System.Collections.Generic;
using MmorpgClient.Core;
using MmorpgClient.Net;
using UnityEngine;

namespace MmorpgClient.UI
{
    /// <summary>
    /// Cross-screen mutable state. Owned by <see cref="AppBootstrap"/>, passed
    /// into every screen so they can read selections from prior steps and
    /// stash their own outputs without a global singleton.
    ///
    /// Durable bits (gateway url, last account, recent zones) round-trip
    /// through <see cref="ClientSettings"/> (PlayerPrefs). Secrets (password,
    /// tokens) live only in memory by design.
    /// </summary>
    public sealed class SessionModel
    {
        public string Account;
        public string Password = "";
        public string GatewayBaseUrl;

        private string _deviceId;

        /// <summary>
        /// Stable per-device id for risk control / queue reconnect bypass. 第一次进区时才读:SessionModel 在启动时就建好,
        /// 同意《隐私政策》之前不能读设备标识(安卓上是 Android ID,国内应用商店的合规检测会查,服务端设计稿 §3.9)。
        /// </summary>
        public string DeviceId => _deviceId ??= ReadDeviceId();

        /// <summary>
        /// 网页与小游戏构建一律用本机生成的安装标识:引擎文档没写它在网页上给什么,万一所有人拿到同一个占位值,服务端会当成同一台设备。
        /// 别的平台给不出标识时也用它。
        /// </summary>
        private static string ReadDeviceId()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return ClientSettings.InstallId;
#else
            string id = SystemInfo.deviceUniqueIdentifier;
            return string.IsNullOrEmpty(id) || id == SystemInfo.unsupportedIdentifier ? ClientSettings.InstallId : id;
#endif
        }

        public readonly List<ServerListZone> Zones = new();

        /// <summary>Selected zone id (authoritative). 0 = none.</summary>
        public uint SelectedZoneId;

        /// <summary>Kept for legacy screens indexing into <see cref="Zones"/>.</summary>
        public int SelectedZoneIndex = -1;

        public ServerListZone SelectedZone
        {
            get
            {
                if (SelectedZoneId != 0)
                {
                    foreach (var z in Zones)
                        if (z.zone_id == SelectedZoneId) return z;
                }
                return (SelectedZoneIndex >= 0 && SelectedZoneIndex < Zones.Count) ? Zones[SelectedZoneIndex] : null;
            }
        }

        /// <summary>Most-recent-first zone ids this device entered successfully.</summary>
        public readonly List<uint> RecentZoneIds = new();

        public readonly List<AnnouncementItem> Announcements = new();

        // HTTP login result (new path): tokens + account player list.
        public string AccessToken;
        public string RefreshToken;
        public long AccessTokenExpire;
        public long RefreshTokenExpire;
        public readonly List<GatewayPlayerInfo> Players = new();

        public int    RoleArchetypeIndex = 0;
        // 旧建角流程的本地昵称,只剩头顶名最后一级兜底。角色名以服务端为准(GameClient.ResolveRoleName),
        // 默认空:写死"云行客"会让没带名字的角色头顶显示一个并不存在的名字(03-names §3.22)。
        public string RoleNickname = "";

        // V3 character pack selection. -1 = none chosen yet (RoleCreateScreen
        // falls back to RoleArchetypeIndex). SelectedWeaponV3Index defaults to
        // the character's starter weapon when not overridden.
        public int    SelectedCharacterV3Index = -1;
        public int    SelectedWeaponV3Index    = -1;

        public uint  StartSceneConfigId = 1;
        public ulong StartSceneId       = 0;

        public SessionModel()
        {
            GatewayBaseUrl = ClientSettings.GatewayBaseUrl;
            // dev_ 前缀对齐 login 的 DevPasswordAuth.AllowedAccountPrefixes;
            // 密码填 LOGIN_DEV_PASSWORD_SHARED_SECRET 环境变量的值。
            Account = string.IsNullOrEmpty(ClientSettings.LastAccount) ? "dev_demo" : ClientSettings.LastAccount;
#if UNITY_WEBGL && !UNITY_EDITOR
            if (Debug.isDebugBuild)
            {
                if (!string.IsNullOrEmpty(ClientLaunchArguments.WebAccountOverride))
                    Account = ClientLaunchArguments.WebAccountOverride;
                if (!string.IsNullOrEmpty(ClientLaunchArguments.WebPasswordOverride))
                    Password = ClientLaunchArguments.WebPasswordOverride;
            }
#endif
            foreach (var z in ClientSettings.ParseRecentZones())
                RecentZoneIds.Add(z);
        }

        /// <summary>Mirror the token pair the client ended up with (TCP login may rotate it).</summary>
        public void SetTokensFromClient(Game.GameClient client)
        {
            if (client == null) return;
            AccessToken = client.AccessToken;
            RefreshToken = client.RefreshToken;
        }

        /// <summary>Record a successful zone entry (front of the recent list, deduped, capped).</summary>
        public void RecordZoneEntered(uint zoneId)
        {
            if (zoneId == 0) return;
            RecentZoneIds.Remove(zoneId);
            RecentZoneIds.Insert(0, zoneId);
            const int cap = 8;
            if (RecentZoneIds.Count > cap)
                RecentZoneIds.RemoveRange(cap, RecentZoneIds.Count - cap);
            ClientSettings.SaveRecentZones(RecentZoneIds);
            ClientSettings.LastAccount = Account ?? "";
            ClientSettings.ZoneId = zoneId;
        }
    }
}
