using System;
using System.Collections.Generic;
using Teampb;
#if (MMORPG_ENABLE_LIVEKIT_SDK && !UNITY_WEBGL) || (UNITY_WEBGL && !UNITY_EDITOR && MMORPG_ENABLE_LIVEKIT_WEBGL_SDK)
using System.Collections;
using LiveKit;
using UnityEngine;
#endif

namespace MmorpgClient.Game.Team.Voice
{
    /// <summary>
    /// LiveKit 实时语音通道适配器（PC / iOS / Android 原生 App 与标准浏览器 WebGL 全端互通）：
    /// - PC / iOS / Android：安装 UPM 包 https://github.com/livekit/client-sdk-unity.git 并定义 MMORPG_ENABLE_LIVEKIT_SDK；
    /// - 标准浏览器 WebGL：安装 UPM 包 https://github.com/livekit/client-sdk-unity-web.git 并定义 MMORPG_ENABLE_LIVEKIT_WEBGL_SDK；
    /// - 未定义对应编译宏时（默认首审纯净包），<see cref="IsCompiledEnabled"/> 为 false 且零第三方 SDK 符号残留。
    /// </summary>
    public sealed class LiveKitTeamVoiceChannel : ITeamVoiceChannel
    {
        private static readonly IReadOnlyList<string> EmptySpeakers = Array.Empty<string>();

        public static bool IsCompiledEnabled
        {
            get
            {
#if (MMORPG_ENABLE_LIVEKIT_SDK && !UNITY_WEBGL) || (UNITY_WEBGL && !UNITY_EDITOR && MMORPG_ENABLE_LIVEKIT_WEBGL_SDK)
                return true;
#else
                return false;
#endif
            }
        }

        private readonly List<string> _speakers = new List<string>();
        private TeamVoiceConnectionState _state = TeamVoiceConnectionState.Disconnected;
        private bool _micMuted;
        private bool _speakerMuted;
        private bool _disposed;

        public TeamVoicePlatform Platform => TeamVoicePlatform.Livekit;
        public bool IsSupported => !_disposed && IsCompiledEnabled;
        public TeamVoiceConnectionState ConnectionState => _state;
        public bool IsMicMuted => _micMuted;
        public bool IsSpeakerMuted => _speakerMuted;
        public IReadOnlyList<string> ActiveSpeakerIds => _speakers.Count == 0 ? EmptySpeakers : _speakers;

        public event Action<TeamVoiceConnectionState, string> ConnectionStateChanged;
#if (MMORPG_ENABLE_LIVEKIT_SDK && !UNITY_WEBGL) || (UNITY_WEBGL && !UNITY_EDITOR && MMORPG_ENABLE_LIVEKIT_WEBGL_SDK)
        public event Action<IReadOnlyList<string>> ActiveSpeakersChanged;
#else
        public event Action<IReadOnlyList<string>> ActiveSpeakersChanged { add { } remove { } }
#endif

        public void PrepareJoinMetadata(Action<string> onLoginCodeReady, Action<string> onFailed)
        {
            if (!IsSupported)
            {
                onFailed?.Invoke("livekit_sdk_disabled");
                return;
            }
            // LiveKit 不需要微信小游戏一次性 login code，直接进入向服务端申请 JWT 流程。
            onLoginCodeReady?.Invoke(string.Empty);
        }

#if MMORPG_ENABLE_LIVEKIT_SDK && !UNITY_WEBGL
        private sealed class CoroutineRunner : MonoBehaviour { }

        private Room _room;
        private CoroutineRunner _runner;
        private readonly List<AudioSource> _remoteSources = new List<AudioSource>();
        private int _connectGen;

        public void Join(TeamVoiceJoinRequest request, Action<TeamVoiceOpResult> onCompleted)
        {
            if (_disposed || request == null || string.IsNullOrWhiteSpace(request.LiveKitServerUrl) ||
                string.IsNullOrWhiteSpace(request.LiveKitAccessToken))
            {
                SetState(TeamVoiceConnectionState.Failed, "livekit_invalid_credentials");
                onCompleted?.Invoke(TeamVoiceOpResult.Fail("livekit_invalid_credentials", "missing serverUrl or accessToken"));
                return;
            }
            LeaveInternal(emitDisconnected: false);
            _micMuted = request.StartMicMuted;
            _speakerMuted = request.StartSpeakerMuted;
            int gen = ++_connectGen;
            SetState(TeamVoiceConnectionState.Connecting, string.Empty);
            EnsureRunner();
            _runner.StartCoroutine(ConnectRoutine(gen, request, onCompleted));
        }

