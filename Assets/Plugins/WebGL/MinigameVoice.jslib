// 微信 / 抖音小游戏的组队实时语音桥，给 MinigameVoiceBridges.cs 使用。
// 硬合规与稳定性约束：
// 1. 宿主探测强制先判 tt（抖音小游戏火山 RTC）再判 wx（微信小游戏 wx.joinVoIPChat），避免抖音宿主暴露 wx 兼容对象导致误判；
// 2. 全部回调通过显式请求号与单线程主线程回调回传 C#，严禁阻塞或依赖多线程；
// 3. 微信 session_key 仅存在于服务端，本桥只通过 wx.login() 取一次性 code 交由服务端现换现弃签名。
mergeInto(LibraryManager.library, {
  $MinigameVoiceState: {
    activeReqId: 0,
    activeCallback: 0,
    eventCallback: 0,
    speakersCallback: 0,
    wxListenersBound: false,
    wxSpeakersFn: null,
    wxInterruptedFn: null,
    dyEngine: null,
    dyAppId: '',
    dyListenersBound: false,
    inRoom: false
  },

  $MinigameVoiceReply__deps: ['$lengthBytesUTF8', '$stringToUTF8', 'malloc', 'free'],
  $MinigameVoiceReply: function (callback, requestId, text) {
    if (!callback) return;
    var msg = text ? String(text) : '';
    var size = lengthBytesUTF8(msg) + 1;
    var buffer = _malloc(size);
    stringToUTF8(msg, buffer, size);
    {{{ makeDynCall('vii', 'callback') }}}(requestId, buffer);
    _free(buffer);
  },

  $MinigameVoiceEmitEvent__deps: ['$MinigameVoiceState', '$lengthBytesUTF8', '$stringToUTF8', 'malloc', 'free'],
  $MinigameVoiceEmitEvent: function (eventKind, detail) {
    var cb = MinigameVoiceState.eventCallback;
    if (!cb) return;
    var msg = detail ? String(detail) : '';
    var size = lengthBytesUTF8(msg) + 1;
    var buffer = _malloc(size);
    stringToUTF8(msg, buffer, size);
    {{{ makeDynCall('vii', 'cb') }}}(eventKind, buffer);
    _free(buffer);
  },

  $MinigameVoiceEmitSpeakers__deps: ['$MinigameVoiceState', '$lengthBytesUTF8', '$stringToUTF8', 'malloc', 'free'],
  $MinigameVoiceEmitSpeakers: function (csv) {
    var cb = MinigameVoiceState.speakersCallback;
    if (!cb) return;
    var msg = csv ? String(csv) : '';
    var size = lengthBytesUTF8(msg) + 1;
    var buffer = _malloc(size);
    stringToUTF8(msg, buffer, size);
    {{{ makeDynCall('vi', 'cb') }}}(buffer);
    _free(buffer);
  },

  // 2 = 抖音小游戏(tt.getRtcEngine), 1 = 微信小游戏(wx.joinVoIPChat), 0 = 普通浏览器或不支持。先判 tt 再判 wx。
  MinigameVoiceHost: function () {
    if (typeof tt !== 'undefined' && tt && typeof tt.getRtcEngine === 'function') return 2;
    if (typeof wx !== 'undefined' && wx && typeof wx.joinVoIPChat === 'function') return 1;
    return 0;
  },

  MinigameVoiceSetCallbacks__deps: ['$MinigameVoiceState'],
  MinigameVoiceSetCallbacks: function (eventCallback, speakersCallback) {
    MinigameVoiceState.eventCallback = eventCallback || 0;
    MinigameVoiceState.speakersCallback = speakersCallback || 0;
  },

  // 微信小游戏：获取一次性 wx.login() code，由服务端换取 session_key 并计算 wx.joinVoIPChat 签名。
  MinigameVoiceWechatLogin__deps: ['$MinigameVoiceReply'],
  MinigameVoiceWechatLogin: function (requestId, callback) {
    var replied = false;
    var finish = function (value) {
      if (replied) return;
      replied = true;
      MinigameVoiceReply(callback, requestId, value);
    };
    try {
      if (typeof wx === 'undefined' || !wx || typeof wx.login !== 'function') {
        finish('');
        return;
      }
      wx.login({
        success: function (res) { finish((res && res.code) || ''); },
        fail: function () { finish(''); }
      });
    } catch (e) {
      finish('');
    }
  },

  MinigameVoiceWechatJoin__deps: ['$MinigameVoiceState', '$MinigameVoiceReply', '$MinigameVoiceEmitEvent', '$MinigameVoiceEmitSpeakers', '$UTF8ToString'],
  MinigameVoiceWechatJoin: function (requestId, groupIdPtr, nonceStrPtr, timeStampSec, signaturePtr, muteMic, muteEar, callback) {
    var replied = false;
    var finish = function (errText) {
      if (replied) return;
      replied = true;
      MinigameVoiceReply(callback, requestId, errText);
    };
    try {
      if (typeof wx === 'undefined' || !wx || typeof wx.joinVoIPChat !== 'function') {
        finish('wechat_voip_unavailable');
        return;
      }
      if (!MinigameVoiceState.wxListenersBound) {
        MinigameVoiceState.wxListenersBound = true;
        if (typeof wx.onVoIPChatSpeakersChanged === 'function') {
          MinigameVoiceState.wxSpeakersFn = function (res) {
            var list = (res && Array.isArray(res.openIdList)) ? res.openIdList : [];
            MinigameVoiceEmitSpeakers(list.join(','));
          };
          wx.onVoIPChatSpeakersChanged(MinigameVoiceState.wxSpeakersFn);
        }
        if (typeof wx.onVoIPChatInterrupted === 'function') {
          MinigameVoiceState.wxInterruptedFn = function (res) {
            MinigameVoiceState.inRoom = false;
            var reason = (res && (res.errMsg || res.errCode)) ? String(res.errMsg || res.errCode) : 'interrupted';
            MinigameVoiceEmitEvent(3, reason);
          };
          wx.onVoIPChatInterrupted(MinigameVoiceState.wxInterruptedFn);
        }
      }
      wx.joinVoIPChat({
        groupId: UTF8ToString(groupIdPtr),
        nonceStr: UTF8ToString(nonceStrPtr),
        timeStamp: Number(timeStampSec),
        signature: UTF8ToString(signaturePtr),
        muteConfig: {
          muteMicrophone: !!muteMic,
          muteEarphone: !!muteEar
        },
        success: function () {
          MinigameVoiceState.inRoom = true;
          MinigameVoiceEmitEvent(1, '');
          finish('');
        },
        fail: function (err) {
          MinigameVoiceState.inRoom = false;
          var msg = (err && (err.errMsg || err.errCode)) ? String(err.errMsg || err.errCode) : 'join_failed';
          finish(msg);
        }
      });
    } catch (e) {
      MinigameVoiceState.inRoom = false;
      finish(String((e && e.message) || e || 'exception'));
    }
  },

  MinigameVoiceWechatSetMute: function (muteMic, muteEar) {
    try {
      if (typeof wx === 'undefined' || !wx || typeof wx.updateVoIPChatMuteConfig !== 'function') return;
      wx.updateVoIPChatMuteConfig({
        muteConfig: {
          muteMicrophone: !!muteMic,
          muteEarphone: !!muteEar
        }
      });
    } catch (e) {
      // ignore mute update failure when not in room
    }
  },

  MinigameVoiceWechatLeave__deps: ['$MinigameVoiceState', '$MinigameVoiceEmitEvent'],
  MinigameVoiceWechatLeave: function () {
    MinigameVoiceState.inRoom = false;
    try {
      if (typeof wx !== 'undefined' && wx && typeof wx.exitVoIPChat === 'function') {
        wx.exitVoIPChat({});
      }
    } catch (e) {
      // ignore
    }
    MinigameVoiceEmitEvent(2, '');
  },

  // 抖音小游戏：tt.getRtcEngine(appId)（火山引擎 RTC 原生组件）。
  MinigameVoiceDouyinJoin__deps: ['$MinigameVoiceState', '$MinigameVoiceReply', '$MinigameVoiceEmitEvent', '$MinigameVoiceEmitSpeakers', '$UTF8ToString'],
  MinigameVoiceDouyinJoin: function (requestId, appIdPtr, channelIdPtr, uidPtr, tokenPtr, muteMic, muteEar, callback) {
    var replied = false;
    var finish = function (errText) {
      if (replied) return;
      replied = true;
      MinigameVoiceReply(callback, requestId, errText);
    };
    try {
      if (typeof tt === 'undefined' || !tt || typeof tt.getRtcEngine !== 'function') {
        finish('douyin_rtc_unavailable');
        return;
      }
      var appId = UTF8ToString(appIdPtr);
      var channelId = UTF8ToString(channelIdPtr);
      var uid = UTF8ToString(uidPtr);
      var token = UTF8ToString(tokenPtr);
      if (!MinigameVoiceState.dyEngine || MinigameVoiceState.dyAppId !== appId) {
        MinigameVoiceState.dyEngine = tt.getRtcEngine(appId);
        MinigameVoiceState.dyAppId = appId;
        MinigameVoiceState.dyListenersBound = false;
      }
      var engine = MinigameVoiceState.dyEngine;
      if (!engine) {
        finish('douyin_rtc_engine_null');
        return;
      }
      MinigameVoiceState.activeReqId = requestId;
      MinigameVoiceState.activeCallback = callback;

      if (!MinigameVoiceState.dyListenersBound) {
        MinigameVoiceState.dyListenersBound = true;
        if (typeof engine.onJoinChannelSuccess === 'function') {
          engine.onJoinChannelSuccess(function () {
            MinigameVoiceState.inRoom = true;
            var cb = MinigameVoiceState.activeCallback;
            var rid = MinigameVoiceState.activeReqId;
            MinigameVoiceState.activeCallback = 0;
            MinigameVoiceState.activeReqId = 0;
            MinigameVoiceEmitEvent(1, '');
            if (cb && rid) MinigameVoiceReply(cb, rid, '');
          });
        }
        if (typeof engine.onConnectionLost === 'function') {
          engine.onConnectionLost(function () {
            MinigameVoiceState.inRoom = false;
            MinigameVoiceEmitEvent(3, 'connection_lost');
          });
        }
        if (typeof engine.onError === 'function') {
          engine.onError(function (err) {
            var msg = (err && (err.errMsg || err.errCode || err.code)) ? String(err.errMsg || err.errCode || err.code) : 'rtc_error';
            var cb = MinigameVoiceState.activeCallback;
            var rid = MinigameVoiceState.activeReqId;
            MinigameVoiceState.activeCallback = 0;
            MinigameVoiceState.activeReqId = 0;
            if (cb && rid) MinigameVoiceReply(cb, rid, msg);
            MinigameVoiceEmitEvent(4, msg);
          });
        }
        if (typeof engine.onAudioVolumeIndication === 'function') {
          engine.onAudioVolumeIndication(function (res) {
            var speakers = (res && Array.isArray(res.speakers)) ? res.speakers : [];
            var active = [];
            for (var i = 0; i < speakers.length; i++) {
              if (speakers[i] && speakers[i].uid && speakers[i].volume > 5) {
                active.push(String(speakers[i].uid));
              }
            }
            MinigameVoiceEmitSpeakers(active.join(','));
          });
        }
      }

      var joinFn = typeof engine.joinChannel === 'function' ? engine.joinChannel : engine.joinRoom;
      if (typeof joinFn !== 'function') {
        MinigameVoiceState.activeCallback = 0;
        MinigameVoiceState.activeReqId = 0;
        finish('douyin_rtc_join_missing');
        return;
      }
      joinFn.call(engine, {
        channelId: channelId,
        roomId: channelId,
        uid: uid,
        userId: uid,
        token: token
      });
      if (typeof engine.enableLocalAudio === 'function') {
        engine.enableLocalAudio(!muteMic);
      }
      if (typeof engine.muteLocalAudioStream === 'function') {
        engine.muteLocalAudioStream(!!muteMic);
      }
      if (typeof engine.muteAllRemoteAudioStreams === 'function') {
        engine.muteAllRemoteAudioStreams(!!muteEar);
      }
    } catch (e) {
      MinigameVoiceState.activeCallback = 0;
      MinigameVoiceState.activeReqId = 0;
      finish(String((e && e.message) || e || 'exception'));
    }
  },

  MinigameVoiceDouyinSetMute__deps: ['$MinigameVoiceState'],
  MinigameVoiceDouyinSetMute: function (muteMic, muteEar) {
    try {
      var engine = MinigameVoiceState.dyEngine;
      if (!engine) return;
      if (typeof engine.muteLocalAudioStream === 'function') {
        engine.muteLocalAudioStream(!!muteMic);
      } else if (typeof engine.enableLocalAudio === 'function') {
        engine.enableLocalAudio(!muteMic);
      }
      if (typeof engine.muteAllRemoteAudioStreams === 'function') {
        engine.muteAllRemoteAudioStreams(!!muteEar);
      }
    } catch (e) {
      // ignore
    }
  },

  MinigameVoiceDouyinLeave__deps: ['$MinigameVoiceState', '$MinigameVoiceEmitEvent'],
  MinigameVoiceDouyinLeave: function () {
    MinigameVoiceState.inRoom = false;
    MinigameVoiceState.activeCallback = 0;
    MinigameVoiceState.activeReqId = 0;
    try {
      var engine = MinigameVoiceState.dyEngine;
      if (engine) {
        if (typeof engine.leaveChannel === 'function') engine.leaveChannel();
        else if (typeof engine.leaveRoom === 'function') engine.leaveRoom();
      }
    } catch (e) {
      // ignore
    }
    MinigameVoiceEmitEvent(2, '');
  }
});
