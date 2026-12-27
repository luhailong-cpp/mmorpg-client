#!/usr/bin/env python3
"""
MMORPG 10 开 5v5 WebGL 本地托管服务与总控台：
- 端口 base_port (默认 18100)：10 开 5v5 联机控制台 + /healthz
- 端口 base_port+1 .. base_port+10 (默认 18101..18110)：
  10 个独立 Origin 分别托管 WebGL 构建产物（每个号独立 IndexedDB / PlayerPrefs / InstallId），
  并把同源 /api/* 请求透明反向代理至本机 Java gateway_node (默认 http://127.0.0.1:8081)，彻底消除浏览器 CORS 拦截。
仅使用 Python 标准库与仓库相对路径。
"""
import argparse
import datetime
import functools
import http.server
import json
import mimetypes
import signal
import socketserver
import sys
import threading
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

CLIENT_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_BUILD_DIR = CLIENT_ROOT / "Builds" / "WebGL"
CONSOLE_LOG_PATH = CLIENT_ROOT / "Logs" / "webgl-browser-console.log"
_CONSOLE_LOG_LOCK = threading.Lock()

# 本地开发诊断：把浏览器 console / 未捕获异常回传到本地 /__dev_log，便于直接定位 WebGL 运行期报错。
DEV_CONSOLE_HOOK_SCRIPT = b"""<script>
(function () {
  var send = function (level, args) {
    try {
      var parts = [];
      for (var i = 0; i < args.length; i++) {
        var a = args[i];
        if (a instanceof Error) parts.push(a.stack || a.message || String(a));
        else if (typeof a === "object" && a !== null) { try { parts.push(JSON.stringify(a)); } catch (e) { parts.push(String(a)); } }
        else parts.push(String(a));
      }
      var msg = parts.join(" ").slice(0, 2000);
      fetch("/__dev_log", { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ level: level, msg: msg, url: location.href }), keepalive: true }).catch(function () {});
    } catch (e) {}
  };
  ["log", "warn", "error"].forEach(function (lv) {
    var orig = console[lv];
    console[lv] = function () { send(lv, arguments); return orig.apply(console, arguments); };
  });
  window.addEventListener("error", function (ev) { send("onerror", [ev.message, ev.filename + ":" + ev.lineno, ev.error]); });
  window.addEventListener("unhandledrejection", function (ev) { send("rejection", [ev.reason]); });
})();
</script>
"""


def append_dev_log(port: int, level: str, msg: str):
    ts = datetime.datetime.now().strftime("%Y-%m-%d %H:%M:%S.%f")[:-3]
    line = f"[{ts}] [:{port}] [{level}] {msg}\n"
    with _CONSOLE_LOG_LOCK:
        CONSOLE_LOG_PATH.parent.mkdir(parents=True, exist_ok=True)
        with CONSOLE_LOG_PATH.open("a", encoding="utf-8") as fh:
            fh.write(line)


def build_legal_html(title: str, body_html: str) -> bytes:
    html = f"""<!DOCTYPE html>
<html lang="zh-CN">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>{title} · 问道 MMORPG</title>
  <style>
    body {{ margin: 0; padding: 32px 20px; background: #131c1a; color: #f3e8ce; font-family: "Microsoft YaHei", "PingFang SC", sans-serif; line-height: 1.8; }}
    main {{ max-width: 760px; margin: 0 auto; padding: 24px 28px; border-radius: 12px; background: #192622; border: 1px solid #b88d44; }}
    h1 {{ margin: 0 0 12px; color: #ffe4a0; font-size: 22px; }}
    p {{ margin: 10px 0; color: #dce6e0; font-size: 14px; }}
  </style>
</head>
<body>
  <main>
    <h1>{title}（本地开发联调版）</h1>
    {body_html}
  </main>
</body>
</html>"""
    return html.encode("utf-8")


