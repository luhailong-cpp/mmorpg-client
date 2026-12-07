#if UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using AOT;
using Teampb;

namespace MmorpgClient.Game.Team.Voice
{
    /// <summary>
    /// 微信 / 抖音小游戏原生实时语音 P/Invoke 桥（Assets/Plugins/WebGL/MinigameVoice.jslib）。
    /// 全部使用显式非泛型委托 + [MonoPInvokeCallback] 防 IL2CPP AOT 裁剪，严格单线程主线程回调。
    /// </summary>
    public static class MinigameVoiceNative
    {
        private delegate void VoiceReplyCallback(int requestId, string value);
        private delegate void VoiceEventCallback(int eventKind, string detail);
        private delegate void VoiceSpeakersCallback(string speakersCsv);

        [DllImport("__Internal")] private static extern int MinigameVoiceHost();
        [DllImport("__Internal")] private static extern void MinigameVoiceSetCallbacks(VoiceEventCallback eventCallback, VoiceSpeakersCallback speakersCallback);
        [DllImport("__Internal")] private static extern void MinigameVoiceWechatLogin(int requestId, VoiceReplyCallback callback);
        [DllImport("__Internal")] private static extern void MinigameVoiceWechatJoin(int requestId, string groupId, string nonceStr, double timeStampSec, string signature, int muteMic, int muteEar, VoiceReplyCallback callback);
        [DllImport("__Internal")] private static extern void MinigameVoiceWechatSetMute(int muteMic, int muteEar);
        [DllImport("__Internal")] private static extern void MinigameVoiceWechatLeave();
        [DllImport("__Internal")] private static extern void MinigameVoiceDouyinJoin(int requestId, string appId, string channelId, string uid, string token, int muteMic, int muteEar, VoiceReplyCallback callback);
        [DllImport("__Internal")] private static extern void MinigameVoiceDouyinSetMute(int muteMic, int muteEar);
        [DllImport("__Internal")] private static extern void MinigameVoiceDouyinLeave();

        private static int _activeRequestId;
        private static Action<string> _pendingReply;
        private static Action<int, string> _eventListener;
        private static Action<string> _speakersListener;
        private static bool _callbacksRegistered;

        /// <summary>2 = 抖音小游戏(tt.getRtcEngine), 1 = 微信小游戏(wx.joinVoIPChat), 0 = 普通浏览器或不支持。</summary>
        public static int Host() => MinigameVoiceHost();

        public static void BindListeners(Action<int, string> onEvent, Action<string> onSpeakers)
        {
            _eventListener = onEvent;
            _speakersListener = onSpeakers;
            if (!_callbacksRegistered)
            {
                _callbacksRegistered = true;
                MinigameVoiceSetCallbacks(OnJsEvent, OnJsSpeakers);
            }
        }

        public static void UnbindListeners()
        {
            ++_activeRequestId;
            _pendingReply = null;
            _eventListener = null;
            _speakersListener = null;
        }

        public static void WechatLogin(Action<string> onCode)
        {
            int id = ++_activeRequestId;
            _pendingReply = onCode;
            MinigameVoiceWechatLogin(id, OnJsReply);
        }

        public static void WechatJoin(string groupId, string nonceStr, long timeStamp, string signature, bool muteMic, bool muteEar, Action<string> onError)
        {
            int id = ++_activeRequestId;
            _pendingReply = onError;
            MinigameVoiceWechatJoin(id, groupId, nonceStr, timeStamp, signature, muteMic ? 1 : 0, muteEar ? 1 : 0, OnJsReply);
        }

        public static void WechatSetMute(bool muteMic, bool muteEar) => MinigameVoiceWechatSetMute(muteMic ? 1 : 0, muteEar ? 1 : 0);
        public static void WechatLeave() { ++_activeRequestId; _pendingReply = null; MinigameVoiceWechatLeave(); }

        public static void DouyinJoin(string appId, string channelId, string uid, string token, bool muteMic, bool muteEar, Action<string> onError)
        {
            int id = ++_activeRequestId;
            _pendingReply = onError;
            MinigameVoiceDouyinJoin(id, appId, channelId, uid, token, muteMic ? 1 : 0, muteEar ? 1 : 0, OnJsReply);
        }

