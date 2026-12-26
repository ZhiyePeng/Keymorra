using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Keymorra
{
    public sealed class QrShareInfo
    {
        public string Url;
        public string Host;
        public string ExpiresAtUtc;
        public int ExpiresInSeconds;
    }

    internal sealed class QrShareHub
    {
        private sealed class ShareSession
        {
            public string Secret;
            public string Name;
            public string Provider;
            public string Notes;
            public DateTime ExpiresUtc;
        }

        public const int Port = 47825;
        private readonly ConcurrentDictionary<string, ShareSession> _sessions =
            new ConcurrentDictionary<string, ShareSession>(StringComparer.Ordinal);
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private readonly object _listenerSync = new object();
        private TcpListener _listener;
        private bool _listenerStarted;

        public QrShareHub()
        {
            StartListener();
        }

        public QrShareInfo Create(string secret, string name, string provider, string notes)
        {
            if (!_listenerStarted) throw new InvalidOperationException("二维码分享端口未能启动。");
            string host = FindLanAddress();
            if (String.IsNullOrEmpty(host)) throw new InvalidOperationException("未找到可用的局域网地址。");
            string token = Security.NewToken(24);
            DateTime expires = DateTime.UtcNow.AddMinutes(5);
            _sessions[token] = new ShareSession
            {
                Secret = secret,
                Name = name ?? String.Empty,
                Provider = provider ?? String.Empty,
                Notes = notes ?? String.Empty,
                ExpiresUtc = expires
            };
            Cleanup();
            return new QrShareInfo
            {
                Url = "http://" + host + ":" + Port + "/?t=" + Uri.EscapeDataString(token),
                Host = host,
                ExpiresAtUtc = expires.ToString("o"),
                ExpiresInSeconds = 300
            };
        }

        private void StartListener()
        {
            lock (_listenerSync)
            {
                if (_listenerStarted) return;
                try
                {
                    _listener = new TcpListener(IPAddress.Any, Port);
                    _listener.Start();
                    _listenerStarted = true;
                    Task.Factory.StartNew(AcceptLoop, TaskCreationOptions.LongRunning);
                    Log.Info("二维码临时分享端口已启动：" + Port);
                }
                catch (Exception ex)
                {
                    Log.Error("二维码分享端口启动失败。", ex);
                }
            }
        }

        private void AcceptLoop()
        {
            while (_listenerStarted)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    Task.Factory.StartNew(delegate { HandleClient(client); }, TaskCreationOptions.DenyChildAttach);
                }
                catch (SocketException) { if (!_listenerStarted) break; }
                catch (ObjectDisposedException) { break; }
                catch (Exception ex) { Log.Error("二维码连接处理失败。", ex); }
            }
        }

        private void HandleClient(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 3000;
                    client.SendTimeout = 3000;
                    NetworkStream stream = client.GetStream();
                    StreamReader reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                    string requestLine = reader.ReadLine();
                    if (String.IsNullOrEmpty(requestLine)) return;
                    string line;
                    while (!String.IsNullOrEmpty(line = reader.ReadLine()) && line.Length < 8192) { }
                    string[] parts = requestLine.Split(' ');
                    if (parts.Length < 2) { Write(stream, 400, "text/plain; charset=utf-8", "Bad Request"); return; }
                    Uri target = new Uri("http://127.0.0.1" + parts[1]);
                    string path = target.AbsolutePath;
                    if (parts[0] != "GET") { Write(stream, 405, "text/plain; charset=utf-8", "Method Not Allowed"); return; }
                    if (path == "/" || path == "/index.html") { Write(stream, 200, "text/html; charset=utf-8", MobilePage); return; }
                    if (path == "/qr.js") { Write(stream, 200, "application/javascript; charset=utf-8", MobileScript); return; }
                    if (path == "/api/secret") { WriteSecret(stream, QueryValue(target.Query, "t")); return; }
                    Write(stream, 404, "text/plain; charset=utf-8", "Not Found");
                }
                catch (Exception ex) { Log.Error("二维码页面请求失败。", ex); }
            }
        }

        private void WriteSecret(NetworkStream stream, string token)
        {
            ShareSession session;
            if (String.IsNullOrEmpty(token) || !_sessions.TryGetValue(token, out session))
            {
                Write(stream, 404, "text/plain; charset=utf-8", "链接已失效");
                return;
            }
            if (session.ExpiresUtc <= DateTime.UtcNow)
            {
                ShareSession ignored;
                _sessions.TryRemove(token, out ignored);
                Write(stream, 410, "text/plain; charset=utf-8", "二维码已过期");
                return;
            }
            ShareSession removed;
            if (!_sessions.TryRemove(token, out removed))
            {
                Write(stream, 404, "text/plain; charset=utf-8", "链接已失效");
                return;
            }
            Write(stream, 200, "application/json; charset=utf-8", _json.Serialize(new
            {
                name = removed.Name,
                provider = removed.Provider,
                notes = removed.Notes,
                key = removed.Secret,
                expiresAtUtc = removed.ExpiresUtc.ToString("o")
            }));
        }

        private static void Write(NetworkStream stream, int status, string contentType, string body)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(body ?? String.Empty);
            string reason = status == 200 ? "OK" : status == 404 ? "Not Found" : status == 405 ? "Method Not Allowed" : status == 410 ? "Gone" : "Bad Request";
            string headers =
                "HTTP/1.1 " + status + " " + reason + "\r\n" +
                "Content-Type: " + contentType + "\r\n" +
                "Content-Length: " + bytes.Length + "\r\n" +
                "Cache-Control: no-store\r\n" +
                "X-Content-Type-Options: nosniff\r\n" +
                "Referrer-Policy: no-referrer\r\n" +
                "Content-Security-Policy: default-src 'self'; script-src 'self'; style-src 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; base-uri 'none'; frame-ancestors 'none'\r\n" +
                "Connection: close\r\n\r\n";
            byte[] header = Encoding.ASCII.GetBytes(headers);
            stream.Write(header, 0, header.Length);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }

        private void Cleanup()
        {
            DateTime now = DateTime.UtcNow;
            foreach (KeyValuePair<string, ShareSession> pair in _sessions)
            {
                if (pair.Value.ExpiresUtc <= now)
                {
                    ShareSession ignored;
                    _sessions.TryRemove(pair.Key, out ignored);
                }
            }
        }

        private static string QueryValue(string query, string key)
        {
            if (String.IsNullOrEmpty(query)) return null;
            foreach (string part in query.TrimStart('?').Split('&'))
            {
                int equals = part.IndexOf('=');
                if (equals <= 0) continue;
                if (Uri.UnescapeDataString(part.Substring(0, equals)) == key)
                    return Uri.UnescapeDataString(part.Substring(equals + 1).Replace("+", " "));
            }
            return null;
        }

        private static string FindLanAddress()
        {
            List<Tuple<int, string>> candidates = new List<Tuple<int, string>>();
            foreach (NetworkInterface item in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (item.OperationalStatus != OperationalStatus.Up || item.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (UnicastIPAddressInformation address in item.GetIPProperties().UnicastAddresses)
                {
                    if (address.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    string ip = address.Address.ToString();
                    if (ip.StartsWith("169.254.") || ip.StartsWith("127.")) continue;
                    int priority = ip.StartsWith("192.168.") ? 0 : ip.StartsWith("10.") ? 1 : 2;
                    candidates.Add(Tuple.Create(priority, ip));
                }
            }
            if (candidates.Count == 0) return null;
            candidates.Sort(delegate(Tuple<int, string> a, Tuple<int, string> b) { return a.Item1.CompareTo(b.Item1); });
            return candidates[0].Item2;
        }

        private const string MobilePage = @"<!doctype html>
<html lang=""zh-CN""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1""><meta name=""theme-color"" content=""#85CED1""><title>Keymorra · 手机复制</title>
<style>*{box-sizing:border-box}body{margin:0;background:#f6fbf9;color:#07343c;font-family:system-ui,-apple-system,'Segoe UI','Microsoft YaHei',sans-serif;line-height:1.55}.page{width:min(100%,520px);margin:0 auto;padding:20px 16px 40px}.brand{display:flex;align-items:center;justify-content:space-between;margin-bottom:18px}.brand strong{font-size:18px}.brand span{color:#55757a;font-size:12px}.card,.panel{padding:22px;border:1px solid #d2e5e2;border-radius:22px;background:#fff}.card{text-align:center}.eyebrow{margin:0;color:#237f87;font-size:12px;font-weight:700}.card h1{margin:7px 0 8px;font-size:25px;line-height:1.3}.meta{display:flex;justify-content:center;flex-wrap:wrap;gap:8px;margin-bottom:14px}.chip{padding:4px 10px;border-radius:999px;background:#dff3f3;color:#237f87;font-size:12px;font-weight:650}.notes{color:#55757a;font-size:13px;margin:0 0 14px}.status{min-height:22px;color:#55757a;margin:0 0 10px}.value{width:100%;min-height:52px;padding:12px;border:1px solid #a8cbc8;border-radius:14px;background:#eff8f6;color:#07343c;font:14px ui-monospace,Consolas,monospace}button{width:100%;min-height:52px;margin-top:10px;border:0;border-radius:999px;background:#85ced1;color:#07343c;font-size:16px;font-weight:700}button:disabled{opacity:.5}.expiry{margin:9px 0 0;color:#55757a;font-size:12px}.panel{margin-top:14px}.panel h2{margin:0 0 9px;font-size:18px}.panel p,.panel li{color:#355f65;font-size:14px}.panel ul{margin:0;padding-left:20px}.panel li{margin:7px 0}.features{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:0 18px}@media(max-width:520px){.page{padding:14px 12px 30px}.card,.panel{padding:18px}.features{grid-template-columns:1fr}h1{font-size:22px}}</style></head>
<body><main class=""page""><header class=""brand""><strong>Keymorra</strong><span>本机安全分享</span></header>
<section class=""card""><p class=""eyebrow"">一次性密钥同步</p><h1 id=""entryName"">正在读取密钥…</h1><div class=""meta""><span class=""chip"" id=""provider"" hidden></span></div><p class=""notes"" id=""notes"" hidden></p><p class=""status"" id=""status"">正在安全读取…</p><input class=""value"" id=""value"" readonly hidden><button id=""copy"" disabled>复制密钥</button><p class=""expiry"" id=""expiry""></p></section>
</main><script src=""/qr.js""></script></body></html>";

        private const string MobileScript = @"(function(){
'use strict';
var token=new URLSearchParams(location.search).get('t'),status=document.getElementById('status'),value=document.getElementById('value'),button=document.getElementById('copy'),entryName=document.getElementById('entryName'),provider=document.getElementById('provider'),notes=document.getElementById('notes'),expiry=document.getElementById('expiry'),secret='',expires=0;
fetch('/api/secret?t='+encodeURIComponent(token||''),{cache:'no-store'}).then(function(r){if(!r.ok)throw new Error('链接已失效或已过期');return r.json()}).then(function(data){secret=data.key;entryName.textContent=data.name||'未命名密钥';if(data.provider){provider.textContent=data.provider;provider.hidden=false}if(data.notes){notes.textContent=data.notes;notes.hidden=false}value.value=secret;value.hidden=false;status.textContent='读取成功，点击下方按钮复制';button.disabled=false;expires=new Date(data.expiresAtUtc).getTime();tick()}).catch(function(e){entryName.textContent='密钥链接不可用';status.textContent=e.message});
function tick(){var left=Math.max(0,Math.ceil((expires-Date.now())/1000));expiry.textContent=left>0?'链接有效 · '+Math.floor(left/60)+':'+String(left%60).padStart(2,'0'):'链接已过期';if(left>0)setTimeout(tick,1000)}
button.addEventListener('click',function(){if(!secret)return;var area=document.createElement('textarea');area.value=secret;area.style.position='fixed';area.style.opacity='0';document.body.appendChild(area);area.select();var ok=false;try{ok=document.execCommand('copy')}catch(e){}area.remove();if(!ok&&navigator.clipboard){navigator.clipboard.writeText(secret).then(function(){status.textContent='已复制到剪贴板'},function(){status.textContent='请长按上方文字手动复制'})}else{status.textContent=ok?'已复制到剪贴板':'请长按上方文字手动复制'}});
})();";
    }
}