LEGAL_PAGES = {
    "/legal/terms": build_legal_html(
        "用户协议",
        "<p>本页面为本地 10 开 5v5 WebGL 联调环境内置的《用户协议》占位页。</p>"
        "<p>测试账号（如 dev_pvp01 ~ dev_pvp10）仅用于本机联调与功能验证，所有数据保存在本机测试库中。</p>"
        "<p>返回游戏标签页点击「同意并进入」即可继续体验。</p>",
    ),
    "/legal/privacy": build_legal_html(
        "隐私政策",
        "<p>本页面为本地 10 开 5v5 WebGL 联调环境内置的《隐私政策》占位页。</p>"
        "<p>本地联调包不向任何外部第三方上报个人信息，仅在当前浏览器端口的本地存储中保存同意版本与调试会话配置。</p>"
        "<p>返回游戏标签页点击「同意并进入」即可继续体验。</p>",
    ),
}


def build_slots(prefix: str, count: int = 10):
    slots = []
    for i in range(1, count + 1):
        team = "蓝方 · 队伍 A" if i <= 5 else "红方 · 队伍 B"
        team_code = "A" if i <= 5 else "B"
        role = "队长" if i in (1, 6) else f"队员 {((i - 1) % 5) + 1}"
        slots.append(
            {
                "slot": i,
                "port_offset": i,
                "account": f"{prefix}{i:02d}",
                "team": team,
                "team_code": team_code,
                "role": role,
            }
        )
    return slots


class ThreadingHTTPServer(socketserver.ThreadingMixIn, http.server.HTTPServer):
    daemon_threads = True
    allow_reuse_address = True


