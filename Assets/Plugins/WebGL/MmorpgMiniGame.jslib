// 微信 / 抖音小游戏的长连接与登录,给 WebSocketDrivers.cs(JsWebSocketDriver)与 MiniGameLogin.cs 用。
// 直接调宿主的全局对象 wx / tt,不依赖两家的 Unity SDK(同 MinigamePay.jslib)。抖音宿主也可能带 wx 兼容对象,所以先判 tt。
// 服务端设计见 docs/design/minigame-websocket-gate.md W10。
mergeInto(LibraryManager.library, {
  // 连接号 → { closed, send(ArrayBuffer), close() }。C# 侧按连接号找回对象。
  $MmorpgWebSockets: { next: 1, live: {} },

  // 开一条 WebSocket,返回连接号。事件一律在本函数返回之后才回调 C#(C# 侧拿到连接号才登记)。
  //   onOpen(id);onBinary(id, ptr, len):一条二进制消息,指针只在回调期间有效;onClosed(id, reason):连不上、对端关闭、出错,至多一次。
  MmorpgWebSocketOpen__deps: ['$MmorpgWebSockets', '$UTF8ToString', '$lengthBytesUTF8', '$stringToUTF8', 'malloc', 'free'],
  MmorpgWebSocketOpen: function (urlPtr, onOpen, onBinary, onClosed) {
    var url = UTF8ToString(urlPtr);
    var id = MmorpgWebSockets.next++;
    var entry = { closed: false, send: null, close: null };
    MmorpgWebSockets.live[id] = entry;

    function opened() {
      if (entry.closed) return;
      {{{ makeDynCall('vi', 'onOpen') }}}(id);
    }
    function binary(data) {
      // 文本消息不是本协议的内容,丢弃。按「不是字符串」认二进制,不用 instanceof ArrayBuffer:
      // 宿主从原生层交上来的 ArrayBuffer 不保证和这里的 ArrayBuffer 是同一个构造函数。
      if (entry.closed || !data || typeof data === 'string') return;
      var bytes = new Uint8Array(data);
      var ptr = _malloc(bytes.length || 1);
      HEAPU8.set(bytes, ptr);
      {{{ makeDynCall('viii', 'onBinary') }}}(id, ptr, bytes.length);
      _free(ptr);
    }
    function closed(reason) {
      if (entry.closed) return;
      entry.closed = true;
      delete MmorpgWebSockets.live[id];
      var text = reason || '';
      var size = lengthBytesUTF8(text) + 1;
      var buffer = _malloc(size);
      stringToUTF8(text, buffer, size);
      {{{ makeDynCall('vii', 'onClosed') }}}(id, buffer);
      _free(buffer);
    }
    // 宿主若同步报失败(地址不在合法域名里等),也推迟到本函数返回之后再回调。
    function closedLater(reason) {
      setTimeout(function () { closed(reason); }, 0);
    }

    var host = (typeof tt !== 'undefined' && typeof tt.connectSocket === 'function') ? tt
      : ((typeof wx !== 'undefined' && typeof wx.connectSocket === 'function') ? wx : null);
    try {
      if (host) {
        var task = host.connectSocket({
          url: url,
          fail: function (res) { closedLater((res && res.errMsg) || 'connect failed'); }
        });
        task.onOpen(opened);
        task.onMessage(function (res) { binary(res && res.data); });
        task.onClose(function () { closed(''); });
        task.onError(function (res) { closed((res && res.errMsg) || 'socket error'); });
        entry.send = function (buffer) { task.send({ data: buffer }); };
        entry.close = function () { task.close({}); };
      } else {
        var socket = new WebSocket(url);
        socket.binaryType = 'arraybuffer';
        socket.onopen = opened;
        socket.onmessage = function (event) { binary(event.data); };
        socket.onclose = function () { closed(''); };
        socket.onerror = function () { closed('socket error'); };
        entry.send = function (buffer) { socket.send(buffer); };
        entry.close = function () { socket.close(); };
      }
    } catch (e) {
      closedLater(String((e && e.message) || e));
    }
    return id;
  },

  MmorpgWebSocketSend__deps: ['$MmorpgWebSockets'],
  MmorpgWebSocketSend: function (id, dataPtr, length) {
    var entry = MmorpgWebSockets.live[id];
    if (!entry || entry.closed || !entry.send) return;
    // 拷一份再交给宿主:发送是异步的,WASM 堆上的这段内存在本函数返回后就会被复用。
    entry.send(HEAPU8.slice(dataPtr, dataPtr + length).buffer);
  },

  // 本端主动关:之后的事件不再回调 C#。
  MmorpgWebSocketClose__deps: ['$MmorpgWebSockets'],
  MmorpgWebSocketClose: function (id) {
    var entry = MmorpgWebSockets.live[id];
    if (!entry) return;
    entry.closed = true;
    delete MmorpgWebSockets.live[id];
    try { if (entry.close) entry.close(); } catch (e) { }
  },

  // 0 = 不在小游戏宿主里(普通浏览器),1 = 微信小游戏,2 = 抖音小游戏。
  MmorpgMiniGameHost: function () {
    if (typeof tt !== 'undefined' && typeof tt.login === 'function') return 2;
    if (typeof wx !== 'undefined' && typeof wx.login === 'function') return 1;
    return 0;
  },

  // 向宿主要一次性的登录 code(wx.login / tt.login),回调带 code;失败回空串。只在 MmorpgMiniGameHost() 非 0 时调用。
  MmorpgMiniGameLogin__deps: ['$lengthBytesUTF8', '$stringToUTF8', 'malloc', 'free'],
  MmorpgMiniGameLogin: function (callback) {
    function reply(text) {
      var size = lengthBytesUTF8(text) + 1;
      var buffer = _malloc(size);
      stringToUTF8(text, buffer, size);
      {{{ makeDynCall('vi', 'callback') }}}(buffer);
      _free(buffer);
    }
    var host = (typeof tt !== 'undefined' && typeof tt.login === 'function') ? tt : wx;
    host.login({
      success: function (res) { reply((res && res.code) || ''); },
      fail: function () { reply(''); }
    });
  },

  // 读取微信/抖音小游戏真实窗口像素、安全区与右上角原生胶囊矩形（先判 tt 再判 wx）。
  // 写入 outPtr（11 个 float32）：
  // [0]=valid(1/0), [1]=screenW, [2]=screenH,
  // [3]=safeX, [4]=safeY, [5]=safeW, [6]=safeH,
  // [7]=capX, [8]=capY, [9]=capW, [10]=capH（均已按 pixelRatio 换算为 Unity 左下原点像素）。
  MmorpgMiniGameGetViewportInsets: function (outPtr) {
    var base = outPtr >> 2;
    for (var i = 0; i < 11; i++) HEAPF32[base + i] = 0;
    var host = (typeof tt !== 'undefined' && (typeof tt.getMenuButtonBoundingClientRect === 'function' || typeof tt.getWindowInfo === 'function' || typeof tt.getSystemInfoSync === 'function')) ? tt
      : ((typeof wx !== 'undefined' && (typeof wx.getMenuButtonBoundingClientRect === 'function' || typeof wx.getWindowInfo === 'function' || typeof wx.getSystemInfoSync === 'function')) ? wx : null);
    if (!host) return 0;
    try {
      var info = (typeof host.getWindowInfo === 'function') ? host.getWindowInfo()
        : (typeof host.getSystemInfoSync === 'function' ? host.getSystemInfoSync() : null);
      if (!info) return 0;
      var dpr = Number(info.pixelRatio) || 1;
      var winW = (Number(info.windowWidth) || Number(info.screenWidth) || 0) * dpr;
      var winH = (Number(info.windowHeight) || Number(info.screenHeight) || 0) * dpr;
      if (winW <= 0 || winH <= 0) return 0;

      var sx = 0, sy = 0, sw = winW, sh = winH;
      if (info.safeArea) {
        var sa = info.safeArea;
        var saLeft = (Number(sa.left) || 0) * dpr;
        var saRight = (Number(sa.right) || (winW / dpr)) * dpr;
        var saTop = (Number(sa.top) || 0) * dpr;
        var saBottom = (Number(sa.bottom) || (winH / dpr)) * dpr;
        sx = Math.max(0, saLeft);
        sw = Math.max(1, Math.min(winW, saRight) - sx);
        // 宿主坐标原点在左上，Unity Screen.safeArea 原点在左下
        sy = Math.max(0, winH - Math.min(winH, saBottom));
        sh = Math.max(1, Math.min(winH, saBottom) - Math.max(0, saTop));
      }

      var cx = 0, cy = 0, cw = 0, ch = 0;
      if (typeof host.getMenuButtonBoundingClientRect === 'function') {
        var cap = host.getMenuButtonBoundingClientRect();
        if (cap && Number(cap.width) > 0 && Number(cap.height) > 0) {
          var capLeft = (Number(cap.left) || 0) * dpr;
          var capTop = (Number(cap.top) || 0) * dpr;
          cw = Number(cap.width) * dpr;
          ch = Number(cap.height) * dpr;
          cx = Math.max(0, capLeft);
          cy = Math.max(0, winH - (capTop + ch));
        }
      }

      HEAPF32[base + 0] = 1;
      HEAPF32[base + 1] = winW;
      HEAPF32[base + 2] = winH;
      HEAPF32[base + 3] = sx;
      HEAPF32[base + 4] = sy;
      HEAPF32[base + 5] = sw;
      HEAPF32[base + 6] = sh;
      HEAPF32[base + 7] = cx;
      HEAPF32[base + 8] = cy;
      HEAPF32[base + 9] = cw;
      HEAPF32[base + 10] = ch;
      return 1;
    } catch (e) {
      return 0;
    }
  },

  $MmorpgMiniGameShareState: {
    onShowRegistered: false,
    onShowCallback: 0,
    resolveHost: function () {
      if (typeof tt !== 'undefined' && (typeof tt.getLaunchOptionsSync === 'function' || typeof tt.shareAppMessage === 'function' || typeof tt.login === 'function')) return tt;
      if (typeof wx !== 'undefined' && (typeof wx.getLaunchOptionsSync === 'function' || typeof wx.shareAppMessage === 'function' || typeof wx.login === 'function')) return wx;
      return null;
    },
    serializeQueryObject: function (q) {
      if (!q) return '';
      if (typeof q === 'string') return q.replace(/^\?/, '');
      if (typeof q !== 'object') return '';
      var parts = [];
      for (var k in q) {
        if (!Object.prototype.hasOwnProperty.call(q, k)) continue;
        var v = q[k];
        if (v === undefined || v === null) continue;
        parts.push(encodeURIComponent(String(k)) + '=' + encodeURIComponent(String(v)));
      }
      return parts.join('&');
    }
  },

  // 读取小游戏冷启动 query（tt/wx.getLaunchOptionsSync().query，普通 H5 浏览器回落至 window.location.search）。
  MmorpgMiniGameGetLaunchQuery__deps: ['$MmorpgMiniGameShareState', '$lengthBytesUTF8', '$stringToUTF8', 'malloc', 'free'],
  MmorpgMiniGameGetLaunchQuery: function (callback) {
    var queryStr = '';
    try {
      var host = MmorpgMiniGameShareState.resolveHost();
      if (host && typeof host.getLaunchOptionsSync === 'function') {
        var opts = host.getLaunchOptionsSync();
        queryStr = MmorpgMiniGameShareState.serializeQueryObject(opts && opts.query);
      } else if (typeof window !== 'undefined' && window.location && window.location.search) {
        queryStr = String(window.location.search).replace(/^\?/, '');
      }
    } catch (e) {
      queryStr = '';
    }
    var size = lengthBytesUTF8(queryStr) + 1;
    var buffer = _malloc(size);
    stringToUTF8(queryStr, buffer, size);
    {{{ makeDynCall('vi', 'callback') }}}(buffer);
    _free(buffer);
  },

  // 订阅小游戏热启动切前台 onShow(res.query) 参数直达（先判 tt 再判 wx，整个进程只向宿主挂一次监听）。
  MmorpgMiniGameRegisterOnShowQuery__deps: ['$MmorpgMiniGameShareState', '$lengthBytesUTF8', '$stringToUTF8', 'malloc', 'free'],
  MmorpgMiniGameRegisterOnShowQuery: function (callback) {
    MmorpgMiniGameShareState.onShowCallback = callback;
    if (MmorpgMiniGameShareState.onShowRegistered) return;
    var host = MmorpgMiniGameShareState.resolveHost();
    if (!host || typeof host.onShow !== 'function') return;
    MmorpgMiniGameShareState.onShowRegistered = true;
    try {
      host.onShow(function (res) {
        var cb = MmorpgMiniGameShareState.onShowCallback;
        if (!cb) return;
        var q = MmorpgMiniGameShareState.serializeQueryObject(res && res.query);
        if (!q) return;
        var size = lengthBytesUTF8(q) + 1;
        var buffer = _malloc(size);
        stringToUTF8(q, buffer, size);
        {{{ makeDynCall('vi', 'cb') }}}(buffer);
        _free(buffer);
      });
    } catch (e) { }
  },

  // 拉起微信/抖音原生好友转发卡片（带 query 参数直达对局/回放）；成功拉起返回 1，非小游戏或不支持返回 0。
  MmorpgMiniGameShareAppMessage__deps: ['$MmorpgMiniGameShareState', '$UTF8ToString'],
  MmorpgMiniGameShareAppMessage: function (titlePtr, queryPtr) {
    var host = MmorpgMiniGameShareState.resolveHost();
    if (!host || typeof host.shareAppMessage !== 'function') return 0;
    try {
      var title = UTF8ToString(titlePtr) || '';
      var query = UTF8ToString(queryPtr) || '';
      host.shareAppMessage({
        title: title,
        query: query
      });
      return 1;
    } catch (e) {
      return 0;
    }
  },

  // 写入微信/抖音宿主剪贴板或浏览器剪贴板；成功发起返回 1，否则返回 0 交 C# GUIUtility 兜底。
  MmorpgMiniGameSetClipboardData__deps: ['$MmorpgMiniGameShareState', '$UTF8ToString'],
  MmorpgMiniGameSetClipboardData: function (textPtr) {
    var text = UTF8ToString(textPtr) || '';
    if (!text) return 0;
    var host = MmorpgMiniGameShareState.resolveHost();
    try {
      if (host && typeof host.setClipboardData === 'function') {
        host.setClipboardData({ data: text });
        return 1;
      }
      if (typeof navigator !== 'undefined' && navigator.clipboard && typeof navigator.clipboard.writeText === 'function') {
        navigator.clipboard.writeText(text);
        return 1;
      }
    } catch (e) { }
    return 0;
  }
});