        public static void DouyinSetMute(bool muteMic, bool muteEar) => MinigameVoiceDouyinSetMute(muteMic ? 1 : 0, muteEar ? 1 : 0);
        public static void DouyinLeave() { ++_activeRequestId; _pendingReply = null; MinigameVoiceDouyinLeave(); }

        [MonoPInvokeCallback(typeof(VoiceReplyCallback))]
        private static void OnJsReply(int requestId, string value)
        {
            if (requestId != _activeRequestId) return;
            var cb = _pendingReply;
            _pendingReply = null;
            cb?.Invoke(value ?? string.Empty);
        }

        [MonoPInvokeCallback(typeof(VoiceEventCallback))]
        private static void OnJsEvent(int eventKind, string detail)
        {
            _eventListener?.Invoke(eventKind, detail ?? string.Empty);
        }

        [MonoPInvokeCallback(typeof(VoiceSpeakersCallback))]
        private static void OnJsSpeakers(string speakersCsv)
        {
            _speakersListener?.Invoke(speakersCsv ?? string.Empty);
        }
    }

    /// <summary>微信小游戏官方 wx.joinVoIPChat 组队语音通道。</summary>
    public sealed class WechatMinigameVoiceChannel : ITeamVoiceChannel
    {
        private static readonly IReadOnlyList<string> EmptySpeakers = Array.Empty<string>();
        private readonly List<string> _speakers = new List<string>();
        private TeamVoiceConnectionState _state = TeamVoiceConnectionState.Disconnected;
        private bool _micMuted;
        private bool _speakerMuted;
        private bool _disposed;

        public TeamVoicePlatform Platform => TeamVoicePlatform.WechatMinigame;
        public bool IsSupported => !_disposed && MinigameVoiceNative.Host() == 1;
        public TeamVoiceConnectionState ConnectionState => _state;
        public bool IsMicMuted => _micMuted;
        public bool IsSpeakerMuted => _speakerMuted;
        public IReadOnlyList<string> ActiveSpeakerIds => _speakers.Count == 0 ? EmptySpeakers : _speakers;

        public event Action<TeamVoiceConnectionState, string> ConnectionStateChanged;
        public event Action<IReadOnlyList<string>> ActiveSpeakersChanged;

        public WechatMinigameVoiceChannel()
        {
            MinigameVoiceNative.BindListeners(HandleJsEvent, HandleJsSpeakers);
        }

        public void PrepareJoinMetadata(Action<string> onLoginCodeReady, Action<string> onFailed)
        {
            if (!IsSupported) { onFailed?.Invoke("wechat_voice_unsupported"); return; }
            SetState(TeamVoiceConnectionState.Preparing, string.Empty);
            MinigameVoiceNative.WechatLogin(code =>
            {
                if (_disposed) return;
                if (string.IsNullOrEmpty(code))
                {
                    SetState(TeamVoiceConnectionState.Failed, "wx_login_failed");
                    onFailed?.Invoke("wx_login_failed");
                    return;
                }
                onLoginCodeReady?.Invoke(code);
            });
        }

        public void Join(TeamVoiceJoinRequest request, Action<TeamVoiceOpResult> onCompleted)
        {
            if (!IsSupported || request == null || string.IsNullOrEmpty(request.WechatGroupId) ||
                string.IsNullOrEmpty(request.WechatSignature))
            {
                SetState(TeamVoiceConnectionState.Failed, "wechat_voice_invalid_credentials");
                onCompleted?.Invoke(TeamVoiceOpResult.Fail("wechat_voice_invalid_credentials", "missing WeChat VoIPChat signature"));
                return;
            }
            _micMuted = request.StartMicMuted;
            _speakerMuted = request.StartSpeakerMuted;
            SetState(TeamVoiceConnectionState.Connecting, string.Empty);
            MinigameVoiceNative.WechatJoin(
                request.WechatGroupId, request.WechatNonceStr, request.WechatTimeStamp, request.WechatSignature,
                _micMuted, _speakerMuted,
                err =>
                {
                    if (_disposed) return;
                    if (string.IsNullOrEmpty(err))
                    {
                        SetState(TeamVoiceConnectionState.Connected, string.Empty);
                        onCompleted?.Invoke(TeamVoiceOpResult.Ok());
                    }
                    else
                    {
                        SetState(TeamVoiceConnectionState.Failed, err);
                        onCompleted?.Invoke(TeamVoiceOpResult.Fail("wechat_join_failed", err));
                    }
                });
        }