class WebGLProxyHandler(http.server.SimpleHTTPRequestHandler):
    gateway_url = "http://127.0.0.1:8081"
    extensions_map = {
        **http.server.SimpleHTTPRequestHandler.extensions_map,
        ".wasm": "application/wasm",
        ".js": "application/javascript; charset=utf-8",
        ".mjs": "application/javascript; charset=utf-8",
        ".data": "application/octet-stream",
        ".pb": "application/octet-stream",
        ".symbols.json": "application/json; charset=utf-8",
        ".json": "application/json; charset=utf-8",
        ".png": "image/png",
        ".svg": "image/svg+xml",
    }

    def _is_api_path(self) -> bool:
        path = self.path.split("?", 1)[0]
        return path.startswith("/api/") or path == "/api" or path.startswith("/passport/")

    def _proxy_request(self, method: str):
        target = self.gateway_url.rstrip("/") + self.path
        length = int(self.headers.get("Content-Length", "0") or "0")
        body = self.rfile.read(length) if length > 0 else None

        headers = {}
        for key in ("Content-Type", "Accept", "Authorization", "X-Request-Id", "X-Device-Id"):
            val = self.headers.get(key)
            if val:
                headers[key] = val

        req = urllib.request.Request(target, data=body, headers=headers, method=method)
        try:
            with urllib.request.urlopen(req, timeout=15) as resp:
                resp_body = resp.read()
                self.send_response(resp.status)
                for k, v in resp.headers.items():
                    kl = k.lower()
                    if kl in ("transfer-encoding", "connection", "content-length", "keep-alive"):
                        continue
                    self.send_header(k, v)
                self.send_header("Content-Length", str(len(resp_body)))
                self.send_header("Access-Control-Allow-Origin", "*")
                self.send_header("Cache-Control", "no-store")
                self.end_headers()
                if method != "HEAD":
                    self.wfile.write(resp_body)
        except urllib.error.HTTPError as err:
            err_body = err.read() if err.fp else b""
            self.send_response(err.code)
            ct = err.headers.get("Content-Type", "application/json; charset=utf-8") if err.headers else "application/json; charset=utf-8"
            self.send_header("Content-Type", ct)
            self.send_header("Content-Length", str(len(err_body)))
            self.send_header("Access-Control-Allow-Origin", "*")
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            if method != "HEAD":
                self.wfile.write(err_body)
        except Exception as exc:
            payload = json.dumps({"error": f"gateway proxy failed: {exc}", "target": target}).encode("utf-8")
            self.send_response(502)
            self.send_header("Content-Type", "application/json; charset=utf-8")
            self.send_header("Content-Length", str(len(payload)))
            self.send_header("Access-Control-Allow-Origin", "*")
            self.end_headers()
            if method != "HEAD":
                self.wfile.write(payload)

    def do_OPTIONS(self):
        self.send_response(204)
        self.send_header("Access-Control-Allow-Origin", "*")
        self.send_header("Access-Control-Allow-Methods", "GET, POST, PUT, DELETE, OPTIONS")
        self.send_header("Access-Control-Allow-Headers", "Content-Type, Authorization, X-Request-Id, X-Device-Id")
        self.send_header("Content-Length", "0")
        self.end_headers()

    def do_GET(self):
        path = self.path.split("?", 1)[0]
        if path == "/favicon.ico":
            self.send_response(204)
            self.send_header("Content-Length", "0")
            self.end_headers()
            return
        legal_body = LEGAL_PAGES.get(path)
        if legal_body is not None:
            self.send_response(200)
            self.send_header("Content-Type", "text/html; charset=utf-8")
            self.send_header("Content-Length", str(len(legal_body)))
            self.end_headers()
            self.wfile.write(legal_body)
            return
        if self._is_api_path():
            self._proxy_request("GET")
            return
        if path in ("/", "/index.html"):
            index_file = Path(self.directory) / "index.html"
            if index_file.is_file():
                raw = index_file.read_bytes()
                marker = b"<head>"
                idx = raw.lower().find(marker)
                if idx >= 0:
                    pos = idx + len(marker)
                    body = raw[:pos] + b"\n" + DEV_CONSOLE_HOOK_SCRIPT + raw[pos:]
                else:
                    body = DEV_CONSOLE_HOOK_SCRIPT + raw
                self.send_response(200)
                self.send_header("Content-Type", "text/html; charset=utf-8")
                self.send_header("Content-Length", str(len(body)))
                self.end_headers()
                self.wfile.write(body)
                return
        super().do_GET()

    def do_HEAD(self):
        if self._is_api_path():
            self._proxy_request("HEAD")
            return
        super().do_HEAD()

    def do_POST(self):
        path = self.path.split("?", 1)[0]
        if path == "/__dev_log":
            length = min(int(self.headers.get("Content-Length", "0") or "0"), 16384)
            raw = self.rfile.read(length) if length > 0 else b""
            try:
                data = json.loads(raw.decode("utf-8", errors="replace")) if raw else {}
                level = str(data.get("level", "log"))[:16]
                msg = str(data.get("msg", ""))[:2000]
            except Exception:
                level, msg = "raw", raw.decode("utf-8", errors="replace")[:2000]
            append_dev_log(self.server.server_port, level, msg)
            self.send_response(204)
            self.send_header("Content-Length", "0")
            self.end_headers()
            return
        if self._is_api_path():
            self._proxy_request("POST")
            return
        self.send_error(405, "Method Not Allowed")

    def do_PUT(self):
        if self._is_api_path():
            self._proxy_request("PUT")
            return
        self.send_error(405, "Method Not Allowed")

    def do_DELETE(self):
        if self._is_api_path():
            self._proxy_request("DELETE")
            return
        self.send_error(405, "Method Not Allowed")

    def end_headers(self):
        path = self.path.split("?", 1)[0]
        if not self._is_api_path():
            self.send_header("Cache-Control", "no-store, no-cache, must-revalidate")
            self.send_header("Access-Control-Allow-Origin", "*")
            if path.endswith(".gz"):
                self.send_header("Content-Encoding", "gzip")
            elif path.endswith(".br"):
                self.send_header("Content-Encoding", "br")
        super().end_headers()

    def guess_type(self, path):
        clean = path
        if clean.endswith(".gz"):
            clean = clean[:-3]
        elif clean.endswith(".br"):
            clean = clean[:-3]
        if clean.endswith(".wasm"):
            return "application/wasm"
        if clean.endswith(".js") or clean.endswith(".mjs"):
            return "application/javascript; charset=utf-8"
        if clean.endswith(".data") or clean.endswith(".pb"):
            return "application/octet-stream"
        guessed, _ = mimetypes.guess_type(clean)
        return guessed or super().guess_type(clean)

    def log_message(self, fmt, *args):
        if args and len(args) >= 2 and str(args[1]).startswith(("4", "5")):
            super().log_message(fmt, *args)