        private IEnumerator ConnectRoutine(int gen, TeamVoiceJoinRequest request, Action<TeamVoiceOpResult> onCompleted)
        {
            var room = new Room();
            _room = room;
            room.Disconnected += HandleRoomDisconnected;
            room.ActiveSpeakersChanged += HandleActiveSpeakersChanged;
            room.TrackSubscribed += HandleTrackSubscribed;
            room.TrackUnsubscribed += HandleTrackUnsubscribed;

            var connect = room.Connect(request.LiveKitServerUrl, request.LiveKitAccessToken, new RoomOptions
            {
                AutoSubscribe = true,
            });
            yield return connect;
            if (_disposed || gen != _connectGen || !ReferenceEquals(_room, room))
            {
                room.Disconnect();
                yield break;
            }
            if (connect.IsError)
            {
                LeaveInternal(emitDisconnected: false);
                SetState(TeamVoiceConnectionState.Failed, "livekit_connect_failed");
                onCompleted?.Invoke(TeamVoiceOpResult.Fail("livekit_connect_failed", "LiveKit connect failed"));
                yield break;
            }

            ApplyMicState();
            ApplySpeakerState();
            SetState(TeamVoiceConnectionState.Connected, string.Empty);
            onCompleted?.Invoke(TeamVoiceOpResult.Ok());
        }

        public void Leave()
        {
            LeaveInternal(emitDisconnected: true);
        }

        public void SetMicMuted(bool muted)
        {
            _micMuted = muted;
            ApplyMicState();
        }

        public void SetSpeakerMuted(bool muted)
        {
            _speakerMuted = muted;
            ApplySpeakerState();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            LeaveInternal(emitDisconnected: false);
            if (_runner != null)
            {
                UnityEngine.Object.Destroy(_runner.gameObject);
                _runner = null;
            }
        }

