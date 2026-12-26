using System;
using System.IO;
using System.Threading;

namespace Keymorra
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            string dataDirectory = RuntimePaths.DefaultDataDirectory;
            int port = Constants.DefaultPort;
            bool disableLocalScan = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--data-dir" && i + 1 < args.Length) dataDirectory = args[++i];
                else if (args[i] == "--no-local-scan") disableLocalScan = true;
                else if (args[i] == "--port" && i + 1 < args.Length)
                {
                    int parsed;
                    if (Int32.TryParse(args[i + 1], out parsed) && parsed >= 1024 && parsed <= 65535) port = parsed;
                }
            }

            Directory.CreateDirectory(dataDirectory);
            Log.FilePath = Path.Combine(dataDirectory, "api-vault.log");
            string mutexName = "Local\\Keymorra-" + port + "-" + Environment.UserName;
            bool created;
            using (Mutex mutex = new Mutex(true, mutexName, out created))
            {
                if (!created) return 0;
                try
                {
                    AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                    {
                        Log.Error("未处理的程序异常。", e.ExceptionObject as Exception);
                    };
                    ThreadPool.SetMinThreads(4, 4);
                    ServerHost host = new ServerHost(new VaultStore(dataDirectory), port, disableLocalScan);
                    host.Run();
                    return 0;
                }
                catch (Exception ex)
                {
                    Log.Error("服务启动失败。", ex);
                    return 1;
                }
            }
        }
    }
}