def client_url(host: str, port: int, slot: dict, password: str) -> str:
    qs = urllib.parse.urlencode(
        {
            "slot": slot["slot"],
            "gateway": "origin",
            "account": slot["account"],
            "password": password,
        }
    )
    return f"http://{host}:{port}/?{qs}"


def build_portal_html(host: str, base_port: int, slots: list, password: str, gateway_url: str) -> str:
    team_a_cards = []
    team_b_cards = []
    team_a_urls = []
    team_b_urls = []
    for item in slots:
        port = item.get("port", base_port + item["port_offset"])
        url = client_url(host, port, item, password)
        card = f"""
        <div class="card">
          <div class="card-head">
            <span class="slot">P{item['slot']:02d}</span>
            <span class="acct">{item['account']}</span>
            <span class="role">{item['role']}</span>
            <span class="port">:{port}</span>
          </div>
          <div class="card-actions">
            <a class="btn primary" href="{url}" target="_blank" rel="noopener">独立标签页打开 ↗</a>
          </div>
        </div>
        """
        if item["team_code"] == "A":
            team_a_cards.append(card)
            team_a_urls.append(url)
        else:
            team_b_cards.append(card)
            team_b_urls.append(url)

    return f"""<!DOCTYPE html>
<html lang="zh-CN">
<head>
  <meta charset="utf-8">
  <title>问道 MMORPG · 10 开 5v5 WebGL 控制台</title>
  <style>
    * {{ box-sizing: border-box; }}
    html, body {{
      margin: 0; padding: 0; min-height: 100%;
      background: #131c1a; color: #f3e8ce;
      font-family: "Microsoft YaHei", "PingFang SC", sans-serif;
    }}
    .wrap {{ max-width: 1180px; margin: 0 auto; padding: 24px 20px 40px; }}
    .hero {{
      padding: 18px 20px; border-radius: 12px;
      background: linear-gradient(120deg, #1b312a, #243e35);
      border: 1px solid #b88d44; margin-bottom: 18px;
    }}
    .hero h1 {{ margin: 0 0 8px; font-size: 22px; color: #ffe4a0; }}
    .meta {{ font-size: 13px; color: #d6e3dc; line-height: 1.7; }}
    .toolbar {{ display: flex; flex-wrap: wrap; gap: 10px; margin-top: 14px; }}
    .btn {{
      display: inline-block; padding: 8px 14px; border-radius: 7px;
      border: 1px solid #d4a652; background: #2d4d42; color: #fff6df;
      font-size: 13px; font-weight: 600; cursor: pointer; text-decoration: none;
    }}
    .btn:hover {{ background: #396154; }}
    .btn.primary {{ background: #b43d2c; border-color: #e6b760; }}
    .btn.primary:hover {{ background: #cc4734; }}
    .btn.blue {{ background: #26517a; border-color: #7eb5e8; }}
    .btn.blue:hover {{ background: #2f6496; }}
    .btn.red {{ background: #7d2c28; border-color: #e68c82; }}
    .btn.red:hover {{ background: #963631; }}
    .teams {{ display: grid; grid-template-columns: repeat(auto-fit, minmax(360px, 1fr)); gap: 16px; }}
    .team-box {{
      border-radius: 10px; padding: 14px; background: #192622;
      border: 1px solid #485d53;
    }}
    .team-box.blue {{ border-color: #4678a8; }}
    .team-box.red {{ border-color: #a84e46; }}
    .team-title {{ font-size: 16px; font-weight: 700; margin: 0 0 12px; }}
    .team-box.blue .team-title {{ color: #8cc5ff; }}
    .team-box.red .team-title {{ color: #ff9c94; }}
    .card {{
      display: flex; align-items: center; justify-content: space-between; gap: 10px;
      padding: 10px 12px; margin-bottom: 8px; border-radius: 8px;
      background: #20312c; border: 1px solid #384e46;
    }}
    .card:last-child {{ margin-bottom: 0; }}
    .card-head {{ display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }}
    .slot {{ font-weight: 700; color: #ffd982; }}
    .acct {{ font-family: Consolas, monospace; font-size: 14px; color: #fff; }}
    .role {{ font-size: 12px; color: #b7cfc3; }}
    .port {{ font-family: Consolas, monospace; font-size: 12px; color: #90aba0; }}
    .tips {{
      margin-top: 18px; padding: 14px 16px; border-radius: 10px;
      background: #1a2420; border: 1px dashed #6a5a3a; font-size: 13px; line-height: 1.8; color: #dfd4bb;
    }}
    code {{ background: rgba(255,255,255,0.08); padding: 1px 6px; border-radius: 4px; }}
  </style>
</head>
<body>
  <div class="wrap">
    <section class="hero">
      <h1>问道 MMORPG · 10 开 5v5 WebGL 联机控制台</h1>
      <div class="meta">
        10 个独立 Origin 端口（<code>:{base_port + 1}</code> ~ <code>:{base_port + 10}</code>），账号、<code>PlayerPrefs</code> 与 <code>DeviceId</code> 完全隔离；
        每个端口已内置同源 <code>/api/*</code> 反向代理 → <code>{gateway_url}</code>（免 CORS），长连接直连本机 <code>gate</code> / <code>battle</code> WebSocket。<br>
        默认开发账号已预填（密码 <code>{password}</code>），打开标签页后点「同意」→「进入」即可直接登录。
      </div>
      <div class="toolbar">
        <button class="btn blue" onclick="openList(TEAM_A)">一键打开蓝方 5 个号</button>
        <button class="btn red" onclick="openList(TEAM_B)">一键打开红方 5 个号</button>
        <button class="btn primary" onclick="openList(TEAM_A.concat(TEAM_B))">一键打开全部 10 个号</button>
      </div>
    </section>

    <div class="teams">
      <section class="team-box blue">
        <h2 class="team-title">蓝方 · 队伍 A（5 人）</h2>
        {''.join(team_a_cards)}
      </section>
      <section class="team-box red">
        <h2 class="team-title">红方 · 队伍 B（5 人）</h2>
        {''.join(team_b_cards)}
      </section>
    </div>

    <section class="tips">
      <strong>5v5 联机操作提示：</strong><br>
      1. 若浏览器拦截批量弹窗，请在地址栏右侧点击「始终允许弹出式窗口」，或直接用命令行 <code>pwsh -File tools/start_10_webgl_5v5.ps1 -OpenTenTabs</code> 由系统直接打开全部 10 个标签页。<br>
      2. 每个号已自动填入 <code>dev_pvp01..dev_pvp10</code> 与密码，首次打开勾选同意协议 → 选 <code>zone-1</code> 点进入 → 新号创建角色进入归元城。<br>
      3. 10 个号全部进城后，可直接在玩法入口报 <strong>物法易势 5v5（单排 10 人秒凑局）</strong>，或蓝方 5 人、红方 5 人各自组满 5 人队报 <strong>PVP 5v5</strong>。<br>
      4. 浏览器后台标签页若长时间被 Chrome 休眠可能触发 30 秒心跳空闲断连，建议将两队窗口平铺显示或在 Chrome 快捷方式加 <code>--disable-background-timer-throttling</code>。
    </section>
  </div>
  <script>
    const TEAM_A = {json.dumps(team_a_urls, ensure_ascii=False)};
    const TEAM_B = {json.dumps(team_b_urls, ensure_ascii=False)};
    function openList(urls) {{
      urls.forEach(u => window.open(u, '_blank', 'noopener'));
    }}
  </script>
</body>
</html>
"""