        public void Leave()
        {
            if (_disposed) return;
            MinigameVoiceNative.WechatLeave();
            ClearSpeakers();
            SetState(TeamVoiceConnectionState.Disconnected, string.Empty);
        }

        public void SetMicMuted(bool muted)
        {
            _micMuted = muted;
            if (IsSupported && _state == TeamVoiceConnectionState.Connected)
                MinigameVoiceNative.WechatSetMute(_micMuted, _speakerMuted);
        }

        public void SetSpeakerMuted(bool muted)
        {
            _speakerMuted = muted;
            if (IsSupported && _state == TeamVoiceConnectionState.Connected)
                MinigameVoiceNative.WechatSetMute(_micMuted, _speakerMuted);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            MinigameVoiceNative.WechatLeave();
            MinigameVoiceNative.UnbindListeners();
        }

        private void HandleJsEvent(int kind, string detail)
        {
            if (_disposed) return;
            if (kind == 1) SetState(TeamVoiceConnectionState.Connected, string.Empty);
            else if (kind == 2) { ClearSpeakers(); SetState(TeamVoiceConnectionState.Disconnected, detail); }
            else if (kind == 3 || kind == 4) { ClearSpeakers(); SetState(TeamVoiceConnectionState.Failed, detail); }
        }

        private void HandleJsSpeakers(string csv)
        {
            if (_disposed) return;
            _speakers.Clear();
            if (!string.IsNullOrEmpty(csv))
            {
                var parts = csv.Split(',');
                for (int i = 0; i < parts.Length; i++)
                    if (!string.IsNullOrWhiteSpace(parts[i])) _speakers.Add(parts[i].Trim());
            }
            ActiveSpeakersChanged?.Invoke(ActiveSpeakerIds);
        }

        private void ClearSpeakers()
        {
            if (_speakers.Count == 0) return;
            _speakers.Clear();
            ActiveSpeakersChanged?.Invoke(EmptySpeakers);
        }

        private void SetState(TeamVoiceConnectionState next, string reason)
        {
            if (_state == next && string.IsNullOrEmpty(reason)) return;
            _state = next;
            ConnectionStateChanged?.Invoke(next, reason ?? string.Empty);
        }
    }

    /// <summary>抖音小游戏官方 tt.getRtcEngine()（火山引擎 RTC）组队语音通道。</summary>
    public sealed class DouyinMinigameVoiceChannel : ITeamVoiceChannel
    {
        private static readonly IReadOnlyList<string> EmptySpeakers = Array.Empty<string>();
        private readonly List<string> _speakers = new List<string>();
        private TeamVoiceConnectionState _state = TeamVoiceConnectionState.Disconnected;
        private bool _micMuted;
        private bool _speakerMuted;
        private bool _disposed;

        public TeamVoicePlatform Platform => TeamVoicePlatform.DouyinMinigame;
        public bool IsSupported => !_disposed && MinigameVoiceNative.Host() == 2;
        public TeamVoiceConnectionState ConnectionState => _state;
        public bool IsMicMuted => _micMuted;
        public bool IsSpeakerMuted => _speakerMuted;
        public IReadOnlyList<string> ActiveSpeakerIds => _speakers.Count == 0 ? EmptySpeakers : _speakers;

        public event Action<TeamVoiceConnectionState, string> ConnectionStateChanged;
        public event Action<IReadOnlyList<string>> ActiveSpeakersChanged;

        public DouyinMinigameVoiceChannel()
        {
            MinigameVoiceNative.BindListeners(HandleJsEvent, HandleJsSpeakers);
        }

