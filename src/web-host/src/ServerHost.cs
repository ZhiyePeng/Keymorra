using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Keymorra
{
    internal sealed class SessionRecord
    {
        public string Csrf;
        public DateTime LastSeenUtc;
    }

    internal sealed class LoginLimiter
    {
        private readonly object _sync = new object();
        private int _failures;
        private DateTime _blockedUntilUtc;

        public bool IsBlocked(out int retryAfterSeconds)
        {
            lock (_sync)
            {
                DateTime now = DateTime.UtcNow;
                if (_blockedUntilUtc > now)
                {
                    retryAfterSeconds = Math.Max(1, (int)Math.Ceiling((_blockedUntilUtc - now).TotalSeconds));
                    return true;
                }
                retryAfterSeconds = 0;
                return false;
            }
        }

        public void Fail()
        {
            lock (_sync)
            {
                _failures++;
                if (_failures >= 5)
                {
                    _blockedUntilUtc = DateTime.UtcNow.AddSeconds(30);
                    _failures = 0;
                }
            }
        }

        public void Reset()
        {
            lock (_sync)
            {
                _failures = 0;
                _blockedUntilUtc = DateTime.MinValue;
            }
        }
    }

    internal sealed class ServerHost
    {
        private const string SessionCookie = "av_session";
        private const int MaxBodyBytes = 96 * 1024;
        private const int SessionMinutes = 30;
        private readonly VaultStore _store;
        private readonly QrShareHub _qrShare = new QrShareHub();
        private readonly int _port;
        private readonly string _origin;
        private readonly bool _disableLocalScan;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private readonly ConcurrentDictionary<string, SessionRecord> _sessions =
            new ConcurrentDictionary<string, SessionRecord>(StringComparer.Ordinal);
        private readonly LoginLimiter _loginLimiter = new LoginLimiter();
        private readonly object _writeLock = new object();
        private HttpListener _listener;
        private DateTime _sessionSweepUtc = DateTime.UtcNow;

        public ServerHost(VaultStore store, int port, bool disableLocalScan)
        {
            _store = store;
            _port = port;
            _disableLocalScan = disableLocalScan;
            _origin = "http://127.0.0.1:" + port;
            _json.MaxJsonLength = 2 * 1024 * 1024;
            _json.RecursionLimit = 32;
        }

        public void Run()
        {
            _listener = new HttpListener();
            _listener.Prefixes.Add(_origin + "/");
            _listener.Start();
            Log.Info("服务已启动：" + _origin);

            if (!_disableLocalScan && !_store.IsInitialized && _store.LoadPending() == null)
            {
                Task.Factory.StartNew(PreparePendingScan, TaskCreationOptions.LongRunning);
            }

            Timer daily = new Timer(delegate(object state)
            {
                try
                {
                    if (_store.IsInitialized) _store.EnsureDailyBackup();
                }
                catch (Exception ex) { Log.Error("定时备份失败。", ex); }
            }, null, TimeSpan.FromMinutes(1), TimeSpan.FromHours(6));

            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try { context = _listener.GetContext(); }
                catch (HttpListenerException) { if (!_listener.IsListening) break; continue; }
                catch (ObjectDisposedException) { break; }
                Task.Factory.StartNew(delegate { HandleRequest(context); }, CancellationToken.None,
                    TaskCreationOptions.DenyChildAttach, TaskScheduler.Default);
            }
        }

        private void PreparePendingScan()
        {
            try
            {
                if (_disableLocalScan) return;
                if (_store.IsInitialized || _store.LoadPending() != null) return;
                PendingState pending = LocalScanner.Scan();
                _store.SavePending(pending);
            }
            catch (Exception ex) { Log.Error("启动时扫描本机密钥失败。", ex); }
        }

        private void HandleRequest(HttpListenerContext context)
        {
            try
            {
                string path = context.Request.Url.AbsolutePath;
                string method = context.Request.HttpMethod.ToUpperInvariant();

                if (method == "GET" && (path == "/" || path == "/index.html")) { ServeResource(context, "Keymorra.web.index.html", "text/html; charset=utf-8", false); return; }
                if (method == "GET" && path == "/app.css") { ServeResource(context, "Keymorra.web.app.css", "text/css; charset=utf-8", true); return; }
                if (method == "GET" && path == "/theme.js") { ServeResource(context, "Keymorra.web.theme.js", "application/javascript; charset=utf-8", true); return; }
                if (method == "GET" && path == "/qrcode.js") { ServeResource(context, "Keymorra.web.qrcode.js", "application/javascript; charset=utf-8", true); return; }
                if (method == "GET" && path == "/app.js") { ServeResource(context, "Keymorra.web.app.js", "application/javascript; charset=utf-8", true); return; }
                if (method == "GET" && path == "/favicon.svg") { ServeResource(context, "Keymorra.web.favicon.svg", "image/svg+xml", true); return; }
                if (method == "GET" && path == "/arrebol-wordmark-orange.svg") { ServeResource(context, "Keymorra.web.arrebol-wordmark-orange.svg", "image/svg+xml", true); return; }
                if (method == "GET" && path == "/favicon.ico") { ServeResource(context, "Keymorra.web.favicon.ico", "image/x-icon", true); return; }
                if (method == "GET" && path == "/apple-touch-icon.png") { ServeResource(context, "Keymorra.web.apple-touch-icon.png", "image/png", true); return; }
                if (method == "GET" && path == "/icon-192.png") { ServeResource(context, "Keymorra.web.icon-192.png", "image/png", true); return; }
                if (method == "GET" && path == "/icon-512.png") { ServeResource(context, "Keymorra.web.icon-512.png", "image/png", true); return; }
                if (method == "GET" && path == "/icon-maskable-512.png") { ServeResource(context, "Keymorra.web.icon-maskable-512.png", "image/png", true); return; }
                if (method == "GET" && path == "/site.webmanifest") { ServeResource(context, "Keymorra.web.site.webmanifest", "application/manifest+json; charset=utf-8", true); return; }
                if (method == "GET" && path == "/fonts/HarmonyOS_Sans_SC_Regular.ttf") { ServeResource(context, "Keymorra.web.HarmonyOS_Sans_SC_Regular.ttf", "font/ttf", true); return; }
                if (method == "GET" && path == "/fonts/HarmonyOS_Sans_SC_Bold.ttf") { ServeResource(context, "Keymorra.web.HarmonyOS_Sans_SC_Bold.ttf", "font/ttf", true); return; }
                if (method == "GET" && path == "/api/status") { HandleStatus(context); return; }
                if (method == "POST" && path == "/api/setup") { HandleSetup(context); return; }
                if (method == "POST" && path == "/api/login") { HandleLogin(context); return; }

                if (!path.StartsWith("/api/", StringComparison.Ordinal))
                {
                    SendJson(context, 404, new { error = "页面不存在。" });
                    return;
                }

                SessionRecord session;
                if (!TryGetSession(context, out session))
                {
                    SendJson(context, 401, new { error = "登录已过期，请重新输入密码。" });
                    return;
                }

                if (method == "POST" && !ValidateCsrf(context, session))
                {
                    SendJson(context, 403, new { error = "请求校验失败，请刷新页面后重试。" });
                    return;
                }

                if (method == "POST" && path == "/api/logout") { HandleLogout(context); return; }
                if (method == "GET" && path == "/api/entries") { HandleEntries(context); return; }
                if (method == "POST" && path == "/api/entries/secret") { HandleSecret(context); return; }
                if (method == "POST" && path == "/api/entries/save") { HandleSaveEntry(context); return; }
                if (method == "POST" && path == "/api/entries/delete") { HandleDeleteEntry(context); return; }
                if (method == "POST" && path == "/api/entries/qr") { HandleEntryQr(context); return; }
                if (method == "POST" && path == "/api/import-local") { HandleImport(context); return; }
                if (method == "GET" && path == "/api/backups") { HandleBackups(context); return; }
                if (method == "GET" && path == "/api/backups/config") { HandleBackupConfig(context); return; }
                if (method == "POST" && path == "/api/backups/config") { HandleSetBackupConfig(context); return; }
                if (method == "POST" && path == "/api/backups/import") { HandleImportBackup(context); return; }
                if (method == "POST" && path == "/api/backups/delete") { HandleDeleteBackups(context); return; }
                if (method == "POST" && path == "/api/backups/create") { HandleCreateBackup(context); return; }
                if (method == "POST" && path == "/api/backups/restore") { HandleRestoreBackup(context); return; }
                if (method == "POST" && path == "/api/backups/download") { HandleDownloadBackup(context); return; }
                if (method == "POST" && path == "/api/account/password") { HandleChangePassword(context); return; }
                if (method == "POST" && path == "/api/account/username") { HandleChangeUsername(context); return; }
                if (method == "POST" && path == "/api/account/avatar") { HandleChangeAvatar(context); return; }

                SendJson(context, 404, new { error = "接口不存在。" });
            }
            catch (RequestException ex)
            {
                SendJson(context, ex.Status, new { error = ex.Message });
            }
            catch (Exception ex)
            {
                Log.Error("处理请求失败。", ex);
                try { SendJson(context, 500, new { error = "操作失败。数据没有被修改，请稍后重试。" }); }
                catch { }
            }
        }

        private void HandleStatus(HttpListenerContext context)
        {
            bool initialized = _store.IsInitialized;
            SessionRecord session = null;
            bool authenticated = initialized && TryGetSession(context, out session);
            if (authenticated)
            {
                SendJson(context, 200, new { setup = false, authenticated = true, csrfToken = session.Csrf, port = _port });
            }
            else
            {
                SendJson(context, 200, new { setup = !initialized, authenticated = false, port = _port });
            }
        }

        private void HandleSetup(HttpListenerContext context)
        {
            RequireSameOrigin(context);
            if (_store.IsInitialized) throw new RequestException(409, "账号已经设置。");
            Dictionary<string, object> body = ReadJsonObject(context);
            string username = Text(body, "username").Trim();
            string password = Text(body, "password");
            if (!Regex.IsMatch(username, @"^[\p{L}\p{N}_.-]{2,32}$"))
                throw new RequestException(400, "账号需为 2 至 32 个字符，可使用中英文、数字、点、横线和下划线。");
            ValidateNewPassword(password);

            VaultState state = new VaultState();
            state.CreatedAtUtc = DateTime.UtcNow.ToString("o");
            state.Account = Security.CreateAccount(username, password);

            PendingState pending = _store.LoadPending();
            if (pending == null)
            {
                pending = _disableLocalScan ? new PendingState { ScannedAtUtc = DateTime.UtcNow.ToString("o") } : LocalScanner.Scan();
                _store.SavePending(pending);
            }
            int imported = ImportCandidates(state, pending);
            state.LastScanAtUtc = pending.ScannedAtUtc;
            state.LastScanFound = pending.Candidates.Count;
            state.LastScanImported = imported;
            lock (_writeLock) _store.Save(state, false);
            _store.EnsureDailyBackup();
            _store.DeletePending();

            string sid = CreateSession(context);
            SendJson(context, 200, new
            {
                ok = true,
                csrfToken = _sessions[sid].Csrf,
                imported = imported,
                found = pending.Candidates.Count
            });
        }

        private void HandleLogin(HttpListenerContext context)
        {
            RequireSameOrigin(context);
            int retryAfter;
            if (_loginLimiter.IsBlocked(out retryAfter))
            {
                context.Response.Headers["Retry-After"] = retryAfter.ToString();
                throw new RequestException(429, "尝试次数较多，请 " + retryAfter + " 秒后再试。");
            }
            Dictionary<string, object> body = ReadJsonObject(context);
            string password = Text(body, "password");
            VaultState state = _store.Load();
            if (state == null || state.Account == null)
                throw new RequestException(409, "请先设置账号和密码。");
            if (!Security.VerifyPassword(state.Account, password))
            {
                _loginLimiter.Fail();
                Thread.Sleep(120);
                throw new RequestException(401, "密码不正确。");
            }
            _loginLimiter.Reset();
            string sid = CreateSession(context);
            SendJson(context, 200, new { ok = true, csrfToken = _sessions[sid].Csrf });
        }

        private void HandleLogout(HttpListenerContext context)
        {
            string sid = CookieValue(context.Request, SessionCookie);
            SessionRecord ignored;
            if (!String.IsNullOrEmpty(sid)) _sessions.TryRemove(sid, out ignored);
            SetSessionCookie(context, String.Empty, 0);
            SendJson(context, 200, new { ok = true });
        }

        private void HandleEntries(HttpListenerContext context)
        {
            VaultState state = LoadInitialized();
            List<object> items = new List<object>();
            foreach (ApiEntry entry in state.Entries.OrderBy(delegate(ApiEntry e) { return e.Provider + e.Name; }))
            {
                items.Add(new
                {
                    id = entry.Id,
                    name = entry.Name,
                    provider = String.IsNullOrEmpty(entry.Provider) ? "其他" : entry.Provider,
                    masked = MaskKey(entry.Key),
                    source = entry.Source,
                    notes = entry.Notes,
                    createdAtUtc = entry.CreatedAtUtc,
                    updatedAtUtc = entry.UpdatedAtUtc
                });
            }
            SendJson(context, 200, new
            {
                items = items,
                account = state.Account.Username,
                lastScanAtUtc = state.LastScanAtUtc,
                lastScanFound = state.LastScanFound,
                lastScanImported = state.LastScanImported,
                avatarDataUrl = state.Account.AvatarDataUrl ?? String.Empty
            });
        }

        private void HandleSecret(HttpListenerContext context)
        {
            Dictionary<string, object> body = ReadJsonObject(context);
            string id = Text(body, "id");
            VaultState state = LoadInitialized();
            ApiEntry entry = state.Entries.FirstOrDefault(delegate(ApiEntry e) { return e.Id == id; });
            if (entry == null) throw new RequestException(404, "找不到这项密钥。");
            SendJson(context, 200, new { key = entry.Key });
        }

        private void HandleSaveEntry(HttpListenerContext context)
        {
            Dictionary<string, object> body = ReadJsonObject(context);
            string id = Text(body, "id").Trim();
            string name = Text(body, "name").Trim();
            string provider = Text(body, "provider").Trim();
            string key = Text(body, "key").Trim();
            string notes = Text(body, "notes").Trim();
            if (name.Length < 1 || name.Length > 80) throw new RequestException(400, "名称需为 1 至 80 个字符。");
            if (provider.Length < 1 || provider.Length > 40) throw new RequestException(400, "服务名称需为 1 至 40 个字符。");
            if (notes.Length > 500) throw new RequestException(400, "备注不能超过 500 个字符。");
            if (key.Length > 4096) throw new RequestException(400, "密钥内容过长。");

            lock (_writeLock)
            {
                VaultState state = LoadInitialized();
                DateTime now = DateTime.UtcNow;
                ApiEntry entry;
                if (String.IsNullOrEmpty(id))
                {
                    if (key.Length < 8) throw new RequestException(400, "请输入有效的密钥。");
                    entry = new ApiEntry { Id = Security.NewId(), CreatedAtUtc = now.ToString("o"), Source = "手动添加" };
                    entry.Key = key;
                    state.Entries.Add(entry);
                }
                else
                {
                    entry = state.Entries.FirstOrDefault(delegate(ApiEntry e) { return e.Id == id; });
                    if (entry == null) throw new RequestException(404, "找不到这项密钥。");
                    if (key.Length > 0 && key.Length < 8) throw new RequestException(400, "新密钥长度不足。");
                    if (key.Length > 0) entry.Key = key;
                }
                entry.Name = name;
                entry.Provider = provider;
                entry.Notes = notes;
                entry.Fingerprint = Security.Fingerprint(entry.Key);
                entry.UpdatedAtUtc = now.ToString("o");
                _store.Save(state, true);
                SendJson(context, 200, new { ok = true, id = entry.Id });
            }
        }

        private void HandleDeleteEntry(HttpListenerContext context)
        {
            Dictionary<string, object> body = ReadJsonObject(context);
            string id = Text(body, "id");
            lock (_writeLock)
            {
                VaultState state = LoadInitialized();
                int removed = state.Entries.RemoveAll(delegate(ApiEntry e) { return e.Id == id; });
                if (removed == 0) throw new RequestException(404, "找不到这项密钥。");
                _store.Save(state, true);
            }
            SendJson(context, 200, new { ok = true });
        }

        private void HandleEntryQr(HttpListenerContext context)
        {
            Dictionary<string, object> body = ReadJsonObject(context);
            string id = Text(body, "id");
            VaultState state = LoadInitialized();
            ApiEntry entry = state.Entries.FirstOrDefault(delegate(ApiEntry e) { return e.Id == id; });
            if (entry == null) throw new RequestException(404, "找不到这项密钥。");
            QrShareInfo share;
            try { share = _qrShare.Create(entry.Key, entry.Name, entry.Provider, entry.Notes); }
            catch (InvalidOperationException ex) { throw new RequestException(503, ex.Message); }
            SendJson(context, 200, new
            {
                url = share.Url,
                host = share.Host,
                expiresAtUtc = share.ExpiresAtUtc,
                expiresInSeconds = share.ExpiresInSeconds
            });
        }

        private void HandleImport(HttpListenerContext context)
        {
            PendingState pending = LocalScanner.Scan();
            int imported;
            lock (_writeLock)
            {
                VaultState state = LoadInitialized();
                imported = ImportCandidates(state, pending);
                state.LastScanAtUtc = pending.ScannedAtUtc;
                state.LastScanFound = pending.Candidates.Count;
                state.LastScanImported = imported;
                _store.Save(state, true);
            }
            SendJson(context, 200, new
            {
                found = pending.Candidates.Count,
                imported = imported,
                skipped = pending.Candidates.Count - imported,
                scannedAtUtc = pending.ScannedAtUtc
            });
        }

        private void HandleBackups(HttpListenerContext context)
        {
            SendJson(context, 200, new { items = BackupViews(_store.ListBackups()) });
        }

        private void HandleBackupConfig(HttpListenerContext context)
        {
            SendJson(context, 200, new
            {
                backupDirectory = _store.BackupDirectory,
                defaultDirectory = _store.DefaultBackupDirectory
            });
        }

        private void HandleSetBackupConfig(HttpListenerContext context)
        {
            Dictionary<string, object> body = ReadJsonObject(context);
            string directory = Text(body, "directory").Trim();
            string result;
            try { result = _store.SetBackupDirectory(directory); }
            catch (InvalidOperationException ex) { throw new RequestException(400, ex.Message); }
            catch (UnauthorizedAccessException ex) { throw new RequestException(400, ex.Message); }
            catch (IOException ex) { throw new RequestException(400, ex.Message); }
            SendJson(context, 200, new
            {
                ok = true,
                backupDirectory = result,
                items = BackupViews(_store.ListBackups())
            });
        }

        private void HandleImportBackup(HttpListenerContext context)
        {
            byte[] bytes = ReadBinaryBody(context, 10 * 1024 * 1024);
            string fileName;
            try { fileName = _store.ImportBackup(bytes); }
            catch (InvalidOperationException ex) { throw new RequestException(400, ex.Message); }
            SendJson(context, 200, new
            {
                ok = true,
                fileName = fileName,
                items = BackupViews(_store.ListBackups())
            });
        }

        private void HandleDeleteBackups(HttpListenerContext context)
        {
            Dictionary<string, object> body = ReadJsonObject(context);
            object value;
            object[] raw = body.TryGetValue("fileNames", out value) ? value as object[] : null;
            if (raw == null && value is IEnumerable)
            {
                List<object> items = new List<object>();
                foreach (object item in (IEnumerable)value) items.Add(item);
                raw = items.ToArray();
            }
            if (raw == null) throw new RequestException(400, "未选择要删除的备份。");
            string[] names = raw.Select(delegate(object item) { return Convert.ToString(item); }).ToArray();
            int deleted;
            try { deleted = _store.DeleteBackups(names); }
            catch (InvalidOperationException ex) { throw new RequestException(400, ex.Message); }
            catch (IOException ex) { throw new RequestException(500, "部分备份无法删除：" + ex.Message); }
            SendJson(context, 200, new
            {
                ok = true,
                deleted = deleted,
                items = BackupViews(_store.ListBackups())
            });
        }

        private void HandleCreateBackup(HttpListenerContext context)
        {
            lock (_writeLock)
            {
                if (!_store.CreateManualBackup()) throw new RequestException(409, "尚未设置账号，无法备份。");
            }
            SendJson(context, 200, new { ok = true, items = BackupViews(_store.ListBackups()) });
        }

        private void HandleRestoreBackup(HttpListenerContext context)
        {
            Dictionary<string, object> body = ReadJsonObject(context);
            string fileName = Text(body, "fileName");
            lock (_writeLock) _store.RestoreBackup(fileName);
            _sessions.Clear();
            SetSessionCookie(context, String.Empty, 0);
            SendJson(context, 200, new { ok = true, message = "已恢复备份，请重新输入密码登录。" });
        }

        private void HandleDownloadBackup(HttpListenerContext context)
        {
            Dictionary<string, object> body = ReadJsonObject(context);
            string fileName = Text(body, "fileName");
            byte[] bytes = _store.ReadBackup(fileName);
            context.Response.StatusCode = 200;
            context.Response.ContentType = "application/octet-stream";
            context.Response.Headers["Content-Disposition"] = "attachment; filename=\"" + fileName + "\"";
            ApplySecurityHeaders(context, false);
            context.Response.Headers["Cache-Control"] = "no-store";
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            context.Response.Close();
        }

        private void HandleChangePassword(HttpListenerContext context)
        {
            Dictionary<string, object> body = ReadJsonObject(context);
            string current = Text(body, "currentPassword");
            string next = Text(body, "newPassword");
            ValidateNewPassword(next);
            lock (_writeLock)
            {
                VaultState state = LoadInitialized();
                if (!Security.VerifyPassword(state.Account, current))
                {
                    Thread.Sleep(120);
                    throw new RequestException(401, "当前密码不正确。");
                }
                string avatar = state.Account.AvatarDataUrl;
                state.Account = Security.CreateAccount(state.Account.Username, next);
                state.Account.AvatarDataUrl = avatar;
                _store.Save(state, true);
            }
            _sessions.Clear();
            string sid = CreateSession(context);
            SendJson(context, 200, new { ok = true, csrfToken = _sessions[sid].Csrf });
        }

        private void HandleChangeUsername(HttpListenerContext context)
        {
            Dictionary<string, object> body = ReadJsonObject(context);
            string username = Text(body, "username").Trim();
            if (!Regex.IsMatch(username, @"^[\p{L}\p{N}_.-]{2,32}$"))
                throw new RequestException(400, "账号需为 2 至 32 个字符，可使用中英文、数字、点、横线和下划线。");
            lock (_writeLock)
            {
                VaultState state = LoadInitialized();
                state.Account.Username = username;
                _store.Save(state, true);
            }
            SendJson(context, 200, new { ok = true, username = username });
        }

        private void HandleChangeAvatar(HttpListenerContext context)
        {
            Dictionary<string, object> body = ReadJsonObject(context);
            string dataUrl = Text(body, "dataUrl").Trim();
            if (dataUrl.Length > 0)
            {
                Match match = Regex.Match(dataUrl, @"^data:image/(png|jpeg|jpg|webp);base64,(?<data>[A-Za-z0-9+/=]+)$");
                if (!match.Success) throw new RequestException(400, "头像格式无效，请上传 PNG、JPEG 或 WebP 图片。");
                byte[] avatarBytes;
                try { avatarBytes = Convert.FromBase64String(match.Groups["data"].Value); }
                catch (FormatException) { throw new RequestException(400, "头像数据无效。"); }
                if (avatarBytes.Length < 64 || avatarBytes.Length > 60000)
                    throw new RequestException(400, "头像处理失败，请选择更小的图片。");
            }
            lock (_writeLock)
            {
                VaultState state = LoadInitialized();
                state.Account.AvatarDataUrl = dataUrl;
                _store.Save(state, true);
            }
            SendJson(context, 200, new { ok = true });
        }

        private static int ImportCandidates(VaultState state, PendingState pending)
        {
            HashSet<string> existing = new HashSet<string>(
                state.Entries.Select(delegate(ApiEntry e) {
                    return String.IsNullOrEmpty(e.Fingerprint) ? Security.Fingerprint(e.Key) : e.Fingerprint;
                }), StringComparer.OrdinalIgnoreCase);
            int imported = 0;
            string now = DateTime.UtcNow.ToString("o");
            foreach (ImportCandidate candidate in pending.Candidates)
            {
                string fingerprint = String.IsNullOrEmpty(candidate.Fingerprint)
                    ? Security.Fingerprint(candidate.Key)
                    : candidate.Fingerprint;
                if (existing.Contains(fingerprint)) continue;
                state.Entries.Add(new ApiEntry
                {
                    Id = Security.NewId(),
                    Name = String.IsNullOrWhiteSpace(candidate.Name) ? "未命名密钥" : candidate.Name.Trim(),
                    Provider = String.IsNullOrWhiteSpace(candidate.Provider) ? "其他" : candidate.Provider.Trim(),
                    Key = candidate.Key,
                    Source = String.IsNullOrWhiteSpace(candidate.Source) ? "本机导入" : candidate.Source,
                    Notes = candidate.Notes ?? String.Empty,
                    Fingerprint = fingerprint,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                });
                existing.Add(fingerprint);
                imported++;
            }
            return imported;
        }

        private VaultState LoadInitialized()
        {
            VaultState state = _store.Load();
            if (state == null || state.Account == null) throw new RequestException(409, "尚未设置账号。");
            return state;
        }

        private static string MaskKey(string key)
        {
            if (String.IsNullOrEmpty(key)) return "••••••••";
            if (key.Length <= 4) return new String('•', key.Length);
            return "•••••••• " + key.Substring(key.Length - 4);
        }

        private static List<object> BackupViews(List<BackupItem> backups)
        {
            List<object> items = new List<object>();
            foreach (BackupItem backup in backups)
            {
                items.Add(new
                {
                    fileName = backup.FileName,
                    kind = backup.Kind,
                    createdAtUtc = backup.CreatedAtUtc,
                    size = backup.Size,
                    valid = backup.Valid
                });
            }
            return items;
        }

        private static void ValidateNewPassword(string password)
        {
            if (String.IsNullOrEmpty(password) || password.Length < 10)
                throw new RequestException(400, "密码至少需要 10 个字符。");
            if (password.Length > 128)
                throw new RequestException(400, "密码不能超过 128 个字符。");
            if (String.IsNullOrWhiteSpace(password))
                throw new RequestException(400, "密码不能全为空格。");
        }

        private string CreateSession(HttpListenerContext context)
        {
            SweepSessions();
            string sid = Security.NewToken(32);
            SessionRecord record = new SessionRecord
            {
                Csrf = Security.NewToken(24),
                LastSeenUtc = DateTime.UtcNow
            };
            _sessions[sid] = record;
            SetSessionCookie(context, sid, SessionMinutes * 60);
            return sid;
        }

        private bool TryGetSession(HttpListenerContext context, out SessionRecord session)
        {
            string sid = CookieValue(context.Request, SessionCookie);
            session = null;
            if (String.IsNullOrEmpty(sid)) return false;
            if (!_sessions.TryGetValue(sid, out session)) return false;
            DateTime now = DateTime.UtcNow;
            bool expired;
            lock (session)
            {
                expired = (now - session.LastSeenUtc).TotalMinutes > SessionMinutes;
                if (!expired) session.LastSeenUtc = now;
            }
            if (expired)
            {
                SessionRecord ignored;
                _sessions.TryRemove(sid, out ignored);
                session = null;
                return false;
            }
            if ((now - _sessionSweepUtc).TotalMinutes > 5) SweepSessions();
            return true;
        }

        private void SweepSessions()
        {
            DateTime now = DateTime.UtcNow;
            _sessionSweepUtc = now;
            foreach (KeyValuePair<string, SessionRecord> item in _sessions)
            {
                DateTime last;
                lock (item.Value) last = item.Value.LastSeenUtc;
                if ((now - last).TotalMinutes > SessionMinutes)
                {
                    SessionRecord ignored;
                    _sessions.TryRemove(item.Key, out ignored);
                }
            }
        }

        private static void SetSessionCookie(HttpListenerContext context, string value, int maxAgeSeconds)
        {
            string cookie = SessionCookie + "=" + value + "; Path=/; HttpOnly; SameSite=Strict; Max-Age=" + maxAgeSeconds;
            context.Response.Headers["Set-Cookie"] = cookie;
        }

        private static string CookieValue(HttpListenerRequest request, string name)
        {
            string raw = request.Headers["Cookie"];
            if (String.IsNullOrEmpty(raw)) return null;
            foreach (string part in raw.Split(';'))
            {
                string item = part.Trim();
                int equals = item.IndexOf('=');
                if (equals > 0 && item.Substring(0, equals) == name) return item.Substring(equals + 1);
            }
            return null;
        }

        private bool ValidateCsrf(HttpListenerContext context, SessionRecord session)
        {
            string supplied = context.Request.Headers["X-CSRF-Token"];
            string expected = session.Csrf;
            if (String.IsNullOrEmpty(supplied) || supplied.Length != expected.Length) return false;
            return Security.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied), Encoding.UTF8.GetBytes(expected));
        }

        private void RequireSameOrigin(HttpListenerContext context)
        {
            string origin = context.Request.Headers["Origin"];
            if (!String.IsNullOrEmpty(origin) && origin != _origin) throw new RequestException(403, "请求来源无效。");
            string site = context.Request.Headers["Sec-Fetch-Site"];
            if (!String.IsNullOrEmpty(site) && site != "same-origin" && site != "none")
                throw new RequestException(403, "请求来源无效。");
        }

        private Dictionary<string, object> ReadJsonObject(HttpListenerContext context)
        {
            if (!context.Request.HasEntityBody) throw new RequestException(400, "请求内容为空。");
            if (context.Request.ContentLength64 > MaxBodyBytes) throw new RequestException(413, "请求内容过大。");
            string raw;
            using (StreamReader reader = new StreamReader(context.Request.InputStream, Encoding.UTF8, false, 4096, true))
            {
                raw = reader.ReadToEnd();
            }
            if (Encoding.UTF8.GetByteCount(raw) > MaxBodyBytes) throw new RequestException(413, "请求内容过大。");
            try
            {
                Dictionary<string, object> body = _json.Deserialize<Dictionary<string, object>>(raw);
                if (body == null) throw new RequestException(400, "请求内容无效。");
                return body;
            }
            catch (ArgumentException) { throw new RequestException(400, "请求内容格式无效。"); }
            catch (InvalidOperationException) { throw new RequestException(400, "请求内容格式无效。"); }
        }

        private byte[] ReadBinaryBody(HttpListenerContext context, int maxBytes)
        {
            if (!context.Request.HasEntityBody) throw new RequestException(400, "请求内容为空。");
            if (context.Request.ContentLength64 > maxBytes) throw new RequestException(413, "备份文件过大。");
            using (MemoryStream memory = new MemoryStream())
            {
                byte[] buffer = new byte[8192];
                int read;
                while ((read = context.Request.InputStream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (memory.Length + read > maxBytes) throw new RequestException(413, "备份文件过大。");
                    memory.Write(buffer, 0, read);
                }
                if (memory.Length == 0) throw new RequestException(400, "备份文件为空。");
                return memory.ToArray();
            }
        }

        private static string Text(Dictionary<string, object> body, string key)
        {
            object value;
            if (!body.TryGetValue(key, out value) || value == null) return String.Empty;
            return Convert.ToString(value);
        }

        private void ServeResource(HttpListenerContext context, string resource, string contentType, bool allowCache)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                if (stream == null) throw new InvalidOperationException("缺少内嵌资源：" + resource);
                using (MemoryStream memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    byte[] bytes = memory.ToArray();
                    context.Response.StatusCode = 200;
                    context.Response.ContentType = contentType;
                    ApplySecurityHeaders(context, allowCache);
                    context.Response.Headers["Cache-Control"] = allowCache ? "no-cache" : "no-store";
                    context.Response.ContentLength64 = bytes.Length;
                    context.Response.OutputStream.Write(bytes, 0, bytes.Length);
                    context.Response.Close();
                }
            }
        }

        private void SendJson(HttpListenerContext context, int status, object value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(_json.Serialize(value));
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json; charset=utf-8";
            ApplySecurityHeaders(context, false);
            context.Response.Headers["Cache-Control"] = "no-store";
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            context.Response.Close();
        }

        private static void ApplySecurityHeaders(HttpListenerContext context, bool staticAsset)
        {
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["X-Frame-Options"] = "DENY";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            context.Response.Headers["Content-Security-Policy"] =
                "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data: blob:; " +
                "connect-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
        }
    }

    internal sealed class RequestException : Exception
    {
        public int Status { get; private set; }

        public RequestException(int status, string message) : base(message)
        {
            Status = status;
        }
    }
}