def make_portal_handler(host: str, base_port: int, build_dir: Path, slots: list, password: str, gateway_url: str):
    portal_bytes = build_portal_html(host, base_port, slots, password, gateway_url).encode("utf-8")

    class PortalHandler(http.server.BaseHTTPRequestHandler):
        def do_GET(self):
            path = self.path.split("?", 1)[0]
            if path == "/favicon.ico":
                self.send_response(204)
                self.send_header("Content-Length", "0")
                self.end_headers()
                return
            legal_body = LEGAL_PAGES.get(path)
            if legal_body is not None:
                self.send_response(200)
                self.send_header("Content-Type", "text/html; charset=utf-8")
                self.send_header("Cache-Control", "no-store")
                self.send_header("Content-Length", str(len(legal_body)))
                self.end_headers()
                self.wfile.write(legal_body)
                return
            if path == "/healthz":
                clients = [
                    {
                        "slot": item["slot"],
                        "account": item["account"],
                        "team": item["team_code"],
                        "port": item.get("port", base_port + item["port_offset"]),
                        "url": client_url(host, item.get("port", base_port + item["port_offset"]), item, password),
                    }
                    for item in slots
                ]
                payload = json.dumps(
                    {
                        "ok": True,
                        "portalUrl": f"http://{host}:{base_port}/",
                        "gatewayUrl": gateway_url,
                        "buildReady": (build_dir / "index.html").is_file(),
                        "buildDir": str(build_dir),
                        "clients": clients,
                    },
                    ensure_ascii=False,
                ).encode("utf-8")
                self.send_response(200)
                self.send_header("Content-Type", "application/json; charset=utf-8")
                self.send_header("Cache-Control", "no-store")
                self.send_header("Access-Control-Allow-Origin", "*")
                self.send_header("Content-Length", str(len(payload)))
                self.end_headers()
                self.wfile.write(payload)
                return

            self.send_response(200)
            self.send_header("Content-Type", "text/html; charset=utf-8")
            self.send_header("Cache-Control", "no-store")
            self.send_header("Content-Length", str(len(portal_bytes)))
            self.end_headers()
            self.wfile.write(portal_bytes)

        def log_message(self, fmt, *args):
            if args and len(args) >= 2 and str(args[1]).startswith(("4", "5")):
                super().log_message(fmt, *args)

    return PortalHandler