        public void PrepareJoinMetadata(Action<string> onLoginCodeReady, Action<string> onFailed)
        {
            if (!IsSupported) { onFailed?.Invoke("douyin_voice_unsupported"); return; }
            onLoginCodeReady?.Invoke(string.Empty);
        }

        public void Join(TeamVoiceJoinRequest request, Action<TeamVoiceOpResult> onCompleted)
        {
            if (!IsSupported || request == null || string.IsNullOrEmpty(request.DouyinAppId) ||
                string.IsNullOrEmpty(request.DouyinChannelId) || string.IsNullOrEmpty(request.DouyinToken))
            {
                SetState(TeamVoiceConnectionState.Failed, "douyin_voice_invalid_credentials");
                onCompleted?.Invoke(TeamVoiceOpResult.Fail("douyin_voice_invalid_credentials", "missing Douyin RTC token"));
                return;
            }
            _micMuted = request.StartMicMuted;
            _speakerMuted = request.StartSpeakerMuted;
            SetState(TeamVoiceConnectionState.Connecting, string.Empty);
            MinigameVoiceNative.DouyinJoin(
                request.DouyinAppId, request.DouyinChannelId, request.DouyinUserId, request.DouyinToken,
                _micMuted, _speakerMuted,
                err =>
                {
                    if (_disposed) return;
                    if (string.IsNullOrEmpty(err))
                    {
                        SetState(TeamVoiceConnectionState.Connected, string.Empty);
                        onCompleted?.Invoke(TeamVoiceOpResult.Ok());
                    }
                    else
                    {
                        SetState(TeamVoiceConnectionState.Failed, err);
                        onCompleted?.Invoke(TeamVoiceOpResult.Fail("douyin_join_failed", err));
                    }
                });
        }

        public void Leave()
        {
            if (_disposed) return;
            MinigameVoiceNative.DouyinLeave();
            ClearSpeakers();
            SetState(TeamVoiceConnectionState.Disconnected, string.Empty);
        }

        public void SetMicMuted(bool muted)
        {
            _micMuted = muted;
            if (IsSupported && _state == TeamVoiceConnectionState.Connected)
                MinigameVoiceNative.DouyinSetMute(_micMuted, _speakerMuted);
        }

        public void SetSpeakerMuted(bool muted)
        {
            _speakerMuted = muted;
            if (IsSupported && _state == TeamVoiceConnectionState.Connected)
                MinigameVoiceNative.DouyinSetMute(_micMuted, _speakerMuted);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            MinigameVoiceNative.DouyinLeave();
            MinigameVoiceNative.UnbindListeners();
        }

        private void HandleJsEvent(int kind, string detail)
        {
            if (_disposed) return;
            if (kind == 1) SetState(TeamVoiceConnectionState.Connected, string.Empty);
            else if (kind == 2) { ClearSpeakers(); SetState(TeamVoiceConnectionState.Disconnected, detail); }
            else if (kind == 3 || kind == 4) { ClearSpeakers(); SetState(TeamVoiceConnectionState.Failed, detail); }
        }

        private void HandleJsSpeakers(string csv)
        {
            if (_disposed) return;
            _speakers.Clear();
            if (!string.IsNullOrEmpty(csv))
            {
                var parts = csv.Split(',');
                for (int i = 0; i < parts.Length; i++)
                    if (!string.IsNullOrWhiteSpace(parts[i])) _speakers.Add(parts[i].Trim());
            }
            ActiveSpeakersChanged?.Invoke(ActiveSpeakerIds);
        }

        private void ClearSpeakers()
        {
            if (_speakers.Count == 0) return;
            _speakers.Clear();
            ActiveSpeakersChanged?.Invoke(EmptySpeakers);
        }

        private void SetState(TeamVoiceConnectionState next, string reason)
        {
            if (_state == next && string.IsNullOrEmpty(reason)) return;
            _state = next;
            ConnectionStateChanged?.Invoke(next, reason ?? string.Empty);
        }
    }
}
#endif
