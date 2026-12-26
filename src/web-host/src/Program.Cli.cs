using System;
using System.IO;

namespace Keymorra
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            string dataDirectory = RuntimePaths.DefaultDataDirectory;
            string command = "status";
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--data-dir" && i + 1 < args.Length) dataDirectory = args[++i];
                else if (!args[i].StartsWith("--")) command = args[i];
            }

            try
            {
                Directory.CreateDirectory(dataDirectory);
                Log.FilePath = Path.Combine(dataDirectory, "api-vault.log");
                VaultStore store = new VaultStore(dataDirectory);
                if (command == "scan-pending")
                {
                    PendingState pending = LocalScanner.Scan();
                    store.SavePending(pending);
                    Console.WriteLine("scan: 已准备 " + pending.Candidates.Count + " 个待导入候选。");
                    return 0;
                }
                if (command == "create-backup")
                {
                    bool created = store.CreateManualBackup();
                    Console.WriteLine(created ? "backup: 已创建加密备份。" : "backup: 尚未设置账号，无需备份。");
                    return created ? 0 : 2;
                }
                if (command == "status")
                {
                    VaultState state = store.Load();
                    PendingState pending = store.LoadPending();
                    Console.WriteLine("initialized: " + (state != null && state.Account != null ? "yes" : "no"));
                    Console.WriteLine("entries: " + (state == null || state.Entries == null ? 0 : state.Entries.Count));
                    Console.WriteLine("pending: " + (pending == null ? 0 : pending.Candidates.Count));
                    Console.WriteLine("backups: " + store.ListBackups().Count);
                    Console.WriteLine("data: " + store.DataDirectory);
                    return 0;
                }
                Console.WriteLine("用法: Keymorra.Cli.exe [status|scan-pending|create-backup] [--data-dir 路径]");
                return 1;
            }
            catch (Exception ex)
            {
                Log.Error("命令行操作失败。", ex);
                Console.Error.WriteLine("操作失败: " + ex.Message);
                return 1;
            }
        }
    }
}