def main():
    parser = argparse.ArgumentParser(description="Serve 10 isolated WebGL clients + 5v5 portal + /api reverse proxy.")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--base-port", type=int, default=18100, help="Portal port; 10 clients bind base+1..base+10")
    parser.add_argument("--build-dir", default=str(DEFAULT_BUILD_DIR))
    parser.add_argument("--gateway-url", default="http://127.0.0.1:8081")
    parser.add_argument("--account-prefix", default="dev_pvp")
    parser.add_argument("--password", default="123456")
    args = parser.parse_args()

    build_dir = Path(args.build_dir).resolve()
    if not (build_dir / "index.html").is_file():
        print(f"ERROR: WebGL build not found at {build_dir / 'index.html'}", file=sys.stderr)
        return 2

    slots = build_slots(args.account_prefix, count=10)
    servers = []

    class BoundClientHandler(WebGLProxyHandler):
        gateway_url = args.gateway_url

    client_handler = functools.partial(BoundClientHandler, directory=str(build_dir))
    next_fallback = args.base_port + len(slots) + 1
    for item in slots:
        preferred = args.base_port + item["port_offset"]
        bound_srv = None
        for candidate in [preferred] + list(range(next_fallback, next_fallback + 200)):
            try:
                bound_srv = ThreadingHTTPServer((args.host, candidate), client_handler)
                item["port"] = candidate
                if candidate >= next_fallback:
                    next_fallback = candidate + 1
                break
            except OSError:
                if candidate >= next_fallback:
                    next_fallback = candidate + 1
        if bound_srv is None:
            raise RuntimeError(f"Failed to bind client port for slot {item['slot']}")
        servers.append(bound_srv)

    portal_srv = ThreadingHTTPServer(
        (args.host, args.base_port),
        make_portal_handler(args.host, args.base_port, build_dir, slots, args.password, args.gateway_url),
    )
    servers.insert(0, portal_srv)

    stop_event = threading.Event()

    def handle_stop(signum, frame):
        stop_event.set()
        for s in servers:
            threading.Thread(target=s.shutdown, daemon=True).start()

    signal.signal(signal.SIGINT, handle_stop)
    signal.signal(signal.SIGTERM, handle_stop)

    for s in servers:
        t = threading.Thread(target=s.serve_forever, daemon=True)
        t.start()

    print(f"Portal (10-Account 5v5): http://{args.host}:{args.base_port}/", flush=True)
    for item in slots:
        port = item["port"]
        print(f"P{item['slot']:02d} ({item['account']}): {client_url(args.host, port, item, args.password)}", flush=True)

    try:
        while not stop_event.is_set():
            stop_event.wait(0.5)
    finally:
        for s in servers:
            s.server_close()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