        private void EnsureRunner()
        {
            if (_runner != null) return;
            var go = new GameObject("[LiveKitTeamVoiceRunner]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _runner = go.AddComponent<CoroutineRunner>();
        }

        private void ApplyMicState()
        {
            if (_room?.LocalParticipant == null) return;
            _room.LocalParticipant.SetMicrophoneEnabled(!_micMuted);
        }

        private void ApplySpeakerState()
        {
            for (int i = _remoteSources.Count - 1; i >= 0; i--)
            {
                if (_remoteSources[i] == null) { _remoteSources.RemoveAt(i); continue; }
                _remoteSources[i].mute = _speakerMuted;
            }
        }

        private void HandleTrackSubscribed(IRemoteTrack track, RemoteTrackPublication publication, RemoteParticipant participant)
        {
            if (_disposed || _runner == null || !(track is RemoteAudioTrack audioTrack)) return;
            var source = _runner.gameObject.AddComponent<AudioSource>();
            source.mute = _speakerMuted;
            audioTrack.AttachAudioSource(source);
            _remoteSources.Add(source);
        }

        private void HandleTrackUnsubscribed(IRemoteTrack track, RemoteTrackPublication publication, RemoteParticipant participant)
        {
            ApplySpeakerState();
        }

        private void HandleActiveSpeakersChanged(List<Participant> speakers)
        {
            if (_disposed) return;
            _speakers.Clear();
            if (speakers != null)
            {
                for (int i = 0; i < speakers.Count; i++)
                {
                    if (!string.IsNullOrEmpty(speakers[i]?.Identity))
                        _speakers.Add(speakers[i].Identity);
                }
            }
            ActiveSpeakersChanged?.Invoke(ActiveSpeakerIds);
        }

        private void HandleRoomDisconnected(Room room)
        {
            if (!ReferenceEquals(_room, room)) return;
            LeaveInternal(emitDisconnected: true);
        }

        private void LeaveInternal(bool emitDisconnected)
        {
            ++_connectGen;
            if (_room != null)
            {
                var room = _room;
                _room = null;
                room.Disconnected -= HandleRoomDisconnected;
                room.ActiveSpeakersChanged -= HandleActiveSpeakersChanged;
                room.TrackSubscribed -= HandleTrackSubscribed;
                room.TrackUnsubscribed -= HandleTrackUnsubscribed;
                room.Disconnect();
            }
            for (int i = 0; i < _remoteSources.Count; i++)
            {
                if (_remoteSources[i] != null) UnityEngine.Object.Destroy(_remoteSources[i]);
            }
            _remoteSources.Clear();
            if (_speakers.Count > 0)
            {
                _speakers.Clear();
                ActiveSpeakersChanged?.Invoke(EmptySpeakers);
            }
            if (emitDisconnected && _state != TeamVoiceConnectionState.Disconnected)
            {
                SetState(TeamVoiceConnectionState.Disconnected, string.Empty);
            }
            else if (!emitDisconnected)
            {
                _state = TeamVoiceConnectionState.Disconnected;
            }
        }
#elif UNITY_WEBGL && !UNITY_EDITOR && MMORPG_ENABLE_LIVEKIT_WEBGL_SDK
        private sealed class WebCoroutineRunner : MonoBehaviour { }

        private Room _room;
        private WebCoroutineRunner _runner;
        private int _connectGen;

        public void Join(TeamVoiceJoinRequest request, Action<TeamVoiceOpResult> onCompleted)
        {
            if (_disposed || request == null || string.IsNullOrWhiteSpace(request.LiveKitServerUrl) ||
                string.IsNullOrWhiteSpace(request.LiveKitAccessToken))
            {
                SetState(TeamVoiceConnectionState.Failed, "livekit_web_invalid_credentials");
                onCompleted?.Invoke(TeamVoiceOpResult.Fail("livekit_web_invalid_credentials", "missing serverUrl or accessToken"));
                return;
            }
            LeaveInternal(emitDisconnected: false);
            _micMuted = request.StartMicMuted;
            _speakerMuted = request.StartSpeakerMuted;
            int gen = ++_connectGen;
            SetState(TeamVoiceConnectionState.Connecting, string.Empty);
            EnsureRunner();
            _runner.StartCoroutine(ConnectWebRoutine(gen, request, onCompleted));
        }

        private IEnumerator ConnectWebRoutine(int gen, TeamVoiceJoinRequest request, Action<TeamVoiceOpResult> onCompleted)
        {
            var room = new Room();
            _room = room;
            room.Disconnected += HandleWebRoomDisconnected;
            var connect = room.Connect(request.LiveKitServerUrl, request.LiveKitAccessToken, new RoomConnectOptions());
            yield return connect;
            if (_disposed || gen != _connectGen || !ReferenceEquals(_room, room))
            {
                room.Disconnect();
                yield break;
            }
            if (connect.IsError)
            {
                LeaveInternal(emitDisconnected: false);
                SetState(TeamVoiceConnectionState.Failed, "livekit_web_connect_failed");
                onCompleted?.Invoke(TeamVoiceOpResult.Fail("livekit_web_connect_failed", "LiveKit WebGL connect failed"));
                yield break;
            }
            room.LocalParticipant?.SetMicrophoneEnabled(!_micMuted);
            SetState(TeamVoiceConnectionState.Connected, string.Empty);
            onCompleted?.Invoke(TeamVoiceOpResult.Ok());
        }

        public void Leave() => LeaveInternal(emitDisconnected: true);

        public void SetMicMuted(bool muted)
        {
            _micMuted = muted;
            _room?.LocalParticipant?.SetMicrophoneEnabled(!_micMuted);
        }

        public void SetSpeakerMuted(bool muted)
        {
            _speakerMuted = muted;
            // shortcut: WebGL LiveKit remote audio element mute deferred until livekit/client-sdk-unity-web UPM version is pinned, wire via TrackSubscribed RemoteAudioTrack.SetMuted on package install.
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            LeaveInternal(emitDisconnected: false);
            if (_runner != null)
            {
                UnityEngine.Object.Destroy(_runner.gameObject);
                _runner = null;
            }
        }

        private void EnsureRunner()
        {
            if (_runner != null) return;
            var go = new GameObject("[LiveKitWebTeamVoiceRunner]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _runner = go.AddComponent<WebCoroutineRunner>();
        }

        private void HandleWebRoomDisconnected() => LeaveInternal(emitDisconnected: true);

        private void LeaveInternal(bool emitDisconnected)
        {
            ++_connectGen;
            if (_room != null)
            {
                var room = _room;
                _room = null;
                room.Disconnected -= HandleWebRoomDisconnected;
                room.Disconnect();
            }
            if (_speakers.Count > 0)
            {
                _speakers.Clear();
                ActiveSpeakersChanged?.Invoke(EmptySpeakers);
            }
            if (emitDisconnected && _state != TeamVoiceConnectionState.Disconnected)
                SetState(TeamVoiceConnectionState.Disconnected, string.Empty);
            else if (!emitDisconnected)
                _state = TeamVoiceConnectionState.Disconnected;
        }
#else
        public void Join(TeamVoiceJoinRequest request, Action<TeamVoiceOpResult> onCompleted)
        {
            SetState(TeamVoiceConnectionState.Failed, "livekit_sdk_disabled");
            onCompleted?.Invoke(TeamVoiceOpResult.Fail("livekit_sdk_disabled", "LiveKit Unity SDK compile define is disabled"));
        }

        public void Leave()
        {
            if (_state != TeamVoiceConnectionState.Disconnected)
                SetState(TeamVoiceConnectionState.Disconnected, string.Empty);
        }

        public void SetMicMuted(bool muted) => _micMuted = muted;
        public void SetSpeakerMuted(bool muted) => _speakerMuted = muted;
        public void Dispose() => _disposed = true;
#endif

        private void SetState(TeamVoiceConnectionState next, string reason)
        {
            if (_state == next && string.IsNullOrEmpty(reason)) return;
            _state = next;
            ConnectionStateChanged?.Invoke(next, reason ?? string.Empty);
        }
    }
}
