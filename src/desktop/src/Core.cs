using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Keymorra
{
    public static class Constants
    {
        public const string ProductName = "Keymorra";
        public const string Version = "1.0.2";
        public const int DefaultPort = 47821;
        public const int PasswordIterations = 240000;
        public static readonly byte[] DataEntropy = Encoding.UTF8.GetBytes("ApiVault.State.v1.2f5b9e95");
    }

    public sealed class UserAccount
    {
        public string Username { get; set; }
        public string AvatarDataUrl { get; set; }
        public string PasswordHash { get; set; }
        public string PasswordSalt { get; set; }
        public int PasswordIterations { get; set; }
    }

    public sealed class ApiEntry
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Provider { get; set; }
        public string Key { get; set; }
        public string Source { get; set; }
        public string Notes { get; set; }
        public string Fingerprint { get; set; }
        public string CreatedAtUtc { get; set; }
        public string UpdatedAtUtc { get; set; }
    }

    public sealed class VaultState
    {
        public int FormatVersion { get; set; }
        public UserAccount Account { get; set; }
        public List<ApiEntry> Entries { get; set; }
        public string CreatedAtUtc { get; set; }
        public string LastScanAtUtc { get; set; }
        public int LastScanFound { get; set; }
        public int LastScanImported { get; set; }

        public VaultState()
        {
            FormatVersion = 1;
            Entries = new List<ApiEntry>();
        }
    }

    public sealed class ImportCandidate
    {
        public string Name { get; set; }
        public string Provider { get; set; }
        public string Key { get; set; }
        public string Source { get; set; }
        public string Notes { get; set; }
        public string Fingerprint { get; set; }
    }

    public sealed class PendingState
    {
        public int FormatVersion { get; set; }
        public string ScannedAtUtc { get; set; }
        public List<ImportCandidate> Candidates { get; set; }

        public PendingState()
        {
            FormatVersion = 1;
            Candidates = new List<ImportCandidate>();
        }
    }

    public sealed class VaultSettings
    {
        public string BackupDirectory { get; set; }
    }

    public sealed class ImportResult
    {
        public int Found { get; set; }
        public int Imported { get; set; }
        public int Skipped { get; set; }
        public string ScannedAtUtc { get; set; }
    }

    public sealed class BackupItem
    {
        public string FileName { get; set; }
        public string Kind { get; set; }
        public string CreatedAtUtc { get; set; }
        public long Size { get; set; }
        public bool Valid { get; set; }
    }

    public static class Log
    {
        private static readonly object Sync = new object();
        public static string FilePath;

        public static void Info(string message)
        {
            Write("INFO", message);
        }

        public static void Error(string message, Exception ex)
        {
            Write("ERROR", ex == null ? message : message + " " + ex.GetType().Name + ": " + ex.Message);
        }

        private static void Write(string level, string message)
        {
            if (String.IsNullOrEmpty(FilePath)) return;
            try
            {
                lock (Sync)
                {
                    string directory = Path.GetDirectoryName(FilePath);
                    if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
                    FileInfo info = new FileInfo(FilePath);
                    if (info.Exists && info.Length > 1024 * 1024)
                    {
                        string old = FilePath + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(FilePath, old);
                    }
                    File.AppendAllText(FilePath,
                        DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss") + "Z " + level + " " + message + Environment.NewLine,
                        new UTF8Encoding(false));
                }
            }
            catch
            {
                // Logging must never stop the vault.
            }
        }
    }

    public static class Security
    {
        public static string NewId()
        {
            return Guid.NewGuid().ToString("N");
        }

        public static string NewToken(int byteCount)
        {
            byte[] bytes = new byte[byteCount];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return Convert.ToBase64String(bytes).Replace("+", "-").Replace("/", "_").TrimEnd('=');
        }

        public static byte[] RandomBytes(int count)
        {
            byte[] bytes = new byte[count];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return bytes;
        }

        public static UserAccount CreateAccount(string username, string password)
        {
            byte[] salt = RandomBytes(24);
            byte[] hash = DerivePassword(password, salt, Constants.PasswordIterations);
            return new UserAccount
            {
                Username = username,
                PasswordSalt = Convert.ToBase64String(salt),
                PasswordHash = Convert.ToBase64String(hash),
                PasswordIterations = Constants.PasswordIterations
            };
        }

        public static bool VerifyPassword(UserAccount account, string password)
        {
            if (account == null || String.IsNullOrEmpty(password)) return false;
            try
            {
                byte[] salt = Convert.FromBase64String(account.PasswordSalt);
                byte[] expected = Convert.FromBase64String(account.PasswordHash);
                byte[] actual = DerivePassword(password, salt, account.PasswordIterations);
                return FixedTimeEquals(expected, actual);
            }
            catch
            {
                return false;
            }
        }

        private static byte[] DerivePassword(string password, byte[] salt, int iterations)
        {
            using (Rfc2898DeriveBytes derive = new Rfc2898DeriveBytes(password, salt, iterations, HashAlgorithmName.SHA256))
            {
                return derive.GetBytes(32);
            }
        }

        public static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int difference = 0;
            for (int i = 0; i < a.Length; i++) difference |= a[i] ^ b[i];
            return difference == 0;
        }

        public static string Fingerprint(string secret)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(secret ?? String.Empty));
                return BitConverter.ToString(hash).Replace("-", String.Empty).ToLowerInvariant();
            }
        }

        public static byte[] Protect(byte[] plain, byte[] entropy)
        {
            return ProtectedData.Protect(plain, entropy, DataProtectionScope.CurrentUser);
        }

        public static byte[] Unprotect(byte[] cipher, byte[] entropy)
        {
            return ProtectedData.Unprotect(cipher, entropy, DataProtectionScope.CurrentUser);
        }
    }

    public sealed class VaultStore
    {
        private readonly object _sync = new object();
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private static readonly byte[] FileMagic = Encoding.ASCII.GetBytes("AVLT");

        public string DataDirectory { get; private set; }
        public string VaultPath { get; private set; }
        public string PendingPath { get; private set; }
        public string SettingsPath { get; private set; }
        public string BackupDirectory { get; private set; }
        public string DefaultBackupDirectory { get; private set; }

        public VaultStore(string dataDirectory)
        {
            DataDirectory = Path.GetFullPath(dataDirectory);
            Directory.CreateDirectory(DataDirectory);
            VaultPath = Path.Combine(DataDirectory, "vault.avlt");
            PendingPath = Path.Combine(DataDirectory, "pending.avlt");
            SettingsPath = Path.Combine(DataDirectory, "settings.avlt");
            DefaultBackupDirectory = Path.Combine(DataDirectory, "backups");
            BackupDirectory = LoadBackupDirectoryNoLock();
            Directory.CreateDirectory(BackupDirectory);
            _json.MaxJsonLength = 16 * 1024 * 1024;
            _json.RecursionLimit = 64;
        }

        public bool IsInitialized
        {
            get
            {
                lock (_sync)
                {
                    try
                    {
                        VaultState state = LoadNoLock();
                        return state != null && state.Account != null && !String.IsNullOrEmpty(state.Account.PasswordHash);
                    }
                    catch
                    {
                        return false;
                    }
                }
            }
        }

        public VaultState Load()
        {
            lock (_sync) return LoadNoLock();
        }

        private VaultState LoadNoLock()
        {
            if (File.Exists(VaultPath))
            {
                try
                {
                    VaultState state = ReadEncrypted<VaultState>(VaultPath);
                    Normalize(state);
                    return state;
                }
                catch (Exception ex)
                {
                    Log.Error("主数据文件无法读取，尝试从备份恢复。", ex);
                    QuarantineBrokenVault();
                }
            }

            foreach (FileInfo backup in EnumerateBackupFiles())
            {
                try
                {
                    VaultState state = ReadEncrypted<VaultState>(backup.FullName);
                    Normalize(state);
                    AtomicReplace(VaultPath, SerializeEncrypted(state));
                    Log.Info("已从备份恢复主数据：" + backup.Name);
                    return state;
                }
                catch
                {
                }
            }
            return null;
        }

        public void Save(VaultState state, bool createBackup)
        {
            if (state == null) throw new ArgumentNullException("state");
            lock (_sync)
            {
                Normalize(state);
                if (createBackup && File.Exists(VaultPath)) CreateBackupNoLock("auto");
                AtomicReplace(VaultPath, SerializeEncrypted(state));
            }
        }

        public PendingState LoadPending()
        {
            lock (_sync)
            {
                if (!File.Exists(PendingPath)) return null;
                try
                {
                    PendingState pending = ReadEncrypted<PendingState>(PendingPath);
                    if (pending.Candidates == null) pending.Candidates = new List<ImportCandidate>();
                    return pending;
                }
                catch (Exception ex)
                {
                    Log.Error("待导入数据无法读取。", ex);
                    return null;
                }
            }
        }

        public void SavePending(PendingState pending)
        {
            if (pending == null) throw new ArgumentNullException("pending");
            lock (_sync) AtomicReplace(PendingPath, SerializeEncrypted(pending));
        }

        public void DeletePending()
        {
            lock (_sync)
            {
                try { if (File.Exists(PendingPath)) File.Delete(PendingPath); }
                catch (Exception ex) { Log.Error("无法删除待导入文件。", ex); }
            }
        }

        public string SetBackupDirectory(string directory)
        {
            if (String.IsNullOrWhiteSpace(directory)) throw new InvalidOperationException("备份目录不能为空。");
            string expanded = Environment.ExpandEnvironmentVariables(directory.Trim());
            if (!Path.IsPathRooted(expanded)) throw new InvalidOperationException("请输入完整的本地文件夹路径。");
            string target = Path.GetFullPath(expanded);
            if (File.Exists(target)) throw new InvalidOperationException("指定路径是一个文件，不是文件夹。");
            lock (_sync)
            {
                Directory.CreateDirectory(target);
                string probe = Path.Combine(target, ".api-vault-write-test-" + Security.NewId().Substring(0, 8));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);

                if (!String.Equals(Path.GetFullPath(BackupDirectory), target, StringComparison.OrdinalIgnoreCase))
                {
                    if (Directory.Exists(BackupDirectory))
                    {
                        foreach (string oldFile in Directory.GetFiles(BackupDirectory, "*.avlt"))
                        {
                            string destination = Path.Combine(target, Path.GetFileName(oldFile));
                            if (!File.Exists(destination)) File.Copy(oldFile, destination);
                        }
                    }
                    BackupDirectory = target;
                    SaveSettingsNoLock();
                }
                return BackupDirectory;
            }
        }

        public string ImportBackup(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 20) throw new InvalidOperationException("备份文件为空或格式无效。");
            if (bytes.Length > 10 * 1024 * 1024) throw new InvalidOperationException("备份文件不能超过 10 MB。");
            lock (_sync)
            {
                Directory.CreateDirectory(BackupDirectory);
                string name = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Security.NewId().Substring(0, 6) + "-imported.avlt";
                string target = Path.Combine(BackupDirectory, name);
                File.WriteAllBytes(target, bytes);
                try
                {
                    VaultState state = ReadEncrypted<VaultState>(target);
                    Normalize(state);
                    if (state.Account == null) throw new InvalidOperationException("备份不包含账号信息。");
                    return name;
                }
                catch
                {
                    try { File.Delete(target); } catch { }
                    throw new InvalidOperationException("无法导入该备份。文件可能已损坏，或不属于当前 Windows 用户。");
                }
            }
        }

        public int DeleteBackups(string[] fileNames)
        {
            if (fileNames == null || fileNames.Length == 0) throw new InvalidOperationException("未选择要删除的备份。");
            if (fileNames.Length > 500) throw new InvalidOperationException("一次最多删除 500 份备份。");
            lock (_sync)
            {
                int deleted = 0;
                foreach (string fileName in fileNames)
                {
                    if (String.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName ||
                        !fileName.EndsWith(".avlt", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("备份文件名无效。");
                    string path = Path.Combine(BackupDirectory, fileName);
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                        deleted++;
                    }
                }
                return deleted;
            }
        }

        private string LoadBackupDirectoryNoLock()
        {
            if (File.Exists(SettingsPath))
            {
                try
                {
                    VaultSettings settings = ReadEncrypted<VaultSettings>(SettingsPath);
                    if (!String.IsNullOrWhiteSpace(settings.BackupDirectory) && Path.IsPathRooted(settings.BackupDirectory))
                        return Path.GetFullPath(settings.BackupDirectory);
                }
                catch (Exception ex)
                {
                    Log.Error("读取备份目录设置失败，使用默认目录。", ex);
                }
            }
            if (Directory.Exists(BackupDirectory)) return BackupDirectory;
            return DefaultBackupDirectory;
        }

        private void SaveSettingsNoLock()
        {
            VaultSettings settings = new VaultSettings { BackupDirectory = BackupDirectory };
            AtomicReplace(SettingsPath, SerializeEncrypted(settings));
        }

        public bool CreateManualBackup()
        {
            lock (_sync)
            {
                if (!File.Exists(VaultPath)) return false;
                CreateBackupNoLock("manual");
                return true;
            }
        }

        public bool EnsureDailyBackup()
        {
            lock (_sync)
            {
                if (!File.Exists(VaultPath)) return false;
                string today = DateTime.UtcNow.ToString("yyyyMMdd");
                foreach (FileInfo file in EnumerateBackupFiles())
                {
                    if (file.Name.IndexOf("-daily.avlt", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        file.Name.StartsWith(today, StringComparison.Ordinal))
                        return false;
                }
                CreateBackupNoLock("daily");
                return true;
            }
        }

        public List<BackupItem> ListBackups()
        {
            List<BackupItem> result = new List<BackupItem>();
            foreach (FileInfo file in EnumerateBackupFiles())
            {
                bool valid = false;
                try { valid = ReadEncrypted<VaultState>(file.FullName).Account != null; }
                catch { }
                string kind = file.Name.EndsWith("-manual.avlt", StringComparison.OrdinalIgnoreCase) ? "手动" : "自动";
                if (file.Name.EndsWith("-daily.avlt", StringComparison.OrdinalIgnoreCase)) kind = "每日";
                if (file.Name.EndsWith("-imported.avlt", StringComparison.OrdinalIgnoreCase)) kind = "导入";
                if (file.Name.IndexOf("pre-restore", StringComparison.OrdinalIgnoreCase) >= 0) kind = "恢复前";
                result.Add(new BackupItem
                {
                    FileName = file.Name,
                    Kind = kind,
                    CreatedAtUtc = file.LastWriteTimeUtc.ToString("o"),
                    Size = file.Length,
                    Valid = valid
                });
            }
            return result;
        }

        public VaultState RestoreBackup(string fileName)
        {
            if (String.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName ||
                !fileName.EndsWith(".avlt", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("备份文件名无效。");
            lock (_sync)
            {
                string path = Path.Combine(BackupDirectory, fileName);
                if (!File.Exists(path)) throw new FileNotFoundException("找不到备份。");
                VaultState state = ReadEncrypted<VaultState>(path);
                Normalize(state);
                if (state.Account == null) throw new InvalidOperationException("备份不包含账号信息。");
                if (File.Exists(VaultPath)) CreateBackupNoLock("pre-restore");
                AtomicReplace(VaultPath, SerializeEncrypted(state));
                TrimBackups("pre-restore", 10);
                return state;
            }
        }

        public byte[] ReadBackup(string fileName)
        {
            if (String.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName ||
                !fileName.EndsWith(".avlt", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("备份文件名无效。");
            string path = Path.Combine(BackupDirectory, fileName);
            if (!File.Exists(path)) throw new FileNotFoundException("找不到备份。");
            ReadEncrypted<VaultState>(path);
            return File.ReadAllBytes(path);
        }

        private void CreateBackupNoLock(string kind)
        {
            if (!File.Exists(VaultPath)) return;
            ReadEncrypted<VaultState>(VaultPath);
            string suffix = kind == "manual" ? "manual" : kind;
            string name = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Security.NewId().Substring(0, 6) + "-" + suffix + ".avlt";
            string target = Path.Combine(BackupDirectory, name);
            File.Copy(VaultPath, target, false);
            if (kind == "auto") TrimBackups("auto", 40);
            if (kind == "manual") TrimBackups("manual", 30);
            if (kind == "daily") TrimBackups("daily", 21);
        }

        private void TrimBackups(string kind, int keep)
        {
            List<FileInfo> files = new List<FileInfo>();
            foreach (string path in Directory.GetFiles(BackupDirectory, "*.avlt"))
            {
                if (Path.GetFileName(path).EndsWith("-" + kind + ".avlt", StringComparison.OrdinalIgnoreCase))
                    files.Add(new FileInfo(path));
            }
            files.Sort(delegate(FileInfo a, FileInfo b) { return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc); });
            for (int i = keep; i < files.Count; i++)
            {
                try { files[i].Delete(); } catch { }
            }
        }

        private IEnumerable<FileInfo> EnumerateBackupFiles()
        {
            List<FileInfo> files = new List<FileInfo>();
            if (Directory.Exists(BackupDirectory))
            {
                foreach (string path in Directory.GetFiles(BackupDirectory, "*.avlt")) files.Add(new FileInfo(path));
            }
            files.Sort(delegate(FileInfo a, FileInfo b) { return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc); });
            return files;
        }

        private void QuarantineBrokenVault()
        {
            try
            {
                string target = VaultPath + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Security.NewId().Substring(0, 4);
                File.Move(VaultPath, target);
            }
            catch
            {
            }
        }

        private byte[] SerializeEncrypted<T>(T value)
        {
            string json = _json.Serialize(value);
            byte[] plain = Encoding.UTF8.GetBytes(json);
            byte[] cipher = Security.Protect(plain, Constants.DataEntropy);
            byte[] result = new byte[FileMagic.Length + cipher.Length];
            Buffer.BlockCopy(FileMagic, 0, result, 0, FileMagic.Length);
            Buffer.BlockCopy(cipher, 0, result, FileMagic.Length, cipher.Length);
            return result;
        }

        private T ReadEncrypted<T>(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length <= FileMagic.Length + 8) throw new CryptographicException("文件长度无效。");
            for (int i = 0; i < FileMagic.Length; i++)
                if (bytes[i] != FileMagic[i]) throw new CryptographicException("文件标记无效。");
            byte[] cipher = new byte[bytes.Length - FileMagic.Length];
            Buffer.BlockCopy(bytes, FileMagic.Length, cipher, 0, cipher.Length);
            byte[] plain = Security.Unprotect(cipher, Constants.DataEntropy);
            string json = Encoding.UTF8.GetString(plain);
            T value = _json.Deserialize<T>(json);
            if (value == null) throw new InvalidOperationException("数据为空。");
            return value;
        }

        private static void Normalize(VaultState state)
        {
            if (state.Entries == null) state.Entries = new List<ApiEntry>();
            foreach (ApiEntry entry in state.Entries)
            {
                if (String.IsNullOrEmpty(entry.Id)) entry.Id = Security.NewId();
                if (String.IsNullOrEmpty(entry.Fingerprint)) entry.Fingerprint = Security.Fingerprint(entry.Key);
            }
        }

        private static void AtomicReplace(string path, byte[] bytes)
        {
            string directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            string temp = path + ".tmp-" + Security.NewId().Substring(0, 8);
            File.WriteAllBytes(temp, bytes);
            try
            {
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
        }
    }
}
